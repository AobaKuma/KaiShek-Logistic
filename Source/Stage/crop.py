"""Cuts the pictures of the stage to 16:9. Of the scenes with several moments it takes the last one.

python Source/Stage/crop.py <data folder> <target folder>
Scenes of scenes.py become shot_<scene>.png, 1680 x 945, for krita_workshop.py; scenes of show.py become <scene>.jpg, 1920 x 1080."""
import glob, os, sys
from PIL import Image

for f in sorted(glob.glob(os.path.join(sys.argv[1], 'Stage', 'out', '*.png'))):
    name = os.path.basename(f)[:-4]
    if name[-2:] in ('_a', '_b'): continue
    if name.endswith('_c'): name = name[:-2]
    i = Image.open(f).convert('RGB')
    w = round(i.height * 16 / 9)                # the camera's size is half the height, so the width is what gets cut
    i = i.crop(((i.width - w) // 2, 0, (i.width - w) // 2 + w, i.height))
    if name.startswith('show_'): i.resize((1920, 1080), Image.LANCZOS).save(os.path.join(sys.argv[2], name[5:] + '.jpg'), quality=93, subsampling=0)
    else: i.resize((1680, 945), Image.LANCZOS).save(os.path.join(sys.argv[2], 'shot_' + name + '.png'))
