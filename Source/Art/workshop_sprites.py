"""Tinted and assembled pictures for the Steam Workshop art: python workshop_sprites.py <out folder> [<vanilla Texture2D folder>]   (then krita_workshop.py)

The textures of the mod are greyscale with a red mask; here they get the colours and the digital camo the game gives them, and soldiers
and machines are put together from their parts at the offsets of the Defs. One cell is 512 / 1.5 px, the size of a worn texture.
"""
import glob
import os
import sys
from concurrent.futures import ThreadPoolExecutor
from functools import lru_cache
from math import cos, pi, sin
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

ROOT = os.path.normpath(os.path.dirname(os.path.abspath(__file__)) + '/../..')
TEX = ROOT + '/Textures/'
WORN = TEX + 'Things/Pawn/Humanlike/Apparel/ROCA/'
GUNS = TEX + 'Things/Item/Equipment/WeaponRanged/ROCA/'
MECH = TEX + 'Things/Pawn/Mechanoid/ROCA/'
OUT = sys.argv[1]
# Pawns, terrain, plants and effects are the vanilla pictures, extracted from the game
VAN = (sys.argv[2] if len(sys.argv) > 2 else 'D:/Software/Mega/邊緣世界/原版貼圖包/核心Core1.5/Texture2D') + '/'
os.makedirs(OUT, exist_ok=True)
CELL = 512 / 1.5
GREEN, DARK, TAN = (104, 112, 84), (62, 63, 62), (128, 116, 84)
CAMO = ((95, 111, 86), (95, 94, 74), (193, 196, 186))      # ROCA_Paint_Camo


@lru_cache(None)
def load(path, size=None):
    i = Image.open(path if path.endswith('.png') else path + '.png').convert('RGBA')
    return i.resize((size, size), Image.LANCZOS) if size and i.width != size else i


