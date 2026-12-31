"""NORIMCO machines as plain shapes: read by krita_norimco_mechs.py (final pictures) and norimco_preview.py (quick look, Pillow).

VIEWS[name][side] = list of groups, back to front; each group gets its own black outline.
A part is (points, fill, paint): fill '#rrggbb', or (top, bottom) / (left, right, 'h') for a gradient; paint: takes the paint colour.
Canvas 512. South faces the viewer (front at the bottom), east faces right, north shows the back at the bottom; west is east mirrored.
"""
from math import cos, pi, sin, radians

W1, W2, W3 = '#fbfbfb', '#e6e6e6', '#cfcfcf'       # planes that take paint: lit top, plain top, slope
S1, S2, S3 = '#b4b4b4', '#9a9a9a', '#7f7f7f'       # side and front faces
K1, K2, K3 = '#4a4a4a', '#3a3a3a', '#2c2c2c'       # bare metal, rubber, openings
AMBER, RED, GLASS = '#d9a53a', '#a83a2e', '#4f7f96'


def P(p, fill, paint=True): return [(list(p), fill, paint)]
def B(x0, y0, x1, y1, fill, paint=True, c=0):
    if not c: return P([(x0, y0), (x1, y0), (x1, y1), (x0, y1)], fill, paint)
    return P([(x0 + c, y0), (x1 - c, y0), (x1, y0 + c), (x1, y1 - c), (x1 - c, y1), (x0 + c, y1), (x0, y1 - c), (x0, y0 + c)], fill, paint)
def D(x0, y0, x1, y1, fill=K2, c=0): return B(x0, y0, x1, y1, fill, False, c)
def E(cx, cy, rx, ry, fill, paint=True): return P([(cx + rx * cos(2 * pi * i / 40), cy + ry * sin(2 * pi * i / 40)) for i in range(40)], fill, paint)
def flip(parts):
    """Mirrored left to right; horizontal gradients turn round too."""
    return [([(512 - x, y) for x, y in p], (f[1], f[0], 'h') if isinstance(f, tuple) and len(f) == 3 else f, k) for p, f, k in parts]
def both(parts): return parts + flip(parts)
def move(parts, dx, dy): return [([(x + dx, y + dy) for x, y in p], f, k) for p, f, k in parts]
def darker(parts, f):
    dim = lambda c: '#' + ''.join('%02x' % round(int(c[i:i + 2], 16) * f) for i in (1, 3, 5))
    return [(p, dim(c) if isinstance(c, str) else tuple(dim(v) if v[0] == '#' else v for v in c), k) for p, c, k in parts]
def limb(x0, y0, x1, y1, w0, w1, fill, paint=True):
    """A tapered bar with round ends."""
    from math import atan2
    a, out = atan2(y1 - y0, x1 - x0), []
    for x, y, w, start in ((x1, y1, w1, -pi / 2), (x0, y0, w0, pi / 2)): out += [(x + w / 2 * cos(a + start + pi * i / 10), y + w / 2 * sin(a + start + pi * i / 10)) for i in range(11)]
    return P(out, fill, paint)
def smooth(p, n=8):
    out = []
    for i in range(len(p)):
        a, b, c, d = p[i - 1], p[i], p[(i + 1) % len(p)], p[(i + 2) % len(p)]
        if b == c: continue
        for k in range(n):
            t = k / n
            out.append(tuple(.5 * (2 * b[j] + (c[j] - a[j]) * t + (2 * a[j] - 5 * b[j] + 4 * c[j] - d[j]) * t * t + (3 * b[j] - a[j] - 3 * c[j] + d[j]) * t ** 3) for j in (0, 1)))
    return out
def slots(x0, y0, x1, y1, n, fill=K2, across=True):
    """n evenly spaced slots, half slot half gap."""
    out, step = [], ((y1 - y0) if across else (x1 - x0)) / (2 * n - 1)
    for i in range(n): out += D(x0, y0 + 2 * i * step, x1, y0 + (2 * i + 1) * step, fill) if across else D(x0 + 2 * i * step, y0, x0 + (2 * i + 1) * step, y1, fill)
    return out


VIEWS, DRAW, LINE = {}, {}, {}

