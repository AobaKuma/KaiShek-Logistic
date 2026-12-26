"""The army's Level A protective suit: gas-tight, worn over the air cylinder. One garment that covers the head too, so every picture holds the
hood and the body of one body type (5 x 3 tiles). The window is a hole: the game draws, from below, the hood's inside (HazmatHood), the pawn's own
head, the suit and the glass (HazmatGlass), so the face shows. Glass is a picture of its own because the game's shader for clothes drops pixels
that are half clear. Row 3: the item, the hood's inside from the front and the side, the glass from the front and the side.

Run krita_common.py, krita_apparel.py and this file in Krita, then flush() in a second call, then apparel_slice.py hazmat, which cuts the
windows out where Hazmat_sheet_glass.png is black.
Shapes from the photos: a hood in one piece with the shoulders, wider than the head; a tall window, flat on top and narrowing
to a tongue on the chest; the zip under its flap down the wearer's right side, only a thin seam in the middle; red valves on the right of the hood
and under the hump, one with a white patch on the shoulder; wide sleeves (gloves, their red rings and the boots are left out on purpose); the cylinder inside the suit makes a big sack on the back,
from the hood to below the waist.
The light and shade are the hazard suit of Dead Man's Switch: flat facets, broad bands for seams, cloth hanging loose to the ground, no legs.
"""
LIT, SUIT, DARK, BAND, DEEP = '#747962', '#61654f', '#505442', '#454838', '#383b2e'
PATCH, FLAP = '#979b86', '#6c715b'      # the real patch is white, but that looks like an eye at game size
GLASS, SHINE, INSIDE, INSIDE_LOW, RED = '#6d8792', '#dbe6ea', '#1f2422', '#33372c', '#cf4a30'
CLEAR, GLINT = .16, .5       # how solid the glass and its reflections are
# half width of the hanging suit at each height, sleeves included; the hood is the same on every body
HANG = {'Male':   [(84, 176), (120, 212), (138, 252), (142, 296), (142, 350), (134, 410), (116, 462), (60, 484), (0, 490)],
        'Female': [(84, 176), (118, 212), (131, 250), (131, 296), (136, 350), (138, 410), (118, 460), (60, 484), (0, 489)],
        'Thin':   [(84, 176), (117, 212), (127, 250), (126, 300), (124, 360), (118, 420), (102, 464), (52, 483), (0, 487)],
        'Fat':    [(84, 176), (124, 206), (152, 244), (169, 292), (178, 345), (174, 408), (142, 458), (72, 485), (0, 491)],
        'Hulk':   [(84, 172), (130, 200), (161, 238), (168, 280), (158, 340), (138, 420), (120, 472), (64, 497), (0, 501)]}
# the same facing right: back and front border at each height
SIDE = {'Male':   [(150, 350, 210), (134, 358, 290), (124, 350, 370), (118, 336, 440), (128, 322, 480), (220, 220, 495)],
        'Female': [(156, 348, 210), (142, 348, 290), (104, 344, 370), (98, 334, 420), (130, 318, 474), (220, 220, 492)],
        'Thin':   [(158, 342, 210), (142, 344, 290), (128, 332, 370), (120, 318, 440), (130, 304, 474), (214, 214, 489)],
        'Fat':    [(136, 366, 210), (98, 402, 290), (82, 414, 360), (92, 404, 420), (134, 354, 476), (244, 244, 494)],
        'Hulk':   [(140, 372, 210), (112, 394, 270), (110, 378, 350), (106, 348, 430), (122, 326, 484), (226, 226, 499)]}
GID = [0]


def grow(p, d):
    p = [a for a, b in zip(p, p[1:] + p[:1]) if math.hypot(a[0] - b[0], a[1] - b[1]) > .01]
    way = 1 if sum(a[0] * b[1] - b[0] * a[1] for a, b in zip(p, p[1:] + p[:1])) > 0 else -1
    out = []
    for i, b in enumerate(p):
        a, c = p[i - 4], p[(i + 4) % len(p)]
        x, y = c[0] - a[0], c[1] - a[1]; n = math.hypot(x, y) or 1
        out.append((b[0] + way * d * y / n, b[1] - way * d * x / n))
    return out
