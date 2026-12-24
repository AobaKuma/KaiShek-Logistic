# Storage crates for the long-term storage quest. Run after krita_common.py, then flush(), then crates_slice.py.
# Coordinates follow the reference crate (Crate_south.kra / Crate_west.kra): 64 units per cell, a 3 unit outline that stays inside the
# footprint, a lit lid drawn at 3/4 of its depth and a front face at 62% of the lid's brightness. Everything is flat colour.
# One sheet per kind: a row per size, columns south / east / north, 256 units (512 px) per slot.
import math
SLOT, SCALE, EDGE = 256, 2, 3
SIZES = {'Tiny': (1, 1), 'Small': (1, 2), 'Medium': (2, 2), 'Large': (3, 2)}
KINDS = {'Cargo': ('Tiny', 'Small', 'Medium', 'Large'), 'Ammo': ('Tiny', 'Small', 'Medium'), 'Gun': ('Tiny', 'Small', 'Medium'),
         'Missile': ('Tiny', 'Small', 'Medium'), 'Instrument': ('Tiny', 'Small', 'Medium')}
CARGO, OLIVE, TIMBER, CAN = (92, 92, 88), (88, 96, 72), (124, 110, 84), (84, 92, 70)
PLASTIC, DARK = (104, 114, 102), (74, 76, 78)
WHITE, YELLOW, RED, INK = (172, 172, 166), (158, 150, 78), (178, 84, 62), (44, 44, 42)
FRONT = .62


def tint(c, f): return '#%02x%02x%02x' % tuple(max(0, min(255, round(v * f))) for v in c)
def times(c, f): return tuple(v * f for v in c)
def rounded(x0, y0, x1, y1, r, low=True):
    """A rectangle with round corners; low=False leaves the bottom corners square."""
    arc = [(1 - math.sin(a * math.pi / 8), 1 - math.cos(a * math.pi / 8)) for a in range(5)]  # from the top edge to the side
    top = [(x0 + r * u, y0 + r * v) for u, v in reversed(arc)] + [(x1 - r * u, y0 + r * v) for u, v in arc]
    return top + ([(x1 - r * u, y1 - r * v) for u, v in reversed(arc)] + [(x0 + r * u, y1 - r * v) for u, v in arc] if low else [(x1, y1), (x0, y1)])


class Sheet:
    def __init__(self): self.layers = {'Outline': [], 'Body': [], 'Detail': [], 'Marks': []}; self.at = ''
    def add(self, layer, svg): self.layers[layer].append('<g transform="%s">%s</g>' % (self.at, svg))
    def edge(self, *shapes): self.add('Outline', outline(shapes, 2 * EDGE))
    def body(self, p, c, f=1): self.add('Body', poly(p, tint(c, f)))
    def rect(self, x0, y0, x1, y1, c, f=1, layer='Detail'): self.add(layer, box(x0, y0, x1, y1, tint(c, f)))
    def mark(self, x, y, turn, svg): self.add('Marks', '<g transform="translate(%g,%g) rotate(%g)">%s</g>' % (x, y, turn, svg))


# ------------------------------------------------------------------ markings, drawn around their own centre
def text(c, widths, h=4, gap=1.2, second=True):
    total = sum(abs(w) for w in widths) + gap * (len(widths) - 1)
    x, out = -total / 2, ''
    for w in widths:
        if w > 0: out += box(x, -h / 2, x + w, h / 2, tint(c, 1))
        x += abs(w) + gap
    if second: out += box(-total * .42, h / 2 + 1.6, -total * .1, h / 2 + 2.8, tint(c, 1)) + box(-total * .04, h / 2 + 1.6, total * .42, h / 2 + 2.8, tint(c, 1))
    return out
