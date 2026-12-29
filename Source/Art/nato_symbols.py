"""Unit symbols for the order of battle chart, after NATO's APP-6: one frame with the unit type inside, and
separate size marks that sit above it. White on transparent; the game tints them.

    python Source/Art/nato_symbols.py [preview.png]
"""
import os, sys
from PIL import Image, ImageDraw, ImageFont

W, H, SS = 384, 288, 4            # all images share one canvas, so a size mark lines up with any symbol
L, T, R, B = 30, 72, 354, 276     # the frame
CX, CY, PEN = (L + R) // 2, (T + B) // 2, 14
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', 'Textures', 'UI', 'ROCA_UnitSymbols')


class Pad:
    def __init__(self):
        self.im = Image.new('L', (W * SS, H * SS), 0)
        self.d = ImageDraw.Draw(self.im)

    def s(self, pts): return [(x * SS, y * SS) for x, y in pts]

    def line(self, *pts, pen=PEN, clip=False):
        layer = Image.new('L', self.im.size, 0)
        d = ImageDraw.Draw(layer)
        d.line(self.s(pts), fill=255, width=pen * SS, joint='curve')
        if clip:                  # strokes into a corner must not stick out of the frame
            m = Image.new('L', self.im.size, 0)
            ImageDraw.Draw(m).rectangle([L * SS, T * SS, R * SS, B * SS], fill=255)
            layer = Image.composite(layer, Image.new('L', layer.size, 0), m)
        self.im.paste(255, mask=layer)

    def poly(self, *pts): self.d.polygon(self.s(pts), fill=255)
    def dot(self, x, y, r): self.d.ellipse([(x - r) * SS, (y - r) * SS, (x + r) * SS, (y + r) * SS], fill=255)
    def ring(self, x, y, r, pen=PEN): self.d.ellipse([(x - r) * SS, (y - r) * SS, (x + r) * SS, (y + r) * SS], outline=255, width=pen * SS)

    def frame(self): self.d.rectangle([L * SS, T * SS, R * SS, B * SS], outline=255, width=PEN * SS)

    def text(self, t):
        self.d.text((CX * SS, CY * SS), t, fill=255, anchor='mm', font=ImageFont.truetype('arialbd.ttf', 128 * SS))

    def save(self, name):
        a = self.im.resize((W, H), Image.LANCZOS)
        im = Image.merge('RGBA', [Image.new('L', a.size, 255)] * 3 + [a])
        im.save(os.path.join(OUT, name + '.png'))
        return im


def cross(p): p.line((L, T), (R, B), clip=True); p.line((L, B), (R, T), clip=True)


def arrow(p, top, bottom, pen=PEN):
    p.line((CX, bottom), (CX, top + 20), pen=pen)
    p.poly((CX, top), (CX - 24, top + 38), (CX + 24, top + 38))


def infantry(p): cross(p)
def recon(p): p.line((L, B), (R, T), clip=True)
def weapons(p):                   # infantry with the weapon arrow; two bars mark a heavy weapon
    cross(p); arrow(p, T + 26, B - 26)
    for y in (B - 26, B - 52): p.line((CX - 30, y), (CX + 30, y), pen=10)
def mortar(p): arrow(p, T + 26, B - 66); p.ring(CX, B - 50, 26)
def artillery(p): p.dot(CX, CY, 38)
def antiarmor(p): p.line((L, B), (CX, T + 6), (R, B), clip=True)
def airdefense(p):                # a dome over the base line
    p.d.arc([(L + 7) * SS, (B - 100) * SS, (R - 7) * SS, (B + 86) * SS], 180, 360, fill=255, width=PEN * SS)
    m = Image.new('L', p.im.size, 0); ImageDraw.Draw(m).rectangle([0, 0, W * SS, B * SS], fill=255)
    p.im = Image.composite(p.im, Image.new('L', p.im.size, 0), m); p.d = ImageDraw.Draw(p.im)
