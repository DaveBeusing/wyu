"""Aufruf: python auswerten.py <Ausgabeordner>. Liest client.log und gpu-je-bild.csv jedes Laufs."""
import glob, os, re, statistics, sys
KEEP = re.compile(r'near-stop|far-stop|stop-|teardown|to-orbit|to-ground|hold|wait|startup')
walk, gap = {}, {}
for d in sorted(glob.glob(os.path.join(sys.argv[1], '*-[PQ]*')), key=lambda x: int(re.match(r'\d+', os.path.basename(x))[0])):
    name = os.path.basename(d); parts = name.split('-'); key = (parts[1], parts[2])
    rows, other = [], []
    for f in glob.glob(os.path.join(d, 'roh', '*client.log')):
        for l in open(f, encoding='utf-8', errors='replace'):
            m = re.search(r'WP13 QPC \d+ (\S+) (\d+) (\d+)', l)
            if m: rows.append((int(m[2]), int(m[3]), m[1]))
            elif re.search(r'WP13 (JIT|TEARDOWNS)|xception', l): other.append(l.strip()[:200])
    rows.sort(); print('==', name)
    for l in other: print('  ', l)
    if not rows: continue
    t0 = rows[0][0]
    flights = [r for r in rows if r[2] in ('to-orbit', 'to-ground')]
    for a, b, n in rows:
        near = any(a >= x - 10**6 and a <= y + 10**6 for x, y, _ in flights)
        if n.startswith('pipeline:') and not near: continue
        if parts[1] == 'fluege' and (KEEP.search(n) or n.startswith('pipeline:')): print(f'   {(a-t0)/1e4:9.1f} {(b-a)/1e4:7.1f} {n}')
        if parts[1] != 'fluege' and n in ('walk-hold', 'near-mask-wait', 'near-upload-wait', 'near-pack', 'terrain-build'):
            walk.setdefault((key, n), []).append((b-a)/1e4)
    csv = os.path.join(d, 'gpu-je-bild.csv')
    if os.path.exists(csv):
        t = [float(x.split(';')[0]) for x in open(csv, encoding='utf-8-sig').read().splitlines()[1:] if x]
        g = [(y-x)*1000 for x, y in zip(t, t[1:])]
        s = next((i for i in range(60, len(g)) if max(g[i-60:i]) < 40), None)
        if s is None: print('   keine ruhige Sekunde')
        else:
            big = sorted(((v, t[s+i]) for i, v in enumerate(g[s:]) if v > 30), reverse=True)
            print('   Luecken ms@s:', ' '.join(f'{v:.0f}@{at:.1f}' for v, at in big[:12]))
            gap.setdefault(key, []).append(max(g[s:]))
for (key, n), v in sorted(walk.items()):
    print(f'{key[0]} {key[1]} {n}: n={len(v)} Median={statistics.median(v):.1f}', ' '.join(f'{x:.1f}' for x in v))
for key, v in sorted(gap.items()): print(key, 'groesste Luecke je Lauf', ' '.join(f'{x:.0f}' for x in v))

first, starts = {}, {}
for d in glob.glob(os.path.join(sys.argv[1], '*-fluege-[PQ]')):
    state, seen = d[-1], {}
    for f in glob.glob(os.path.join(d, 'roh', '*client.log')):
        for l in open(f, encoding='utf-8', errors='replace'):
            m = re.search(r'WP13 QPC \d+ (\S+) (\d+) (\d+)', l)
            if m and not m[1].startswith('pipeline:'):
                at, ms = int(m[2]), (int(m[3]) - int(m[2])) / 1e4
                if m[1] not in seen or at < seen[m[1]][0]: seen[m[1]] = (at, ms)
    for n, (_, ms) in seen.items(): first.setdefault(n, {}).setdefault(state, []).append(ms)
print('== Erster Wert je Start, Median (Einzelwerte)')
for n, v in sorted(first.items()):
    print(n, ' | '.join(f'{s} {statistics.median(x):.1f} ({" ".join(f"{y:.1f}" for y in sorted(x))})' for s, x in sorted(v.items())))
