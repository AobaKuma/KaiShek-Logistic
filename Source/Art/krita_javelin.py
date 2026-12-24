# Kestrel II and the Javelin. Run inside Krita after krita_common.py and krita_stinger.py (whose sling() it reuses). Muzzle right.
# Drawn from photographs: NCSIST's Kestrel II display and the FGM-148 with its command launch unit under the tube.
def bar(x0, x1, h, c, l, k, y=256): return box(x0, y - h, x1, y + h, c) if x1 - x0 < FLAT else shade(corners(x0, y - h, x1, y + h), l, c, k)
def ring(x0, h0, x1, h1, y=256): return [(x0, y - h0), (x1, y - h1), (x1, y + h1), (x0, y + h0)]
B, BL, BD, K, KL, KD = '#41413f', '#565653', '#2f2f2e', '#363635', '#4a4a48', '#282827'
GL = '#5a5a57'

# Kestrel II, ready to fire: all black. The front guard flares out from the tube, runs level and tapers to a flat face; the rear buffer is
# widest at its end and narrows to the tube. Both are a dark base with lit planes above, cut out by a transparency mask. A small tubular sight sits at the
# rear end of a long rail on a bridge mount, the carrying handle is separate behind it. Below: trigger guard, raked pistol grip and a
# short foregrip at the strap (the ribbed block on NCSIST's display photograph is that pistol grip folded up).
guard = [(414, 226), (425, 202), (450, 202), (494, 231), (494, 281), (450, 310), (425, 310), (414, 286)]
buffer = [(24, 211), (32, 202), (58, 202), (84, 228), (84, 284), (58, 310), (32, 310), (24, 301)]
# The lit faces of the caps are soft gradients. In the mask 255 keeps the level part fully lit, a light grey lets the dark base dim the
# taper a little, and a 0 cuts the two hollows in the rear taper, which show the base as one plain darker colour.
CAP, CL, C, CD = '#232322', '#464643', '#3a3a38', '#2c2c2b'
faces = [[(425, 202), (451, 202), (451, 310), (425, 310), (419, 286), (419, 226)], [(451, 202), (488, 226), (488, 286), (451, 310)],
    [(33, 202), (58, 202), (58, 310), (33, 310)], [(58, 202), (84, 228), (84, 284), (58, 310)]]
planes_fill = ''.join(shade(q, CL, C, CD) for q in faces)
planes = [(q, v) for q, v in zip(faces, (255, 200, 255, 200))] + [([(80, 235), (62, 220), (62, 245), (80, 245)], 0), ([(80, 262), (62, 260), (62, 285), (80, 275)], 0)]
handle = smooth([(140, 230), (140, 230), (142, 214), (151, 203), (166, 200), (206, 200), (221, 203), (230, 214), (232, 230), (232, 230)])
rail, bridge = corners(262, 201, 352, 210), [(274, 209), (344, 209), (338, 232), (280, 232)]
scope, bell, turret, clamp = corners(262, 181, 300, 197), corners(296, 178, 310, 200), corners(275, 175, 288, 182), corners(270, 196, 294, 202)
base = [(266, 280), (368, 280), (368, 289), (362, 294), (272, 294), (266, 289)]
pistol = smooth([(285, 286), (285, 286), (314, 286), (314, 286), (310, 298), (303, 307), (304, 317), (298, 325), (299, 334), (294, 344), (281, 347), (268, 343), (265, 335), (272, 319), (281, 303)])
trigger_guard = [(306, 292), (341, 292), (338, 305), (331, 312), (310, 313), (301, 309)]
foregrip = smooth([(346, 286), (346, 286), (366, 286), (366, 286), (363, 301), (367, 315), (363, 328), (355, 332), (347, 328), (343, 315), (347, 301)])
shapes = [ring(80, 27, 418, 27), guard, buffer, corners(108, 226, 330, 232), handle, rail, bridge, scope, bell, turret, clamp, base, pistol, trigger_guard, foregrip, corners(340, 222, 352, 290)]
fill = (bar(80, 418, 27, B, BL, BD) + bar(150, 158, 27, BD, B, KD) + bar(340, 352, 34, K, KL, KD) + poly(buffer, CAP)
    # shadow lines where the thick guards meet the thin tube
    + box(84, 229, 90, 283, '#191918') + box(408, 229, 414, 283, '#191918') + poly(guard, CAP)
    + box(108, 226, 330, 232, KL) + poly(handle, B) + poly(smooth([(151, 230), (151, 230), (153, 218), (159, 211), (170, 210), (202, 210), (213, 211), (219, 218), (221, 230), (221, 230)]), '#20201f')
    # bridge mount with its arch and two slots, rail with quiet teeth
    + poly(bridge, K) + poly([(296, 232), (299, 219), (319, 219), (322, 232)], '#20201f') + box(284, 214, 292, 219, KD) + box(326, 214, 334, 219, KD)
    + box(262, 201, 352, 210, B) + ''.join(box(x, 201, x + 4, 205, K) for x in range(314, 350, 9))
    # sight
    + box(270, 196, 294, 202, K) + box(262, 181, 300, 197, B) + box(262, 181, 296, 186, BL) + box(275, 175, 288, 182, K) + box(296, 178, 310, 200, K) + box(305, 181, 310, 197, '#5b6f7a')
    # trigger group and grips: plain colours without anything inside, the form is all in the curved outline; the guard is simply black
    + poly(trigger_guard, '#000000') + line('M 322 294 Q 326 300 320 306', '#8c3b33', 5)
    + poly(pistol, K)
    + poly(foregrip, K) + poly(base, B) + box(266, 280, 368, 284, KL)
    + box(176, 250, 252, 255, '#a8a49c') + box(258, 250, 274, 255, '#a8a49c') + box(176, 260, 214, 264, '#a8a49c'))
