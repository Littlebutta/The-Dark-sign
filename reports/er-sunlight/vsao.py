# lightfog.py - from a RenderDoc capture (DS3 D3D11 or Elden Ring D3D12): the constants and light lists of the passes that matter.
#  * every draw or dispatch whose pixel/compute shader has a constant block or resource named in WANT (by shader reflection), first MAXN per shader
#  * dumps its constant blocks in full (raw floats and the named members) and its structured buffers as rows of floats
# Run: qrenderdoc.exe --python lightfog.py  (lightfog.cfg: RDC, OUT, TAG, WANT [names], MAXN, ROWS). RenderDoc python API: MIT, Baldur Karlsson.
import os, struct, traceback, time, json
HERE = r'D:\The Dark sign\TheDarkSign\Work\loop\tools\rdhaze'
CFG = json.load(open(os.path.join(HERE, 'lightfog.cfg'), encoding='utf-8-sig'))
OUT = CFG['OUT']; TAG = CFG['TAG']; os.makedirs(OUT, exist_ok=True)
log = open(os.path.join(OUT, TAG + '-vsao.txt'), 'w', encoding='utf-8'); T0 = time.time()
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
    # vsao.py: where the vertex shader takes TEXCOORD0.z from (the value map materials write as occlusion), for the events in PX; vertex inputs and one instance's values
    import re
    for e, *_ in CFG['PX']:
        ctl.SetFrameEvent(e, False); p = ctl.GetPipelineState(); r = p.GetShaderReflection(rd.ShaderStage.Vertex)
        t = ctl.DisassembleShader(p.GetGraphicsPipelineObject(), r, ''); L = t.split('\n'); nm = [l for l in L if 'debug name' in l]
        P('event', e, nm[0].strip()[-90:] if nm else '-'); open(r'D:\The Dark sign\TheDarkSign\Work\loop\shaders\er\%d-vs.asm' % e, 'w', encoding='utf-8').write(t)
        for v in p.GetVertexInputs(): P('   vertex input', v.name, 'buffer', v.vertexBuffer, 'offset', v.byteOffset, v.format.Name(), 'per instance' if v.perInstance else '')
        d = {}
        for l in L:
            m = re.match(r'\s*(?:[\w.:<>\[\]"]+ )*?(_\d+) = (.*)', l)
            if m: d[m.group(1)] = m.group(2).strip()
        def ex(v, k):
            v = v.strip(' ;')
            if k == 0 or v not in d: return v
            return v + ':(' + re.sub(r'_\d+', lambda m: ex(m.group(0), k - 1) if m.group(0) in d else m.group(0), d[v].split('//')[0].strip(' ;'))[:500] + ')'
        for l in L:
            if '_OUT.TEXCOORD0.' in l and '=' in l: P('   ', l.strip()[:60], '<=', ex(l.split('=')[1], 6)[:1100])
        for ty in (rd.ShaderStage.Vertex, rd.ShaderStage.Pixel):
            rr = p.GetShaderReflection(ty)
            for k, cb in enumerate(rr.constantBlocks):
                if cb.name in ('cbInstanceData', 'cbSceneParam') or 'Instance' in cb.name:
                    ds = p.GetConstantBlock(ty, k, 0).descriptor; b = bytes(ctl.GetBufferData(ds.resource, ds.byteOffset, min(cb.byteSize, 512))); f = struct.unpack_from('<%df' % (len(b) // 4), b)
                    if cb.name != 'cbSceneParam': P('   ', str(ty).split('.')[-1], cb.name, cb.byteSize, ' | '.join(' '.join('%.4g' % x for x in f[q:q + 4]) for q in range(0, min(len(f), 64), 4)))
    ctl.Shutdown(); cap.Shutdown(); P('done %.0f s' % (time.time() - T0))
except Exception: P(traceback.format_exc())
log.close(); os._exit(0)
