# RegLuma.py regions.tsv [out.tsv]: mean 8-bit luma (Rec.709 weights on the stored sRGB values, PIL only) of normalised boxes.
# regions.tsv lines: image<TAB>region<TAB>x0,y0,x1,y1   (fractions of width/height; '#' = comment)
# Region 'frame' as the box = whole picture. Prints mean, p10, p50, p90 per box.
import sys, os
from PIL import Image
rows = [l.rstrip('\n').split('\t') for l in open(sys.argv[1], encoding='utf-8') if l.strip() and not l.startswith('#')]
base = os.path.dirname(os.path.abspath(sys.argv[1])); cache = {}; out = ['image\tregion\tmean\tp10\tp50\tp90']
def lum(p):
    if p not in cache:
        im = Image.open(p if os.path.isabs(p) else os.path.join(base, p)).convert('RGB')
        cache[p] = im.convert('L', (0.2126, 0.7152, 0.0722, 0))
    return cache[p]
for r in rows:
    if len(r) < 3: print('bad line', r, file=sys.stderr); continue
    try: L = lum(r[0])
    except Exception as e: print('cannot open', r[0], e, file=sys.stderr); continue
    w, h = L.size
    if r[2] == 'frame': box = L
    else:
        x0, y0, x1, y1 = [float(v) for v in r[2].split(',')]
        box = L.crop((int(x0 * w), int(y0 * h), int(x1 * w), int(y1 * h)))
    hist = box.histogram(); n = sum(hist)
    if n == 0: print('empty box', r, file=sys.stderr); continue
    mean = sum(i * c for i, c in enumerate(hist)) / n
    def pct(q):
        acc = 0
        for i, c in enumerate(hist):
            acc += c
            if acc >= q * n: return i
    out.append(f'{os.path.basename(r[0])}\t{r[1]}\t{mean:.1f}\t{pct(.1)}\t{pct(.5)}\t{pct(.9)}')
txt = '\n'.join(out) + '\n'
if len(sys.argv) > 2: open(sys.argv[2], 'w', encoding='utf-8').write(txt)
print(txt, end='')
