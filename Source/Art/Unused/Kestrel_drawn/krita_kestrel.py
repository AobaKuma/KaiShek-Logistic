# Kestrel: a plain disposable tube, muzzle right.
O, OL, OD, B, BL, BD, W = '#565c42', '#696f52', '#434833', '#3a3a38', '#4d4d4a', '#272726', '#b3ae9d'
def tube(x0, x1, h, c, l, k): return box(x0, 250 - h, x1, 250 + h, c) if x1 - x0 < FLAT else shade(corners(x0, 250 - h, x1, 250 + h), l, c, k)
shapes = [corners(56, 222, 460, 278), corners(24, 210, 56, 290), corners(452, 212, 490, 288), corners(96, 216, 112, 284), corners(330, 216, 346, 284),
    corners(262, 190, 330, 222), corners(330, 198, 344, 214), corners(248, 278, 344, 296), [(258, 294), (286, 294), (278, 348), (246, 348)], [(326, 294), (346, 294), (346, 336), (326, 336)],
    [(118, 278), (190, 278), (190, 292), (140, 292), (136, 326), (110, 326)]]
fill = (tube(56, 460, 28, O, OL, OD) + tube(24, 56, 40, B, BL, BD) + tube(452, 490, 38, B, BL, BD) + box(30, 216, 36, 284, BD) + box(478, 218, 484, 282, BD) + tube(96, 112, 34, B, BL, BD) + tube(330, 346, 34, B, BL, BD)
    + tube(416, 432, 28, '#c9a91c', '#dcbc2c', '#a88c14') + tube(56, 66, 28, OD, O, OD) + box(262, 190, 330, 222, B) + box(262, 190, 330, 199, BL) + box(330, 198, 344, 214, BD) + box(270, 204, 300, 210, BD) + box(312, 204, 322, 216, '#5b6f7a')
    + box(248, 278, 344, 296, B) + box(248, 278, 344, 284, BL) + poly(shapes[8], B) + poly([(258, 294), (266, 294), (256, 348), (246, 348)], BL) + box(292, 298, 296, 316, '#6f6f6d') + poly(shapes[9], B) + box(326, 294, 333, 336, BL)
    + poly(shapes[10], O) + box(118, 278, 190, 283, OL) + poly([(118, 292), (124, 292), (118, 326), (110, 326)], BD) + box(136, 246, 214, 251, W) + box(220, 246, 236, 251, W) + box(136, 256, 176, 260, W))
fit = 'translate(256 256) scale(0.98) translate(-257 -262)'
d, n = document('Kestrel', 512, [('Outline', outline(shapes, edge(1.2, .98)), fit), ('Fill', fill, fit)])
export(d, n, TEX + '/Item/Equipment/WeaponRanged/ROCA/Gun_Kestrel.png'); save(d, n, 'Kestrel')
