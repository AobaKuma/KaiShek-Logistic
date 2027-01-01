"""The cipher key, one of the three pieces of intelligence the elite groups leave behind (ROCA_Bossgroups.xml). 256 px = 0.9 cells,
Graphic_Single, no masks. The other two, the order of battle and the fire control module, were first drawn here and then edited by hand:
their .kra are the source now, see intel_export.py.

Drawn after the boss rewards of Dead Man's Switch (ComponentTR, ComponentFCS, ComponentCCC, ComponentBioCPU): two or three pieces of hardware
in a heap, seen from an angle; flat greys of low saturation with a soft gradient on the top only; dark slots, a pair of pale labels on the
side, a dark base; one colour at most. Their outline is 4 px of 128 at one cell.

Run with the texture skill's krita_run.py, flush() in a second call. Shapes are in a 512 px space."""
HALF = 'scale(.5)'
LINE = 4 / 128 * 256 / .9 - 1      # Krita's stroke comes out at 9 px of 256, the same width in game
BASE, TAG = '#424242', '#bdbdbd'
# top lit, top, front, side, slots
GREY = ('#9a999a', '#8a888a', '#6b696b', '#595959', '#363436')


class Box3:
    """A box standing on the ground: front face to the lower left, side face to the right. o: its lowest corner, where the two meet.
    at(a, b, c): a along the front (0 to -w), b back along the side (0 to d), c up. cut: the sloped edge between front and top."""
    def __init__(s, o, w, d, h, cut=(0, 0)): s.o, s.w, s.d, s.h, s.cut = o, w, d, h, cut
    def at(s, a, b, c): return s.o[0] + a + b, s.o[1] + .26 * a - .55 * b - c
    def front(s, a0, c0, a1, c1): return [s.at(-s.w + a, 0, c) for a, c in ((a0, c0), (a1, c0), (a1, c1), (a0, c1))]     # a from the left
    def side(s, b0, c0, b1, c1): return [s.at(0, b, c) for b, c in ((b0, c0), (b1, c0), (b1, c1), (b0, c1))]
    def hull(s, foot=0):
        (e, f), w, d, h = s.cut, s.w, s.d, s.h
        body = [s.at(-w, 0, 0), s.at(0, 0, 0), s.at(0, d, 0), s.at(0, d, h), s.at(-w, d, h), s.at(-w, e, h), s.at(-w, 0, h - f)]
        return [body] + ([s.base(foot)] if foot else [])
    def base(s, foot): return [s.at(-s.w + 14, 0, 6), s.at(-s.w + 14, 0, -foot), s.at(0, 0, -foot), s.at(0, s.d - 12, -foot), s.at(0, s.d - 12, 6), s.at(0, 0, 6)]
    def fill(s, colours, foot=0):
        lit, top, front, side, _ = colours
        (e, f), w, d, h = s.cut, s.w, s.d, s.h
        lid = [s.at(-w, 0, h - f), s.at(0, 0, h - f), s.at(0, e, h), s.at(0, d, h), s.at(-w, d, h), s.at(-w, e, h)]
        return ((poly(s.base(foot), BASE) if foot else '') + poly(s.hull()[0], side) + fade(lid, lit, top if f == 0 else front, 'down', .1)
                + poly(s.front(0, 0, w, h - f + .5), front) + poly([s.at(0, 0, 0), s.at(0, d, 0), s.at(0, d, h), s.at(0, e, h), s.at(0, 0, h - f)], side))
    def tags(s, b, c): return poly(s.side(b, c, b + 44, c + 24), TAG) + poly(s.side(b, c + 34, b + 22, c + 48), TAG)


def turned(p, angle, x, y):
    """Shapes drawn about the origin, turned and moved to (x, y)."""
    k, s = cos(angle * pi / 180), sin(angle * pi / 180)
    return [(x + k * a - s * b, y + s * a + k * b) for a, b in p]
def picture(name, *groups):
    d, n = document(name, 256, [stroked(g, shapes, LINE, HALF, (g + ' fill', fill, HALF)) for g, shapes, fill in groups])
    export(d, n, TEX + '/Item/Special/ROCA/' + name + '.png'); save(d, n, name)


# ---------------------------------------------------------------- cipher key: the crypto unit and the key that unlocks it
YELLOW, YELLOWD, YELLOWX = '#cbaf45', '#a8923e', '#8a7938'
crypto = Box3((272, 414), 222, 150, 232, (26, 26))
def over(a0, c0, a1, c1): return [crypto.at(a, 112, 232 + c) for a, c in ((a0, c0), (a1, c0), (a1, c1), (a0, c1))]      # upright above the lid
grip = over(-172, 0, -52, 44)
crypto_fill = crypto.fill(GREY, 26) + poly(over(-172, 18, -52, 44), GREY[2]) + ''.join(poly(p, GREY[3]) for p in (over(-172, -12, -146, 18), over(-78, -12, -52, 18)))
crypto_fill += poly(crypto.front(24, 144, 198, 196), GREY[4]) + ''.join(poly(crypto.front(a, 162, a + w, 178), '#7d826a') for a, w in ((42, 50), (102, 24), (136, 44)))
crypto_fill += ''.join(poly(crypto.front(24 + 47 * i, 16 + 41 * j, 57 + 47 * i, 45 + 41 * j), GREY[4]) for i in range(4) for j in range(3))
crypto_fill += crypto.tags(66, 150) + poly(crypto.side(22, 160, 44, 196), GREY[4])
def key(p): return turned([(.94 * x, .94 * y) for x, y in p], -42, 360, 366)
bow = [(-112, -40), (-88, -64), (-24, -64), (0, -40), (0, 40), (-24, 64), (-88, 64), (-112, 40)]
blade = [(-6, -24), (122, -24), (142, -4), (142, 24), (118, 24), (118, 10), (98, 10), (98, 24), (72, 24), (72, 10), (52, 10), (52, 24), (-6, 24)]
thick = lambda p: [(x - 4, y + 16) for x, y in p]
key_fill = ''.join(poly(q, c) for q, c in ((thick(key(blade)), GREY[3]), (key(blade), GREY[0]), (key(corners(8, -12, 116, -2)), GREY[2]), (thick(key(bow)), YELLOWX), (key(bow), YELLOW),
                                          (key(corners(-34, -42, -18, 42)), YELLOWD), (key(ellipse(-74, 0, 20, 20)), '#000000')))
picture('Intel_CipherKey', ('Crypto unit', crypto.hull(26) + [grip], crypto_fill), ('Key', [key(bow), thick(key(bow)), key(blade), thick(key(blade))], key_fill))
