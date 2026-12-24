# Patches.py <label=dir=mode8|sens> ...: lit surfaces with no sky, flame or haze in the box, DS3 against each folder, in stops of light:
# grading undone, tone curve undone (DS3's own; mode 7 with the matched contrast; mode 8), so 0 = the same light, -1 = half DS3's.
import sys,math
from PIL import Image
sys.argv,av=[sys.argv[0],'x','x'],sys.argv[1:]
src=open('tools/ToneMode2.py',encoding='utf-8').read().split('inv=lambda')[0]; exec(src)
S={'3501':('m45_05_CGrading0001',.15,.32),'3001':('m45_01_CGrading0002',.15,.32),'3011':('m45_03_CGrading0002',.12,.28),'4001':('m45_00_CGrading0003',.15,.32),'4501':('-',.3,.48),'3301':('m45_04_CGrading0002',.25,.43)}
AB={.12:(2.03045,.348194,1.23),.15:(2.11001,.380024,1.22),.25:(2.323,.474,1.20),.3:(2.39853,.514153,1.18)}
def ivt(f,y):
    lo,hi=1e-6,60
    for _ in range(50):
        m=(lo*hi)**.5
        if f(m)<y: lo=m
        else: hi=m
    return lo
P=[('lamp-lit column','3501950-0',(.74,.36,.84,.72),(.74,.36,.84,.72)),('lamp-lit wall','3501950-90',(.02,.36,.10,.70),(.02,.36,.12,.70)),('wall in the dark','3501950-90',(.62,.30,.72,.62),(.62,.30,.72,.55)),
 ('carpet','3501950-0',(.06,.80,.24,.95),(.20,.68,.34,.86)),('carpet','3501952-0',(.22,.86,.40,.97),(.22,.86,.40,.97)),('bench wall','3501952-0',(.88,.36,.98,.58),(.88,.36,.98,.58)),
 ('ground, sky light','3001950-0',(.52,.76,.70,.94),(.52,.76,.68,.94)),('house wall in shade','3001950-0',(.18,.22,.36,.42),(.18,.22,.36,.42)),
 ('stones','3011952-90',(.58,.74,.78,.90),(.60,.72,.80,.88)),('floor','4001950-0',(.14,.62,.36,.88),(.14,.62,.36,.88)),('floor','4001950-90',(.08,.74,.34,.94),(.08,.74,.34,.94)),('stairs','4001950-0',(.66,.62,.90,.74),(.66,.62,.90,.74)),('snow','4501951-0',(.10,.78,.36,.96),(.10,.78,.36,.96)),('column, dark hall','3301953-0',(.66,.10,.74,.60),(.76,.10,.84,.60)),('wall, dark hall','3301953-180',(.74,.30,.92,.52),(.74,.30,.90,.52)),('grass by the wall','3011952-90',(.10,.52,.32,.72),(.08,.60,.32,.80)),('bushes','3001955-0',(.60,.58,.70,.70),(.80,.24,.88,.36))]
def med(f,b):
    im=Image.open(f).convert('RGB'); w,h=im.size; h2=h*.94; im=im.crop((int(b[0]*w),int(b[1]*h2),int(b[2]*w),int(b[3]*h2))).resize((40,24),Image.BOX); px=[im.getpixel((x,y)) for x in range(40) for y in range(24)]
    return [sorted(q[k] for q in px)[len(px)//2] for k in range(3)]
cols=[a.split('=') for a in av]; tot={c[0]:[] for c in cols}
print(f"{'surface':22s}{'view':12s}{'DS3 rgb':>14s} "+' '.join(f'{c[0]+" rgb":>14s} stops' for c in cols))
for n,v,bd,be in P:
    T,cd,ce=S[v[:4]]; tb=load(T); a,b,g=AB[cd]; lum=lambda c:.2126*c[0]+.7152*c[1]+.0722*c[2]
    fd=lambda x:((1-math.exp(-a*x))*(1-b*math.exp(-a*x))**2)**(1/2.2)*255; d=med(f'ds3ref/{v}.jpg',bd); xd=ivt(fd,max(lum(unlut(tb,d)),.5)); row=f'{n:22s}{v:12s}{str(d):>14s} '
    for l,p,m in cols:
        try: e=med(f'{p}/{v}.jpg',be)
        except Exception: row+=f'{"-":>20s} '; continue
        y=max(lum(unlut(tb,e)),.5)
        if m=='sens': xe=ivt(lambda x:((1-math.exp(-x))*(1-ce)+ce*(1-math.exp(-3.089127*x))**3)**(1/2.2)*255,y)/g
        else: xe=((y/255)**2.2/(1-(y/255)**2.2))**(1/.75)/2.639*21.7/g   # mode 8 at 1.4 stops, put on the 4.44 scale
        st=math.log2(xe/xd); tot[l].append(st); row+=f'{str(e):>14s} {st:+5.1f} '
    print(row)
for l,t in tot.items(): t=sorted(t); print(f'{l}: median {t[len(t)//2]:+.2f} stops, mean {sum(t)/len(t):+.2f}, mean size {sum(abs(x) for x in t)/len(t):.2f}, spread {(sum((x-sum(t)/len(t))**2 for x in t)/len(t))**.5:.2f}, n {len(t)}')
