# Sheet3.py <out.jpg> <spot-deg,...> <label=dir> ...: rows = views, columns = folders, bottom 6% (taskbar) cut
import sys,os
from PIL import Image, ImageDraw
out,views=sys.argv[1],sys.argv[2].split(','); cols=[a.split('=') for a in sys.argv[3:]]; W=1900//len(cols); H=W*9//16
s=Image.new('RGB',(W*len(cols),H*len(views)))
for r,v in enumerate(views):
    for c,(n,p) in enumerate(cols):
        f=f'{p}/{v}.jpg'
        if not os.path.exists(f): continue
        im=Image.open(f).convert('RGB'); w,h=im.size; im=im.crop((0,0,w,int(h*.94))).resize((W,H)); ImageDraw.Draw(im).text((6,4),f'{n} {v}',fill=(255,255,0),font_size=18); s.paste(im,(c*W,r*H))
s.save(out,quality=82)
