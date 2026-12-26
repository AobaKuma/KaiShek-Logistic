# The slung Stinger launcher (worn graphics). Run inside Krita after krita_common.py.
# The pictures are shared through FFF, so they are read from and written to that mod.
# From behind and in front it is the held launcher itself (Launcher.png), muzzle up, so both states match in every detail.
# From the side it is edge-on, drawn to the same measurements: the antenna is two slotted plates joined by a lattice.
OUT = os.path.normpath(ART + '/../../../_Fortified-Framework/1.7/Missiles/Textures/Things/Weapon/FFF_Stinger')
HELD = OUT + '/Launcher.png'
WEB, WEBD, STITCH = '#6a6040', '#514a31', '#746a49'


def sling(d, buckle, at_):
    """The strap and its buckle, each with its own outline, as groups for document()."""
    x, y, a = buckle
    web = (line(d, WEBD, 16) + line(d, WEB, 10) + '<path d="%s" fill="none" stroke="%s" stroke-width="1.6" stroke-dasharray="6 5"/>' % (d, STITCH))
    clip = ('<g transform="translate(%g %g) rotate(%g)">' % (x, y, a) + box(-11, -8, 11, 8, '#6f6f6d', 2) + box(-7, -3, 7, 3, '#2c2c2a') + '</g>')
    return [stroked('Sling', [], vanilla(1.35), at_, ('Web', web, at_)), stroked('Buckle', [], 5.6, at_, ('Clip', clip, at_))]


# Side view, in the held picture's own pixels (512): along the tube is x (muzzle right), across is y with the axis at 261.
G, GL, GD, S, SL, SD, W = '#4c564c', '#5d665e', '#3f453e', '#575755', '#6c6c69', '#474746', '#a8a49c'
def across(x0, h0, x1, h1): return [(x0, 261 - h0), (x1, 261 - h1), (x1, 261 + h1), (x0, 261 + h0)]
def seg(x0, x1, h, fill, light=None, dark=None):
    s = box(x0, 261 - h, x1, 261 + h, fill)
    if light: s += box(x0, 261 - h, x1, 261 - h + h * .4, light)
    if dark: s += box(x0, 261 + h - h * .45, x1, 261 + h, dark)
    return s


TUBE = [across(20, 26, 29, 26), across(29, 19, 35, 19), across(35, 15, 452, 15), across(81, 25, 88, 25), across(451, 16, 469, 16), across(469, 16, 483, 27), across(483, 27, 491, 27)]
TUBE_FILL = (seg(20, 29, 26, GL, None, G) + seg(29, 35, 19, SD) + seg(35, 452, 15, G, GL, GD)
    + ''.join(seg(a, b, 15, GL, '#6b756c', G) for a, b in ((35, 41), (72, 79), (90, 97), (131, 137), (148, 155), (287, 294)))
    + seg(81, 88, 25, S, SL, SD) + box(163, 255, 206, 260, W) + box(210, 255, 223, 260, W) + box(163, 263, 190, 267, W)
    + seg(451, 469, 16, S, SL, SD) + poly(across(469, 16, 483, 27), G) + poly([(469, 245), (483, 234), (483, 241), (469, 250)], GL) + poly([(469, 277), (483, 288), (483, 279), (469, 271)], GD) + seg(483, 491, 27, S, SL, SD))
PLATES = [corners(296, 233, 451, 246), corners(296, 276, 451, 289), corners(296, 233, 322, 289)]
PLATE_FILL = (box(296, 233, 322, 289, SD) + ''.join(line('M %g 236 L %g 261 L %g 286' % (x, x + 9, x), '#525250', 2.2) + line('M %g 236 L %g 261 L %g 286' % (x + 9, x, x + 9), '#525250', 2.2) for x in (299, 310))
    + ''.join(box(296, y, 451, y + 13, S) + box(296, y, 451, y + 4, SL) + box(296, y + 10, 451, y + 13, SD) + ''.join(box(x, y + 4, x + 9, y + 10, '#383836') for x in range(338, 445, 16)) for y in (233, 276))
    + box(306, 233, 320, 289, S) + box(306, 233, 320, 238, SL) + box(310, 252, 316, 270, '#383836'))
RODS = box(330, 249, 440, 253, SL) + box(330, 269, 440, 273, SD)   # on the tube between the plates, without an outline

# Muzzle up, tilted across the back.
def slung(tilt, scale, mirror=False):
    t = QTransform(); t.translate(256, 256)
    if mirror: t.scale(-1, 1)
    t.rotate(tilt); t.scale(scale, scale); t.rotate(-90); t.translate(-256, -261)
    return t


back = ('translate(256 256) scale(%g 1) rotate(-12) scale(0.93) translate(-256 -256)')
STRAP_BACK = 'M 344 86 C 432 150 430 330 282 422'
for view, mirror in (('north', False), ('south', True)):
    s = back % (-1 if mirror else 1)
    d, n = document('Stinger_Worn_' + view, 512, sling(STRAP_BACK, (398, 290, 105), s) + [('Launcher', HELD, slung(-12, 0.93, mirror))])
    export(d, n, OUT + '/Worn_%s.png' % view); save(d, n, 'Stinger_Worn_' + view)

side = 'translate(256 256) rotate(8) scale(0.95) rotate(-90) translate(-256 -261)'
d, n = document('Stinger_Worn_east', 512, sling('M 268 236 C 318 280 318 372 284 424', (309, 330, 96), 'translate(256 256) rotate(8) scale(0.95) translate(-256 -256)') + [
    stroked('Tube', TUBE + PLATES, vanilla(1.35), side, ('Tube fill', TUBE_FILL, side)), stroked('Antenna', PLATES, 3.3, side, ('Antenna fill', PLATE_FILL, side)), ('Rods', RODS, side)])
export(d, n, OUT + '/Worn_east.png'); save(d, n, 'Stinger_Worn_east')
