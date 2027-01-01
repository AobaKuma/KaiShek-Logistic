"""Steam Workshop art, exec'd inside Krita with these globals set first:
ART: <mod>/Source/Art.  SPR: the folder workshop_sprites.py wrote, with the pictures taken in the game (shot_*.png, see ../Stage/README.md) in it.  PAGES: names of the pages to draw, e.g. ['04_fire'].

Draws each page as a document of editable layers (pictures, shadows, vector text). Files are written by flush(), in a second Krita run.
In the font RimWordFont a capital O is the star badge: one per headline, every other o is small.
On the Workshop page a picture is shown about 640 px wide, so text smaller than 34 px here cannot be read there.
"""
import os
from math import cos, pi, sin
from krita import Krita, InfoObject
from PyQt5.QtCore import QPointF, Qt
from PyQt5.QtGui import QColor, QFont, QFontMetrics, QImage, QLinearGradient, QPainter, QRadialGradient

app = Krita.instance()
W, H = 1680, 945
WHITE, AMBER, RED, INK, EDGE = '#e6e9f2', '#e3a93a', '#d0503f', '#14181f', '#8b95a1'
if 'DOCS' not in globals(): DOCS = {}


# ---------------------------------------------------------------- layers
def document(name):
    d = app.createDocument(W, H, name, 'RGBA', 'U8', '', 72.0)
    d.setBatchmode(True)
    for c in d.rootNode().childNodes(): c.remove()
    DOCS[name] = d
    return d


def paint(d, name, draw, blur=0, mode=None, opacity=255):
    """A paint layer: draw(painter) on a transparent canvas, then Krita's blur filter."""
    i = QImage(W, H, QImage.Format_ARGB32_Premultiplied); i.fill(Qt.transparent)
    p = QPainter(i); p.setRenderHints(QPainter.Antialiasing | QPainter.SmoothPixmapTransform)
    draw(p); p.end()
    i = i.convertToFormat(QImage.Format_ARGB32)
    bits = i.constBits(); bits.setsize(i.byteCount())
    n = d.createNode(name, 'paintlayer')
    d.rootNode().addChildNode(n, None)
    n.setPixelData(bytes(bits), 0, 0, W, H)
    if blur:
        f = app.filter('gaussian blur'); c = f.configuration()
        c.setProperty('horizRadius', blur); c.setProperty('vertRadius', blur); c.setProperty('lockAspect', True)
        f.setConfiguration(c); f.apply(n, 0, 0, W, H)
    if mode: n.setBlendingMode(mode)
    n.setOpacity(opacity)
    return n


CACHE = {}
def pic(f):
    if f not in CACHE: CACHE[f] = QImage(SPR + '/' + f + '.png').convertToFormat(QImage.Format_ARGB32_Premultiplied)
    return CACHE[f]


def one(p, f, x, y, h, rot=0, flip=False, dim=0, ink=None, alpha=1):
    """Picture f, h px high, centred on (x, y). dim: how far it sinks into the dark. ink: fill the silhouette with this colour."""
    i = pic(f)
    i = i.scaledToHeight(max(1, round(h)), Qt.SmoothTransformation).convertToFormat(QImage.Format_ARGB32_Premultiplied)
    if flip: i = i.mirrored(True, False)
    if dim or ink:
        i = i.copy(); q = QPainter(i); q.setCompositionMode(QPainter.CompositionMode_SourceAtop)
        c = QColor(ink or '#10141b'); c.setAlphaF(1 if ink else dim); q.fillRect(i.rect(), c); q.end()
    p.save(); p.setOpacity(alpha); p.translate(x, y); p.rotate(rot); p.drawImage(QPointF(-i.width() / 2, -i.height() / 2), i); p.restore()


