"""Cuts the cockpit opening out of the Avenger frame: Avenger_<side>.png -> Avenger_Front_<side>.png.

The game draws the whole frame behind the pilot (its cockpit is the inside) and Avenger_Front over the pilot.
From behind the cockpit is closed, so Avenger_Front_north is the whole picture.
Run again after changing Avenger_<side>.png:  python Source/Art/avenger_cockpit.py"""
import os
from PIL import Image, ImageDraw, ImageChops

DIR = os.path.join(os.path.dirname(os.path.abspath(__file__)), '../../Textures/Things/Pawn/Humanlike/Apparel/ROCA/Avenger')
OPENING = {  # px on the 512 picture; the south one leaves the instrument box standing in front of the pilot
    'south': [(166, 120), (342, 120), (342, 263), (294, 263), (294, 252), (214, 252), (214, 263), (166, 263)],
    'east': [(239, 83), (257, 83), (397, 133), (397, 245), (257, 195), (239, 195)],
    'north': None,
}
for side, shape in OPENING.items():
    img = Image.open(os.path.join(DIR, 'Avenger_%s.png' % side)).convert('RGBA')
    if shape:
        S = 4
        hole = Image.new('L', (img.width * S, img.height * S), 255)
        ImageDraw.Draw(hole).polygon([(x * S, y * S) for x, y in shape], fill=0)
        img.putalpha(ImageChops.multiply(img.getchannel('A'), hole.resize(img.size, Image.LANCZOS)))
    img.save(os.path.join(DIR, 'Avenger_Front_%s.png' % side), optimize=True)
