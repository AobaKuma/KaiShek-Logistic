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

# ---------------------------------------------------------------- light dogge: the small wheel-legged quadruped with a round charge on its back
DRAW['LightDogge'], LINE['LightDogge'] = 1.2, 8
def tyre_end(x0, y0, x1, y1): return P(smooth([(x0 + 5, y0), (x1 - 5, y0), (x1, y0 + 8), (x1, y1 - 8), (x1 - 5, y1), (x0 + 5, y1), (x0, y1 - 8), (x0, y0 + 8)], 4), ('#404040', '#202020'), False)
def slot(x0, y0, x1, y1, w=11, fill=S3, paint=True): return limb(x0, y0, x1, y1, w, w, fill, paint)
# Dogge and walker carry one outline round the whole machine; the legs are short angular plates that belong to the hull, told apart by tone only.
def dog_leg(y):    # left leg seen from the front or back: an angular thigh plate leaning in, the wheel below it
    return (tyre_end(140, y + 66, 176, y + 134) + D(168, y + 66, 186, y + 100, K2) + P([(134, y + 22), (158, y), (208, y + 14), (208, y + 78), (184, y + 102), (142, y + 90)], S2)
            + P([(134, y + 22), (158, y), (186, y + 8), (178, y + 84), (142, y + 90)], W2) + slot(158, y + 28, 161, y + 62))
def drum(x, y, r):   # the charge: a black drum with a painted lid
    return E(x, y + 24, r, r * .8, K3, False) + D(x - r, y, x + r, y + 24, K3) + E(x, y, r, r * .8, K1, False) + E(x, y, r * .86, r * .68, K2, False) + E(x, y + 3, r * .56, r * .44, S2) + E(x, y - 2, r * .56, r * .44, W2) + E(x, y - 5, r * .24, r * .18, W1)
dog_back = P([(214, 112), (298, 112), (308, 126), (308, 344), (204, 344), (204, 126)], W3) + P([(218, 118), (294, 118), (300, 130), (300, 336), (212, 336), (212, 130)], W2)
def charge(y): return drum(256, y, 72)
VIEWS['LightDogge'] = {
    'south': [dog_leg(134) + flip(dog_leg(134)) + dog_back + dog_leg(280) + flip(dog_leg(280))
              + P([(204, 316), (308, 316), (314, 344), (300, 402), (212, 402), (198, 344)], S1) + P([(208, 316), (304, 316), (308, 344), (298, 362), (214, 362), (204, 344)], W1) + D(220, 368, 292, 392, K3, 6) + E(240, 380, 7, 7, GLASS, False) + E(272, 380, 7, 7, GLASS, False)
              + D(222, 126, 290, 160, K2, 4) + charge(206) + D(218, 276, 294, 302, K1, 4) + D(218, 296, 294, 312, K3) + D(274, 264, 292, 282, K2, 4) + both(slot(222, 336, 236, 336))],
    'north': [dog_leg(126) + flip(dog_leg(126)) + P([(222, 84), (290, 84), (302, 104), (302, 130), (210, 130), (210, 104)], W1) + dog_back + dog_leg(280) + flip(dog_leg(280))
              + P([(204, 320), (308, 320), (298, 392), (214, 392)], S1) + P([(208, 320), (304, 320), (301, 344), (211, 344)], W2) + D(228, 354, 284, 380, K2, 5) + E(256, 367, 6, 6, RED, False)
              + D(218, 118, 294, 146, K1, 4) + D(220, 106, 238, 126, K2, 4) + charge(206) + D(222, 276, 290, 298, K1, 4) + D(222, 292, 290, 308, K3)],
}
def dog_wheel(x, y, r=33): return E(x, y, r, r, '#262626', False) + E(x, y, r * .84, r * .84, '#343434', False) + E(x, y, r * .5, r * .5, S3) + E(x, y, r * .2, r * .2, K2, False)
def dog_side(x):   # near leg from the side: thigh plate swept back, short shin forward to the wheel
    return (dog_wheel(x + 6, 372) + P([(x - 52, 316), (x - 16, 300), (x + 20, 360), (x + 4, 382), (x - 14, 372)], S3)
            + P([(x - 40, 226), (x + 14, 212), (x + 44, 240), (x + 34, 276), (x - 14, 332), (x - 50, 326), (x - 62, 290)], S1) + P([(x - 40, 226), (x + 14, 212), (x + 30, 228), (x - 24, 300), (x - 62, 290)], W1)
            + slot(x - 36, 274, x - 20, 252, 12))