fit = 'translate(256 256) scale(1) translate(-258 -262)'
d, n = document('Kestrel2', 512, [('Outline', outline(shapes, edge(1.2)), fit), ('Fill', fill, fit), ('Cap planes', planes_fill, fit, planes)])
export(d, n, TEX + '/Item/Equipment/WeaponRanged/ROCA/Gun_Kestrel2.png'); save(d, n, 'Kestrel2')

# Javelin: green tube between two thick black end caps, black launch unit under the front.
O, OL, OD, W = '#5f6b47', '#75815a', '#4b5538', '#b9b59f'
# End caps, from the Army manual's drawings and a side photograph: a disc twice as wide as the tube, flat towards the tube and rounded off
# to a smaller face outside. Its only opening is in that face, so from the side there is nothing to cut: a dark rim, dome, level part.
def cap(right=False):
    half = [(24, 224), (24, 224), (28, 210), (37, 199), (50, 194), (70, 194), (70, 194), (76, 201), (76, 201)]
    p = smooth(half + [(x, 512 - y) for x, y in reversed(half)])
    return [(512 - x, y) for x, y in p] if right else p
def cap_fill(right=False):
    side = lambda p: [(512 - x, y) for x, y in p] if right else p
    dome = smooth([(30, 224), (30, 224), (33, 211), (40, 201), (52, 194), (52, 194), (52, 318), (52, 318), (40, 311), (33, 301), (30, 288), (30, 288)])
    return poly(cap(right), '#292928') + shade(side(dome), '#3f3f3d', '#353533', '#2a2a29') + shade(side([(52, 194), (70, 194), (76, 201), (76, 311), (70, 318), (52, 318)]), CL, C, CD)
tube = [ring(60, 31, 452, 31), cap(), cap(True), ring(96, 36, 106, 36), ring(220, 36, 230, 36), ring(394, 36, 404, 36)]
tube_fill = (bar(60, 452, 31, O, OL, OD) + ''.join(bar(x, x + 10, 36, OD, O, '#3d452d') for x in (96, 220, 394)) + bar(118, 128, 31, '#33352c', '#45483b', '#2a2b25')
    + box(142, 246, 200, 251, W) + box(142, 256, 178, 260, W) + box(184, 256, 200, 260, W)
    + box(76, 225, 82, 287, '#262b1d') + box(430, 225, 436, 287, '#262b1d') + cap_fill() + cap_fill(True))
grip = smooth([(235, 228), (235, 228), (237, 211), (245, 201), (260, 198), (316, 198), (331, 201), (339, 211), (341, 228), (341, 228)])
unit = [[(276, 286), (384, 286), (392, 296), (392, 354), (380, 364), (292, 364), (276, 350)], corners(388, 304, 410, 350), corners(256, 306, 280, 332), corners(290, 280, 372, 290), smooth([(300, 360), (300, 360), (327, 360), (327, 360), (322, 370), (325, 381), (320, 391), (311, 394), (303, 391), (300, 381), (304, 370)])]
unit_fill = (shade(unit[0], GL, K, KD) + box(388, 304, 410, 350, B) + box(388, 304, 410, 312, BL) + box(403, 312, 410, 344, '#5b6f7a')
    + box(256, 306, 280, 332, B) + box(256, 306, 280, 312, BL) + box(256, 312, 261, 328, KD) + box(290, 280, 372, 290, B) + box(300, 312, 340, 340, KD, 4) + box(350, 314, 376, 324, B) + box(350, 330, 376, 340, B) + poly(unit[4], K))
