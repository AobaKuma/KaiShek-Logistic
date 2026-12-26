# Liquid cargo for the long-term storage quest: steel drums (1x1, 1x2, 2x2) and a framed tank container (3x2), fuel and chemicals.
# Run after krita_common.py and krita_boxes.py, then flush(), then crates_slice.py. Same scale, outline and flat colours as krita_crates.py.
# The drum follows the author's barrel picture (white rim, two pressed rings, a bung on the lid), the tank ISOContainer_Gas.kra (walkways
# either side of the tank, diagonal braces, corner castings, hazard strips, a ladder and the valve box at one end).
# One sheet per kind: a row per size, columns south / east / north / west.
SIZES = {'Tiny': (1, 1), 'Small': (1, 2), 'Medium': (2, 2), 'Large': (3, 2)}
WHITE, YELLOW, RED = (172, 172, 166), (158, 150, 78), (178, 84, 62)
IRON, TANK = (84, 84, 82), (158, 160, 154)
KINDS = {'Fuel': dict(drum=(92, 98, 72), band=YELLOW, sign=RED), 'Chemical': dict(drum=(92, 108, 118), band=WHITE, sign=WHITE)}
VIEWS = ('south', 'east', 'north', 'west')


def sign(c, s): return poly([(0, -s), (s, 0), (0, s), (-s, 0)], tint(c, 1)) + box(-s * .4, -s * .14, s * .4, s * .22, tint(INK, 1))
def low_arc(cx, cy, rx, ry, n=18): return [(cx + rx * math.cos(math.pi * i / n), cy + ry * math.sin(math.pi * i / n)) for i in range(n + 1)]   # right to left along the near edge
def band(cx, cy, rx, ry, h): return low_arc(cx, cy, rx, ry) + [(x, y + h) for x, y in reversed(low_arc(cx, cy, rx, ry))]


# ------------------------------------------------------------------ drums
RX, RY, TALL = 27, 20.5, 42
def drum(s, cx, base, kind, view, bung):
    """base: the lowest point of the drum. bung: where the plug sits on the lid, in degrees, in the south view."""
    c, front = kind['drum'], times(kind['drum'], FRONT)
    low = base - RY; top = low - TALL
    s.edge(ellipse(cx, top, RX, RY), corners(cx - RX, top, cx + RX, low), ellipse(cx, low, RX, RY))
    fill = lambda p, col, f=1: s.add('Body', poly(p, tint(col, f)))
    fill(corners(cx - RX, top, cx + RX, low), front); fill(ellipse(cx, low, RX, RY), front)
    fill(band(cx, low - 5, RX, RY, 5), front, .86)                                               # the foot
    fill(band(cx, top + TALL * .36, RX, RY, TALL * .24), kind['band'], .78)                    # painted band between the rings
    for q in (.33, .63):                                                                         # pressed rings
        fill(band(cx, top + TALL * q, RX, RY, 2.6), front, 1.42); fill(band(cx, top + TALL * q + 2.6, RX, RY, 1.6), front, .72)
    fill(ellipse(cx, top, RX, RY), c, 1.32)                                                      # rim, and the lid lying a little lower
    fill(ellipse(cx, top, RX - 3, RY - 2.6), c, .84); fill(ellipse(cx, top + 1.1, RX - 3.4, RY - 3.5), c, 1.02)
    a = math.radians(bung + {'south': 0, 'east': -90, 'north': 180, 'west': 90}[view])
    bx, by = cx + 15 * math.cos(a), top + 1 + 11 * math.sin(a)
    fill(ellipse(bx, by + 1.6, 4.6, 3.6), c, .6); fill(corners(bx - 4.6, by - .8, bx + 4.6, by + 1.6), c, .6); fill(ellipse(bx, by - .8, 4.6, 3.6), c, 1.5)
    s.mark(cx, base - TALL * .5 - 1, 0, sign(times(kind['sign'], .92), 8.5) if view == 'south' else text(times(kind['band'], .42), [4, 7, 3], 3.6, second=False))


