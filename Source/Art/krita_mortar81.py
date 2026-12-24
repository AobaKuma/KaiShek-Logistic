"""81mm infantry mortar (the Taiwanese T75, after the M29): baseplate, tube on its bipod, and folded for carrying.

Run with the texture skill's krita_run.py (or exec after krita_common.py, then flush() in a second call). No paint masks.
Seen from above with the muzzle right and raised, so its bore shows. The turret turns about the middle of the picture: that is the
socket of the baseplate. Gunner's left (up) is the sight, his right (down) the traversing handwheel, as on the real one.
Gun and base are 512 px at 2 cells, so one cell is 256 px."""
import math

OUT = TEX + '/Building/Security/ROCA/Mortar81_'
at0 = 'translate(0 0)'
G1, G2, G3, G4, G5, G6 = '#737373', '#666666', '#595959', '#4d4d4d', '#434343', '#383838'
LEG, LEGL, LEGD, PAD, BLACK = '#3a3a3a', '#474747', '#2c2c2c', '#434343', '#000000'
OLIVE, OLIVEL, OLIVED, OLIVEDD = '#4b4d3e', '#585a49', '#3b3d31', '#2c2e25'
def bar(x0, y0, x1, y1, w0, w1):
    d = math.hypot(x1 - x0, y1 - y0); nx, ny = (y1 - y0) / d, -(x1 - x0) / d
    return [(x0 + nx * w0, y0 + ny * w0), (x1 + nx * w1, y1 + ny * w1), (x1 - nx * w1, y1 - ny * w1), (x0 - nx * w0, y0 - ny * w0)]
def along(q, f): return q[0] + (q[2] - q[0]) * f, q[1] + (q[3] - q[1]) * f
c = 256
half = lambda x0, x1, h: corners(x0, c - h, x1, c + h)

# ---------------------------------------------------------------- baseplate: round, a raised rim, webs to the socket
def plate(cx, cy, r):
    rim = ellipse(cx, cy, r, r, 60)
    webs = ''.join(poly(bar(cx, cy, cx + .80 * r * math.cos(a), cy + .80 * r * math.sin(a), .10 * r, .10 * r), OLIVE) for a in (math.pi / 6 + i * math.pi / 3 for i in range(6)))
    return [rim], (shade(rim, OLIVEL, OLIVE, OLIVE) + poly(ellipse(cx, cy, .80 * r, .80 * r, 60), OLIVED) + webs
                   + poly(ellipse(cx, cy, .40 * r, .40 * r, 40), OLIVE) + poly(ellipse(cx, cy, .22 * r, .22 * r, 30), OLIVEDD))
shapes, fill = plate(c, c, 66)
d, n = document('Mortar81_Base', 512, [stroked('Baseplate', shapes, vanilla(2), at0, ('Baseplate fill', fill, at0))])
export(d, n, OUT + 'Base.png'); save(d, n, 'Mortar81_Base')

# ---------------------------------------------------------------- tube
breech = [(238, 249), (243, 243), (262, 239), (262, 273), (243, 269), (238, 263)]
tube_, collar, clamp = half(260, 466, 17), half(312, 322, 20), [(366, 233), (372, 228), (396, 228), (402, 233), (402, 279), (396, 284), (372, 284), (366, 279)]
mouth = ellipse(466, c, 9, 17)
tube_shapes = [breech, tube_, collar, clamp, mouth]
tube_fill = (poly(breech, G6) + shade(tube_, G1, G4, G6)
             + ''.join(shade(half(x, x + 5, 17), G3, G5, LEG) for x in (274, 288, 336, 350))     # a few of its many cooling fins
             + shade(collar, G3, G5, LEG) + shade(clamp, G2, G4, G5)
             + poly(ellipse(466, c, 9, 17), G2) + poly(ellipse(467, c, 6, 12.5), BLACK))

# ---------------------------------------------------------------- yoke across the tube: sight on one end, handwheel on the other
cross, screw, wheel_ = corners(377, 206, 391, 310), corners(379, 300, 389, 326), corners(372, 322, 396, 332)
sight, eyepiece = corners(370, 190, 398, 216), corners(360, 194, 372, 206)
yoke_shapes = [cross, screw, wheel_, sight, eyepiece]
yoke_fill = poly(cross, G5) + poly(screw, G3) + poly(wheel_, G2) + poly(eyepiece, G6) + poly(sight, G4) + poly(corners(376, 196, 392, 207), G2)

# ---------------------------------------------------------------- bipod: two legs from under the yoke, feet out to the sides and forward
def leg(q):
    s, f, x = bar(*q, 6.5, 6.5), bar(*along(q, .50), *along(q, .66), 8, 8), ellipse(q[2], q[3], 14, 14, 30)
    return [s, f, x], fade(s, LEGL, LEGD, 'left', .4) + poly(f, PAD) + poly(x, PAD) + poly(ellipse(q[2], q[3], 6, 6, 20), LEGD)
legs = [leg((384, c + s * 14, 440, c + s * 112)) for s in (-1, 1)]
pic = [stroked('Bipod', legs[0][0] + legs[1][0], vanilla(2), at0, ('Bipod fill', legs[0][1] + legs[1][1], at0)),
       stroked('Mortar', yoke_shapes + tube_shapes, vanilla(2), at0, ('Yoke fill', yoke_fill, at0), ('Tube fill', tube_fill, at0))]
d, n = document('Mortar81_Gun', 512, pic)
export(d, n, OUT + 'Gun.png'); save(d, n, 'Mortar81_Gun')

# ---------------------------------------------------------------- folded, on the ground and in menus: 512 px at 1.3 cells
# the plate at the back, the tube upright on it and the bipod closed beside it, to the scale of the mortar when set up
FOLD, S = 1.3, 1.5
up = 'translate(242 376) rotate(-90) scale(%g) translate(-256 -256)' % S
back, back_fill = plate(242, 376, 100)
def closed(y, tone):
    q = (292, y, 432, y)
    s, f, x = bar(*q, 6.5, 6.5), bar(*along(q, .50), *along(q, .66), 8, 8), corners(426, y - 9, 436, y + 9)
    return [s, f, x], poly(s, tone) + poly(f, PAD) + poly(x, PAD)
a, b = closed(293, LEGL), closed(307, LEG)
head = [(276, 280), (284, 276), (300, 276), (300, 324), (284, 324), (276, 320)]
strap = corners(338, 285, 350, 315)
bipod_shapes, bipod_fill = a[0] + b[0] + [head], a[1] + b[1] + poly(head, G4) + poly(strap, '#6a6040')
d, n = document('Mortar81_Icon', 512, [stroked('Baseplate', back, vanilla(FOLD), at0, ('Baseplate fill', back_fill, at0)),
                                       stroked('Bipod', bipod_shapes, vanilla(FOLD), up, ('Bipod fill', bipod_fill, up)),
                                       stroked('Tube', tube_shapes, vanilla(FOLD), up, ('Tube fill', tube_fill, up))])
export(d, n, OUT + 'Icon.png'); save(d, n, 'Mortar81_Icon')
