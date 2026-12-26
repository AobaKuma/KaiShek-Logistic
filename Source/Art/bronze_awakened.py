"""Pictures of the living bronze (Anomaly) that are made from the drawn ones. Run after krita_statues.py, from anywhere:

    python Source/Art/bronze_awakened.py [texture root to read and write, default Textures]

- ChiangAwakening.png / _m.png: the great bronze that falls from the sky. Vanilla's activity shader (CutoutComplexBlend) does not tint by
  mask: the picture carries its own colours, and the mask's alpha says where red light shows as activity rises: the eyes.
- LivingBronzeAlly_*: the same bronzes with blue eyes, for the ones the player calls. Masks are shared.
- UI/Commands/ROCA_CallBronze, UI/CodexEntries/ROCA_LivingBronze."""
import colorsys, json, os, sys
from PIL import Image, ImageDraw
import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
TEX = sys.argv[1] if len(sys.argv) > 1 else os.path.join(HERE, '..', '..', 'Textures')
ART, PAWN, UI = (os.path.join(TEX, *p) for p in (('Things', 'Building', 'Art', 'ROCA'), ('Things', 'Pawn', 'Entity', 'ROCA'), ('UI',)))
BRONZE = np.array([130, 98, 74]) / 255.
O = json.load(open(os.path.join(HERE, 'statue_outlines.json')))
SEAT, HEAD_Y, LEFT = 2.3139, -26.3 - 7 * 2.3139, 512 - 127 * 2.3139      # as in krita_statues.py


def load(*p): return np.array(Image.open(os.path.join(*p)).convert('RGBA')).astype(float)
def tint(rgba, mask):
    m = mask[..., 0:1] / 255.
    out = rgba.copy(); out[..., :3] *= 1 - m + m * BRONZE
    return out
def write(a, *p):
    path = os.path.join(*p); os.makedirs(os.path.dirname(path), exist_ok=True)
    (a if isinstance(a, Image.Image) else Image.fromarray(np.clip(a, 0, 255).astype('uint8'), 'RGBA')).save(path)


def awakening():
    write(tint(load(ART, 'ChiangMemorial_south.png'), load(ART, 'ChiangMemorial_southm.png')), ART, 'ChiangAwakening.png')
    s = 4
    light = Image.new('L', (1024 * s, 1024 * s), 0); d = ImageDraw.Draw(light)
    for e in ('left', 'right'): d.polygon([((LEFT + x * SEAT) * s, (HEAD_Y + y * SEAT) * s) for x, y in O['eye_' + e]], fill=255)
    light = light.resize((1024, 1024), Image.LANCZOS)
    m = Image.new('RGBA', (1024, 1024), (255, 255, 255, 0)); m.putalpha(light)
    write(m, ART, 'ChiangAwakening_m.png')


def ally(name, sides):
    for side in sides:
        a = load(PAWN, '%s_%s.png' % (name, side))
        r, g, b = a[..., 0], a[..., 1], a[..., 2]
        glow = (a[..., 3] > 0) & (r - np.minimum(g, b) > 24)                              # the rest of the picture is grey
        for y, x in zip(*np.nonzero(glow)):
            h, l, sat = colorsys.rgb_to_hls(*(a[y, x, :3] / 255.))
            a[y, x, :3] = np.array(colorsys.hls_to_rgb(.56, min(1, l * 1.12), sat * .95)) * 255
        write(a, PAWN, '%sAlly_%s.png' % (name, side))


def head_icon(name, size, pad, *out):
    a = Image.fromarray(tint(load(PAWN, name + '_south.png'), load(PAWN, name.replace('Ally', '') + 'Mask_south.png')).astype('uint8'), 'RGBA')
    x0, y0, x1, _ = a.getbbox(); side = x1 - x0
    a = a.crop((x0, y0, x1, y0 + side)).resize((size - 2 * pad,) * 2, Image.LANCZOS)
    im = Image.new('RGBA', (size, size), (0, 0, 0, 0)); im.paste(a, (pad, pad))
    write(im, UI, *out)


awakening()
ally('LivingBronze', ('south', 'east', 'north', 'west'))
head_icon('LivingBronzeAlly', 128, 8, 'Commands', 'ROCA_CallBronze.png')
head_icon('LivingBronze', 128, 8, 'CodexEntries', 'ROCA_LivingBronze.png')
# shown in the codex until the entity is discovered
a = load(UI, 'CodexEntries', 'ROCA_LivingBronze.png'); a[..., :3] = 0
write(a, UI, 'CodexEntries', 'ROCA_LivingBronze_Silhouette.png')
