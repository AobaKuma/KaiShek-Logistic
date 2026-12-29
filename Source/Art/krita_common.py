"""Drawing helpers, exec'd inside Krita (see SKILL.md) with two globals set first:
ART: folder for the .kra sources (written to ART/Krita). TEX: the mod's Textures/Things folder, or a scratch folder for a trial.

document() builds layers, export()/save() queue the files, flush() writes them and MUST be called in a second Krita run.
"""
# The documents stay open: closing one can crash Krita and lose other unsaved work.
import os
import re
from math import cos, pi, sin
from krita import Krita, InfoObject, Selection
from PyQt5.QtGui import QImage, QPainter, QTransform, QPolygonF, QColor
from PyQt5.QtCore import Qt, QPointF

app = Krita.instance()
info = InfoObject()
for k, v in dict(alpha=True, compression=9, forceSRGB=True, saveSRGBProfile=False, indexed=False).items(): info.setProperty(k, v)
if 'TEX' not in globals(): TEX = os.path.normpath(ART + '/../../Textures/Things')   # ART is <mod>/Source/Art
os.makedirs(ART + '/Krita', exist_ok=True)


def pts(p): return ' '.join('%g,%g' % q for q in p)
def poly(p, fill): return '<polygon points="%s" fill="%s"/>' % (pts(p), fill)
def box(x0, y0, x1, y1, fill, rx=0): return '<rect x="%g" y="%g" width="%g" height="%g" rx="%g" fill="%s"/>' % (x0, y0, x1 - x0, y1 - y0, rx, fill)
def corners(x0, y0, x1, y1): return [(x0, y0), (x1, y0), (x1, y1), (x0, y1)]
def smooth(p, n=8):
    """A closed outline curving through the points, for grips, stocks and handguards; give a point twice to keep it a sharp corner."""
    out = []
    for i in range(len(p)):
        a, b, c, d = p[i - 1], p[i], p[(i + 1) % len(p)], p[(i + 2) % len(p)]
        if b == c: continue
        for k in range(n):
            t = k / n
            out.append(tuple(.5 * (2 * b[j] + (c[j] - a[j]) * t + (2 * a[j] - 5 * b[j] + 4 * c[j] - d[j]) * t * t + (3 * b[j] - a[j] - 3 * c[j] + d[j]) * t ** 3) for j in (0, 1)))
    return out
def outline(shapes, width): return ''.join('<polygon points="%s" fill="#000000" stroke="#000000" stroke-width="%g" stroke-linejoin="round"/>' % (pts(p), width) for p in shapes)
# Vanilla guns have a 3 px outline on a 128 px picture drawn one cell wide. edge() is the stroke that gives the same width in game
# for a picture drawn at `draw` cells whose shapes are scaled by `scale`; half of a stroke lies outside the shape.
VANILLA_OUTLINE = 3 / 128
def edge(draw, scale=1, size=512): return 2 * VANILLA_OUTLINE * size / draw / scale
GRADIENTS = [0]
def shade(p, light, base, dark, across=False):
    """A polygon lit from above like a round tube (across: from the left): base at the rim, light a quarter in, dark at the far side."""
    GRADIENTS[0] += 1
    g = 'shade%d' % GRADIENTS[0]
    stops = ''.join('<stop offset="%g" stop-color="%s"/>' % s for s in ((0, base), (.24, light), (.55, base), (.9, dark), (1, dark)))
    return '<defs><linearGradient id="%s" x1="0" y1="0" x2="%d" y2="%d">%s</linearGradient></defs><polygon points="%s" fill="url(#%s)"/>' % (g, across, not across, stops, pts(p), g)