def down(p, top, bottom, x1=0, y1=1):
    """A polygon shaded from one end to the other."""
    GID[0] += 1
    return ('<defs><linearGradient id="hz%d" x1="0" y1="0" x2="%g" y2="%g"><stop offset="0" stop-color="%s"/><stop offset="1" stop-color="%s"/></linearGradient></defs>'
            '<polygon points="%s" fill="url(#hz%d)"/>') % (GID[0], x1, y1, top, bottom, pts(p), GID[0])
def band(p, color=BAND, w=17): return '<polyline points="%s" fill="none" stroke="%s" stroke-width="%g" stroke-linejoin="round"/>' % (pts(p), color, w)
def dash(x0, y0, x1, y1, color=BAND, w=13): return '<line x1="%g" y1="%g" x2="%g" y2="%g" stroke="%s" stroke-width="%g" stroke-linecap="round"/>' % (x0, y0, x1, y1, color, w)
def dot(x, y, r, color): return '<circle cx="%g" cy="%g" r="%g" fill="%s"/>' % (x, y, r, color)
def mirror(p): return [(512 - x, y) for x, y in p][::-1]
def both(p): return [(512 - x, y) for x, y in p[::-1] if x != 256] + p      # p runs down the right half
def two(f): return f(lambda p: p) + f(mirror)


def between(rows, y, i):
    for a, b in zip(rows, rows[1:]):
        if a[-1] <= y <= b[-1]: return a[i] + (y - a[-1]) * (b[i] - a[i]) / (b[-1] - a[-1])
    return rows[0][i] if y < rows[0][-1] else rows[-1][i]


def low(p, d): return [(x, y + d) for x, y in p]


# ---- front and back -------------------------------------------------------------------------------------------------------------------------
HOOD = smooth(both([(256, 24), (308, 26), (350, 46), (374, 90), (379, 160), (376, 226), (362, 278), (326, 320), (290, 334), (256, 337)]))
WINDOW = smooth(both([(256, 64), (318, 64), (338, 69), (345, 88), (344, 150), (338, 208), (322, 256), (298, 288), (256, 298)]))
GLINTS = [[(192, 78), (212, 74), (208, 140), (210, 206), (228, 268), (206, 236), (191, 150)], [(222, 73), (230, 73), (225, 140), (228, 206), (221, 206), (217, 140)]]


def arms(X, m):
    """One sleeve down the side, lit on its outside."""
    return (poly(m([X(.74, 262), X(1.12, 236), X(1.12, 424), X(.9, 392), X(.69, 330)]), LIT) + band(m([X(.7, 288), X(.68, 336), X(.74, 368)]), DEEP, 8))


def front(name, item=False):
    rows = HANG[name]; body = smooth(both([(256 + w, y) for w, y in rows]))
    X = lambda u, y: (256 + u * between(rows, y, 0), y)
    s = down(body, LIT, SUIT)
    s += two(lambda m: poly(m([X(.04, 340), X(.68, 288), X(.62, 346), X(.34, 384), X(.04, 366)]), SUIT))                       # slack folds of the chest
    s += poly(both([(256, 456), X(.3, 448), X(.56, 458), X(.8, 436), X(1.2, 426), X(1.2, 510), (256, 510)]), DARK)           # turned in at the ground
    s += two(lambda m: arms(X, m))
    s += band([(256, 330), (256, 510)], BAND, 7)
    flap = [X(-.66, 262), X(-.6, 330), X(-.5, 400), X(-.42, 462), (X(-.42, 462)[0], 510)]                                    # the zip under its flap
    s += band([(x + 13, y) for x, y in flap], DEEP, 9) + band(flap, FLAP, 24)
    s += poly(low(HOOD, 12), DARK) + poly(HOOD, SUIT)
    s += poly(both([(256, 24), (308, 26), (350, 46), (374, 90), (378, 140), (356, 128), (350, 70), (320, 50), (256, 48)]), LIT)
    s += two(lambda m: poly(m([(346, 232), (376, 200), (376, 226), (362, 278), (326, 320), (290, 334), (296, 306)]), DARK))
    s += two(lambda m: poly(m([(286, 26), (308, 26), (350, 46), (330, 52), (300, 44)]), SUIT)) + poly([(222, 26), (244, 25), (268, 50), (238, 50)], SUIT)   # the crown, crumpled
    s += poly(grow(WINDOW, 12), BAND)
    if item: s += down(WINDOW, '#2b3438', '#5f747d') + ''.join(poly(smooth(p), '#93a6ad') for p in GLINTS)
    return [body, HOOD], s, poly(WINDOW, '#000000')


