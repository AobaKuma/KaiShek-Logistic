"""XT68 assault rifle (the ROC Type 68, a 5.56 mm bullpup after the Steyr AUG), bayonet fixed.

Run with the texture skill's krita_run.py (or exec after krita_common.py, then flush() in a second call). 512 px at one cell.
Coordinates are pixels of the exhibition photograph, levelled; only the thin parts are drawn a little thicker. The two chrome pegs in the
photograph belong to the display. Turned 45 degrees like the other rifles with bayonets (equippedAngleOffset 45 in the def)."""
FIT = 'translate(248 252) rotate(-45) scale(0.565) translate(-668 -470)'
lvl = lambda p: [(x, y - max(0, x - 700) * .018) for x, y in p]   # the muzzle hangs a little in the photograph
quad = lambda x0, y0, x1, y1: lvl(corners(x0, y0, x1, y1))
P, PL, PD = '#4b4a3a', '#5a5845', '#39382c'      # drab plastic
M, ML, MD, MM = '#3c3c3c', '#505050', '#2a2a2a', '#474747'   # metal
GRIP, FORE, FORED, MAG, MAGL, MAGD = '#3a3c34', '#5a4f3a', '#463d2d', '#41332b', '#554337', '#31261f'
BLADE, BLADEL, BLACK = '#6c6e6f', '#8b8d8e', '#000000'

stock = smooth([(163, 446), (163, 446), (171, 431), (188, 426), (188, 426), (528, 429), (528, 429), (540, 438), (540, 438), (540, 476), (540, 476), (692, 476), (692, 476), (692, 490), (692, 490), (470, 491), (470, 491),
                (428, 497), (413, 509), (413, 509), (406, 518), (406, 518), (340, 523), (340, 523), (324, 535), (310, 529), (310, 529), (262, 541), (198, 561), (198, 561), (187, 554), (187, 554)], 5)
hole = smooth([(212, 516), (232, 519), (246, 509), (266, 506), (277, 516), (268, 529), (234, 535), (220, 531)])
mag = [(340, 518), (406, 512), (414, 546), (434, 602), (431, 611), (373, 629), (367, 621), (352, 566)]
grip = smooth([(490, 486), (490, 486), (538, 486), (538, 486), (524, 532), (508, 586), (500, 592), (463, 586), (456, 577), (470, 548), (485, 520)])
guard = smooth([(528, 486), (528, 486), (610, 486), (610, 486), (606, 508), (598, 525), (584, 531), (520, 529), (520, 529)])
receiver = [(535, 440), (690, 440), (694, 444), (694, 477), (541, 477), (535, 466)]
front = quad(690, 443, 754, 475)
handle = [(453, 398), (458, 387), (470, 382), (484, 383), (636, 396), (643, 401), (672, 431), (700, 435), (706, 443), (548, 443), (530, 426), (516, 420), (470, 414), (458, 409)]
window = [(517, 406), (632, 408), (656, 440), (558, 440), (544, 424), (520, 417)]
rear = [(662, 421), (672, 416), (704, 434), (704, 443), (684, 443)]
barrel = quad(750, 444, 896, 471)
block, sight = quad(854, 440, 894, 470), lvl([(855, 444), (871, 410), (871, 384), (893, 386), (893, 444)])
hilt, tabs, collar = quad(892, 444, 1004, 476), quad(914, 439, 934, 481), quad(1000, 446, 1012, 477)
blade = lvl([(1010, 450), (1140, 450), (1164, 456), (1184, 465), (1164, 472), (1140, 476), (1010, 475)])
post, fore = quad(695, 474, 714, 494), smooth([(690, 490), (690, 490), (720, 490), (720, 490), (722, 500), (718, 512), (723, 530), (720, 560), (724, 594), (724, 594), (687, 597), (687, 597), (690, 560), (691, 534), (686, 526), (693, 512), (689, 500)])
shapes = [stock, mag, grip, guard, receiver, front, handle, rear, barrel, block, sight, hilt, tabs, collar, blade, post, fore]

fill = (poly(guard, BLACK) + poly([(552, 488), (560, 488), (565, 505), (561, 516), (555, 514), (556, 504)], M)
    + poly(mag, MAG) + ''.join(poly([(343 + k * 9.2, 536 + k * 24), (410 + k * 8.5, 528 + k * 22), (412 + k * 8.5, 534 + k * 22), (345 + k * 9.2, 542 + k * 24)], MAGD) for k in range(3))
    + poly([(367, 619), (433, 599), (434, 602), (431, 611), (373, 629)], MAGL)
    + poly(grip, GRIP)
    + shade(stock, PL, P, PD) + poly(hole, BLACK) + box(320, 438, 402, 450, MD) + poly([(166, 474), (540, 474), (540, 480), (167, 480)], PD)
    + poly(post, MD) + poly(fore, FORE) + poly([(690, 512), (719, 512), (721, 520), (688, 520)], FORED)
    + poly(barrel, MD) + poly(quad(750, 444, 896, 453), M)
    + poly(front, M) + poly(quad(690, 443, 754, 453), ML) + poly(quad(690, 459, 754, 464), MD)
    + shade(receiver, ML, MM, MD) + box(586, 447, 620, 454, MD) + box(628, 447, 662, 454, MD)
    + poly(handle, M) + poly(window, BLACK) + poly([(470, 382), (484, 383), (636, 396), (640, 402), (484, 390), (470, 389)], ML) + poly(ellipse(470, 398, 11, 11), MD)
    + poly(rear, MM) + poly(block, MM) + poly(sight, MM) + poly(lvl([(866, 440), (873, 424), (880, 424), (880, 440)]), MD)
    + poly(tabs, MM) + shade(hilt, ML, M, MD) + poly(quad(948, 454, 976, 460), MD) + poly(collar, ML)
    + poly(blade, BLADE) + poly(lvl([(1012, 466), (1184, 465), (1164, 472), (1140, 476), (1012, 475)]), BLADEL))
d, n = document('XT68', 512, [stroked('Rifle', shapes, vanilla(1), FIT, ('Fill', fill, FIT))])
export(d, n, TEX + '/Item/Equipment/WeaponRanged/ROCA/Gun_XT68.png'); save(d, n, 'XT68')
