# The folded TOW on a soldier's back (TOW_Worn). Run inside Krita after krita_common.py. No outline_width.py --soft or
# --drawn afterwards: the black line between launcher and tripod parts two separate things and stays.
# Not the big drawing made smaller: its parts would blur at this size. Three things make a TOW recognisable and are all that is drawn:
# the thick launcher with the thin front tube, the big sight box beside it, and the tripod, taken off and folded
# into a bundle of its own next to the launcher. Colour: the paint, one dark, two yellow bands.
# Drawn muzzle right, axis at y 256; grey parts are the paintable ones (red in the mask).
OUT = TEX + '/Building/Security/ROCA/TOW_Worn_'
P, PL, PD, K, KL, KD, Y, LEG, LEGL, LEGD, SEAM, STRAP = '#dcdcdc', '#efefef', '#bcbcbc', '#434742', '#525750', '#353834', '#dcb917', '#474745', '#545452', '#3a3a38', '#262625', '#6a6040'
# Proportions are measured on TOW_Gun.png (375 px long there, 456 here): x = 28 + (x_gun - 133) * 1.216, y = 256 + (y_gun - 258) * 1.216.
rear = [(28, 224), (42, 224), (54, 228), (160, 228), (160, 284), (54, 284), (42, 288), (28, 288)]
body = [(148, 225), (340, 225), (366, 233), (366, 279), (340, 287), (148, 287)]
front = corners(360, 233, 484, 279)
# The dark ends and the paint between them lie side by side with a small overlap. A dark part on top of a light one with the same edge
# would let the light one shine through along that edge.
sight_paint = corners(149, 145, 248, 222)
sight_ends = [[(136, 153), (144, 145), (150, 145), (150, 222), (136, 222)], [(247, 145), (253, 145), (261, 153), (261, 222), (247, 222)]]
eye = corners(118, 153, 140, 176)
knob = [(152, 282), (215, 282), (215, 298), (204, 316), (163, 316), (152, 298)]
def tripod(dy, tilt):
    """The folded tripod: three legs side by side under the head, feet to the left. dy: its axis; tilt: how much it leans, in units over its length."""
    m = lambda q: [(x, y + dy + tilt * (x - 150) / 200) for x, y in q]
    leg = lambda c: [(40, c - 8), (52, c - 12), (230, c - 10), (230, c + 10), (52, c + 12), (40, c + 8)]
    head = [(222, -34), (250, -34), (260, -22), (260, 22), (250, 34), (222, 34)]
    pan = corners(256, -13, 274, 13)
    fill = (''.join(poly(m(leg(c)), v) for c, v in ((-22, LEGL), (0, LEG), (22, LEGD))) + poly(m(corners(52, -12, 222, -10)), SEAM) + poly(m(corners(52, 10, 222, 12)), SEAM)
        + poly(m(corners(104, -34, 120, 34)), STRAP) + poly(m(pan), LEGD) + poly(m(head), LEGL))
    return fill
round_ = [(182, 234), (332, 234), (350, 243), (350, 269), (332, 278), (182, 278)]   # the loaded container, seen in the open launcher

def launcher(side):
    """side: the sight faces the viewer, so it lies over the tube."""
    dy = 73 if side else 0
    down = lambda q: [(x, y + dy) for x, y in q]
    e, ends = down(eye), [down(q) for q in sight_ends]
    stand_fill = tripod(182 if side else 334, 12 if side else -12)
    glass = corners(180, 238, 222, 274)
    fill = (shade(rear, KL, K, KD) + poly(rear[:2] + rear[-2:], KD) + box(97, 228, 112, 284, Y) + ('' if side else poly(knob, PD))
        + shade(front, PL, P, PD) + box(472, 233, 484, 279, PD) + shade(body, PL, P, PD) + shade(round_, KL, K, KD) + box(283, 234, 298, 278, Y)
        + poly(e, KL) + ('' if side else box(136, 220, 261, 225, '#4a4c49')) + poly(down(sight_paint), P) + poly(down(corners(149, 145, 248, 160)), PL) + ''.join(poly(q, K) for q in ends))
    if side: fill += poly(glass, K) + poly(corners(188, 245, 214, 267), '#5b6f7a')
    # The mask runs on under the outline and over the rims of the dark parts: a half red rim would show half unpainted grey.
    red = lambda q, w=6: '<polygon points="%s" fill="#ff0000" stroke="#ff0000" stroke-width="%g"/>' % (pts(q), w)
    dark = lambda q: poly(q, '#000000') + '<polygon points="%s" fill="none" stroke="#ff0000" stroke-width="2"/>' % pts(q)
    mask = (box(-600, -600, 1100, 1100, '#000000') + ''.join(red(q) for q in [body, front] + ([] if side else [knob]))
        + poly(rear, '#000000') + red(body, 2) + dark(round_) + red(down(sight_paint)) + ''.join(dark(q) for q in ends) + (dark(glass) if side else ''))
    return stand_fill, fill, mask

W, DRAW = 1, 1.5
for view, m in (('north', 1), ('south', -1), ('east', 1)):
    stand_fill, fill, mask = launcher(view == 'east')
    turn = 8 if view == 'east' else -12
    t = 'translate(256 256) scale(%d 1) rotate(%g) scale(%g) rotate(-90) translate(-256 -%d)' % (m, turn, W, 226 if view == 'east' else 256)
    d, n = document('TOW_Worn_' + view, 512, [('Tripod', [('Tripod fill', stand_fill, t)], stroke_px(DRAW)), ('Launcher', [('Launcher fill', fill, t)], stroke_px(DRAW)), ('Mask', mask, t)])
    export(d, n, OUT + view + '.png'); export(d, n, OUT + view + 'm.png', 'Mask'); save(d, n, 'TOW_Worn_' + view)