def armor(p): p.d.rounded_rectangle([(L + 52) * SS, (T + 48) * SS, (R - 52) * SS, (B - 48) * SS], radius=54 * SS, outline=255, width=PEN * SS)

def medical(p): p.line((CX, T), (CX, B)); p.line((L, CY), (R, CY))
def chemical(p):                  # two crossed retorts
    for s in (-1, 1):
        x0, x1, y0, y1 = CX - 62 * s, CX + 58 * s, T + 52, B - 34
        pts = [(x0 + (x1 - x0) * t ** 1.8, y0 + (y1 - y0) * (1 - (1 - t) ** 1.8)) for t in [i / 24 for i in range(25)]]
        p.line(*pts); p.dot(x0, y0, 22)
def maintenance(p):               # a double-ended spanner
    p.line((CX - 62, CY), (CX + 62, CY))
    for x, a in ((CX - 92, -90), (CX + 92, 90)):
        p.d.arc([(x - 34) * SS, (CY - 34) * SS, (x + 34) * SS, (CY + 34) * SS], a, a + 180, fill=255, width=PEN * SS)

def wings(p, y):                  # airborne: two arcs like spread wings
    for s in (-1, 1):
        p.d.arc([(CX + s * 40 - 40) * SS, (y - 24) * SS, (CX + s * 40 + 40) * SS, (y + 56) * SS], 180, 360, fill=255, width=12 * SS)
def airborne_service(p):          # special forces, airborne
    p.d.text((CX * SS, (CY - 26) * SS), 'SF', fill=255, anchor='mm', font=ImageFont.truetype('arialbd.ttf', 104 * SS)); wings(p, B - 58)
def rotary(p):                    # rotary wing aviation: a solid bow tie
    p.poly((L + 62, T + 50), (CX, CY), (L + 62, B - 50)); p.poly((R - 62, T + 50), (CX, CY), (R - 62, B - 50)); p.dot(CX, CY, 10)

TYPES = dict(Infantry=infantry, Recon=recon, Weapons=weapons, Mortar=mortar, Artillery=artillery, AntiArmor=antiarmor,
             AirDefense=airdefense, MilitaryPolice=lambda p: p.text('MP'), SpecialForces=lambda p: p.text('SF'), Armor=armor,
             Guard=lambda p: p.text('SEC'), Medical=medical, Chemical=chemical, Maintenance=maintenance,
             AirborneService=airborne_service, Airlift=rotary)


def bars(p, n):
    for i in range(n): x = CX + (i - (n - 1) / 2) * 34; p.line((x, 10), (x, 58))

def dots(p):
    for i in (-1, 0, 1): p.dot(CX + i * 46, 34, 16)

def brigade(p): p.line((CX - 24, 10), (CX + 24, 58)); p.line((CX - 24, 58), (CX + 24, 10))

SIZES = dict(Platoon=dots, Company=lambda p: bars(p, 1), Battalion=lambda p: bars(p, 2), Brigade=brigade)

os.makedirs(OUT, exist_ok=True)
made = {}
for name, draw in TYPES.items():
    p = Pad(); draw(p); p.frame(); made[name] = p.save(name)
for name, draw in SIZES.items():
    p = Pad(); draw(p); made['Size_' + name] = p.save('Size_' + name)

if len(sys.argv) > 1:             # every type at every size it can be shown in, and small
    sheet = Image.new('RGB', (5 * 200, (len(TYPES) + 4) // 5 * 210), (42, 43, 44))
    marks = ['Platoon', 'Company', 'Battalion', 'Brigade']
    for i, name in enumerate(TYPES):
        im = Image.alpha_composite(made[name], made['Size_' + marks[i % 4]])
        for size, dy in (((172, 129), 0), ((56, 42), 140)):
            s = im.resize(size, Image.LANCZOS)
            sheet.paste(s, (i % 5 * 200 + 14, i // 5 * 210 + 10 + dy), s)
    sheet.save(sys.argv[1])
