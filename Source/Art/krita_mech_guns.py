"""Main guns of the armoured walker besides the low-pressure cannon: the field recoilless gun and the light rapid-fire gun.

Run with the texture skill's krita_run.py (or exec after krita_common.py, then flush() in a second call). 512 px, muzzle to the right;
DRAW is the drawSize of the weapon def and sets the outline. Both are original designs in the language of the author's T82: a straight
axis over a stepped rail, a black gap between them, one drum with a gradient, one bright rod in front, few flat greys.
Order and rough proportions of the parts come from photographs: M40 (recoilless), RMK 30 and BK-27 (rapid-fire)."""
DRAW = 2.4
T0 = 'translate(0 0)'
OUT = TEX + '/Item/Equipment/WeaponRanged/ROCA/'
BLACK = '#000000'
BRIGHT, LIGHT, MID, GREY, LOW, DARK, DEEP = '#7b7d7d', '#666666', '#595959', '#4d4d4d', '#434343', '#383838', '#2c2e2e'
STEEL, STEEL_D = '#4f5454', '#303232'
OLIVE_L, OLIVE, OLIVE_D = '#6d6f5e', '#5c5d50', '#42433a'
BRASS, BRASS_D = '#a8812f', '#816328'


def gun(name, shapes, fill, at=T0):
    d, n = document(name, 512, [stroked('Gun', shapes, vanilla(DRAW), at, ('Fill', fill, at))])
    export(d, n, OUT + 'Gun_' + name + '.png')
    save(d, n, 'Mech_Gun_' + name)


def rod(x0, y0, x1, y1, w):
    """The bright lever in front of everything, with its dark pivot."""
    return line('M%g %gL%g %g' % (x0, y0, x1, y1), BRIGHT, w) + poly(ellipse(x0, y0, w * .28, w * .28), LOW)


# ---------------------------------------------------------------- field recoilless gun: long tube, perforated chamber, flared venturi, spotting rifle, two rounds on the rack
def recoilless():
    tube_ = [(226, 235), (488, 237), (488, 257), (226, 259)]
    muzzle = corners(480, 232, 506, 262)
    collar = corners(452, 234, 462, 260)
    chamber = [(98, 225), (210, 225), (232, 234), (232, 260), (210, 269), (98, 269)]
    ring = corners(90, 221, 102, 273)
    neck = corners(60, 236, 92, 258)
    cone = [(14, 217), (28, 217), (64, 235), (64, 259), (28, 277), (14, 277)]
    lip = corners(6, 213, 16, 281)
    rifle = [(122, 198), (130, 192), (192, 192), (200, 197), (200, 211), (122, 211)]
    rifle_barrel = corners(198, 198, 378, 207)
    mount1, mount2 = corners(134, 208, 150, 228), corners(180, 208, 194, 228)
    bracket = [(286, 192), (304, 192), (304, 290), (278, 290), (278, 278), (286, 272)]
    rail = [(98, 281), (282, 277), (282, 290), (190, 295), (180, 302), (98, 302)]
    gap = corners(98, 256, 300, 288)                                   # between the gun and its rail
    under = corners(134, 208, 194, 228)                                # under the spotting rifle
    def shell(y): return [(112, y), (204, y), (222, y + 3), (238, y + 7), (222, y + 11), (204, y + 14), (112, y + 14)]
    shells = [shell(302), shell(320)]
    strap1, strap2 = corners(124, 298, 136, 339), corners(180, 294, 192, 339)
    shapes = [tube_, muzzle, collar, chamber, ring, neck, cone, lip, rifle, rifle_barrel, mount1, mount2, bracket, rail, gap, under, strap1, strap2] + shells
    fill = (poly(mount1, DARK) + poly(mount2, DARK)
            + ''.join(poly(shell(y), a) + box(112, y, 170, y + 14, b) + box(168, y, 173, y + 14, DEEP) + box(204, y, 209, y + 14, '#b8a04a') for y, a, b in ((302, OLIVE_L, BRASS), (320, OLIVE, BRASS_D)))
            + poly(strap1, LOW) + poly(strap2, LOW)
            + poly(rail, GREY)
            + poly(neck, STEEL_D) + box(60, 236, 92, 246, STEEL)
            + poly(cone, LOW) + poly([(14, 217), (28, 217), (64, 235), (64, 246), (28, 249), (14, 249)], MID) + poly(lip, DARK) + box(6, 213, 16, 249, GREY)
            + poly(tube_, STEEL_D) + poly([(226, 235), (488, 237), (488, 247), (226, 248)], STEEL) + box(232, 235, 238, 259, '#262828')
            + poly(collar, LIGHT) + poly(muzzle, LOW) + box(480, 232, 506, 247, LIGHT)
            + shade(chamber, OLIVE_L, OLIVE, OLIVE_D) + ''.join(box(116 + 24 * k, 241, 131 + 24 * k, 249, OLIVE_D, 4) for k in range(4))
            + poly(ring, BRIGHT) + box(90, 249, 102, 273, LIGHT)
            + poly(rifle_barrel, STEEL) + poly(rifle, MID) + box(152, 199, 176, 205, DEEP)
            + poly(bracket, LOW) + box(286, 192, 304, 212, MID)
            + rod(108, 262, 84, 290, 13))
    gun('RecoillessGun', shapes + [[(100, 256), (114, 266), (90, 295), (78, 286)]], fill)


