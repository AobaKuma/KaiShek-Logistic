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
    """The dark band at the top, the headline in the font of the mod, and one line of Chinese below it."""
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
    w = width or sum(size * (1 if ord(c) > 255 else .58) for c in s) + 2 * pad
    x0 = x if anchor == 'start' else x - w / 2 if anchor == 'middle' else x - w
    return rect(x0, y - size - 2, w, size + 20, fill, 'fill-opacity="0.88"') + zh(x0 + w / 2, y, size, s, ink, 'middle')


# ---------------------------------------------------------------- pages
def p00_cover(d):
    backdrop(d, 'shot_00_cover')
    glow(d, 'fire on the horizon', [(330, 130, 420, '#c4571f', .5), (760, 60, 380, '#e07b2a', .4), (1180, 120, 360, '#c4571f', .4)])
    paint(d, 'dark behind the logo', lambda p: p.fillRect(-200, 610, 1130, 500, QColor('#0d1016')), 70, opacity=225)
    frame(d)
    svg(d, 'logo shadow', en(68, 768, 262, 'ROCA', '#05070a') + en(74, 872, 41, 'Relics of Combined Armageddon', '#05070a'))
    svg(d, 'logo', en(58, 758, 262, 'ROCA') + en(68, 866, 41, 'Relics of Combined Armageddon'))
    svg(d, 'version', poly([(0, 0), (330, 0), (0, 330)], WHITE) + poly([(330, 0), (352, 0), (0, 352), (0, 330)], EDGE) + '<g transform="translate(118 118) rotate(-45)">' + en(0, 42, 128, '1.7', INK, 'middle') + '</g>')


def p01_stranded(d):
    backdrop(d, 'shot_01_stranded')
    glow(d, 'camp fire', [(675, 750, 330, '#ff9a3c', .38)])
    headline(d, 'Left behind. Still On duty.', '母艦走了，只留下五個人、一條狗和一台割草機。', height=290)
    svg(d, 'note', tag(W - 60, 842, '開局劇本「落難弟兄」', 38, anchor='end'))
    frame(d)


def p02_front(d):
    backdrop(d, 'shot_02_front')
    glow(d, 'danger side', [(1450, 480, 850, '#b02a16', .6)], 'overlay')
    headline(d, 'Hold the frOnt line.', '司令部的戰線正在後退，由你把它推回去。')
    x0, w, bar = 70, 1540, ''
    for a, b, c, s in ((0, 150, '#8e2f25', '危急'), (150, 400, '#a8692c', '劣勢'), (400, 750, '#6d7350', '膠著'), (750, 1000, '#4d7a8c', '優勢')):
        bar += rect(x0 + a * w / 1000, 800, (b - a) * w / 1000 - 6, 58, c) + zh(x0 + (a + b) / 2 * w / 1000, 843, 40, s, WHITE, 'middle')
    svg(d, 'front bar', rect(x0 - 12, 788, w + 18, 82, '#0d1016', 'fill-opacity="0.92"') + bar + poly([(800, 796), (776, 756), (824, 756)], WHITE) + rect(796, 790, 8, 74, WHITE))
    frame(d)


def p03_ranks(d):
    backdrop(d, 'shot_03_ranks')
    headline(d, 'From private tO general.', '從二兵做起，一路升到一級上將。', height=300)
    svg(d, 'rank band', rect(0, 690, W, 200, '#0d1016', 'fill-opacity="0.92"'))
    ranks = [('pvt', '二兵'), ('cpl', '下士'), ('sfc', '三等士官長'), ('lt', '少尉'), ('maj', '少校'), ('gen', '一級上將')]
    pics(d, 'insignia', [('r_' + f, 190 + k * 260, 758, 116) for k, (f, s) in enumerate(ranks)], None)
    svg(d, 'rank names', ''.join(zh(190 + k * 260, 860, 36, s, WHITE, 'middle') for k, (f, s) in enumerate(ranks)) + ''.join(poly([(306 + k * 260, 742), (334 + k * 260, 760), (306 + k * 260, 778)], AMBER) for k in range(5)))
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
    headline(d, 'Call fOr fire.', '背上無線電，就能呼叫砲擊、飛彈與空降增援。')
    frame(d)


