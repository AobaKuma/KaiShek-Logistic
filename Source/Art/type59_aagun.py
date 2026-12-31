"""Roof machine gun of the Type 59: python type59_aagun.py [output file]

Reads the author's Krita/Mech_Gun_Type54AA.kra without changing it and writes Krita's own merged picture, 512 px, muzzle to the right.
The gun turns about the centre of the canvas, so keep it in place when editing. Save the .kra in Krita first, then run this."""
import io
import os
import sys
import zipfile
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = sys.argv[1] if len(sys.argv) > 1 else os.path.join(HERE, '../../Textures/Things/Item/Equipment/WeaponRanged/ROCA/Gun_Type54AA.png')
with zipfile.ZipFile(os.path.join(HERE, 'Krita', 'Mech_Gun_Type54AA.kra')) as z:
    picture = Image.open(io.BytesIO(z.read('mergedimage.png'))).convert('RGBA')
if picture.size != (512, 512): raise SystemExit('expected a 512 px canvas, got %dx%d' % picture.size)
clean = Image.new('RGBA', picture.size, (0, 0, 0, 0))
clean.paste(picture, (0, 0), picture.getchannel('A').point(lambda v: 255 if v else 0))    # colour left in fully clear pixels would bleed into the edge when scaled
clean.save(OUT, optimize=True)
print(os.path.normpath(OUT), picture.getbbox())
