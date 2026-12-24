# lightfog.py - from a RenderDoc capture (DS3 D3D11 or Elden Ring D3D12): the constants and light lists of the passes that matter.
#  * every draw or dispatch whose pixel/compute shader has a constant block or resource named in WANT (by shader reflection), first MAXN per shader
#  * dumps its constant blocks in full (raw floats and the named members) and its structured buffers as rows of floats
# Run: qrenderdoc.exe --python lightfog.py  (lightfog.cfg: RDC, OUT, TAG, WANT [names], MAXN, ROWS). RenderDoc python API: MIT, Baldur Karlsson.
import os, struct, traceback, time, json
HERE = r'D:\The Dark sign\TheDarkSign\Work\loop\tools\rdhaze'
CFG = json.load(open(os.path.join(HERE, 'lightfog.cfg'), encoding='utf-8-sig'))
OUT = CFG['OUT']; TAG = CFG['TAG']; os.makedirs(OUT, exist_ok=True)
log = open(os.path.join(OUT, TAG + '-yebis.txt'), 'w', encoding='utf-8'); T0 = time.time()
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
    # yebis.py: DS3's Yebis passes (bloom, light shafts, tone curve): every draw from the first that reads the finished scene on, targets, inputs, constants by
    # name for the pixel AND the vertex shader; and as DDS the scene, its small copies and every target of 480x270 or smaller, after the draw that wrote it
    import collections
    D = os.path.join(OUT, TAG); os.makedirs(D, exist_ok=True)
    # Yebis draws one triangle (3 indices) per pass; its first one reads the scene copy, its last one writes the 8-bit picture
    yb = [k for k, a in enumerate(acts) if a.numIndices == 3 and int(a.depthOut) == 0 and any(o in texs for o in a.outputs)]
    run = [yb[-1]]
    for k in reversed(yb[:-1]):
        if run[0] - k > 2: break
        run.insert(0, k)
    st0 = run[0]; ctl.SetFrameEvent(acts[st0].eventId, False)
    S = max((u.descriptor.resource for u in ctl.GetPipelineState().GetReadOnlyResources(rd.ShaderStage.Pixel, True) if u.descriptor.resource in texs), key=lambda o: (texs[o].width == 1920, 'R16G16B16A16' in texs[o].format.Name()))
    prev = [a for a in acts[:st0]][-1]; P('Yebis passes', len(run), 'events', acts[run[0]].eventId, 'to', acts[run[-1]].eventId, '; draw before', prev.eventId, 'writes', [int(o) for o in prev.outputs if o in texs])
    def save(o, nm):
        t = rd.TextureSave(); t.resourceId = o; t.mip = 0; t.slice.sliceIndex = 0; t.destType = rd.FileType.DDS; t.alpha = rd.AlphaMapping.Preserve
        return ctl.SaveTexture(t, os.path.join(D, nm + '.dds'))
    ctl.SetFrameEvent(acts[st0].eventId, False); P('first pass reads', int(S), texs[S].format.Name(), save(S, '%d-first-input' % acts[st0].eventId)); [P('scene', save(o, '%d-scene-1920x1080' % prev.eventId)) for o in prev.outputs if o in texs]
    seen = set()
    for a in acts[st0:run[-1] + 1]:
        ctl.SetFrameEvent(a.eventId, False); pipe = ctl.GetPipelineState()
        P('\n===== eid', a.eventId, a.GetName(sdf), 'indices', a.numIndices, 'inst', a.numInstances)
        for o in a.outputs:
            if o not in texs: continue
            t = texs[o]; P('  out', int(o), t.width, t.height, t.format.Name())
            if t.width <= 960 or 'R16' in t.format.Name() or 'B8G8R8A8' in t.format.Name() and 'tone' not in seen or 'R8G8B8A8' in t.format.Name() and t.width == 1920 and 'tone' not in seen:
                if t.width == 1920: seen.add('tone')
                P('    saved', save(o, '%d-%dx%d-%d' % (a.eventId, t.width, t.height, int(o))))
        for stg in (rd.ShaderStage.Pixel, rd.ShaderStage.Vertex):
            sid = pipe.GetShader(stg); refl = pipe.GetShaderReflection(stg); P('  --', str(stg).split('.')[-1], 'shader', int(sid), names.get(sid, ''))
            if not refl: continue
            for u in T(pipe.GetReadOnlyResources, stg, True, default=[]):
                r = u.descriptor.resource
                if r in texs: t = texs[r]; P('    srv t%d' % refl.readOnlyResources[u.access.index].fixedBindNumber, int(r), '%dx%d' % (t.width, t.height), t.format.Name())
            for k, cb in enumerate(refl.constantBlocks):
                try:
                    d = pipe.GetConstantBlock(stg, k, 0).descriptor; b = bytes(ctl.GetBufferData(d.resource, d.byteOffset, min(cb.byteSize or 256, 4096)))
                    P('    cb', cb.name, 'size', cb.byteSize)
                    if cb.variables:
                        for v in cb.variables:
                            n = max(1, v.type.elements) if v.type.elements < 1000 else 1; nb = min(max(v.type.rows, 1) * n * 16 if (v.type.rows > 1 or n > 1) else max(1, v.type.columns) * 4, 512); q = b[v.byteOffset:v.byteOffset + nb]; f = struct.unpack_from('<%df' % (len(q) // 4), q)
                            if any(f): P('      ', v.name, '@%d' % v.byteOffset, ' '.join('%.6g' % x for x in f))
                    else:
                        f = struct.unpack_from('<%df' % (len(b) // 4), b)
                        for z in range(0, len(f), 4):
                            if any(f[z:z + 4]): P('      [%d]' % (z // 4), ' '.join('%.6g' % x for x in f[z:z + 4]))
                except Exception as ex: P('    cb', cb.name, 'ERR', ex)
            if int(sid) not in seen: seen.add(int(sid)); P('  --- disassembly'); P(ctl.DisassembleShader(pipe.GetGraphicsPipelineObject(), refl, '')[:60000])
    ctl.Shutdown(); cap.Shutdown(); P('done %.0f s' % (time.time() - T0))
except Exception: P(traceback.format_exc())
log.close(); os._exit(0)
