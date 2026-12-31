"""East pictures of the machines the author edits by hand: python walker_east.py <output folder> [ArmouredWalker] [MGWalker] [LightDogge] [FieldCommandVehicle] [Type59Mech]

Reads Krita/Mech_<name>_east.kra without changing it; no name = all. MGWalker also gets a west picture, the east one mirrored. The picture is Krita's own merged image; the paint mask is rebuilt from the
visible shapes (bare metal, rubber and openings stay unpainted), because the hidden Mask layer in that file still has the older outline.
"""
import io
import os
import re
import sys
import xml.etree.ElementTree as ET
import zipfile
from math import cos, pi, sin
from PIL import Image, ImageDraw, ImageOps

KRA = os.path.join(os.path.dirname(os.path.abspath(__file__)), 'Krita', 'Mech_%s_east.kra')
BARE = {'ArmouredWalker': {'#30302d', '#454542', '#2f2f2d'}, 'Type59Mech': {'#30302d', '#454542'}, 'MGWalker': {'#4a4a4a', '#3a3a3a', '#2c2c2c', '#3e3e3e', '#252525'},
        'LightDogge': {'#4a4a4a', '#3a3a3a', '#262626', '#343434'},
        'FieldCommandVehicle': {'#4a4a4a', '#3a3a3a', '#1e1e1e', '#2c2c2c', '#6a6a6a', '#8a8a8a', '#a8a8a8', '#fbfbf4'}}
MIRRORED = {'MGWalker'}
EDGE = {'Type59Mech': 1, 'MGWalker': 1, 'LightDogge': 1, 'FieldCommandVehicle': 1}    # px by which paint reaches over its neighbours, as the shapes in that file have a hairline of their own; without it a pale line shows between painted and bare parts
Z, NUM = 4, r'-?\d+\.?\d*(?:e-?\d+)?'


def shapes(svg):
    """(fill, points at Z times the size) of every path, rectangle and circle, in order; groups may carry a transform of their own."""
    def walk(e, m):
        t = e.get('transform') or ''
        n = [float(v) for v in re.findall(NUM, t)]
        if t: m = combined(m, n if t.startswith('matrix') else [1, 0, 0, 1] + n)
        a, b, c, d, x0, y0 = m
        pts = None
        if e.tag.endswith('path'): pts = outline(e.get('d'))
        elif e.tag.endswith('rect'):
            x, y, w, h = (float(e.get(k) or 0) for k in ('x', 'y', 'width', 'height'))
            pts = [(x, y), (x + w, y), (x + w, y + h), (x, y + h)]
        elif e.tag.endswith('circle'):
            x, y, w = (float(e.get(k) or 0) for k in ('cx', 'cy', 'r'))
            pts = [(x + w * cos(k * pi / 30), y + w * sin(k * pi / 30)) for k in range(60)]
        if pts: yield e.get('fill'), [((a * x + c * y + x0) * Z, (b * x + d * y + y0) * Z) for x, y in pts]
        for child in e: yield from walk(child, m)
    return walk(ET.fromstring(svg), (1, 0, 0, 1, 0, 0))


def combined(m, n):
    a, b, c, d, x, y = m
    return a * n[0] + c * n[1], b * n[0] + d * n[1], a * n[2] + c * n[3], b * n[2] + d * n[3], a * n[4] + c * n[5] + x, b * n[4] + d * n[5] + y


def outline(path):
    tok, pts, i, cmd = re.findall('[A-Za-z]|' + NUM, path), [], 0, 'M'
    while i < len(tok):
        if tok[i].isalpha(): cmd = tok[i]; i += 1
        if cmd in 'Zz': continue
        if cmd not in 'MLC': raise SystemExit('path command %s is not handled' % cmd)
        q = [float(v) for v in tok[i:i + (6 if cmd == 'C' else 2)]]; i += len(q)
        if cmd == 'C':
            p = pts[-1]
            pts += [tuple((1 - s) ** 3 * p[j] + 3 * (1 - s) ** 2 * s * q[j] + 3 * (1 - s) * s * s * q[2 + j] + s ** 3 * q[4 + j] for j in (0, 1)) for s in [k / 12 for k in range(1, 13)]]
        else: pts.append(tuple(q))
    return pts


def main(out, name):
    z = zipfile.ZipFile(KRA % name)
    pic = Image.open(io.BytesIO(z.read('mergedimage.png'))).convert('RGBA')
    doc = z.read('maindoc.xml').decode('utf-8')
    layers = [t for t in re.findall('<layer [^>]*>', doc) if 'nodetype="shapelayer"' in t and 'visible="1"' in t]
    paint = Image.new('L', (pic.width * Z, pic.height * Z), 255)
    d = ImageDraw.Draw(paint)
    for tag in reversed(layers):    # the file lists the top layer first
        layer = re.search('filename="([^"]*)"', tag).group(1)
        svg = next(n for n in z.namelist() if n.endswith('/%s.shapelayer/content.svg' % layer))
        for fill, p in shapes(z.read(svg)):
            d.polygon(p, fill=0 if fill in BARE[name] else 255)
            if name in EDGE and fill not in BARE[name]: d.line(p + p[:2], fill=255, width=2 * EDGE[name] * Z, joint='curve')
    zero = Image.new('L', pic.size, 0)
    mask = Image.merge('RGBA', (paint.resize(pic.size, Image.LANCZOS), zero, zero, pic.getchannel('A')))
    pic = Image.composite(pic, Image.new('RGBA', pic.size), pic.getchannel('A').point(lambda v: 255 if v else 0))    # clear pixels black, so no white creeps into the small sizes
    for side, turn in [('east', lambda im: im)] + [('west', ImageOps.mirror)] * (name in MIRRORED):
        turn(pic).save(os.path.join(out, '%s_%s.png' % (name, side))); turn(mask).save(os.path.join(out, '%s_%sm.png' % (name, side)))


if __name__ == '__main__':
    for walker in sys.argv[2:] or BARE: main(sys.argv[1], walker)
