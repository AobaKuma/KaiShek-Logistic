# TOW launcher and its missile. Run tow_split.py first, then this inside Krita after krita_common.py.
# The launcher is the supplied drawing (TOW/reference.png): its beige parts are grey here and red in the mask (_m), so paint colours them.
T, OUT = ART + '/TOW/', TEX + '/Building/Security/ROCA/TOW_'
TRIPOD = os.path.normpath(ART + '/../../../Fortification-Industrial/Textures/InfantryTurret/FT_Tripod.png')


def at(x, y, scale, angle, cx, cy):
    t = QTransform(); t.translate(x, y); t.rotate(angle); t.scale(scale, scale); t.translate(-cx, -cy)
    return t


# Afterwards run tow_bake.py for the menu icon.
# On its mount: 512, muzzle right, turning about the texture centre.
gun = at(256, 256, 0.5, 0, 512, 512)
d, n = document('TOW_Gun', 512, [('Launcher', T + 'fixed.png', gun), ('Paintable', T + 'paintable.png', gun), ('Mask', T + 'mask.png', gun)])
export(d, n, OUT + 'Gun.png'); export(d, n, OUT + 'Gun_m.png', 'Mask'); save(d, n, 'TOW_Gun')
# The tripod alone, its head at the centre. It is not painted: an empty mask.
d, n = document('TOW_Base', 256, [('Tripod', TRIPOD, at(128, 128, 0.77, 0, 128, 92)), ('Mask', box(0, 0, 256, 256, '#000000'), 'scale(1)')])
export(d, n, OUT + 'Base.png'); export(d, n, OUT + 'Base_m.png', 'Mask'); save(d, n, 'TOW_Base')
# Folded: launcher laid across the tripod.
icon = at(256, 262, 0.6, -90, 602, 512)
d, n = document('TOW_Icon', 512, [('Tripod', TRIPOD, at(256, 330, 1.35, 0, 128, 128)), ('Launcher', T + 'fixed.png', icon), ('Paintable', T + 'paintable.png', icon), ('Mask', T + 'mask.png', icon)])
export(d, n, OUT + 'Icon.png'); export(d, n, OUT + 'Icon_m.png', 'Mask'); save(d, n, 'TOW_Icon')

# The missile in its container, as seen in the launcher.
K = ['#454742', '#474c46', '#5a6059', '#474c46', '#363832']
def bands(x0, y0, x1, y1, colors): return shade(corners(x0, y0, x1, y1), colors[2], colors[1], colors[-1], True)
body = [[(214, 60), (298, 60), (310, 104), (310, 430), (318, 470), (194, 470), (202, 430), (202, 104)]]
fill = (bands(202, 104, 310, 430, K) + shade([(214, 60), (298, 60), (310, 104), (202, 104)], '#5a6059', '#474c46', '#363832', True) + box(214, 60, 298, 68, '#39352f')
    + shade([(202, 430), (310, 430), (318, 470), (194, 470)], '#586057', '#454a44', '#343731', True) + box(195, 452, 317, 464, '#566358') + box(200, 464, 312, 471, '#2a2a29')
    + ''.join(bands(202, y, 310, y + 30, ['#d9b716', '#dcb917', '#f4d63c', '#e9c519', '#b3950f']) for y in (156, 372)) + ''.join(box(226, y, 232, y + 62, '#a8a49c') for y in (236,)) + box(238, 236, 243, 280, '#a8a49c'))
lay = 'translate(256 256) rotate(35) scale(0.98) translate(-256 -265)'
d, n = document('TOW_Missile', 512, [('Outline', outline(body, edge(1.2, .98)), lay), ('Fill', fill, lay)])
export(d, n, TEX + '/Weapon/ROCA_AntiArmor/TOW_Missile.png'); save(d, n, 'TOW_Missile')
