# lightfog.py - from a RenderDoc capture (DS3 D3D11 or Elden Ring D3D12): the constants and light lists of the passes that matter.
#  * every draw or dispatch whose pixel/compute shader has a constant block or resource named in WANT (by shader reflection), first MAXN per shader
#  * dumps its constant blocks in full (raw floats and the named members) and its structured buffers as rows of floats
# Run: qrenderdoc.exe --python lightfog.py  (lightfog.cfg: RDC, OUT, TAG, WANT [names], MAXN, ROWS). RenderDoc python API: MIT, Baldur Karlsson.
import os, struct, traceback, time, json
HERE = r'D:\The Dark sign\TheDarkSign\Work\loop\tools\rdhaze'
CFG = json.load(open(os.path.join(HERE, 'lightfog.cfg'), encoding='utf-8-sig'))
OUT = CFG['OUT']; TAG = CFG['TAG']; os.makedirs(OUT, exist_ok=True)
log = open(os.path.join(OUT, TAG + '-erpix.txt'), 'w', encoding='utf-8'); T0 = time.time()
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
    # erpix.py: one screen pixel (of 1920x1080) in every full-size target of the lighting and post passes: a line whenever a value changes, with the shader's name
    PX = CFG.get('PX', [[600, 950]]); last = {}; sub = rd.Subresource(0, 0, 0); d3d12 = ctl.GetAPIProperties().pipelineType == rd.GraphicsAPI.D3D12
    def full(o): return o in texs and texs[o].width >= 1900 and texs[o].height >= 1000
    cand = [a for a in acts if (a.flags & rd.ActionFlags.Dispatch and a.eventId > acts[0].eventId) or any(full(o) for o in a.outputs)]
    P('events to look at', len(cand)); seen = set()
    first = None
    for a in cand:
        if a.flags & rd.ActionFlags.Dispatch: continue
        outs = [o for o in a.outputs if full(o)]
        fl = [o for o in outs if 'FLOAT' in texs[o].format.Name()]
        if len(outs) >= 4: first = (a.eventId, list(outs)); continue      # material passes: only the last one is read, below
        if not fl: continue
        if first and 'gb' not in seen:
            seen.add('gb'); ctl.SetFrameEvent(first[0], False)
            for o in first[1]:
                for px, py in PX: v = ctl.PickPixel(o, px, py, sub, rd.CompType.Typeless); P('G-buffer', first[0], names.get(o, '')[:30], texs[o].format.Name(), (px, py), ' '.join('%.5g' % x for x in list(v.floatValue)[:4]))
        ctl.SetFrameEvent(a.eventId, False); pipe = ctl.GetPipelineState(); refl = pipe.GetShaderReflection(rd.ShaderStage.Pixel); nm = None
        for o in outs:
            for px, py in PX:
                v = tuple('%.5g' % x for x in list(ctl.PickPixel(o, px, py, sub, rd.CompType.Typeless).floatValue)[:4]); k = (int(o), px, py)
                if last.get(k) == v: continue
                last[k] = v
                if nm is None:
                    nm = '-'
                    if refl:
                        dt = ctl.DisassembleShader(pipe.GetGraphicsPipelineObject(), refl, ''); n2 = [l for l in dt.split('\n') if 'debug name' in l]; nm = n2[0].strip().split('\\')[-1][-80:] if n2 else str(int(pipe.GetShader(rd.ShaderStage.Pixel)))
                P(a.eventId, 'target', int(o), texs[o].format.Name(), (px, py), ' '.join(v), '|', nm)
    ctl.Shutdown(); cap.Shutdown(); P('done %.0f s' % (time.time() - T0))
except Exception: P(traceback.format_exc())
log.close(); os._exit(0)
