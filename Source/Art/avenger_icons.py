"""Icons of the modules drawn by krita_avenger_modules.py, put together from its pictures. Run after its flush()."""
import os
from PIL import Image
ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), '../../Textures/Things')
OUT = ROOT + '/Pawn/Humanlike/Apparel/ROCA/Avenger/'
def load(p): return Image.open(p).convert('RGBA')
def icon(img, name):
    img = img.crop(img.getbbox())
    side = max(img.size) + 8
    out = Image.new('RGBA', (side, side))
    out.paste(img, ((side - img.width) // 2, (side - img.height) // 2))
    out.resize((256, 256), Image.LANCZOS).save(OUT + name + '_Icon.png', optimize=True)
def on(base, gun, cells, x, y, angle=0):
    """The gun on its mount as the game draws it: drawSize `cells` on the 768 px cell of drawSize 3.6, turned clockwise."""
    s = round(cells * 768 / 3.6)
    gun = gun.resize((s, s), Image.LANCZOS).rotate(-angle, expand=True, resample=Image.BICUBIC)
    layer = Image.new('RGBA', base.size)
    layer.paste(gun, (round(x - gun.width / 2), round(y - gun.height / 2)))
    return Image.alpha_composite(base, layer)
icon(load(OUT + 'RocketPod_south.png'), 'RocketPod')
icon(on(load(OUT + 'GrenadeMG_east.png'), load(OUT + 'GrenadeMG_Gun_east.png'), 1.35, 395, 314), 'GrenadeMG')
icon(on(load(OUT + 'Autocannon_east.png'), load(ROOT + '/Item/Equipment/WeaponRanged/ROCA/Gun_T82.png'), 2, 424, 342, -12), 'Autocannon')