VIEWS['LightDogge']['east'] = [P([(94, 204), (106, 186), (410, 186), (442, 200), (464, 228), (456, 262), (424, 284), (330, 284), (268, 302), (208, 284), (112, 284), (94, 262)], S1)
              + P([(94, 204), (106, 186), (410, 186), (442, 200), (458, 220), (420, 234), (94, 234)], W2) + P([(410, 186), (442, 200), (458, 220), (420, 234), (404, 210)], W1)
              + P([(432, 236), (462, 230), (456, 260), (434, 268)], K3, False) + E(448, 248, 6, 8, GLASS, False) + slot(236, 256, 288, 256, 13, K2, False) + sum((E(242 + 20 * k, 256, 4, 4, W3) for k in range(3)), [])
              + D(118, 156, 176, 196, K1, 4) + D(118, 184, 176, 200, K3) + D(330, 156, 402, 196, K1, 4) + D(330, 184, 402, 200, K3) + D(376, 138, 396, 158, K2, 4)
              + E(252, 176, 92, 24, K3, False) + D(160, 138, 344, 176, K2) + E(252, 138, 92, 26, K1, False) + E(252, 135, 76, 20, K2, False) + E(252, 132, 52, 14, S2) + E(252, 128, 52, 14, W2) + E(252, 122, 20, 7, W1)
              + dog_side(166) + dog_side(362)]

# ---------------------------------------------------------------- machinegun walker: a low hull, a gun ring on its back, six legs spread out
DRAW['MGWalker'], LINE['MGWalker'] = 1.75, 9
def spider(x, y, angle, thigh=74, shin=74):
    """One leg from (x, y); angle in degrees, 0 to the right, 90 to the viewer. Height is squashed as the camera looks down."""
    c, s = cos(radians(angle)), sin(radians(angle))
    q = lambda along, off: (x + along * c - off * s, y + .84 * (along * s + off * c) + (max(0, along - thigh) * .16))
    end = thigh + shin
    return (P([q(thigh - 10, -17), q(end - 10, -11), q(end, -4), q(end - 4, 8), q(thigh - 10, 17)], K1, False) + P([q(thigh - 10, 3), q(end - 8, 1), q(end - 4, 8), q(thigh - 10, 17)], K3, False)
            + P([q(-14, -27), q(thigh - 22, -27), q(thigh + 8, -13), q(thigh + 8, 13), q(thigh - 22, 27), q(-14, 27)], S2) + P([q(-14, -27), q(thigh - 22, -27), q(thigh + 8, -13), q(thigh - 4, 3), q(thigh - 26, 9), q(-14, 9)], W2)
            + P([q(14, -13), q(thigh - 28, -13), q(thigh - 28, -3), q(14, -3)], S3))
