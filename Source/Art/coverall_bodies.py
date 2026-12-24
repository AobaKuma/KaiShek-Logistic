"""Traces the outline of the DMS unit suit (the shape a suit needs on each body type) into coverall_bodies.json for krita_coverall.py.

    python coverall_bodies.py
"""
import json, os
import numpy as np
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
SUIT = os.path.join(HERE, '../../../Dead-Man-Switch/1.7/Textures/Things/Apparel/UnitSuit/Apparel_%s_%s.png')
UP = 1024  # traced at twice the size of the 512 px pictures


def grow(m, r):
    for _ in range(r): m = m | np.roll(m, 1, 0) | np.roll(m, -1, 0) | np.roll(m, 1, 1) | np.roll(m, -1, 1)
    return m


def trace(m):
    """The longest border of a pixel mask, smoothed, in 512 px coordinates."""
    m = np.pad(m, 1)
    nxt = {}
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
    c = (np.array(best, float) - 1) * 512 / UP
    def soft(sigma):
        k = np.arange(-3 * sigma, 3 * sigma + 1); w = np.exp(-k * k / (2 * sigma * sigma)); w /= w.sum()
        return sum(wi * np.roll(c, ki, 0) for ki, wi in zip(k, w))
    # strong smoothing takes out the pixel steps of the small source; corners, where it would pull away, keep the light one
    s, strong = soft(5), soft(16)
    keep = np.clip(np.hypot(*(strong - s).T) - .5, 0, 1)
    keep = np.convolve(np.r_[keep[-20:], keep, keep[:20]], np.ones(41) / 41, 'valid')[:, None].clip(0, 1) ** .5
    s = s * keep + strong * (1 - keep)
    return [[round(float(v), 1) for v in p] for p in s[::5]]


out = {}
for body in ('Male', 'Female', 'Thin', 'Fat', 'Hulk'):
    for side in ('south', 'east', 'north'):
        a = np.asarray(Image.open(SUIT % (body, side)).convert('RGBA').resize((UP, UP), Image.BICUBIC)).astype(int)
        solid = a[..., 3] > 127
        cloth = solid & (a[..., 0] > 80)
        cloth |= grow(cloth, 3) & ~solid  # at the neck cloth meets nothing: reach a little past the black shape below it
        out[body + '_' + side] = {'outer': trace(solid), 'cloth': trace(cloth)}
json.dump(out, open(os.path.join(HERE, 'coverall_bodies.json'), 'w'), separators=(',', ':'))
if __name__ == '__main__':
    for n, s in out.items():
        c = np.array(s['cloth']); print(n, len(c), 'x %d-%d y %d-%d' % (c[:, 0].min(), c[:, 0].max(), c[:, 1].min(), c[:, 1].max()), end=' | ')
        for y in range(180, 500, 30):
            r = c[abs(c[:, 1] - y) < 4]
            if len(r): print('%d:%d-%d' % (y, r[:, 0].min(), r[:, 0].max()), end=' ')
        if 'south' in n or 'east' in n:
            mid = c[(abs(c[:, 0] - (256 if 'south' in n else (c[:,0].min()*.3+c[:,0].max()*.7))) < 5)]; print('neck', mid[:, 1].min(), end='')
        print()