# ---------------------------------------------------------------- light dogge: the small wheel-legged quadruped with a round charge between two rails on its back
# The east picture is the author's own: Krita/Mech_LightDogge_east.kra, exported by walker_east.py. It is not drawn here, so nothing here overwrites it.
# South and north are that picture turned a quarter. A point is (fwd, lat, down): px from the charge along the machine, + to the nose; px out from the centre line; px below the deck.
# In the east picture it stands at x = 256 + fwd, y = 199 + lat * SQUASH + down on the near side; the charge's lid, 113 x 87, gives SQUASH. Every corner of the leg plates below lands on its corner there.
DRAW['LightDogge'], LINE['LightDogge'] = 1.2, 8
SQUASH = 87.4 / 112.7
def tyre_end(x0, y0, x1, y1): return P(smooth([(x0 + 5, y0), (x1 - 5, y0), (x1, y0 + 8), (x1, y1 - 8), (x1 - 5, y1), (x0 + 5, y1), (x0, y1 - 8), (x0, y0 + 8)], 4), ('#404040', '#202020'), False)
def slot(x0, y0, x1, y1, w=11, fill=S3, paint=True): return limb(x0, y0, x1, y1, w, w, fill, paint)
def dogge(side):
    front, Y0 = side == 'south', 214
    at = lambda fwd, lat, down=0: (256 + lat, Y0 + (fwd if front else -fwd) * SQUASH + down)
    def Q(p, fill, paint=True): return P([at(*q) for q in p], fill, paint)
    def sym(p, fill): return Q(p + [(f, -l, d) for f, l, d in p[::-1]], fill)
    # legs: haunch plate and its lower faces; tyre seen end on (as long as its full width in the side view); shin, which points at the nose and so shows from the front only
    def tyre(fwd, lat, down, drop=0):
        x, y = at(fwd, lat, down)
        return tyre_end(x - 16, y - 33 + drop, x + 16, y + 33 + drop)
    rear = (tyre(-72, 82, 78, 0 if front else 20) + (Q([(-60, 70, 14), (-60, 88, 14), (-66, 90, 82), (-66, 74, 82)], S3) if front else [])    # from behind the haunch would hide the tyre, so it is set a little lower
            + Q([(-150, 26, 0), (-58, 26, 0), (-24, 47, 5), (-31, 78, 22), (-109, 92, 41), (-152, 92, 41), (-160, 64, 42), (-169, 62, 22)], S1)
            + Q([(-139.5, 47, -6), (-58.5, 47, 0), (-57, 80, 8), (-155, 88, 28), (-170, 64, 20)], W1) + slot(*at(-122, 60, 0), *at(-138, 71, 12)))
    bow = (tyre(125, 76, 70) + (Q([(115, 64, 20), (115, 82, 20), (128, 84, 74), (128, 68, 74)], S3) if front else [])
           + Q([(45, 26, 0), (130, 26, 5), (134, 33, 6), (134, 50, 9), (132, 54, 18), (132, 74, 15), (119, 84, 31), (51, 84, 34), (33.5, 72, 26)], S1)
           + Q([(49.5, 50, 6), (132, 50, 8), (120, 80, 14), (51, 80, 16), (35, 68, 14)], W1))
    # hull: end face, deck, sloping nose plate
    if front: end = sym([(112, 31, 0), (118, 33, 0), (140, 33, 12), (140, 33, 38), (134, 26, 50)], S1)
    else: end = sym([(-140, 31, 0), (-152, 31, 0), (-162, 22, 0), (-162, 31, 8), (-162, 31, 28), (-150, 24, 48)], S1)
    deck = sym([(-152, 31, 0), (-162, 22, 0)], W2) + sym([(-152, 31, 0), (118, 31, 0)], W2) + sym([(118, 33, 0), (140, 33, 12)], '#f2f2f2')
    rail = both(Q([(-87, 29, -5), (87, 29, -5), (87, 53, -5), (-87, 53, -5)], '#cecece'))
    y = Y0 - 27
    drum = E(256, y + 23, 56.3, 40.3, K2, False) + D(199.7, y, 312.3, y + 23, K2) + E(256, y, 56.3, 43.7, K1, False) + E(256, y - 1, 46.7, 35.3, K2, False) + E(256, y - 2.5, 41.9, 31, S2) + E(256, y - 9, 31.8, 23.5, W2)
    x, y = at(140, 0, 26) if front else at(-162, 0, 20)
    sign = D(x - 23, y - 9, x + 23, y + 9, K3, 5) + both(E(x - 10, y, 6, 6, GLASS, False)) if front else D(x - 15, y - 8, x + 15, y + 8, K2, 4) + E(x, y, 5, 5, RED, False)
    # stacked from the far end to the near one
    legs = both(rear) + both(bow) if front else both(bow) + both(rear)
    return legs + end + deck + rail + drum + sign
VIEWS['LightDogge'] = {s: [dogge(s)] for s in ('south', 'north')}

