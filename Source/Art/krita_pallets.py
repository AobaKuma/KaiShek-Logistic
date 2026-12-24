# Cargo pallets and the hand pallet jack. Run after krita_common.py and krita_crates.py's helpers, then flush(), then pallets_slice.py:
# exec krita_common.py, then krita_crates.py up to its drawing loop (HELPERS below shows how), then this file.
# Same scale and style as the crates: 64 units per cell, 3 unit outline, flat colour, one row per thing, columns south / east / north.
#
# A pallet fills its whole footprint and its front edge hangs FACE units below it, so a crate of the same size still shows a strip of
# wood underneath. The jack is drawn with its forks to the back: north has them at the bottom, south at the top.
PALLETS = {'Small': (1, 2), 'Medium': (2, 2), 'Large': (3, 2)}
FACE, LIP = 11, 5   # height of the front edge, and how much of it lies outside the footprint
WOOD, JACK, STEEL, RUBBER = (150, 132, 98), (178, 142, 48), (120, 122, 122), (44, 44, 44)
BOARD = (1, .94, 1.05, .97, 1.03, .92, 1.01, .96)  # every board has aged differently


def pallet(s, a, b, view, seed):
    cw, cd = (b, a) if view == 'east' else (a, b)
    W, D = 64 * cw, 64 * cd
    x, y = (SLOT - W) / 2 + EDGE - 1, (SLOT - D) / 2 + EDGE - 1
    x1, y1 = SLOT - x, (SLOT + D) / 2 + LIP
    w, m = x1 - x, y1 - FACE
    s.edge(corners(x, y, x1, y1))
    s.body(corners(x, y, x1, m), WOOD, .4)      # the gaps between the boards
    s.body(corners(x, m, x1, y1), WOOD, .3)     # the openings for the forks
    across = (a >= b) == (view != 'east')       # boards run along the short side of the pallet: across = they run down the picture
    if a == b: across = view == 'east'
    if across:
        for q in (0, .5, 1): s.rect(x + 0, y + (m - y - 9) * q, x1, y + (m - y - 9) * q + 9, WOOD, .62)
        n = round(w / 21)
        bw = (w - 3.2 * (n - 1)) / n
        for i in range(n):
            f = BOARD[(i * 3 + seed) % 8]
            bx = x + i * (bw + 3.2)
            s.rect(bx, y, bx + bw, m, WOOD, f)
            s.rect(bx, m, bx + bw, m + 3, WOOD, f * .66)
            for q in (y + 5, (y + m) / 2 - 1, m - 7): s.rect(bx + bw / 2 - 1.2, q, bx + bw / 2 + 1.2, q + 2.4, WOOD, .55)
    else:
        for q in (0, .5, 1): s.rect(x + (w - 9) * q, y, x + (w - 9) * q + 9, m, WOOD, .62)
        n = round((m - y) / 21)
        bh = (m - y - 3.2 * (n - 1)) / n
        for i in range(n):
            f = BOARD[(i * 3 + seed) % 8]
            by = y + i * (bh + 3.2)
            s.rect(x, by, x1, by + bh, WOOD, f)
            for q in (x + 4, (x + x1) / 2 - 1.2, x1 - 6.4): s.rect(q, by + bh / 2 - 1.2, q + 2.4, by + bh / 2 + 1.2, WOOD, .55)
        s.rect(x, m, x1, m + 3, WOOD, .66)
    blocks = 2 if cw == 1 else cw + 1           # blocks between the deck and the bottom boards
    bw = 13
    for i in range(blocks):
        bx = x + (w - bw) * i / (blocks - 1)
        s.rect(bx, m + 3, bx + bw, y1 - 2, WOOD, .7)
    s.rect(x, y1 - 2.4, x1, y1, WOOD, .6)


def tyre(s, made):
    shapes, fill = made
    s.edge(*shapes); s.add('Body', fill)


def tiller(s, x, y, reach):
    """The tiller standing up from the pump at (x, y): a black pole and a closed loop grip, reach units tall on the picture."""
    top = y - reach
    ring, hole = rounded(x - 10, top - 15, x + 10, top + 1, 5), rounded(x - 5.6, top - 10.8, x + 5.6, top - 3.6, 2.5)
    s.edge(corners(x - 2.6, top, x + 2.6, y)); s.edge(ring)
    s.add('Marks', box(x - 2.6, top, x + 2.6, y, tint(RUBBER, 1.35)) + box(x - 2.6, top, x - .8, y, tint(RUBBER, 1.75)))
    s.add('Marks', poly(ring, tint(RUBBER, 1.5)) + poly(hole, tint(RUBBER, .45)) + box(x - 1, top - 10.8, x + 1, top - 3.6, tint(RUBBER, 1.2)))


