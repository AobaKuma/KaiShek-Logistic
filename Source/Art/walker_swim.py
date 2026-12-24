"""Swimming pictures of the armoured walker: python walker_swim.py <folder with the land pictures> [<output folder>]

Cut from the finished land pictures, so run it again whenever one of those changes. Drawn the way Odyssey draws its swimming seal, walrus and hippo:
what is under water (both legs, the lower hull) is not drawn, the part standing clear of the water (turret, and the hull's far edge from the side) keeps its
black outline, and the waterline has none: only a soft band of 20% black outside it. The paint shader clips anything under half alpha, so that band is a
picture of its own (ArmouredWalker_SwimmingWater), drawn under the hull by PawnRenderNode_SwimmingMechWater.
"""
import os
import re
import sys
import zipfile
from PIL import Image, ImageChops, ImageDraw, ImageFilter
from walker_east import Z, shapes

KRITA = os.path.join(os.path.dirname(os.path.abspath(__file__)), 'Krita', 'Mech_ArmouredWalker_%s.kra')
LINE, BAND, DARK = 6, 14, 51    # outline of the land pictures; waterline band: width in px and alpha, both as measured on the walrus


def plan(front):    # hull seen from above, x as in the east picture (see at() in norimco_mechs.py); the second one adds the bow hidden under the turret
    at = (lambda dx, x: (256 + dx * .86, 76 + (x - 67) * .9)) if front else (lambda dx, x: (256 - dx * .86, 58 + (452 - x) * .9))
    sym = lambda p: [at(*q) for q in p + [(-dx, x) for dx, x in p[::-1]]]
    return sym([(88, 69), (103, 78), (134, 78), (134, 246), (113, 316), (104, 326)]), sym([(88, 69), (103, 78), (134, 78), (134, 246), (124, 325), (112, 385), (62, 446)])


# from the side: visible hull; then its waterline with the bow, only the near side, as the far edge has its outline
EAST = [(40, 60), (331, 60), (331, 336), (300, 344), (262, 350), (170, 353), (104, 350), (80, 341), (69, 324), (66, 312), (40, 312)]
EAST_BOW = [(74, 316), (200, 290), (400, 285), (428, 288), (410, 306), (372, 328), (331, 338), (300, 345), (262, 351), (170, 354), (104, 351), (82, 342), (73, 328)]
STERN = [(141, 390), (371, 390), (371, 424), (356, 434), (300, 438), (212, 438), (156, 434), (141, 424)]


def blank(): return Image.new('L', (512 * Z, 512 * Z), 0)
def poly(p, soft=0):
    m = blank(); ImageDraw.Draw(m).polygon([(x * Z, y * Z) for x, y in p], fill=255)
    return m.filter(ImageFilter.GaussianBlur(soft * Z)).point(lambda v: 255 if v > 127 else 0) if soft else m
def grown(m, r):    # round brush: the blurred edge of a straight side reaches r px out at the level taken here
    d = m.copy()
    for step in range(3): d = d.filter(ImageFilter.GaussianBlur(r * Z / 3)).point(lambda v: 255 if v > 40 else 0)
    return d
def small(m): return m.resize((512, 512), Image.LANCZOS)


def turret(side):    # the turret's own shapes from the Krita file (its first visible vector layer), with their outline
    z = zipfile.ZipFile(KRITA % side)
    tag = next(t for t in re.findall('<layer [^>]*>', z.read('maindoc.xml').decode('utf-8')) if 'nodetype="shapelayer"' in t and 'visible="1"' in t)
    svg = z.read(next(n for n in z.namelist() if n.endswith('/%s.shapelayer/content.svg' % re.search('filename="([^"]*)"', tag).group(1))))
    m = blank(); d = ImageDraw.Draw(m); w = (LINE + .3) * Z
    for _, p in shapes(svg):
        d.polygon(p, fill=255); d.line(p + p[:1], fill=255, width=int(2 * w))
        for x, y in p: d.ellipse((x - w, y - w, x + w, y + w), fill=255)
    return m


def main(land, out):
    for side in ('south', 'east', 'north'):
        if side == 'east': hull, water = poly(EAST), poly(EAST_BOW, 5)
        else:
            a, b = plan(side == 'south'); hull, water = poly(a, 3), poly(b, 5)
            if side == 'north': hull, water = [ImageChops.lighter(m, poly(STERN, 3)) for m in (hull, water)]
        keep = small(ImageChops.lighter(hull, turret(side)))
        for m in ('', 'm'):
            pic = Image.open(os.path.join(land, 'ArmouredWalker_%s%s.png' % (side, m))).convert('RGBA')
            alpha = ImageChops.multiply(pic.getchannel('A'), keep); pic.putalpha(alpha)
            pic.save(os.path.join(out, 'ArmouredWalker_Swimming_%s%s.png' % (side, m)))
        band = small(grown(water, BAND).filter(ImageFilter.GaussianBlur(Z))).point(lambda v: v * DARK // 255)
        zero = Image.new('L', (512, 512), 0)
        Image.merge('RGBA', (zero, zero, zero, band)).save(os.path.join(out, 'ArmouredWalker_SwimmingWater_%s.png' % side))


if __name__ == '__main__': main(sys.argv[1], sys.argv[-1])
