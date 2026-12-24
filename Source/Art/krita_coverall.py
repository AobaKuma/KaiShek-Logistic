"""ROCA maintenance coverall (ground crew and mechanics share it): 5 body types x 3 sides and the item picture, on one sheet.

Run krita_common.py, krita_apparel.py and this file in Krita, then flush() in a second call; coverall_bodies.py makes the
body outlines and apparel_slice.py cuts the sheet into the mod's pictures. White cloth is painted in game, name tapes are not (mask).
Seen on the photos: fold-down collar, hidden zip, slanted chest pockets, name tapes, a waist seam and no belt, thigh pockets.
"""
#        name tape: y, from and to (px from the zip), height | chest pocket: y0, y1 | waist y | thigh pocket: y0, y1
LAYOUT = {'Male': (264, 17, 63, 13, 288, 320, 346, 361, 401), 'Female': (229, 11, 44, 11, 247, 274, 303, 346, 396), 'Thin': (252, 9, 31, 11, 272, 300, 336, 352, 396),
          'Fat': (238, 19, 70, 14, 276, 312, 353, 370, 414), 'Hulk': (232, 22, 80, 15, 262, 304, 372, 394, 448)}
TAPE = '#98a37f'


def front(b, l):
    ty, t0, t1, th, p0, p1, wy, c0, c1 = l
    low = max(p[1] for p in b.neck); bottom = max(p[1] for p in b.cloth); cx = 256
    svg = ink(corners(cx - 6, low - 3, cx + 6, wy + (bottom - wy) * .45), .12) + seam([(cx + 6, low + 4), (cx + 6, wy + (bottom - wy) * .45)], .2, 3)  # hidden zip
    svg += seam([(cx, wy + (bottom - wy) * .45), (cx, bottom)], .3)  # trouser seam
    k = min(1, (t1 - t0) / 40); c = (cx, low - 34)
    half = [p for p in b.neck if p[0] < cx - 3]
    other = [p for p in b.neck if p[0] > cx + 3][::-1]
    svg += collar(half, c, 11 * k, 19 * k, (-15 * k, 25 * k)) + collar(other, c, 11 * k, 19 * k, (15 * k, 25 * k))
    svg += seam([b.at(u, wy + 5 * math.sin(math.pi * u)) for u in [i / 12 for i in range(13)]], .26, 4.5)
    for m in (-1, 1):
        side = lambda u, y: b.at(u if m < 0 else 1 - u, y)
        inner = cx + m * (t0 + 5)
        svg += seam([(cx + m * t1 * 1.02, p0), (inner, p1)], .3, 5)
        svg += seam([(cx + m * t1 * 1.02, p0 + 1), (cx + m * t1 * 1.02 - m * 2, p1 + 5), (inner, p1 + 5)], .1, 3)
        svg += pocket(b, side, (0, .28), c0 - 5, c1 - 8, 8, 72)
    tapes = [corners(cx - t1, ty, cx - t0, ty + th), corners(cx + t0, ty, cx + t1, ty + th)]
    return svg, tapes


def back(b, l):
    ty, t0, t1, th, p0, p1, wy, c0, c1 = l
    top, bottom = min(p[1] for p in b.cloth), max(p[1] for p in b.cloth); k = min(1, (t1 - t0) / 40); w = t1 * .92
    rim = [(256 - w, top - 4), (256 - w * .92, top + 19 * k), (256 - w * .4, top + 25 * k), (256, top + 26 * k), (256 + w * .4, top + 25 * k), (256 + w * .92, top + 19 * k), (256 + w, top - 4)]
    svg = ink(rim, .12) + seam(rim, .27, 3.5)
    svg += seam([b.at(u, wy + 4 * math.sin(math.pi * u)) for u in [i / 12 for i in range(13)]], .28, 4.5) + seam([(256, wy + 4), (256, bottom)], .3)
    for m in (0, 1):
        side = lambda u, y: b.at(abs(m - u), y)
        svg += seam(curve([side(.17, top + 32 * k), side(.12, ty + 14), side(.11, p0)]), .16, 4)  # sleeve
        h0, h1 = c0 - 1, min(c1, bottom - 12)
        svg += pocket(b, side, (.12, .4), h0, h1, 2)
    return svg, []