def drums(s, kind, size, view):
    a, b = SIZES[size]
    cols, rows = (b, a) if view in ('east', 'west') else (a, b)
    x0, base = SLOT / 2 - 32 * cols + 32, SLOT / 2 + 32 * rows - EDGE
    gap = 60 if size != 'Tiny' else 64                                                           # strapped drums stand closer together
    x0, base = SLOT / 2 - gap * (cols - 1) / 2, base - (64 - gap) * (rows - 1) / 2
    if cols > 1: s.add('Base', box(x0, base - (rows - 1) * gap - RY - TALL, x0 + (cols - 1) * gap, base - RY - 4, tint(INK, .7)))   # no ground shows between the drums
    for r in range(rows):
        for i in range(cols):
            col, row = {'south': (i, r), 'north': (a - 1 - i, b - 1 - r), 'east': (a - 1 - r, i), 'west': (r, b - 1 - i)}[view]   # which drum this is, in the south view
            drum(s, x0 + i * gap, base - (rows - 1 - r) * gap, kind, view, (-140, -40, 35, 150)[(col + 2 * row) % 4])
    if size != 'Tiny':                                                                           # the steel strap around the group
        y, x1 = base - RY - TALL * .86, x0 + (cols - 1) * gap
        line_top = low_arc(x1, y, RX, RY)[:10] + low_arc(x0, y, RX, RY)[9:]
        s.add('Straps', poly(line_top + [(px, py + 3.4) for px, py in reversed(line_top)], tint((112, 112, 106), 1)))


# ------------------------------------------------------------------ the tank container
FACE = 58
def casting(s, x0, y0, x1, y1, f=1):
    s.rect(x0, y0, x1, y1, IRON, .62 * f, 'Straps')
    if x1 - x0 > y1 - y0: s.rect(x0 + (x1 - x0) * .26, y0, x1 - (x1 - x0) * .26, y1, IRON, f, 'Straps')
    else: s.rect(x0, y0 + (y1 - y0) * .26, x1, y1 - (y1 - y0) * .26, IRON, f, 'Straps')
