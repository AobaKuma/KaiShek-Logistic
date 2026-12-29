"""Two sets of the crashed liaison transport, each _east, _north and _south at the size of the flying one (7 x 5 and 5 x 7 cells).

    python liaison_transport_wreck.py parts     # draws the parts anew after krita_liaison_transport.py has changed (needs Edge, no Krita)
    python liaison_transport_wreck.py           # breaks them and writes Textures/Things/Building/Misc/ROCA/TransportShuttleCrashed_{A,B}_*.png

The parts (Parts/TransportShuttle) are pictures without an outline, taken from the shapes of krita_liaison_transport.py itself.
A freshly crashed aircraft, not an ancient one: the paint keeps its colour; soot and bare torn metal take the place of rust.
  A  came down hard on its nose: nose stove in, the front right duct torn off and lying beside its stub, pylon top gone, burnt side.
  B  the tail has broken off and lies askew behind the hull; the rear left duct is gone, the front left one has tipped over.
Left and right are the aircraft's own: right is the near side on the east picture, the right on north, the left on south.
"""
import os, re, subprocess, sys, tempfile
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.expanduser('~/.claude/skills/rimworld-ruin-art/scripts'))
from ruin_kit import Part, compose
PARTS = HERE + '/Parts/TransportShuttle/'
OUT = HERE + '/../../Textures/Things/Building/Misc/ROCA/TransportShuttleCrashed_'
EDGE = 'C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe'


# ================================================================ parts
def draw_parts():
    from math import cos, pi, sin
    common = open(HERE + '/krita_common.py', encoding='utf-8').read()
    common = common[common.index('def pts(p)'):common.index('def placed(')]
    common = re.sub(r'(?s)def at\(x, y, scale.*?return t\n', '', common)
    g = {'cos': cos, 'pi': pi, 'sin': sin, 'VANILLA': 0, 'TEX': '', 'ART': ''}
    exec(common, g)
    g.update(stroked=lambda *a: None, document=lambda *a: (None, None), export=lambda *a: None, save=lambda *a: None)
    exec(open(HERE + '/krita_liaison_transport.py', encoding='utf-8').read(), g)
    FRONT, REAR, NEAR, FAR, CX, SIDE = (g[k] for k in ('FRONT', 'REAR', 'NEAR', 'FAR', 'CX', 'SIDE'))
    art = {}
    east = lambda name, svg: art.__setitem__('east_' + name, ((896, 640), svg))
    for name, x, y, turn in (('fan_fl', FRONT, FAR, 20), ('fan_rl', REAR, FAR, 75), ('fan_fr', FRONT, NEAR, 100), ('fan_rr', REAR, NEAR, 40)): east(name, g['duct'](x, y, turn, False)[1])
    east('wings_far', g['wing'](REAR, 'far')[1] + g['wing'](FRONT, 'far')[1])
    east('wings', g['wing'](REAR, 'near')[1] + g['wing'](FRONT, 'near')[1])
    east('hull', g['wheel_art'] + g['body'] + g['roof'] + g['side'] + g['pod'] + g['screen'])
    east('fin', g['fin'] + g['engine'])
    for view, north in (('north_', True), ('south_', False)):
        _, layers, along = g['upright_view'](north)
        layers = dict(layers)
        for name, keys in (('hull', ('Sponsons', 'Hull', 'Roof', 'Windscreen')), ('wings', ('Wings',)), ('fin', ('Aft pylon', 'Engines'))):
            art[view + name] = ((640, 896), ''.join(layers[k] for k in keys))
        for name, q, s, a in (('fan_rl', REAR, -1, 75), ('fan_rr', REAR, 1, 40), ('fan_fl', FRONT, -1, 20), ('fan_fr', FRONT, 1, 100)):
            art[view + name] = ((640, 896), g['duct'](CX + s * SIDE * (1 if north else -1), along(q), a + (-90 if north else 90), False)[1])
    os.makedirs(PARTS, exist_ok=True)
    with tempfile.TemporaryDirectory(ignore_cleanup_errors=True) as t:
        for name, ((w, h), svg) in art.items():
            page = t + '/p.html'
            open(page, 'w', encoding='utf-8').write('<body style="margin:0"><svg xmlns="http://www.w3.org/2000/svg" width="%d" height="%d" style="display:block">%s</svg>' % (w, h, svg))
            subprocess.run([EDGE, '--headless', '--disable-gpu', '--user-data-dir=' + t + '/edge', '--force-device-scale-factor=1', '--default-background-color=00000000',
                            '--window-size=%d,%d' % (w, h), '--screenshot=' + os.path.abspath(PARTS + name + '.png'), 'file:///' + page.replace('\\', '/')], capture_output=True, timeout=60)


