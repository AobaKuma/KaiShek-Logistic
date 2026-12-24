"""Cuts the sheets of krita_containers.py into Textures/Things/Building/Misc/ROCA/Containers/Container_Medium_<side>.png and the paint
masks beside them (_<side>m.png). A picture covers the footprint plus half a cell on every side, so drawSize is the size + 1."""
import os
from PIL import Image
HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, '../../Textures/Things/Building/Misc/ROCA/Containers')
SLOT, CELL = 512, 128
os.makedirs(OUT, exist_ok=True)
sheet, mask = (Image.open(os.path.join(HERE, 'Krita', 'Containers_%s.png' % n)).convert('RGBA') for n in ('sheet', 'mask'))
for col, side in enumerate(('south', 'east', 'north')):
    w, h = (4 * CELL, 3 * CELL) if side == 'east' else (3 * CELL, 4 * CELL)
    x, y = col * SLOT + (SLOT - w) // 2, (SLOT - h) // 2
    l, t, r, b = sheet.crop((col * SLOT, 0, (col + 1) * SLOT, SLOT)).getbbox()
    assert l >= (SLOT - w) // 2 and t >= y and r <= (SLOT + w) // 2 and b <= y + h, (side, l, t, r, b)
    sheet.crop((x, y, x + w, y + h)).save(os.path.join(OUT, 'Container_Medium_%s.png' % side))
    mask.crop((x, y, x + w, y + h)).convert('RGB').save(os.path.join(OUT, 'Container_Medium_%sm.png' % side))
    print(side, (l, t, r, b), 'of', (w, h))
