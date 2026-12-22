# Run inside Krita (Scripter or MCP run_python) with ART set to this folder.
import json, os
from krita import Krita, InfoObject
app = Krita.instance()
data = json.load(open(ART + '/Krita/icons.json'))
UI = ART + '/../../Textures/UI/'
dirs = {'Ability': 'Abilities/ROCA/', 'Command': 'Commands/ROCA/', 'Icon': 'Abilities/ROCA/'}
info = InfoObject()
for k, v in dict(alpha=True, compression=9, forceSRGB=True, saveSRGBProfile=False, indexed=False).items(): info.setProperty(k, v)
done = []
for name, layers in data.items():
    if ONLY and name not in ONLY: continue
    d = app.createDocument(256, 256, name, 'RGBA', 'U8', '', 72.0)
    d.setBatchmode(True)
    root = d.rootNode()
    for c in root.childNodes(): c.remove()
    for ln, svg in layers:
        v = d.createVectorLayer(ln)
        root.addChildNode(v, None)
        v.addShapesFromSvg(svg)
    d.refreshProjection(); d.waitForDone()
    kind, tail = name.split('_', 1)
    ok = d.saveAs(ART + '/Krita/' + name + '.kra'); d.waitForDone()
    ok2 = d.exportImage(os.path.normpath(UI + dirs[kind] + tail + '.png'), info); d.waitForDone()
    done.append((name, ok, ok2))
    d.setModified(False); d.close()
result = done