def fade(p, base, dark, toward, start=.35):
    """The lit face of a long plain bar, darkening along its length to where it meets another volume. toward: the side of the picture
    ('left', 'right', 'up', 'down') that volume is on; start: how much of the bar, from its free end, keeps the plain base colour."""
    GRADIENTS[0] += 1
    g = 'shade%d' % GRADIENTS[0]
    x1, y1, x2, y2 = {'right': (0, 0, 1, 0), 'left': (1, 0, 0, 0), 'down': (0, 0, 0, 1), 'up': (0, 1, 0, 0)}[toward]
    return '<defs><linearGradient id="%s" x1="%d" y1="%d" x2="%d" y2="%d"><stop offset="%g" stop-color="%s"/><stop offset="1" stop-color="%s"/></linearGradient></defs><polygon points="%s" fill="url(#%s)"/>' % (g, x1, y1, x2, y2, start, base, dark, pts(p), g)
def at(x, y, scale, angle, cx, cy):
    """Placement of a picture layer: its point (cx, cy) goes to (x, y), turned and scaled about it."""
    t = QTransform(); t.translate(x, y); t.rotate(angle); t.scale(scale, scale); t.translate(-cx, -cy)
    return t
def ellipse(cx, cy, rx, ry, n=36): return [(cx + rx * cos(2 * pi * i / n), cy + ry * sin(2 * pi * i / n)) for i in range(n)]
def wheel(cx, cy, r, width, face, tread, hub=None, hub_size=.42, squash=.8):
    """A wheel seen from the side, with volume: two offset ellipses of different colours, and a rectangle in the darker one that closes
    the gap between them. (cx, cy) is the centre of the near side; the far side lies width higher.
    squash: height of the ellipses against their width, because the camera looks down on them. Returns (shapes for outline(), the fill)."""
    ry = r * squash
    near, far, gap = ellipse(cx, cy, r, ry), ellipse(cx, cy - width, r, ry), corners(cx - r, cy - width, cx + r, cy)
    fill = poly(far, tread) + poly(gap, tread) + poly(near, face)
    if hub: fill += poly(ellipse(cx, cy, r * hub_size, ry * hub_size), hub)
    return [near, far, gap], fill
def wheel_end(x0, y0, x1, y1, light, base, dark, r=None):
    """The same wheel seen from the front or the back: only the tread shows, a rounded rectangle with a gradient. Returns like wheel()."""
    r = min((x1 - x0) * .4, (y1 - y0) / 2) if r is None else r
    p = [(cx + r * cos(a + k * pi / 12), cy + r * sin(a + k * pi / 12)) for cx, cy, a in ((x1 - r, y1 - r, 0), (x0 + r, y1 - r, pi / 2), (x0 + r, y0 + r, pi), (x1 - r, y0 + r, 3 * pi / 2)) for k in range(7)]
    return [p], shade(p, light, base, dark)
FLAT = 20  # parts narrower than this (px of a 512 canvas) get one plain colour: a gradient there is only noise in game
def tube(x0, x1, y, h, light, base, dark): return box(x0, y - h, x1, y + h, base) if x1 - x0 < FLAT else shade(corners(x0, y - h, x1, y + h), light, base, dark)
def sling(d, buckle, stroke, web='#6a6040', dark='#514a31', stitch='#746a49'):
    """A webbing strap along path d for worn views, with a buckle at (x, y, angle); stroke is edge(draw, scale)."""
    return (line(d, '#000000', 16 + stroke) + line(d, dark, 16) + line(d, web, 10) + '<path d="%s" fill="none" stroke="%s" stroke-width="1.6" stroke-dasharray="6 5"/>' % (d, stitch)
            + '<g transform="translate(%g %g) rotate(%g)">' % buckle + box(-17, -13, 17, 13, '#000000', 4) + box(-11, -8, 11, 8, '#6f6f6d', 2) + box(-7, -3, 7, 3, '#2c2c2a') + '</g>')
def line(d, color, width): return '<path d="%s" fill="none" stroke="%s" stroke-width="%g" stroke-linecap="round" stroke-linejoin="round"/>' % (d, color, width)


