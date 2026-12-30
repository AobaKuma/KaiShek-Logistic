# The liaison transport, 896 x 640 px = 7 x 5 cells, nose to the right like the vanilla shuttles. Run with krita_run.py, see the skill.
# LIVERY = 'canteen' (krita_liaison_transport_canteen.py) draws the blue flying canteen instead: TransportShuttleCanteen, _Flying.
# Two sets from one drawing: TransportShuttle (standing, blades visible) and TransportShuttle_Flying (the same, fans blurred), each _east,
# _north and _south (640 x 896 px = 5 x 7 cells) as Graphic_Multi wants them; west is east mirrored by the game.
#
# Real aircraft behind it (photographs looked at, not traced; all on Wikimedia Commons):
#   CH-47SD Chinook, flown by the ROC Army: round cabin windows, long side sponson, large windscreen with a dark nose, broad aft pylon with
#     an engine at its foot, the drive shaft tunnel along the roof. Lengths are taken from the three-view drawing.
#   Bell X-22A: four tilting ducted fans in two pairs, driven through shafts, in place of the rotors. Drawn upright, as for landing.
#   Boeing-Vertol BV-347: a Chinook that flew with wings.
# View: from above and the near side. y = 281 is the centre line of the roof; things further out on the near side lie lower, higher ones higher.
W, H = 896, 640
OUT = .047 * 128                                                 # outline of vanilla furniture and vehicles, in pixels
HERE = 'translate(0 0)'
# Matt army paint: neighbouring tones lie close together and nothing shines. Wider steps, or glints on the glass, look like a plastic toy.
G1, G2, G3, G4, G5 = '#666a54', '#5f634e', '#555946', '#494c3c', '#383b2f'    # olive drab, light to dark
SL, S1, S2, S3, S4 = '#686b64', '#5c5f59', '#4d504b', '#3b3e39', '#282b28'                    # bare metal
GLASS, GX = '#282d31', '#424536'
CANTEEN = globals().get('LIVERY') == 'canteen'                   # krita_liaison_transport_canteen.py sets it: the same aircraft, rebuilt as a flying canteen
if CANTEEN: G1, G2, G3, G4, G5, GX = '#4f6c90', '#486385', '#3f5775', '#344861', '#273648', '#304158'
BLUE, WHITE, STENCIL = '#34496f', '#c4c4b8', '#8f917f'


def bezier(a, b, c, d, n=14): return [tuple((1 - t) ** 3 * a[j] + 3 * t * (1 - t) ** 2 * b[j] + 3 * t * t * (1 - t) * c[j] + t ** 3 * d[j] for j in (0, 1)) for t in (i / n for i in range(n + 1))]
def grad(p, stops, dx=0, dy=1):
    GRADIENTS[0] += 1
    return '<defs><linearGradient id="lt%d" x1="0" y1="0" x2="%g" y2="%g">%s</linearGradient></defs><polygon points="%s" fill="url(#lt%d)"/>' % (
        GRADIENTS[0], dx, dy, ''.join('<stop offset="%g" stop-color="%s"/>' % s for s in stops), pts(p), GRADIENTS[0])
def veil(p, color, o): return '<polygon points="%s" fill="%s" fill-opacity="%g"/>' % (pts(p), color, o)
def round_box(x0, y0, x1, y1, r):
    return [(cx + r * cos(a + k * pi / 12), cy + r * sin(a + k * pi / 12)) for cx, cy, a in ((x1 - r, y1 - r, 0), (x0 + r, y1 - r, pi / 2), (x0 + r, y0 + r, pi), (x1 - r, y0 + r, 3 * pi / 2)) for k in range(7)]


