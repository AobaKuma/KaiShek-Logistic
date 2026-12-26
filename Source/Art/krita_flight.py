"""Air force flight suit (5 body types x 3 sides and the item) and flight helmet (visor; visor and oxygen mask), on one sheet.

Run krita_common.py, krita_apparel.py and this file in Krita, then flush() in a second call, then apparel_slice.py flight.
White parts are painted in game: the suit (orange for training, olive for combat) and the helmet's shell. The gear is not (mask).
The visor is solid on the item and half clear when worn, see TINT.
Seen on the photos: G-suit over belt and legs, open at the crotch and the seat; sage-green life preserver down the chest; blue-green
harness; national roundel on the sleeve. Helmet: round shell, dark visor with a trim, grey mask on side straps with a ribbed hose.
"""
SAGE, RIM, WEB, METAL = '#8f978c', '#353b35', '#5f7f7c', '#3b3f3e'
#         size of the gear, waist y, sleeve roundel y
FIT = {'Male': (1, 346, 282), 'Female': (.74, 303, 244), 'Thin': (.55, 336, 272), 'Fat': (1.25, 353, 262), 'Hulk': (1.35, 372, 262)}


def wrap(b, y, bow): return [b.at(i / 12, y + bow(i / 12)) for i in range(13)]
def tape(d, color, w): return '<path d="M%s" fill="none" stroke="%s" stroke-width="%g" stroke-linejoin="round"/>' % (' L'.join('%g %g' % p for p in d), color, w)
def rimmed(p, k, w=1): return tape(p + p[:2], RIM, 18 * w * k ** .5) + poly(p, SAGE) + tape(p + p[:2], RIM, 7 * w * k ** .5)  # the life preserver, with a dark edge (wide enough for a pixel in game)
def dot(x, y, r, color): return '<circle cx="%g" cy="%g" r="%g" fill="%s"/>' % (x, y, r, color)
def mirror(p): return [(512 - x, y) for x, y in p][::-1]
def both(f): return f(lambda p: p) + f(mirror)


def dim(p, side, gid):
    """The light of light(), as a shadow laid over cloth and gear alike."""
    if side == 'east':
        g = '<linearGradient id="%s" x1="0" y1="0" x2="1" y2="0"><stop offset="0" stop-color="#000000" stop-opacity="0.34"/><stop offset="0.36" stop-color="#000000" stop-opacity="0.34"/><stop offset="0.62" stop-color="#000000" stop-opacity="0"/><stop offset="1" stop-color="#000000" stop-opacity="0"/></linearGradient>' % gid
    else:
        a, z, s, r = (0, .34, .58, .66) if side == 'south' else (.3, 0, .55, .52)
        g = '<radialGradient id="%s" cx="0.5" cy="0.5" r="%g"><stop offset="0" stop-color="#000000" stop-opacity="%g"/><stop offset="%g" stop-color="#000000" stop-opacity="%g"/><stop offset="1" stop-color="#000000" stop-opacity="%g"/></radialGradient>' % (gid, r, a, s, a, z)
    return '<defs>%s</defs><polygon points="%s" fill="url(#%s)"/>' % (g, pts(p), gid)


def front(b, fit, rim=1):
    k, wy, ry = fit; cx = 256
    low, bottom = max(p[1] for p in b.neck), max(p[1] for p in b.cloth)
    mid = low + (wy - low) * .62; edge_ = min(min(p[0], 512 - p[0]) for p in b.cloth) - 3
    gear = both(lambda m: tape(m([(cx - 53 * k, low - 60 * k), (cx - 51 * k, wy)]), WEB, 9 * k)) + tape([(cx - 51 * k, mid), (cx + 51 * k, mid)], WEB, 9 * k)
    legs = lambda m: poly(m([(edge_, wy - 4), (cx, wy), (cx, wy + 22), (cx - 8 * k, wy + 24), (cx - 17 * k, bottom + 9), (edge_, bottom + 9)]), SAGE)
    gear += both(legs) + poly(corners(cx - 8 * k, mid - 7 * k, cx + 8 * k, mid + 7 * k), METAL)
    preserver = smooth([(cx - 38 * k, low - 58 * k), (cx - 36 * k, low), (cx - 35 * k, wy - 36 * k), (cx - 24 * k, wy - 20 * k), (cx - 13 * k, wy - 36 * k), (cx - 12 * k, low + 12 * k), (cx - 22 * k, low - 20 * k)])
    gear += both(lambda m: rimmed(m(preserver), k, rim))
    ink_ = seam([(cx, low + 2), (cx, mid - 8 * k)], .3, 4) + seam([(cx, mid + 8 * k), (cx, wy)], .3, 4)
    ink_ += seam(wrap(b, wy - 3, lambda u: 4 * math.sin(math.pi * u)), .32, 4) + seam(wrap(b, wy + 23, lambda u: 2 * math.sin(math.pi * u)), .22, 3.5)
    ink_ += both(lambda m: seam(m([(cx - 8 * k, wy + 24), (cx - 17 * k, bottom)]), .3, 3.5) + seam(m([(cx - 24 * k, wy + 32), (cx - 50 * k, bottom - 14)]), .34, 5 * k ** .5))
    return gear, ink_