# ---------------------------------------------------------------- machinegun walker: a flat deck with a wedge bow, a gun ring on it, six short legs from wells in its sides
# The east picture is the author's own: Krita/Mech_MGWalker_east.kra, exported (with west, its mirror image) by walker_east.py. It is not drawn here, so nothing here overwrites it.
# South and north are that picture turned a quarter. A point is (fwd, lat, down): px from the ring along the machine, + to the bow; px out from the centre line, + on the machine's left; px below the deck.
# Read off the east picture: x = 256 + fwd, y = 212.5 -/+ lat * FLAT + down; the ring's 104 x 90 gives FLAT.
DRAW['MGWalker'], LINE['MGWalker'] = 1.75, 9
FLAT = 90 / 104
def ring(x, y): return E(x, y + 7, 52, 45, S2) + E(x, y, 52, 45, W3) + E(x, y, 35, 30, K2, False) + E(x, y, 20, 17, K1, False)
def mg_walker(side):
    front = side == 'south'
    s = 1 if front else -1
    at = lambda fwd, lat, down=0: (256 + s * lat, 206 + s * fwd * FLAT + down)
    def Q(p, fill, paint=True): return P([at(*q) for q in p], fill, paint)
    def sym(p, fill, paint=True): return Q(p + [(q[0], -q[1]) + tuple(q[2:]) for q in p[::-1]], fill, paint)
    def bar(f0, l0, f1, l1, fill, paint=True): return slot(*at(f0, l0), *at(f1, l1), 11, fill, paint)
    def one(fwd, foot, hip):    # leg on the machine's left: hip well at (fwd, 60, 17); foot = (fwd, out) of the toe, hip = the same for the end of the thigh plate
        def along(end, d0, d1):    # frame on the picture: t = 0 at the well, 1 at the end; w = px across, + on the side toward the viewer
            (x0, y0), (x1, y1) = at(fwd, 60, d0), at(fwd + end[0], 60 + end[1], d1)
            n = ((x1 - x0) ** 2 + (y1 - y0) ** 2) ** .5
            nx, ny = -(y1 - y0) / n, (x1 - x0) / n
            if ny < 0: nx, ny = -nx, -ny
            return lambda t, w: (x0 + (x1 - x0) * t + nx * w, y0 + (y1 - y0) * t + ny * w)
        k, q = along(foot, 24, 54), along(hip, 17, 32)
        return (P([k(.3, -15), k(.93, -10), k(1, -4), k(.98, 7), k(.93, 10), k(.3, 15)], K1, False) + P([k(.3, 3), k(.94, 2), k(.98, 7), k(.93, 10), k(.3, 15)], K3, False)
                + P([q(-.2, -25), q(.68, -25), q(1.12, -12), q(1.12, 12), q(.68, 25), q(-.2, 25)], S2) + P([q(-.2, -25), q(.68, -25), q(1.12, -12), q(1.08, 4), q(.66, 14), q(-.2, 14)], W2)
                + P([q(.42, -11), q(.66, -11), q(.66, 2), q(.42, 2)], S3)
                + Q([(fwd - 27, 50, 6), (fwd + 27, 50, 6), (fwd + 27, 62, 6), (fwd + 21, 68, 6), (fwd - 21, 68, 6), (fwd - 27, 62, 6)], K2, False))    # what shows of the well past the deck edge
    pair = lambda *a: one(*a) + flip(one(*a))
    rear, mid, bow = pair(-96, (-50, 76), (-40, 52)), pair(-4, (5, 99), (3, 58)), pair(88, (60, 81), (43, 48))
    deck = sym([(-140, 60), (111, 60), (151.5, 31)], W2)
    top = (deck + ring(256, 206) + sym([(-131, 45), (-125, 51), (-83, 51), (-77, 45)], W1) + bar(73, -33, 116, -33, S3))
    if front:    # bow: the wedge under the deck edge, with the sensor slit let into it
        face = sym([(100, 60), (111, 60), (111, 60, 34), (139, 40, 25), (145, 31, 25), (145, 0, 25)], S1)
        x, y = at(151.5, 0, 11)
        return rear + mid + face + bow + top + D(x - 23, y - 6, x + 23, y + 6, K3, 4) + both(E(x - 8, y, 4.5, 4.5, GLASS, False))
    # stern: the upright plate, tucked under below; louvres and tail lamps
    face = sym([(-130, 60), (-140, 60), (-140, 60, 20), (-140, 46, 34)], S1)
    x, y = at(-140, 0, 17)
    return bow + mid + face + rear + top + slots(x - 24, y - 9, x + 24, y + 9, 3) + both(E(x - 38, y - 1, 5, 5, RED, False))
VIEWS['MGWalker'] = {s: [mg_walker(s)] for s in ('south', 'north')}