# ---------------------------------------------------------------- light rapid-fire gun: round drum under a low receiver, thick ribbed sleeve, thin barrel, heavy brake
def rapid():
    buffer = corners(8, 238, 32, 264)
    receiver = [(26, 233), (36, 225), (172, 225), (186, 232), (186, 272), (36, 272), (26, 265)]
    cover = [(60, 212), (128, 212), (142, 219), (142, 228), (60, 228)]
    ring1, ring2 = corners(182, 224, 193, 274), corners(306, 228, 317, 270)
    sleeve = corners(191, 230, 308, 268)
    step = [(315, 236), (350, 239), (350, 260), (315, 263)]
    barrel = [(348, 241), (456, 243), (456, 256), (348, 258)]
    brake = [(450, 238), (460, 233), (500, 233), (507, 238), (507, 261), (500, 266), (460, 266), (450, 261)]
    recoil, recoil_cap = corners(190, 276, 352, 286), corners(346, 273, 360, 289)
    yoke = [(315, 230), (331, 230), (331, 298), (290, 298), (290, 286), (315, 284)]
    rail = [(38, 278), (190, 278), (190, 286), (300, 286), (300, 298), (186, 301), (176, 295), (38, 295)]
    gap = corners(38, 258, 330, 292)
    drum = [(66, 296), (72, 290), (150, 290), (156, 296), (156, 332), (150, 338), (72, 338), (66, 332)]
    end1, end2 = corners(56, 295, 68, 333), corners(154, 295, 166, 333)
    shapes = [buffer, receiver, cover, ring1, ring2, sleeve, step, barrel, brake, recoil, recoil_cap, yoke, rail, gap, drum, end1, end2]
    round_ = lambda y, a, b: box(66, y, 102, y + 9, a) + poly([(102, y + 1), (118, y + 1), (131, y + 4.5), (118, y + 8), (102, y + 8)], b)
    fill = (poly(recoil, STEEL) + poly(recoil_cap, LIGHT)
            + poly(buffer, DARK) + poly(cover, LOW) + box(82, 212, 92, 228, DARK)
            + shade(receiver, LIGHT, '#5e5e5e', LOW)
            + box(60, 239, 138, 262, DEEP) + round_(241, BRASS, OLIVE_L) + round_(251.5, BRASS_D, OLIVE)
            + ''.join(box(148 + 10 * k, 240, 153 + 10 * k, 248, LOW) for k in range(3))
            + poly(barrel, STEEL_D) + poly([(348, 241), (456, 243), (456, 250), (348, 250)], STEEL)
            + poly(step, LOW) + poly([(315, 236), (350, 239), (350, 250), (315, 250)], MID)
            + shade(sleeve, '#626868', STEEL, STEEL_D) + ''.join(box(204, y, 294, y + 6, STEEL_D, 3) for y in (240, 252))
            + poly(ring1, BRIGHT) + poly(ring2, BRIGHT)
            + poly(brake, GREY) + poly([(450, 238), (460, 233), (500, 233), (507, 238), (507, 246), (450, 246)], LIGHT) + ''.join(box(466 + 13 * k, 240, 472 + 13 * k, 259, '#1c1c1c') for k in range(3))
            # the revolver loader lies along the axis: a fluted cylinder between two end plates
            + shade(drum, OLIVE_L, OLIVE, OLIVE_D) + ''.join(box(76, y, 146, y + 6, OLIVE_D if y < 320 else '#34352e', 3) for y in (302, 316))
            + poly(end1, LOW) + poly(end2, LOW)
            + poly(rail, GREY) + poly(yoke, LOW)
            + rod(174, 255, 200, 286, 12))
    gun('LightRapidGun', shapes + [[(168, 260), (179, 250), (206, 283), (196, 292)]], fill, 'translate(-2 0)')     # keeps the outline of the brake on the canvas


recoilless()
rapid()
