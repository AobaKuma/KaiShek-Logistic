"""Cuts the sheets of the worn-clothes scripts (Krita/<name>_sheet.png and its mask) into the mod's pictures.

    python apparel_slice.py coverall|flight|helmets [sheet folder] [Things folder]
"""
import os, sys
from PIL import Image, ImageFilter

HERE = os.path.dirname(os.path.abspath(__file__))
SIDES = ('south', 'east', 'north')
def bodies(name): return [(c, r, '%s/%s_%s_%s' % (name, name, body, side), 'm') for c, body in enumerate(('Male', 'Female', 'Thin', 'Fat', 'Hulk')) for r, side in enumerate(SIDES)] + [(0, 3, '%s/%s' % (name, name), '_m')]
def head(name, col, row, folder='FlightHelmet'): return [(col + i, row, '%s/%s_%s' % (folder, name, side), 'm') for i, side in enumerate(SIDES)] + [(col, row, '%s/%s' % (folder, name), '_m')]
# column, row, picture, ending of its mask
SHEETS = {'coverall': ('Coverall', bodies('Coverall')),
          'flight': ('Flight', bodies('FlightSuit') + head('FlightHelmet', 1, 3) + head('FlightHelmetOxygen', 1, 4)),
          'helmets': ('Helmets', head('M1Helmet', 0, 0, 'M1Helmet') + head('HelmetPASGT', 0, 1, 'HelmetPASGT'))}

name, cells = SHEETS[sys.argv[1]]
src = sys.argv[2] if len(sys.argv) > 2 else HERE + '/Krita'
out = (sys.argv[3] if len(sys.argv) > 3 else HERE + '/../../Textures/Things') + '/Pawn/Humanlike/Apparel/ROCA/'
sheet, mask = (Image.open('%s/%s_sheet%s.png' % (src, name, s)).convert('RGBA') for s in ('', '_m'))
if name == 'Flight':   # paint one pixel into the gear: a rim painted by half shows as a grey line
    red, *rest = mask.split()
    mask = Image.merge('RGBA', (red.filter(ImageFilter.MaxFilter(3)), *rest))
for c, r, path, m in cells:
    area = (c * 512, r * 512, c * 512 + 512, r * 512 + 512)
    os.makedirs(os.path.dirname(out + path), exist_ok=True)
    sheet.crop(area).save(out + path + '.png', optimize=True)
    mask.crop(area).save(out + path + m + '.png', optimize=True)
print(len(cells), 'pictures')
