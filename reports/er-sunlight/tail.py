# lightfog.py - from a RenderDoc capture (DS3 D3D11 or Elden Ring D3D12): the constants and light lists of the passes that matter.
#  * every draw or dispatch whose pixel/compute shader has a constant block or resource named in WANT (by shader reflection), first MAXN per shader
#  * dumps its constant blocks in full (raw floats and the named members) and its structured buffers as rows of floats
# Run: qrenderdoc.exe --python lightfog.py  (lightfog.cfg: RDC, OUT, TAG, WANT [names], MAXN, ROWS). RenderDoc python API: MIT, Baldur Karlsson.
import os, struct, traceback, time, json
HERE = r'D:\The Dark sign\TheDarkSign\Work\loop\tools\rdhaze'
CFG = json.load(open(os.path.join(HERE, 'lightfog.cfg'), encoding='utf-8-sig'))
OUT = CFG['OUT']; TAG = CFG['TAG']; os.makedirs(OUT, exist_ok=True)
log = open(os.path.join(OUT, TAG + '-tail.txt'), 'w', encoding='utf-8'); T0 = time.time()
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
    # tail.py: the last LAST draws: targets, inputs, shader ids; and which shaders hold the numbers of DS3's ray mask
    hit = {}
    for a in acts[-CFG.get('LAST', 40):]:
        ctl.SetFrameEvent(a.eventId, False); p = ctl.GetPipelineState(); sid = int(p.GetShader(rd.ShaderStage.Pixel)); r = p.GetShaderReflection(rd.ShaderStage.Pixel)
        if sid not in hit: d = ctl.DisassembleShader(p.GetGraphicsPipelineObject(), r, '') if r else ''; hit[sid] = ' RAYMASK' if '1.442695' in d or '11.541560' in d else ''
        P(a.eventId, 'idx', a.numIndices, 'out', ' '.join('%d:%dx%d:%s' % (int(o), texs[o].width, texs[o].height, texs[o].format.Name()) for o in a.outputs if o in texs), '| depth', int(a.depthOut), '| in', ' '.join('%d:%dx%d' % (int(u.descriptor.resource), texs[u.descriptor.resource].width, texs[u.descriptor.resource].height) for u in p.GetReadOnlyResources(rd.ShaderStage.Pixel, True) if u.descriptor.resource in texs), '| ps', sid, hit[sid])
    ctl.Shutdown(); cap.Shutdown(); P('done %.0f s' % (time.time() - T0))
except Exception: P(traceback.format_exc())
log.close(); os._exit(0)
