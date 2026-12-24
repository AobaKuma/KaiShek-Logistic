# Splits TOW/reference.png into the layers that krita_tow.py assembles: outline, fixed colours, paintable parts (grey) and the paint mask.
# Run from Source/Art with Python + Pillow + NumPy.
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

PIVOT, HALF, SIZE = (412, 735), 700, 1024   # the mount sits at the texture centre, so the launcher turns on its tripod

src = Image.open('TOW/reference.png').convert('RGB')
W, H = src.size
rgb = np.asarray(src).astype(float)
lum = rgb.mean(2)

# Background: everything reachable from the border before the black outline. Its grey edge becomes the outline's alpha.
work = Image.fromarray((lum > 24).astype('uint8') * 255).copy()
for corner in ((0, 0), (W - 1, 0), (0, H - 1), (W - 1, H - 1)):
    if work.getpixel(corner) == 255:
        ImageDraw.floodfill(work, corner, 128)
background = np.asarray(work) == 128
alpha = np.where(background, 255 - lum, 255)

# Paintable: the beige parts, not the yellow bands, the grey metal or the dark brown eyepiece.
warm = rgb[..., 0] - rgb[..., 2]
beige = (warm > 14) & (warm < 62) & (lum > 112) & ~background
beige = np.asarray(Image.fromarray(beige.astype('uint8') * 255).filter(ImageFilter.MaxFilter(3)).filter(ImageFilter.MinFilter(3))) > 0
mask = np.asarray(Image.fromarray(beige.astype('uint8') * 255).filter(ImageFilter.GaussianBlur(0.8))).astype(float)
# Take in the soft edge towards the black outline and the dark container, or a beige line would stay unpainted.
edge = np.asarray(Image.fromarray(beige.astype('uint8') * 255).filter(ImageFilter.MaxFilter(5))) > 0
mask = np.where(edge & (warm > 4) & (warm < 62) & ~background, 255, mask)
grey = np.clip(lum * 250 / np.percentile(lum[beige], 97), 0, 255)


def out(name, color, a):
    layer = Image.fromarray(np.dstack([color, a]).clip(0, 255).astype('uint8'), 'RGBA')
    canvas = Image.new('RGBA', (HALF * 2, HALF * 2))
    canvas.paste(layer, (HALF - PIVOT[0], HALF - PIVOT[1]))
    # The muzzle points right, like every turret gun texture.
    canvas.rotate(-90).resize((SIZE, SIZE), Image.LANCZOS).save('TOW/%s.png' % name)


fixed = np.where(background[..., None], 0, rgb)
out('fixed', fixed, alpha)
out('paintable', np.repeat(grey[..., None], 3, 2), np.minimum(mask, alpha))
out('mask', np.dstack([np.full((H, W), 255.0), np.zeros((H, W)), np.zeros((H, W))]), np.minimum(mask, alpha))
