"""East picture of the armoured walker from the author's Krita file: python walker_east.py <output folder>

Reads Krita/Mech_ArmouredWalker_east.kra without changing it. The picture is Krita's own merged image; the paint mask is rebuilt from the
visible shapes (bare metal, rubber and openings stay unpainted), because the hidden Mask layer in that file still has the older outline.
"""
import io
import os
import re
import sys
import xml.etree.ElementTree as ET
import zipfile
from PIL import Image, ImageDraw

KRA = os.path.join(os.path.dirname(os.path.abspath(__file__)), 'Krita', 'Mech_ArmouredWalker_east.kra')
BARE = {'#30302d', '#454542', '#2f2f2d'}
Z, NUM = 4, r'-?\d+\.?\d*(?:e-?\d+)?'


def shapes(svg):
    for e in ET.fromstring(svg).iter():
        if not e.tag.endswith('path'): continue
        t = e.get('transform') or ''
        n = [float(v) for v in re.findall(NUM, t)]
        a, b, c, d, x0, y0 = n if t.startswith('matrix') else [1, 0, 0, 1] + (n or [0, 0])
        tok, pts, i, cmd = re.findall('[A-Za-z]|' + NUM, e.get('d')), [], 0, 'M'
        while i < len(tok):
            if tok[i].isalpha(): cmd = tok[i]; i += 1
            if cmd in 'Zz': continue
            if cmd not in 'MLC': raise SystemExit('path command %s is not handled' % cmd)
            q = [float(v) for v in tok[i:i + (6 if cmd == 'C' else 2)]]; i += len(q)
            if cmd == 'C':
                p = pts[-1]
                pts += [tuple((1 - s) ** 3 * p[j] + 3 * (1 - s) ** 2 * s * q[j] + 3 * (1 - s) * s * s * q[2 + j] + s ** 3 * q[4 + j] for j in (0, 1)) for s in [k / 12 for k in range(1, 13)]]
            else: pts.append(tuple(q))
        yield e.get('fill'), [((a * x + c * y + x0) * Z, (b * x + d * y + y0) * Z) for x, y in pts]


def main(out):
    z = zipfile.ZipFile(KRA)
    pic = Image.open(io.BytesIO(z.read('mergedimage.png'))).convert('RGBA')
    doc = z.read('maindoc.xml').decode('utf-8')
    layers = [t for t in re.findall('<layer [^>]*>', doc) if 'nodetype="shapelayer"' in t and 'visible="1"' in t]
    paint = Image.new('L', (pic.width * Z, pic.height * Z), 255)
    d = ImageDraw.Draw(paint)
    for tag in reversed(layers):    # the file lists the top layer first
        name = re.search('filename="([^"]*)"', tag).group(1)
        svg = next(n for n in z.namelist() if n.endswith('/%s.shapelayer/content.svg' % name))
        for fill, p in shapes(z.read(svg)): d.polygon(p, fill=0 if fill in BARE else 255)
    zero = Image.new('L', pic.size, 0)
    mask = Image.merge('RGBA', (paint.resize(pic.size, Image.LANCZOS), zero, zero, pic.getchannel('A')))
    pic.save(os.path.join(out, 'ArmouredWalker_east.png')); mask.save(os.path.join(out, 'ArmouredWalker_eastm.png'))


if __name__ == '__main__': main(sys.argv[1])