def placed(transform):
    """An SVG transform (translate, scale, rotate) as a QTransform."""
    q = QTransform()
    for op, args in re.findall(r'(\w+)\(([^)]*)\)', transform):
        v = [float(x) for x in re.split(r'[ ,]+', args.strip())]
        if op == 'translate': q.translate(v[0], v[1] if len(v) > 1 else 0)
        elif op == 'scale': q.scale(v[0], v[-1])
        elif op == 'rotate' and len(v) == 1: q.rotate(v[0])
        else: raise ValueError('not supported: ' + op + '(' + args + ')')
    return q


def wide_high(size): return size if isinstance(size, tuple) else (size, size)
def carve(d, node, size, cuts, transform):
    """Gives a layer a transparency mask that keeps only what `cuts` draws: (polygon, 0-255) in order, so a 0 cuts a hollow into a
    plane kept before it. What is cut away shows the darker layer below, which is how a flat part gets edges, ribs and pockets."""
    w, h = wide_high(size)
    canvas = QImage(w, h, QImage.Format_ARGB32)
    canvas.fill(Qt.black)
    p = QPainter(canvas)
    p.setRenderHint(QPainter.Antialiasing)
    p.setPen(Qt.NoPen)
    p.setTransform(transform)
    for points, value in cuts:
        p.setBrush(QColor(value, value, value))
        p.drawPolygon(QPolygonF([QPointF(*q) for q in points]))
    p.end()
    bits = canvas.constBits(); bits.setsize(canvas.byteCount())
    s = Selection()
    s.select(0, 0, w, h, 255)
    s.setPixelData(bytes(bits)[::4], 0, 0, w, h)
    m = d.createTransparencyMask(node.name() + ' mask')
    node.addChildNode(m, None)
    m.setSelection(s)


def stroke_style(node, px, color=(0, 0, 0)):
    """Krita's own layer style "Stroke", outside: a line of px pixels around whatever the layer or group shows."""
    unit = lambda key, kind, v: '<node key="%s" type="UnitFloat" unit="%s" value="%g"/>' % (key, kind, v)
    enum = lambda key, kind, v: '<node key="%s" type="Enum" typeId="%s" value="%s"/>' % (key, kind, v)
    rgb = ''.join('<node key="%s" type="Double" value="%g"/>' % c for c in zip(('Rd  ', 'Grn ', 'Bl  '), color))
    ok = node.setLayerStyleFromAsl('<!DOCTYPE asl><asl><node type="Descriptor" name="" classId="null">' + unit('Scl ', '#Prc', 100)
        + '<node key="masterFXSwitch" type="Boolean" value="1"/><node key="FrFX" type="Descriptor" name="" classId="FrFX"><node key="enab" type="Boolean" value="1"/>'
        + enum('Styl', 'FStl', 'OutF') + enum('PntT', 'FrFl', 'SClr') + enum('Md  ', 'BlnM', 'Nrml') + unit('Opct', '#Prc', 100) + unit('Sz  ', '#Pxl', px)
        + '<node key="Clr " type="Descriptor" name="" classId="RGBC">' + rgb + '</node></node></node></asl>')
    if not ok: raise RuntimeError('Krita refused the layer style')
def stroke_px(draw, size=512): return round(VANILLA_OUTLINE * size / draw) + 1  # Krita's stroke comes out one pixel narrower than its size