def hazard(s, x0, y0, x1, y1, f=1):
    s.rect(x0, y0, x1, y1, (58, 58, 54), f, 'Straps')
    across = x1 - x0 > y1 - y0
    h, n = (y1 - y0, x1 - x0) if across else (x1 - x0, y1 - y0)
    count = int((n - h - 2.6) // 5.6) + 1
    k = (n - h - 2.6 - 5.6 * (count - 1)) / 2
    for _ in range(count):
        p = [(k + h, 0), (k + h + 2.6, 0), (k + 2.6, h), (k, h)]
        s.add('Straps', poly([(x0 + u, y0 + v) if across else (x0 + v, y0 + u) for u, v in p], tint((178, 164, 82), f)))
        k += 5.6


def tank(s, kind, view):
    side = view in ('south', 'north')                                                            # the long side is in front
    W, D = (192, 128) if side else (128, 192)
    x, x1 = (SLOT - W) / 2 + EDGE, (SLOT + W) / 2 - EDGE
    y1 = (SLOT + D) / 2 - EDGE
    m = y1 - FACE; y = m - (D * .75 - 2 * EDGE + 3)
    frame, low, cx, cy = times(kind['drum'], 1.22), times(kind['drum'], 1.22 * FRONT), SLOT / 2, (y + m) / 2
    skin = times(TANK, FRONT)
    s.edge(corners(x, y, x1, y1)); s.body(corners(x, y, x1, m), frame); s.body(corners(x, m, x1, y1), low)

    # from above: a walkway on either side of the tank
    def lid(u0, v0, u1, v1, c, f=1, layer='Detail'):
        """A rectangle on the lid; u along the tank, v across it, from the lid's centre."""
        s.rect(cx + u0, cy + v0, cx + u1, cy + v1, c, f, layer) if side else s.rect(cx + v0, cy + u0, cx + v1, cy + u1, c, f, layer)
    A, B = ((x1 - x) / 2, (m - y) / 2) if side else ((m - y) / 2, (x1 - x) / 2)
    inner = B * .3
    lid(-A + 6, -inner, A - 6, inner, INK, .9)
    lid(-A + 9, -inner, A - 9, inner, TANK, .8); lid(-A + 9, -inner * .78, A - 9, inner * .78, TANK, .97); lid(-A + 9, -inner * .4, A - 9, inner * .4, TANK, 1.08)
    for q in (-.52, .52): lid(A * q - 3, -inner, A * q + 3, inner, TANK, .84)
    s.add('Detail', poly(ellipse(cx, cy + 1.6, 14, 11), tint(TANK, .62)) + poly(ellipse(cx, cy, 14, 11), tint(TANK, 1.16)) + poly(ellipse(cx, cy, 9.5, 7.2), tint(TANK, 1)))
    for lo, hi in ((-B + 6, -inner - 3), (inner + 3, B - 6)):
        lid(-A + 7, lo, A - 7, hi, frame, .92)
        n = round((2 * A - 14) / 11)
        for i in range(n):
            u = -A + 7 + (2 * A - 14) * (i + .25) / n
            lid(u, lo, u + 5, hi, frame, .82)
    s.rect(x, m - 1.6, x1, m, frame, 1.08)
    if side:
        for a, b in ((x + 1, x + 15), (x1 - 15, x1 - 1)): casting(s, a, y + 1, b, y + 6); casting(s, a, m - 7, b, m - 2)
        for a in (x + 1, x1 - 6): hazard(s, a, y + 9, a + 5, y + 29); hazard(s, a, m - 30, a + 5, m - 10)
    else:
        for a in (x + 1, x1 - 6): casting(s, a, y + 1, a + 5, y + 14); casting(s, a, m - 14, a + 5, m - 1)
        for a, b in ((x + 9, x + 31), (x1 - 31, x1 - 9)): hazard(s, a, y + 1, b, y + 6); hazard(s, a, m - 6.5, b, m - 1.5)

    # upright face: the open frame with the tank behind it
    t, b = m + 6, y1 - 6
    s.rect(x + 5, t, x1 - 5, b, INK, .8)
    if side:
        s.add('Detail', poly(rounded(x + 8, t, x1 - 8, b - 2, 9), tint(skin, 1)))
        s.rect(x + 8, t, x1 - 8, t + 5, skin, .82); s.rect(x + 14, t + 11, x1 - 14, t + 21, skin, 1.1); s.rect(x + 16, b - 10, x1 - 16, b - 2, skin, .84)
        for q in (.25, .5, .75): s.rect(x + (x1 - x) * q - 2.5, t, x + (x1 - x) * q + 2.5, b - 2, skin, .88)
    else:
        mid = (t + b) / 2
        s.add('Detail', poly(rounded(x + 9, t, x1 - 9, b - 1, 16), tint(skin, .88)) + poly(ellipse(cx, mid, (x1 - x) / 2 - 14, (b - t) / 2 - 4), tint(skin, 1.02)) + poly(ellipse(cx, mid - 4, (x1 - x) / 2 - 24, (b - t) / 2 - 11), tint(skin, 1.12)))
    bar = 5.5
    for sx, d in ((x + 4, 1), (x1 - 4, -1)):                                                     # diagonal braces in the four corners
        for sy, e, run, rise in ((b, -1, 34, 24), (t, 1, 16, 11)):
            s.add('Marks', poly([(sx, sy + e * rise), (sx, sy + e * (rise + bar)), (sx + d * (run + bar * 1.4), sy), (sx + d * run, sy)], tint(low, 1.3)))
    s.rect(x, m, x1, m + 6, low, 1.12, 'Marks'); s.rect(x, m + 5, x1, m + 6.4, low, .7, 'Marks')
    s.rect(x, y1 - 6, x1, y1, low, 1, 'Marks'); s.rect(x, y1 - 6, x1, y1 - 4.6, low, 1.25, 'Marks')
    for a in (x, x1 - 5): s.rect(a, m, a + 5, y1, low, 1.1, 'Marks')
    for a, c in ((x + 1, x + 15), (x1 - 15, x1 - 1)): casting(s, a, m + 1.4, c, m + 6.4, .82); casting(s, a, y1 - 5.4, c, y1 - .4, .82)
    if side:
        for q in (.36, .64): s.rect(x + (x1 - x) * q - 7, y1 - 4.2, x + (x1 - x) * q + 7, y1 - .4, IRON, .5, 'Straps')
        s.mark(x + (x1 - x) * .125 + 19, t + 14, 0, text(times(skin, .5), [5, 9, 4], 3.4))
        s.mark(x1 - (x1 - x) * .125 - 14, t + 17, 0, sign(times(kind['sign'], .92), 10))
    else:
        s.mark(cx + 22, t + 19, 0, sign(times(kind['sign'], .92), 10))
        if view == 'east':                                                                       # ladder and valve box at one end
            for a in (x + 19, x + 35): s.rect(a, m + 1, a + 2.6, y1 - 6, low, 1.5, 'Marks')
            for i in range(5): s.rect(x + 19, t + 4 + i * 8.4, x + 37.6, t + 6.4 + i * 8.4, low, 1.5, 'Marks')
            s.rect(cx - 11, b - 10, cx + 11, y1 - 1, low, .72, 'Straps'); s.rect(cx - 8, b - 7.6, cx + 8, y1 - 3.4, IRON, .9, 'Straps')


for name, kind in KINDS.items():
    s = Sheet()
    for row, size in enumerate(SIZES):
        for col, view in enumerate(VIEWS):
            s.at = 'translate(%d,%d)' % (col * SLOT, row * SLOT)
            tank(s, kind, view) if size == 'Large' else drums(s, kind, size, view)
    d, nodes = document('Crates_' + name, SLOT * SCALE * 4, s.group('Crates', EDGE))
    export(d, nodes, ART + '/Krita/Crates_' + name + '_sheet.png')
    save(d, nodes, 'Crates_' + name)
