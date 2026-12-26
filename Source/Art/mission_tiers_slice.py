"""Cuts the sheet Krita/MissionTiers.kra (drawn by krita_mission_tiers.py, or edited by hand and saved) into Textures/UI/ROCA_MissionTiers.

    python Source/Art/mission_tiers_slice.py [sheet.kra [output folder]]
"""
import io, os, sys, zipfile
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
KRA = sys.argv[1] if len(sys.argv) > 1 else os.path.join(HERE, 'Krita', 'MissionTiers.kra')
OUT = sys.argv[2] if len(sys.argv) > 2 else os.path.join(HERE, '..', '..', 'Textures', 'UI', 'ROCA_MissionTiers')
CELL, TOP = 128, 64

sheet = Image.open(io.BytesIO(zipfile.ZipFile(KRA).read('mergedimage.png'))).convert('RGBA')
clean = Image.new('RGBA', sheet.size)     # fully transparent pixels must be black: white ones show as a rim when scaled down
clean.paste(sheet, mask=sheet.getchannel('A').point(lambda a: 255 if a else 0))
os.makedirs(OUT, exist_ok=True)
for i in range(6):
    x, y = i % 3 * CELL, TOP + i // 3 * CELL
    clean.crop((x, y, x + CELL, y + CELL)).save(os.path.join(OUT, 'Tier_%d.png' % (i + 1)))