# ---------------------------------------------------------------- armoured walker: the Type 63A amphibious tank on two legs
# The east picture is the author's own: Krita/Mech_ArmouredWalker_east.kra, exported by walker_east.py. It is not drawn here, so nothing here overwrites it.
# South and north are that picture's top side turned a quarter: the hull as wide as the east picture is deep without its side face; lengths at .9, so that with the feet or the stern face the whole is as long as the east picture.
# at(dx, x): dx = px from the centre line in plan, + on the machine's left; x = the point's x in the east picture (stern 67, turret front 452).
# Two blocks have outlines: hull with legs, turret. Inside a block only tone.
DRAW['ArmouredWalker'], LINE['ArmouredWalker'] = 3.5, 6
A1, A2, A3, A4, A5, A6, A7 = '#fbfbf9', '#ebebe8', '#d9d9d5', '#c2c2bd', '#a6a6a1', '#84847f', '#5c5c57'
HOLE, PAD = '#30302d', '#454542'
def walker(side):
    front = side == 'south'
    at = (lambda dx, x: (256 + dx * .86, 76 + (x - 67) * .9)) if front else (lambda dx, x: (256 - dx * .86, 58 + (452 - x) * .9))
    def Q(p, fill, paint=True): return P([at(*q) for q in p], fill, paint)
    def sym(p, fill): return Q(p + [(-dx, x) for dx, x in p[::-1]], fill)                 # half outline, closed across the centre line
    def two(p, fill, paint=True): return Q(p, fill, paint) + Q([(-dx, x) for dx, x in p], fill, paint)
    def R(d0, x0, d1, x1, fill): return two([(d0, x0), (d1, x0), (d1, x1), (d0, x1)], fill)
    long = lambda rear, fore: (rear, fore) if front else (fore, rear)                      # gradient along the machine
    return leg(front) + hull(front, Q, sym, two, R, long), tower(at, Q, sym, long, front)
def leg(front):    # both legs: ledge beside the float, in its shadow; then the round toe cap with its pads, or the heel over the road wheel
    if front:
        one = (pads((130, 428), (207, 428), 4, 12)
               + P([(136, 128), (200, 128), (200, 262), (127, 262), (127, 140)], A5) + P([(138, 128), (200, 128), (200, 262), (132, 262), (132, 136)], (A5, A4)) + B(134, 128, 142, 262, A7)
               + P([(130, 244), (207, 244), (207, 414), (120, 414), (120, 256)], (A6, A4)) + P([(134, 244), (207, 244), (207, 414), (129, 414), (129, 252)], (A7, A1))
               + P([(120, 410), (129, 414), (207, 414), (207, 428), (130, 428), (120, 417)], A6))
    else:
        one = (tyre_end(130, 400, 184, 457)
               + P([(136, 200), (200, 200), (200, 396), (127, 396), (127, 212)], A6) + P([(138, 200), (200, 200), (200, 396), (132, 396), (132, 208)], (A5, A4)) + B(134, 200, 142, 396, A7)
               + P([(128, 380), (200, 380), (200, 436), (130, 436), (120, 426), (120, 388)], (A4, A6)) + P([(128, 380), (200, 380), (200, 388), (120, 388)], A3) + P([(120, 424), (200, 424), (200, 436), (130, 436), (120, 426)], A7) + B(135, 380, 141, 436, A7))
    return one + flip(one)
def pads(p, q, n, d):    # track pads under an edge, d deep, as blocks on a dark strip
    w = (q[0] - p[0]) / n
    return D(p[0], p[1], q[0], p[1] + d * .6, HOLE) + sum((D(p[0] + w * (i + .1), p[1], p[0] + w * (i + .9), p[1] + d, PAD) for i in range(n)), [])
def hull(front, Q, sym, two, R, long):
    out = []
    if not front:    # stern face with the two water jets, float ends beside it
        out += P([(139, 396), (373, 396), (373, 434), (363, 444), (149, 444), (139, 434)], (A5, A6)) + P([(166, 396), (346, 396), (346, 438), (334, 450), (178, 450), (166, 438)], (A5, A6)) + P([(166, 440), (346, 440), (336, 450), (176, 450)], A7)
        out += both(B(163, 396, 167, 444, A7) + E(203, 430, 19, 14, A4) + E(203, 430, 14, 9.5, HOLE, False) + D(231, 426, 243, 435, RED))
    # floats, tapering in beside the turret; deck; engine covers either side of the louvred groove; the turret's shadow
    out += sym([(136, 76), (136, 246), (115, 317), (106, 328)], A5) + two([(131, 81), (131, 246), (111, 314), (103, 322), (99, 316), (119, 246), (119, 81)], A3)
    out += sym([(90, 67), (105, 76), (105, 246), (90, 330)], A4) + sym([(91, 74), (91, 95)], A3)
    out += R(14, 105, 98, 231, A5) + R(27, 105, 85, 231, long(A3, A1)) + sym([(14, 105), (14, 231)], A6)
    for x in (110, 121, 132, 143, 190, 200, 211, 222): out += Q([(-10, x), (10, x), (10, x + 5), (-10, x + 5)], A7)
    return out + R(105, 153, 136, 156.5, A7) + sym([(100, 240), (106, 246), (112, 318)], A6)