def triangle(s=7): return poly([(0, -s), (s * 1.05, s * .8), (-s * 1.05, s * .8)], tint(YELLOW, 1)) + box(-.8, -s * .35, .8, s * .3, tint(INK, 1)) + box(-.8, s * .42, .8, s * .62, tint(INK, 1))
def diamond(c, s=6): return poly([(0, -s), (s, 0), (0, s), (-s, 0)], tint(c, 1)) + box(-s * .35, -.8, s * .35, .8, tint(INK, 1))
def upright(c, s=5): return ''.join(poly([(x, -s), (x + 2.6, -s + 3.4), (x + .9, -s + 3.4), (x + .9, s - 1.8), (x - .9, s - 1.8), (x - .9, -s + 3.4), (x - 2.6, -s + 3.4)], tint(c, 1)) for x in (-3.4, 3.4)) + box(-6, s - .9, 6, s + .5, tint(c, 1))
def shells(c): return ''.join(poly([(x - 1.5, 5), (x - 1.5, -2), (x, -6), (x + 1.5, -2), (x + 1.5, 5)], tint(c, 1)) for x in (-4.4, 0, 4.4))
def rifle(c, s=1):
    """Stencilled rifle, 34 units long, muzzle to the left."""
    p = [(-17, -1.2), (-8, -1.2), (-8, -2.4), (-1, -2.4), (-1, -4.2), (6, -4.2), (6, -2.2), (17, -2), (17, 3), (13.5, 3), (8.5, .8), (7, .8), (8.2, 5), (5, 5), (3.8, 1), (2.6, 1), (1.6, 6), (-1.8, 5.4), (-1, 1), (-8, 1), (-8, 0), (-17, 0)]
    return poly([(x * s, y * s) for x, y in p], tint(c, 1))
def missile(c, s=1): return poly([(x * s, y * s) for x, y in [(-15, 0), (-11, -1.8), (-6, -1.8), (-4.5, -4), (-2.5, -4), (-2.5, -1.8), (9, -1.8), (11, -4.6), (14, -4.6), (14, 4.6), (11, 4.6), (9, 1.8), (-2.5, 1.8), (-2.5, 4), (-4.5, 4), (-6, 1.8), (-11, 1.8)]], tint(c, 1))


# ------------------------------------------------------------------ single boxes; (x, y) is the top left of the lid, L its depth on the picture, F the height of the front
def wood(s, x, y, w, L, F, c, along, face, iron=None, bands=True, edge=True):
    """A plank crate. along: the planks run across the picture ('h') or down it ('v')."""
    x1, m, y1, fc, iron = x + w, y + L, y + L + F, times(c, FRONT), iron or times(c, .7)
    if edge: s.edge(corners(x, y, x1, y1))
    s.body(corners(x, y, x1, m), c); s.body(corners(x, m, x1, y1), fc)
    n = max(2, round((L if along == 'h' else w) / 17))
    for i in range(1, n):
        if along == 'h': s.rect(x, y + L * i / n - .75, x1, y + L * i / n + .75, c, .89)
        else: s.rect(x + w * i / n - .75, y, x + w * i / n + .75, m, c, .89)
    s.rect(x, m, x1, m + F * .17, fc, 1.07)
    s.rect(x, m + F * .17, x1, m + F * .17 + 1.5, fc, .74)
    if F > 18: s.rect(x, m + F * .58, x1, m + F * .58 + 1.4, fc, .84)
    if bands and along == 'h':
        for bx in (x + w * .1, x1 - w * .1 - 6):
            if edge: s.edge(corners(bx, y - 2, bx + 6, y + 2)); s.body(corners(bx, y - 2, bx + 6, y + 2), c, 1.09)
            s.rect(bx, y, bx + 6, m + 1, c, 1.09); s.rect(bx, m + 1, bx + 6, y1, fc, 1.09)
    elif bands:
        for by in (y + L * .1, m - L * .1 - 5):
            if edge: s.edge(corners(x - 1, by, x1 + 1, by + 5)); s.body(corners(x - 1, by, x1 + 1, by + 5), c, 1.09)
            s.rect(x - 1, by, x1 + 1, by + 5, c, 1.09)
    if F > 18:
        for cx in (x, x1 - 4.5):
            s.rect(cx, m + F * .32, cx + 4.5, y1 - 2.5, fc, 1.16)
            for k in (.4, .62, .84): s.rect(cx + 1.6, m + F * k, cx + 3, m + F * k + 1.4, fc, .7)
    cx = (x + x1) / 2
    if face == 'latch':
        for k in ((.3, .7) if w < 150 else (.19, .37, .63, .81)):
            hx = x + w * k
            s.rect(hx - 3, m - 3, hx + 3, m + 1, iron, 1.25); s.rect(hx - 3, m + 1, hx + 3, m + F * .46, iron, .8); s.rect(hx - 1.2, m + F * .25, hx + 1.2, m + F * .36, iron, .45)
    elif face == 'end':
        s.rect(cx - 9, m + F * .52, cx + 9, m + F * .84, fc, .8); s.rect(cx - 8, m + F * .52, cx + 8, m + F * .66, fc, 1.3)
    elif face == 'hinge':
        for k in (.3, .7): s.rect(x + w * k - 5, m - 1.5, x + w * k + 5, m + 2.5, iron, .8)


