"""Avenger rocket pod, grenade machine gun and T82 autocannon, in the style of the artist's Avenger_Module.kra.

Run inside Krita after krita_common.py, with ART and TEX set; call flush() in a second run. Afterwards: python avenger_icons.py
Module cells are 768 px at drawSize 3.6 (5.4 cells in game: the pawn mesh is 1.5), like the pictures avenger_modules.py cuts from the .kra, so they line up with the
frame with no offset: light greys (the game multiplies them by the paint colour), flat planes and a 10 px outline.
The T82 is a weapon picture (512 px, muzzle right, drawn 3 cells wide) in the style of the artist's walker guns."""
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
    d, n = document('Avenger_' + name, CELL, [('Outline', outline(shapes, 20), transform), ('Module', body, transform)])
    export(d, n, TEX + '/' + MODULE + name + '.png')
    save(d, n, 'Avenger_' + name)
def brace(x0, y0, x1, y1):
    """The recessed panel with crossed ribs on the back of every module."""
    return (box(x0, y0, x1, y1, SHADE) + box(x0 + 7, y0 + 7, x1 - 7, y1 - 7, DEEP)
            + ''.join('<path d="M%g %gL%g %g" stroke="#8a8a8a" stroke-width="5"/>' % q for q in ((x0 + 7, y0 + 7, x1 - 7, y1 - 7), (x0 + 7, y1 - 7, x1 - 7, y0 + 7))))

# The guns
HI, UP, FLATG, LOW, DIM, HOLE, BLACK, BRASS = '#747575', '#626363', '#4b4c4c', '#3b3b3b', '#2b2b2b', '#1c1c1c', '#000000', '#a8812f'
def bands(x0, y0, x1, y1, colors, cuts):
    """A box in flat horizontal bands; cuts are the heights between them, as parts of the whole."""
    e = [0] + list(cuts) + [1]
    return ''.join(box(x0, y0 + (y1 - y0) * e[i], x1, y0 + (y1 - y0) * e[i + 1] + (i < len(colors) - 1) * .6, q) for i, q in enumerate(colors))
def strut(x0, y0, x1, y1, color, width, cap='butt'): return '<path d="M%g %gL%g %g" stroke="%s" stroke-width="%g" stroke-linecap="%s"/>' % (x0, y0, x1, y1, color, width, cap)
def bolts(points, r=3.5, color=HOLE): return ''.join('<circle cx="%g" cy="%g" r="%g" fill="%s"/>' % (x, y, r, color) for x, y in points)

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