def pics(d, name, items, shadow=(10, 16, 9, 150)):
    """items: (file, x, y, height, {rot, flip, dim, alpha}); a soft shadow of them all goes on a layer of its own below."""
    items = [t if len(t) > 4 else t + ({},) for t in items]
    if shadow:
        dx, dy, blur, a = shadow
        def dark(p):
            for f, x, y, h, kw in items: one(p, f, x + dx, y + dy, h, ink='#000000', **{k: v for k, v in kw.items() if k in ('rot', 'flip')})
        paint(d, name + ' shadow', dark, blur, opacity=a)
    def draw(p):
        for f, x, y, h, kw in items: one(p, f, x, y, h, **kw)
    return paint(d, name, draw)


def backdrop(d, f, tile=0):
    def draw(p):
        if tile:
            i = pic(f).scaledToHeight(tile, Qt.SmoothTransformation)
            for x in range(0, W, tile):
                for y in range(0, H, tile): p.drawImage(x, y, i)
        else: p.drawImage(0, 0, pic(f).scaled(W, H))
    return paint(d, 'game' if f.startswith('shot_') else 'ground', draw)


def glow(d, name, spots, mode='add'):
    """spots: (x, y, radius, colour, strength 0-1)"""
    def draw(p):
        p.setPen(Qt.NoPen)
        for x, y, r, c, a in spots:
            g = QRadialGradient(QPointF(x, y), r); q = QColor(c); q.setAlphaF(a); g.setColorAt(0, q); q.setAlphaF(a * .35); g.setColorAt(.45, q); q.setAlphaF(0); g.setColorAt(1, q)
            p.setBrush(g); p.drawEllipse(QPointF(x, y), r, r)
    return paint(d, name, draw, mode=mode)


def svg(d, name, body, mode=None, opacity=255):
    n = d.createVectorLayer(name)
    d.rootNode().addChildNode(n, None)
    n.addShapesFromSvg('<svg xmlns="http://www.w3.org/2000/svg" width="%d" height="%d" viewBox="0 0 %d %d">%s</svg>' % (W, H, W, H, body))
    if mode: n.setBlendingMode(mode)
    n.setOpacity(opacity)
    return n


# ---------------------------------------------------------------- vector pieces
def esc(s): return s.replace('&', '&amp;').replace('<', '&lt;')
def en(x, y, size, s, fill=WHITE, anchor='start'): return '<text x="%g" y="%g" font-family="RimWordFont" font-size="%g" fill="%s" text-anchor="%s">%s</text>' % (x, y, size, fill, anchor, esc(s))
def zh(x, y, size, s, fill=WHITE, anchor='start', weight=700): return '<text x="%g" y="%g" font-family="Noto Sans TC" font-weight="%d" font-size="%g" fill="%s" text-anchor="%s">%s</text>' % (x, y, weight, size, fill, anchor, esc(s))
def words(x, y, gap, size, s, *a):
    """One or more lines (split at the newline), their middle where the baseline y of a single line would be."""
    rows = s.split('\n')
    return ''.join(zh(x, y + (k - (len(rows) - 1) / 2) * gap, size, t, *a) for k, t in enumerate(rows))
def poly(points, fill, more=''): return '<polygon points="%s" fill="%s" %s/>' % (' '.join('%g,%g' % q for q in points), fill, more)
def rect(x, y, w, h, fill, more=''): return '<rect x="%g" y="%g" width="%g" height="%g" fill="%s" %s/>' % (x, y, w, h, fill, more)
def line(points, color, width, more=''): return '<polyline points="%s" fill="none" stroke="%s" stroke-width="%g" stroke-linejoin="round" %s/>' % (' '.join('%g,%g' % q for q in points), color, width, more)
GRAD = [0]
def fade(x, y, w, h, stops, across=False):
    """A rectangle with a gradient: stops of (position, colour, opacity), downwards or across."""
    GRAD[0] += 1
    s = ''.join('<stop offset="%g" stop-color="%s" stop-opacity="%g"/>' % t for t in stops)
    return '<defs><linearGradient id="f%d" x1="0" y1="0" x2="%d" y2="%d">%s</linearGradient></defs>' % (GRAD[0], across, not across, s) + rect(x, y, w, h, 'url(#f%d)' % GRAD[0])


