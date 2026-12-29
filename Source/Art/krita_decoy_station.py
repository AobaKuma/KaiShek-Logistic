"""The decoy station: two radio sets in one transit case and a mast antenna behind them. 512 px = 2.5 cells, Graphic_Single, no masks.

After the OE-254/GRC, the mast antenna of the SINCGARS family that the ROC Army's 37 series radios belong with: a square feed box between two
cones, three elements spread upward and three downward (two of each show from the front, and the foremost upper one). The radials are drawn
several times thicker than they are, the mast much shorter. The case is lit like the search radar: matt paint, soft gradients.

Run with the texture skill's krita_run.py, flush() in a second call."""
at0 = 'translate(0 0)'
small = 'translate(256 318) scale(.72) translate(-256 -318)'      # the case, about the top of its lid, so that it stays at the antenna's feet
OLIVE, OLIVEL, OLIVED, OLIVEX = '#565a47', '#616551', '#43473a', '#33362c'
G, GL, GD, GX = '#4a4a48', '#5e5f5b', '#363635', '#242523'
TUBE, TUBEL, TUBED, JOINT = '#5d614e', '#6a6e5a', '#42463a', '#85877f'
PAPER = '#a9a48f'
LINE = .047 * 512 / 2.5        # vanilla furniture: 0.047 cells

def eased(p, d):
    """The polygon with its corners rounded, starting d before each corner."""
    out = []
    for i, (x, y) in enumerate(p):
        ends = []
        for qx, qy in (p[i - 1], p[(i + 1) % len(p)]):
            f = d / ((qx - x) ** 2 + (qy - y) ** 2) ** .5
            ends.append((x + (qx - x) * f, y + (qy - y) * f))
        (ax, ay), (bx, by) = ends
        out += [((1 - t) ** 2 * ax + 2 * t * (1 - t) * x + t * t * bx, (1 - t) ** 2 * ay + 2 * t * (1 - t) * y + t * t * by) for t in (0, .25, .5, .75, 1)]
    return out
def bar(x0, y0, x1, y1, w):
    n = ((x1 - x0) ** 2 + (y1 - y0) ** 2) ** .5
    a, b = (y0 - y1) / n * w / 2, (x1 - x0) / n * w / 2
    return [(x0 + a, y0 + b), (x1 + a, y1 + b), (x1 - a, y1 - b), (x0 - a, y0 - b)]
def mirror(p): return [(512 - x, y) for x, y in p]
both = lambda p: [p, mirror(p)]

# ---------------------------------------------------------------- antenna
radials = both(bar(242, 92, 130, 22, 9)) + both(bar(240, 138, 134, 218, 9)) + [bar(256, 88, 256, 20, 9)]
tips = [ellipse(x, y, 8, 8) for x, y in ((130, 22), (382, 22), (134, 218), (378, 218), (256, 20))]
sockets = both(bar(238, 89.5, 212, 72.8, 15)) + both(bar(236, 141, 211, 160, 15)) + [corners(248, 62, 264, 86)]
upper = [(226, 74), (286, 74), (272, 102), (240, 102)]
feed = eased(corners(232, 100, 280, 130), 4)
lower = [(240, 128), (272, 128), (288, 160), (224, 160)]
mast = corners(245, 156, 267, 340)
collar = eased(corners(236, 222, 276, 246), 5)
legs = both(bar(246, 236, 172, 344, 14))
antenna = (''.join(poly(p, '#5a5b57') for p in radials) + ''.join(poly(p, GX) for p in tips) + ''.join(poly(p, TUBED) for p in sockets)
           + ''.join(poly(p, TUBED) for p in legs) + shade(mast, TUBEL, TUBE, TUBED, across=True)
           + box(245, 160, 267, 168, OLIVEX) + box(245, 192, 267, 200, JOINT) + poly(collar, TUBED) + box(236, 222, 276, 231, TUBE)
           + box(245, 246, 267, 252, OLIVEX)
           + shade(upper, OLIVEL, OLIVE, OLIVED, across=True) + poly([(226, 74), (286, 74), (283, 80), (229, 80)], OLIVED)
           + shade(lower, OLIVEL, OLIVE, OLIVED, across=True) + poly(feed, OLIVED) + poly(eased(corners(240, 106, 272, 125), 4), OLIVE)
           + box(232, 98, 280, 102, OLIVEX) + box(232, 128, 280, 132, OLIVEX))