# ---------------------------------------------------------------- ducted fans
K = .8                                                           # circles seen from above
R, TALL = 76, 54
def arc(cx, cy, r, a0, a1, n=24): return [(cx + r * cos((a0 + (a1 - a0) * i / n) * pi / 180), cy + r * K * sin((a0 + (a1 - a0) * i / n) * pi / 180)) for i in range(n + 1)]
def duct(cx, cy, turn, spin):
    """An upright duct with its fan: (outline shapes, fill). turn: angle of the first blade; spin: blurred."""
    wall = arc(cx, cy, R, 180, 360) + arc(cx, cy + TALL, R - 5, 0, 180)
    art = grad(wall, ((0, G2), (.45, G2), (1, G4)), 1, 0)
    art += poly(arc(cx, cy + TALL - 14, R - 4, 0, 180) + arc(cx, cy + TALL, R - 5, 180, 0), S3)      # exhaust rim
    art += poly(arc(cx, cy + 4, R, 0, 180) + arc(cx, cy, R, 180, 0), G5)                             # shade under the lip
    art += poly(ellipse(cx, cy, R, R * K), G1)                                                     # intake lip
    r = R - 15
    art += poly(ellipse(cx, cy, r, r * K), S3)                                                       # inside wall, far side
    low = 9                                                                                          # the fan sits this much deeper
    disc = [p for p in arc(cx, cy, r, 0, 180)] + [p for p in arc(cx, cy + low, r, 200, 340)]
    art += poly(disc, S4)
    at_ = lambda a, q: (cx + q * cos(a * pi / 180), cy + low + q * K * sin(a * pi / 180))
    if spin:
        art += poly(ellipse(cx, cy + low, r - 9, (r - 9) * K), '#3b3e3b') + poly(ellipse(cx, cy + low, r - 25, (r - 25) * K), '#4a4d49')
        for k in range(3): art += veil([at_(turn + 120 * k + d, 14) for d in (0, 40)] + [at_(turn + 120 * k + d, r - 9) for d in (46, 34, 22, 10, -2)], S1, .22)
    else:
        for k in range(3):                                       # three broad blades, as on the X-22
            a = turn + 120 * k
            art += poly([at_(a - 24, 14), at_(a - 12, r - 11), at_(a + 9, r - 11), at_(a + 26, 14)], S1)
    art += poly(ellipse(cx, cy + low, 17, 17 * K), S3) + poly(ellipse(cx, cy + low - 5, 13, 13 * K), S2)
    return [wall, ellipse(cx, cy, R, R * K)], art


FRONT, REAR, NEAR, FAR = 652, 288, 460, 104
def wing(x, side):
    """The stub that carries a duct, seen from above; the pivot sits at its tip."""
    if side == 'far': p = [(x - 48, 236), (x + 48, 236), (x + 40, 196), (x - 40, 196)]; return [p], poly(p, G3)
    p = [(x - 54, 330), (x + 54, 330), (x + 40, 424), (x - 40, 424)]
    art = grad(p, ((0, G3), (.35, G2), (1, G2))) + poly([(x - 54, 330), (x - 43, 330), (x - 31, 424), (x - 40, 424)], G4)
    return [p], art + poly(corners(x - 26, 384, x + 26, 424), G4) + poly(corners(x - 20, 384, x + 20, 424), S2)


# ---------------------------------------------------------------- fuselage
nose_top, nose_low = bezier((722, 226), (802, 226), (856, 268), (857, 340)), bezier((857, 340), (857, 404), (808, 444), (724, 444))
hull = [(72, 252), (92, 226)] + nose_top + nose_low + [(214, 444), (72, 352)]
sponson = round_box(176, 398, 706, 466, 24)
pylon = [(98, 306), (80, 172), (92, 150), (186, 150)] + bezier((186, 150), (210, 172), (222, 262), (266, 306))
cap = [(80, 172), (92, 150), (102, 126), (176, 126), (198, 150), (204, 172)]
wheel_shapes, wheel_art = wheel(524, 474, 19, 12, '#41423e', S4, S2)