def headline(d, title, text, size=104, y=128, x=70, height=330, accent=AMBER, until=None):
    """The dark band at the top, the headline in the font of the mod, and one line in plain type below it."""
    band = ((0, .93), (.62, .72), (1, 0))
    if until:           # the band ends there and leaves the picture to its right clear
        def draw(p):
            down, across = QLinearGradient(0, 0, 0, height), QLinearGradient(until - 220, 0, until, 0)
            for at, a in band: c = QColor('#0d1016'); c.setAlphaF(a); down.setColorAt(at, c)
            across.setColorAt(0, QColor(0, 0, 0, 255)); across.setColorAt(1, QColor(0, 0, 0, 0))
            p.fillRect(0, 0, W, height, down); p.setCompositionMode(QPainter.CompositionMode_DestinationIn); p.fillRect(0, 0, W, height, across)
        paint(d, 'title band', draw)
    else: svg(d, 'title band', fade(0, 0, W, height, [(at, '#0d1016', a) for at, a in band]))
    f = QFont('RimWordFont'); f.setPixelSize(size)
    size = min(size, size * (W - 2 * x) / QFontMetrics(f).horizontalAdvance(title))       # a long headline gets smaller, never cut
    body = en(x, y, size, title)
    for k, s in enumerate(text if isinstance(text, list) else [text]): body += zh(x + 2, y + 74 + k * 60, 46, s, accent)
    svg(d, 'title', body)


def frame(d, notch=1240):
    """The line with a notch along the bottom, from the first preview picture of the mod."""
    svg(d, 'frame', rect(0, 890, W, H - 890, '#0d1016') + poly([(0, 893), (notch, 893), (notch + 16, 877), (W, 877), (W, 899), (0, 899)], WHITE))


def tag(x, y, s, size=38, fill=INK, ink=WHITE, pad=20, width=None, anchor='start'):
    """A dark label plate, its text baseline at y."""
    w = width or sum(size * (1 if ord(c) > 255 else .53) for c in s) + 2 * pad
    x0 = x if anchor == 'start' else x - w / 2 if anchor == 'middle' else x - w
    return rect(x0, y - size - 2, w, size + 20, fill, 'fill-opacity="0.88"') + zh(x0 + w / 2, y, size, s, ink, 'middle')


# ---------------------------------------------------------------- pages
def silhouette(f, x, y, h, colour, more=(), flip=False):
    """A whole-page picture of sprite f in one colour; more: (dx, dy) cuts the same shape, moved, out of it, which leaves the edge facing the other way."""
    i = QImage(W, H, QImage.Format_ARGB32_Premultiplied); i.fill(Qt.transparent)
    p = QPainter(i); p.setRenderHints(QPainter.Antialiasing | QPainter.SmoothPixmapTransform)
    one(p, f, x, y, h, flip=flip, ink=colour)
    if more: p.setCompositionMode(QPainter.CompositionMode_DestinationOut); one(p, f, x + more[0], y + more[1], h, flip=flip)
    p.end()
    return i


def figure(d, name, f, x, y, h, dark=.5, cold='#101722', edge=7, rim='#ffa463', strength=1, flip=False, halo=.75):
    """A sprite standing against the light: dark air behind it, its lower part sunk into the shadow, and a lit edge up and to the right."""
    if halo: paint(d, name + ' air', lambda p: p.drawImage(0, 0, silhouette(f, x, y, h * 1.02, '#0a0e15', flip=flip)), 20, opacity=round(255 * halo))
    def draw(p):
        i = QImage(W, H, QImage.Format_ARGB32_Premultiplied); i.fill(Qt.transparent)
        q = QPainter(i); q.setRenderHints(QPainter.Antialiasing | QPainter.SmoothPixmapTransform)
        one(q, f, x, y, h, flip=flip)
        q.setCompositionMode(QPainter.CompositionMode_SourceAtop)
        g = QLinearGradient(0, y - h / 2, 0, y + h / 2)
        for at, a in ((0, dark * .35), (.45, dark * .6), (1, min(1, dark * 1.5))): c = QColor(cold); c.setAlphaF(a); g.setColorAt(at, c)
        q.fillRect(0, 0, W, H, g); q.end()
        p.drawImage(0, 0, i)
    paint(d, name, draw)
    paint(d, name + ' rim', lambda p: p.drawImage(0, 0, silhouette(f, x, y, h, rim, (-edge, edge * .8), flip)), 2, mode='add', opacity=round(255 * strength))


