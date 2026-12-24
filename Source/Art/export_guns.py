"""Cuts the guns out of "TW Weapon.png.kra" into the weapon textures.

Usage: python Source/Art/export_guns.py "D:/.../TW Weapon.png.kra"
Every barrel sits on the canvas centre line, like the textures it replaces, so muzzle and grip stay in place in game.
"""
import io, os, sys, zipfile
import numpy as np
from PIL import Image
from outline_width import finish

ORIGINALS = os.path.join(os.path.dirname(os.path.abspath(__file__)), 'WeaponOriginals')
OUT = os.path.join(os.path.dirname(__file__), '../../Textures/Things/Item/Equipment/WeaponRanged/ROCA')
# name: (crop box, barrel y, canvas, scale, rotation, drop faint stray strokes)
GUNS = {
    'T91':      ((130, 290, 740, 495), 356, 512, 1, 0, False),
    'T91LB':    ((130, 505, 740, 710), 572, 512, 1, 45, False),
    'T91UB':    ((130, 722, 740, 925), 788, 512, 1, 0, False),
    'T91S':     ((130, 940, 740, 1140), 1002, 512, 1, 0, False),
    'T65':      ((750, 505, 1400, 710), 572, 512, 1, 0, False),
    'T65B':     ((750, 722, 1400, 925), 788, 512, 1, 45, False),
    'XT98':     ((750, 60, 1400, 245), 139, 512, 0.95, 0, False),
    'T93K1':    ((750, 290, 1400, 435), 356, 512, 0.95, 0, False),
    'XT107SMG': ((750, 932, 1400, 1140), 1002, 512, 1, 0, False),
    'T75K2':    ((920, 1388, 1130, 1515), 1423, 256, 1, 0, True),
    'T57':      ((130, 1185, 740, 1325), 1220, 512, 0.98, 0, False),
    'T77':      ((750, 1190, 1400, 1385), 1237, 512, 1, 0, False),
    'T74':      ((130, 1541, 800, 1720), 1613, 640, 1, 0, False),   # drawSize 1.25: same scale as the 512 px guns
    'Kestrel':  ((130, 1380, 740, 1540), 1436, 512, 0.96, 0, True),
}


def premultiply(im, back=False):
    a = np.asarray(im).astype(float)
    k = a[..., 3:] / 255
    a[..., :3] = np.where(k > 0, a[..., :3] / np.maximum(k, 1e-6), 0) if back else a[..., :3] * k
    return Image.fromarray(np.clip(a + 0.5, 0, 255).astype('uint8'), 'RGBA')


def main(path):
    with zipfile.ZipFile(path) as z:
        sheet = Image.open(io.BytesIO(z.read('mergedimage.png'))).convert('RGBA')
    for name, (box, barrel, size, scale, angle, clean) in GUNS.items():
        gun = np.array(sheet.crop(box))
        if clean:
            gun[gun[..., 3] < 48] = 0
        ys, xs = np.nonzero(gun[..., 3])
        x0, x1, y0, y1 = xs.min(), xs.max() + 1, ys.min(), ys.max() + 1
        gun = Image.fromarray(gun).crop((x0, y0, x1, y1))
        cx, cy = (x1 - x0) // 2, barrel - box[1] - int(y0)
        big = Image.new('RGBA', (1024, 1024))
        big.paste(gun, (512 - cx, 512 - cy))
        if scale != 1 or angle:
            big = premultiply(big)
            if angle:
                up = big.resize((2048, 2048), Image.BICUBIC).rotate(angle, Image.BICUBIC)
                big = up.resize((1024, 1024), Image.BOX)
            if scale != 1:
                side = round(1024 * scale / 2) * 2
                small = big.resize((side, side), Image.LANCZOS)
                big = Image.new('RGBA', (1024, 1024))
                big.paste(small, ((1024 - side) // 2,) * 2)
            big = premultiply(big, back=True)
        half = size // 2
        out = big.crop((512 - half, 512 - half, 512 + half, 512 + half))
        lost = big.getchannel('A').histogram()[0] - 1024 * 1024 + size * size - out.getchannel('A').histogram()[0]
        assert lost == 0, name + ' is clipped'
        out.save(os.path.join(ORIGINALS, 'Gun_' + name + '.png'), optimize=True)
        out = finish(out, 'Gun_' + name)  # vanilla outline width, no black lines inside
        out.save(os.path.join(OUT, 'Gun_' + name + '.png'), optimize=True)
        print(name, out.size, out.getbbox())


main(sys.argv[1])
