"""The house style for weapon outlines: as wide in game as on vanilla guns (3 px of a 128 px picture, one cell wide), and no black lines inside.

    python outline_width.py <drawSize> <picture.png> [...]          measure
    python outline_width.py --set <drawSize> <picture.png> [...]    trim or widen the outline in place
    python outline_width.py --soft <drawSize> <picture.png> [...]   only turn black lines inside into a dark shade of the colours around them
    python outline_width.py --drawn [part of a name ...]            inner lines of the pictures drawn by the krita_*.py scripts; run after them,
                                                                    once and only for what was redrawn (a second pass changes pixels again)
    python outline_width.py --all                                   both, for every weapon in WEAPONS, from the pictures in WeaponOriginals

Width is the usual dark run inward from the silhouette. A mask (_m) needs no change.
"""
import os
import sys
import numpy as np
from PIL import Image

VANILLA = 3 / 128
HERE = os.path.dirname(os.path.abspath(__file__))
# pictures not shown at one cell: drawSize in the Defs
DRAW = {'Gun_ZPL94': 3.2, 'Gun_Type54AA': 2.0, 'Gun_T74': 1.25, 'Gun_T93K1': 1.25, 'Gun_Kestrel': 1.2, 'Gun_LowPressureCannon': 2.2, 'Gun_RecoillessGun': 2.4, 'Gun_LightRapidGun': 2.4, 'Gun_RemoteLMG': 1.5, 'Gun_ElephantTurret': 2}
A, S, B, G = 'Weapon/ROCA_AntiArmor/', '../../../_Fortified-Framework/1.7/Missiles/Textures/Things/Weapon/FFF_Stinger/', 'Building/Security/ROCA/', 'Item/Equipment/WeaponRanged/ROCA/'
DRAWN = {A + 'Javelin_Launcher': 1.4, A + 'Javelin_Round': 1.2, A + 'Javelin_Missile': 1.33, A + 'TOW_Missile': 1.2,
         G + 'Gun_M72Rocket': 1, G + 'Gun_Kestrel2': 1.2, S + 'Launcher': 1.33, S + 'Missile': 1.33, B + 'TOW_Gun': 2.4, B + 'TOW_Base': 1.6, B + 'TOW_Icon': 1.6}
DRAWN.update({x + 'Worn_' + side: 1.35 for x in (S, A + 'Javelin_') for side in ('north', 'south', 'east')})
KEEP_AREA = {G + 'Gun_Kestrel2': [(299, 284, 341, 308)]}  # black on purpose: the trigger guard
KEEP_INSIDE = {'Melee_SapperShovel'}  # its dark spots are real holes


def width(im):
    """The narrowest reading over several rotations: a slanted outline reads too wide along the pixel rows."""
    return min(_width(im.rotate(t, Image.BICUBIC, expand=True) if t else im) for t in range(0, 90, 15))


def _width(im):
    a = np.asarray(im).astype(int)
    solid, dark, runs = a[..., 3] > 127, a[..., :3].max(2) < 38, []
    for s, k in ((solid, dark), (solid.T, dark.T)):
        for r in range(s.shape[0]):
            for step in (1, -1):
                o, b = s[r][::step], k[r][::step]
                for i in np.flatnonzero(np.diff(np.r_[0, o.astype(int)]) == 1):
                    j = i
                    while j < len(o) and o[j] and b[j]: j += 1
                    if j < len(o) and o[j]: runs.append(j - i)
    return float(np.percentile(runs, 40)) if runs else 0.0


def _grow(mask, r, border):
    """The mask grown by a disk of radius r; border: whether the area beyond the canvas counts as part of it."""
    m = int(np.ceil(r)) + 1
    a = np.pad(mask, m, constant_values=border).astype(np.float32)
    y, x = np.mgrid[-m:m + 1, -m:m + 1]
    disk = np.zeros(a.shape, np.float32)
    disk[:2 * m + 1, :2 * m + 1] = x * x + y * y <= r * r + .01
    disk = np.roll(disk, (-m, -m), (0, 1))
    out = np.fft.irfft2(np.fft.rfft2(a) * np.fft.rfft2(disk), a.shape)
    return out[m:-m, m:-m] > .5


def adjust(im, px):
    """px > 0 widens with black, px < 0 trims; four times supersampled."""
    n, r = 4, abs(px) * 4
    big = im.resize((im.width * n, im.height * n), Image.BICUBIC)
    a = np.asarray(big).copy()
    solid = a[..., 3] > 127
    out = _grow(solid if px > 0 else ~solid, r, px < 0)
    if px > 0:
        a[~solid, :3] = 0
        a[..., 3] = np.where(out, 255, 0)
    else:
        a[..., 3] = np.where(out, 0, a[..., 3])
    return Image.fromarray(a, 'RGBA').resize(im.size, Image.BOX)


