"""The three pieces of intelligence (DESIGN_ProgressionFlow.md §5), drawn with Pillow from the shapes of norimco_mechs.py. The decoy station
itself is krita_decoy_station.py.
    python decoy_station.py            writes the final pictures into Textures
    python decoy_station.py <folder>   writes them there instead, for a look
"""
import os
import sys
from PIL import Image
from norimco_mechs import B, D, E, P, limb
from norimco_preview import draw

G1, G2, G3, G4 = '#8d9672', '#737d5b', '#5b6447', '#454d37'    # army green: lit, plain, side, dark
M1, M2, M3 = '#b9bdbb', '#8b908e', '#5f6462'                    # metal
SCREEN, LIT, AMBER = '#1f3a33', '#7fd6a4', '#e0a53c'


def order_of_battle():    # a folder of captured documents: a map with unit symbols on it
    back = P([(96, 128), (388, 92), (430, 392), (138, 430)], '#a88a58', False)
    page = P([(112, 118), (380, 86), (416, 372), (148, 406)], ('#f3eedd', '#dcd3b8'), False)
    line = lambda a, b, c, d, f, w=7: limb(a, b, c, d, w, w, f, False)
    marks = (line(150, 330, 230, 262, '#7d9aa8') + line(230, 262, 300, 286, '#7d9aa8') + line(300, 286, 392, 232, '#7d9aa8')
             + P([(158, 160), (238, 150), (244, 204), (164, 214)], '#b23a32', False) + P([(166, 167), (232, 159), (236, 197), (170, 206)], '#f3eedd', False)
             + line(168, 169, 234, 195, '#b23a32', 5) + line(172, 204, 230, 161, '#b23a32', 5)
             + P([(284, 146), (358, 137), (364, 186), (290, 195)], '#b23a32', False) + P([(291, 153), (352, 145), (357, 179), (296, 188)], '#f3eedd', False) + E(324, 166, 20, 9, '#b23a32', False)
             + line(244, 220, 268, 258, '#b23a32', 9) + P([(282, 280), (252, 262), (276, 246)], '#b23a32', False)
             + line(176, 366, 284, 353, '#8c8570', 6) + line(173, 346, 250, 337, '#8c8570', 6))
    clip = P([(222, 88), (290, 80), (294, 112), (226, 120)], (M1, M3), False)
    return [back + page + marks, clip]


def fire_control():    # a fire control module out of a walker: a finned box with its optic and a torn-off cable
    cable = limb(120, 372, 70, 430, 26, 22, '#33362f', False) + limb(70, 430, 118, 446, 22, 20, '#33362f', False) + D(110, 432, 146, 460, '#c08a3e', 4)
    fins = sum((B(126 + i * 34, 104, 146 + i * 34, 150, (M1, M3), False) for i in range(8)), [])
    box = B(108, 144, 404, 256, (G1, G2), False, 12) + B(108, 250, 404, 392, (G3, G4), False, 8)
    board = D(258, 274, 388, 372, '#24302a', 5) + sum((D(268, y, 268 + w, y + 9, c) for y, w, c in ((286, 60, LIT), (304, 86, LIT), (322, 40, AMBER), (340, 72, LIT), (358, 100, '#4b8f6c'))), [])
    optic = E(182, 312, 66, 66, M3, False) + E(182, 312, 54, 54, '#1b1f22', False) + E(182, 312, 40, 40, ('#6b3f8f', '#223a66'), False) + E(168, 296, 13, 10, '#cfe0f2', False)
    screws = sum((E(x, y, 8, 8, M1, False) for x, y in ((132, 172), (380, 172), (132, 232), (380, 232))), [])
    plate = D(188, 180, 324, 224, G4, 4) + D(200, 192, 312, 198, M1) + D(200, 206, 280, 212, M1)
    return [cable, fins + box + board + screws + plate, optic]


def cipher_key():    # a crypto fill device with its key plugged in
    plug = D(214, 60, 298, 128, (M1, M3), 6) + sum((D(226 + i * 18, 72, 234 + i * 18, 110, '#c9a24a') for i in range(4)), [])
    body = B(140, 116, 372, 456, (G2, G4), False, 26) + B(156, 132, 356, 440, (G1, G3), False, 18)
    screen = D(178, 156, 334, 244, '#23271f', 6) + D(188, 166, 324, 234, SCREEN, 3) + sum((D(198 + (i % 6) * 20, 176 + (i // 6) * 18, 212 + (i % 6) * 20, 187 + (i // 6) * 18, LIT if (i * 7) % 5 else '#2f6b52') for i in range(18)), [])
    keys = sum((D(182 + (i % 3) * 54, 264 + (i // 3) * 40, 222 + (i % 3) * 54, 292 + (i // 3) * 40, '#e4e1d2' if i != 9 else '#b23a32', 5) for i in range(12)), [])
    return [plug, body + screen + keys]


PICTURES = {'Item/Special/ROCA/Intel_OrderOfBattle': (order_of_battle, 12, 128),
            'Item/Special/ROCA/Intel_FireControl': (fire_control, 12, 128), 'Item/Special/ROCA/Intel_CipherKey': (cipher_key, 12, 128)}

if __name__ == '__main__':
    root = sys.argv[1] if len(sys.argv) > 1 else os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', 'Textures', 'Things')
    for name, (shape, line, size) in PICTURES.items():
        path = os.path.join(root, name + '.png')
        os.makedirs(os.path.dirname(path), exist_ok=True)
        draw(shape(), line)[0].resize((size, size), Image.LANCZOS).save(path)