def document(name, size, layers):
    """size: pixels, one number for a square picture or (width, height).
    layers: (name, svg body, svg transform) for vectors or (name, image path, QTransform) for pictures, bottom first.
    A fourth item, a list of (polygon, 0-255), gives the layer a transparency mask placed like the layer itself, see carve().
    (name, [layers], stroke_px(...)) makes a group whose black outline is Krita's stroke style: the way to draw outlines.
    A width of 0 gives a plain group; a fourth item trims the whole group, in canvas coordinates: one edge for all its layers, so none
    shines through under another."""
    w, h = wide_high(size)
    d = app.createDocument(w, h, name, 'RGBA', 'U8', '', 72.0)
    d.setBatchmode(True)
    root = d.rootNode()
    for c in root.childNodes(): c.remove()
    nodes = {}
    flat, trims = [], []
    for ln, body, transform, *mask in layers:
        if isinstance(body, list):
            g = d.createGroupLayer(ln)
            if transform: stroke_style(g, transform)
            if mask: trims.append((g, mask[0]))
            flat.append((root, g))
            nodes[ln] = g
            flat += [(g, *layer) for layer in body]
        else: flat.append((root, ln, body, transform, *mask))
    for home, ln, *rest in flat:   # in order, so that groups and single layers stack as listed
        if not rest:
            home.addChildNode(ln, None)
            continue
        body, transform, *mask = rest
        if isinstance(transform, QTransform):
            canvas = QImage(w, h, QImage.Format_ARGB32)
            canvas.fill(Qt.transparent)
            p = QPainter(canvas)
            p.setRenderHints(QPainter.SmoothPixmapTransform | QPainter.Antialiasing)
            p.setTransform(transform)
            p.drawImage(0, 0, QImage(body))
            p.end()
            n = d.createNode(ln, 'paintlayer')
            home.addChildNode(n, None)
            bits = canvas.constBits(); bits.setsize(canvas.byteCount())
            n.setPixelData(bytes(bits), 0, 0, w, h)
        else:
            n = d.createVectorLayer(ln)
            home.addChildNode(n, None)
            n.addShapesFromSvg('<svg xmlns="http://www.w3.org/2000/svg" width="%d" height="%d" viewBox="0 0 %d %d"><g transform="%s">%s</g></svg>' % (w, h, w, h, transform, body))
        if mask: carve(d, n, size, mask[0], transform if isinstance(transform, QTransform) else placed(transform))
        nodes[ln] = n
    for g, cuts in trims: carve(d, g, size, cuts, QTransform())   # last: a mask added to a group before its layers has no effect
    d.refreshProjection(); d.waitForDone()
    return d, nodes


def stroked(name, shapes, px, transform, *layers):
    """A group for document(): the shapes in black as a base (seen only in gaps between the fills), the layers on it, and the outline as
    Krita's stroke. px: outline in canvas pixels, whatever the transform; for the vanilla width use VANILLA_OUTLINE * size / draw."""
    base = [(name + ' base', ''.join(poly(p, '#000000') for p in shapes), transform)] if shapes else []
    return name, base + list(layers), round(px) + 1
def vanilla(draw, size=512): return VANILLA_OUTLINE * size / draw


# Krita paints vector layers only once the script has returned, so pictures are written by a second call: flush().
JOBS = []
def export(d, nodes, path, visible=None): JOBS.append(lambda: _export(d, nodes, path, visible))
def save(d, nodes, name): JOBS.append(lambda: _save(d, nodes, name))
def flush():
    done = [j() for j in JOBS]
    JOBS.clear()
    return done


def _export(d, nodes, path, visible=None):
    """Writes the picture; visible limits it to some layers, by name prefix."""
    for n, node in nodes.items(): node.setVisible(visible is None and not n.startswith('Mask') or visible is not None and n.startswith(visible))
    d.refreshProjection(); d.waitForDone()
    os.makedirs(os.path.dirname(path), exist_ok=True)
    d.waitForDone()
    ok = d.exportImage(os.path.normpath(path), info); d.waitForDone()
    # A stroke leaves white in the fully transparent pixels around it, which shows as a white rim when the picture is scaled down.
    q = QImage(path).convertToFormat(QImage.Format_ARGB32)
    bits = q.bits(); bits.setsize(q.byteCount())
    data = bytes(bits)
    bits[:] = b''.join(data[i:i + 4] if data[i + 3] else b'\0\0\0\0' for i in range(0, len(data), 4))
    return ok and q.save(path)


def _save(d, nodes, name):
    for n, node in nodes.items(): node.setVisible(not n.startswith('Mask'))
    d.refreshProjection(); d.waitForDone()
    ok = d.saveAs(ART + '/Krita/' + name + '.kra'); d.waitForDone()
    d.setModified(False)
    return ok