# ---------------------------------------------------------------- case: lid seen from above, front with the two sets
lid = eased(corners(92, 318, 420, 396), 12)
front = eased(corners(92, 380, 420, 484), 8)
handles = both(eased(corners(80, 412, 98, 456), 6))
PANEL, PANELD, KEYS = '#565b44', '#474c39', '#2b2e27'      # keys, knobs and connectors are all plain blocks of the one dark colour
def radio(x, reading):
    """One set, 150 x 74, laid out like the front of an RT-1439 / RT-1523 and of the ROC Army's own 37C: guards at both ends; antenna and
    audio connectors and the channel, mode and function knobs on the left; the display over a 4 x 4 keypad in the middle; volume and data
    knobs and two audio connectors on the right. The lettering, the screws and two of the seven knobs are left out."""
    y = 402
    keypad = (box(x + 62, y + 24, x + 106, y + 70, PANELD, 3)
              + ''.join(box(x + 65 + c * 10, y + 27 + r * 10.4, x + 73 + c * 10, y + 35.4 + r * 10.4, KEYS, 1.5) for c in range(4) for r in range(4)))
    display = box(x + 62, y + 6, x + 106, y + 20, OLIVEX, 2) + box(x + 64, y + 8, x + 104, y + 18, '#1d211a', 1) + ''.join(box(x + a, y + 10.5, x + b, y + 15.5, '#98a057') for a, b in reading)
    guards = ''.join(box(x + a, y, x + a + 9, y + 74, '#62674f', 3) + box(x + a + 3, y + 12, x + a + 6, y + 62, OLIVEX, 1.5) for a in (0, 141))
    return (poly(eased(corners(x - 2, y - 2, x + 152, y + 76), 5), OLIVEX) + box(x, y, x + 150, y + 74, PANEL, 3) + guards + display + keypad
            + ''.join(poly(ellipse(x + a, y + b, r, r), KEYS) for a, b, r in ((21, 16, 7.5), (21, 55, 7.5), (45, 14, 6), (38, 36, 6), (49, 58, 6),
                                                                              (117, 28, 6), (117, 55, 6), (132, 16, 7.5), (132, 46, 7.5))))
reel = (poly(ellipse(144, 356, 32, 27), OLIVEX) + poly(ellipse(144, 354, 27, 22), GX) + poly(ellipse(144, 354, 13, 10), OLIVED))
handset = smooth([(322, 340), (338, 336), (346, 348), (376, 348), (384, 336), (400, 340), (402, 362), (390, 368), (376, 362), (346, 362), (332, 368), (320, 362)])
case = (poly(front, OLIVED) + shade(lid, OLIVEL, OLIVE, OLIVE) + box(92, 390, 420, 398, OLIVEX) + ''.join(poly(p, GD) for p in handles)
        + ''.join(poly(p, OLIVEX) for p in both(corners(186, 384, 206, 399)))
        + radio(101, ((67, 83), (87, 101))) + radio(261, ((67, 77), (81, 101)))
        + reel + poly(handset, GX) + box(226, 338, 286, 378, OLIVED, 3) + poly([(230, 342), (282, 342), (282, 374), (230, 374)], PAPER)
        + ''.join(box(236, y, x, y + 4, '#7f7b69') for y, x in ((351, 274), (363, 264))))

d, n = document('DecoyStation', 512, [
    stroked('Antenna', radials + tips + sockets + legs + [upper, feed, lower, mast, collar], LINE, at0, ('Antenna fill', antenna, at0)),
    stroked('Case', [lid, front] + handles, LINE, small, ('Case fill', case, small))])
export(d, n, TEX + '/Building/Misc/ROCA/DecoyStation.png'); save(d, n, 'DecoyStation')
