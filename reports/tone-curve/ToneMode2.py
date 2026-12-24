# ToneMode2.py <M dir (mode 8, contrast 0.75)> <X dir> <spot:table or -> ...: which curve did X draw? Undoes the grading table and mode 8's curve on M's
# pixels, applies each candidate curve and the table again, and compares with X at the same pixels (median miss over the frame, of 255; lower = it).
import sys,os,math
from PIL import Image
M,X=sys.argv[1:3]; LD='scratch-tone/lut/'
def load(n):
    if n=='-': return None
    b=open(LD+n+'.rgb','rb').read(); return [tuple(b[i*3:i*3+3]) for i in range(4096)]
def lut(T,c):
    if T is None: return c
    q=[min(max(v,0),255)/255*15 for v in c]; i=[min(int(v),14) for v in q]; f=[q[k]-i[k] for k in range(3)]; o=[0,0,0]
    for n in range(8):
        d=(n&1,n>>1&1,n>>2&1); w=1
        for k in range(3): w*=f[k] if d[k] else 1-f[k]
        if w:
            e=T[(i[2]+d[2])*256+(i[1]+d[1])*16+i[0]+d[0]]
            for k in range(3): o[k]+=w*e[k]
    return o
def unlut(T,c):
    if T is None: return c
    u=list(c)
    for _ in range(12):
        y=lut(T,u); u=[min(max(u[k]+(c[k]-y[k])*.9,0),255) for k in range(3)]
    return u
inv=lambda p:(lambda y:(y/(1-y))**(1/.75))(min((max(p,.3)/255)**2.2,.995)); e=lambda y:255*max(min(y,1),0)**(1/2.2)
sens=lambda c:(lambda x:(1-math.exp(-x))*(1-c)+c*(1-math.exp(-3.089127*x))**3)
F={'mode 8 itself':lambda x:x**.75/(1+x**.75),'sensitometric .32':sens(.32),'sensitometric .5':sens(.5),'sensitometric 0':sens(0),'filmic':lambda x:(lambda q:((q*(6.2*q+.5))/(q*(6.2*q+1.7)+.06))**2.2)(max(x-.004,0)),
   'reinhard':lambda x:x/(1+x)*(1+.01*x),'reinhard plain':lambda x:x/(1+x),'exp 1-e^-2x':lambda x:1-math.exp(-2*x),'linear':lambda x:x,'gamma of 1':lambda x:min(x,1)}
for a in sys.argv[3:]:
    s,t=a.split(':'); T=load(t); res={n:[] for n in F}; cnt=0; mp={}
    for d in (0,90,180,270):
        fm,fx=(f'{p}/{s}-{d}.jpg' for p in (M,X))
        if not(os.path.exists(fm) and os.path.exists(fx)): continue
        im,ix=(Image.open(f).convert('RGB').resize((96,54),Image.BOX) for f in (fm,fx))
        for y in range(4,46):
            for x in range(96):
                if 32<=x<64 and y>=16: continue
                m,q=im.getpixel((x,y)),ix.getpixel((x,y)); u=unlut(T,m); lin=[inv(v) for v in u]; cnt+=1
                mp.setdefault(round(sum(u)/3/12)*12,[]).append(sum(unlut(T,q))/3)
                for n,f in F.items(): o=lut(T,[e(f(v)) for v in lin]); res[n].append(sum(abs(o[k]-q[k]) for k in range(3))/3)
    if not cnt: print(s,'no pairs'); continue
    r=sorted((sorted(v)[len(v)//2],n) for n,v in res.items()); print(f'{s} {t}: '+' | '.join(f'{n} {v:.1f}' for v,n in r[:5]),'\n    ungraded mode 8 -> this mode:',' '.join(f'{k}>{sorted(v)[len(v)//2]:.0f}' for k,v in sorted(mp.items()) if len(v)>20))
