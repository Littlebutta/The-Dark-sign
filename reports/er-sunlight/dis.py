# lightfog.py - from a RenderDoc capture (DS3 D3D11 or Elden Ring D3D12): the constants and light lists of the passes that matter.
#  * every draw or dispatch whose pixel/compute shader has a constant block or resource named in WANT (by shader reflection), first MAXN per shader
#  * dumps its constant blocks in full (raw floats and the named members) and its structured buffers as rows of floats
# Run: qrenderdoc.exe --python lightfog.py  (lightfog.cfg: RDC, OUT, TAG, WANT [names], MAXN, ROWS). RenderDoc python API: MIT, Baldur Karlsson.
import os, struct, traceback, time, json
HERE = r'D:\The Dark sign\TheDarkSign\Work\loop\tools\rdhaze'
CFG = json.load(open(os.path.join(HERE, 'lightfog.cfg'), encoding='utf-8-sig'))
OUT = CFG['OUT']; TAG = CFG['TAG']; os.makedirs(OUT, exist_ok=True)
log = open(os.path.join(OUT, TAG + '-dis.txt'), 'w', encoding='utf-8'); T0 = time.time()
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
    # dis.py: disassembly of the pixel/compute shaders of the events in PX (first number of each pair) into Work/loop/shaders/er (local only, never pushed),
    # and for every screen-size input of those events: which events wrote it, with their shaders
    import re
    D = r'D:\The Dark sign\TheDarkSign\Work\loop\shaders\er'; by = {a.eventId: a for a in acts}
    def sh(e):
        a = by.get(e)
        if a is None: return None
        ctl.SetFrameEvent(e, False); p = ctl.GetPipelineState(); cs = bool(a.flags & rd.ActionFlags.Dispatch); stg = rd.ShaderStage.Compute if cs else rd.ShaderStage.Pixel
        r = p.GetShaderReflection(stg)
        if not r: return None
        t = ctl.DisassembleShader(p.GetComputePipelineObject() if cs else p.GetGraphicsPipelineObject(), r, ''); n = [l for l in t.split('\n') if 'debug name' in l]
        return p, stg, r, t, (n[0].strip().split('\\')[-1].strip('" ') if n else str(int(p.GetShader(stg))))
    for e, *_ in CFG['PX']:
        x = sh(e)
        if not x: P('event', e, 'no shader'); continue
        p, stg, r, t, n = x; f = '%d-%s.asm' % (e, re.sub(r'[^A-Za-z0-9_.\[\]-]', '_', n)[-90:]); open(os.path.join(D, f), 'w', encoding='utf-8').write(t); P('event', e, n, len(t), 'bytes ->', f)
        rs = [(ro.name, d.descriptor.resource) for ro, d in zip(r.readOnlyResources, p.GetReadOnlyResources(stg, True)) if d.descriptor.resource in texs]
        for d in p.GetReadOnlyResources(stg, True):
            o = d.descriptor.resource
            if o not in texs or texs[o].width < 900: continue
            nm = r.readOnlyResources[d.access.index].name if d.access.index < len(r.readOnlyResources) else '?'
            w = [u.eventId for u in ctl.GetUsage(o) if u.eventId < e and str(u.usage).split('.')[-1] in ('ColorTarget', 'CS_RWResource', 'PS_RWResource', 'CopyDst', 'ResolveDst', 'Clear')]
            ctl.SetFrameEvent(e, False)
            for X, Y in ((600, 950), (300, 800), (1400, 700)):
                if texs[o].width == 1920 and texs[o].height == 1080: P('      at', X, Y, nm, ' '.join('%.4f' % q for q in list(ctl.PickPixel(o, X, Y, rd.Subresource(0, 0, 0), rd.CompType.Typeless).floatValue)[:4]))
            P('   ', nm, texs[o].format.Name(), 'written by', len(w), 'events, last', w[-6:])
            for q in sorted(set(w[-4:])):
                y = sh(q)
                if y: P('        ', q, y[4])
    ctl.Shutdown(); cap.Shutdown(); P('done %.0f s' % (time.time() - T0))
except Exception: P(traceback.format_exc())
log.close(); os._exit(0)
