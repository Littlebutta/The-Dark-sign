# lightfog.py - from a RenderDoc capture (DS3 D3D11 or Elden Ring D3D12): the constants and light lists of the passes that matter.
#  * every draw or dispatch whose pixel/compute shader has a constant block or resource named in WANT (by shader reflection), first MAXN per shader
#  * dumps its constant blocks in full (raw floats and the named members) and its structured buffers as rows of floats
# Run: qrenderdoc.exe --python lightfog.py  (lightfog.cfg: RDC, OUT, TAG, WANT [names], MAXN, ROWS). RenderDoc python API: MIT, Baldur Karlsson.
import os, struct, traceback, time, json
HERE = r'D:\The Dark sign\TheDarkSign\Work\loop\tools\rdhaze'
CFG = json.load(open(os.path.join(HERE, 'lightfog.cfg'), encoding='utf-8-sig'))
OUT = CFG['OUT']; TAG = CFG['TAG']; os.makedirs(OUT, exist_ok=True)
log = open(os.path.join(OUT, TAG + '-ao.txt'), 'w', encoding='utf-8'); T0 = time.time()
def P(*a): log.write(' '.join(str(x) for x in a) + '\n'); log.flush()
import renderdoc as rd
def d3d12_(): return ctl.GetAPIProperties().pipelineType == rd.GraphicsAPI.D3D12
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
    # ao.py: the screen occlusion passes (constant blocks or inputs named SSAO, AO textures) and the pass that joins it with the material's occlusion:
    # constants by name, targets; the finished screen occlusion as PNG (red as grey)
    D = os.path.join(OUT, 'ao'); os.makedirs(D, exist_ok=True); last = None; seen = set()
    def leafs(vs, pre=''):
        for v in vs:
            if v.members: yield from leafs(v.members, pre + v.name + '.')
            else: yield pre + v.name, v
    for a in acts:
        if a.flags & rd.ActionFlags.Dispatch: continue
        ctl.SetFrameEvent(a.eventId, False); p = ctl.GetPipelineState(); r = p.GetShaderReflection(rd.ShaderStage.Pixel)
        if not r: continue
        cbs = [c.name for c in r.constantBlocks]; ros = [x.name for x in r.readOnlyResources]
        ssao = any('SSAO' in c for c in cbs) or any('AOTex' in x for x in ros); comp = 'cbCompositeShadowMask' in cbs
        if not (ssao or comp): continue
        obj = p.GetGraphicsPipelineObject(); sid = p.GetShader(rd.ShaderStage.Pixel); n = ''
        if d3d12_():
            t = ctl.DisassembleShader(obj, r, ''); m = [l for l in t.split('\n') if 'debug name' in l]; n = m[0].strip().split('\\')[-1].strip('" ') if m else ''
        P('\n== event', a.eventId, n or int(sid), 'blocks', cbs, 'reads', ros)
        for o in a.outputs:
            if o in texs: P('  out', int(o), texs[o].width, texs[o].height, texs[o].format.Name())
        for k, c in enumerate(r.constantBlocks):
            d = p.GetConstantBlock(rd.ShaderStage.Pixel, k, 0).descriptor
            for nm, v in leafs(ctl.GetCBufferVariableContents(obj, sid, rd.ShaderStage.Pixel, p.GetShaderEntryPoint(rd.ShaderStage.Pixel), k, d.resource, d.byteOffset, d.byteSize)):
                P('   ', c.name, nm, ' '.join('%.6g' % x for x in list(v.value.f32v)[:max(1, v.rows * v.columns)]))
        if comp:
            for u in p.GetReadOnlyResources(rd.ShaderStage.Pixel, True):
                o = u.descriptor.resource
                if o in texs and r.readOnlyResources[u.access.index].name == 'g_SSAOTexture' and int(o) not in seen:
                    seen.add(int(o)); t = rd.TextureSave(); t.resourceId = o; t.mip = 0; t.slice.sliceIndex = 0; t.destType = rd.FileType.PNG; t.channelExtract = 0; P('  saved', ctl.SaveTexture(t, os.path.join(D, '%s-ssao.png' % TAG)), texs[o].width, texs[o].height)
    ctl.Shutdown(); cap.Shutdown(); P('done %.0f s' % (time.time() - T0))
except Exception: P(traceback.format_exc())
log.close(); os._exit(0)