def p05_units(d):
    backdrop(d, 'shot_05_units')
    headline(d, 'Build yOur brigade.', '編成什麼部隊，就能申領什麼裝備。', height=300)
    units = [('Infantry', '步兵'), ('Recon', '偵察'), ('Weapons', '火力'), ('Mortar', '迫砲'), ('AntiArmor', '反裝甲'), ('AirDefense', '防空'), ('SpecialForces', '特勤'), ('MilitaryPolice', '憲兵')]
    at = [(256 + k % 4 * 389, 514 + k // 4 * 304) for k in range(8)]
    svg(d, 'plates', ''.join(rect(x - 150, y, 300, 62, '#0d1016', 'fill-opacity="0.92"') + rect(x - 150, y, 8, 62, AMBER) + zh(x + 42, y + 46, 42, s, WHITE, 'middle') for (x, y), (f, s) in zip(at, units)))
    pics(d, 'symbols', [('u_' + f, x - 94, y + 31, 50) for (x, y), (f, s) in zip(at, units)], None)
    frame(d)


def p06_armory(d):
    backdrop(d, 'shot_06_armory')
    headline(d, 'Bayonet tO Javelin.', '國軍制式與實驗型武器，支援 Combat Extended。', height=310)
    frame(d)


def p07_enemy(d):
    backdrop(d, 'shot_07_enemy')
    glow(d, 'red light', [(1000, 480, 1100, '#8e1f14', .28), (300, 800, 600, '#6a1710', .2)])
    headline(d, 'NoRIMCo is cOming.', '無人軍團不吃、不睡，也不談判。', accent='#f0705c', height=300)
    svg(d, 'names', ''.join(tag(x, y, s, 34, anchor='middle', pad=14) for x, y, s in ((600, 742, '59式突擊機甲'), (1465, 636, '裝甲步行者'), (1060, 556, '野戰指揮車'), (1060, 842, '機槍運載車'), (1460, 842, '機槍步行者'), (222, 612, '人形機兵'), (230, 842, '輕型機器狗'))))
    frame(d, 400)


def p08_bosses(d):
    backdrop(d, 'shot_08_station')
    headline(d, 'Bait. Break. DecOde.', '架起誘敵電台引出首領，打贏就能取得情報。', size=92, until=1400)
    cols = [(330, 'I', '野戰指揮車', '作戰序列', 'i_Intel_OrderOfBattle', ['i_Gun_T91', 'i_Gun_Kestrel'], (60, 50)),
            (840, 'II', '裝甲步行者', '火控模組', 'i_Intel_FireControl', ['i_Javelin_Launcher', 'i_Gun_XT68'], (80, 112)),
            (1350, 'III', '59式突擊機甲', '加密金鑰', 'i_Intel_CipherKey', [], ())]
    body = ''
    for x, n, boss, intel, *r in cols:
        body += rect(x - 240, 268, 480, 590, '#1d232d', 'fill-opacity="0.95"') + rect(x - 240, 268, 480, 590, 'none', 'stroke="%s" stroke-width="4"' % EDGE)
        body += zh(x - 70, 642, 42, intel, AMBER)
    svg(d, 'cards', body)
    def shots(p):
        for k, c in enumerate(cols): p.drawImage(c[0] - 238, 270, pic('shot_08_boss%d' % (k + 1)).scaled(476, 268, Qt.IgnoreAspectRatio, Qt.SmoothTransformation))
    paint(d, 'bosses', shots)
    svg(d, 'names', ''.join(rect(c[0] - 238, 486, 476, 54, '#0d1016', 'fill-opacity="0.8"') + poly([(c[0] - 238, 270), (c[0] - 132, 270), (c[0] - 238, 376)], RED) + en(c[0] - 232, 312, 36, c[1], WHITE) + poly([(c[0] - 34, 538), (c[0] + 34, 538), (c[0], 572)], RED) + zh(c[0], 527, 36, c[2], WHITE, 'middle') for c in cols) + ''.join(rect(c[0] - 210, 694, 420, 4, EDGE, 'fill-opacity="0.6"') for c in cols) + zh(1350, 768, 44, '斬首作戰', WHITE, 'middle') + zh(1350, 822, 36, '直取敵軍指揮機', EDGE, 'middle'))
    pics(d, 'intel', [(c[4], c[0] - 148, 628, 100) for c in cols], (4, 7, 5, 170))
    pics(d, 'unlocks', [(f, c[0] - 105 + 215 * k, 778, h) for c in cols for k, (f, h) in enumerate(zip(c[5], c[6]))], (4, 7, 5, 170))
    svg(d, 'next', ''.join(poly([(x - 9, 520), (x + 23, 560), (x - 9, 600)], AMBER) for x in (578, 1088)))
    frame(d)


def p09_logistics(d):
    backdrop(d, 'shot_09_logistics')
    headline(d, 'LOgistics wins wars.', '替司令部保管貨物，再完整送上運輸機。', height=290)
    frame(d)


def p10_avenger(d):
    backdrop(d, 'shot_10_avenger')
    parts = [(250, 440, 'Autocannon', '機砲', 70, 620, 400), (250, 680, 'LoaderArm', '裝載臂', 100, 690, 455), (1430, 365, 'RocketPod', '火箭砲', 130, 1050, 390), (1430, 565, 'AirDefense', '防空飛彈', 108, 1050, 390), (1430, 765, 'Javelin', '標槍飛彈', 130, 1050, 390)]
    svg(d, 'leaders', ''.join(line([(x + (180 if x < 840 else -180), y), (tx, ty)], EDGE, 5) for x, y, f, s, h, tx, ty in parts) + ''.join(rect(x - 180, y - 88, 360, 176, '#1d232d', 'fill-opacity="0.93"') + rect(x - 180, y - 88, 360, 176, 'none', 'stroke="%s" stroke-width="4"' % EDGE) for x, y, *r in parts))
    pics(d, 'modules', [('a_icon_' + f, x - 92, y, h) for x, y, f, s, h, tx, ty in parts], (4, 7, 5, 170))
    svg(d, 'module names', ''.join(zh(x + 78, y + 14, 40, s, WHITE, 'middle') for x, y, f, s, *r in parts))
    headline(d, 'Avenger, move Out.', '復仇者步行框架的武器由你搭配。需要 Exosuit Framework。', height=300)
    frame(d)


def p11_compat(d):
    backdrop(d, 'shot_11_compat')
    headline(d, 'Fits yOur load order.', '支援繁體中文、簡體中文與英文。')
    rows = [('必要', 'Fortified Features Framework', '重武器、據點與襲擊波次', RED), ('選用', 'Combat Extended', '專用數值與彈藥', '#5f6f56'), ('選用', 'Exosuit Framework', '復仇者步行框架', '#5f6f56'), ('選用', 'Ideology', '晨間點名儀式', '#5f6f56'), ('選用', 'Anomaly', '從天而降的銅像', '#5f6f56')]
    body = ''
    for k, (need, name, what, c) in enumerate(rows):
        y = 262 + k * 122
        body += rect(70, y, 1130, 106, '#1d232d', 'fill-opacity="0.94"') + rect(70, y, 142, 106, c) + zh(141, y + 68, 44, need, WHITE, 'middle') + en(240, y + 50, 40, name) + zh(240, y + 92, 34, what, '#b7bfcb')
    svg(d, 'list', body)
    frame(d)


def flush(names=None):
    """Second run: writes the .kra and the .png of every page that was drawn."""
    info = InfoObject()
    for k, v in dict(alpha=False, compression=9, forceSRGB=True, saveSRGBProfile=False, indexed=False).items(): info.setProperty(k, v)
    os.makedirs(ART + '/Workshop', exist_ok=True)
    for n in names or list(DOCS):
        d = DOCS[n]; d.waitForDone()
        d.saveAs(ART + '/Krita/Workshop_' + n + '.kra')
        d.exportImage(ART + '/Workshop/' + n + '.png', info)


for n in PAGES:
    d = document(n)
    globals()['p' + n](d)
    d.refreshProjection()
