# SinkArgs.py <MsbDump raw of the built map> <names file>: MsbPlace arguments that put each named part 5000 m lower (round 6 test map recipe).
import re, sys
names = [n.strip() for n in open(sys.argv[2]) if n.strip()]; d = {}
for l in open(sys.argv[1], encoding='utf-8', errors='replace'):
    ns = re.findall(r'[{; ]Name=([A-Za-z0-9_]+)', l); pos = re.search(r'Position=<([^>]*)>', l)
    if ns and pos: d[ns[-1]] = [float(v) for v in pos.group(1).split(',')]
for n in names:
    if n in d: x, y, z = d[n]; print(f'{n}={x},{y - 5000},{z}')
    else: print(f'missing {n}', file=sys.stderr)
