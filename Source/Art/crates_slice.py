"""Cuts the sheets of krita_crates.py and krita_liquids.py into Textures/Things/Building/Misc/ROCA/Crates/<Kind>_<Size>_<side>.png.
A picture covers the crate's footprint plus half a cell on every side, so drawSize is the size + 1. West has its own picture: mirroring east would mirror the paint."""
import os
from PIL import Image
HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, '../../Textures/Things/Building/Misc/ROCA/Crates')
SLOT, CELL = 512, 128
SIZES = {'Tiny': (1, 1), 'Small': (1, 2), 'Medium': (2, 2), 'Large': (3, 2)}
KINDS = {'Cargo': 4, 'Ammo': 3, 'Gun': 3, 'Missile': 3, 'Instrument': 3, 'Fuel': 4, 'Chemical': 4}
os.makedirs(OUT, exist_ok=True)
for kind, rows in KINDS.items():
    sheet = Image.open(os.path.join(HERE, 'Krita', 'Crates_%s_sheet.png' % kind)).convert('RGBA')
    for row, (size, (a, b)) in enumerate(list(SIZES.items())[:rows]):
        for col, side in enumerate(('south', 'east', 'north', 'west')):
            w, h = ((b, a) if side in ('east', 'west') else (a, b))
            w, h = (w + 1) * CELL, (h + 1) * CELL
            slot = sheet.crop((col * SLOT, row * SLOT, (col + 1) * SLOT, (row + 1) * SLOT))
            x, y = (SLOT - w) // 2, (SLOT - h) // 2
            cut = slot.crop((x, y, x + w, y + h))
            l, t, r, bt = slot.getbbox()
            assert l >= x and t >= y and r <= x + w and bt <= y + h, (kind, size, side, slot.getbbox())
            cut.save(os.path.join(OUT, '%s_%s_%s.png' % (kind, size, side)))
print('done')