COLLAR = [(68, 249), (118, 292), (118, 354), (49, 452), (-49, 452), (-118, 354), (-118, 292), (-68, 249)]
ROOF = [(58, 263), (91, 299), (86, 351), (33, 415), (-33, 415), (-86, 351), (-91, 299), (-58, 263)]
def tower(at, Q, sym, long, front):    # as in the east picture, the side toward the viewer is a tone darker
    out = Q(COLLAR, A4)
    for i, f in enumerate((A5, A5, A4, A3, A4, A5, A5, A5) if front else (A4, A4, A3, A3, A3, A4, A4, A5)): out += Q([ROOF[i], COLLAR[i], COLLAR[(i + 1) % 8], ROOF[(i + 1) % 8]], f)
    out += Q(ROOF, long(A2, A1))
    for s in (1, -1):    # four smoke tubes a side, their mouths out past the collar
        for k in range(4):
            dx, x = 119 - 17 * k, 353.7 + 22.5 * k
            out += limb(*at(s * (dx - 17), x - 11), *at(s * dx, x), 19, 19, A3 if k % 2 else A2) + E(*at(s * dx, x), 5.5, 5.5, HOLE, False)
    out += sym([(23, 437), (28, 452)], A5)
    x, y = at(39, 324)    # vision blocks of the cupola, loader's hatch
    for k in range(6):
        a, w = pi * k / 3 + pi / 6, .24
        out += P([(x + d * cos(a + v), y + d * .94 * sin(a + v)) for d, v in ((28.5, -w), (28.5, w), (22, w), (22, -w))], A7)
    x, y = at(-47, 328)
    return out + E(x + 1, y + 4, 21, 19.5, A6) + E(x, y, 21, 19.5, A2)
VIEWS['ArmouredWalker'] = {s: list(walker(s)) for s in ('south', 'north')}

# ---------------------------------------------------------------- field command vehicle: after the 8x8 light ECM & recon UGV (tall round-cornered shelter behind, gun ring on the fore deck, two antenna masts at the stern)
# The east picture is the author's own: Krita/Mech_FieldCommandVehicle_east.kra, exported by walker_east.py. It is not drawn here, so nothing here overwrites it.
# South and north are that picture turned a quarter: widths and heights as there (its gun ring is a true circle, so it is seen from high up), lengths at LONG, so that hull and masts fit the canvas.
# at(x, lat, up): x = the point's x in the east picture (stern 23, nose 490), lat = px from the centre line, up = px above the deck.
DRAW['FieldCommandVehicle'], LINE['FieldCommandVehicle'] = 3.2, 6
LONG = .8
def round_box(x0, y0, x1, y1, r, fill): return P([(cx + r * cos(t), cy + r * sin(t)) for cx, cy, a in ((x1 - r, y1 - r, 0), (x0 + r, y1 - r, 1), (x0 + r, y0 + r, 2), (x1 - r, y0 + r, 3)) for t in ((a + i / 8) * pi / 2 for i in range(9))], fill)
def command(side):
    front = side == 'south'
    at = (lambda x, lat=0, up=0: (256 + lat, 88 + (x - 23) * LONG - up)) if front else (lambda x, lat=0, up=0: (256 + lat, 34 + (490 - x) * LONG - up))
    def sym(p, fill, paint=True): return P([at(*q) for q in p] + [at(x, -lat, *up) for x, lat, *up in p[::-1]], fill, paint)
    def rows(x0, x1): return sorted((at(x0)[1], at(x1)[1]))    # top and bottom on the canvas of the stretch x0 to x1
    out = []
    for x in (85.5, 187.5, 296, 397.5):
        y = at(x)[1] + (42 if front else 48)
        out += both(tyre_end(140, y - 36, 190, y + 36))
    # nose under the deck edge, or the stern plate with its lamps and hitch; then the deck: rear part, step, fore part
    if front: out += sym([(439, 97), (490, 64), (490, 64, -9), (484, 56, -23)], S3)
    else:
        x, y = at(23, 0, -15)
        out += sym([(26, 102), (23, 102), (23, 102, -20), (23, 92, -31)], S3) + both(D(x - 84, y - 10, x - 42, y + 11, '#8a8a8a', 3) + E(x - 73, y, 7, 7, RED, False) + E(x - 53, y, 7, 7, RED, False)) + D(x - 22, y - 5, x + 22, y + 9, K1, 3)
    out += sym([(23, 102), (379, 102), (439, 97), (490, 64)], W1) + sym([(23, 102), (270, 102)], W2) + sym([(269, 102), (277, 102), (283, 66)], W3)
    # from behind, the shelter would cut into the ring: there the ring stands 5 px further forward and the shelter is 8 px lower
    out += (E(*at(351.5), 43.5, 43.5, W3) if front else E(*at(358), 42, 42, W3)) + sym([(414, 60), (462, 48)], W3) + sym([(418, 55), (457, 45)], W1)
    y0, y1 = rows(468, 490)
    out += both(D(200, y0, 224, y1, '#a8a8a8') + E(212, (y0 + y1) / 2, 9, 4.5, '#fbfbf4', False))
    masts = both(mast(256 - 57, at(66)[1]))
    # shelter: square base 13 high, on it the cover, 37 high to the roof
    h = 50 if front else 42
    y0, y1 = rows(87.5, 261.5)
    r0, r1 = rows(97, 251)
    room = (B(256 - 75, y0 - 13, 256 + 75, y1 - 13, W3) + B(256 - 75, y1 - 13, 256 + 75, y1, S3)
            + round_box(256 - 69, r0 - h - 4, 256 + 69, r1 - 13, 30, S1) + round_box(256 - 65, r0 - h, 256 + 65, r1 - 13, 27, S2) + round_box(256 - 65, r0 - h, 256 + 65, r1 - h, 27, (W1, W2)))
    return out + (masts + room if front else room + masts)
