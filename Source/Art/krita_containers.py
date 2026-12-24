# The 2x3 supply container, after ISOContainer_Basic.kra: corrugated roof and walls, corner castings, hazard strips, a door end with
# four locking bars. Run after krita_common.py and krita_crates.py's helpers, then flush(), then containers_slice.py.
# Same scale and style as the crates (64 units per cell), but with a wider outline, see LINE; columns south / east / north.
#
# The shell is drawn in grey and takes its colour from the def (CutoutComplex, <color>): sheet row = picture, Containers_mask.png = mask.
# Whatever goes through fixed() keeps its own colour: castings, hazard strips, locking bars, hinges.
SHELL, IRON, HAZARD = (255, 255, 255), (84, 84, 82), (196, 178, 84)
ROOF, WALL = .93, .62        # brightness of the lit roof and of the upright faces
LINE = 4.5                   # outline: 0.07 cells, as on the vanilla AncientLargeContainer; the crates' 3 units look thin on something this big
FACE = 60                    # height of the upright face


class Paintable(Sheet):
    def __init__(self):
        Sheet.__init__(self); self.layers = {k: [] for k in ('Outline', 'Body', 'Detail', 'Fixed', 'MaskShell', 'MaskFixed')}
    def edge(self, *shapes): self.add('Outline', outline(shapes, 2 * LINE))
    def shell(self, x0, y0, x1, y1): self.edge(corners(x0, y0, x1, y1)); self.add('MaskShell', box(x0, y0, x1, y1, '#ff0000'))
    def grey(self, x0, y0, x1, y1, f, layer='Detail'): self.rect(x0, y0, x1, y1, SHELL, f, layer)
    def fixed(self, x0, y0, x1, y1, c, f=1): self.rect(x0, y0, x1, y1, c, f, 'Fixed'); self.add('MaskFixed', box(x0, y0, x1, y1, '#000000'))


def casting(s, x0, y0, x1, y1, f=1):
    """A corner casting: a dark block, lighter in the middle where the lifting hole's cheek catches the light."""
    s.fixed(x0, y0, x1, y1, IRON, .62 * f)
    if x1 - x0 > y1 - y0: s.fixed(x0 + (x1 - x0) * .24, y0, x1 - (x1 - x0) * .24, y1, IRON, f)
    else: s.fixed(x0, y0 + (y1 - y0) * .24, x1, y1 - (y1 - y0) * .24, IRON, f)


