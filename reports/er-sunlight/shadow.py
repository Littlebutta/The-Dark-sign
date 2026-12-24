# lightfog.py - from a RenderDoc capture (DS3 D3D11 or Elden Ring D3D12): the constants and light lists of the passes that matter.
#  * every draw or dispatch whose pixel/compute shader has a constant block or resource named in WANT (by shader reflection), first MAXN per shader
#  * dumps its constant blocks in full (raw floats and the named members) and its structured buffers as rows of floats
# Run: qrenderdoc.exe --python lightfog.py  (lightfog.cfg: RDC, OUT, TAG, WANT [names], MAXN, ROWS). RenderDoc python API: MIT, Baldur Karlsson.
import os, struct, traceback, time, json
HERE = r'D:\The Dark sign\TheDarkSign\Work\loop\tools\rdhaze'
CFG = json.load(open(os.path.join(HERE, 'lightfog.cfg'), encoding='utf-8-sig'))
OUT = CFG['OUT']; TAG = CFG['TAG']; os.makedirs(OUT, exist_ok=True)
log = open(os.path.join(OUT, TAG + '-shadow.txt'), 'w', encoding='utf-8'); T0 = time.time()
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
    # shadow.py: depth-only draws grouped by depth target, viewport and cull mode (the sun's shadow cascades); samples of vertex counts
    import collections
    C = collections.OrderedDict(); d3d12 = ctl.GetAPIProperties().pipelineType == rd.GraphicsAPI.D3D12
    for a in acts:
        if a.flags & rd.ActionFlags.Dispatch or any(int(o) for o in a.outputs) or int(a.depthOut) == 0: continue
        ctl.SetFrameEvent(a.eventId, False)
        if d3d12: st2 = ctl.GetD3D12PipelineState(); r = st2.rasterizer.state; vp = st2.rasterizer.viewports[0] if len(st2.rasterizer.viewports) else None
        else: st2 = ctl.GetD3D11PipelineState(); r = st2.rasterizer.state; vp = st2.rasterizer.viewports[0] if len(st2.rasterizer.viewports) else None
        t = texs.get(a.depthOut); k = (int(a.depthOut), '%dx%d' % (t.width, t.height) if t else '?', '%d,%d %dx%d' % (vp.x, vp.y, vp.width, vp.height) if vp else '-', str(r.cullMode).split('.')[-1], 'frontCCW' if r.frontCCW else 'frontCW', 'bias %s slope %s' % (r.depthBias, r.slopeScaledDepthBias))
        e = C.setdefault(k, [0, 0, a.eventId]); e[0] += 1; e[1] += a.numIndices * max(1, a.numInstances)
    for k, e in C.items(): P(k, 'draws', e[0], 'indices', e[1], 'first', e[2])
    ctl.Shutdown(); cap.Shutdown(); P('done %.0f s' % (time.time() - T0))
except Exception: P(traceback.format_exc())
log.close(); os._exit(0)
