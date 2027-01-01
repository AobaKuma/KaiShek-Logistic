# Anti-tank missiles in flight, nose up. Run inside Krita after krita_common.py. The Javelin is in krita_javelin.py.
# Proportions are measured on photographs: a TOW just out of the launcher (US Army, 150306-A-BS310-378), an HJ-9 in flight (Sina, 2016-10-21)
# and an AGM-114M from the side (Tateyama Air Base, 2024). Bodies are drawn up to 1.15 times too thick so that they still read in game.
# The pictures are drawn at one cell to a good metre, like the Javelin: DRAW is graphicData/drawSize of the projectile.
def both(p): return [p, [(512 - x, y) for x, y in p]]
def tip(p): return p + [(512 - x, y) for x, y in reversed(p)]
def body(p, light, base, dark): return shade(p, light, base, dark, True)
def missile(name, draw, shapes, fill):
    t = 'translate(0 0)'
    d, n = document('Projectile_' + name, 512, [stroked('Missile', shapes, vanilla(draw), t, ('Fill', fill, t))])
    export(d, n, TEX + '/Projectile/ROCA/' + name + '.png'); save(d, n, 'Projectile_' + name)

# TOW 2A: standoff probe out, domed nose, small mid wings that spring forward, rectangular tail fins at the very end.
C, CL, CD = '#817859', '#8b8263', '#696148'
hull = tip([(244, 115), (235, 120), (230, 130), (228, 144), (228, 488), (231, 491)])
probe = tip([(249, 21), (246, 25), (246, 46), (248, 50), (248, 118)])
wing, fin = both([(230, 294), (185, 272), (185, 298), (196, 306), (230, 328)]), both([(230, 464), (176, 464), (176, 488), (230, 488)])
missile('TOW', 1.45, [probe, hull] + wing + fin,
    poly(probe, '#5b5b56') + box(246, 21, 266, 46, '#454542')
    + poly(wing[0], '#8b8468') + poly(wing[1], '#736b52') + poly(fin[0], '#8b8468') + poly(fin[1], '#736b52')
    + body(hull, CL, C, CD) + body(tip([(244, 115), (235, 120), (230, 130), (228, 144)]), '#64645c', '#5a5a53', '#494943')
    + box(228, 156, 284, 166, '#b8982e') + body(corners(228, 238, 284, 264), '#77776f', '#6d6d66', '#58584f') + body(corners(228, 264, 284, 292), '#45453f', '#3e3e39', '#32322e')
    + box(253, 300, 259, 330, CD) + box(253, 424, 259, 482, CD))

# HJ-9: probe tapering into a long ogive, pale body with two black bands, two sets of narrow straight wings.
G, GL, GD = '#9a987f', '#a4a289', '#7f7d67'
hull = tip([(251, 21), (250, 24), (246, 96), (240, 114), (233, 134), (229, 154), (229, 486), (233, 491)])
wing, fin = both([(231, 302), (176, 296), (176, 322), (231, 330)]), both([(231, 440), (178, 440), (178, 464), (231, 466)])
missile('GuidedMissile', 1.6, [hull] + wing + fin,
    poly(wing[0], '#8c8b78') + poly(wing[1], '#757463') + poly(fin[0], '#8c8b78') + poly(fin[1], '#757463')
    + body(hull, GL, G, GD) + body(tip([(251, 21), (250, 24), (246, 96), (240, 114), (233, 134), (230, 150)]), '#85867d', '#7c7d74', '#66675f') + box(250, 21, 262, 40, '#5d5e57')
    + body(corners(229, 148, 283, 182), '#3f3f3b', '#383835', '#2d2d2a') + body(corners(229, 254, 283, 302), '#3f3f3b', '#383835', '#2d2d2a')
    + box(253, 312, 259, 336, '#5f5e4e') + box(253, 430, 259, 468, '#5f5e4e'))