# ---------------------------------------------------------------- grenade machine gun: painted mount, dark gun that turns on it
def grenade_gun():
    def stand(cx, cy, inner, back):
        """Seen from the front or back: an arm from the frame, a post and the turning ring; inner is +1 when the frame is to the right."""
        arm = corners(min(cx + inner * 20, cx + inner * 66), cy + 26, max(cx + inner * 20, cx + inner * 66), cy + 66)
        post = [(cx - 34, cy + 10), (cx + 34, cy + 10), (cx + 26, cy + 88), (cx - 26, cy + 88)]
        ring = disc(cx, cy, 52, 26)
        return [arm, post, ring], poly(arm, MID) + (grad(post, DEEP, '#b0b0b0') if not back else brace(cx - 27, cy + 22, cx + 27, cy + 86)) + poly(ring, SHADE) + poly(disc(cx, cy - 7, 52, 22), LIT) + poly(disc(cx, cy - 7, 30, 13), DARK)
    module('GrenadeMG_south', *stand(196, 268, 1, False))
    module('GrenadeMG_north', *stand(570, 282, -1, True))
    def side(dy):
        joint, post, ring = disc(395, 402 + dy, 44), [(360, 340 + dy), (430, 340 + dy), (424, 410 + dy), (366, 410 + dy)], disc(395, 338 + dy, 60, 24)
        return [joint, post, ring], poly(joint, SHADE) + poly(disc(395, 402 + dy, 30), MID) + grad(post, DEEP, MID) + poly(ring, SHADE) + poly(disc(395, 331 + dy, 60, 21), LIT) + poly(disc(395, 331 + dy, 34, 12), DARK)
    module('GrenadeMG_east', *side(0))
    module('GrenadeMG_west', *side(-170), transform='translate(768 0) scale(-1 1)')

    # Seen from above, so it looks right at every angle: muzzle right, turning point in the middle, ammunition box on the gun's right, away from the cab
    c, e = 256, 19
    receiver, cover, breech = corners(120, 208, 300, 304), [(150, 216), (272, 216), (288, 232), (288, 280), (272, 296), (150, 296)], corners(98, 226, 120, 286)
    barrel, sleeve, tip = corners(300, 236, 392, 276), corners(376, 226, 444, 286), corners(444, 234, 456, 278)
    ammo, chute = corners(146, 322, 266, 416), corners(190, 300, 240, 326)
    body = (poly(chute, HOLE) + ''.join(box(x, 302, x + 8, 324, BRASS) for x in (194, 207, 220, 232))
            + poly(ammo, FLATG) + box(156, 332, 256, 406, '#5c5d53') + strut(156, 404, 256, 334, LOW, 12)
            + poly(breech, LOW) + bands(120, 208, 300, 304, (FLATG, LOW), (.55,)) + poly(cover, UP) + poly([(150, 262), (288, 262), (288, 280), (272, 296), (150, 296)], FLATG) + box(168, 238, 256, 250, DIM) + bolts([(270, 244), (270, 274), (164, 278)], 6)
            + bands(300, 236, 392, 276, (FLATG, DIM), (.5,)) + bands(376, 226, 444, 286, (UP, FLATG, LOW), (.3, .7))
            + ''.join(box(x, 246, x + 9, 266, HOLE) for x in (388, 405, 422)) + poly(tip, LOW))
    d, n = document('Avenger_GrenadeMG_Gun', 512, [('Outline', outline([receiver, breech, barrel, sleeve, tip, ammo, chute], 2 * e), 'translate(0 0)'), ('Gun', body, 'translate(0 0)')])
    export(d, n, TEX + '/' + MODULE + 'GrenadeMG_Gun_east.png'); save(d, n, 'Avenger_GrenadeMG_Gun')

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