def jack(s, view):
    """Forks 78 units long and 38 wide over both; a pump housing and a steered twin wheel in front of them, and the tiller standing up."""
    c = SLOT / 2
    if view == 'east':
        # seen from the side and above: forks to the left, handle to the right
        l, r, top = c - 58, c + 24, c - 17
        for fy in (top, top + 25):
            s.edge([(l, fy + 3), (l + 7, fy), (r - 5, fy), (r - 5, fy + 10), (l + 7, fy + 10), (l, fy + 7.5)])       # the tips are cut to a wedge
            s.add('Body', fade([(l, fy + 3), (l + 7, fy), (r - 10, fy), (r - 10, fy + 6.5), (l + 7, fy + 6.5), (l, fy + 5.5)], tint(JACK, 1.06), tint(JACK, .66), 'right'))
            s.body([(l, fy + 5.5), (l + 7, fy + 6.5), (r - 5, fy + 6.5), (r - 5, fy + 10), (l + 7, fy + 10), (l, fy + 7.5)], JACK, .62)
            s.rect(l + 8, fy + 2, l + 22, fy + 4.6, JACK, .8)
            s.rect(l + 9, fy + 8, l + 17, fy + 11.5, RUBBER, .9)
        # the body is flush with the outer edges of the forks and narrows towards the pump
        head = [(r - 10, top), (r - 4, top), (r + 12, top + 8), (r + 12, top + 28), (r - 4, top + 35), (r - 10, top + 35)]
        s.edge(head); s.body(head, JACK, 1.05); s.body([(r - 10, top + 30), (r - 4, top + 30), (r + 12, top + 22), (r + 12, top + 28), (r - 4, top + 35), (r - 10, top + 35)], JACK, .66)
        tyre(s, wheel(r + 19, top + 37.5, 8.5, 8, tint(RUBBER, 1.6), tint(RUBBER, .85), tint(STEEL, 1.05)))
        s.edge(corners(r + 11, top + 8, r + 25, top + 24)); s.body(corners(r + 11, top + 8, r + 25, top + 24), STEEL, .95); s.rect(r + 11, top + 20, r + 25, top + 24, STEEL, .62); s.rect(r + 14, top + 11, r + 21, top + 15, STEEL, 1.25)
        tiller(s, r + 18, top + 13, 22)
        return
    up = view == 'north'                         # the handle side is up
    v = lambda k: c + (-k if up else k)          # k grows towards the handle
    span = lambda k0, k1: (min(v(k0), v(k1)), max(v(k0), v(k1)))
    for side in (-1, 1):
        fx = c + side * 13.5
        tip0, tip1 = span(-58, -52)
        j0, j1 = span(-58, 15)                   # the part in front of the body: darker towards it
        fork = [(fx - 3.2, v(-58)), (fx + 3.2, v(-58)), (fx + 5.5, v(-51)), (fx + 5.5, v(16)), (fx - 5.5, v(16)), (fx - 5.5, v(-51))]
        s.edge(fork)
        s.add('Body', fade(fork, tint(JACK, 1.06), tint(JACK, .66), 'up' if up else 'down'))
        s.add('Body', fade([(fx + 1.6, v(-58)), (fx + 3.2, v(-58)), (fx + 5.5, v(-51)), (fx + 5.5, v(16)), (fx + 3.4, v(16)), (fx + 3.4, v(-51))], tint(JACK, .8), tint(JACK, .5), 'up' if up else 'down'))
        if up: s.rect(fx - 3.2, tip1 - 2, fx + 3.2, tip1, JACK, .7)
        w0, w1 = span(-48, -36)
        s.rect(fx - 2.6, w0, fx + 2.6, w1, JACK, .55); s.rect(fx - 1.8, w0 + 2, fx + 1.8, w1 - 2, RUBBER, 1)
    # the body is flush with the outer edges of the forks and narrows towards the pump
    h0, h1 = span(15, 38)
    head = [(c - 19, v(15)), (c + 19, v(15)), (c + 19, v(21)), (c + 11, v(38)), (c - 11, v(38)), (c - 19, v(21))]
    def wheels():
        for side in (-1, 1):
            x = c + side * 11.5
            tyre(s, wheel_end(x - 5, v(42) - 9, x + 5, v(42) + 9, tint(RUBBER, 1.7), tint(RUBBER, 1.25), tint(RUBBER, .75)))
    if up: wheels()                              # seen from behind the forks the wheels are on the far side of the body
    s.edge(head); s.body(head, JACK, 1.05)
    if up: s.body(corners(c - 19, h1 - 5, c + 19, h1), JACK, .66)
    else: s.body([(c - 13.8, h1 - 6), (c + 13.8, h1 - 6), (c + 11, h1), (c - 11, h1)], JACK, .66)
    if not up: wheels()
    p0, p1 = span(27, 46)
    pump = rounded(c - 7, p0, c + 7, p1, 3)
    s.edge(pump); s.body(pump, STEEL, .95); s.rect(c - 7, p1 - 5, c + 7, p1 - 1, STEEL, .62); s.rect(c - 4, p0 + 3, c + 2, p0 + 8, STEEL, 1.25)
    tiller(s, c, v(36), 18 if up else 24)


s = Sheet()
for row, (size, (a, b)) in enumerate(PALLETS.items()):
    for col, view in enumerate(('south', 'east', 'north')):
        s.at = 'translate(%d,%d)' % (col * SLOT, row * SLOT)
        pallet(s, a, b, view, row + col)
for col, view in enumerate(('south', 'east', 'north')):
    s.at = 'translate(%d,%d)' % (col * SLOT, 3 * SLOT)
    jack(s, view)
d, nodes = document('Pallets', SLOT * SCALE * 4, [(n, ''.join(v), 'scale(%d)' % SCALE) for n, v in s.layers.items()])
export(d, nodes, ART + '/Krita/Pallets_sheet.png')
save(d, nodes, 'Pallets')