body = grad(hull, ((0, G3), (.12, G2), (.44, G2), (.54, G3), (1, GX)))
body += veil([(72, 252), (92, 226), (150, 226), (112, 300), (120, 384), (72, 352)], '#000000', .16)               # upswept tail
body += poly(corners(118, 300, 124, 378), G5)                                                                     # hinge of the ramp
tunnel = [(200, 264)] + [(690, 264), (712, 272), (712, 288), (690, 296)] + [(200, 296)]
roof = poly(tunnel, G4) + poly([(200, 262), (690, 262), (710, 272), (690, 287), (200, 287)], G1)
roof += ''.join(box(x, 262, x + 4, 287, G3) for x in (372, 452, 532))
# the foot of the forward pylon, cut down to a gearbox for the front pair of fans: a raised block with a sloped front
hump = [(590, 240), (694, 240)] + bezier((694, 240), (728, 246), (738, 262), (738, 276))
roof += poly(hump + [(738, 290)] + bezier((738, 290), (734, 306), (716, 316), (694, 318)) + [(590, 318)], G4)
roof += poly(hump + bezier((738, 276), (734, 288), (716, 294), (694, 295)) + [(590, 295)], G1) + box(590, 240, 596, 318, G4) + box(640, 303, 676, 310, G5, 3)
roof += ''.join(box(x, 310, x + 46, 326, G3, 3) for x in (392, 478)) + ''.join(box(x, 236, x + 46, 250, G3, 3) for x in (392, 478))
side = ''.join(poly(ellipse(x, 366, 17, 16), G5) + poly(ellipse(x, 367, 12.5, 12), GLASS) for x in (380, 434, 488, 542))
side += poly(round_box(716, 348, 740, 426, 5), G5) + poly(round_box(719, 351, 737, 423, 4), G3)                    # crew door
pod = grad(sponson, ((0, G2), (.2, G2), (.42, G3), (1, G4))) + ''.join(box(x, 404, x + 4, 460, G4) for x in (400, 470))
pod += ''.join(box(x, 428, x + w, 438, STENCIL) for x, w in ((412, 5), (421, 10), (435, 4), (443, 13)))              # stencilled number

# windscreen: a band round the front between the roof and the nose, cut by posts
inner = bezier((744, 240), (782, 262), (790, 322), (756, 356))
outer = bezier((774, 242), (822, 274), (832, 342), (796, 388))
def pane(a, b): n = len(inner) - 1; i, j = round(a * n), round(b * n); return inner[i:j + 1] + outer[i:j + 1][::-1]
frame = [(738, 238), (768, 238)] + bezier((780, 240), (832, 274), (842, 344), (802, 398)) + [(744, 400), (748, 352)] + inner[::-1]
screen = poly(frame, G4) + ''.join(poly(pane(a, b), GLASS) for a, b in ((.0, .22), (.29, .5), (.57, .79)))
screen += poly([inner[13], outer[13], outer[14], (790, 394), (750, 390), (754, 360)], GLASS)                      # side window
nose = [p for p in nose_top if p[0] > 830] + [p for p in nose_low if p[0] > 818] + bezier((818, 414), (838, 384), (844, 326), (832, 276), 10)[1:]
screen += grad(nose, ((0, S3), (.4, S3), (1, S4)))

# aft pylon with the engine at its foot
fin = grad(pylon, ((0, G2), (.55, G3), (1, G4))) + poly(cap, G1)
fin += poly([(80, 172), (98, 306), (112, 306), (95, 172)], G5)
roundel = lambda x, y, r: poly(ellipse(x, y, r, r), BLUE) + poly(ellipse(x, y, r * .5, r * .5), WHITE)               # the national marking, reduced to two circles
if not CANTEEN: fin += roundel(152, 224, 27)
jet, intake = round_box(112, 296, 206, 346, 8), [(206, 298), (222, 302), (240, 314), (240, 328), (222, 340), (206, 344)]
pipe = [(88, 302), (114, 298), (114, 344), (88, 340)]
engine = poly([(x, y + 7) for x, y in jet], G5) + shade(pipe, S1, S2, S4) + poly(corners(88, 306, 94, 336), S4) + shade(jet, G1, G2, G4) + box(140, 296, 146, 346, G4)
engine += shade(intake, SL, S1, S3) + box(203, 296, 210, 346, G5)


# ---------------------------------------------------------------- the canteen
# After the blue pickups ("little bees") that follow the troops to the ranges, and the army's own canteen truck: sheet metal sides that
# swing up into awnings on struts, two shelves of snacks, a counter with a cool box, and white discs with red characters along the
# side board. The characters are reduced to a red block. In flight the sides are shut.
# The back keeps the hull's own structure: the beam from the aft pylon to the gearbox runs on over the hatch, which is cut in below it.
T1, T2, T3, T4 = '#85877f', '#787a73', '#64665f', '#474944'       # galvanized sheet metal, dulled
RED, YELLOW, GREEN, ORANGE, COOL, INSIDE = '#8a443b', '#a88f48', '#5d7650', '#9c6a3f', '#6f8ea8', '#24262a'
BOX0, BOX1 = 350, 586                                            # the hatch along the hull, between the fans
def disc(x, y, r):
    """A white sign disc with a red block standing for its character. No crossing strokes: they would read as a red cross."""
    q, k = r * .5, .82                                           # flattened: it sits on a side the camera looks down on
    return poly(ellipse(x, y, r, r * k), WHITE) + box(x - q, y - q * k, x + q, y - 1.2, RED, 1) + box(x - q, y + 1.2, x + q, y + q * k, RED, 1)