# AGM-114: blunt glass nose, four small fins behind it, long low wings along the motor. Nearly black, a yellow and a brown band.
H, HL, HD = '#454642', '#4e4f4b', '#363733'
hull = tip([(246, 22), (238, 29), (232, 42), (229, 60), (229, 488), (232, 491)])
fore, wing = both([(231, 88), (211, 100), (211, 118), (231, 118)]), both([(231, 308), (196, 372), (196, 478), (203, 484), (231, 484)])
missile('AntiArmorMissile', 1.6, [hull] + fore + wing,
    poly(fore[0], '#50514c') + poly(fore[1], '#3b3c38') + poly(wing[0], '#50514c') + poly(wing[1], '#3b3c38')
    + body(hull, HL, H, HD) + poly(tip([(246, 22), (238, 29), (234, 38)]), '#5c6970') + box(229, 66, 283, 70, HD) + box(229, 132, 283, 136, HD)
    + box(229, 176, 283, 188, '#a98b2c') + box(229, 300, 283, 312, '#6b4f36')
    + box(253, 92, 259, 118, '#2c2d2a') + box(253, 336, 259, 482, '#2c2d2a'))

# The Kestrel rockets, unguided. The first from the side view on NCSIST's product page (the armour-piercing round), the second from the round
# shown in May 2026 (Rti news 209266). Both have eight thin fins that fold out at the nozzle: seen from above, two to a side.
K, KL, KD = '#45433f', '#4e4c47', '#35332f'
B, BL, BD = '#94703a', '#9d7942', '#775a2e'
def fins(*blades): return [p for b in blades for p in both(b)]
def blades(f): return ''.join(poly(p, '#9d7942' if k % 2 == 0 else '#80602f') for k, p in enumerate(f))

# Kestrel: spindle-shaped black warhead, a thin neck, a brass motor that narrows before the nozzle.
nose = tip([(248, 18), (246, 21), (245, 36), (239, 78), (231, 140), (230, 160), (231, 196), (244, 262), (244, 270)])
motor = tip([(244, 262), (244, 302), (233, 302), (233, 322), (235, 326), (235, 400), (243, 424), (243, 440), (237, 474), (237, 480)])
fin = fins([(245, 426), (206, 452), (196, 472), (198, 480), (207, 478), (245, 450)], [(244, 446), (224, 480), (223, 490), (232, 490), (246, 470)])
missile('Kestrel', 1.1, [nose, motor] + fin,
    blades(fin) + body(motor, BL, B, BD) + box(244, 264, 268, 272, '#4d3b20') + body(corners(233, 302, 279, 322), '#a17d46', '#98743e', '#7b5d31')
    + body(nose, KL, K, KD) + body(tip([(248, 18), (246, 21), (245, 36), (244, 42)]), '#5b5953', '#53514b', '#42403b')
    + box(253, 456, 259, 482, BD))

# Kestrel II: one long taper, a brass ring at the base of the warhead, a black wound motor nearly as thick and a brass fin hub.
nose = tip([(248, 16), (246, 19), (244, 38), (240, 62), (228, 200), (227, 222), (228, 306)])
ring, hub = corners(227, 302, 285, 332), corners(234, 444, 278, 482)
motor = tip([(233, 330), (233, 362), (236, 372), (236, 418), (238, 448)])
fin = fins([(238, 448), (190, 458), (184, 466), (190, 474), (238, 466)], [(238, 462), (212, 486), (212, 494), (221, 495), (242, 480)])
missile('KestrelII', 1.1, [nose, ring, motor, hub] + fin,
    blades(fin) + body(motor, '#42403c', '#3b3935', '#2e2c29') + box(233, 332, 279, 339, '#22211e') + box(236, 366, 276, 372, '#2e2c29') + box(236, 412, 276, 418, '#2e2c29')
    + body(nose, KL, K, KD) + body(tip([(248, 16), (246, 19), (244, 38)]), '#5b5953', '#53514b', '#42403b') + box(227, 218, 285, 222, KD)
    + body(ring, BL, B, BD) + body(hub, BL, B, BD) + box(253, 448, 259, 480, BD))
