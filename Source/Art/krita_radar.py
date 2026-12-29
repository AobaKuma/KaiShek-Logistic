"""The infantry search radar: head, stand and folded pack, after the PSTAR (AN/PPQ-2) that the ROC Army's Stinger teams use: a wide flat antenna box with a
warning diamond, on a turning drive box; a tripod of single telescoping tubes, and the battery beside it on a cable. Style of the infantry fire control sight in DMSE: small round corners, soft gradients.

Run with the texture skill's krita_run.py, flush() in a second call. No paint masks. 512 px = 1.3 cells; it points north (up) and
turns about the middle of the picture. The menu icon is the finished stand with this head on it."""
OUT = TEX + '/Building/Security/ROCA/Radar_'
at0 = 'translate(0 0)'
OLIVE, OLIVEL, OLIVED, SLOT = '#4d4d40', '#5c5c4c', '#3d3d33', '#2c2c25'
G, GL, GD, GX = '#4a4a48', '#5c5c59', '#363635', '#262625'
RED, YELLOW = '#8c3b35', '#a8842f'
CLOTH, CLOTHL, CLOTHD, WEB = '#54543f', '#5f5f49', '#41412f', '#7d6c48'

def eased(p, d):
    """The polygon with its corners rounded, starting d before each corner."""
    out = []
    for i, (x, y) in enumerate(p):
        ends = []
        for qx, qy in (p[i - 1], p[(i + 1) % len(p)]):
            f = d / ((qx - x) ** 2 + (qy - y) ** 2) ** .5
            ends.append((x + (qx - x) * f, y + (qy - y) * f))
        (ax, ay), (bx, by) = ends
        out += [((1 - t) ** 2 * ax + 2 * t * (1 - t) * x + t * t * bx, (1 - t) ** 2 * ay + 2 * t * (1 - t) * y + t * t * by) for t in (0, .25, .5, .75, 1)]
    return out
both = lambda p: [p, [(512 - x, y) for x, y in p]]

# ---------------------------------------------------------------- antenna box
case = eased(corners(104, 92, 408, 218), 14)
face = eased(corners(130, 104, 382, 194), 8)
latches = [q for y in (110, 164) for q in both(corners(104, y, 118, y + 24))]     # inside the outline, or it turns lumpy when small
diamond = [(256, 113), (292, 149), (256, 185), (220, 149)]
antenna = (poly(case, OLIVED) + shade(eased(corners(104, 92, 408, 206), 14), OLIVEL, OLIVE, OLIVE) + ''.join(poly(p, GD) for p in latches)
           + shade(face, '#4a4a3e', '#434338', OLIVED)
           + poly([diamond[3], diamond[0], diamond[1]], RED) + poly([diamond[1], diamond[2], diamond[3]], GX))

# ---------------------------------------------------------------- neck and drive box
neck = corners(222, 214, 290, 256)
drive = eased(corners(194, 242, 318, 346), 12)
pads = both(corners(194, 264, 206, 312))
plug = eased(corners(236, 338, 276, 362), 5)
panel = eased(corners(214, 266, 298, 324), 8)
mount = (poly(plug, GD) + poly(drive, OLIVED) + shade(eased(corners(194, 242, 318, 334), 12), OLIVEL, OLIVE, OLIVE) + ''.join(poly(p, GD) for p in pads)
         + shade(neck, GL, G, GD, across=True) + box(222, 220, 290, 230, GX)
         + poly(panel, OLIVED) + box(226, 278, 286, 285, SLOT) + box(226, 298, 264, 308, YELLOW))

d, n = document('Radar_SearchHead', 512, [stroked('Head', [case, neck, drive, plug], vanilla(1.3), at0, ('Drive', mount, at0), ('Antenna', antenna, at0))])
export(d, n, OUT + 'SearchHead.png'); save(d, n, 'Radar_SearchHead')

# ---------------------------------------------------------------- tripod: two legs forward, one back; battery behind on the right
def turned_(p, deg, cx=256, cy=256):
    a = deg * pi / 180
    return [(cx + (x - cx) * cos(a) - (y - cy) * sin(a), cy + (x - cx) * sin(a) + (y - cy) * cos(a)) for x, y in p]
def leg(deg, toward):   # drawn pointing back (down) and turned about the hub
    upper, lower, clamp, foot = (turned_(p, deg) for p in (corners(242, 280, 270, 384), corners(247, 380, 265, 446), eased(corners(236, 366, 276, 390), 4), eased(corners(236, 436, 276, 464), 7)))
    return [upper, lower, clamp, foot], fade(upper, GL, GD, toward, .4) + poly(lower, G) + poly(clamp, GD) + poly(foot, '#424240')