def _blur(a, sigma):
    h, w = a.shape[:2]
    k = np.exp(-2 * (np.pi * sigma) ** 2 * (np.fft.fftfreq(h)[:, None] ** 2 + np.fft.rfftfreq(w)[None] ** 2))
    return np.fft.irfft2(np.fft.rfft2(a, axes=(0, 1)) * (k if a.ndim == 2 else k[..., None]), (h, w), axes=(0, 1))


def soften(im, px, shade=.5):
    """Black further than px inside the silhouette becomes a dark shade of the colours around it; the outline itself stays black."""
    a = np.asarray(im).astype(float).copy()
    outside = a[..., 3] <= 127
    inside = sum(~_grow(outside, px + step, True) / 4 for step in (0, .5, 1, 1.5))  # a short ramp instead of a hard step
    lit = ((a[..., :3].max(2) >= 26) & (a[..., 3] > 200)).astype(float)
    colour, have = np.zeros(a.shape[:2] + (3,)), np.zeros(a.shape[:2])
    for sigma in (.006, .015, .04, .12):
        w = np.maximum(_blur(lit, sigma * im.width), 0)
        c = _blur(a[..., :3] * lit[..., None], sigma * im.width) / np.maximum(w, 1e-6)[..., None]
        use = np.clip(w * 8, 0, 1) * (1 - have)
        colour += c * use[..., None]
        have += use
    a[..., :3] = np.maximum(a[..., :3], np.clip(colour, 0, 255) * shade * inside[..., None])
    return Image.fromarray(np.clip(a + .5, 0, 255).astype('uint8'), 'RGBA')


def kept(out, im, areas):
    """Puts the areas (x0, y0, x1, y1) of im back: black that is meant to stay, such as a trigger guard."""
    out = out.copy()
    for area in areas: out.paste(im.crop([int(v) for v in area]), [int(v) for v in area[:2]])
    return out


def finish(im, name, draw=None):
    goal = VANILLA * im.width / (draw or DRAW.get(name, 1))
    for _ in range(3):
        gap = goal - width(im)
        if abs(gap) < .75: break
        im = adjust(im, gap)
    return im if name in KEEP_INSIDE else soften(im, goal)


def finish_file(name):
    """WeaponOriginals -> Textures."""
    im = Image.open(os.path.join(HERE, 'WeaponOriginals', name + '.png')).convert('RGBA')
    out = finish(im, name)
    kind = 'WeaponMelee' if name.startswith('Melee') else 'WeaponRanged'
    out.save(os.path.join(HERE, '../../Textures/Things/Item/Equipment', kind, 'ROCA', name + '.png'), optimize=True)
    a = np.asarray(out)[..., 3]
    clipped = max(a[0].max(), a[-1].max(), a[:, 0].max(), a[:, -1].max()) > 127
    return '%-24s %5.1f -> %5.1f px, goal %5.1f%s' % (name, width(im), width(out), VANILLA * im.width / DRAW.get(name, 1), '  touches the canvas edge' if clipped else '')


if __name__ == '__main__':
    args = sys.argv[1:]
    if args == ['--all']:
        from multiprocessing import Pool
        names = [f[:-4] for f in sorted(os.listdir(os.path.join(HERE, 'WeaponOriginals'))) if not f.endswith('_m.png')]
        with Pool(4) as pool:
            print('\n'.join(pool.imap(finish_file, names)))
        sys.exit()
    if args[:1] == ['--drawn']:
        for name, draw in DRAWN.items():
            if args[1:] and not any(part in name for part in args[1:]): continue
            p = os.path.join(HERE, '../../Textures/Things', name + '.png')
            im = Image.open(p).convert('RGBA')
            kept(soften(im, VANILLA * im.width / draw), im, KEEP_AREA.get(name, [])).save(p, optimize=True)
            print('%-52s %5.1f px, vanilla %5.1f px' % (name, width(im), VANILLA * im.width / draw))
        sys.exit()
    mode = args[0] if args[0].startswith('--') else ''
    draw, paths = float(args[bool(mode)]), args[bool(mode) + 1:]
    for p in paths:
        im = Image.open(p).convert('RGBA')
        w, goal = width(im), VANILLA * im.width / draw
        if mode == '--set' and abs(goal - w) >= .5:
            im = adjust(im, goal - w)
        elif mode == '--soft':
            im = soften(im, goal)
        if mode: im.save(p)
        print('%-28s %5.1f px, vanilla %5.1f px -> %.1f px' % (p.replace('\\', '/').split('/')[-1], w, goal, width(im)))