def tone(c, f): return '#' + ''.join('%02x' % min(255, int(int(c[i:i + 2], 16) * f)) for i in (1, 3, 5))
def tier(x0, x1, y, depth, height, colors, gap=8):
    """A row of boxes on a shelf, seen like the aircraft itself: from above and the near side, without vanishing points. So every edge that
    runs outward or down is vertical on the picture; the top of a box shows (depth), and below it its darker front (height)."""
    s = (x1 - x0 + gap) / len(colors)
    return ''.join(box(a, y, a + s - gap, y + depth, c) + box(a, y + depth, a + s - gap, y + depth + height, tone(c, .72)) for a, c in ((x0 + i * s, c) for i, c in enumerate(colors)))
def canteen_side(open_):
    """The hatch in the near side on the east picture, below the beam along the roof."""
    if not open_:                                                # shut: the sheet follows the round of the hull
        art = grad(corners(BOX0, 302, BOX1, 404), ((0, T1), (.35, T2), (1, '#54564f'))) + box(BOX0, 302, BOX1, 306, T4) + box(BOX0, 399, BOX1, 404, T4)
        return art + ''.join(veil(corners(x, 306, x + 4, 399), '#000000', .16) for x in range(BOX0 + 44, BOX1 - 20, 48)) + box(452, 384, 484, 391, T4, 2)
    art = box(BOX0, 302, BOX1, 408, INSIDE)
    # two steps of a stand, the lower one further out
    art += tier(360, 576, 347, 8, 12, (RED, YELLOW, GREEN, ORANGE, RED)) + box(BOX0, 367, BOX1, 371, T3)
    art += tier(360, 498, 375, 9, 14, (YELLOW, RED, GREEN)) + box(508, 372, 576, 385, WHITE) + box(508, 385, 576, 398, COOL)
    # the counter sticks out from the hull: mostly its top shows, then the edge, then its shade on the sponson
    art += box(346, 398, 590, 414, T1) + box(346, 398, 590, 401, T3) + box(346, 414, 590, 419, T4) + veil(corners(346, 419, 590, 426), '#000000', .22)
    art += ''.join(box(x, 334, x + 5, 402, S1) for x in (350, 581))                                      # struts, upright
    # the awning: a flat sheet standing out from below the beam, its ribs square to the hull; its shade falls on the upper goods
    art += veil(corners(BOX0, 340, BOX1, 351), '#000000', .35)
    art += grad(corners(BOX0 - 4, 302, BOX1 + 4, 335), ((0, T3), (.3, T2), (1, T1))) + ''.join(box(x, 304, x + 4, 335, T3) for x in range(BOX0 + 44, BOX1 - 20, 48))
    return art + box(BOX0 - 4, 335, BOX1 + 4, 341, T4) + box(BOX0 - 4, 300, BOX1 + 4, 303, G5)
def canteen_top(along, north, open_):
    """The hatches from above, for north and south, beside the untouched back: (outline shapes, what lies under the awnings, fill)."""
    y0, y1 = sorted((along(BOX0), along(BOX1)))
    if not open_: return [], '', box(256, y0, 264, y1, T2) + box(376, y0, 384, y1, T2)
    art = box(260, y0 + 3, 264, y1, G5) + box(376, y0 + 3, 380, y1, G5)
    awnings, trays, under = both([(262, y0 + 4), (262, y1), (218, y1 + 6), (218, y0 - 2)]), both(corners(192, y0 + 2, 222, y1 + 4)), ''
    for p, x in zip(trays, (196, 428)):
        under += poly(p, T3)
        s = (y1 - y0 - 4) / 7
        under += ''.join(box(x, y0 + 5 + i * s, x + 16, y0 + 5 + (i + 1) * s - 6, c, 2) for i, c in enumerate((RED, YELLOW, GREEN, RED, COOL, YELLOW, ORANGE)))
    for p, x in zip(awnings, (218, 417)): art += poly(p, T2) + box(x, y0 - 2, x + 5, y1 + 6, T4)
    return awnings + trays, under, art


