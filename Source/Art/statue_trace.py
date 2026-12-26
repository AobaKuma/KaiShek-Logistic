"""Traces the male body and head of BodyBase.kra (three sides) into statue_outlines.json for krita_statues.py.

    python statue_trace.py <body layer.png> <head layer.png>
The two pictures are the layers "Body" and "Head" of BodyBase.kra, saved at document size (768 x 1280, 256 px tiles, male = third row).
Points are in tile pixels: 256 px = 1.5 cells, the size a pawn is drawn at. Only the area inside the black outline is traced; Krita's stroke adds the outline.
"""
import json, os, sys
import numpy as np
from PIL import Image

UP = 4
def trace(m, soft=6, step=12):
    m = np.pad(m, 1); nxt = {}
    def add(a, b): nxt.setdefault(a, []).append(b)
    for y, x in np.argwhere(m & ~np.roll(m, 1, 0)): add((x, y), (x + 1, y))
    for y, x in np.argwhere(m & ~np.roll(m, -1, 0)): add((x + 1, y + 1), (x, y + 1))
    for y, x in np.argwhere(m & ~np.roll(m, 1, 1)): add((x, y + 1), (x, y))
    for y, x in np.argwhere(m & ~np.roll(m, -1, 1)): add((x + 1, y), (x + 1, y + 1))
    best = []
    while nxt:
        p = start = next(iter(nxt)); loop = []
        while p in nxt:
            q = nxt[p].pop()
            if not nxt[p]: del nxt[p]
            loop.append(p); p = q
            if p == start: break
        if len(loop) > len(best): best = loop
    c = (np.array(best, float) - 1) / UP
    k = np.arange(-18, 19); w = np.exp(-k * k / (2. * soft * soft)); w /= w.sum()
    c = sum(wi * np.roll(c, ki, 0) for ki, wi in zip(k, w))
    return [[round(float(v), 1) for v in p] for p in c[::step]]

out = {}
for part, path in zip(('body', 'head'), sys.argv[1:3]):
    im = Image.open(path).convert('RGBA')
    for col, side in enumerate(('south', 'north', 'east')):
        t = im.crop((col * 256, 512, col * 256 + 256, 768)).resize((256 * UP, 256 * UP), Image.BICUBIC)
        a = np.asarray(t).astype(int)
        m = (a[..., 3] > 127) & (a[..., 0] > 100)
        yy, xx = np.mgrid[:256 * UP, :256 * UP]
        if part == 'head': m &= (np.abs(xx - 512) < 220) & (yy < 520)
        p = trace(m); out[part + '_' + side] = p
        q = np.array(p); print(part, side, q.min(0), q.max(0), len(p))
        # the eyes, black spots inside the head: the same ones vanilla's statues have
        for name, x0, x1 in {'south': (('left', 97, 126), ('right', 129, 158)), 'east': (('side', 146, 172),)}.get(side, ()) if part == 'head' else ():
            eye = (a[..., 3] > 127) & (a[..., 0] < 110) & (xx > x0 * UP) & (xx < x1 * UP) & (yy > 74 * UP) & (yy < 95 * UP)
            out['eye_' + name] = p = trace(eye, 4, 4)
            q = np.array(p); print('  eye', name, q.min(0), q.max(0), len(p))
json.dump(out, open(os.path.join(os.path.dirname(os.path.abspath(__file__)), 'statue_outlines.json'), 'w'), separators=(',', ':'))
