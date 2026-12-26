# PU floor and what is left of it after a fire. Run with krita_run.py, then flush().
#
# Floors have no outline and repeat: the game's TerrainHard shader lays a picture over 16 cells, so 1024 px is 64 px per cell, and whatever
# crosses an edge has to come back on the opposite one (wrapped()). Both are grey, because the game colours the floor, one Def per colour as with carpet.
# Measured on the vanilla floors (carpet, tile, smooth stone): mean 188-222, standard deviation 6-12; burned carpet 43 and 6.
#
# What makes a PU floor: it is poured, so there are no joints, and it is smooth, so the grain is finer than a carpet's. No reflections of the
# lamps: in game they look like bright spots.
import random

S = 1024


def grain(name, spread, seed):
    """Fine noise around middle grey, as a layer to be blended with 'overlay'."""
    r = random.Random(seed)
    row = [bytes((v, v, v, 255)) for v in (max(0, min(255, round(r.gauss(128, spread)))) for _ in range(4096))]
    return b''.join(r.choices(row, k=S * S))


def wrapped(x, y, rx, ry, draw):
    """draw(x, y) at every place where the shape shows up in the repeated picture."""
    return ''.join(draw(x + i, y + j) for i in (-S, 0, S) for j in (-S, 0, S) if -rx < x + i < S + rx and -ry < y + j < S + ry)


def patches(ident, color, strength, spots):
    """Soft round patches, strongest in the middle. spots: (x, y, half width, half height). The strength is in the gradient, because Krita
    ignores fill-opacity on a gradient."""
    stops = ''.join('<stop offset="%g" stop-color="%s" stop-opacity="%.3f"/>' % (o, color, a * strength) for o, a in ((0, 1), (.35, .72), (.7, .2), (1, 0)))
    body = ''.join(wrapped(x, y, rx, ry, lambda a, b: '<ellipse cx="%.1f" cy="%.1f" rx="%.1f" ry="%.1f" fill="url(#%s)"/>' % (a, b, rx, ry, ident)) for x, y, rx, ry in spots)
    return '<defs><radialGradient id="%s" cx=".5" cy=".5" r=".5">%s</radialGradient></defs>%s' % (ident, stops, body)


def floor(name, layers, noise):
    d, n = document(name, S, [(ln, body, '') for ln, body in layers])
    g = d.createNode('Grain', 'paintlayer')
    d.rootNode().addChildNode(g, None)
    g.setPixelData(grain(name, *noise), 0, 0, S, S)
    g.setBlendingMode('overlay')
    n['Grain'] = g
    d.refreshProjection(); d.waitForDone()
    export(d, n, TEX + '/../Terrain/Surfaces/' + name + '.png')
    save(d, n, name)


# ---- The floor: one even coat with a little broad unevenness.
r = random.Random(7)
cloud = lambda k, lo, hi: [(r.uniform(0, S), r.uniform(0, S), r.uniform(lo, hi), r.uniform(lo, hi)) for _ in range(k)]
floor('ROCA_PUFloor', [
    ('Coat', box(0, 0, S, S, '#c8c8c8')),
    ('Uneven dark', patches('low', '#9c9c9c', .09, cloud(16, 150, 270))),
    ('Uneven light', patches('high', '#dedede', .1, cloud(14, 130, 250))),
], (3.2, 1))

# ---- Burned: soot, the coat blistered and split open, bare slab showing where it is gone.
r = random.Random(21)
def blob(x, y, rx, ry, turn, seed, rough=.22, n=7):
    q = random.Random(seed)
    p = [(rx * (1 + q.uniform(-rough, rough)) * cos(2 * pi * i / n), ry * (1 + q.uniform(-rough, rough)) * sin(2 * pi * i / n)) for i in range(n)]
    c, s = cos(turn), sin(turn)
    return smooth([(x + a * c - b * s, y + a * s + b * c) for a, b in p], 3)
def scatter(count, size, fill, opacity, lift=0, flat=(.55, .95), rough=.22):
    """Many small shapes as one path per strength: a shape each would block Krita for minutes. lift: they stand up and throw a shadow."""
    paths, shadows = {k: '' for k in opacity}, ''
    for _ in range(count):
        x, y, rx, turn, seed = r.uniform(0, S), r.uniform(0, S), r.uniform(*size), r.uniform(0, pi), r.random()
        ry, k = rx * r.uniform(*flat), r.choice(opacity)
        path = lambda a, b: 'M' + 'L'.join('%.1f %.1f' % p for p in blob(a, b, rx, ry, turn, seed, rough)) + 'Z'
        paths[k] += wrapped(x, y, rx * 1.5, rx * 1.5, path)
        if lift: shadows += wrapped(x, y + lift, rx * 1.5, rx * 1.5, path)
    draw = lambda d, color, k: '<path d="%s" fill="%s" fill-opacity="%g" fill-rule="nonzero"/>' % (d, color, k)
    return (draw(shadows, '#1b1b1b', .7) if lift else '') + ''.join(draw(d, fill, k) for k, d in paths.items())
floor('ROCA_PUFloorBurned', [
    ('Soot', box(0, 0, S, S, '#313131')),
    ('Bare slab', scatter(34, (14, 46), '#3c3c3b', (.25, .4, .5), rough=.42)),
    ('Blisters', scatter(1100, (2, 6), '#353535', (.4, .6, .8), lift=1.5)),
    ('Splits', scatter(260, (5, 15), '#1e1e1e', (.4, .8), flat=(.1, .22), rough=.4)),
    ('Smoke', patches('smoke', '#151515', .22, cloud(20, 90, 230))),
], (9, 2))
