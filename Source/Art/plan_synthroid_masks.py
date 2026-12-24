"""Paint masks for PLANSynthroid and PLANSynthroidHead: the light armour takes the paint colour, joints, suit and visor keep their own.
Run again after the pictures change: python plan_synthroid_masks.py"""
import os
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
TEX = os.path.join(HERE, '../../Textures/Things/Pawn/Mechanoid/ROCA/')
DARK, LIGHT = 100, 130   # everything below DARK keeps its colour, everything above LIGHT is armour; edge pixels lie between

for name in ('PLANSynthroid', 'PLANSynthroidHead'):
    for side in ('south', 'east', 'north'):
        pic = Image.open(TEX + name + '_' + side + '.png').convert('RGBA')
        solid = pic.getchannel('A').point(lambda v: 255 if v > 127 else 0)
        light = pic.convert('RGB').convert('L').point(lambda v: max(0, min(255, (v - DARK) * 255 // (LIGHT - DARK))))
        paint = Image.composite(light, Image.new('L', pic.size), solid)
        none = Image.new('L', pic.size)
        mask = Image.merge('RGBA', (paint, none, none, Image.new('L', pic.size, 255)))
        mask.save(TEX + name + '_' + side + 'm.png')
        print(name, side, 'painted %.0f%%' % (100 * paint.histogram()[255] / solid.histogram()[255]))
