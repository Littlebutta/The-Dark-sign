# Opaque.py <dir> [dir...]: how bright the fully fogged picture is per spot: per view the median and the 1st/99th percentile of the frame without player and HUD
import sys,glob,os,re
from PIL import Image
for d in sys.argv[1:]:
    print('##',os.path.basename(d)); spots={}
    for f in sorted(glob.glob(d+'/*.jpg')):
        m=re.match(r'(\d+)-(\d+)\.jpg',os.path.basename(f)); im=Image.open(f).convert('RGB'); w,h=im.size; px=im.load(); v=[]
        for y in range(int(h*.14),int(h*.62),7):
            for x in range(0,w,7):
                if w/3<=x<2*w/3 and y>=h/3 or x<w*.26 and y<h*.16: continue
                v.append(px[x,y])
        L=sorted(.2126*r+.7152*g+.0722*b for r,g,b in v); n=len(v); med=[sorted(p[k] for p in v)[n//2] for k in range(3)]
        spots.setdefault(m[1],[]).append((int(m[2]),med,L[n//100],L[n//2],L[-n//100]))
    for s,r in spots.items(): print(s,' '.join(f'{h}: rgb {m[0]} {m[1]} {m[2]} (1% {a:.0f} 50% {b:.0f} 99% {c:.0f})' for h,m,a,b,c in sorted(r)))