def back(b, fit):
    k, wy, ry = fit; cx = 256
    top, bottom = min(p[1] for p in b.cloth), max(p[1] for p in b.cloth)
    join = top + (wy - top) * .55
    strap = lambda m: tape(m([(cx - 46 * k, top - 4), (cx - 14 * k, join), (cx - 14 * k, wy)]), WEB, 9 * k)
    gear = both(strap) + tape([(cx - 18 * k, join), (cx + 18 * k, join)], WEB, 9 * k)
    collar_ = [(cx - 56 * k, top - 8), (cx - 46 * k, top + 20 * k), (cx - 22 * k, top + 29 * k), (cx, top + 31 * k), (cx + 22 * k, top + 29 * k), (cx + 46 * k, top + 20 * k), (cx + 56 * k, top - 8)]
    gear += rimmed(collar_, k)
    gear += both(lambda m: poly(m([(0, wy - 4), (cx, wy), (cx, wy + 20), (cx - 22 * k, wy + 24), (cx - 30 * k, bottom + 9), (0, bottom + 9)]), SAGE))
    ink_ = seam(wrap(b, wy - 3, lambda u: 4 * math.sin(math.pi * u)), .32, 4) + seam([(cx, wy + 22), (cx, bottom)], .3)
    ink_ += both(lambda m: seam(m([(cx, wy + 21), (cx - 22 * k, wy + 24), (cx - 30 * k, bottom)]), .3, 3.5))
    return gear, ink_


def flank(b, fit):
    k, wy, ry = fit
    low, bottom = max(p[1] for p in b.neck), max(p[1] for p in b.cloth)
    slope = lambda u: 9 * u
    ys = [low + 4 + (wy - 16 * k - low - 4) * i / 6 for i in range(7)]
    neck = [p for p in b.neck if p[0] < b.neck[0][0] + (b.neck[-1][0] - b.neck[0][0]) * .8]
    chest = lambda y: max(.9, 1 - (9 * k ** .5 - 3) / (b.span(y)[1] - b.span(y)[0]))   # its dark rim reaches the outline: no sliver of cloth between
    # over the shoulder behind the neck, then down the chest
    preserver = [(x, y - 3) for x, y in neck] + curve([b.at(chest(y), y) for y in ys] + [b.at(.85, ys[-1] + 9 * k), b.at(.76, ys[-1] + 12 * k), b.at(.67, ys[-1] + 8 * k)] + [b.at(.62, y) for y in ys[::-1]], 4)
    rear = neck[0]
    preserver += [(rear[0] - 14 * k, rear[1] + 20 * k), (rear[0] - 20 * k, rear[1] - 4)]
    gear = tape([b.at(.5, ys[0] - 4), b.at(.5, ys[3]), b.at(.52, wy)], WEB, 9 * k)
    gear += poly([(0, wy - 4)] + [(512, wy + 7), (512, bottom + 9), (b.at(.26, bottom - 5)[0], bottom + 9)] + [b.at(.26, bottom - 5), b.at(.2, wy + 24), (0, wy + 21)], SAGE)
    gear += rimmed(preserver, k)
    x, y = b.at(.24, ry); r = 14 * k ** .6
    gear += dot(x, y, r, '#a8433a') + dot(x, y, r * .76, '#2f4f94') + dot(x, y, r * .4, '#e8e8e4')
    ink_ = seam(wrap(b, wy - 3, slope), .32, 4) + seam(wrap(b, wy + 21, slope), .22, 3.5)
    ink_ += seam([b.at(.2, wy + 24), b.at(.26, bottom - 5)], .3, 3.5) + seam([b.at(.66, wy + 34), b.at(.46, bottom - 16)], .34, 5 * k ** .5)
    ink_ += seam(curve([b.at(.4, ry - 24 * k), b.at(.44, ry), b.at(.42, ry + 26 * k), b.at(.37, wy - 8)]), .2, 4)
    return gear, ink_


