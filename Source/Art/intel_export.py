"""Writes the pictures of the order of battle and of the fire control module from their .kra, which the author has edited by hand: those files
are the only source. Save them in Krita, then run this. The cipher key still comes from krita_intel.py."""
import io
import os
import zipfile
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
for name in ('Intel_OrderOfBattle', 'Intel_FireControl'):
    picture = Image.open(io.BytesIO(zipfile.ZipFile(os.path.join(HERE, 'Krita', name + '.kra')).read('mergedimage.png'))).convert('RGBA')
    clean = Image.new('RGBA', picture.size)      # clear pixels black, not white: otherwise a pale rim shows when the game scales it down
    clean.paste(picture, mask=picture.getchannel('A').point(lambda a: 255 if a else 0))
    clean.save(os.path.join(HERE, '..', '..', 'Textures', 'Things', 'Item', 'Special', 'ROCA', name + '.png'))
