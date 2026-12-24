# lightfog.py - from a RenderDoc capture (DS3 D3D11 or Elden Ring D3D12): the constants and light lists of the passes that matter.
#  * every draw or dispatch whose pixel/compute shader has a constant block or resource named in WANT (by shader reflection), first MAXN per shader
#  * dumps its constant blocks in full (raw floats and the named members) and its structured buffers as rows of floats
# Run: qrenderdoc.exe --python lightfog.py  (lightfog.cfg: RDC, OUT, TAG, WANT [names], MAXN, ROWS). RenderDoc python API: MIT, Baldur Karlsson.
import os, struct, traceback, time, json
HERE = r'D:\The Dark sign\TheDarkSign\Work\loop\tools\rdhaze'
CFG = json.load(open(os.path.join(HERE, 'lightfog.cfg'), encoding='utf-8-sig'))
OUT = CFG['OUT']; TAG = CFG['TAG']; os.makedirs(OUT, exist_ok=True)
log = open(os.path.join(OUT, TAG + '-lamps.txt'), 'w', encoding='utf-8'); T0 = time.time()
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
    # lights.py: every lamp in the point, spot and line light buffers of the first pass that reads g_LightBuffer, in world space (g_CameraMatrix), with all raw
    # floats, and the scene's exposure numbers. DS3 and Elden Ring.
    NM = ('g_LightBuffer', 'g_SpotLightBuffer', 'g_LineLightBuffer'); d3d12 = ctl.GetAPIProperties().pipelineType == rd.GraphicsAPI.D3D12
    done = False
    for a in acts:
        ctl.SetFrameEvent(a.eventId, False); p = ctl.GetPipelineState(); stg = rd.ShaderStage.Compute if a.flags & rd.ActionFlags.Dispatch else rd.ShaderStage.Pixel; r = p.GetShaderReflection(stg)
        if not r or not any(x.name == 'g_LightBuffer' for x in r.readOnlyResources): continue
        M = None; ex = {}
        def leafs(vs, pre=''):
            for v in vs:
                if v.members: yield from leafs(v.members, pre + v.name + '.')
                else: yield pre + v.name, v
        for k, cb in enumerate(r.constantBlocks):
            d = p.GetConstantBlock(stg, k, 0).descriptor
            for n, v in leafs(ctl.GetCBufferVariableContents(p.GetGraphicsPipelineObject() if stg == rd.ShaderStage.Pixel else p.GetComputePipelineObject(), p.GetShader(stg), stg, p.GetShaderEntryPoint(stg), k, d.resource, d.byteOffset, d.byteSize)):
                if n.endswith('g_CameraMatrix'): M = list(v.value.f32v[:16])
                if any(w in n for w in ('Exposure', 'lightCount', 'LightCount', 'EffectLight', 'InvPre')): ex[n] = [round(x, 7) for x in list(v.value.f32v)[:max(1, v.rows * v.columns)]] if 'ount' not in n else list(v.value.s32v)[:1]
        P('event', a.eventId, str(stg), ex); P('camera matrix', M)
        for u in p.GetReadOnlyResources(stg, True):
            ro = r.readOnlyResources[u.access.index]
            if ro.name not in NM: continue
            sz = ro.variableType.arrayByteStride if ro.variableType.arrayByteStride else 64; sz = u.descriptor.elementByteSize or sz; off = u.descriptor.byteOffset
            b = bytes(ctl.GetBufferData(u.descriptor.resource, off, min(u.descriptor.byteSize or 65536, sz * 400))); P(ro.name, 'stride', sz)
            for q in range(len(b) // sz):
                f = struct.unpack_from('<%df' % (sz // 4), b, q * sz)
                if not (1e-7 < abs(f[3]) < 1e6): break
                w = '-'
                if M: w = ' '.join('%.2f' % (M[c] * f[0] + M[4 + c] * f[1] + M[8 + c] * f[2] + M[12 + c]) for c in range(3)); w2 = ' '.join('%.2f' % (M[4 * c] * f[0] + M[4 * c + 1] * f[1] + M[4 * c + 2] * f[2] + M[4 * c + 3]) for c in range(3))
                P(' [%d]' % q, 'dist %.1f' % (f[0] ** 2 + f[1] ** 2 + f[2] ** 2) ** .5, 'R %.2f' % (abs(f[3]) ** -.5), 'world', w, '|' , ' '.join('%.5g' % x for x in f))
        done = True; break
    P('found' if done else 'no pass with g_LightBuffer')
    ctl.Shutdown(); cap.Shutdown(); P('done %.0f s' % (time.time() - T0))
except Exception: P(traceback.format_exc())
log.close(); os._exit(0)