def ring(x, y): return E(x, y + 7, 52, 45, S2) + E(x, y, 52, 45, W3) + E(x, y, 35, 30, K2, False) + E(x, y, 20, 17, K1, False)
hexa_hull = P([(214, 108), (298, 108), (332, 150), (332, 306), (306, 356), (206, 356), (180, 306), (180, 150)], S1) + P([(220, 116), (292, 116), (318, 154), (318, 300), (296, 344), (216, 344), (194, 300), (194, 154)], W2)
VIEWS['MGWalker'] = {
    'south': [g for a, y in ((-34, 168), (8, 236), (48, 300)) for g in (spider(322, y, a), flip(spider(322, y, a)))] + [
              hexa_hull + P([(206, 344), (306, 344), (296, 390), (216, 390)], S2) + D(218, 352, 294, 378, K3, 6) + E(247, 365, 8, 8, GLASS, False) + E(265, 365, 8, 8, GLASS, False)
              + ring(256, 212) + both(slot(212, 290, 212, 324)) + both(slot(222, 134, 236, 134))],
    'north': [g for a, y in ((-48, 176), (-8, 240), (34, 304)) for g in (spider(322, y, a), flip(spider(322, y, a)))] + [
              B(224, 84, 288, 124, S1, c=8) + B(230, 88, 282, 112, W1, c=4) + hexa_hull + P([(206, 344), (306, 344), (296, 382), (216, 382)], S2) + slots(230, 352, 282, 374, 3)
              + ring(256, 212) + B(214, 276, 298, 332, W1, c=5) + D(236, 296, 276, 308, K1, 3) + both(E(214, 362, 5, 5, RED, False))],
    'east': [darker(spider(x, 196, a, 60, 66), .84) for x, a in ((164, -128), (252, -88), (338, -50))] + [
              P([(116, 178), (146, 148), (352, 148), (400, 176), (410, 206), (410, 252), (116, 252)], W2) + P([(116, 252), (410, 252), (398, 292), (366, 304), (146, 304), (116, 282)], S1)
              + B(396, 196, 432, 236, W1, c=6) + P([(396, 236), (432, 236), (426, 266), (396, 266)], S2) + D(414, 212, 432, 254, K3, 3) + E(425, 225, 5, 7, GLASS, False) + E(425, 241, 5, 7, GLASS, False)
              + ring(256, 212) + B(132, 176, 186, 236, W1, c=5) + slot(300, 168, 342, 168) + slot(150, 276, 176, 276, 13, K2, False)]
             + [spider(x, 292, a, 58, 88) for x, a in ((160, 128), (252, 92), (344, 54))],
}

VIEWS['MGWalker'] = {k: [sum(v, [])] for k, v in VIEWS['MGWalker'].items()}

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

# ---------------------------------------------------------------- field command vehicle: after the 8x8 light ECM & recon UGV (flat deck with notched skirts, tall round-cornered shelter, wedge nose)
# Drawn like the mod's other wheeled chassis: seen from high up, so the roof fills the side view too; a narrow dark side, near-black tyres tucked under it, bare metal underneath.
DRAW['FieldCommandVehicle'], LINE['FieldCommandVehicle'] = 3.2, 8
def tyre(x, y, rx=45, ry=36): return D(x - rx, y - 34, x + rx, y, '#1e1e1e') + E(x, y, rx, ry, '#1e1e1e', False) + E(x, y - 1, rx * .93, ry * .8, '#2c2c2c', False) + E(x, y, 21, 11, '#6a6a6a', False) + E(x, y, 14, 7, '#8a8a8a', False) + E(x, y, 5, 3, K2, False)
def mast(x, y, h, half=50):    # the antenna array on the rear deck: a T with upright rods
    rod = half - 3.5
    return D(x - 4, y - h, x + 4, y, K1) + D(x - half, y - h - 4, x + half, y - h + 4, K1) + sum((D(x - half + i * rod, y - h - 32, x - half + 7 + i * rod, y - h, K1) for i in range(3)), []) + D(x - 11, y - 6, x + 11, y + 9, K2, 3)
def round_box(x0, y0, x1, y1, r, fill): return P([(cx + r * cos(t), cy + r * sin(t)) for cx, cy, a in ((x1 - r, y1 - r, 0), (x0 + r, y1 - r, 1), (x0 + r, y0 + r, 2), (x1 - r, y0 + r, 3)) for t in ((a + i / 8) * pi / 2 for i in range(9))], fill)
def shelter(x0, y, x1, depth):    # square base, then the tall cover: its roof, with the near face below
    return (B(x0, y + 34, x1, y + depth + 58, W3) + B(x0, y + depth + 58, x1, y + depth + 74, S3)
            + round_box(x0 + 7, y - 5, x1 - 7, y + depth + 44, 36, S1) + round_box(x0 + 12, y, x1 - 12, y + depth + 44, 32, S2) + round_box(x0 + 12, y, x1 - 12, y + depth, 32, ((W1, W2))))
