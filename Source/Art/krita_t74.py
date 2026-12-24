# T74 general-purpose machine gun, set up on its bipod: seen from above, like the emplaced machine guns of Dead Man's Switch.
# Run with the texture skill's krita_run.py (or exec after krita_common.py, then flush() in a second call).
# Same canvas (640) and scale as Gun_T74.png (drawSize 1.25), and every part sits at the same distance from the muzzle as there; the barrel is on
# the centre line because the turret turns about the middle of the picture. The belt feeds from the gunner's left: up, with the muzzle right.
SIZE, DRAW, C = 640, 1.25, 320
LINE = VANILLA_OUTLINE * SIZE / DRAW
R, RL, RD, TOP, TOPL = '#424242', '#4b4b4b', '#2f2f2f', '#5b5e5d', '#686b6a'   # receiver, and the lighter faces that point up
B, BL, BD, S, SL, SD = '#3b3b3b', '#505150', '#2a2a2a', '#2f2f2f', '#393939', '#262626'   # barrel; plastic stock
LEG, LEGD, PAD = '#474747', '#393939', '#525352'
BOX, BOXD, BRASS, BRASSD = '#4b4d3e', '#3b3d31', '#ae8436', '#7c6637'
fit = 'translate(0 0)'
both = lambda p: p + [(x, 2 * C - y) for x, y in reversed(p)]   # upper edge -> closed shape, symmetric about the barrel
half = lambda x0, x1, h: corners(x0, C - h, x1, C + h)

# --- gun
stock = smooth(both([(19, 308), (19, 308), (60, 306), (96, 310), (124, 306), (140, 304), (140, 304)]))
receiver = half(136, 362, 19)
cover = both([(186, 303), (236, 303), (248, 294), (318, 294), (330, 301), (346, 303)])      # feed cover: wide over the tray, narrow behind it
gas = half(356, 392, 14)
barrel, cylinder, block = half(360, 612, 7), half(388, 512, 9), half(466, 506, 13)
sight, hider = half(560, 573, 10), half(584, 622, 8)
handle = corners(200, 336, 216, 351)                                                       # cocking handle, on the right
shapes = [stock, receiver, cover, gas, cylinder, barrel, block, sight, hider, handle]
grip = smooth([(288, 311), (300, 308), (322, 309), (334, 311), (334, 311), (334, 329), (334, 329), (322, 331), (300, 332), (288, 329)])
fill = (poly(handle, R) + shade(stock, SL, S, SD) + shade(receiver, RL, R, RD) + poly(half(136, 144, 19), RD)
    + shade(cylinder, B, BD, BD) + shade(gas, RL, R, RD) + shade(barrel, BL, B, BD) + poly(half(362, 368, 7), BD)
    + shade(block, TOPL, TOP, R) + poly(half(506, 512, 9), BD)
    + shade(cover, TOPL, TOP, R) + poly(half(232, 236, 17), R)                            # hinge line of the cover
    + poly(half(150, 184, 11), TOP) + poly(half(158, 172, 6), R)                          # rear sight, folded
    + poly(grip, S) + poly(half(334, 352, 8), RL)                                          # carrying handle and its post
    + poly(sight, RL) + shade(hider, BL, B, BD) + poly(half(592, 616, 2), BD))
gun = stroked('Gun', shapes, LINE, fit, ('Gun fill', fill, fit))

# --- ammunition: box on the left side, belt running over its lid into the feed tray; it lies under the gun
case = corners(240, 236, 312, 300)
belt = ''.join(poly([(252, y), (284, y), (296, y + 2), (296, y + 5), (284, y + 7), (252, y + 7)], BRASS) for y in (253, 263, 273, 283, 293))
ammo = stroked('Ammunition', [case], LINE, fit, ('Box', shade(case, '#53563f', BOX, BOX) + box(240, 236, 312, 246, BOXD) + box(248, 250, 300, 304, BRASSD) + belt, fit))

# --- bipod: one leg drawn along +x from the pivot under the gas block, then turned to both sides, feet towards the gunner
leg, sleeve, foot = corners(0, -7, 138, 7), corners(64, -10, 84, 10), ellipse(144, 0, 7, 18)
legs = []
for name, turn in (('left', -145), ('right', 145)):
    t = 'translate(490 320) rotate(%d)' % turn
    legs.append(stroked('Leg ' + name, [leg, sleeve, foot], LINE, t, ('Leg fill ' + name, fade(leg, LEG, LEGD, 'left', .5) + poly(corners(0, 2, 138, 7) if turn < 0 else corners(0, -7, 138, -2), LEGD) + poly(sleeve, PAD) + poly(foot, PAD), t)))

d, n = document('T74_Gun', SIZE, legs + [ammo, gun])
export(d, n, TEX + '/Building/Security/ROCA/T74_Gun.png'); save(d, n, 'T74_Gun')