LEGS = [leg(a, t) for a, t in ((0, 'up'), (120, 'right'), (-120, 'left'))]
disc = lambda r, c: poly(ellipse(256, 256, r, r, 60), c)
battery = eased(corners(338, 316, 454, 414), 10)
cable = [(272, 290), (284, 278), (362, 338), (350, 350)]
d, n = document('Radar_Stand', 512, [
    stroked('Battery', [battery, cable], vanilla(1.3), at0,
            ('Battery fill', poly(cable, GX) + poly(battery, OLIVED) + shade(eased(corners(338, 316, 454, 400), 10), OLIVEL, OLIVE, OLIVE)
             + ''.join(box(x, 334, x + 10, 382, GD) for x in (338, 444)) + poly(eased(corners(360, 332, 432, 386), 6), OLIVED)
             + box(370, 342, 422, 349, SLOT) + box(370, 362, 402, 371, YELLOW), at0)),
    stroked('Tripod', [p for l in LEGS for p in l[0]] + [ellipse(256, 256, 50, 50, 60)], vanilla(1.3), at0,
            ('Tripod fill', ''.join(l[1] for l in LEGS) + disc(50, OLIVED) + disc(40, OLIVE) + disc(26, GD) + disc(12, GX), at0))])
export(d, n, OUT + 'Stand.png'); save(d, n, 'Radar_Stand')

# ---------------------------------------------------------------- folded: 512 px = 1 cell. Antenna strapped on the pack, tripod on top. The game
# draws a folded thing in an open crate that hides its lower half, so what tells it apart sits above the middle.
tubes = [corners(104, y, 408, y + 18) for y in (66, 88, 110)]
feet = [eased(corners(388, y - 2, 420, y + 20), 5) for y in (66, 88, 110)]
hub = eased(corners(90, 58, 134, 136), 7)
sack = eased(corners(126, 118, 386, 446), 22)
pocket = eased(corners(188, 330, 324, 424), 12)
plate = eased(corners(82, 146, 430, 288), 14)
plate_face = eased(corners(112, 160, 400, 262), 8)
sign = [(256, 170), (297, 211), (256, 252), (215, 211)]
straps = lambda y0, y1: ''.join(box(x, y0, x + 22, y1, WEB) for x in (158, 332))
d, n = document('Radar_SearchPack', 512, [
    stroked('Tripod', tubes + feet + [hub], vanilla(1), at0,
            ('Tripod fill', box(104, 66, 408, 128, GX) + ''.join(poly(p, c) for p, c in zip(tubes, (GL, G, GD))) + ''.join(poly(p, '#424240') for p in feet) + poly(hub, OLIVED) + box(98, 66, 126, 88, OLIVE), at0)),
    stroked('Pack', [sack], vanilla(1), at0,
            ('Pack fill', shade(sack, CLOTHL, CLOTH, CLOTHD) + straps(118, 446) + poly(pocket, CLOTHD)
             + poly(eased(corners(188, 330, 324, 362), 10), CLOTH), at0)),
    stroked('Antenna', [plate], .018 * 512, at0,
            ('Antenna fill', poly(plate, OLIVED) + shade(eased(corners(82, 146, 430, 274), 14), OLIVEL, OLIVE, OLIVE) + ''.join(box(x, y, x + 16, y + 26, GD) for x in (82, 414) for y in (166, 230))
             + shade(plate_face, '#4a4a3e', '#434338', OLIVED) + poly([sign[3], sign[0], sign[1]], RED) + poly([sign[1], sign[2], sign[3]], GX), at0)),
    ('Straps', straps(132, 302) + ''.join(box(x - 4, y, x + 26, y + 16, GD) for x in (158, 332) for y in (306,)), at0)])
export(d, n, OUT + 'SearchPack.png'); save(d, n, 'Radar_SearchPack')

def icon():
    canvas = QImage(512, 512, QImage.Format_ARGB32)
    canvas.fill(Qt.transparent)
    p = QPainter(canvas)
    p.setRenderHints(QPainter.SmoothPixmapTransform | QPainter.Antialiasing)
    for f in (OUT + 'Stand.png', OUT + 'SearchHead.png'):
        picture = QImage(f)
        if picture.isNull(): raise IOError('missing ' + f)
        p.drawImage(0, 0, picture.scaled(512, 512, Qt.IgnoreAspectRatio, Qt.SmoothTransformation))
    p.end()
    return canvas.save(OUT + 'SearchIcon.png')
JOBS.append(icon)
