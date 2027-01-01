"""The ROC armed forces' aluminium bunk bed for four: one frame of thick light posts, two mattresses side by side on each of two tiers.
512 px = 4 cells on a 2 x 2 footprint, Graphic_Multi, west is east mirrored. After photographs of barracks rooms: teal mattresses,
with the emblem of the army issue sheet (a disc in a laurel wreath, top towards the head), a pillow of the same cloth, towels on a small rail under the long
sides of the upper tier, next to the posts at the foot end (east and west only). Left out: the quilt, the mosquito
net rods, the small guard rail, the shoes and basins below.

The camera looks from the south, so the upper tier is drawn further up the picture and the lower one shows only below it. Per side:
  BunkBed_<side>         the whole bed: blueprint, icon, packed, and the lower layer on the map
  BunkBed_Upper_<side>   the upper tier, posts and towel alone: CompBunkBed prints them again above the lower sleepers
  ..m                    masks for CutoutComplex, red the material of the frame, green the mattress (sheet colour). Both use the same one.
                         The red is weak, so that the frame stays the light grey of aluminium whatever metal it is built from.
                         Mattress and pillow are grey: their teal is uiIconColorTwo of the def, so medical, prisoner and slave beds keep vanilla's colours.
The pillows must stay where CompBunkBed.cs puts the heads (RiseVertical, LaneX, SouthHeadZ, ...).

Run with the texture skill's krita_run.py, flush() in a second call."""
LINE = .047 * 128              # vanilla furniture, 128 px per cell
RISE_V, RISE_H = 90, 150       # .70 and 1.17 cells: from the side both lower berths have to fit under the upper tier
at0 = 'translate(0 0)'
TUBE, TUBEL, FACE, TUBED = '#dededb', '#efefec', '#aeaeab', '#8d8d8a'
GREYS = {True: ('#9e9e9e', '#949494', '#848484'), False: ('#dadada', '#cccccc', '#b8b8b8')}      # mattress, lower and upper: light, base, dark
SEAM = {True: '#6a6a6a', False: '#989898'}
EMBLEM = {True: '#787878', False: '#a6a6a6'}                         # a little darker than the mattress and tinted with it, only a hint
PILLOW = {True: ('#cccccc', '#c4c4c4', '#b2b2b2'), False: ('#ffffff', '#f6f6f6', '#e0e0e0')}
RED, GREEN, BLACK = '#660000', '#00ff00', '#000000'


def rounded(x0, y0, x1, y1, r):
    return [(cx + r * cos(a + k * pi / 12), cy + r * sin(a + k * pi / 12)) for cx, cy, a in ((x1 - r, y1 - r, 0), (x0 + r, y1 - r, pi / 2), (x0 + r, y0 + r, pi), (x1 - r, y0 + r, 3 * pi / 2)) for k in range(7)]


def emblem(x, y, a):
    """A disc between two laurel branches of four leaves each that meet under it, turned by a."""
    disc = [(8 * cos(k * pi / 8), 8 * sin(k * pi / 8) - 4) for k in range(16)]
    out = [disc]
    for m in (1, -1):
        for k in range(4):                                                     # leaves as rhombs along the branch, pointing out and up
            t = pi * (.42 - .15 * k); u, v = 17 * cos(t), 16 * sin(t) - 2
            d = t - pi * .36; p, q = cos(d), sin(d)
            out.append([(m * (u + i * p - j * q), v + i * q + j * p) for i, j in ((-5, 0), (1, 3.6), (9, 0), (1, -3.6))])
    return [[(x + u * cos(a) - v * sin(a), y + u * sin(a) + v * cos(a)) for u, v in p] for p in out]