def mast(x, y):    # antenna on the left: pole on its foot, crossbar, upright rod with a brace; the pair always faces the viewer, as from the end it would be a mere stick
    return D(x - 4, y - 72, x + 4, y, K1) + D(x - 42, y - 76, x + 42, y - 68, K1) + D(x - 3.5, y - 104, x + 3.5, y - 72, K1) + P([(x - 3.5, y - 104), (x + 3.5, y - 104), (x - 26, y - 70), (x - 36, y - 70)], K1, False) + D(x - 11, y - 8, x + 11, y + 7, K2, 3)
VIEWS['FieldCommandVehicle'] = {s: [command(s)] for s in ('south', 'north')}

# ---------------------------------------------------------------- Type 59: the medium tank on the frame of DMS's Krepost (huge round turret in front, box hull behind it, side plates, two legs)
# The east picture is the author's own: Krita/Mech_Type59Mech_east.kra, exported by walker_east.py. It is not drawn here, so nothing here overwrites it.
# South and north are that picture turned a quarter. A point is (x, w, up): x = its x in the east picture (stern 77, turret front 443), w = px from the centre line, + on the machine's right, up = px above the deck; lengths at SHORT.
# In the east picture it stands at y = 210 + w - up. So the camera box, 41 px under the centre line there, sits on the turret's right cheek, and the head lamp further out on the same side.
# Two blocks have outlines, as there: legs, hull with turret. The gun is not drawn: the machine carries its weapon as an item.
DRAW['Type59Mech'], LINE['Type59Mech'] = 3.7, 6
SHORT, REAR, EGG = .86, 219, .95                                # REAR: x of the turret's back; EGG: its size against the points below
SHELL = [(103 - 103 * cos(pi * i / 24), 109 * sin(pi * i / 24)) for i in range(12)] + [(103 + 133 * t, 109 * max(0, 1 - t ** 2) ** .62) for t in (sin(pi * i / 32) for i in range(17))]    # half of the turret's foot: (distance from its back, half width)
def type59(side):
    front = side == 'south'
    at = (lambda x, w=0, up=0: (256 - w, 7 + x * SHORT - up)) if front else (lambda x, w=0, up=0: (256 + w, 86 + (443 - x) * SHORT - up))
    def Q(p, fill, paint=True): return P([at(*q) for q in p], fill, paint)
    def sym(p, fill, paint=True): return Q(p + [(q[0], -q[1]) + tuple(q[2:]) for q in p[::-1]], fill, paint)
    def two(p, fill, paint=True): return Q(p, fill, paint) + Q([(q[0], -q[1]) + tuple(q[2:]) for q in p], fill, paint)
    def R(x0, w0, x1, w1, fill, paint=True, up=0): return Q([(x0, w0, up), (x1, w0, up), (x1, w1, up), (x0, w1, up)], fill, paint)
    def bar(x0, w0, x1, w1, width, fill, up=0): return limb(*at(x0, w0, up), *at(x1, w1, up), width, width, fill)
    def disc(x, w, r, fill, up=0): return E(*at(x, w, up), r, r * .92, fill)
    long = lambda rear, fore: (rear, fore) if front else (fore, rear)
    return [legs59(front, at, Q, long), hull59(front, at, Q, two, R, bar, disc, long) + tower59(front, at, Q, sym, R, bar, disc, long)]
