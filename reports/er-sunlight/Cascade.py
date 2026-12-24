# Cascade.py <rdc\out\X-lights|lightfog.txt> [eye->player metres]: the sun's shadow boxes from FC_ProjSpaceToShadowMatrix (view space, metres -> atlas u, v, depth)
import sys,re,math
t=open(sys.argv[1],encoding='utf-8').read(); d=float(sys.argv[2]) if len(sys.argv)>2 else 4.0; T={0:(.5,1.),1:(.25,.5),2:(.25,.5),3:(.25,.5)}
print(re.search(r"FC_CascadeSelectDist.*",t).group(0)); seen=0
for i in range(4):
    v=[float(x) for x in re.search(r"FC_ProjSpaceToShadowMatrix\[%d\] \[(.*?)\]"%i,t).group(1).replace("'","").split(',')]
    n=len(v)//4; r=[v[k*4:k*4+4] for k in range(n)]; g=[math.sqrt(sum(r[k][c]**2 for k in range(3))) for c in range(3)]
    if n<4: print('short matrix',v); continue
    w,h,D=T[i][0]/g[0],T[i][1]/g[1],1/g[2]; z=r[2][2]*d+r[3][2]   # depth of the player, straight ahead at d metres
    print(f'cascade {i}: {w:.0f} x {h:.0f} m, depth {D:.0f} m; player at depth {z:.3f} = {z*D:.0f} m from the 0 end, {(1-z)*D:.0f} m from the 1 end; depth grows along view ({r[0][2]/g[2]:.2f},{r[1][2]/g[2]:.2f},{r[2][2]/g[2]:.2f})')
m=re.search(r"FC_ShadowDir (.*)",t); print('FC_ShadowDir',m.group(1) if m else '-')
