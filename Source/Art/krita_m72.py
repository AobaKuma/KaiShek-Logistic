# M72A2 LAW, extended to fire. Run inside Krita after krita_common.py. Muzzle right, tube axis on the canvas centre line (y 256).
# From photographs: the thin inner tube slides out behind, the thicker outer tube in front carries the trigger housing and its long channel;
# both sights stand up, the opened rear cover hangs below. No grips. Shown at one cell, so the outline is 12 px.
O, OL, OD = '#5e6345', '#747a57', '#494d36'
K, KL, KD = '#3b3c38', '#54554f', '#2a2b28'
MARK, GLASS = '#a5a188', '#5b6f7a'
def barrel(x0, x1, h, light, base, dark): return box(x0, 256 - h, x1, 256 + h, base) if x1 - x0 < FLAT else shade(corners(x0, 256 - h, x1, 256 + h), light, base, dark)

inner, inner_rim, outer = corners(24, 236, 184, 276), corners(18, 232, 31, 280), corners(176, 231, 488, 281)
collar, muzzle = corners(172, 227, 187, 285), corners(479, 227, 494, 285)
block, rail = corners(26, 207, 90, 240), corners(84, 220, 212, 238)
housing = [(206, 206), (286, 206), (302, 216), (302, 236), (206, 236)]
channel = [(296, 217), (462, 217), (470, 223), (470, 236), (296, 236)]
boot = [(234, 206), (242, 197), (262, 197), (273, 206)]
rear_sight, front_sight = corners(203, 170, 216, 210), corners(450, 177, 462, 220)
cover = [(176, 270), (178, 284), (118, 316), (110, 303)]   # opened, folded back towards the breech
shapes = [inner, inner_rim, outer, collar, muzzle, block, rail, housing, channel, boot, rear_sight, front_sight, cover]

fill = (poly(cover, KD) + poly([(178, 278), (178, 284), (118, 316), (115, 311)], K)
    + barrel(24, 184, 20, KL, K, KD) + barrel(18, 31, 24, OL, O, OD) + barrel(176, 488, 25, OL, O, OD)
    + barrel(172, 187, 29, OL, OD, OD) + barrel(479, 494, 29, OL, OD, OD)
    + box(84, 220, 212, 238, KD) + box(84, 220, 212, 225, K)
    + shade(block, OL, O, OD) + box(26, 235, 90, 240, OD)
    + box(203, 170, 216, 210, K) + box(207, 180, 212, 190, GLASS) + box(450, 177, 462, 220, K) + box(454, 183, 458, 202, GLASS)
    + poly(channel, O) + box(296, 217, 462, 221, OL) + box(296, 231, 470, 236, OD)
    + shade(housing, OL, O, OD) + box(206, 231, 302, 236, OD) + poly(boot, K) + box(242, 197, 262, 201, KL)
    # markings: a few quiet blocks, not letters
    + box(236, 248, 284, 263, '#73765a') + box(398, 248, 456, 252, MARK) + box(398, 256, 440, 260, MARK))
d, n = document('M72', 512, [stroked('Launcher', shapes, vanilla(1), 'scale(1)', ('Fill', fill, 'scale(1)'))])
export(d, n, TEX + '/Item/Equipment/WeaponRanged/ROCA/Gun_M72Rocket.png'); save(d, n, 'M72')