def flank(b, l):
    ty, t0, t1, th, p0, p1, wy, c0, c1 = l
    bottom = max(p[1] for p in b.cloth); k = min(1, (t1 - t0) / 40)
    low = max(b.neck, key=lambda p: p[1]); start = low[1] + 6
    svg = ''
    rows = [start + (bottom - 8 - start) * i / 14 for i in range(15)]
    svg += seam([b.at(.93, y) for y in rows], .17, 7)  # hidden zip
    arc = b.neck; n = int(len(arc) * .8)
    mid = (arc[0][0] + arc[-1][0]) / 2 + 6, min(p[1] for p in arc) - 10
    svg += collar(arc[:n], mid, 13 * k, 19 * k, (0, 23 * k))
    svg += seam(curve([b.at(.37, ty - 8), b.at(.43, (ty + p0) / 2), b.at(.43, p1 - 6), b.at(.38, wy - 6)]), .16, 4)  # sleeve
    svg += seam([b.at(u, wy - 2 + 9 * u) for u in [i / 12 for i in range(13)]], .28, 4.5)
    svg += seam([b.at(.8, p1 + 3), b.at(.56, p0 + 3)], .3, 5)
    svg += pocket(b, b.at, (.34, .72), c0, c1, 4, 74)
    y = ty + 4
    return svg, [[b.at(.56, y), b.at(.84, y + 3), b.at(.84, y + th + 3), b.at(.56, y + th)]]


black, cloth, detail, tapes, paint, cuts = '', '', '', '', '', []
for c, name in enumerate(ORDER):
    for r, side in enumerate(SIDES):
        b = Body(name, side)
        d, t = {'south': front, 'east': flank, 'north': back}[side](b, LAYOUT[name])
        black += put(c, r, poly(b.outer, '#000000'))
        paint += put(c, r, '<polygon points="%s" fill="#ff0000" stroke="#ff0000" stroke-width="6" stroke-linejoin="round"/>' % pts(b.outer))
        cloth += put(c, r, light(b.cloth, side, 'g%d%d' % (c, r)))
        detail += put(c, r, d)
        tapes += put(c, r, ''.join(poly(q, TAPE) for q in t))
        cuts.append((moved(b.cloth, c, r), 255))

# The item: the Male front opened at the neck, so the inside of the back shows.
S, CY = 1.8, 308
f, n = Body('Male', 'south'), Body('Male', 'north')
d, t = front(f, LAYOUT['Male'])
# On the body the outline is the vanilla body's own, uneven and open at the neck; the item is outlined by Krita's stroke.
item = put(0, 3, poly(f.cloth, '#000000') + poly(n.cloth, '#000000'), scale=S, cy=CY)
paint += put(0, 3, outline([f.cloth, n.cloth], 26 / S).replace('#000000', '#ff0000'), scale=S, cy=CY)
inside = poly(n.cloth, '#8c8c8c') + ink([(214, 193), (298, 193), (298, 210), (256, 216), (214, 210)], .2) + ink(corners(245, 200, 267, 208), .25)
item += put(0, 3, inside + light(f.cloth, 'south', 'gItem'), scale=S, cy=CY)
item_detail, item_tapes = put(0, 3, d, scale=S, cy=CY), put(0, 3, ''.join(poly(q, TAPE) for q in t), scale=S, cy=CY)
cuts.append((moved(f.cloth, 0, 3, S, CY), 255))

whole = 'translate(0 0)'
doc, nodes = document('Coverall', SHEET, [
    ('Outline', black, whole), ('Cloth', cloth, whole), ('Details', detail, whole, cuts), ('Name tapes', tapes, whole, cuts),
    stroked('Item', [], 10, whole, ('Item cloth', item, whole), ('Item details', item_detail, whole, cuts), ('Item name tapes', item_tapes, whole, cuts)),
    ('Mask ground', box(0, 0, SHEET, SHEET, '#000000'), whole), ('Mask paint', paint, whole), ('Mask tapes', (tapes + item_tapes).replace(TAPE, '#000000'), whole, cuts)])
export(doc, nodes, ART + '/Krita/Coverall_sheet.png')
export(doc, nodes, ART + '/Krita/Coverall_sheet_m.png', 'Mask')
save(doc, nodes, 'Coverall')
