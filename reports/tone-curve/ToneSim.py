# ToneSim.py <LookScore output> <tag> [contrast the shots were taken with]: what the shots of <tag> would score with another tone curve.
# Undoes Elden Ring's curve (ToneMap_WriteReinhardExToneMappingTablePS: y=(gx)^c/(1+(gx)^c), gamma 2.2) on each view's luma percentiles and
# applies DS3's film curve (WriteSensitometric, contrast 0.15) or another Reinhard contrast at exposure factor k. A prediction, not a measurement.
import re,sys
c0=float(sys.argv[3]) if len(sys.argv)>3 else .75
v={}
for l in open(sys.argv[1],encoding='utf-8-sig'):
    m=re.match(r'(\d+-\d+)\s+(\S+)\s+p10\s+([\d.]+) p50\s+([\d.]+) p90\s+([\d.]+)',l)
    if m: v.setdefault(m[1],{})[m[2]]=[float(m[i]) for i in (3,4,5)]
v={a:(b['DS3'],b[sys.argv[2]]) for a,b in v.items() if 'DS3' in b and sys.argv[2] in b}
inv=lambda p:(lambda y:(y/(1-y))**(1/c0))(min((max(p,.01)/255)**2.2,.9999))
film=lambda x,c=.15:255*((1-2**(-1.4427*x))*(1-c)+c*(1-2**(-4.45667*x))**3)**(1/2.2)
rex=lambda c:(lambda x:255*(x**c/(1+x**c))**(1/2.2))
def score(f,k):
    g=[[f(k*inv(e))-d for d,e in zip(*p)] for p in v.values()]
    return [sum(abs(r[i]) for r in g)/len(g) for i in range(3)]+[sum(r[i] for r in g)/len(g) for i in range(3)]
fmt=lambda s:'gap p10 %.1f p50 %.1f p90 %.1f sum %.1f | bias %+.1f %+.1f %+.1f'%(*s[:3],sum(s[:3]),*s[3:])
print(len(v),'views; as shot:',fmt(score(rex(c0),1)))
for name,f in [('DS3 film',film)]+[('Reinhard %.2f'%c,rex(c)) for c in (.75,.9,1,1.1,1.2,1.32)]:
    k=min((x/40*1.0 for x in range(4,400)),key=lambda k:sum(score(f,k)[:3]))
    print('%-14s best k %.2f '%(name,k),fmt(score(f,k)))
