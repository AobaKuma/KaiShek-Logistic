"""Makes the NVG pouch from the mask pouch: the same belt and bag with the part of the bag below the belt shortened.

    python nvg_pouch.py [Things folder]

Only a slanted zone across the bag is squeezed; the belt and the bottom edge keep their shape. Run again after changing the mask pouch.
"""
import os, sys
from PIL import Image
import numpy as np

BASE = (sys.argv[1] if len(sys.argv) > 1 else os.path.dirname(os.path.abspath(__file__)) + '/../../Textures/Things') + '/Pawn/Humanlike/Apparel/ROCA/'
UP = 4
# name: first and last column of the bag, top of the zone at the first column, slope, height of the zone, rows taken out of it (px)
ZONES = {'Apparel_east': (72, 152, 217, .23, 23, 13), 'Apparel_north': (222, 262, 227, 0, 18, 13), 'Apparel_south': (169, 251, 241, -.24, 18, 12), 'MaskPouch_icon': (36, 113, 78, -.2, 18, 12)}


def shorten(im, zone):
    x0, x1, y0, slope, height, cut = zone
    big = np.asarray(im.convert('RGBa').resize((im.width * UP, im.height * UP), Image.BICUBIC), float)
    h = len(big); rows = np.arange(h); out = big.copy()
    for x in range(x0 * UP, x1 * UP):
        a = (y0 + slope * (x / UP - x0)) * UP; b = a + height * UP; e = b - cut * UP
        src = np.where(rows < a, rows, np.where(rows < e, a + (rows - a) * (b - a) / (e - a), rows + cut * UP))
        for c in range(4): out[:, x, c] = np.interp(src, rows, big[:, x, c], right=0)
    return Image.fromarray(out.round().astype('uint8'), 'RGBa').resize(im.size, Image.BOX).convert('RGBA')


os.makedirs(BASE + 'NVGPouch', exist_ok=True)
for name, zone in ZONES.items():
    for m in ('', '_m' if name.endswith('icon') else 'm'):
        shorten(Image.open(BASE + 'MaskPouch/' + name + m + '.png').convert('RGBA'), zone).save(BASE + 'NVGPouch/' + name.replace('MaskPouch', 'NVGPouch') + m + '.png', optimize=True)
for m in ('', 'm'): Image.open(BASE + 'MaskPouch/Apparel_west%s.png' % m).save(BASE + 'NVGPouch/Apparel_west%s.png' % m)  # hidden behind the body