def shoes(x0, x1, y, d, n):                                     # n track shoes under an edge, d deep, with dark gaps between them
    w = (x1 - x0) / n
    return D(x0, y - 3, x1, y + d * .7, HOLE) + sum((D(x0 + w * (i + .1), y - 3, x0 + w * (i + .9), y + d, PAD) for i in range(n)), [])
def legs59(front, at, Q, long, hip=-9, out_by=5):
    """One leg by its corners in the east picture: a cover sloping down to the toe, and under its edge the side face. Both stand apart: moved out by hip px (less than 0: in), then turned toes outward by out_by degrees about the hip."""
    L0, L1, L2 = 66, 135, 142                                   # inner edge, outer edge of the cover, foot of the side face
    top, foot = ((143, -27), (237, -44), (364, -86)), ((140, -44), (156, -70), (192, -75), (299, -113), (359, -110), (373, -99))
    out = []
    if front: out = shoes(256 - L2 + 2, 256 - L0, 7 + 359 * SHORT + 110, 9, 5)
    out += Q([(x, L1, u) for x, u in top] + [(x, L2, u) for x, u in foot[::-1]] + [(156, L0, -70), (143, L0, -27)], A5) + Q([(364, L0, -86), (364, L1, -86), (373, L2, -99), (359, L2 - 2, -110), (359, L0, -110)], A5)    # plain ground, so no gap opens where shaded faces meet
    out += Q([(x, L1, u) for x, u in top] + [(x, L2, u) for x, u in foot[::-1]], long(A6, A4))
    if front:    # toe: blunt front face with the prong of the east picture on it
        out += Q([(364, L0, -86), (364, L1, -86), (373, L2, -99), (359, L2 - 2, -110), (359, L0, -110)], (A4, A5))
    else:        # heel, seen from behind
        out += Q([(143, L0, -27), (143, L1, -27), (140, L2, -44), (156, L2, -70), (156, L0, -70)], (A5, A6)) + Q([(142, L0 + 32, -44), (142, L1, -44), (143, L1, -50), (143, L0 + 32, -50)], A7)
    out += Q([(x, L1, u) for x, u in top] + [(x, L0, u) for x, u in top[::-1]], long(A6, A2))
    if front:    # toe plate with its two ribs
        out += Q([(324, L0, -73), (324, L1, -73), (364, L1, -86), (364, L0, -86)], (A3, A5))
        for w in (89, 112): out += limb(256 - w, 7 + 335 * SHORT + 77, 256 - w, 7 + 357 * SHORT + 83, 7, 7, A6)
        out += Q([(364, 86, -86), (364, 115, -86), (372, 107, -92), (372, 94, -92)], A6)
    (cx, cy), s = at(143, (L0 + L1) / 2, -27), -1 if front else 1    # this leg is on the left of the south view, on the right of the north view; the toe is below the hip there, above it here
    c, d = cos(radians(out_by)), sin(radians(out_by))
    out = [([(cx + (x - cx) * c - (y - cy) * d + s * hip, cy + (x - cx) * d + (y - cy) * c) for x, y in p], f, k) for p, f, k in out]
    return both(out)