# ---- helmet: (outline shapes, white shell, gear, shadows) for each side
VISOR, TRIM, RUBBER, MASK, MASK_DARK, HOSE = '#2f3336', '#4a4f52', '#54585a', '#8f9592', '#676d6b', '#7d8381'


def hose(path, w=22):
    """The ribbed oxygen hose along a few points, as (outline shape, picture)."""
    line_ = curve(path); shape = []
    for sgn in (1, -1):
        edge_ = []
        for i, p in enumerate(line_):
            a, c = line_[max(0, i - 1)], line_[min(len(line_) - 1, i + 1)]; n = math.hypot(c[0] - a[0], c[1] - a[1]) or 1
            edge_.append((p[0] - sgn * (c[1] - a[1]) / n * w / 2, p[1] + sgn * (c[0] - a[0]) / n * w / 2))
        shape += edge_[::sgn]
    ribs = ''.join(tape([shape[i], shape[-1 - i]], '#666c6a', 4) for i in range(3, len(line_) - 2, 4))
    return shape, poly(shape, HOSE) + ribs


def helmet_front(mask):
    shell = smooth([(256, 114), (314, 122), (356, 154), (378, 204), (382, 256), (374, 300), (358, 330), (338, 332), (328, 306), (328, 306), (316, 262), (256, 250), (196, 262), (184, 306), (184, 306), (174, 332), (154, 330), (138, 300), (130, 256), (134, 204), (156, 154), (198, 122)])
    visor = smooth([(256, 182), (312, 188), (350, 208), (364, 234), (358, 268), (334, 294), (298, 300), (272, 290), (256, 274), (240, 290), (214, 300), (178, 294), (154, 268), (148, 234), (162, 208), (200, 188)])
    shapes = [shell, visor]
    gear = both(lambda m: poly(m(smooth([(136, 218), (152, 214), (158, 256), (142, 262)])), RUBBER))
    top = ''
    if mask:
        body = smooth([(256, 268), (278, 288), (302, 304), (306, 326), (290, 350), (272, 364), (240, 364), (222, 350), (206, 326), (210, 304), (234, 288)])
        strap = smooth([(160, 296), (160, 296), (214, 306), (214, 334), (164, 318), (164, 318)])
        tube_, pic = hose([(256, 356), (258, 384), (272, 408), (294, 422)])
        shapes += [body, strap, mirror(strap), tube_]
        gear += pic + both(lambda m: poly(m(strap), RUBBER))
        top = poly(body, MASK) + poly(smooth([(256, 284), (270, 300), (268, 326), (256, 334), (244, 326), (242, 300)]), '#a3a9a6') + box(242, 338, 270, 356, MASK_DARK, 5) + both(lambda m: dot(*m([(221, 322)])[0], 8, MASK_DARK))
    gear += poly(visor, VISOR) + tape(visor[-40:] + visor[:41], TRIM, 7)
    gear += ''.join(poly(p, '#454a4e') for p in GLINTS['south']) + top
    marks = seam([(238, 118), (234, 178)], .16, 4) + seam([(274, 118), (278, 178)], .16, 4)
    return shapes, shell, gear, marks


def helmet_side(mask):
    shell = smooth([(262, 114), (312, 124), (350, 154), (370, 196), (360, 236), (326, 250), (318, 296), (300, 328), (264, 338), (218, 330), (178, 306), (146, 276), (128, 228), (142, 170), (190, 126)])
    visor = smooth([(340, 170), (368, 186), (386, 222), (390, 258), (378, 288), (352, 296), (324, 282), (304, 246), (304, 206), (318, 180)])
    shapes = [shell, visor]
    gear = ''
    top = ''
    if mask:
        body = smooth([(352, 280), (384, 280), (404, 304), (406, 332), (390, 356), (360, 362), (336, 346), (328, 318), (334, 294)])
        strap = smooth([(262, 292), (262, 292), (336, 300), (336, 330), (264, 314), (264, 314)])
        tube_, pic = hose([(374, 352), (374, 380), (362, 406), (342, 422)])
        shapes += [body, strap, tube_]
        gear += pic + poly(strap, RUBBER)
        top = poly(body, MASK) + poly(smooth([(376, 290), (392, 306), (394, 326), (380, 330), (368, 312)]), '#a3a9a6') + box(362, 338, 388, 356, MASK_DARK, 5) + dot(344, 318, 8, MASK_DARK)
    gear += poly(visor, VISOR) + tape(visor[-32:] + visor[:9], TRIM, 7)
    gear += ''.join(poly(p, '#454a4e') for p in GLINTS['east']) + dot(302, 226, 13, RUBBER) + dot(302, 226, 6, METAL)
    gear += box(250, 292, 276, 314, RUBBER, 5) + top
    marks = seam(curve([(224, 328), (214, 304), (226, 276), (256, 262), (288, 268), (312, 286)]), .2, 5) + seam(curve([(296, 122), (276, 170), (276, 222)]), .14, 4)
    return shapes, shell, gear, marks


