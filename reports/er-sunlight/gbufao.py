# lightfog.py - from a RenderDoc capture (DS3 D3D11 or Elden Ring D3D12): the constants and light lists of the passes that matter.
#  * every draw or dispatch whose pixel/compute shader has a constant block or resource named in WANT (by shader reflection), first MAXN per shader
#  * dumps its constant blocks in full (raw floats and the named members) and its structured buffers as rows of floats
# Run: qrenderdoc.exe --python lightfog.py  (lightfog.cfg: RDC, OUT, TAG, WANT [names], MAXN, ROWS). RenderDoc python API: MIT, Baldur Karlsson.
import os, struct, traceback, time, json
HERE = r'D:\The Dark sign\TheDarkSign\Work\loop\tools\rdhaze'
CFG = json.load(open(os.path.join(HERE, 'lightfog.cfg'), encoding='utf-8-sig'))
OUT = CFG['OUT']; TAG = CFG['TAG']; os.makedirs(OUT, exist_ok=True)
log = open(os.path.join(OUT, TAG + '-gbufao.txt'), 'w', encoding='utf-8'); T0 = time.time()
def P(*a): log.write(' '.join(str(x) for x in a) + '\n'); log.flush()
import renderdoc as rd
def T(f, *a, default='ERR'):
    try: return f(*a)
    except Exception as e: return default if default != 'ERR' else 'ERR %s' % e
try:
    rd.InitialiseReplay(rd.GlobalEnvironment(), [])
    cap = rd.OpenCaptureFile(); P('open', CFG['RDC'], cap.OpenFile(CFG['RDC'], '', None))
    st, ctl = cap.OpenCapture(rd.ReplayOptions(), None); P('replay', st)
    sdf = ctl.GetStructuredFile(); names = {r.resourceId: r.name for r in ctl.GetResources()}
    texs = {t.resourceId: t for t in ctl.GetTextures()}; bufs = {b.resourceId: b for b in ctl.GetBuffers()}
    acts = []
    def walk(al):
        for x in al:
            if x.flags & (rd.ActionFlags.Drawcall | rd.ActionFlags.Dispatch): acts.append(x)
            walk(x.children)
    walk(ctl.GetRootActions()); P('draws and dispatches', len(acts))
    # gbufao.py: for every material shader that writes the G-buffer: what it writes to target 1's alpha (Elden Ring's material occlusion), traced a few steps back;
    # and the constants of the pass that puts the shadow mask together
    import re, collections
    seen = collections.OrderedDict()
    for a in acts:
        if a.flags & rd.ActionFlags.Dispatch: continue
        n = sum(1 for o in a.outputs if o in texs)
        ctl.SetFrameEvent(a.eventId, False) if n >= 4 else None
        if n < 4: continue
        p = ctl.GetPipelineState(); sid = int(p.GetShader(rd.ShaderStage.Pixel))
        if sid in seen: seen[sid][0] += 1; continue
        r = p.GetShaderReflection(rd.ShaderStage.Pixel); seen[sid] = [1, a.eventId, '-', '-']
        if not r: continue
        t = ctl.DisassembleShader(p.GetGraphicsPipelineObject(), r, ''); L = t.split('\n'); nm = [l for l in L if 'debug name' in l]
        d = {}
        for l in L:
            m = re.match(r'\s*(?:[\w.:<>\[\]"]+ )*?(_\d+) = (.*)', l)
            if m: d[m.group(1)] = m.group(2).strip()
        w = [l.split('=')[1].strip(' ;') for l in L if '_OUT.SV_Target1.w' in l]
        def ex(v, k):
            v = v.strip(' ;')
            if k == 0 or v not in d: return v
            return v + ':(' + re.sub(r'_\d+', lambda m: ex(m.group(0), k - 1) if m.group(0) in d else m.group(0), d[v].split('//')[0].strip(' ;'))[:400] + ')'
        seen[sid][2] = nm[0].strip().split('\\')[-1].strip('" ') if nm else str(sid); seen[sid][3] = ' || '.join(ex(x, 4) for x in w)
    for sid, e in seen.items(): P(e[0], 'draws, first', e[1], e[2], ' ALPHA1 =', e[3][:900])
    ctl.Shutdown(); cap.Shutdown(); P('done %.0f s' % (time.time() - T0))
except Exception: P(traceback.format_exc())
log.close(); os._exit(0)