def hull59(front, at, Q, two, R, bar, disc, long):
    out, OUT, IN = [], 94, 62                                   # half widths over the fenders, of the deck between them
    if not front:                                               # stern face under the drums
        y = at(106)[1]
        out += P([(174, y), (338, y), (338, y + 38), (328, y + 47), (184, y + 47), (174, y + 38)], A6) + P([(174, y), (338, y), (338, y + 38), (328, y + 47), (184, y + 47), (174, y + 38)], (A5, A6)) + sum((D(x - 7, y + 34, x + 7, y + 41, RED) for x in (200, 312)), [])
    # three pointed plates a side, hung from the fender and spread outward; the middle one is the longest and has a crease
    lean = lambda down: OUT + down * .56
    def plate(x0, x1, square, point, fill): return two([(x0, OUT - 4), (x1, OUT - 4), (x1, OUT), (x1, lean(square), -square), ((x0 + x1) / 2, lean(point), -point), (x0, lean(square), -square), (x0, OUT)], fill)
    out += two([(111, OUT - 4), (274, OUT - 4), (274, OUT), (274, lean(14), -14), (111, lean(14), -14), (111, OUT)], A7)    # what shows between them
    for x0, x1, square, point in ((111, 165, 14, 27), (224, 274, 14, 27), (168, 222, 36, 48)):
        out += plate(x0, x1, square, point, A5) + two([(x0, lean(square), -square), (x1, lean(square), -square), ((x0 + x1) / 2, lean(point), -point)], A6)
    out += two([(168, lean(23), -23), (222, lean(23), -23), (222, lean(27), -27), (168, lean(27), -27)], A6)
    # deck; right fender: fuel cells with the pressed cross; left fender: ribbed box, exhaust louvre, stowage box
    out += R(106, -OUT, 330, OUT, A3)
    for x0, x1 in ((112, 164), (170, 222)):
        c, w = (x0 + x1) / 2, 78
        out += R(x0, IN + 3, x1, OUT - 3, A2) + bar(x0 + 10, w - 8, x1 - 10, w + 8, 4, A4) + bar(x0 + 10, w + 8, x1 - 10, w - 8, 4, A4) + disc(c, w, 6, A4)
    out += R(112, 3 - OUT, 160, -IN - 3, A2) + R(120, 11 - OUT, 152, -IN - 11, A4) + R(166, 3 - OUT, 196, -IN - 3, A5) + sum((R(x, 5 - OUT, x + 4, -IN - 5, A7) for x in (170, 179, 188)), []) + R(202, 3 - OUT, 244, -IN - 3, A2)
    # engine deck: louvres in two halves, access plate, the turret's shadow
    out += R(118, -IN + 6, 170, IN - 6, A4) + sum((R(x, w0, x + 6, w1, A7) for x in (123, 133, 143, 153, 162) for w0, w1 in ((-51, -4), (4, 51))), [])
    out += R(178, -44, 224, 44, A2) + sum((disc(x, w, 3, A5) for x in (184, 218) for w in (-37, 37)), []) + R(226, -IN, 262, IN, A5)
    # two fuel drums across the stern
    for s in (1, -1): out += R(77, s * 5, 107, s * 88, long(A5, A2)) + sum((R(77, s * w, 107, s * (w + 5), A5) for w in (28, 62)), [])
    return out
def tower59(front, at, Q, sym, R, bar, disc, long):
    egg = SHELL + [(d, -w) for d, w in SHELL[-2:0:-1]]
    def level(k, up, fill): return Q([(REAR + EGG * (100 + (d - 100) * k), EGG * w * k, up) for d, w in egg], fill)      # the shell cut at a height: k = size there
    T = lambda d: REAR + EGG * d
    def drum(x, w, r, h, up):                                   # upright cylinder
        cx, cy = at(x, w, up)
        return E(cx, cy, r, r * .92, A6) + B(cx - r, cy - h, cx + r, cy, A6), (cx, cy - h, r, r * .92)
    out = []
    if front:    # under the turret's front: hull nose, head lamp at its right edge
        out += level(.9, -29, A6)
        x, y = at(386, 80, -19)
        out += B(x - 9, y - 24, x + 14, y, A6) + E(x, y, 12.5, 11.5, A5) + E(x, y + 2, 9.5, 8.5, A2)
    # camera box on the turret's right cheek; from behind only its front edge shows past the shell
    box = [(395, 66), (415, 66), (436, 55), (436, 27), (415, 16), (395, 16)]
    if front:
        drop = lambda a, b, fill: Q([a, b, b + (-24,), a + (-24,)], fill)
        out += drop(box[1], box[2], A6) + drop(box[3], box[4], A6) + drop(box[2], box[3], A5) + Q(box, A4) + E(*at(436, 41, -12), 8.5, 8.5, HOLE, False)
    else: out += Q(box, A4)
    out += level(1, 0, A5) + level(.95, 6, A4) + level(.86, 13, long(A3, A2))
    for s in (1, -1): out += bar(T(62), s * 90, T(98), s * 94, 4, A6, 4) + bar(T(112), s * 93, T(168), s * 74, 4, A6, 4)      # handrails, two a side
    # roof: two plates on either side of the weld, hatches, ventilator, periscopes
    up = 21
    out += E(*at(310, 0, up), 65, 57, A2) + bar(248, 0, 353, 0, 3, A4, up)
    parts = []
    for x, w, r, h, lid, ring in ((295, 34, 26, 7, 19, A3), (297, -34, 26.5, 12, 20, A3), (344.5, 13, 12.5, 4, 0, A3), (340, -28, 7.5, 4, 0, A4), (334, 46, 7.5, 4, 0, A4)):
        wall, head = drum(x, w, r, h, up)
        p = wall + E(*head, ring) + (disc(x, w, lid, A2, up + h) if lid else [])
        if w == 34: p += R(274, 28, 281, 41, A6, True, up + 7)
        if w == -34 and front: p += D(head[0] - 9, head[1] + 26, head[0] + 9, head[1] + 34, HOLE)
        parts.append((at(x, w)[1], p))
    for _, p in sorted(parts, key=lambda t: t[0]): out += p
    return out
VIEWS['Type59Mech'] = {s: type59(s) for s in ('south', 'north')}