# ================================================================ damage
SOOT, METAL, DARK = '#2e2c29', '#77776f', '#23231f'
def part(view, name): return Part(PARTS + view + '_' + name + '.png').age(dark=.86, lift=2, grey=.25, tint=(1.02, 1, .97))
def hole(p, region, seed): return p.hole(region, seed, inside=DARK, edge=SOOT, wide=13, lip=METAL)
def soot(p, *spots):
    for x, y, size, seed, *more in spots: p.rust(x, y, size, seed, *more, colour=SOOT)
    return p
def tidy(p, least=500):
    """Drops the crumbs a tear leaves standing: with their outline they would look like dirt."""
    solid = p.a > .02
    seen = ~solid
    for y0, x0 in zip(*solid.nonzero()):
        if seen[y0, x0]: continue
        seen[y0, x0], found, todo = True, [], [(y0, x0)]
        while todo:
            y, x = todo.pop(); found.append((y, x))
            for q in ((y - 1, x), (y + 1, x), (y, x - 1), (y, x + 1)):
                if 0 <= q[0] < solid.shape[0] and 0 <= q[1] < solid.shape[1] and not seen[q]: seen[q] = True; todo.append(q)
        if len(found) < least:
            for q in found: p.a[q] = 0
    return p
def finish(letter, view, *parts): compose([tidy(p) for p in parts], outline=6).save(OUT + letter + '_' + view + '.png')
def rect(x0, y0, x1, y1): return [(x0, y0), (x1, y0), (x1, y1), (x0, y1)]


def a_east():
    hull, fin, wings, far = (part('east', k) for k in ('hull', 'fin', 'wings', 'wings_far'))
    fl, rl, fr, rr = (part('east', 'fan_' + k) for k in ('fl', 'rl', 'fr', 'rr'))
    hull.cut([(806, 200), (896, 200), (896, 460), (770, 460), (800, 400), (782, 330), (812, 280)], 3, inside=DARK, rim=20)
    hole(hull, [(420, 330), (520, 322), (540, 384), (470, 404), (414, 380)], 5)
    soot(hull, (478, 300, 44, 6, 1.6), (560, 420, 34, 7, 2), (742, 420, 28, 8, 1), (300, 330, 22, 9))
    fin.cut(rect(60, 100, 230, 176), 11, inside=DARK, rim=12)
    soot(fin, (120, 200, 20, 12), (160, 330, 26, 13, 2))
    soot(rr, (250, 500, 26, 14), (330, 440, 16, 15))
    soot(wings, (652, 400, 20, 16))
    fr.cut(rect(560, 380, 616, 470), 17)
    soot(fr, (690, 520, 26, 18))
    tilt = lambda p: p.turn(6, 300, 440)
    finish('A', 'east', *[tilt(p) for p in (far, rl, fl, hull, fin, wings, rr)], fr.turn(32, 652, 480, dx=128, dy=36, scale=.95))