grip_fill = poly(grip, O) + poly(smooth([(245, 228), (245, 228), (247, 215), (253, 208), (264, 207), (312, 207), (323, 208), (329, 215), (331, 228), (331, 228)]), '#2b3121')
JAV, OUT = tube + [grip] + unit, TEX + '/Weapon/ROCA_AntiArmor/Javelin_'
fill = grip_fill + tube_fill + unit_fill
fit = 'translate(256 256) scale(1) translate(-256 -286)'
d, n = document('Javelin_Launcher', 512, [('Outline', outline(JAV, edge(1.4)), fit), ('Fill', fill, fit)])
export(d, n, OUT + 'Launcher.png'); save(d, n, 'Javelin_Launcher')

# A spare round: the tube alone.
lay = 'translate(256 256) rotate(-55) scale(0.92) translate(-256 -256)'
d, n = document('Javelin_Round', 512, [('Outline', outline(tube + [grip], edge(1.2, .92)), lay), ('Fill', grip_fill + tube_fill, lay)])
export(d, n, OUT + 'Round.png'); save(d, n, 'Javelin_Round')

# In flight, nose up: eight mid wings and four tail fins, seen from the side.
M, ML, MD = '#565a4c', '#6d7160', '#43463b'
body = [[(232, 78), (240, 58), (256, 48), (272, 58), (280, 78), (280, 440), (270, 456), (242, 456), (232, 440)], [(232, 212), (206, 246), (206, 268), (232, 268)], [(280, 212), (306, 246), (306, 268), (280, 268)], [(232, 388), (190, 420), (190, 446), (232, 440)], [(280, 388), (322, 420), (322, 446), (280, 440)]]
fill2 = (''.join(poly(p, c) for p, c in zip(body[1:], (ML, MD, ML, MD))) + shade(body[0], ML, M, MD, True) + poly([(232, 78), (240, 58), (256, 48), (272, 58), (280, 78)], '#5b6f7a') + box(232, 78, 280, 90, K)
    + box(232, 150, 280, 158, '#d9b716') + box(253, 208, 259, 270, MD) + box(253, 384, 259, 440, MD) + box(242, 440, 270, 456, K))
fly = 'translate(256 256) scale(1) translate(-256 -252)'
d, n = document('Javelin_Missile', 512, [('Outline', outline(body, edge(1.33)), fly), ('Fill', fill2, fly)])
export(d, n, OUT + 'Missile.png'); save(d, n, 'Javelin_Missile')

# Slung: the same launcher, muzzle up, tilted as the Stinger is.
for view, m in (('north', 1), ('south', -1)):
    s = 'translate(256 256) scale(%d 1) rotate(-12) scale(0.93) translate(-256 -256)' % m
    t = 'translate(256 256) scale(%d 1) rotate(-12) scale(0.93) rotate(-90) translate(-256 -270)' % m
    d, n = document('Javelin_Worn_' + view, 512, [('Sling', sling('M 300 70 C 176 150 146 330 236 424', (166, 286, 82)), s), ('Outline', outline(JAV, edge(1.35, .93)), t), ('Fill', fill, t)])
    export(d, n, OUT + 'Worn_%s.png' % view); save(d, n, 'Javelin_Worn_' + view)
# From the side the launch unit faces the viewer.
front = [corners(284, 222, 392, 290), corners(300, 212, 376, 224)]
t = 'translate(256 256) rotate(8) scale(0.95) rotate(-90) translate(-256 -256)'
d, n = document('Javelin_Worn_east', 512, [('Sling', sling('M 280 90 C 340 190 340 330 284 424', (326, 262, 90)), 'translate(256 256) rotate(8) scale(0.95) translate(-256 -256)'), ('Outline', outline(tube, edge(1.35, .95)), t), ('Fill', tube_fill, t),
    ('Unit outline', outline(front, edge(1.35, .95) / 2), t), ('Unit', shade(corners(284, 222, 392, 290), GL, K, KD) + box(300, 212, 376, 224, B) + box(300, 236, 340, 276, KD, 5) + box(306, 242, 334, 270, '#5b6f7a', 4) + box(352, 238, 382, 254, B) + box(352, 260, 382, 274, B), t)])
export(d, n, OUT + 'Worn_east.png'); save(d, n, 'Javelin_Worn_east')