def pane(window, glints):
    """The glass, lying a little over the rim so that no gap opens between the two."""
    see = lambda p, color, o: poly(p, color).replace('/>', ' fill-opacity="%g"/>' % o)
    return see(grow(window, 3), GLASS, CLEAR) + ''.join(see(smooth(p), SHINE, GLINT) for p in glints)


def back(name):
    rows = HANG[name]; body = smooth(both([(256 + w, y) for w, y in rows]))
    X = lambda u, y: (256 + u * between(rows, y, 0), y)
    hump = smooth(both([(256, 138), (322, 142), (360, 162), (372, 222), (368, 304), (346, 366), (314, 384), (256, 388)]))
    s = down(body, SUIT, DARK) + two(lambda m: arms(X, m))
    s += poly(both([(256, 430), X(.34, 418), X(.62, 436), X(.84, 422), X(1.2, 430), X(1.2, 454), X(.8, 448), X(.6, 464), X(.3, 442), (256, 456)]), SUIT)
    s += poly(low(HOOD, 12), DARK) + poly(HOOD, SUIT)
    s += poly(both([(256, 24), (308, 26), (350, 46), (374, 90), (378, 150), (346, 124), (318, 92), (256, 86)]), LIT)
    s += poly(low(hump, 13), DEEP) + poly(hump, SUIT)
    s += poly(both([(256, 138), (322, 142), (360, 162), (371, 214), (336, 188), (256, 182)]), LIT)                           # light on top of the hump
    s += poly(both([(256, 346), (306, 342), (346, 306), (370, 256), (368, 304), (346, 366), (314, 384), (256, 388)]), DARK)
    s += two(lambda m: band(m([(316, 188), (322, 262), (308, 340)]), BAND, 8))                                               # taped seams
    s += dot(334, 372, 11, RED) + dot(316, 112, 12, RED)                                                                                              # exhaust valve
    return [body, HOOD, hump], s, ''


# ---- facing right ---------------------------------------------------------------------------------------------------------------------------
HOOD_E = smooth([(236, 30), (290, 24), (346, 31), (383, 50), (397, 90), (402, 150), (400, 214), (392, 262), (374, 304), (338, 320), (294, 308), (236, 284), (182, 250), (160, 200), (156, 140), (170, 84), (198, 48)])
WINDOW_E = smooth([(376, 64), (326, 62), (280, 66), (263, 86), (260, 148), (268, 204), (288, 250), (316, 286), (344, 294), (366, 280), (384, 226), (392, 150), (388, 92)])
GLINTS_E = [[(282, 80), (297, 75), (289, 140), (294, 204), (314, 254), (288, 222), (275, 150)]]