def a_north():    # nose up, right side on the right
    hull, fin, wings = (part('north', k) for k in ('hull', 'fin', 'wings'))
    fl, rl, fr, rr = (part('north', 'fan_' + k) for k in ('fl', 'rl', 'fr', 'rr'))
    hull.cut([(200, 60), (440, 60), (440, 190), (384, 168), (350, 186), (306, 160), (270, 180), (200, 170)], 23, inside=DARK, rim=20)
    hole(hull, [(330, 400), (386, 390), (392, 490), (344, 500)], 25)
    soot(hull, (372, 370, 36, 26, .8), (360, 540, 28, 27, 1), (300, 230, 24, 28), (285, 640, 22, 29))
    fin.cut(rect(220, 480, 420, 606), 31, inside=DARK, rim=12)
    soot(fin, (320, 680, 16, 31), (372, 740, 20, 32))
    soot(rr, (540, 640, 24, 33)); soot(wings, (430, 262, 18, 34))
    fr.cut(rect(560, 180, 640, 250), 35)
    soot(fr, (470, 300, 24, 36))
    tilt = lambda p: p.turn(-4, 320, 620)
    finish('A', 'north', *[tilt(p) for p in (hull, wings, fin, fl, rl, rr)], fr.turn(30, 505, 264, dx=34, dy=-88, scale=.95))


def a_south():    # nose down, right side on the left
    hull, fin, wings = (part('south', k) for k in ('hull', 'fin', 'wings'))
    fl, rl, fr, rr = (part('south', 'fan_' + k) for k in ('fl', 'rl', 'fr', 'rr'))
    hull.cut([(200, 900), (440, 900), (440, 800), (372, 822), (340, 800), (296, 826), (262, 790), (200, 800)], 43, inside=DARK, rim=20)
    hole(hull, [(250, 440), (302, 430), (306, 530), (254, 540)], 45)
    soot(hull, (270, 410, 34, 46, .8), (268, 580, 30, 47, 1), (350, 740, 26, 48), (360, 380, 20, 49))
    fin.cut(rect(220, -40, 420, 96), 50, inside=DARK, rim=12)
    soot(fin, (320, 190, 18, 51), (270, 180, 20, 52))
    soot(rr, (140, 350, 24, 53)); soot(wings, (210, 650, 18, 54))
    fr.cut(rect(0, 620, 84, 720), 55)
    soot(fr, (160, 700, 24, 56))
    tilt = lambda p: p.turn(-4, 320, 400)
    finish('A', 'south', *[tilt(p) for p in (hull, wings, fin, rl, rr, fl)], fr.turn(-26, 135, 648, dx=-26, dy=96, scale=.95))


def b_east():
    hull, fin, wings, far = (part('east', k) for k in ('hull', 'fin', 'wings', 'wings_far'))
    fl, fr, rr = (part('east', 'fan_' + k) for k in ('fl', 'fr', 'rr'))
    tail = hull.copy()
    hull.cut([(0, 100), (262, 100), (236, 300), (268, 380), (240, 560), (0, 560)], 61, inside=DARK, rim=26)
    tail.cut([(214, 100), (896, 100), (896, 560), (186, 560), (206, 380), (180, 300)], 62, inside=DARK, rim=20)
    soot(hull, (300, 250, 40, 63, 1.3), (330, 350, 40, 64, 1.4), (300, 440, 24, 65, 2), (600, 300, 22, 66)); soot(tail, (190, 300, 34, 67), (130, 380, 20, 68))
    hole(hull, [(620, 370), (690, 362), (700, 420), (640, 432)], 69)
    fin.cut([(216, 280), (260, 280), (260, 360), (210, 360)], 70)
    soot(fin, (190, 250, 30, 71, 1), (112, 160, 18, 72)); soot(far, (292, 220, 26, 73)); soot(rr, (240, 470, 26, 74), (320, 520, 20, 75)); soot(wings, (300, 380, 24, 76))
    fl.cut([(660, 20), (760, 20), (760, 90), (690, 84)], 77)
    move = lambda p: p.turn(-2, 560, 400, dx=22, dy=-14)
    drop = lambda p: p.turn(-17, 150, 330, dx=-16, dy=92)
    finish('B', 'east', move(far), fl.turn(48, 652, 130, dx=40, dy=8), move(hull), move(wings), drop(tail), drop(fin), move(rr), move(fr))