def helmet_back(mask):
    shell = smooth([(256, 114), (314, 122), (356, 154), (378, 204), (382, 256), (370, 300), (340, 328), (256, 338), (172, 328), (142, 300), (130, 256), (134, 204), (156, 154), (198, 122)])
    knobs = both(lambda m: poly(m(smooth([(126, 214), (142, 210), (150, 250), (134, 258)])), RUBBER))
    marks = seam(curve([(150, 306), (200, 316), (256, 320), (312, 316), (362, 306)]), .24, 5) + seam([(238, 116), (232, 316)], .13, 4) + seam([(274, 116), (280, 316)], .13, 4)
    return [shell], shell, knobs, marks


GLINTS = {'south': [[(196, 206), (222, 200), (202, 276), (178, 270)], [(232, 198), (240, 197), (219, 280), (212, 279)]], 'east': [[(346, 188), (362, 194), (352, 280), (334, 274)]]}
TINT, GLINT = .42, .3        # how solid the visor and its reflections are when worn


def grow(p, d=4):
    """The polygon made d wider all round: fills reach in under the outline and one mask trims them all."""
    p = [a for a, b in zip(p, p[1:] + p[:1]) if math.hypot(a[0] - b[0], a[1] - b[1]) > .01]
    way = 1 if sum(a[0] * b[1] - b[0] * a[1] for a, b in zip(p, p[1:] + p[:1])) > 0 else -1
    out = []
    for a, b, c in zip(p[-1:] + p[:-1], p, p[1:] + p[:1]):
        x, y = c[0] - a[0], c[1] - a[1]; n = math.hypot(x, y) or 1
        out.append((b[0] + way * d * y / n, b[1] - way * d * x / n))
    return out


# Two groups. Worn: the suit on a body, with the outline of the vanilla bodies (uneven, none at the neck), a ring laid over the fills.
# Loose: the item and the helmets, outlined by Krita's stroke style. Each group has one mask that cuts all its layers on the same edge.
NAMES = ('cloth', 'gear', 'shade', 'ink')
worn, loose = ({n: '' for n in NAMES} for _ in range(2))
ring, paint, unpainted = '', '', ''
ring_cuts, trim, gear_cuts = [], {'worn': [], 'loose': []}, []
def tile(group, col, row, pieces, red, edge_, clip, scale=1, cy=256):
    """clip: what the gear may cover, a little beyond edge_, the shapes the group is trimmed to."""
    global paint, unpainted
    for n, v in zip(NAMES, pieces): (worn if group == 'worn' else loose)[n] += put(col, row, v, scale=scale, cy=cy)
    paint += put(col, row, red, scale=scale, cy=cy)
    unpainted += put(col, row, re.sub(r'#[0-9a-f]{6}', '#000000', pieces[1]), scale=scale, cy=cy)
    trim[group].extend((moved(p, col, row, scale, cy), 255) for p in edge_)
    gear_cuts.extend((moved(p, col, row, scale, cy), 255) for p in clip)


for c, name in enumerate(ORDER):
    for r, side in enumerate(SIDES):
        b = Body(name, side)
        gear, ink_ = {'south': front, 'east': flank, 'north': back}[side](b, FIT[name])
        red = '<polygon points="%s" fill="#ff0000" stroke="#ff0000" stroke-width="6" stroke-linejoin="round"/>' % pts(b.outer)
        tile('worn', c, r, (poly(grow(b.cloth), '#ffffff'), gear, dim(grow(b.cloth), side, 's%d%d' % (c, r)), ink_), red, [b.outer, b.cloth], [grow(b.cloth), grow(b.outer)])
        ring += put(c, r, poly(grow(b.outer), '#000000'))
        ring_cuts += [(moved(corners(0, 0, 512, 512), c, r), 255), (moved(b.cloth, c, r), 0)]

