"""The decoy station and the three pieces of intelligence (DESIGN_ProgressionFlow.md §5), drawn with Pillow from the shapes of norimco_mechs.py.
    python decoy_station.py            writes the final pictures into Textures
    python decoy_station.py <folder>   writes them there instead, for a look
"""
import os
import sys
from PIL import Image
from norimco_mechs import B, D, E, P, both, limb, slots
from norimco_preview import draw

G1, G2, G3, G4 = '#8d9672', '#737d5b', '#5b6447', '#454d37'    # army green: lit, plain, side, dark
M1, M2, M3 = '#b9bdbb', '#8b908e', '#5f6462'                    # metal
SCREEN, LIT, AMBER = '#1f3a33', '#7fd6a4', '#e0a53c'


def station():
    mast = D(248, 40, 264, 300, (M1, M2, 'h')) + D(242, 188, 270, 200, M3) + D(242, 268, 270, 280, M3)
    dipoles = []
    for y, half in ((52, 96), (92, 78), (132, 60)):
        dipoles += D(256 - half, y, 256 + half, y + 11, (M1, M3)) + both(D(256 - half - 5, y - 12, 256 - half + 7, y + 23, M2))
    wires = both(limb(250, 196, 92, 372, 5, 5, M3, False))
    feet = both(D(70, 362, 112, 384, G4, 4))
    case = (B(96, 296, 416, 372, (G1, G2), False, 10) + B(96, 372, 416, 460, (G3, G4), False) + D(104, 300, 408, 306, '#a4ad88')
            + D(250, 372, 254, 460, G4))
    panel = (D(118, 384, 236, 448, '#2c2f2c', 5) + D(128, 393, 196, 439, SCREEN, 3)
             + P([(132, 420), (142, 420), (148, 402), (156, 434), (164, 410), (170, 420), (192, 420), (192, 425), (167, 425), (164, 419), (157, 440), (148, 414), (145, 425), (132, 425)], LIT, False)
             + sum((E(214, y, 9, 9, c, False) for y, c in ((402, M1), (428, M1))), []))
    grille = slots(276, 386, 392, 446, 6, '#2c2f2c')
    top = (B(300, 318, 392, 356, (G2, G3), False, 5) + E(322, 337, 8, 8, AMBER, False) + D(342, 328, 382, 346, '#2c2f2c', 3)
           + B(120, 318, 212, 356, (G2, G3), False, 5) + D(128, 332, 204, 342, G4))
    return [wires, mast + dipoles, feet, case + panel + grille + top]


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


PICTURES = {'Building/Misc/ROCA/DecoyStation': (station, 8, 256), 'Item/Special/ROCA/Intel_OrderOfBattle': (order_of_battle, 12, 128),
            'Item/Special/ROCA/Intel_FireControl': (fire_control, 12, 128), 'Item/Special/ROCA/Intel_CipherKey': (cipher_key, 12, 128)}

if __name__ == '__main__':
    root = sys.argv[1] if len(sys.argv) > 1 else os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', 'Textures', 'Things')
    for name, (shape, line, size) in PICTURES.items():
        path = os.path.join(root, name + '.png')
        os.makedirs(os.path.dirname(path), exist_ok=True)
        draw(shape(), line)[0].resize((size, size), Image.LANCZOS).save(path)