@lru_cache(None)
def camo(size):
    p = np.asarray(Image.open(TEX + 'Patterns/ROCA_Digital.png').convert('RGB').resize((512, 512), Image.NEAREST), float) / 255
    p = np.tile(p, (size // 512 + 1, size // 512 + 1, 1))[:size, :size]
    return sum(p[..., k:k + 1] * np.array(CAMO[k], float) for k in range(3)) / 255


@lru_cache(None)
def tint(path, paint, size=None, mask=True):
    """paint: a colour, or 'camo'. Without a mask file the whole picture is painted."""
    i = load(path, size)
    a = np.asarray(i, float).copy()
    c = camo(i.width) if paint == 'camo' else np.ones((i.height, i.width, 1)) * np.array(paint, float) / 255
    m = next((path + s for s in ('m.png', '_m.png') if os.path.exists(path + s)), '')       # creatures end in m, things in _m
    w = np.asarray(load(m, i.width), float)[..., :1] / 255 if mask and m else 1
    a[..., :3] *= w * c + (1 - w)
    return Image.fromarray(a.clip(0, 255).astype('uint8'), 'RGBA')


def put(canvas, pic, x=0, z=0, cells=1.5, rot=0, flip=False):
    """Centre of the picture at (x, z) cells from the middle of the canvas, z up, as in the game."""
    s = round(cells * CELL)
    pic = pic.resize((s, s), Image.LANCZOS)
    if flip: pic = pic.transpose(Image.FLIP_LEFT_RIGHT)
    if rot: pic = pic.rotate(rot, Image.BICUBIC, expand=True)
    canvas.alpha_composite(pic, (round(canvas.width / 2 + x * CELL - pic.width / 2), round(canvas.height / 2 - z * CELL - pic.height / 2)))


POOL = ThreadPoolExecutor(8)        # PNG writing releases the lock


def save(name, pic):
    pic = pic.crop(pic.getchannel('A').point(lambda v: 255 * (v > 4)).getbbox())
    POOL.submit(pic.save, '%s/%s.png' % (OUT, name), compress_level=1)


@lru_cache(None)
def vanilla(name, size=None, colour=None):
    """A vanilla picture, enlarged with its edges kept crisp: they are 64 or 128 px, a quarter of the textures of this mod."""
    i = Image.open(name if ':' in name else VAN + name + '.png').convert('RGBA')
    a = np.asarray(i, float) / 255
    a[..., :3] *= a[..., 3:]
    size = size or i.width * 4
    plane = lambda v: Image.fromarray((v * 255).clip(0, 255).astype('uint8'))
    shape, k = (size, round(size * i.height / i.width)), size / i.width
    big = np.stack([np.asarray(plane(a[..., c]).resize(shape, Image.BICUBIC).filter(ImageFilter.GaussianBlur(k * .35)), float) for c in range(4)], -1) / 255
    rgb = big[..., :3] / np.maximum(big[..., 3:], .02)
    soft = np.stack([np.asarray(plane(rgb[..., c]).filter(ImageFilter.GaussianBlur(k * 1.1)), float) for c in range(3)], -1) / 255
    rgb = (rgb + 1.1 * (rgb - soft)).clip(0, 1) * (np.array(colour, float) / 255 if colour else 1)
    alpha = ((big[..., 3:] - .5) * 2.6 + .5).clip(0, 1)
    return Image.fromarray((np.concatenate([rgb, alpha], -1) * 255).clip(0, 255).astype('uint8'), 'RGBA')


HEADS = ['Male_Average_Normal', 'Male_Average_Wide', 'Male_Narrow_Normal', 'Female_Average_Normal', 'Male_HeavyJaw_Normal']
def head(skin): return vanilla(HEADS[skin] + '_south', 512, SKINS[skin])


SKINS = [(238, 205, 172), (222, 182, 146), (205, 160, 122), (244, 214, 186), (190, 146, 110)]


def soldier(name, suit='BDU/BDU', paint='camo', body='Male', vest=None, vest_paint=None, hat=None, hat_paint=None, skin=0, gun=None, gun_at=(0, -.24, 1, 0), back=None, extra=None):
    c = Image.new('RGBA', (1400, 1400))
    if back: put(c, *back)
    put(c, vanilla('Naked_%s_south' % body, 512, SKINS[skin]))
    put(c, tint(WORN + '%s_%s_south' % (suit, body), paint, 512))
    if vest: put(c, tint(WORN + '%s_%s_south' % (vest, body), vest_paint, 512) if vest_paint else load(WORN + '%s_%s_south' % (vest, body), 512))
    put(c, head(skin), 0, .34)
    for h, p in zip(hat or [], hat_paint or []): put(c, tint(WORN + h + '_south', p, 512) if p else load(WORN + h + '_south', 512), 0, .41 if 'Cap' in h else .34)
    if gun:
        x, z, size, rot = gun_at
        put(c, load(gun), x, z, size, rot)
    if extra: put(c, *extra)
    save(name, c)


G = lambda n: GUNS + 'Gun_' + n
H = 'EMBH105/EMBH105'
VEST = 'TacticalVest/TacticalVest'
radio = load(WORN + 'RadioBackpack/KY38_south', 512)
rifle = (0, -.26, 1.05, -28)
soldier('s_rifle', vest=VEST, vest_paint='camo', hat=[H], hat_paint=['camo'], gun=G('T91'), gun_at=rifle)
soldier('s_ubgl', vest=VEST, vest_paint='camo', hat=[H + 'EyeCover'], hat_paint=['camo'], skin=1, gun=G('T91UB'), gun_at=rifle, body='Hulk')
soldier('s_nvg', vest=VEST, vest_paint='camo', hat=[H + 'NightVision'], hat_paint=['camo'], skin=3, gun=G('T91LB'), gun_at=(.34, -.02, 1.05, 30), body='Thin')
soldier('s_mg', vest=VEST, vest_paint='camo', hat=[H + 'Cover'], hat_paint=['camo'], skin=2, gun=G('T91MG'), gun_at=(0, -.28, 1.2, -18), body='Hulk')
soldier('s_sniper', vest=VEST, vest_paint='camo', hat=[H + 'Cover'], hat_paint=['camo'], skin=0, gun=G('XT98'), gun_at=(.05, -.25, 1.3, -24), body='Female')
soldier('s_sf', 'BDUBlack/BDUBlack', (255, 255, 255), vest='TacticalVestBlack/TacticalVestBlack', hat=['BallisticMask/BallisticMask'], hat_paint=[None], gun=G('XT107SMG'), gun_at=(0, -.26, 1, -24))
soldier('s_sf2', 'BDUBlack/BDUBlack', (255, 255, 255), vest='TacticalVestBlack/TacticalVestBlack', hat=['EMBH105Helmet/EMBH105HelmetNightVision'], hat_paint=[None], gun=G('XT68'), gun_at=(.3, -.02, 1.15, 0))
soldier('s_radio', vest=VEST, vest_paint='camo', hat=[H], hat_paint=['camo'], skin=1, back=(radio, 0, .12, 1.5))
soldier('s_javelin', vest=VEST, vest_paint='camo', hat=[H], hat_paint=['camo'], skin=3, gun=TEX + 'Things/Weapon/ROCA_AntiArmor/Javelin_Launcher', gun_at=(0, -.2, 1.3, -12))
soldier('s_medic', 'Coverall/Coverall', GREEN, hat=['FieldCap/FieldCap'], hat_paint=['camo'], skin=4)
# The five of the scenario: M1 helmets, old rifles
M1 = ['M1Helmet/M1Helmet']
soldier('b_1', vest=VEST, vest_paint=GREEN, hat=M1, hat_paint=[GREEN], skin=0, gun=G('T65'), gun_at=rifle)
soldier('b_2', vest=VEST, vest_paint=GREEN, hat=M1, hat_paint=[GREEN], skin=2, gun=G('T91MG'), gun_at=(0, -.28, 1.2, -18), body='Fat')
soldier('b_3', vest=VEST, vest_paint=GREEN, hat=M1, hat_paint=[GREEN], skin=3, gun=TEX + 'Things/Item/Equipment/WeaponMelee/ROCA/Melee_Weeder', gun_at=(.05, -.16, 1.15, 0), body='Hulk')
soldier('b_4', vest=VEST, vest_paint=GREEN, hat=M1, hat_paint=[GREEN], skin=1, back=(radio, 0, .12, 1.5), gun=G('T65'), gun_at=(.34, 0, 1.05, 52), body='Thin')
soldier('b_5', vest=VEST, vest_paint=GREEN, hat=M1, hat_paint=[GREEN], skin=4, gun=TEX + 'Things/Weapon/ROCA_AntiArmor/Javelin_Launcher', gun_at=(0, -.2, 1.3, -12), body='Female')
# Parade: no weapons, and the officer who faces them
soldier('p_rank', hat=['FieldCap/FieldCap'], hat_paint=['camo'], skin=1)
soldier('p_rank2', hat=[H], hat_paint=['camo'], skin=3)
soldier('p_rank3', hat=[H], hat_paint=['camo'], skin=2, body='Female')


def machine(name, tex, cells, gun=None, gun_cells=1, at=(0, 0), paint=GREEN, gun2=None, mask=True, behind=None):
    """at: centre of the gun in px of the 512 px body picture = 256 + dataEast offset / cells * 512. behind: a gun under the body."""
    c = Image.new('RGBA', (2200, 2200))
    if behind: put(c, load(behind[0]), (behind[2][0] - 256) / 512 * cells, (256 - behind[2][1]) / 512 * cells, behind[1])
    put(c, tint(MECH + tex, paint, 512, mask), 0, 0, cells)
    for g, size, (x, y) in [(gun, gun_cells, at)] + ([gun2] if gun2 else []):
        if g: put(c, g if isinstance(g, Image.Image) else load(g), (x - 256) / 512 * cells, (256 - y) / 512 * cells, size)
    save(name, c)


cannon = tint(G('ZPL94'), GREEN, mask=False)
turret = tint(G('ElephantTurret'), GREEN)
lmg = (G('RemoteLMG'), 1.5, (439, 285))        # the walker's second gun, turns on a pivot at 40 %
for i, paint in (('', GREEN),):
    machine('m_type59' + i, 'Type59Mech_east', 3.7, cannon, 3.2, (300, 313), paint, (G('Type54AA'), 2.0, (353, 209)))
    machine('m_walker' + i, 'ArmouredWalker_east', 3.5, G('LightRapidGun'), 2.4, (272, 300), paint, behind=lmg)
    machine('m_walker_rr' + i, 'ArmouredWalker_east', 3.5, G('RecoillessGun'), 2.4, (262, 282), paint, behind=lmg)
    machine('m_carrier' + i, 'Elephant_east', 2.0, turret, 2.0, (276, 225), paint)
    machine('m_command' + i, 'FieldCommandVehicle_east', 3.2, turret, 2.0, (352, 229), paint)
    machine('m_mgwalker' + i, 'MGWalker_east', 1.75, G('T91MG'), 1.05, (272, 236), paint)
    machine('m_dog' + i, 'LightDogge_east', 1.2, paint=paint)
machine('m_type59_s', 'Type59Mech_south', 3.7, paint=GREEN)
machine('m_walker_s', 'ArmouredWalker_south', 3.5, paint=GREEN)


def synthroid(name, gun, gun_at):
    c = Image.new('RGBA', (1400, 1400))
    put(c, tint(MECH + 'PLANSynthroid_south', GREEN, 512)); put(c, tint(MECH + 'PLANSynthroidHead_south', GREEN, 512), 0, .34)
    put(c, load(gun), *gun_at); save(name, c)


synthroid('m_synth', G('XT68'), (.28, -.05, 1.1, 0))
synthroid('m_synth_sniper', G('XT98'), (0, -.22, 1.25, -20))

# The Avenger: interior, pilot, front, modules (drawn at 2.4 cells for 512 px)
AV = WORN + 'Avenger/'
AVG = (106, 120, 104)


def avenger(name, modules=(), pilot=True, paint=AVG):
    c = Image.new('RGBA', (1600, 1600))
    put(c, tint(AV + 'Avenger_south', paint, 512), 0, 0, 2.4)
    if pilot:
        put(c, tint(WORN + 'BDU/BDU_Male_south', 'camo', 512), 0, .06)
        put(c, head(0), 0, .40); put(c, tint(WORN + H + '_south', 'camo', 512), 0, .40)
    front = load(AV + 'Avenger_Front_south', 512)
    a = np.asarray(front, float).copy(); m = np.asarray(load(AV + 'Avenger_southm', 512), float)[..., :1] / 255
    a[..., :3] *= m * np.array(paint) / 255 + 1 - m
    put(c, Image.fromarray(a.clip(0, 255).astype('uint8'), 'RGBA'), 0, 0, 2.4)
    for n in modules:
        p = tint(AV + n + '_south', paint, mask=False)
        put(c, p, 0, 0, 2.4 * p.width / 512)
    save(name, c)


avenger('a_full', ('LoaderArm_Near', 'RocketPod', 'Autocannon'))
avenger('a_ad', ('LoaderArm_Near', 'AirDefense_Near'))
avenger('a_jav', ('LoaderArm_Near', 'Javelin'))
for n in ('AirDefense', 'Autocannon', 'Javelin', 'LoaderArm', 'RocketPod'): save('a_icon_' + n, tint(AV + n + '_Icon', AVG, mask=False))

# Single pictures
for f in glob.glob(GUNS + 'Gun_*.png') + glob.glob(TEX + 'Things/Item/Equipment/WeaponMelee/ROCA/*.png') + glob.glob(TEX + 'Things/Weapon/ROCA_AntiArmor/*.png') + glob.glob(TEX + 'Things/Item/Special/ROCA/*.png'):
    if not f.endswith('_m.png'): save('i_' + os.path.basename(f)[:-4], load(f))
SEC = TEX + 'Things/Building/Security/ROCA/'
for n in ('Mortar81_Icon', 'Radar_SearchIcon', 'T91GMG_Icon', 'TOW_IconMenu', 'T74_Gun'): save('i_' + n, load(SEC + n))
MISC = TEX + 'Things/Building/Misc/ROCA/'
for f in glob.glob(MISC + '*.png') + glob.glob(MISC + 'Crates/*_south.png') + glob.glob(MISC + 'Pallets/*.png') + glob.glob(MISC + 'Signs/*.png'): save('o_' + os.path.basename(f)[:-4], load(f))
for n, paint in (('blue', (74, 98, 122)), ('rust', (140, 84, 62)), ('green', GREEN)):
    for side in ('east', 'south'):
        i = load(MISC + 'Containers/Container_Medium_' + side); t = tint(MISC + 'Containers/Container_Medium_' + side, paint, mask=True); save('o_Container_%s_%s' % (n, side), t)
for n in ('ChiangStatue_south', 'ChiangMemorial_south'): save('o_' + n, tint(TEX + 'Things/Building/Art/ROCA/' + n, (148, 110, 70)))
save('o_LivingBronze', vanilla(TEX + 'Things/Pawn/Entity/ROCA/LivingBronze_south.png', 1536, (164, 122, 78)))
for f in glob.glob(TEX + 'UI/ROCA_UnitSymbols/*.png') + glob.glob(TEX + 'UI/Commands/ROCA/*.png') + glob.glob(TEX + 'UI/Abilities/ROCA/*.png'): save('u_' + os.path.basename(f)[:-4], load(f))


# Rank insignia, the shapes of ROCAInsignia.cs
GOLD = (219, 184, 82, 255)


def star(d, x, y, r): d.polygon([(x + r * (.95 if i % 2 == 0 else .38) * cos(pi / 2 + i * pi / 5), y - r * (.95 if i % 2 == 0 else .38) * sin(pi / 2 + i * pi / 5)) for i in range(10)], fill=GOLD)
def blossom(d, x, y, r):
    dot = lambda cx, cy, q, f: d.ellipse((cx - q, cy - q, cx + q, cy + q), fill=f)
    for k in range(5): dot(x + .55 * r * cos(pi / 2 + k * .4 * pi), y - .55 * r * sin(pi / 2 + k * .4 * pi), .4 * r, GOLD)
    dot(x, y, .42 * r, GOLD); dot(x, y, .22 * r, (56, 66, 41, 255)); dot(x, y, .13 * r, GOLD)


def insignia(name, stars=0, blossoms=0, chevrons=0, rockers=0, bars=0):
    W, T = 480, 560
    i = Image.new('RGBA', (W, T)); d = ImageDraw.Draw(i)
    d.rounded_rectangle((0, 0, W - 1, T - 1), 44, fill=(0, 0, 0, 255)); d.rounded_rectangle((16, 16, W - 17, T - 17), 32, fill=(56, 66, 41, 255))
    n = stars or blossoms; r = 52 if n > 3 else 74
    h = (2 * r if n else 0) + chevrons * 78 + rockers * 44 + bars * 62
    y = (T - h) / 2
    for k in range(n): (star if stars else blossom)(d, W / 2 + (k - (n - 1) / 2) * r * (1.7 if n > 2 else 2.1), y + r, r)
    if n: y += 2 * r + 24
    for k in range(chevrons): d.polygon([(70, y + 110), (W / 2, y + 20), (W - 70, y + 110), (W - 70, y + 64), (W / 2, y - 26), (70, y + 64)], fill=GOLD); y += 78
    if chevrons: y += 46
    for k in range(rockers): d.rectangle((70, y, W - 70, y + 24), fill=GOLD); y += 44
    for k in range(bars): d.rectangle((90, y + 8, W - 90, y + 46), fill=GOLD); y += 62
    i.resize((W // 2, T // 2), Image.LANCZOS).save('%s/r_%s.png' % (OUT, name))


for n, kw in {'pvt': dict(bars=1), 'cpl': dict(chevrons=1), 'sfc': dict(chevrons=3, rockers=1), 'lt': dict(blossoms=1, bars=1), 'maj': dict(blossoms=1, bars=2), 'gen': dict(stars=4)}.items(): insignia(n, **kw)

# Vanilla ground, plants, sandbags and effects
def ground(name, tex, light=1, w=1680, h=945, size=1024):
    i = Image.open(VAN + tex + '.png').convert('RGB').resize((size, size), Image.LANCZOS)
    a = np.tile(np.asarray(i, float), (h // size + 1, w // size + 1, 1))[:h, :w] * light
    Image.fromarray(a.clip(0, 255).astype('uint8')).save('%s/g_%s.png' % (OUT, name), compress_level=1)


ground('dirt', 'Soil', 1.05); ground('sand', 'Sand', 1.12); ground('grey', 'Concrete', .56, size=512); ground('dark', 'Gravel', 1)
a = np.asarray(Image.open(OUT + '/g_dark.png'), float).mean(-1, keepdims=True) / 80
Image.fromarray((a * np.array((44, 51, 62))).clip(0, 255).astype('uint8')).save(OUT + '/g_dark.png')
s = np.asarray(Image.open(VAN + 'SmokeTiled.png').convert('L').resize((945, 945), Image.BICUBIC), float)
s = np.tile(s, (1, 2))[:, :1680]
Image.fromarray(np.dstack([np.full(s.shape, v) for v in (205, 198, 188)] + [((s - 90) * 1.5).clip(0, 255)]).astype('uint8'), 'RGBA').save(OUT + '/g_smoke.png')
for n in ('TreePineA', 'TreeOakA', 'TreePoplarA', 'BushA', 'BushB', 'GrassA', 'BurnedTreeA', 'StoneChunks', 'FireA', 'FireB', 'BlastFlame', 'ShipChunkA', 'CommsConsole_south'): save('v_' + n, vanilla(n, 512))
for n in ('Smoke', 'DustPuff'): save('v_' + n, Image.open(VAN + n + '.png').convert('RGBA').resize((512, 512), Image.BICUBIC))
dog = vanilla('Husky_south', 512); save('v_Husky', dog)
atlas = Image.open(VAN + 'Sandbags_Atlas.png').convert('RGBA').resize((2048, 2048), Image.BICUBIC)
bags = Image.new('RGBA', (384 * 5, 384))
for k, link in enumerate((2, 10, 10, 10, 8)):       # linked to the east, both sides, the west
    c, r = link % 4, 3 - link // 4
    bags.paste(atlas.crop((c * 512 + 64, r * 512 + 64, c * 512 + 448, r * 512 + 448)), (384 * k, 0))
b = np.asarray(bags, float).copy(); b[..., :3] *= np.array((150, 134, 100)) / 255
save('v_Sandbags', Image.fromarray(b.astype('uint8'), 'RGBA'))
POOL.shutdown()
print(len(os.listdir(OUT)), 'pictures')
