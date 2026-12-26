"""Cuts the author's Source/sign.kra (four signs in a 2x2 grid) into Textures/Things/Building/Misc/ROCA/Signs/FireDivision_1..4.png
and makes the blank FireDivision_0.png. The signs are flattened to fit the south face of a wall, which is 0.34 cells high, and have
no black edge: they are painted flat on the wall. The .kra itself is only read.
Save sign.kra in Krita, then: python sign_slice.py [output folder]"""
import io, os, sys, zipfile
from PIL import Image
HERE = os.path.dirname(os.path.abspath(__file__))
OUT = sys.argv[1] if len(sys.argv) > 1 else os.path.join(HERE, '../../Textures/Things/Building/Misc/ROCA/Signs')
SIZE = 128        # pixels of the picture
CELLS = 0.55      # cells it covers: the def's drawSize
HEIGHT = 0.31     # height of every sign, in cells
FLATTEN = 0.7     # height against width, compared with the drawing
BLANK = (142, 139, 130)

with zipfile.ZipFile(os.path.join(HERE, '../sign.kra')) as z:
    sheet = Image.open(io.BytesIO(z.read('mergedimage.png'))).convert('RGBA')
half = sheet.width // 2
signs = {}
for i in range(4):
    x, y = i % 2 * half, i // 2 * half
    cut = sheet.crop((x, y, x + half, y + half))
    signs[i + 1] = cut.crop(cut.getbbox())
# Blank: the square plate without a number, in grey, so that it does not look like a division.
signs[0] = Image.new('RGBA', signs[2].size, BLANK + (255,))

os.makedirs(OUT, exist_ok=True)
for i, sign in signs.items():
    h = round(HEIGHT / CELLS * SIZE)
    w = round(h / FLATTEN * sign.width / sign.height)
    assert w <= SIZE - 4, (i, w)
    small = sign.resize((w, h), Image.LANCZOS)
    # The clear pixels carry the colour of the plate: black ones would show as a dark rim when the game scales the picture.
    plate = max((c for c in sign.getcolors(1 << 20) if c[1][3] == 255), key=lambda c: c[0])[1][:3]
    picture = Image.new('RGBA', (SIZE, SIZE), plate + (0,))
    at = ((SIZE - w) // 2, (SIZE - h) // 2)
    alpha = Image.new('L', (SIZE, SIZE))
    alpha.paste(small.getchannel('A'), at)
    opaque = Image.new('RGBA', (w, h), plate + (255,))
    opaque.alpha_composite(small)
    picture.paste(opaque, at)
    picture.putalpha(alpha)
    picture.save(os.path.join(OUT, 'FireDivision_%d.png' % i))
print('done')