def plastic(s, x, y, w, L, F, c, along, face, r=6, ribs=None, edge=True, lid=True):
    """A moulded case: rounded corners, a rim around the parting line, raised ribs over the lid and down the front, steel latches."""
    x1, m, y1, fc, steel = x + w, y + L, y + L + F, times(c, FRONT), (112, 112, 106)
    if edge: s.edge(rounded(x, y, x1, y1, r))
    s.body(rounded(x, y if lid else m, x1, y1, r if lid else 3), fc)
    if lid: s.body(rounded(x, y, x1, m, r, False), c)
    inset = 5
    if lid:
      s.add('Detail', poly(rounded(x + inset, y + inset - 1, x1 - inset, m - 3, r * .7), tint(c, .9)))
      s.add('Detail', poly(rounded(x + inset + 1.5, y + inset + .5, x1 - inset - 1.5, m - 4.5, r * .6), tint(c, 1.03)))
    n = ribs or max(2, round((w if along == 'h' else L) / 26))
    for i in range(n if lid else 0):
        if along == 'h':
            rx = x + inset + (w - 2 * inset) * (i + .5) / n
            s.rect(rx - 4, y + 2, rx + 4, m - 1, c, 1.13); s.rect(rx + 4, y + 4, rx + 5.4, m - 3, c, .86)
        else:
            ry = y + inset + (L - 2 * inset) * (i + .5) / n
            s.rect(x + 2, ry - 3, x1 - 2, ry + 3, c, 1.13); s.rect(x + 4, ry + 3, x1 - 4, ry + 4.4, c, .86)
    seam = m + F * .3
    k = n if along == 'h' else max(2, round(w / 26))
    for i in range(k):
        rx = x + inset + (w - 2 * inset) * (i + .5) / k
        s.rect(rx - 4, m, rx + 4, y1 - 3, fc, 1.12)
    s.rect(x, seam - 2, x1, seam, fc, 1.22); s.rect(x, seam, x1, seam + 1.5, fc, .66); s.rect(x, seam + 1.5, x1, seam + 3, fc, 1.14)
    cx = (x + x1) / 2
    if face == 'latch':
        at = (.25, .75) if k % 2 == 0 and w < 150 else (.2, .8) if w < 150 else (.18, .5, .82)
        for q in at:
            hx = x + w * q
            s.rect(hx - 3.5, seam - 4, hx + 3.5, seam + 5.5, steel, .6); s.rect(hx - 2, seam - 3, hx + 2, seam + 1.5, steel, 1); s.rect(hx - 1.2, seam + 2.5, hx + 1.2, seam + 4.5, steel, .35)
    elif face == 'end':
        s.rect(cx - 10, seam + 4, cx + 10, min(y1 - 3.5, seam + 19), fc, .6); s.rect(cx - 7.5, seam + 5, cx + 7.5, seam + 8, fc, 1.45)
    elif face == 'hinge':
        for q in (.25, .75): s.rect(x + w * q - 6, seam - 2.5, x + w * q + 6, seam + 2.5, fc, .7)


def straps(s, xs, y, m, y1):
    for sx in xs:
        s.edge(corners(sx - 2, y - 1, sx + 2, y + 1)); s.body(corners(sx - 2, y - 1, sx + 2, y + 1), (70, 70, 68))
        s.rect(sx - 2, y - 1, sx + 2, m, (70, 70, 68)); s.rect(sx - 2, m, sx + 2, y1, (42, 42, 41))


