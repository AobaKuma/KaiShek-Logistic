"""Cuts the sheets of krita_pallets.py and krita_pallets_plastic.py into Textures/Things/Building/Misc/ROCA/Pallets/<Name>_<side>.png.
A picture covers the footprint plus half a cell on every side, so drawSize is the size + 1. West mirrors east.
Name sheets to cut only those: pallets_slice.py Pallets_Plastic"""
import os
import sys
from PIL import Image
HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, '../../Textures/Things/Building/Misc/ROCA/Pallets')
SLOT, CELL = 512, 128
SHEETS = {
    'Pallets': {'Pallet_Small': (1, 2), 'Pallet_Medium': (2, 2), 'Pallet_Large': (3, 2), 'PalletJack': (1, 2)},
    'Pallets_Plastic': {'PalletPlastic_Small': (1, 2), 'PalletPlastic_Medium': (2, 2), 'PalletPlastic_Large': (3, 2)},
}
os.makedirs(OUT, exist_ok=True)
for name_of_sheet in sys.argv[1:] or SHEETS:
    sheet = Image.open(os.path.join(HERE, 'Krita', name_of_sheet + '_sheet.png')).convert('RGBA')
    for row, (name, (a, b)) in enumerate(SHEETS[name_of_sheet].items()):
        for col, side in enumerate(('south', 'east', 'north')):
            w, h = ((b, a) if side == 'east' else (a, b))
            w, h = (w + 1) * CELL, (h + 1) * CELL
            slot = sheet.crop((col * SLOT, row * SLOT, (col + 1) * SLOT, (row + 1) * SLOT))
            x, y = (SLOT - w) // 2, (SLOT - h) // 2
            l, t, r, bt = slot.getbbox()
            assert l >= x and t >= y and r <= x + w and bt <= y + h, (name, side, slot.getbbox())
            slot.crop((x, y, x + w, y + h)).save(os.path.join(OUT, '%s_%s.png' % (name, side)))
            print(name, side, (l - x, t - y, r - x, bt - y), 'of', (w, h))