def hazard(s, x0, y0, x1, y1, f=1):
    s.fixed(x0, y0, x1, y1, (58, 58, 54), f)
    across = x1 - x0 > y1 - y0
    h, n = (y1 - y0, x1 - x0) if across else (x1 - x0, y1 - y0)
    count = int((n - h - 2.6) // 5.6) + 1
    k = (n - h - 2.6 - 5.6 * (count - 1)) / 2        # whole stripes only, centred on the strip
    for _ in range(count):
        p = [(k + h, 0), (k + h + 2.6, 0), (k + 2.6, h), (k, h)]
        s.add('Fixed', poly([(x0 + u, y0 + v) if across else (x0 + v, y0 + u) for u, v in p], tint(HAZARD, f)))
        k += 5.6


def ribs(s, x0, y0, x1, y1, down, f, pitch=12, deep=.93):
    """Corrugation: down = the grooves run down the picture. Low contrast, so that it reads as one surface in game."""
    n = round(((x1 - x0) if down else (y1 - y0)) / pitch)
    p = ((x1 - x0) if down else (y1 - y0)) / n
    for i in range(n):
        a = (x0 if down else y0) + p * (i + .5)
        if down: s.grey(a, y0, a + p / 2, y1, f * deep)
        else: s.grey(x0, a, x1, a + p / 2, f * deep)


def stencil(s, x, y, widths, h=2.4, f=.4):
    for w in widths:
        if w > 0: s.grey(x, y, x + w, y + h, f)
        x += abs(w) + 1.2


def container(s, view):
    cw, cd = (3, 2) if view == 'east' else (2, 3)
    W, D = 64 * cw, 64 * cd
    x, x1 = (SLOT - W) / 2 + LINE, (SLOT + W) / 2 - LINE
    y1 = (SLOT + D) / 2 - LINE
    m = y1 - FACE
    y = m - (D * .75 - 2 * LINE)
    side = view == 'east'
    s.shell(x, y, x1, y1)
    s.grey(x, y, x1, m, ROOF, 'Body'); s.grey(x, m, x1, y1, WALL, 'Body')

    # roof: a plain frame around the sheet, which lies a little lower and so is shaded along its top edge
    rim = 8
    s.grey(x + rim, y + rim, x1 - rim, m - 5, ROOF * .96)
    ribs(s, x + rim, y + rim, x1 - rim, m - 5, side, ROOF * .96, deep=.91)
    s.grey(x + rim, y + rim, x1 - rim, y + rim + 2.2, ROOF * .72)
    s.grey(x, m - 1.6, x1, m, ROOF * 1.06)
    if side:   # castings lie along the long rails, the hazard strips on the end rails
        for a, b in ((x + 1, x + 15), (x1 - 15, x1 - 1)):
            casting(s, a, y + 1, b, y + 6.5); casting(s, a, m - 7, b, m - 2)
        for a in (x + 1, x1 - 6.5): hazard(s, a, y + 10, a + 5.5, y + 32); hazard(s, a, m - 32, a + 5.5, m - 10)
    else:
        for a in (x + 1, x1 - 6.5): casting(s, a, y + 1, a + 5.5, y + 14); casting(s, a, m - 14, a + 5.5, m - 1)
        for a, b in ((x + 10, x + 34), (x1 - 34, x1 - 10)): hazard(s, a, y + 1, b, y + 6.5); hazard(s, a, m - 7, b, m - 1.5)

    # upright face: a header and a sill, between them corrugated sheet or the doors
    top, low = m + 9, y1 - 6
    s.grey(x, m, x1, m + 1.6, WALL * 1.14)
    s.grey(x, y1 - 5, x1, y1, WALL * .86); s.grey(x, low - 1.2, x1, low, WALL * 1.14)
    for a, b in ((x + 1, x + 15), (x1 - 15, x1 - 1)): casting(s, a, m + 2, b, m + 7.5, .82); casting(s, a, y1 - 5, b, y1, .82)
    if view != 'south':
        ribs(s, x + 7, top, x1 - 7, low - 1.2, True, WALL, deep=.9)
        s.grey(x + 7, top, x1 - 7, top + 1.8, WALL * .74)
        for a in (x + 6, x1 - 7): s.grey(a, top, a + 1, low - 1.2, WALL * .8)
        stencil(s, x + 12, top + 10, [5, 9, 4], 3); stencil(s, x + 12, top + 15, [3, 6, 2, 5], 2)
        if side:
            for q in (.36, .64): s.fixed(x + (x1 - x) * q - 7, y1 - 4.4, x + (x1 - x) * q + 7, y1 - .4, IRON, .5)   # fork pockets
            stencil(s, x1 - 42, low - 14, [4, 8, 3, 9], 3); stencil(s, x1 - 42, low - 8.6, [7, 5, 10], 2)
        return
    c = SLOT / 2
    s.grey(x + 5, top, x1 - 5, low - 1.2, WALL * .84)                                              # the gap around the leaves
    for a, b in ((x + 6.4, c - .9), (c + .9, x1 - 6.4)):
        s.grey(a, top + 1.4, b, low - 2.4, WALL * 1.02)
        for q in (.22, .5, .78):                                                                   # pressed folds
            fy = top + (low - top) * q
            s.grey(a + 4, fy - 2, b - 4, fy + 1, WALL * .88); s.grey(a + 4, fy + 1, b - 4, fy + 2.2, WALL * 1.12)
    for hx in (x + 1, x1 - 4.4):
        for q in (.18, .5, .82): s.fixed(hx, top + (low - top) * q - 3, hx + 3.4, top + (low - top) * q + 3, IRON, .6)
    for d in (-36, -15, 15, 36):                                                                   # locking bars, each in two keepers, with a handle
        bx, turn = c + d, 1 if d < 0 else -1
        for ky in (m + 5, y1 - 5.5): s.grey(bx - 4, ky, bx + 4, ky + 4, WALL * 1.4)
        s.fixed(bx - 1.9, m + 3, bx + 1.9, y1 - 2, IRON, 1.02); s.fixed(bx + .7, m + 3, bx + 1.9, y1 - 2, IRON, .74)
        hy = top + (low - top) * .64
        a, b = sorted((bx - turn * 1.9, bx - turn * 13))
        s.fixed(a, hy - 1.5, b, hy + 1.5, IRON, .8)
        e = bx - turn * 11.5
        s.fixed(e - 1.4, hy - 3.2, e + 1.4, hy + 3.2, IRON, .62)
    stencil(s, c + 19, top + 4, [4, 7], 2.6); stencil(s, c + 19, top + 8, [6, 4], 1.8)


s = Paintable()
for col, view in enumerate(('south', 'east', 'north')):
    s.at = 'translate(%d,0)' % (col * SLOT)
    container(s, view)
s.layers['MaskShell'].insert(0, box(0, 0, SLOT * 3, SLOT * 3, '#000000'))
d, nodes = document('Containers', SLOT * SCALE * 3, [(n, ''.join(v), 'scale(%d)' % SCALE) for n, v in s.layers.items()])
export(d, nodes, ART + '/Krita/Containers_sheet.png')
export(d, nodes, ART + '/Krita/Containers_mask.png', 'Mask')
save(d, nodes, 'Containers')
