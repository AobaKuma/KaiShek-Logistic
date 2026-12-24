"""M1 steel helmet and PASGT helmet, three sides each, on one sheet.

Run krita_common.py, krita_apparel.py and this file in Krita, then flush() in a second call, then apparel_slice.py helmets.
The whole picture is painted in game. Seen on the photos: M1: a smooth deep bowl whose rim flares out all around, longest as a
visor in front, lowest at the ears. PASGT: short visor, a step down to the ear covers, straight flared nape, elastic band.
"""
def mirror(p): return [(512 - x, y) for x, y in p][::-1]
def whole(half): return half + mirror(half)
def band(top, h): return top + [(x, y + h) for x, y in top[::-1]]


def m1_east():
    shell = smooth([(124, 268), (124, 268), (136, 246), (139, 206), (156, 160), (192, 129), (240, 118), (292, 129), (330, 155), (353, 186), (362, 216), (378, 230), (395, 238), (395, 238), (386, 246), (346, 252), (290, 278), (226, 296), (168, 292), (134, 280)])
    return [shell], [shell], [], seam(curve([(137, 262), (176, 272), (232, 275), (290, 260), (336, 234), (365, 223)]), .2, 6)


def m1_south():
    # right half, from the top down to the ear and back along the front of the visor
    half = [(256, 118), (308, 126), (346, 154), (365, 196), (371, 236), (376, 252), (385, 266), (380, 279), (362, 278), (344, 260), (322, 244), (292, 236)]
    shell = smooth(half + [(256, 234)] + mirror(half)[:-1])
    return [shell], [shell], [], seam(curve([(140, 254), (166, 250), (196, 225), (256, 214), (316, 225), (346, 250), (372, 254)]), .2, 6)


def m1_north():
    half = [(256, 118), (308, 126), (346, 154), (365, 196), (371, 238), (376, 258), (388, 274), (388, 274), (374, 286), (320, 295)]
    shell = smooth(half + [(256, 297)] + mirror(half)[:-1])
    return [shell], [shell], [], seam(curve([(139, 258), (196, 272), (256, 275), (316, 272), (373, 258)]), .2, 6)


def pasgt_east():
    shell = smooth([(120, 294), (120, 294), (131, 262), (134, 214), (150, 164), (188, 128), (238, 116), (292, 124), (334, 150), (358, 190), (366, 210), (392, 230), (392, 230), (388, 244), (366, 246), (334, 242), (314, 252), (304, 280), (290, 306), (264, 316), (200, 316), (138, 308)])
    strip = band(curve([(130, 262), (180, 262), (244, 248), (306, 220), (364, 192)]), 20)
    return [shell], [shell], [strip], seam(curve([(330, 240), (344, 229), (374, 224)]), .24, 6) + seam(curve([(130, 294), (196, 302), (256, 302), (282, 294)]), .16, 5)


def pasgt_south():
    ear = smooth([(326, 216), (326, 216), (376, 216), (384, 246), (384, 270), (374, 284), (352, 281), (336, 260)])
    half = [(256, 116), (312, 124), (350, 154), (368, 192), (376, 218), (384, 232), (384, 232), (370, 240), (320, 243)]
    shell = smooth(half + [(256, 244)] + mirror(half)[:-1])
    strip = band(curve([(130, 186), (190, 198), (256, 201), (322, 198), (382, 186)]), 20)
    return [ear, mirror(ear), shell], [shell], [strip], seam(curve([(136, 226), (196, 231), (256, 232), (316, 231), (376, 226)]), .2, 6)


def pasgt_north():
    half = [(256, 116), (312, 124), (350, 154), (370, 200), (376, 250), (390, 294), (390, 294), (376, 306), (320, 314)]
    shell = smooth(half + [(256, 316)] + mirror(half)[:-1])
    strip = band(curve([(130, 244), (190, 256), (256, 259), (322, 256), (382, 244)]), 20)
    return [shell], [shell], [strip], seam(curve([(128, 290), (196, 300), (256, 302), (316, 300), (384, 290)]), .16, 5)


HEAD = 1536
layers = {n: '' for n in ('black', 'shell', 'details', 'paint')}
cuts = []
for row, sides in enumerate(((m1_south, m1_east, m1_north), (pasgt_south, pasgt_east, pasgt_north))):
    for col, make in enumerate(sides):
        shapes, front_, strips, marks = make()
        # parts behind the shell are in its shadow
        fill = ''.join(poly(s, '#a9a9a9') for s in shapes if s not in front_) + ''.join(shade(s, '#ffffff', '#f2f2f2', '#c2c2c2') for s in front_)
        details = marks + ''.join(poly(s, '#a4a4a4') for s in strips)
        for n, v in zip(layers, (''.join(poly(s, '#000000') for s in shapes), fill, details, outline(shapes, 26).replace('#000000', '#ff0000'))): layers[n] += put(col, row, v, scale=.95, cy=246)
        cuts.extend((moved(s, col, row, .95, 246), 255) for s in front_)

still = 'translate(0 0)'
doc, nodes = document('Helmets', HEAD, [
    stroked('Helmets', [], 10, still, ('Base', layers['black'], still), ('Shell', layers['shell'], still), ('Details', layers['details'], still, cuts)),
    ('Mask ground', box(0, 0, HEAD, HEAD, '#000000'), still), ('Mask paint', layers['paint'], still)])
export(doc, nodes, ART + '/Krita/Helmets_sheet.png')
export(doc, nodes, ART + '/Krita/Helmets_sheet_m.png', 'Mask')
save(doc, nodes, 'Helmets')