class Tier:
    """Shapes of one group, its fills, and the same fills in mask colours."""
    def __init__(self): self.shapes, self.fill, self.mask = [], '', ''
    def add(self, p, fill, mask=BLACK, outer=False):
        if outer: self.shapes.append(p)
        self.fill += fill if fill.startswith('<') else poly(p, fill)
        self.mask += poly(p, mask)

    def deck(self, x0, y0, x1, y1, head, lower):
        """One tier seen from above with its two berths, and the face of the frame below the front edge. head: the side of the pillows."""
        self.add(rounded(x0, y0, x1, y1 + 10, 4), FACE, RED, True)
        self.add(rounded(x0, y0, x1, y1, 4), TUBE, RED)
        a0, b0, a1, b1 = x0 + 7, y0 + 6, x1 - 7, y1 - 5
        self.add(corners(a0, b0, a1, b1), SEAM[lower], GREEN)
        upright = head in ('up', 'down')
        if upright: berths = ((a0, b0, 254, b1), (258, b0, a1, b1))
        else: m = (b0 + b1) / 2; berths = ((a0, b0, a1, m - 2), (a0, m + 2, a1, b1))
        for c0, d0, c1, d1 in berths:
            p = rounded(c0, d0, c1, d1, 5)
            self.add(p, shade(p, *GREYS[lower], across=upright), GREEN)
            cx, cy = (c0 + c1) / 2, (d0 + d1) / 2
            # the pillow, of the same cloth
            w, h = (42, 20) if upright else (22, 26)
            x, y = {'up': (cx, d0 + 26), 'down': (cx, d1 - 29), 'left': (c0 + 27, cy), 'right': (c1 - 27, cy)}[head]
            self.add(rounded(x - w - 3, y - h - 2, x + w + 3, y + h + 5, 10), SEAM[lower], GREEN)
            q = rounded(x - w, y - h, x + w, y + h, 9)
            self.add(q, shade(q, *PILLOW[lower]), GREEN)
            for p in emblem(cx, cy, {'up': 0, 'down': pi, 'left': -pi / 2, 'right': pi / 2}[head]): self.add(p, EMBLEM[lower], GREEN)

    def post(self, x, top, bottom, w=14):
        """A square post standing on the floor, centred on x, with its cap."""
        self.add(corners(x - w / 2, top, x + w / 2, bottom), TUBE, RED, True)
        self.add(corners(x + w / 2 - 5, top + 8, x + w / 2, bottom), FACE, RED)
        self.add(corners(x - w / 2, top, x + w / 2, top + 8), TUBEL, RED)
    def towel(self, x, y, w, h):
        """Hung over a rail, its upper edge at y."""
        self.add(corners(x - w / 2, y, x + w / 2, y + h), '#dfdfda', BLACK, True)
        self.add(corners(x - w / 2, y + 7, x + w / 2, y + h), '#cfcfca')
        self.add(corners(x - w / 2, y + h - 9, x + w / 2, y + h - 6), '#a9a9a4')
    def towel_rail(self, post, end, y, towels):
        """A thin tube from the post, bent up to the frame at its other end; y: the lower edge of the frame."""
        m = 1 if end > post else -1
        self.add(corners(end - 3, y - 4, end + 3, y + 20), TUBE, RED, True)
        self.add(corners(min(post, end + 3 * m), y + 14, max(post, end + 3 * m), y + 20), TUBE, RED, True)
        for x in towels: self.towel(x, y + 12, 26, 42)
    def group(self, name): return stroked(name, self.shapes, LINE / 2, at0, (name + ' fill', self.fill, at0))


def bed(side):
    """South and north see the foot or head end, east the long side with the heads to the left."""
    lower, upper = Tier(), Tier()
    x0, x1, y1 = 135, 377, 375
    y0, rise, head = (232, RISE_H, 'left') if side == 'east' else (160, RISE_V, 'up' if side == 'south' else 'down')
    lower.deck(x0, y0, x1, y1, head, True)                                         # from the south the upper tier covers the lower pillows
    ends = x0 + 6, x1 - 6
    for x in ends: upper.post(x, y0 - rise - 13, y0 - rise + 8)                    # of the far posts only the tops show
    upper.deck(x0, y0 - rise, x1, y1 - rise, head, False)
    if side == 'east': upper.towel_rail(366, 278, y1 - rise + 10, (343, 305))       # not seen from the ends of the bed
    for x in ends: upper.post(x, y1 - rise - 11, y1 + 10)
    return lower, upper


for side in ('south', 'north', 'east'):
    lower, upper = bed(side)
    d, n = document('BunkBed_' + side, 512, [
        ('Mask', box(0, 0, 512, 512, BLACK) + lower.mask + ''.join(poly(p, BLACK) + '<polygon points="%s" fill="none" stroke="#000000" stroke-width="6"/>' % pts(p) for p in upper.shapes) + upper.mask, at0),
        stroked('Edge', lower.shapes + upper.shapes, LINE, at0),          # full width outside; half of it between the tiers, or the lower berths drown in black
        lower.group('Lower'), upper.group('Upper')])
    path = TEX + '/Building/Furniture/ROCA/BunkBed'
    export(d, n, path + '_' + side + '.png')
    export(d, n, path + '_Upper_' + side + '.png', 'Upper')
    for name in ('_', '_Upper_'): export(d, n, path + name + side + 'm.png', 'Mask')
    save(d, n, 'BunkBed_' + side)
