"""Avenger module pictures from the artist's Avenger_Module.kra (2304x768: south, north, east cells of 768).

1. In Krita, on a COPY of the file: show one top-level node at a time and export the canvas as L00.png, L01.png ... (bottom node
   first), so the layer styles (outlines) are rendered.
2. python avenger_modules.py <folder with the L*.png>

The frame picture is the middle 512 px of a cell, drawn 2.4 cells wide, so a whole 768 px cell drawn 3.6 wide lines up with it.
_Near is drawn over the frame, _Far behind it (side view only). The west view mirrors the east one, except for the Javelin,
which sits on the left shoulder only."""
import os, sys
from PIL import Image, ImageOps

SRC = sys.argv[1]
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), '../../Textures/Things/Pawn/Humanlike/Apparel/ROCA/Avenger')
CELL = 768
CENTER = {0: 382, 1: 384}  # the frame's own middle, south and north

def cell(layer, column):
    return Image.open(os.path.join(SRC, 'L%02d.png' % layer)).convert('RGBA').crop((column * CELL, 0, (column + 1) * CELL, CELL))
def both_sides(img, column):
    """The file draws one loading arm; the module has two."""
    mirrored = Image.new('RGBA', img.size)
    mirrored.paste(ImageOps.mirror(img), (2 * CENTER[column] - CELL, 0))
    return Image.alpha_composite(img, mirrored)
def save(img, name): img.save(os.path.join(OUT, name + '.png'), optimize=True)
def icon(img, name, box=None):
    img = img.crop(box or img.getbbox()); img = img.crop(img.getbbox())
    side = max(img.size) + 8
    out = Image.new('RGBA', (side, side))
    out.paste(img, ((side - img.width) // 2, (side - img.height) // 2))
    save(out.resize((256, 256), Image.LANCZOS), name)

save(cell(8, 0), 'AirDefense_Near_south'); save(cell(9, 1), 'AirDefense_Near_north'); save(cell(7, 2), 'AirDefense_Near_east')
save(cell(2, 2), 'AirDefense_Far_east')
arm_s, arm_n = both_sides(cell(10, 0), 0), both_sides(cell(11, 1), 1)
save(arm_s, 'LoaderArm_Near_south'); save(arm_n, 'LoaderArm_Near_north'); save(cell(12, 2), 'LoaderArm_Near_east')
save(cell(3, 2), 'LoaderArm_Far_east')
save(cell(14, 0), 'Javelin_south'); save(cell(13, 1), 'Javelin_north'); save(cell(1, 2), 'Javelin_east')
save(ImageOps.mirror(cell(6, 2)), 'Javelin_west')
icon(cell(7, 2), 'AirDefense_Icon'); icon(cell(12, 2), 'LoaderArm_Icon'); icon(cell(14, 0), 'Javelin_Icon')
