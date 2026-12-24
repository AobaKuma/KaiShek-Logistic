"""Avenger rocket pod and the mount of the T82 autocannon, in the style of the artist's Avenger_Module.kra.

Run inside Krita after krita_common.py, with ART and TEX set; call flush() in a second run. Afterwards: python avenger_icons.py
Module cells are 768 px at drawSize 3.6 (5.4 cells in game: the pawn mesh is 1.5), like the pictures avenger_modules.py cuts from the .kra, so they line up with the
frame with no offset: light greys (the game multiplies them by the paint colour), flat planes and a 10 px outline.
The T82 weapon picture comes from Krita/Gun_T82.kra, finished by hand."""
import math

CELL = 768
MODULE = 'Pawn/Humanlike/Apparel/ROCA/Avenger/'
LIT, MID, SHADE, DEEP, DARK, VOID = '#e8e8e8', '#cacaca', '#9b9b9b', '#6e6e6e', '#454545', '#2f2f2f'
def grad(p, a, b, across=False):
    GRADIENTS[0] += 1
    g = 'grad%d' % GRADIENTS[0]
    return '<defs><linearGradient id="%s" x1="0" y1="0" x2="%d" y2="%d"><stop offset="0" stop-color="%s"/><stop offset="1" stop-color="%s"/></linearGradient></defs><polygon points="%s" fill="url(#%s)"/>' % (g, across, not across, a, b, pts(p), g)
def disc(cx, cy, r, ry=None, n=40): return [(cx + r * math.cos(2 * math.pi * i / n), cy + (ry or r) * math.sin(2 * math.pi * i / n)) for i in range(n)]
def capsule(cx, top, bottom, r, n=20):
    """An upright pill: a round pod seen from the end and above, r wide on each side."""
    return [(cx - r * math.cos(math.pi * i / n), top - r * math.sin(math.pi * i / n)) for i in range(n + 1)] + [(cx + r * math.cos(math.pi * i / n), bottom + r * math.sin(math.pi * i / n)) for i in range(n + 1)]
def move(p, dx=0, dy=0): return [(x + dx, y + dy) for x, y in p]
def mirror(p, about=CELL / 2): return [(2 * about - x, y) for x, y in p]
def module(name, shapes, body, transform='translate(0 0)'):
    d, n = document('Avenger_' + name, CELL, [stroked('Module', shapes, 10, transform, ('Module fill', body, transform))])
    export(d, n, TEX + '/' + MODULE + name + '.png')
    save(d, n, 'Avenger_' + name)
def brace(x0, y0, x1, y1):
    """The recessed panel with crossed ribs on the back of every module."""
    return (box(x0, y0, x1, y1, SHADE) + box(x0 + 7, y0 + 7, x1 - 7, y1 - 7, DEEP)
            + ''.join('<path d="M%g %gL%g %g" stroke="#8a8a8a" stroke-width="5"/>' % q for q in ((x0 + 7, y0 + 7, x1 - 7, y1 - 7), (x0 + 7, y1 - 7, x1 - 7, y0 + 7))))

# ---------------------------------------------------------------- rocket pod: seven 70 mm tubes, one in the middle and six around
R = 57
def tubes(cx, cy, dark, light):
    return ''.join(grad(disc(cx + d * math.cos(a), cy + d * math.sin(a), 14, n=24), dark, light) for d, a in [(0, 0)] + [(36, math.radians(60 * i + 30)) for i in range(6)])
def rocket_pod():
    cx = 565
    body, face = capsule(cx, 216, 276, R), disc(cx, 276, R)
    pylon, arm = corners(534, 320, 596, 362), corners(500, 262, 520, 312)
    module('RocketPod_south', [body, pylon, arm], box(500, 262, 520, 312, MID) + grad(pylon, DEEP, '#b0b0b0') + box(558, 338, 572, 362, VOID)
           + poly(body, SHADE) + poly(face, LIT) + tubes(cx, 276, '#161616', '#3f3f3f'))
    cx = 203
    body, face = capsule(cx, 238, 298, R), disc(cx, 298, R)
    pylon, arm = corners(168, 340, 238, 388), corners(248, 284, 268, 334)
    module('RocketPod_north', [body, pylon, arm], box(248, 284, 268, 334, MID) + brace(168, 336, 238, 388)
           + grad(body, LIT, SHADE) + poly(face, SHADE) + tubes(cx, 298, '#363636', '#4a4a4a'))

    def side(y):
        tube_, rear, front = corners(284, y, 494, y + 106), corners(270, y + 12, 284, y + 94), corners(494, y + 5, 508, y + 101)
        pylon = [(340, y + 106), (432, y + 106), (424, y + 142), (348, y + 142)]
        return [tube_, rear, front, pylon], (
            poly(rear, DARK) + poly(front, SHADE) + grad(corners(284, y, 494, y + 66), MID, LIT, True) + box(284, y, 494, y + 8, MID)
            + box(284, y + 66, 494, y + 82, MID) + box(284, y + 82, 494, y + 106, SHADE)
            + box(330, y, 342, y + 106, '#8f8f8f') + box(430, y, 442, y + 106, '#8f8f8f') + grad(pylon, DEEP, '#b0b0b0'))
    module('RocketPod_east', *side(98))
    module('RocketPod_west', *side(352), transform='translate(768 0) scale(-1 1)')

# ---------------------------------------------------------------- autocannon: what stays on the frame is the cradle and spare ammunition
def autocannon_mount():
    def canister(x0, y0, x1, y1, lid):
        return grad(corners(x0, y0, x1, y0 + lid), LIT, MID) + box(x0, y0 + lid, x1, y1, SHADE) + ''.join('<path d="M%g %gL%g %g" stroke="%s" stroke-width="8"/>' % (x, y1 - 4, x + (y1 - y0 - lid) * .6, y0 + lid + 4, MID) for x in range(int(x0) + 8, int(x1 - (y1 - y0 - lid) * .6), 26))
    a, arm, hook = corners(140, 226, 246, 330), corners(236, 262, 266, 312), corners(158, 330, 226, 356)
    module('Autocannon_south', [a, arm, hook], poly(arm, MID) + grad(hook, DEEP, '#b0b0b0') + canister(140, 226, 246, 330, 40))
    a, arm, hook = corners(522, 240, 628, 344), corners(502, 276, 532, 326), corners(542, 344, 610, 384)
    module('Autocannon_north', [a, arm, hook], poly(arm, MID) + brace(542, 336, 610, 384) + canister(522, 240, 628, 344, 52))
    def side(dy):
        a, foot = corners(312, 356 + dy, 478, 446 + dy), corners(350, 446 + dy, 440, 474 + dy)
        return [a, foot], grad(foot, DEEP, '#b0b0b0') + canister(312, 356 + dy, 478, 446 + dy, 26)
    module('Autocannon_east', *side(0))
    module('Autocannon_west', *side(-190), transform='translate(768 0) scale(-1 1)')

# The T82 itself is not drawn here: the artist finished it by hand, and Krita/Gun_T82.kra is its only source. Export it from there.

for part in (globals()[p] for p in globals().get('PARTS') or ('rocket_pod', 'autocannon_mount')): part()
