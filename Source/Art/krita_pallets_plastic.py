# Plastic cargo pallets. Run after krita_common.py and krita_boxes.py (krita_run.py: [['krita_boxes.py', 'krita_pallets_plastic.py']]),
# then flush(), then pallets_slice.py.
# The 2x2 one repeats the author's own drawing (貨盤.kra), with the slots spaced evenly; the other sizes continue its pattern: one sunken panel per cell,
# and slots that alternate between lying ones on the grid lines and standing ones halfway between them.
# Units are 1/64 cell. As in that drawing the plastic fills the whole footprint, so the outline lies outside it.
SIZES = {'Small': (1, 2), 'Medium': (2, 2), 'Large': (3, 2)}
RIM, FACE, HOLE = '#678a77', '#4a5f53', '#394d42'          # the deck's ribs; the front and the upper edge of a slot; the inside of a slot
PANEL = ((95, 127, 110), (99, 133, 115))                   # sunken panels, from the back of the pallet to the front
DECK, LIP = 3, 6                                           # the deck ends this far inside the footprint, the front this far outside


def slot(s, cx, cy, w, h):
    s.add('Marks', box(cx - w / 2, cy - h / 2, cx + w / 2, cy + h / 2, HOLE) + box(cx - w / 2, cy - h / 2, cx + w / 2, cy - h / 2 + 3, FACE))


def lines(length, cells, margin):
    """Where the slots of one direction lie: near both ends and on the lines between the cells; and halfway between those."""
    on = [margin] + [length * i / cells for i in range(1, cells)] + [length - margin]
    return on, [(p + q) / 2 for p, q in zip(on, on[1:])]


def pallet(s, cw, cd):
    W, D = 64 * cw, 64 * cd
    x, y, H = (SLOT - W) / 2, (SLOT - D) / 2, D - DECK
    bottom = y + D + LIP
    s.edge(rounded(x, y, x + W, bottom, 3))
    s.add('Body', poly(rounded(x, y, x + W, bottom, 3), FACE) + poly(rounded(x, y, x + W, y + H, 3), RIM))
    mix = lambda t: '#%02x%02x%02x' % tuple(round(a + (b - a) * t) for a, b in zip(*PANEL))
    for j in range(cd):
        y0, y1 = y + (H * j / cd + 4.5 if j else 7), y + (H * (j + 1) / cd - 4.5 if j < cd - 1 else H - 7)
        for i in range(cw):
            x0, x1 = x + (64 * i + 4 if i else 7), x + (64 * (i + 1) - 4 if i < cw - 1 else W - 7)
            s.add('Detail', fade(corners(x0, y0, x1, y1), mix((y0 - y) / H), mix((y1 - y) / H), 'down', 0))
    (gx, mx), (gy, my) = lines(W, cw, 14), lines(H, cd, 12.5)
    for v in gy:
        for u in mx: slot(s, x + u, y + v, 7, 17)          # standing
    for v in my:
        for u in gx: slot(s, x + u, y + v, 18, 7)          # lying
    first, wide = (24, 18) if cw > 1 else (18, 14)         # openings for the forks
    for i in range(cw + 1):
        u = x + first + (W - 2 * first) * i / cw
        s.add('Marks', box(u - wide / 2, bottom - 7, u + wide / 2, bottom - 2, HOLE))


s = Sheet()
for row, (a, b) in enumerate(SIZES.values()):
    for col, view in enumerate(('south', 'east', 'north')):
        s.at = 'translate(%d,%d)' % (col * SLOT, row * SLOT)
        pallet(s, *((b, a) if view == 'east' else (a, b)))
d, nodes = document('Pallets_Plastic', SLOT * SCALE * 3, s.group('Pallets_Plastic', EDGE))
export(d, nodes, ART + '/Krita/Pallets_Plastic_sheet.png')
save(d, nodes, 'Pallets_Plastic')
