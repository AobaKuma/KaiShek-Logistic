"""Shared by the worn-clothes scripts (krita_coverall.py, krita_flight.py): the body outlines, seams, collars, pockets and light.

Run in Krita after krita_common.py and before the drawing script. Pictures are laid out on one sheet of 512 px tiles.
"""
import json, math

TILE, SHEET = 512, 2560
BODIES = json.load(open(ART + '/coverall_bodies.json'))
ORDER, SIDES = ('Male', 'Female', 'Thin', 'Fat', 'Hulk'), ('south', 'east', 'north')


def ink(p, o): return '<polygon points="%s" fill="#000000" fill-opacity="%g"/>' % (pts(p), o)
def seam(p, o=.24, w=4): return '<polyline points="%s" fill="none" stroke="#000000" stroke-opacity="%g" stroke-width="%g" stroke-linecap="round" stroke-linejoin="round"/>' % (pts(p), o, w)


def curve(p, n=8):
    """An open line bending through the points."""
    p = [p[0]] + list(p) + [p[-1]]
    return [tuple(.5 * (2 * b[j] + (c[j] - a[j]) * t + (2 * a[j] - 5 * b[j] + 4 * c[j] - d[j]) * t * t + (3 * b[j] - a[j] - 3 * c[j] + d[j]) * t ** 3) for j in (0, 1))
            for a, b, c, d in zip(p, p[1:], p[2:], p[3:]) for t in [k / n for k in range(n + 1)]]
def pocket(b, side, u, y0, y1, slope=0, wide=64):
    """A patch pocket with a slightly wider, darker flap, between the shares u of the body's width."""
    a, e = b.span((y0 + y1) / 2); u0, u1 = u; m = (u0 + u1) / 2; h = min((u1 - u0) / 2, wide / 2 / (e - a))
    if u0: u0 = m - h
    u1 = min(u1, u0 + 2 * h)
    fold = y0 + (y1 - y0) * .38; o = 3 / (e - a); q = max(0, u0 - o) if u0 else 0
    return (ink([side(u0, fold), side(u1, fold + slope), side(u1, y1 + slope), side(u0, y1)], .11)
            + ink([side(q, y0), side(u1 + o, y0 + slope), side(u1 + o, fold + slope), side(q, fold)], .23))


class Body:
    def __init__(s, name, side):
        s.outer, s.cloth = ([tuple(p) for p in BODIES[name + '_' + side][k]] for k in ('outer', 'cloth'))
        s.neck = s.find_neck() if side != 'north' else []

    def span(s, y):
        """Left and right border of the cloth at height y."""
        xs = [a[0] + (y - a[1]) * (b[0] - a[0]) / (b[1] - a[1]) for a, b in zip(s.cloth, s.cloth[1:] + s.cloth[:1]) if (a[1] <= y) != (b[1] <= y)]
        return min(xs), max(xs)

    def at(s, u, y):
        a, b = s.span(y)
        return a + u * (b - a), y

    def find_neck(s):
        """The part of the cloth's border with no black outside it, from the left."""
        free = [min(math.hypot(p[0] - q[0], p[1] - q[1]) for q in s.outer) < 4 for p in s.cloth]
        i = next(i for i in range(len(free)) if free[i] and not free[i - 1])
        run = [s.cloth[(i + k) % len(free)] for k in range(sum(free))]
        return run if run[0][0] < run[-1][0] else run[::-1]


def collar(arc, center, w0, w1, tip):
    """One flap of the fold-down collar, along the neck opening, widening from w0 to w1 and ending in a point."""
    rim = []
    for i, (x, y) in enumerate(arc):
        dx, dy = x - center[0], y - center[1]; n = math.hypot(dx, dy); w = w0 + (w1 - w0) * i / (len(arc) - 1)
        rim.append((x + dx / n * w, y + dy / n * w))
    end = arc[-1][0] + tip[0], arc[-1][1] + tip[1]
    way = 1 if arc[-1][0] > arc[0][0] else -1
    rim = [p for p in rim if way * (end[0] - p[0]) > 7] + [end]
    return ink(list(arc) + rim[::-1], .13) + seam(rim + [arc[-1]], .27, 3.5)


def radial(gid, inner, outer, stop, r):
    return '<defs><radialGradient id="%s" cx="0.5" cy="0.5" r="%g"><stop offset="0" stop-color="%s"/><stop offset="%g" stop-color="%s"/><stop offset="1" stop-color="%s"/></radialGradient></defs>' % (gid, r, inner, stop, inner, outer)


def light(p, side, gid):
    if side == 'south': g = radial(gid, '#ffffff', '#a8a8a8', .58, .66)
    elif side == 'north': g = radial(gid, '#b2b2b2', '#ffffff', .55, .52)
    else: g = '<defs><linearGradient id="%s" x1="0" y1="0" x2="1" y2="0"><stop offset="0" stop-color="#a8a8a8"/><stop offset="0.36" stop-color="#a8a8a8"/><stop offset="0.62" stop-color="#ffffff"/><stop offset="1" stop-color="#ffffff"/></linearGradient></defs>' % gid
    return g + '<polygon points="%s" fill="url(#%s)"/>' % (pts(p), gid)


def put(col, row, body, parts=None, scale=1, cy=256):
    """Adds pieces of one picture at its place on the sheet."""
    return '<g transform="translate(%g %g) scale(%g)">%s</g>' % (col * TILE + 256 - 256 * scale, row * TILE + 256 - cy * scale, scale, body)
def moved(p, col, row, scale=1, cy=256): return [(col * TILE + 256 + (x - 256) * scale, row * TILE + 256 + (y - cy) * scale) for x, y in p]
