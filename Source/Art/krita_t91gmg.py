"""T91 grenade machine gun (the Taiwanese Mk 19) on its tripod: gun, tripod, folded and on a soldier's back.

Run with the texture skill's krita_run.py (or exec after krita_common.py, then flush() in a second call). No paint masks: gun and tripod stay grey."""
import math

OUT = TEX + '/Building/Security/ROCA/T91GMG_'
def grad(p, a, b, across=False):
    GRADIENTS[0] += 1
    g = 'grad%d' % GRADIENTS[0]
    return '<defs><linearGradient id="%s" x1="0" y1="0" x2="%d" y2="%d"><stop offset="0" stop-color="%s"/><stop offset="1" stop-color="%s"/></linearGradient></defs><polygon points="%s" fill="url(#%s)"/>' % (g, across, not across, a, b, pts(p), g)
def disc(cx, cy, r, ry=None, n=40): return [(cx + r * math.cos(2 * math.pi * i / n), cy + (ry or r) * math.sin(2 * math.pi * i / n)) for i in range(n)]
def capsule(cx, top, bottom, r, n=20):
    """An upright pill: a round pod seen from the end and above, r wide on each side."""
    return [(cx - r * math.cos(math.pi * i / n), top - r * math.sin(math.pi * i / n)) for i in range(n + 1)] + [(cx + r * math.cos(math.pi * i / n), bottom + r * math.sin(math.pi * i / n)) for i in range(n + 1)]
HOLE, DIM, BLACK, BRASS = '#1c1c1c', '#2b2b2b', '#000000', '#a8812f'
G1, G2, G3, G4, G5, G6 = '#737373', '#666666', '#595959', '#4d4d4d', '#434343', '#383838'
def strut(x0, y0, x1, y1, color, width, cap='butt'): return '<path d="M%g %gL%g %g" stroke="%s" stroke-width="%g" stroke-linecap="%s"/>' % (x0, y0, x1, y1, color, width, cap)
def bolts(points, r=3.5, color=HOLE): return ''.join('<circle cx="%g" cy="%g" r="%g" fill="%s"/>' % (x, y, r, color) for x, y in points)

# ---------------------------------------------------------------- the gun, 512 px at 1.5 cells
# T91, the Taiwanese Mk 19, after the artist's own correction of the T82 (Gun_T82.kra). Seen from above, so it looks right at every
# angle: muzzle right, turning point in the middle, lengths and the L of the feed cover from the Mk 19. What that correction teaches:
# long and slim (two thirds of the width one would draw), an ammunition box that stays small, outlines that taper, one tone per part and
# soft gradients in place of hard bands, nothing doubled by a shadow or a second light line, and the belt not in a black window but
# coming out of a narrow slot and hanging over the gun, linked, its last round going dark as it sinks into the box.
c, at0 = 256, 'translate(0 0)'
half = lambda x0, x1, h: corners(x0, c - h, x1, c + h)
receiver, neck, jacket, muzzle = [(52, 236), (236, 232), (236, 280), (52, 276)], half(300, 318, 16), half(316, 358, 12), half(454, 488, 10)
barrel, lit = [(356, 248), (456, 249.5), (456, 262.5), (356, 264)], [(356, 248), (456, 249.5), (456, 255), (356, 255)]
grip = [(24, 231), (29, 226), (54, 226), (54, 286), (29, 286), (24, 281)]
cover = [(212, 234), (224, 226), (294, 226), (304, 233), (304, 312), (240, 312), (234, 304), (228, 280), (212, 280)]
bar = capsule(173, 227, 285, 6.5)
shelf, crate, loop = corners(236, 308, 312, 322), [(242, 320), (302, 320), (302, 366), (296, 372), (248, 372), (242, 366)], corners(258, 370, 286, 382)
def grenade(y, case, nose): return box(250, y, 267, y + 10, case) + box(270, y, 281, y + 10, nose) + box(281, y + 2, 289, y + 8, nose)
body = (poly(grip, G5) + box(37, 234, 52, 248, BLACK) + box(37, 264, 52, 278, BLACK)
        + grad(receiver, G3, G5) + box(52, 236, 74, 276, G3) + box(96, 240, 214, 247, G6) + box(96, 265, 214, 271, G6) + box(84, 247, 236, 265, G2)
        + ''.join(box(x, 268, x + 7, 273, G6) for x in (56, 66)) + box(186, 266, 212, 273, HOLE)
        + poly(neck, G5) + shade(jacket, G3, G4, G6) + poly(barrel, '#525252') + poly(lit, G1) + poly(muzzle, '#525252') + box(454, 246, 488, 253, G1) + box(465, 251, 478, 261, BLACK)
        + poly(shelf, G5)
        + poly(cover, G4) + grad([(212, 234), (224, 226), (294, 226), (304, 233), (304, 270), (225, 270), (212, 270)], '#707070', '#525252') + box(240, 236, 247, 241, G4) + box(251, 236, 258, 241, G4) + box(262, 236, 269, 241, G4)
        + box(290, 233, 304, 312, G3) + bolts(((297, 243), (297, 302)), 2.8, G5)
        + poly(bar, '#747474')
        # box in its frame, as on the T82
        + poly(loop, '#4a4b42') + box(264, 370, 280, 377, BLACK) + poly(crate, '#5c5d53') + ''.join(box(x, 326, x + 5, 368, '#67685d') for x in (254, 262, 282)) + strut(244, 364, 300, 334, G5, 7)
        + poly([(242, 320), (250, 320), (250, 372), (248, 372), (242, 366)], G5) + poly([(294, 320), (302, 320), (302, 366), (296, 372), (294, 372)], G5) + box(242, 320, 302, 328, G5) + box(248, 365, 296, 372, G5) + box(242, 320, 302, 323, G6)
        # belt: out of the slot, over the edge, into the box
        + box(244, 274, 290, 283, DIM) + grad(corners(247, 278, 250, 320), G4, G6) + box(267, 278, 270, 320, G5)
        + ''.join(grenade(y, '#66675b', BRASS) for y in (276, 287.5, 299)) + grenade(310.5, '#45463d', '#816328'))