def stack(s, x, y, w, L, F, draw, cols, rows, tiers, gap=1.5):
    """Stacked boxes, without a pallet (that is a separate thing in the mod): draw(x, y, w, L, F, top, column, row) paints one. The upper tier shows its lids, the lower ones only their front."""
    y1 = y + L + F
    s.edge(corners(x, y, x + w, y1)); s.body(corners(x, y, x + w, y1), (30, 30, 27))
    cw, rl, th = (w - gap * (cols - 1)) / cols, (L - gap * (rows - 1)) / rows, (F - gap * (tiers - 1)) / tiers
    for i in range(cols):
        bx = x + i * (cw + gap)
        for j in range(rows - 1): draw(bx, y + j * (rl + gap), cw, rl, 0, True, i, j)
        for t in range(tiers): draw(bx, y + L - rl + t * (th + gap), cw, rl, th, t == 0, i, rows - 1 + t)


# ------------------------------------------------------------------ the kinds
HEIGHT = {('Cargo', 'Tiny'): 30, ('Cargo', 'Small'): 29, ('Cargo', 'Medium'): 48, ('Cargo', 'Large'): 54, ('Ammo', 'Tiny'): 29, ('Ammo', 'Small'): 27, ('Ammo', 'Medium'): 50,
          ('Gun', 'Tiny'): 25, ('Gun', 'Small'): 25, ('Gun', 'Medium'): 44, ('Missile', 'Tiny'): 30, ('Missile', 'Small'): 29, ('Missile', 'Medium'): 51,
          ('Instrument', 'Tiny'): 32, ('Instrument', 'Small'): 31, ('Instrument', 'Medium'): 56}


