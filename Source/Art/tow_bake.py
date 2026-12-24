"""The TOW's menu icon in its default colour: menus draw it without paint, which would show it white. Run after krita_tow.py."""
import os
import numpy as np
from PIL import Image

P = os.path.join(os.path.dirname(os.path.abspath(__file__)), '../../Textures/Things/Building/Security/ROCA/TOW_Icon')
COLOR = (95, 111, 86)  # defaultColor of ROCA_Turret_TOW
a = np.asarray(Image.open(P + '.png').convert('RGBA')).astype(float).copy()
m = np.asarray(Image.open(P + '_m.png').convert('RGBA')).astype(float)
m = m[..., :1] / 255 * m[..., 3:] / 255
a[..., :3] *= 1 - m + m * np.array(COLOR) / 255
Image.fromarray(a.round().astype('uint8'), 'RGBA').save(P + 'Menu.png')