def flank(name):
    rows = SIDE[name]; body = smooth([(b, y) for a, b, y in rows] + [(a, y) for a, b, y in rows[-2::-1]])
    X = lambda u, y: (between(rows, y, 0) + u * (between(rows, y, 1) - between(rows, y, 0)), y)
    hump = smooth([(200, 120), (150, 104), (100, 112), (66, 146), (46, 214), (44, 284), (62, 340), (104, 368), (156, 366), (194, 330), (208, 220)])
    x = X(.5, 366)[0]
    s = down(body, SUIT, LIT, 1, 0)
    s += poly([X(-.02, 330), X(.2, 340), X(.5, 296), X(1.02, 296), X(1, 210), X(0, 210)], DARK)                              # shade of the hood and the hump
    s += poly([X(-.1, 440), X(.3, 452), X(.62, 440), X(1.2, 452), X(1.2, 510), X(-.1, 510)], DARK)
    s += poly([X(.84, 330), X(1.02, 312), X(1.02, 400), X(.9, 420)], SUIT)
    s += poly(low(hump, 12), DEEP) + poly(hump, SUIT)
    s += poly([(47, 210), (66, 146), (100, 112), (150, 104), (200, 120), (202, 160), (146, 146), (104, 160), (78, 214)], LIT)
    s += poly([(44, 270), (84, 314), (140, 326), (204, 276), (194, 330), (156, 366), (104, 368), (62, 340)], DARK)
    s += band([(146, 150), (126, 236), (138, 324)], BAND, 8)                                                                 # taped seam
    flap = [X(.86, 262), X(.84, 340), X(.78, 410), (X(.78, 410)[0] - 2, 510)]                                                # the zip under its flap
    s += band([(a - 12, b) for a, b in flap], DEEP, 8) + band(flap, FLAP, 22)
    s += poly([(x - 32, 262), (x + 34, 262), (x + 40, 330), (x + 22, 404), (x - 14, 384), (x - 36, 330)], LIT) + band([(x - 35, 336), (x - 20, 376)], DEEP, 8)
    s += poly(low(HOOD_E, 12), DEEP) + poly(HOOD_E, SUIT)
    s += poly([(236, 30), (290, 24), (346, 31), (383, 50), (390, 66), (320, 47), (264, 56), (240, 96), (222, 112), (206, 160), (158, 160), (156, 140), (170, 84), (198, 48)], LIT)
    s += poly([(172, 226), (226, 246), (268, 246), (300, 292), (338, 312), (374, 304), (338, 320), (294, 308), (236, 284), (182, 250)], DARK)
    s += band([(262, 46), (238, 92), (234, 160), (244, 220), (272, 276)], BAND, 8)                                           # taped seam beside the window
    s += dot(198, 186, 12, RED) + dot(172, 346, 11, RED)
    s += '<ellipse cx="226" cy="312" rx="19" ry="13" fill="%s"/>' % PATCH + dot(226, 312, 8, DEEP)                         # the valve on the shoulder
    s += poly(grow(WINDOW_E, 12), BAND)
    return [body, HOOD_E, hump], s, poly(WINDOW_E, '#000000')


def inside(window):
    """The inside of the hood, seen round the head: just larger than the window, so that the suit covers its border."""
    x0, x1 = min(p[0] for p in window) - 4, max(p[0] for p in window) + 4
    return down(grow(window, 6), INSIDE, INSIDE_LOW) + poly(smooth([(x0 + 20, 262), ((x0 + x1) / 2, 246), (x1 - 12, 262), (x1 - 40, 292), ((x0 + x1) / 2, 302), (x0 + 50, 292)]), DARK)


worn, glass, trim = '', '', []
for c, name in enumerate(ORDER):
    for r, side in enumerate(SIDES):
        shapes, picture, clear = {'south': front, 'east': flank, 'north': back}[side](name)
        under = grow(Body(name, side).outer, -8)          # the pawn's own body, outline and all, must not show past the suit
        shapes, picture = shapes + [under], poly(grow(under, 3), DARK) + picture
        worn += put(c, r, picture); glass += put(c, r, clear) if clear else ''
        trim += [(moved(p, c, r), 255) for p in shapes]
shapes, picture, _ = front('Male', item=True)
S, CY = 1, 258
item, item_trim = put(0, 3, picture, scale=S, cy=CY), [(moved(p, 0, 3, S, CY), 255) for p in shapes]
lining = put(1, 3, inside(WINDOW)) + put(2, 3, inside(WINDOW_E))
panes = put(3, 3, pane(WINDOW, GLINTS)) + put(4, 3, pane(WINDOW_E, GLINTS_E))

whole = 'translate(0 0)'
doc, nodes = document('Hazmat', SHEET, [('Lining', lining, whole), ('Glass', panes, whole), ('Worn', [('Worn fill', worn, whole)], stroke_px(1.5), trim),
                                        ('Item', [('Item fill', item, whole)], stroke_px(1), item_trim), ('Mask windows', glass, whole)])
export(doc, nodes, ART + '/Krita/Hazmat_sheet.png')
export(doc, nodes, ART + '/Krita/Hazmat_sheet_glass.png', 'Mask')
save(doc, nodes, 'Hazmat')