def tail_lamp(x, y): return D(x - 21, y - 12, x + 21, y + 14, '#8a8a8a', 3) + E(x - 10, y, 7, 7, RED, False) + E(x + 10, y, 7, 7, RED, False)
def tyres(*ys): return [tyre_end(122, y, 166, y + 78) + flip(tyre_end(122, y, 166, y + 78)) for y in ys]
VIEWS['FieldCommandVehicle'] = {
    'south': [mast(256, 100, 46)] + tyres(74, 166, 266) + [tyre_end(122, 370, 170, 462) + flip(tyre_end(122, 370, 170, 462)) + D(166, 410, 346, 440, K2) + D(236, 430, 276, 452, K1, 3),
              P([(138, 56), (374, 56), (374, 352), (346, 420), (166, 420), (138, 352)], S1) + P([(148, 56), (364, 56), (364, 350), (340, 402), (172, 402), (148, 350)], W1) + P([(172, 402), (340, 402), (346, 420), (166, 420)], S3)
              + B(148, 56, 364, 112, W2) + P([(148, 340), (364, 340), (364, 350), (322, 356), (190, 356), (148, 350)], W3) + P([(200, 364), (312, 364), (306, 392), (206, 392)], W3) + P([(205, 368), (307, 368), (302, 388), (210, 388)], W1)
              + D(168, 372, 192, 386, '#a8a8a8') + D(320, 372, 344, 386, '#a8a8a8') + both(E(180, 379, 9, 4, '#fbfbf4', False))
              + shelter(164, 104, 348, 144)],
    'north': tyres(58, 158, 258) + [tyre_end(122, 366, 170, 458) + flip(tyre_end(122, 366, 170, 458)) + D(166, 410, 346, 438, K2) + D(226, 430, 286, 446, K1, 3),
              P([(166, 32), (346, 32), (374, 98), (374, 412), (138, 412), (138, 98)], S1) + P([(172, 38), (340, 38), (364, 98), (364, 396), (148, 396), (148, 98)], W1) + B(138, 396, 374, 416, S3)
              + P([(190, 92), (322, 92), (364, 98), (364, 108), (148, 108), (148, 98)], W3) + P([(206, 50), (306, 50), (312, 80), (200, 80)], W3) + P([(210, 54), (302, 54), (307, 76), (205, 76)], W1) + B(148, 340, 364, 396, W2)
              + shelter(164, 118, 348, 144), tail_lamp(180, 432) + tail_lamp(332, 432), mast(256, 380, 40)],
    'east': [sum((tyre(x, 384) for x in (78, 180, 288, 390)), []) + D(50, 352, 430, 372, K2),
              P([(24, 130), (380, 130), (440, 138), (490, 172), (490, 298), (440, 336), (440, 352), (378, 352), (364, 366), (314, 366), (300, 352), (274, 352), (260, 366), (208, 366), (194, 352), (168, 352), (154, 366), (104, 366), (90, 352), (24, 352)], S3)
              + P([(24, 130), (380, 130), (440, 138), (490, 172), (490, 298), (440, 330), (380, 334), (24, 334)], W1) + B(24, 130, 138, 334, W2) + P([(372, 130), (380, 130), (386, 166), (386, 298), (380, 334), (372, 334)], W3)
              + P([(404, 174), (452, 186), (452, 282), (404, 294)], W3) + P([(408, 179), (447, 189), (447, 279), (408, 289)], W1)
              + D(464, 176, 486, 200, '#a8a8a8') + D(464, 270, 486, 294, '#a8a8a8') + E(475, 188, 5, 9, '#fbfbf4', False) + E(475, 282, 5, 9, '#fbfbf4', False)
              + shelter(148, 74, 356, 156), mast(86, 262, 70, 42)],
}