def crate(s, kind, size, view):
    a, b = SIZES[size]
    cw, cd = (b, a) if view == 'east' else (a, b)
    F = HEIGHT[kind, size]
    W, D = 64 * cw, 64 * cd
    x, w, L = (SLOT - W) / 2 + EDGE, W - 2 * EDGE, D * .75 - 2 * EDGE + 3
    y1 = (SLOT + D) / 2 - EDGE
    y = y1 - F - L
    m, cx, cy = y + L, SLOT / 2, y + L / 2
    long_side = size != 'Small' and view != 'east' or size == 'Small' and view == 'east'
    along = 'h' if long_side else 'v'
    face = ('hinge' if view == 'north' else 'latch') if long_side else 'end'
    turn = 0 if long_side else 90 if view == 'east' or view == 'south' else -90
    fc = lambda c, f=.55: times(c, FRONT * f)

    if kind == 'Cargo':
        wood(s, x, y, w, L, F, CARGO, along, face)
        ink, side = times(CARGO, .74), 1 if view != 'north' else -1
        if size == 'Tiny':
            s.mark(cx, cy, turn, text(WHITE, [4, 8, 3], 3.4))
        else:
            s.mark(cx, cy, turn, upright(WHITE, 6))
            reach = (w if long_side else L) * .25
            for d, t in ((-reach, text(ink, [5, 9, 4], 4.4)), (reach, text(WHITE, [3, 7], 3, second=False))):
                s.mark(cx + (d * side if long_side else 0), cy + (0 if long_side else d * side), turn, t)
        if face != 'end': s.mark(cx, m + F * (.76 if size == 'Tiny' else .4), 0, text(fc(CARGO, .6), [3, 6, 3, -1, 2, 3], 3.6, second=size != 'Tiny'))

    elif kind == 'Ammo':
        if size == 'Tiny':  # three steel ammunition cans, strapped together
            s.edge(corners(x, y, x + w, y1)); s.body(corners(x, y, x + w, y1), (30, 32, 26))
            if view != 'east':
                cwid = (w - 3) / 3
                for i in range(3):
                    bx = x + i * (cwid + 1.5)
                    s.rect(bx, y, bx + cwid, m, CAN); s.rect(bx + 2, y + 3, bx + cwid - 2, m - 3, CAN, 1.1); s.rect(bx + cwid / 2 - 2, y + 9, bx + cwid / 2 + 2, m - 9, CAN, .66)
                    s.rect(bx, m, bx + cwid, y1, CAN, FRONT); s.rect(bx, m + 4, bx + cwid, m + 5.5, CAN, FRONT * .72)
                    if view == 'south': s.rect(bx + cwid / 2 - 3, m + 1, bx + cwid / 2 + 3, m + 13, CAN, FRONT * 1.25); s.rect(bx + cwid / 2 - 1.5, m + 8, bx + cwid / 2 + 1.5, m + 11, CAN, FRONT * .6)
                    s.mark(bx + cwid / 2, y1 - 6, 0, text(YELLOW, [3, 5], 2.6, second=False))
            else:
                rl = (L - 3) / 3
                for i in range(3):
                    by = y + i * (rl + 1.5)
                    s.rect(x, by, x + w, by + rl, CAN); s.rect(x + 3, by + 2, x + w - 3, by + rl - 2, CAN, 1.1); s.rect(x + 14, by + rl / 2 - 2, x + w - 14, by + rl / 2 + 2, CAN, .66)
                s.rect(x, m, x + w, y1, CAN, FRONT); s.rect(x, m + 4, x + w, m + 5.5, CAN, FRONT * .72); s.rect(x + 5, m + 9, x + w - 5, y1 - 4, CAN, FRONT * 1.1)
                s.mark(cx, m + 16, 0, text(YELLOW, [5, 9, 3, 7], 3.6))
            straps(s, [cx] if view == 'east' else [], y, m, y1)
        elif size == 'Small':
            wood(s, x, y, w, L, F, TIMBER, along, face, iron=(74, 74, 70))
            d = (w if long_side else L) * .27 * (-1 if view == 'north' else 1)
            s.mark(cx, cy, 0, triangle(8))
            s.mark(cx + (d if long_side else 0), cy + (0 if long_side else d), turn, text(INK, [3, 6, 4], 4.4))
            s.mark(cx - (d if long_side else 0), cy - (0 if long_side else d), turn, shells(INK))
            if long_side: s.mark(cx, m + F * .42, 0, text(fc(TIMBER, .42), [4, 7, 3, -1, 4, 6], 4))
        else:
            cols, rows, tiers = (2, 4, 3) if view != 'east' else (4, 2, 3)
            def one(bx, by, bw, bl, bf, top, i, j):
                if top: s.rect(bx, by, bx + bw, by + bl, TIMBER, (1, .95, 1.03)[(i + j) % 3])
                if top and view != 'east': s.rect(bx, by + bl / 2 - .6, bx + bw, by + bl / 2 + .6, TIMBER, .87)
                if top and view == 'east': s.rect(bx + bw / 2 - .6, by, bx + bw / 2 + .6, by + bl, TIMBER, .87)
                if top and (i + j) % 2: s.mark(bx + bw / 2, by + bl / 2, 0 if view != 'east' else 90, text(INK, [3, 6, 4], 3.4, second=False))
                if not bf: return
                fy = by + bl
                s.rect(bx, fy, bx + bw, fy + bf, TIMBER, FRONT * (1, .94, 1.05)[(i + j) % 3]); s.rect(bx, fy + 3, bx + bw, fy + 4.2, TIMBER, FRONT * .76)
                if view == 'east': s.rect(bx + bw / 2 - 5, fy + 6.5, bx + bw / 2 + 5, fy + 9.5, TIMBER, FRONT * 1.3)
                else:
                    s.mark(bx + bw / 2 + 5, fy + 9, 0, text(fc(TIMBER, .42), [4, 7, 3], 3.2, second=False))
                    for q in (.18, .84): s.rect(bx + bw * q - 2, fy + 1, bx + bw * q + 2, fy + 7, (60, 60, 57), .85)
            stack(s, x, y, w, L, F, one, cols, rows, tiers)
            straps(s, [x + w * .25, x + w * .75] if view != 'east' else [x + w * .25 + .4, x + w * .75 - .4], y, m, y1)
            s.mark(cx, cy, 0, triangle(11))

    elif kind == 'Gun':
        if size == 'Medium':
            cols, rows, tiers = (1, 3, 2) if view != 'east' else (3, 1, 2)
            def one(bx, by, bw, bl, bf, top, i, j):
                h = view != 'east'
                if top: s.rect(bx, by, bx + bw, by + bl, OLIVE)
                if top and h:
                    s.rect(bx, by + bl / 2 - .7, bx + bw, by + bl / 2 + .7, OLIVE, .88)
                    for q in (.09, .86): s.rect(bx + bw * q, by, bx + bw * q + 6, by + bl, OLIVE, 1.1)
                    s.mark(cx + (-16 if view == 'south' else 16), by + bl / 2, 0, rifle(times(OLIVE, .5), 1.05)); s.mark(cx + (24 if view == 'south' else -24), by + bl / 2 - 1, 0, text(times(OLIVE, .55), [3, 6, 3], 3.6))
                elif top:
                    s.rect(bx + bw / 2 - .7, by, bx + bw / 2 + .7, by + bl, OLIVE, .88)
                    for q in (.09, .86): s.rect(bx, by + bl * q, bx + bw, by + bl * q + 5, OLIVE, 1.1)
                    s.mark(bx + bw / 2, by + bl * .42, 90, rifle(times(OLIVE, .5), 1.05)); s.mark(bx + bw / 2, by + bl * .74, 90, text(times(OLIVE, .55), [3, 6, 3], 3.6))
                if not bf: return
                fy, o = by + bl, times(OLIVE, FRONT)
                s.rect(bx, fy, bx + bw, fy + bf, o); s.rect(bx, fy + 3.5, bx + bw, fy + 5, o, .74)
                if h:
                    for q in (.28, .72): s.rect(bx + bw * q - 3, fy, bx + bw * q + 3, fy + 9, (58, 58, 55), .9 if view == 'south' else .7)
                    for q in (0, 1): s.rect(bx + (bw - 4.5) * q, fy + 6.5, bx + (bw - 4.5) * q + 4.5, fy + bf - 1.5, o, 1.18)
                    s.mark(cx, fy + 11, 0, text(times(o, .5), [4, 7, 3, -1, 4], 4, second=False))
                else: s.rect(bx + bw / 2 - 8, fy + 8, bx + bw / 2 + 8, fy + 11.5, (134, 116, 84), .78); s.rect(bx + bw / 2 - 8, fy + 11.5, bx + bw / 2 + 8, fy + 13, o, .7)
            stack(s, x, y, w, L, F, one, cols, rows, tiers)
            straps(s, [x + w * .17, x + w * .83] if view != 'east' else [], y, m, y1)
        else:
            inset = 0 if long_side else 3
            wood(s, x + inset, y, w - 2 * inset, L, F, OLIVE, along, face, iron=(70, 70, 66))
            ink = times(OLIVE, .5)
            if size == 'Tiny': s.mark(cx, cy - 4, turn, rifle(ink, .8)); (s.mark(cx, cy + 9, 0, text(ink, [3, 6, 3], 3, second=False)) if turn == 0 else None)
            else:
                d = 21 * (-1 if view == 'north' else 1)
                s.mark(cx - (d * .8 if long_side else 0), cy - (0 if long_side else d * .8), turn, rifle(ink, 1.25))
                s.mark(cx + (d * 1.3 if long_side else 0), cy + (0 if long_side else d * 1.3), turn, text(ink, [3, 6, 3], 4))
            if face == 'end': s.rect(cx - 8, m + F * .5, cx + 8, m + F * .66, (134, 116, 84), .8)
            if size == 'Small' and long_side: s.mark(cx, m + F * .42, 0, text(times(OLIVE, FRONT * .5), [4, 7, 3, -1, 5], 4))

    elif kind == 'Missile':
        def tags(fx, fy, big):  # explosive label, stencil, round humidity gauge
            s.mark(fx - big * 1.35, fy, 0, box(-4, -3, 4, 3, tint(RED, 1)) + box(-2.5, -.7, 2.5, .7, tint(WHITE, 1)))
            s.mark(fx + big * .1, fy - 1, 0, text(times(WHITE, .82), [3, 7, 3], 2.8))
            s.add('Marks', '<g transform="translate(%g,%g)"><circle r="3" fill="%s"/><circle r="1.7" fill="%s"/></g>' % (fx + big * 1.5, fy, tint((40, 42, 38), 1), tint((150, 140, 150), 1)))
        if size == 'Medium':
            s.edge(rounded(x, y, x + w, y1, 6)); s.body(rounded(x, y, x + w, y1, 6), (30, 32, 29))
            half = (F - 1) / 2
            for t in (0, 1):
                if view != 'east':
                    rl = (L - 2) / 2
                    if t == 0: plastic(s, x, y, w, rl, 1, PLASTIC, 'h', None, ribs=4, edge=False); s.rect(x, y + rl, x + w, y + rl + 2, (30, 32, 29))
                    plastic(s, x, y + rl + 2 + t * (half + 1), w, rl, half, PLASTIC, 'h', face, ribs=4, edge=False, lid=t == 0)
                else:
                    bw = (w - 2) / 2
                    for i in (0, 1): plastic(s, x + i * (bw + 2), y + t * (half + 1), bw, L, half, PLASTIC, 'v', 'end', ribs=4, edge=False, lid=t == 0)
            if view == 'south':
                for t in (0, 1): tags(cx, m + t * (half + 1) + half * .75, 11)
            if view != 'east':
                for q in (.25, .75): s.mark(cx, y + L * q, 0, missile(times(PLASTIC, .5), 1.2))
            else:
                for q in (.25, .75): s.mark(x + w * q, cy, 90, missile(times(PLASTIC, .5), 1.0))
            straps(s, [x + w * .06 + 3, x + w * .94 - 3] if view != 'east' else [], y + 1, m, y1)
        else:
            inset = 0 if long_side else 3
            plastic(s, x + inset, y, w - 2 * inset, L, F, PLASTIC, along, face, ribs={'Tiny': 2, 'Small': 4}[size])
            s.mark(cx, cy, turn, missile(times(PLASTIC, .5), .62 if size == 'Tiny' else .85))
            if face == 'latch': tags(cx, m + F * .72, 11 if size == 'Small' else 9)
            if size == 'Small' and not long_side: s.mark(cx, cy + (31 if view == 'south' else -31), 0, box(-9, -3.2, 9, 3.2, tint(WHITE, .95)) + box(-7, -1.3, 3, -.2, tint(INK, 1)) + box(-7, .8, 6, 1.7, tint(INK, 1)))

    else:  # Instrument: thick ribs, bumper corners, a white shipping label and a red "fragile" tag
        plastic(s, x, y, w, L, F, DARK, along, face, r=7, ribs={'Tiny': 2, 'Small': 4, 'Medium': 4}[size])
        for bx in (x, x + w - 9):  # corner bumpers
            for by in (y, m - 8): s.add('Detail', poly(rounded(bx, by, bx + 9, by + 8, 3 if by == y else .5), tint(DARK, .8)))
            s.rect(bx, m, bx + 9, m + F * .3 - 2, DARK, FRONT * .82); s.rect(bx + (0 if bx == x else 1), y1 - 9, bx + (8 if bx == x else 9), y1 - 3, DARK, FRONT * .82)
        if size == 'Medium' and view != 'east':  # rack case: recessed handles in the front
            for q in (.34, .66):
                hx, hy = x + w * q, m + F * .52
                s.rect(hx - 11, hy, hx + 11, hy + 15, DARK, FRONT * .5); s.rect(hx - 8, hy + 3, hx + 8, hy + 7.5, DARK, FRONT * 1.6)
        lx, ly = (cx + (w * .125 if size != 'Tiny' else 0), cy) if along == 'h' else (cx, cy + (L * .125 if size != 'Tiny' else 0))
        if view == 'north': lx, ly = 2 * cx - lx, 2 * cy - ly
        label = box(-8, -5, 8, 5, tint(WHITE, 1)) + box(-6, -3.2, 2, -1.8, tint(INK, 1)) + box(-6, -.6, 5, .5, tint(INK, 1)) + box(-6, 1.7, 0, 2.9, tint(INK, 1)) + box(2.5, 1.5, 6, 3.4, tint((70, 104, 130), 1))
        s.mark(lx, ly, turn, label)
        if size != 'Tiny': s.mark(2 * cx - lx, 2 * cy - ly, turn, upright(RED, 7.5))
        if face == 'latch' and size != 'Medium': s.mark(cx, m + F * .72, 0, text(times(WHITE, .8), [3, 7, 3], 2.8, second=False))


for kind, sizes in KINDS.items():
    s = Sheet()
    for row, size in enumerate(sizes):
        for col, view in enumerate(('south', 'east', 'north')):
            s.at = 'translate(%d,%d)' % (col * SLOT, row * SLOT)
            crate(s, kind, size, view)
    d, nodes = document('Crates_' + kind, SLOT * SCALE * 4, [(n, ''.join(v), 'scale(%d)' % SCALE) for n, v in s.layers.items()])
    export(d, nodes, ART + '/Krita/Crates_' + kind + '_sheet.png')
    save(d, nodes, 'Crates_' + kind)