# ---------------------------------------------------------------- T82: revolver cannon, muzzle right, bore on the middle line
# Drawn like the artist's own walker guns: neutral greys in flat bands (light above, dark below), black openings between frame rails
# and struts, a bit of brass, and an outline of 7-8 px whatever the size in game.
def t82():
    buffer, feed = [(14, 240), (20, 234), (40, 234), (40, 276), (20, 276), (14, 270)], [(38, 232), (46, 224), (112, 224), (112, 284), (38, 284)]
    drum, housing = corners(108, 220, 170, 288), [(168, 226), (238, 226), (244, 232), (244, 278), (168, 278)]
    front, barrel = corners(240, 222, 304, 284), [(302, 243), (446, 246), (446, 264), (302, 267)]
    sleeve, brake, lip = corners(436, 242, 450, 268), corners(450, 238, 490, 272), corners(490, 242, 499, 268)
    rail = [(170, 226), (188, 204), (290, 204), (304, 212), (304, 226)]
    truss, grip = [(150, 276), (304, 276), (304, 300), (150, 300)], [(240, 298), (304, 298), (304, 306), (268, 332), (256, 332), (240, 312)]
    ammo, handle = [(50, 296), (144, 296), (144, 348), (136, 356), (58, 356), (50, 348)], corners(144, 306, 154, 342)
    body = (poly(buffer, LOW) + box(20, 240, 40, 252, FLATG) + bolts([(28, 262)], 5)
            # rear: feed cover over the belt
            + bands(38, 232, 112, 284, (UP, FLATG, LOW), (.24, .62)) + poly([(38, 232), (46, 224), (112, 224), (112, 232)], UP)
            + ''.join(box(x, 236, x + 7, 246, LOW) for x in (50, 62, 74, 86))
            # the revolver drum between its two plates
            + box(116, 220, 162, 288, HOLE) + bands(116, 222, 162, 236, (FLATG, LOW), (.5,)) + bands(116, 241, 162, 259, (UP, FLATG), (.45,)) + bands(116, 264, 162, 276, (LOW, DIM), (.5,)) + box(116, 281, 162, 288, DIM)
            + ''.join(bands(x, 220, x + 8, 288, (HI, UP, FLATG), (.3, .7)) for x in (108, 162))
            + bands(170, 226, 244, 278, (UP, FLATG, LOW), (.3, .72)) + poly([(184, 243), (220, 243), (228, 250), (228, 262), (184, 262)], DIM) + box(184, 257, 228, 262, HOLE) + bolts([(236, 236), (236, 268)], 3)
            # carrying rail
            + poly(rail, UP) + poly([(190, 220), (196, 212), (284, 212), (290, 220)], BLACK) + box(234, 206, 244, 226, FLATG)
            # recoil spring in its open frame
            + box(244, 226, 294, 280, BLACK) + box(240, 222, 304, 231, UP) + box(244, 239, 294, 271, DIM)
            + ''.join(poly([(x, 271), (x + 5, 271), (x + 10, 239), (x + 5, 239)], FLATG) for x in (246, 257, 268, 279)) + bands(290, 222, 304, 284, (HI, UP, FLATG), (.3, .7))
            + poly(barrel, LOW) + poly([(304, 243), (446, 246), (446, 254), (304, 254)], FLATG) + box(304, 243, 310, 267, DIM)
            + bands(436, 242, 450, 268, (UP, LOW), (.46,)) + bands(450, 238, 490, 272, (UP, FLATG, LOW), (.3, .7)) + bolts([(x, y) for x in (457, 469, 481) for y in (249, 262)], 3.2) + poly(lip, LOW)
            # cradle: rails and struts, then the grip loop the walker's hand goes through
            + poly(grip, FLATG) + poly([(250, 306), (292, 306), (264, 324), (259, 324), (250, 311)], BLACK)
            + poly(truss, FLATG) + box(160, 283, 238, 294, BLACK) + strut(166, 296, 184, 281, LOW, 5) + strut(184, 281, 202, 296, LOW, 5) + strut(202, 296, 220, 281, LOW, 5) + strut(220, 281, 236, 296, LOW, 5) + bolts([(256, 288), (276, 288), (296, 288)])
            # ammunition box and the belt going up into the cover
            + poly(handle, LOW) + box(145, 314, 149, 334, BLACK) + poly(ammo, FLATG) + poly([(60, 304), (134, 304), (134, 342), (128, 347), (66, 347), (60, 342)], '#5c5d53') + strut(60, 342, 134, 318, LOW, 9) + strut(98, 304, 134, 318, LOW, 7)
            + box(72, 276, 124, 300, HOLE) + ''.join(poly([(x, 297), (x + 7, 297), (x + 9, 280), (x + 2, 280)], BRASS) for x in (76, 88, 100, 112)))
    shapes = [buffer, feed, drum, housing, front, barrel, sleeve, brake, lip, rail, truss, grip, ammo, handle, corners(72, 276, 124, 300)]
    d, n = document('T82', 512, [('Outline', outline(shapes, 15), 'translate(0 0)'), ('Gun', body, 'translate(0 0)')])
    export(d, n, TEX + '/Item/Equipment/WeaponRanged/ROCA/Gun_T82.png'); save(d, n, 'Gun_T82')

for part in globals().get('PARTS') or (rocket_pod, grenade_gun, autocannon_mount, t82): part()