shapes = [receiver, neck, jacket, barrel, muzzle, cover, grip, bar, shelf, crate, loop]
d, n = document('T91GMG_Gun', 512, [stroked('Gun', shapes, vanilla(1.5), at0, ('Gun fill', body, at0))])
export(d, n, OUT + 'Gun.png'); save(d, n, 'T91GMG_Gun')

# ---------------------------------------------------------------- the tripod, 512 px at 1.6 cells: low, two long legs towards the gunner, head in the middle
# a step darker than the gun, which lies on it
LEG, LEGL, LEGD, PAD = '#363636', '#434343', '#2a2a2a', '#3e3e3e'
def leg(x0, y0, x1, y1, w0, w1):
    d = math.hypot(x1 - x0, y1 - y0); nx, ny = (y1 - y0) / d, -(x1 - x0) / d
    return [(x0 + nx * w0, y0 + ny * w0), (x1 + nx * w1, y1 + ny * w1), (x1 - nx * w1, y1 - ny * w1), (x0 - nx * w0, y0 - ny * w0)]
def along(x0, y0, x1, y1, f): return x0 + (x1 - x0) * f, y0 + (y1 - y0) * f
ends = [(256, 256, 256, 146), (256, 262, 124, 424), (256, 262, 388, 424)]
legs = [leg(*q, 17, 13) for q in ends]
feet = [leg(*along(*q, .9), *along(*q, 1.04), 21, 21) for q in ends]
collars = [leg(*along(*q, .52), *along(*q, .66), 20, 20) for q in ends]
crossbar, head = corners(170, 350, 342, 368), disc(256, 256, 40)
tripod_shapes = legs + feet + collars + [crossbar, head]
tripod = (poly(crossbar, LEGD) + ''.join(grad(q, LEGL, LEG) for q in legs) + ''.join(poly(q, LEGD) for q in collars) + ''.join(poly(q, PAD) for q in feet)
          + poly(head, LEGL) + poly(disc(256, 256, 26), LEGD))
d, n = document('T91GMG_Base', 512, [stroked('Tripod', tripod_shapes, vanilla(1.6), at0, ('Tripod fill', tripod, at0))])
export(d, n, OUT + 'Base.png'); save(d, n, 'T91GMG_Base')

# ---------------------------------------------------------------- folded, on the ground and in menus: the gun laid across its tripod, 512 px at 1.6 cells
up, stand = 'translate(250 250) rotate(-90) scale(0.96) translate(-256 -256)', 'translate(250 268) scale(1.08) translate(-256 -256)'
d, n = document('T91GMG_Icon', 512, [stroked('Tripod', tripod_shapes, vanilla(1.6), stand, ('Tripod fill', tripod, stand)), stroked('Gun', shapes, vanilla(1.6), up, ('Gun fill', body, up))])
export(d, n, OUT + 'Icon.png'); save(d, n, 'T91GMG_Icon')

# ---------------------------------------------------------------- on the back, 512 px at 1.5 cells: same outline, fewer colours, and the tripod folded into a bundle beside it
plain = (poly(grip, G5) + box(35, 236, 52, 276, BLACK) + box(35, 252, 52, 260, G5) + grad(receiver, G3, G5) + poly(neck, G5) + poly(jacket, G4) + poly(barrel, G3) + poly(muzzle, G3)
         + poly(shelf, G5) + poly(cover, G4) + grad([(212, 234), (224, 226), (294, 226), (304, 233), (304, 270), (225, 270), (212, 270)], '#707070', '#525252') + poly(bar, G1)
         + poly(loop, G5) + poly(crate, '#5c5d53') + box(242, 320, 302, 330, G5) + ''.join(box(250, y, 288, y + 10, BRASS) for y in (278, 292, 306)))
def bundle(y, tilt):
    """The folded tripod: three legs side by side under the head, feet to the left; y: its axis, tilt: how much it leans over its length."""
    m = lambda q: [(a + 26, b + y + tilt * (a - 150) / 200) for a, b in q]
    one = lambda q: [(40, q - 8), (52, q - 11), (236, q - 10), (236, q + 10), (52, q + 11), (40, q + 8)]
    parts = [m(one(q)) for q in (-21, 0, 21)] + [m(corners(228, -32, 262, 32)), m(corners(258, -13, 276, 13))]
    return parts, (''.join(poly(q, v) for q, v in zip(parts, (LEGL, LEG, LEGD))) + poly(m(corners(104, -32, 120, 32)), '#6a6040') + poly(parts[4], LEGD) + poly(parts[3], LEGL))
for view, m, turn in (('north', 1, -10), ('south', -1, -10), ('east', 1, 7)):
    t = 'translate(256 256) scale(%d 1) rotate(%g) scale(0.94) rotate(-90) translate(-256 -258)' % (m, turn)
    folded, fill = bundle(176, 10)
    d, n = document('T91GMG_Worn_' + view, 512, [stroked('Tripod', folded, vanilla(1.5), t, ('Tripod fill', fill, t)), stroked('Gun', shapes, vanilla(1.5), t, ('Gun fill', plain, t))])
    export(d, n, OUT + 'Worn_' + view + '.png'); save(d, n, 'T91GMG_Worn_' + view)