def b_north():    # left side on the left
    hull, fin, wings = (part('north', k) for k in ('hull', 'fin', 'wings'))
    fl, fr, rr = (part('north', 'fan_' + k) for k in ('fl', 'fr', 'rr'))
    tail = hull.copy()
    hull.cut([(150, 660), (270, 646), (330, 664), (400, 640), (500, 652), (500, 896), (150, 896)], 81, inside=DARK, rim=22)
    tail.cut([(150, 0), (500, 0), (500, 690), (400, 700), (320, 684), (150, 704)], 82, inside=DARK, rim=20)
    soot(hull, (280, 620, 40, 83, 1.4), (370, 600, 34, 84, 1), (300, 480, 24, 85), (360, 260, 20, 86)); soot(tail, (300, 716, 30, 87, 2))
    hole(hull, [(330, 330), (380, 322), (388, 390), (340, 398)], 89)
    fin.cut(rect(220, 480, 420, 578), 90, inside=DARK, rim=12)
    soot(fin, (264, 700, 20, 91)); soot(wings, (225, 584, 22, 92)); soot(rr, (470, 560, 24, 93), (530, 630, 20, 94))
    fl.cut([(40, 170), (110, 170), (100, 226), (40, 250)], 97)
    move = lambda p: p.turn(2, 320, 420, dx=6, dy=-62)
    drop = lambda p: p.turn(20, 320, 750, dx=-44, dy=42)
    finish('B', 'north', fl.turn(-50, 135, 264, dx=-22, dy=-96), move(hull), move(wings), drop(tail), drop(fin), move(fr), move(rr))


def b_south():    # left side on the right
    hull, fin, wings = (part('south', k) for k in ('hull', 'fin', 'wings'))
    fl, fr, rr = (part('south', 'fan_' + k) for k in ('fl', 'fr', 'rr'))
    tail = hull.copy()
    hull.cut([(150, 0), (500, 0), (500, 268), (400, 284), (330, 262), (250, 282), (150, 270)], 101, inside=DARK, rim=26)
    tail.cut([(150, 206), (260, 216), (320, 200), (500, 214), (500, 896), (150, 896)], 102, inside=DARK, rim=18)
    soot(hull, (290, 310, 40, 103, 1.4), (366, 340, 34, 104, 1), (300, 480, 24, 105), (360, 700, 20, 106)); soot(tail, (340, 180, 28, 107, 2))
    hole(hull, [(260, 560), (308, 552), (316, 624), (268, 632)], 109)
    fin.cut([(230, 214), (330, 200), (410, 216), (410, 400), (230, 400)], 110, inside=DARK, rim=12)
    soot(fin, (376, 170, 20, 111), (320, 80, 16, 118)); soot(wings, (414, 322, 22, 112)); soot(rr, (110, 330, 24, 113), (170, 390, 20, 114))
    fl.cut([(520, 610), (620, 600), (620, 660), (560, 650)], 117)
    move = lambda p: p.turn(2, 320, 560, dx=-6, dy=6)
    drop = lambda p: p.turn(24, 320, 160, dx=70, dy=20)
    finish('B', 'south', drop(tail), drop(fin), move(hull), move(wings), move(rr), move(fr), fl.turn(46, 505, 648, dx=18, dy=86))


if __name__ == '__main__':
    if 'parts' in sys.argv: draw_parts()
    else:
        from concurrent.futures import ProcessPoolExecutor
        with ProcessPoolExecutor(3) as pool:
            for job in [pool.submit(f) for f in (a_east, a_north, a_south, b_east, b_north, b_south)]: job.result()