SETS = (('TransportShuttle', False), ('TransportShuttle_Flying', True))
if CANTEEN:
    SETS = (('TransportShuttleCanteen', False), ('TransportShuttleCanteen_Flying', True))
    pod = grad(sponson, ((0, G2), (.2, G2), (.42, G3), (1, G4))) + ''.join(disc(x, 445, 16) for x in (398, 446, 494, 542))
    side = poly(round_box(716, 348, 740, 426, 5), G5) + poly(round_box(719, 351, 737, 423, 4), G3)                 # no windows, the crew door only
for name, spin in SETS:
    name += '_east'
    parts = {k: duct(x, y, turn, spin) for k, x, y, turn in (('ff', FRONT, FAR, 20), ('rf', REAR, FAR, 75), ('fn', FRONT, NEAR, 100), ('rn', REAR, NEAR, 40))}
    wings = {k: wing(x, s) for k, x, s in (('ff', FRONT, 'far'), ('rf', REAR, 'far'), ('fn', FRONT, 'near'), ('rn', REAR, 'near'))}
    group = lambda title, keys, *more: stroked(title, sum((parts[k][0] + wings[k][0] for k in keys), []), OUT, HERE, *[(title + ' ' + k, wings[k][1] + parts[k][1], HERE) for k in keys])
    d, n = document(name, (W, H), [
        group('Far fans', ('rf', 'ff')),
        stroked('Fuselage', [hull, sponson, pylon, cap, jet, pipe, intake] + wheel_shapes, OUT, HERE, ('Wheel', wheel_art, HERE), ('Hull', body, HERE), ('Roof', roof, HERE), ('Side', side, HERE),
                ('Sponson', pod, HERE), *([('Canteen', canteen_side(not spin), HERE)] if CANTEEN else []), ('Windscreen', screen, HERE), ('Aft pylon', fin, HERE), ('Engine', engine, HERE)),
        ('Near wings', [(k, wings[k][1], HERE) for k in ('rn', 'fn')], 0),
        stroked('Near fans', parts['rn'][0] + parts['fn'][0], OUT, HERE, *[('Near fan ' + k, parts[k][1], HERE) for k in ('rn', 'fn')])])
    export(d, n, TEX + '/Building/Misc/ROCA/' + name + '.png'); save(d, n, name)


# ================================================================ north and south: the same aircraft turned.
# along() takes a place on the east picture (x, nose to the right) to a height on this one; lengths shrink by L because the camera looks
# down on them. Sideways the measures are those of the roof. What stands higher is moved up: the pylon by LIFT; the sponsons lie DROP lower.
L, LIFT, DROP, CX = .88, 110, 45, 320
SIDE = 185                                                       # centre line to the centre of a duct
def both(p): return [p, [(2 * CX - x, y) for x, y in p][::-1]]
def mirrored(p): return p + [(2 * CX - x, y) for x, y in p][::-1]
def polar(cy, rx, ry, a0, a1, n=12): return [(CX + rx * cos((a0 + (a1 - a0) * i / n) * pi / 180), cy + ry * sin((a0 + (a1 - a0) * i / n) * pi / 180)) for i in range(n + 1)]
def glazing(cy, small, big, posts): return ''.join(poly(polar(cy, *small, a, b) + polar(cy, *big, b, a), GLASS) for a, b in posts)
def bar(x0, x1, ya, yb, fill, rx=0): return box(x0, min(ya, yb), x1, max(ya, yb), fill, rx)


