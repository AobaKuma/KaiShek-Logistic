"""Cuts the sheets of the worn-clothes scripts (Krita/<name>_sheet.png and its mask) into the mod's pictures.

    python apparel_slice.py coverall|flight|helmets|hazmat [sheet folder] [Things folder]
"""
import os, sys
from PIL import Image, ImageChops, ImageFilter

HERE = os.path.dirname(os.path.abspath(__file__))
SIDES = ('south', 'east', 'north')
def bodies(name): return [(c, r, '%s/%s_%s_%s' % (name, name, body, side), 'm') for c, body in enumerate(('Male', 'Female', 'Thin', 'Fat', 'Hulk')) for r, side in enumerate(SIDES)] + [(0, 3, '%s/%s' % (name, name), '_m')]
def head(name, col, row, folder='FlightHelmet'): return [(col + i, row, '%s/%s_%s' % (folder, name, side), 'm') for i, side in enumerate(SIDES)] + [(col, row, '%s/%s' % (folder, name), '_m')]
# column, row, picture, ending of its mask
SHEETS = {'coverall': ('Coverall', bodies('Coverall')),
          'flight': ('Flight', bodies('FlightSuit') + head('FlightHelmet', 1, 3) + head('FlightHelmetOxygen', 1, 4)),
          'hazmat': ('Hazmat', bodies('HazmatSuit') + [(1, 3, 'HazmatSuit/HazmatHood_south', ''), (2, 3, 'HazmatSuit/HazmatHood_east', ''),
                                                     (3, 3, 'HazmatSuit/HazmatGlass_south', ''), (4, 3, 'HazmatSuit/HazmatGlass_east', '')]),   # one colour: no masks
          'helmets': ('Helmets', head('M1Helmet', 0, 0, 'M1Helmet') + head('HelmetPASGT', 0, 1, 'HelmetPASGT'))}

name, cells = SHEETS[sys.argv[1]]
src = sys.argv[2] if len(sys.argv) > 2 else HERE + '/Krita'
out = (sys.argv[3] if len(sys.argv) > 3 else HERE + '/../../Textures/Things') + '/Pawn/Humanlike/Apparel/ROCA/'
sheet, mask = (Image.open(f).convert('RGBA') if os.path.exists(f) else None for f in ('%s/%s_sheet%s.png' % (src, name, s) for s in ('', '_m')))
if name == 'Flight':   # paint one pixel into the gear: a rim painted by half shows as a grey line
    red, *rest = mask.split()
    mask = Image.merge('RGBA', (red.filter(ImageFilter.MaxFilter(3)), *rest))
if name == 'Hazmat':     # the windows are holes: the glass is a picture of its own
    glass = Image.open('%s/%s_sheet_glass.png' % (src, name)).convert('RGBA')
    sheet.putalpha(Image.composite(glass.convert('L'), sheet.getchannel('A'), glass.getchannel('A')))
if name == 'Flight':     # the visor: solid on the item, cut out of the worn pictures, the glass and the shell's lining on their own
    glass, window, lining = (Image.open('%s/Flight_sheet_%s.png' % (src, s)).convert('RGBA') for s in ('glass', 'window', 'lining'))
    clear = sheet.copy(); clear.putalpha(ImageChops.subtract(sheet.getchannel('A'), window.getchannel('A')))
    parts = {'FlightGlass_%s': (glass, 3), 'FlightGlassOxygen_%s': (glass, 4), 'FlightLining_%s': (lining, 3)}
    parts = [(1 + i, row, 'FlightHelmet/' + n % side, '', im) for n, (im, row) in parts.items() for i, side in enumerate(SIDES[:2])]
    cells = [(c, r, p, m, clear if p.startswith('FlightHelmet/') and p.endswith(SIDES[:2]) else sheet) for c, r, p, m in cells] + parts
for c, r, path, m, *own in cells:
    area = (c * 512, r * 512, c * 512 + 512, r * 512 + 512)
    os.makedirs(os.path.dirname(out + path), exist_ok=True)
    (own[0] if own else sheet).crop(area).save(out + path + '.png', optimize=True)
    if mask and m: mask.crop(area).save(out + path + m + '.png', optimize=True)
print(len(cells), 'pictures')