def ridge(seed, base, height, step, colour):
    """A jagged horizon."""
    wave = lambda k: sin(seed * 12.9898 + k * 78.233) * 43758.5453 % 1
    points = [(k * step, base - height * (.25 + .75 * wave(k)) * (1 if k % 2 else .55)) for k in range(W // step + 2)]
    return poly([(0, H)] + points + [(W + step, H)], colour)


def p00_cover(d):
    wave = lambda a, b: sin(a * 12.9898 + b * 78.233) * 43758.5453 % 1
    def sky(p):
        g = QLinearGradient(0, 0, 0, 720)
        for at, c in ((0, '#121924'), (.3, '#27303f'), (.55, '#54454a'), (.78, '#a4522c'), (1, '#e58a3a')): g.setColorAt(at, QColor(c))
        p.fillRect(0, 0, W, H, g)
    paint(d, 'sky', sky)
    glow(d, 'fire behind the enemy', [(1290, 480, 1000, '#e8481c', .85), (1290, 330, 640, '#ff7a3c', .8)])
    clouds = [(wave(k, 1) * 1800 - 60, 90 + wave(k, 2) * 430, 260 + wave(k, 3) * 330) for k in range(26)]
    pics(d, 'smoke in the sky', [('v_Smoke', x, y, h, dict(rot=360 * wave(k, 4), dim=.75, alpha=.5)) for k, (x, y, h) in enumerate(clouds)], None).setOpacity(95)
    # the mothership leaves
    paint(d, 'engine trail', lambda p: (p.setPen(Qt.NoPen), p.setBrush(QColor('#9fc4ff')), p.drawPolygon(QPointF(740, 158), QPointF(744, 170), QPointF(395, 318))), 5, mode='add', opacity=170)
    svg(d, 'mothership', '<g transform="translate(790 138) rotate(-23)">' + poly([(-62, -12), (-40, -20), (26, -18), (78, -4), (84, 2), (60, 10), (-36, 16), (-62, 8)], '#0c1119') + rect(-30, -32, 34, 14, '#0c1119') + rect(-14, 12, 46, 11, '#0c1119') + '</g>')
    glow(d, 'engines', [(737, 162, 46, '#bcd6ff', 1), (737, 162, 15, '#ffffff', 1)])
    svg(d, 'far ridge', ridge(3, 620, 120, 92, '#7a4530'))
    for n, x0, lean in (('left', 300, 9), ('right', 640, 6)):        # two burning places on the horizon
        glow(d, n + ' fire', [(x0, 560, 135, '#ff6a24', .9), (x0, 566, 42, '#ffd9a0', .9)])
        pics(d, n + ' smoke column', [('v_Smoke', x0 + lean * j + 14 * wave(j, 21), 545 - 27 * j, 62 + 13 * j, dict(rot=360 * wave(j, 22), dim=.9, alpha=.85 - .07 * j)) for j in range(10)], None)
    svg(d, 'near ridge', ridge(8, 655, 80, 46, '#2c2126'))
    # the enemy
    glow(d, 'haze', [(1000, 640, 380, '#e07a35', .5), (1480, 640, 380, '#e07a35', .5)])
    # (its turret is seen from above and has no face: the red light round it, not a pair of eyes, says whose it is)
    march = [('m_walker', 520, 545, 80), ('m_mgwalker', 596, 565, 42), ('m_walker', 748, 545, 80)]
    pics(d, 'column on the horizon', [(f, x, y, h, dict(dim=.9)) for f, x, y, h in march], None)
    figure(d, 'assault walker', 'm_type59', 1250, 300, 590, .8, '#1a1216', 7, '#ff5436', 1, flip=True, halo=.35)
    pics(d, 'ground smoke', [('v_Smoke', 700 + 130 * j, 700 + 60 * wave(j, 6), 330, dict(rot=360 * wave(j, 7), dim=.72, alpha=.6)) for j in range(9)], None)
    svg(d, 'sparks', ''.join('<circle cx="%g" cy="%g" r="%g" fill="%s" fill-opacity="%g"/>' % (560 + 1120 * wave(j, 11), 120 + 640 * wave(j, 12), 1.5 + 3 * wave(j, 13), '#ffc477' if j % 3 else '#ff7a3a', .5 + .5 * wave(j, 14)) for j in range(70)))
    # ours
    for n, f, x, y, h, a in (('avenger', 'a_full', 1452, 585, 450, .35), ('missile gunner', 's_javelin', 1566, 715, 385, .3), ('machine gunner', 's_mg', 985, 712, 400, .35), ('special forces', 's_sf', 1345, 715, 395, .15), ('rifleman', 's_rifle', 1160, 690, 470, .15)): figure(d, n, f, x, y, h, a, edge=5)
    paint(d, 'dark behind the logo', lambda p: p.fillRect(-200, 625, 1010, 500, QColor('#0b0f16')), 80, opacity=235)
    frame(d)
    svg(d, 'logo shadow', en(69, 769, 236, 'ROCA', '#05070a') + en(70, 855, 36.5, 'Relics of Combined Armageddon', '#05070a'))
    svg(d, 'logo', en(58, 758, 236, 'ROCA') + en(64, 849, 36.5, 'Relics of Combined Armageddon'))
    svg(d, 'version', poly([(0, 0), (330, 0), (0, 330)], WHITE) + poly([(330, 0), (352, 0), (0, 352), (0, 330)], EDGE) + '<g transform="translate(118 118) rotate(-45)">' + en(0, 42, 128, '1.7', INK, 'middle') + '</g>')


def p01_stranded(d):
    backdrop(d, 'shot_01_stranded')
    glow(d, 'camp fire', [(675, 750, 330, '#ff9a3c', .38)])
    headline(d, 'Left behind. Still On duty.', 'The mothership left five soldiers, a dog and a lawnmower.', height=290)
    svg(d, 'note', tag(W - 60, 782, 'Starting scenario', 36, width=400, anchor='end') + tag(W - 60, 842, 'Brothers in distress', 36, ink=AMBER, width=400, anchor='end'))
    frame(d)


def p02_front(d):
    backdrop(d, 'shot_02_front')
    glow(d, 'danger side', [(1450, 480, 850, '#b02a16', .6)], 'overlay')
    headline(d, 'Hold the frOnt line.', 'Command is losing ground. Push the enemy back.')
    x0, w, bar = 70, 1540, ''
    for a, b, c, s in ((0, 150, '#8e2f25', 'Critical'), (150, 400, '#a8692c', 'Disadvantage'), (400, 750, '#6d7350', 'Stalemate'), (750, 1000, '#4d7a8c', 'Advantage')):
        bar += rect(x0 + a * w / 1000, 800, (b - a) * w / 1000 - 6, 58, c) + zh(x0 + (a + b) / 2 * w / 1000, 843, 40, s, WHITE, 'middle')
    svg(d, 'front bar', rect(x0 - 12, 788, w + 18, 82, '#0d1016', 'fill-opacity="0.92"') + bar + poly([(800, 796), (776, 756), (824, 756)], WHITE) + rect(796, 790, 8, 74, WHITE))
    frame(d)


def p03_ranks(d):
    backdrop(d, 'shot_03_ranks')
    headline(d, 'From private tO general.', 'Start at the bottom and rise through nineteen ranks.', height=300)
    svg(d, 'rank band', rect(0, 690, W, 200, '#0d1016', 'fill-opacity="0.92"'))
    ranks = [('pvt', 'Private'), ('cpl', 'Corporal'), ('sfc', 'Sergeant\nfirst class'), ('lt', 'Second\nlieutenant'), ('maj', 'Major'), ('gen', 'General\nfirst class')]
    pics(d, 'insignia', [('r_' + f, 190 + k * 260, 744, 96) for k, (f, s) in enumerate(ranks)], None)
    svg(d, 'rank names', ''.join(words(190 + k * 260, 845, 36, 34, s, WHITE, 'middle') for k, (f, s) in enumerate(ranks)) + ''.join(poly([(306 + k * 260, 726), (334 + k * 260, 744), (306 + k * 260, 762)], AMBER) for k in range(5)))
    frame(d)


def blast(d, name, spots):
    """Explosions of the game: smoke, its blast picture at many angles and sizes, one flame, around each of (x, y, radius)."""
    wave = lambda a, b: sin(a * 12.9898 + b * 78.233) * 43758.5453 % 1       # a fixed "random" number from 0 to 1
    glow(d, name + ' light', [(x, y, r * 2.4, '#e0641c', .8) for x, y, r in spots])
    pics(d, name + ' smoke', [('v_Smoke', x + r * 1.1 * cos(k * 1.05 + j), y - r * .4 + r * .9 * sin(k * 1.05 + j), r * (1.6 + wave(j, k))) for j, (x, y, r) in enumerate(spots) for k in range(6)], None)
    parts = [(x, y, r, j, k) for j, (x, y, r) in enumerate(spots) for k in range(7)]
    pics(d, name, [('v_BlastFlame', x + r * .75 * cos(k * 2.4 + j), y + r * .6 * sin(k * 2.4 + j), r * (.45 + .55 * wave(k, j)), dict(rot=360 * wave(j, k + 9), alpha=.95)) for x, y, r, j, k in parts] + [('v_BlastFlame', x, y, r * 1.3, dict(rot=33 * j)) for j, (x, y, r) in enumerate(spots)], None)
    glow(d, name + ' heat', [(x, y, r * 1.25, '#ff9a3c', .7) for x, y, r in spots])


def p04_fire(d):
    backdrop(d, 'shot_04_fire')
    blast(d, 'hits', [(1290, 800, 105), (1590, 480, 120), (985, 345, 62)])
    shells = [(800, 250), (1020, 330), (1290, 260), (1480, 330)]
    svg(d, 'shell trails', ''.join(poly([(x - 300, y - 196), (x + 9, y - 11), (x - 9, y + 11)], '#fff0cf', 'fill-opacity="0.55"') for x, y in shells))
    svg(d, 'shells', ''.join('<g transform="translate(%d %d) rotate(33)">' % s + poly([(-44, -17), (8, -17), (34, -9), (50, 0), (34, 9), (8, 17), (-44, 17)], '#05070a') + poly([(-38, -11), (8, -11), (30, -5), (40, 0), (30, 5), (8, 11), (-38, 11)], '#6a7048') + rect(-24, -11, 9, 22, '#d9a62e') + '</g>' for s in shells))
    headline(d, 'Call fOr fire.', 'One radio brings artillery, missiles and airborne troops.')
    frame(d)


def p05_units(d):
    backdrop(d, 'shot_05_units')
    headline(d, 'Build yOur brigade.', 'The units you form decide the gear you can request.', height=300)
    units = [('Infantry', 'Infantry'), ('Recon', 'Recon'), ('Weapons', 'Weapons'), ('Mortar', 'Mortar'), ('AntiArmor', 'Anti-armor'), ('AirDefense', 'Air defense'), ('SpecialForces', 'Special forces'), ('MilitaryPolice', 'Military police')]
    at = [(256 + k % 4 * 389, 514 + k // 4 * 304) for k in range(8)]
    svg(d, 'plates', ''.join(rect(x - 186, y, 372, 62, '#0d1016', 'fill-opacity="0.92"') + rect(x - 186, y, 8, 62, AMBER) + zh(x + 52, y + 43, 34, s, WHITE, 'middle') for (x, y), (f, s) in zip(at, units)))
    pics(d, 'symbols', [('u_' + f, x - 130, y + 31, 50) for (x, y), (f, s) in zip(at, units)], None)
    frame(d)


def p06_armory(d):
    backdrop(d, 'shot_06_armory')
    headline(d, 'Bayonet tO Javelin.', 'Service and prototype weapons. Supports Combat Extended.', height=310)
    frame(d)


def p07_enemy(d):
    backdrop(d, 'shot_07_enemy')
    glow(d, 'red light', [(1000, 480, 1100, '#8e1f14', .28), (300, 800, 600, '#6a1710', .2)])
    headline(d, 'NoRIMCo is cOming.', 'The unmanned army does not eat, sleep or negotiate.', accent='#f0705c', height=300)
    svg(d, 'names', ''.join(tag(x, y, s, 34, anchor='middle', pad=14) for x, y, s in ((600, 742, 'Assault walker'), (1465, 636, 'Armored walker'), (1060, 556, 'Field command vehicle'), (1050, 842, 'Machine gun carrier'), (1460, 842, 'Machine gun walker'), (222, 612, 'Synthroid'), (230, 842, 'Light dogge'))))
    frame(d, 400)


def p08_bosses(d):
    backdrop(d, 'shot_08_station')
    headline(d, 'Bait. Break. DecOde.', 'Lure out their leaders with a decoy and take the intel.', size=92, until=1400)
    cols = [(330, 'I', 'Field command vehicle', 'Order of\nbattle', 'i_Intel_OrderOfBattle', ['i_Gun_T91', 'i_Gun_Kestrel'], (60, 50)),
            (840, 'II', 'Armored walker', 'Fire control\nmodule', 'i_Intel_FireControl', ['i_Javelin_Launcher', 'i_Gun_XT68'], (80, 112)),
            (1350, 'III', 'Assault walker', 'Cipher key', 'i_Intel_CipherKey', [], ())]
    body = ''
    for x, n, boss, intel, *r in cols:
        body += rect(x - 240, 268, 480, 590, '#1d232d', 'fill-opacity="0.95"') + rect(x - 240, 268, 480, 590, 'none', 'stroke="%s" stroke-width="4"' % EDGE)
        body += words(x - 70, 642, 44, 40, intel, AMBER)
    svg(d, 'cards', body)
    def shots(p):
        for k, c in enumerate(cols): p.drawImage(c[0] - 238, 270, pic('shot_08_boss%d' % (k + 1)).scaled(476, 268, Qt.IgnoreAspectRatio, Qt.SmoothTransformation))
    paint(d, 'bosses', shots)
    svg(d, 'names', ''.join(rect(c[0] - 238, 486, 476, 54, '#0d1016', 'fill-opacity="0.8"') + poly([(c[0] - 238, 270), (c[0] - 132, 270), (c[0] - 238, 376)], RED) + en(c[0] - 232, 312, 36, c[1], WHITE) + poly([(c[0] - 34, 538), (c[0] + 34, 538), (c[0], 572)], RED) + zh(c[0], 527, 36, c[2], WHITE, 'middle') for c in cols) + ''.join(rect(c[0] - 210, 694, 420, 4, EDGE, 'fill-opacity="0.6"') for c in cols) + zh(1350, 768, 42, 'Decapitation strike', WHITE, 'middle') + zh(1350, 820, 34, 'Storm the command node', EDGE, 'middle'))
    pics(d, 'intel', [(c[4], c[0] - 148, 628, 100) for c in cols], (4, 7, 5, 170))
    pics(d, 'unlocks', [(f, c[0] - 105 + 215 * k, 778, h) for c in cols for k, (f, h) in enumerate(zip(c[5], c[6]))], (4, 7, 5, 170))
    svg(d, 'next', ''.join(poly([(x - 9, 520), (x + 23, 560), (x - 9, 600)], AMBER) for x in (578, 1088)))
    frame(d)


def p09_logistics(d):
    backdrop(d, 'shot_09_logistics')
    headline(d, 'LOgistics wins wars.', 'Guard the cargo, then load it on the transport intact.', height=290)
    frame(d)


def p10_avenger(d):
    backdrop(d, 'shot_10_avenger')
    parts = [(270, 440, 'Autocannon', 'Autocannon', 70, 620, 400), (270, 680, 'LoaderArm', 'Loading\narms', 100, 690, 455), (1410, 365, 'RocketPod', 'Rocket\npod', 130, 1050, 390), (1410, 565, 'AirDefense', 'Air\ndefense', 108, 1050, 390), (1410, 765, 'Javelin', 'Javelin\nlauncher', 130, 1050, 390)]
    svg(d, 'leaders', ''.join(line([(x + (200 if x < 840 else -200), y), (tx, ty)], EDGE, 5) for x, y, f, s, h, tx, ty in parts) + ''.join(rect(x - 200, y - 88, 400, 176, '#1d232d', 'fill-opacity="0.93"') + rect(x - 200, y - 88, 400, 176, 'none', 'stroke="%s" stroke-width="4"' % EDGE) for x, y, *r in parts))
    pics(d, 'modules', [('a_icon_' + f, x - 112, y, h) for x, y, f, s, h, tx, ty in parts], (4, 7, 5, 170))
    svg(d, 'module names', ''.join(words(x + 80, y + 12, 42, 34, s, WHITE, 'middle') for x, y, f, s, *r in parts))
    headline(d, 'Avenger, move Out.', 'Choose the weapons it carries. Requires Exosuit Framework.', height=300)
    frame(d)


def p11_compat(d):
    backdrop(d, 'shot_11_compat')
    headline(d, 'Fits yOur load order.', 'In English, Traditional Chinese and Simplified Chinese.')
    rows = [('Required', 'Fortified Features Framework', 'Heavy weapons, outposts and raid waves', RED), ('Optional', 'Combat Extended', 'Its own stats and ammunition', '#5f6f56'), ('Optional', 'Exosuit Framework', 'The Avenger walker', '#5f6f56'), ('Optional', 'Ideology', 'Morning muster ritual', '#5f6f56'), ('Optional', 'Anomaly', 'A great bronze falls from the sky', '#5f6f56')]
    body = ''
    for k, (need, name, what, c) in enumerate(rows):
        y = 262 + k * 122
        body += rect(70, y, 1130, 106, '#1d232d', 'fill-opacity="0.94"') + rect(70, y, 190, 106, c) + zh(165, y + 66, 36, need, WHITE, 'middle') + en(288, y + 50, 40, name) + zh(288, y + 92, 34, what, '#b7bfcb')
    svg(d, 'list', body)
    frame(d)


def flush(names=None):
    """Second run: writes the .kra and the .png of every page that was drawn."""
    info = InfoObject()
    for k, v in dict(alpha=False, compression=9, forceSRGB=True, saveSRGBProfile=False, indexed=False).items(): info.setProperty(k, v)
    os.makedirs(ART + '/Workshop', exist_ok=True)
    for n in names or list(DOCS):
        if n == '00_cover': continue        # retouched by hand: Krita/Workshop_00_cover.kra is the original, export the picture from there
        d = DOCS[n]; d.waitForDone()
        d.saveAs(ART + '/Krita/Workshop_' + n + '.kra')
        d.exportImage(ART + '/Workshop/' + n + '.png', info)


for n in PAGES:
    d = document(n)
    globals()['p' + n](d)
    d.refreshProjection()