def upright_view(north, open_=True):
    """Everything but the fans: (outline shapes, [(layer, fill)], along)."""
    along = (lambda x: 428 + (465 - x) * L) if north else (lambda x: 483 + (x - 465) * L)
    tail, shoulder = along(72), along(722)
    # ---- hull seen from above, with the end that faces the camera below it
    if north:
        hull = mirrored([(320, 118)] + bezier((320, 118), (284, 118), (256, 150), (256, shoulder))[1:] + [(256, along(150)), (270, tail)])
        end = [(270, tail - 1), (370, tail - 1), (358, tail + 36), (282, tail + 36)]
    else:
        hull = mirrored([(320, tail), (270, tail), (256, along(150)), (256, 772)] + bezier((256, 772), (256, 838), (282, 872), (320, 872))[1:])
        end = []
    body = grad(hull, ((0, G4), (.1, G3), (.2, G2), (.8, G2), (.9, G3), (1, G4)), 1, 0)
    a, b = sorted((tail, along(150)))
    body += veil([p for p in hull if a - 1 <= p[1] <= b + 1], '#000000', .16)
    if north: body += poly(end, G5) + poly([(282, tail + 4), (358, tail + 4), (350, tail + 30), (290, tail + 30)], GX)       # underside: the loading ramp
    # ---- sponsons, low on both sides; the end towards the camera shows its face
    y0, y1 = sorted((along(176) + DROP, along(706) + DROP))
    long_ = round_box(222, y0, 300, y1 + 34, 22)
    sponsons = both(long_)
    pods = ''.join(poly(p, GX) for p in sponsons) + ''.join(poly(p, G3) for p in both(round_box(222, y0, 300, y1, 22)))
    pods += ''.join(bar(x, x + 40, along(q) + DROP, along(q) + DROP + 4, G4) for q in (400, 470) for x in (222, 378))
    # ---- roof: shaft tunnel, hatches, gearbox of the front pair of fans
    roof = bar(303, 337, along(200), along(640), G4) + bar(307, 333, along(200), along(640), G1)
    roof += ''.join(bar(307, 333, along(x), along(x) + 4, G3) for x in (372, 452, 532))
    roof += ''.join(bar(x, x + 14, along(q), along(q + 46), G3, 3) for q in (392, 478) for x in (271, 355))
    if north:
        top = mirrored([(320, along(738))] + bezier((320, along(738)), (296, along(738)), (286, along(722)), (286, along(694)))[1:] + [(286, along(590))])
        roof += poly([(286, along(620)), (354, along(620)), (354, along(590) + 22), (286, along(590) + 22)], G4) + poly(top, G1) + box(304, along(590) + 8, 336, along(590) + 15, G5, 3)
    else:
        top = mirrored([(320, along(590)), (286, along(590)), (286, along(694))] + bezier((286, along(694)), (286, along(722)), (296, along(738)), (320, along(738)))[1:])
        roof += poly(top[:1] + [(x, y + (22 if y > along(660) else 0)) for x, y in top[1:]], G4) + poly(top, G1) + box(302, along(738) + 6, 338, along(738) + 13, G5, 3)
    # ---- windscreen and nose
    if north:                                                    # turned away from the camera: only a low band of it shows
        c = 196
        front = poly(polar(c, 60, 66, 180, 360, 24) + polar(c, 43, 38, 360, 180, 24), G4) + glazing(c, (46, 42), (56, 61), ((192, 222), (229, 267), (273, 311), (318, 348)))
        front += poly([p for p in hull if p[1] < 126], S3)
    else:
        c = 744
        front = poly(polar(c, 63, 80, 0, 180, 24) + polar(c, 48, 22, 180, 0, 24), G4) + glazing(c, (50, 27), (58, 71), ((10, 42), (50, 86), (94, 130), (138, 170)))
        rim = polar(c, 72, 96, 143, 37)                          # the dark nose follows the windscreen, as on the east picture
        nose = [p for p in hull if p[1] > rim[0][1]]
        nose = rim + sorted([p for p in nose if p[0] >= CX], key=lambda p: p[1]) + sorted([p for p in nose if p[0] < CX], key=lambda p: -p[1])
        front += grad(nose, ((0, S3), (.5, S3), (1, S4)))
    # ---- aft pylon: thin from this side
    ya, yb = along(80) - LIFT, along(204) - LIFT
    if north:
        cap = mirrored([(320, yb), (307, yb), (297, yb + 26), (295, ya - 12), (301, ya)])
        face = [(295, ya - 14), (345, ya - 14), (347, along(98)), (293, along(98))]
        fin = grad(face, ((0, G4), (1, G5))) + poly(cap, G1)
    else:
        cap = mirrored([(320, ya), (301, ya), (295, ya + 12), (297, yb - 26), (304, yb)])
        face = [(296, yb - 28), (344, yb - 28), (338, yb + 30), (332, along(266)), (308, along(266)), (302, yb + 30)]
        fin = veil([(286, tail), (354, tail), (341, along(266) + 6), (299, along(266) + 6)], '#000000', .2) + grad(face, ((0, G4), (1, G3))) + poly(cap, G1)
    # ---- the engines at its foot
    e = lambda x: along(x) - (12 if north else -4)
    shapes, engines = [], ''
    for s in (-1, 1):
        x = CX + s * 52
        jet, pipe = round_box(x - 23, min(e(112), e(206)), x + 23, max(e(112), e(206)), 8), [(x - 21, e(114)), (x + 21, e(114)), (x + 17, e(88)), (x - 17, e(88))]
        cone = [(x - 22, e(206)), (x + 22, e(206)), (x + 18, e(224)), (x + 8, e(240)), (x - 8, e(240)), (x - 18, e(224))]
        round_ = lambda y, rx, color: poly(ellipse(x, y, rx, rx * .5), color)
        piece = {'pipe': shade(pipe, S1, S2, S4, True) + (round_(e(88), 17, S3) + round_(e(88), 12, S4) if north else ''),
                 'jet': shade(jet, G1, G2, G4, True) + bar(x - 23, x + 23, e(140), e(146), G4),
                 'cone': shade(cone, SL, S1, S3, True) + bar(x - 23, x + 23, e(203), e(210), G5)}
        engines += ''.join(piece[k] for k in (('cone', 'jet', 'pipe') if north else ('pipe', 'jet', 'cone')))
        shapes += [jet, pipe, cone] + ([ellipse(x, e(88), 17, 8.5)] if north else [])
    # ---- stub wings to the ducts, their near edge in shade
    wings, stubs = [], ''
    for q in (REAR, FRONT):
        y = along(q)
        for s in (-1, 1):
            w = [(CX + s * 58, y - 48), (CX + s * 126, y - 34), (CX + s * 126, y + 34), (CX + s * 58, y + 48)]
            w2 = [w[3], w[2], (w[2][0], w[2][1] + 11), (w[3][0], w[3][1] + 11)]
            wings += [w, w2]
            stubs += poly(w2, G4) + grad(w, ((0, G3), (.45, G2), (1, G2)) if s > 0 else ((0, G2), (.55, G2), (1, G3)), 1, 0)
            stubs += bar(CX + s * 112 - 11, CX + s * 112 + 11, y - 26, y + 26, G4) + bar(CX + s * 112 - 8, CX + s * 112 + 8, y - 20, y + 20, S2)
    layers = [('Sponsons', pods), ('Hull', body), ('Roof', roof), ('Windscreen', front), ('Wings', stubs), ('Aft pylon', fin), ('Engines', engines)]
    if CANTEEN:
        more, under, art = canteen_top(along, north, open_)
        wings += more
        layers = layers[:3] + [('Canteen', under + art)] + layers[3:]
    return [hull, cap, face] + sponsons + shapes + wings + ([end] if end else [nose]), layers, along


for name, spin in SETS:
    for side_, north in (('_north', True), ('_south', False)):
        shapes, layers, along = upright_view(north, not spin)
        turned = -90 if north else 90                            # the blades stand as on the east picture
        fans = []
        for q, s, a in ((REAR, -1, 75), (REAR, 1, 40), (FRONT, -1, 20), (FRONT, 1, 100)):      # s: -1 the aircraft's left
            fans.append((along(q), duct(CX + s * SIDE * (1 if north else -1), along(q), a + turned, spin)))
        fans.sort(key=lambda f: f[0])
        d, n = document(name + side_, (640, 896), [
            stroked('Fuselage', shapes, OUT, HERE, *[(t, art, HERE) for t, art in layers]),
            stroked('Fans', [p for _, f in fans for p in f[0]], OUT, HERE, *[('Fan %d' % i, f[1], HERE) for i, (_, f) in enumerate(fans)])])
        export(d, n, TEX + '/Building/Misc/ROCA/' + name + side_ + '.png'); save(d, n, name + side_)