# The item: the Male front opened at the neck, so the inside of the back shows.
S, CY = 1.8, 308
f, n = Body('Male', 'south'), Body('Male', 'north')
gear, ink_ = front(f, FIT['Male'], .6)
inside = poly(grow(n.cloth), '#8c8c8c') + ink([(214, 193), (298, 193), (298, 210), (256, 216), (214, 210)], .2) + ink(corners(245, 200, 267, 208), .25)
below = [p for p in grow(f.cloth) if p[1] > max(q[1] for q in f.neck)]   # the gear reaches under the outline, but not into the open neck
tile('loose', 0, 3, (inside + poly(f.cloth, '#ffffff'), gear, dim(f.cloth, 'south', 'sItem'), ink_), outline([f.cloth, n.cloth], 26 / S).replace('#000000', '#ff0000'), [f.cloth, n.cloth], [f.cloth, below], S, CY)

# The visor is seen through when worn. The game's shader for clothes drops pixels that are half clear, so apparel_slice.py cuts it out of the
# worn pictures ('window') and the glass and the lining of the shell, seen beside the head, are pictures of their own (renderNodeProperties).
panes, windows, linings, pane_cuts, window_cuts, lining_cuts = '', '', '', [], [], []
see = lambda p, color, o: poly(p, color).replace('/>', ' fill-opacity="%g"/>' % o)
for row, mask in ((3, False), (4, True)):
    for i, make in enumerate((helmet_front, helmet_side, helmet_back)):
        shapes, shell, gear, marks = make(mask)
        glow = shade(grow(shell), '#ffffff', '#f4f4f4', '#c4c4c4')
        tile('loose', 1 + i, row, (glow + marks, gear, '', ''), outline([shell], 26).replace('#000000', '#ff0000'), shapes, [grow(s) for s in shapes], .95, 246)
        if make is helmet_back: continue
        side, visor, at_ = SIDES[i], shapes[1], dict(scale=.95, cy=246)
        over = shapes[2:3] if mask else []         # the oxygen mask lies on the visor
        if side == 'east': over = over + [ellipse(302, 226, 13, 13)]
        hole = grow(visor, -3); pane = grow(visor, -1)
        spot = lambda p: moved(p, 1 + i, row, .95, 246)
        windows += put(1 + i, row, poly(hole, '#000000'), **at_); window_cuts += [(spot(hole), 255)] + [(spot(p), 0) for p in over]
        panes += put(1 + i, row, see(pane, VISOR, TINT) + ''.join(see(p, '#dfe6ea', GLINT) for p in GLINTS[side]), **at_)
        pane_cuts += [(spot(pane), 255)] + [(spot(grow(p, -2)), 0) for p in over]
        linings += put(1 + i, row, poly(grow(visor, 2), '#3a3d3e'), **at_)
        lining_cuts += [(spot(grow(visor, 2)), 255)] + ([(spot(corners(338, 150, 420, 320)), 0)] if side == 'east' else [])

whole = 'translate(0 0)'
def stack(name, l): return [(name + ' cloth', l['cloth'], whole), (name + ' gear', l['gear'], whole, gear_cuts), (name + ' shade', l['shade'], whole), (name + ' details', l['ink'], whole, gear_cuts)]
doc, nodes = document('Flight', SHEET, [
    ('Worn', stack('Worn', worn) + [('Worn outline', ring, whole, ring_cuts)], 0, trim['worn']),
    ('Loose', stack('Loose', loose), 11, trim['loose']),
    ('Mask_glass', panes, whole, pane_cuts), ('Mask_window', windows, whole, window_cuts), ('Mask_lining', linings, whole, lining_cuts),
    ('Mask ground', box(0, 0, SHEET, SHEET, '#000000'), whole), ('Mask paint', paint, whole), ('Mask gear', unpainted, whole, gear_cuts)])
export(doc, nodes, ART + '/Krita/Flight_sheet.png')
export(doc, nodes, ART + '/Krita/Flight_sheet_m.png', 'Mask ')
for part in ('glass', 'window', 'lining'): export(doc, nodes, ART + '/Krita/Flight_sheet_%s.png' % part, 'Mask_' + part)
save(doc, nodes, 'Flight')
