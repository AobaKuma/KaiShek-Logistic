"""Statue (full figure) and bust of Chiang Kai-shek, four sides each, with masks: figure = building material, plinth = fixed granite.
Also the great seated bronze on a 3x3 pedestal, see 'the great bronze'.

Run with the texture skill's krita_run.py. Body and head are the male outlines of the author's BodyBase.kra (statue_outlines.json, made by
statue_trace.py), so the figure has a pawn's proportions. Pose and dress follow the statues in the Cihu Memorial Sculpture Park:
Zhongshan suit with four flap pockets, bald head, moustache, a walking cane at his right side. No arms or legs, as on a pawn.
All points of the figure are in tile pixels (256 px = 1.5 cells); the plinths are in canvas pixels. East is drawn facing right with the
cane in front; the statue's west is its own picture, with the cane behind."""
import json
O = json.load(open(ART + '/statue_outlines.json'))    # for a trial with out=, copy the file there first
OUT = TEX + '/Building/Art/ROCA/'
LINE = .047                                    # cells: BodyBase's own outline, the same as vanilla furniture
LIGHT, BASE, SHADE, FOLD, DEEP = '#f6f6f6', '#dedede', '#b9b9b9', '#9a9a9a', '#6e6e6e'
STONE_TOP, STONE, STONE_LOW, STONE_DARK = '#928d85', '#716d66', '#5f5b55', '#45423e'      # darker than most figures, so the eye goes to the figure


def grad(p, stops, across=False):
    GRADIENTS[0] += 1
    g = 'stat%d' % GRADIENTS[0]
    return '<defs><linearGradient id="%s" x1="0" y1="0" x2="%d" y2="%d">%s</linearGradient></defs><polygon points="%s" fill="url(#%s)"/>' % (
        g, across, not across, ''.join('<stop offset="%g" stop-color="%s"/>' % s for s in stops), pts(p), g)
def stroke(p, color, w): return '<polyline points="%s" fill="none" stroke="%s" stroke-width="%g" stroke-linecap="round" stroke-linejoin="round"/>' % (pts(p), color, w)
def flip(p, about): return [(2 * about - x, y) for x, y in p][::-1]
def dot(x, y, r, color, ry=None): return poly(ellipse(x, y, r, ry or r), color)

BODY = {s: [tuple(q) for q in O['body_' + s]] for s in ('south', 'north', 'east')}
RAISE = 7      # the head stands this much higher than a pawn's, so that the collar shows
HEAD = {s: [tuple(q) for q in O['head_' + s]] for s in ('south', 'north', 'east')}
PUPIL = '#505050'      # a dark shade of the material: only the outline is black
EYE = {s: [tuple(q) for q in O['eye_' + s]] for s in ('left', 'right', 'side')}      # a lash and no brow, as on vanilla's statues
CX, FOOT = 127, 212      # middle, and where the cane meets the plinth


def flap_pocket(x0, y0, x1, y1, flap):
    m = (x0 + x1) / 2
    return box(x0, y0, x1, y1, SHADE, 2) + box(x0 + 2, y0, x1 - 2, y1 - 2, BASE, 2) + poly([(x0 - 1, y0), (x1 + 1, y0), (x1 + 1, y0 + flap * .75), (m, y0 + flap), (x0 - 1, y0 + flap * .75)], FOLD)
LEAF = [(CX - 1, 122), (CX - 11, 135), (CX - 25, 122), (CX - 22, 106), (CX - 1, 106)]
def suit_front(hem):
    """Collar, button row and pockets."""
    s = poly([(CX - 1.6, 122), (CX + 1.6, 122), (CX + 1.6, hem), (CX - 1.6, hem)], SHADE)
    s += poly([(CX - 24, 106), (CX + 24, 106), (CX + 20, 127), (CX, 124), (CX - 20, 127)], SHADE) + ''.join(poly(f, FOLD) for f in (LEAF, flip(LEAF, CX)))
    s += ''.join(dot(CX, y, 2.7, DEEP) for y in range(142, int(hem) - 6, 17))
    return s


# ------------------------------------------------------------------ head
def head(side):
    p = HEAD[side]
    if side == 'south':
        ears = [ellipse(87.5, 84, 5, 9), ellipse(166.5, 84, 5, 9)]
        fill = poly(ears[0], SHADE) + poly(ears[1], SHADE)
        fill += grad(p, ((0, BASE), (.2, LIGHT), (.55, LIGHT), (1, SHADE)))
        fill += poly(EYE['left'], PUPIL) + poly(EYE['right'], PUPIL)
        fill += poly([(124, 91), (130, 91), (132.5, 96), (121.5, 96)], SHADE)
        fill += poly(smooth([(127, 98.5), (132, 97.5), (138, 99.5), (141.5, 103.5), (135, 103.8), (127, 102.4), (119, 103.8), (112.5, 103.5), (116, 99.5), (122, 97.5)]), DEEP)
        fill += stroke([(115, 106.5), (120, 109.2), (127, 110.3), (134, 109.2), (139, 106.5)], FOLD, 2.2)
        return [p] + ears, fill
    if side == 'north':
        ears = [ellipse(87.5, 84, 5, 9), ellipse(167, 84, 5, 9)]
        fill = poly(ears[0], SHADE) + poly(ears[1], SHADE) + grad(p, ((0, BASE), (.25, LIGHT), (.5, BASE), (1, FOLD)))
        return [p] + ears, fill
    fill = grad(p, ((0, BASE), (.2, LIGHT), (.55, LIGHT), (1, SHADE)))
    fill += poly(smooth([(122, 80), (128, 75), (133, 79), (132, 89), (127, 95), (123, 90)]), FOLD) + poly(smooth([(125, 81), (128.5, 78.5), (130, 82), (128, 89), (125.5, 88)]), SHADE)
    fill += poly(EYE['side'], PUPIL)
    fill += poly(smooth([(172, 98.5), (165, 98.5), (157, 102.5), (154, 106), (162, 105.5), (171.5, 103.5)]), DEEP)
    fill += stroke([(158, 106.5), (162, 109.2), (168, 110)], FOLD, 2.2)
    return [p], fill


# ------------------------------------------------------------------ full figure
def cane(x):
    """Walking cane with a rounded handle, standing at x."""
    stick, grip = [(x - 2.8, 160), (x + 2.8, 160), (x + 2.4, FOOT), (x - 2.4, FOOT)], smooth([(x - 9, 156), (x + 7, 156), (x + 10, 160), (x + 7, 164), (x - 9, 164), (x - 12, 160)])
    return [stick, grip], poly(stick, FOLD) + poly(grip, SHADE)


def full(side):
    """(shapes, fill) of the body, as a pawn's: no arms and no legs."""
    torso = BODY['east' if side == 'west' else side]
    if side == 'south':
        fill = grad(torso, ((0, FOLD), (.22, BASE), (.45, LIGHT), (.75, BASE), (1, SHADE)))
        fill += flap_pocket(98, 138, 119, 159, 8) + flap_pocket(135, 138, 156, 159, 8) + flap_pocket(101, 173, 119, 193, 8) + flap_pocket(135, 173, 153, 193, 8) + suit_front(209)
    elif side == 'north':
        fill = grad(torso, ((0, FOLD), (.22, BASE), (.45, LIGHT), (.75, BASE), (1, SHADE))) + stroke([(CX, 120), (CX, 180)], SHADE, 2.6) + stroke([(CX, 180), (CX, 206)], FOLD, 3.2)
    else:
        fill = grad(torso, ((0, SHADE), (.4, BASE), (.75, LIGHT), (1, LIGHT)), True) + poly([(122, 104), (161, 104), (160, 120), (150, 131), (140, 122), (122, 118)], FOLD)
        fill += flap_pocket(130, 140, 149, 160, 8) + flap_pocket(113, 175, 134, 194, 8)
    return [torso], fill


# ------------------------------------------------------------------ bust
def bust(side):
    if side in ('south', 'north'):
        half = [(127, 98), (150, 98), (168, 103), (181, 113), (188, 128), (188, 143), (180, 155), (171, 163), (165, 172), (163, 176), (163, 176), (127, 179)]
        p = smooth(half + flip(half[1:-1], CX))
        fill = grad(p, ((0, FOLD), (.22, BASE), (.45, LIGHT), (1, SHADE)))
        fill += ''.join(stroke(q, FOLD, 2.4) for q in ([(168, 122), (169, 140), (166, 158)], [(86, 122), (85, 140), (88, 158)]))
        fill += flap_pocket(93, 143, 118, 167, 9) + flap_pocket(136, 143, 161, 167, 9) + suit_front(178) if side == 'south' else stroke([(CX, 120), (CX, 177)], SHADE, 2.6)
        return [p], fill
    p = smooth([(112, 95), (100, 101), (92, 115), (91, 132), (96, 150), (102, 164), (104, 176), (104, 176), (128, 179), (150, 176), (150, 176), (155, 164), (165, 150), (168, 134), (164, 116), (155, 102), (140, 95)])
    fill = grad(p, ((0, SHADE), (.4, BASE), (.75, LIGHT), (1, LIGHT)), True) + poly([(122, 104), (161, 104), (163, 120), (150, 131), (140, 122), (122, 118)], FOLD)
    fill += stroke([(112, 117), (105, 130), (106, 147), (113, 162)], FOLD, 2.4) + stroke([(134, 126), (137, 142), (133, 160)], FOLD, 2.4)
    return [p], fill


# ------------------------------------------------------------------ plinths, canvas pixels
def block(x0, x1, top, edge, low, light=STONE_TOP, front=STONE):
    """A stone block seen from the front and above: top face from top to edge, front from edge to low."""
    return corners(x0, top, x1, low), box(x0, top, x1, edge, light) + box(x0, edge, x1, low, front) + box(x0, low - 5, x1, low, STONE_LOW)
def plate(x0, y0, x1, y1): return box(x0, y0, x1, y1, STONE_DARK, 2) + box(x0 + 3, y0 + 3, x1 - 3, y1 - 3, '#c2a25a') + box(x0 + 9, y0 + 7, x1 - 9, y0 + 10, '#7c6430') + box(x0 + 9, y1 - 10, x1 - 9, y1 - 7, '#7c6430')
def plinth(kind, side):
    parts = ([block(178, 334, 266, 308, 332), block(188, 324, 224, 272, 308)] if kind == 'Statue' else
             [block(172, 340, 306, 346, 372), block(184, 328, 258, 290, 346), block(184, 328, 230, 274, 290)])
    shapes, fill = [p for p, _ in parts], ''
    for i, (p, f) in enumerate(parts):
        if i: fill += box(p[0][0], p[2][1], p[1][0], p[2][1] + 7, STONE_LOW)      # shadow at its foot
        fill += f
    if side == 'south': fill += plate(228, 278, 284, 299) if kind == 'Statue' else plate(222, 304, 290, 333)
    return shapes, fill


def view(kind, side):
    face = 'east' if side == 'west' else side
    draw, scale, foot, ground = (3, 1.25, FOOT, 256) if kind == 'Statue' else (2, 1.45, 179, 262)
    px = LINE * 512 / draw
    centre = {'south': 127, 'north': 127, 'east': 128}[face]
    t = 'translate(%g %g) scale(%g %g)' % (256 - centre * scale * (-1 if side == 'west' else 1), ground - foot * scale, scale * (-1 if side == 'west' else 1), scale)
    bs, bf = (full if kind == 'Statue' else bust)(side)
    if kind == 'Bust' and side == 'west': bs, bf = bust('east')
    hs, hf = head(face)
    up = t + ' translate(0 %g)' % -RAISE
    ps, pf = plinth(kind, side)
    figure = [stroked('Figure', bs, px, t, ('Suit', bf, t))]
    if kind == 'Statue':
        cs, cf = cane({'south': 86, 'north': 168, 'east': 164, 'west': 164}[side])
        figure.append(stroked('Cane', cs, px, t, ('Stick', cf, t)))
        bs = bs + cs
    red = ''.join('<polygon points="%s" fill="#ff0000" stroke="#ff0000" stroke-width="%g" stroke-linejoin="round"/>' % (pts(p), 7 / scale) for p in bs + [[(x, y - RAISE) for x, y in q] for q in hs])
    name = 'Chiang' + kind
    d, n = document('%s_%s' % (name, side), 512, [
        stroked('Plinth', ps, px, '', ('Stone', pf, '')),
        *(figure if side in ('south', 'east') else figure[::-1]),      # the cane is on his right: behind him from the back and the left
        stroked('Head', hs, px, up, ('Face', hf, up)),
        ('Mask ground', box(0, 0, 512, 512, '#000000'), ''), ('Mask figure', red, t)])
    export(d, n, OUT + '%s_%s.png' % (name, side))
    export(d, n, OUT + '%s_%sm.png' % (name, side), 'Mask')
    save(d, n, '%s_%s' % (name, side))


# ------------------------------------------------------------------ the great bronze, 3x3
"""After the seated bronze in the Chiang Kai-shek Memorial Hall, Taipei: long robe over the knees, armchair whose back steps down to the
arms, a bronze slab under it, a granite pedestal with an inscription panel. The bottom step fills the 3x3 tiles.
The side is seen as vanilla's Royalty thrones are: from above, so the width of the chair shows as height. The back's top runs up the
picture in steps, the far arm shows behind the lap, the lap and the slab show their tops, and the near side of the chair is short.
1024 px = 5 cells; the figure in tile pixels at SEAT, the stone in canvas pixels. No hands or feet, like the other two."""
# Sizes and heights are the author's, from their hand-edited ChiangMemorial_south.kra: a deep slab, the robe standing in front of the chair.
SEAT = 2.3139
ROBE_Y = -26.3                                                        # where tile y = 0 of the figure lies; the same from every side
CHAIR_Y = {'south': -46.75, 'east': -6.8, 'north': ROBE_Y}            # what is nearer to the camera stands lower: the robe from the front, the chair's side and back otherwise
STEP, STEP_IN = '#7f7a72', '#77726a'      # the bottom step lies lower, so it is darker than the pedestal's top


def slab():
    x0, x1 = 303.5, 720.5
    return corners(x0, 256, x1, 590), box(x0, 256, x1, 566.4, LIGHT) + box(x0, 566.4, x1, 590, SHADE) + box(x0, 583.5, x1, 590, FOLD)
def recess(p, face=SHADE): return poly(p, FOLD) + poly([(x + (1.6 if x < CX else -1.6), y + (2.4 if y < 180 else -1.6)) for x, y in p], face)


def chair(side):
    if side == 'east':
        back = corners(62, 74, 87, 232)
        rail = [(84, 157), (160, 157)] + ellipse(160, 165.5, 9, 8.5)[-8:] + ellipse(160, 165.5, 9, 8.5)[:9] + [(160, 174), (84, 174)]
        panel = smooth([(80, 172), (80, 172), (160, 172), (160, 172), (156, 190), (160, 208), (166, 232), (166, 232), (80, 232), (80, 232)])
        # the back, from far to near: top of its middle, side of the middle, top of the lower step, side of the step
        fill = box(62, 74, 87, 103, LIGHT) + box(62, 103, 87, 128, SHADE) + box(62, 128, 87, 144, LIGHT) + box(62, 144, 87, 232, SHADE)
        fill += poly(panel, BASE) + box(92, 181, 150, 205, FOLD, 2) + box(95, 185, 147, 205, SHADE, 1)
        fill += box(87, 211, 158, 216, SHADE) + poly(smooth([(98, 232), (98, 232), (104, 224), (124, 221), (142, 224), (149, 232), (149, 232)]), FOLD)
        fill += poly(corners(87, 172, 157, 177), FOLD) + poly(rail, SHADE) + poly([(84, 157), (160, 157), (165, 158.5), (168, 162), (168, 167), (84, 167)], LIGHT)
        return [back, rail, panel], fill
    top = 100 if side == 'south' else 104
    half = [(CX, top - 3), (165, top), (176, top + 4), (179, top + 12), (180, 122), (190, 127), (194, 136), (195, 148), (203, 153), (204, 160), (204, 160)]
    back = smooth(half[:-1] + [(204, 160), (204, 232), (204, 232)] + flip([(204, 160), (204, 232), (204, 232)], CX) + flip(half[1:-1], CX))
    if side == 'north':
        fill = grad(back, ((0, LIGHT), (.3, BASE), (1, SHADE)))
        fill += recess([(88, 120), (166, 120), (166, 208), (88, 208)], BASE) + ''.join(box(x, 170, x + 17, 208, SHADE, 1) for x in (60, 177))
        return [back], fill
    fill = grad(back, ((0, BASE), (.4, SHADE), (1, FOLD)))
    arms, posts = [], []
    for m in (False, True):
        arm, post = smooth([(181, 158), (188, 155), (202, 155), (209, 159), (210, 168), (205, 175), (186, 175), (180, 168)]), smooth([(184, 173), (184, 173), (206, 173), (206, 173), (202, 190), (206, 208), (210, 232), (210, 232), (182, 232), (182, 232)])
        if m: arm, post = flip(arm, CX), flip(post, CX)
        arms.append(arm); posts.append(post)
        x = 195 if not m else 59
        fill += poly(post, SHADE) + box(x - 5, 184, x + 5, 224, FOLD, 1) + poly(arm, LIGHT)
    return [back] + arms + posts, fill


def robe(side):
    """Long robe of a seated man: sleeves on the arms of the chair, skirt over the knees."""
    if side == 'north':
        p = smooth([(CX, 98), (148, 100), (164, 108), (172, 124), (172, 150), (172, 150), (82, 150), (82, 150), (82, 124), (90, 108), (106, 100)])
        return [p], grad(p, ((0, SHADE), (.4, BASE), (1, BASE)))
    if side == 'east':
        p = smooth([(118, 96), (103, 104), (92, 122), (89, 145), (89, 200), (100, 232), (100, 232), (193, 232), (193, 232), (190, 204), (195, 180), (196, 158), (192, 145), (180, 138), (164, 136), (158, 127), (153, 110), (142, 97)])
        fill = grad(p, ((0, SHADE), (.4, BASE), (.7, LIGHT), (1, LIGHT)), True)
        fill += poly([(140, 172), (188, 171), (194, 166), (194, 180), (188, 206), (191, 231), (140, 231)], BASE)                 # near side of the skirt, below the lap
        fill += stroke([(150, 154), (168, 156), (186, 154)], SHADE, 3.4)                                                       # between the two knees
        fill += ''.join(stroke(q, FOLD, 2.6) for q in ([(183, 180), (179, 204), (180, 222)], [(171, 180), (171, 204), (171, 222)]))
        fill += poly(smooth([(110, 116), (120, 114), (130, 122), (138, 143), (152, 155), (157, 162), (157, 174), (157, 174), (104, 174), (104, 174), (99, 150), (103, 128)]), BASE)      # near sleeve, on the arm
        fill += stroke([(130, 122), (138, 143), (152, 155), (157, 163)], FOLD, 2.6) + stroke([(110, 138), (114, 151), (126, 160)], FOLD, 2.6)
        fill += poly([(122, 101), (146, 102), (152, 111), (145, 119), (124, 114)], FOLD)
        return [p], fill
    half = [(CX, 97), (146, 99), (161, 107), (173, 125), (184, 146), (191, 159), (189, 168), (180, 173), (176, 180), (178, 202), (183, 232), (183, 232), (CX, 232)]
    p = smooth(half + flip(half[1:-1], CX))
    fill = grad(p, ((0, SHADE), (.18, BASE), (.4, LIGHT), (.55, BASE), (1, SHADE)))
    skirt = [(84, 176), (170, 176), (180, 230), (74, 230)]      # inside the robe, or its light edge shows past the mask
    knees = [smooth([(86, 178), (94, 171), (110, 171), (121, 178), (118, 190), (106, 196), (93, 193), (86, 187)])]
    knees.append(flip(knees[0], CX))
    fill += poly(skirt, BASE) + poly(smooth([(CX, 178), (118, 200), (116, 232), (116, 232), (138, 232), (138, 232), (136, 200)]), SHADE) + ''.join(poly(k, LIGHT) for k in knees)
    folds = [[(162, 122), (164, 142), (173, 164)], [(173, 194), (174, 210), (177, 226)], [(152, 200), (155, 214), (156, 228)], [(136, 188), (133, 200), (134, 226)]]
    fill += ''.join(stroke(q, FOLD, 2.6) + stroke(flip(q, CX), FOLD, 2.6) for q in folds)
    fill += stroke([(98, 170), (112, 166), (142, 166), (156, 170)], FOLD, 2.6)                                      # the fold at the hips
    fill += poly([(108, 104), (146, 104), (143, 117), (CX, 121), (111, 117)], FOLD) + poly([(CX - 1.5, 112), (CX + 1.5, 112), (CX + 1.5, 164), (CX - 1.5, 164)], SHADE)
    fill += ''.join(box(CX - 9, y, CX + 9, y + 3.4, DEEP, 1.6) for y in (130, 143, 156))                             # frog buttons
    return [p], fill


def pedestal(side):
    """Bottom step over the whole 3x3, pedestal on it; the pedestal's top darkens towards the back."""
    step = corners(224, 224, 800, 824)
    fill = box(224, 224, 800, 788, STEP) + box(233, 233, 791, 779, STEP_IN) + box(224, 788, 800, 824, STONE_LOW)
    top, front, low, x0, x1 = 246, 619, 748, 272, 752
    fill += box(x0 - 10, 352, x1 + 10, low + 12, STONE_LOW)                                                          # its shadow on the step
    fill += grad(corners(x0, top, x1, front), ((0, STONE_LOW), (.4, STONE_TOP), (1, STONE_TOP))) + box(x0, front, x1, low, STONE) + box(x0, low - 8, x1, low, STONE_LOW)
    if side == 'south':
        fill += box(332, 639.75, 692, 723.75, STONE_DARK, 3) + box(338, 645.75, 686, 717.75, '#74503f', 1)
        fill += ''.join(box(x, 658.75, x + 9, 705.75 - (14 if i % 4 == 3 else 0), '#a07a50', 2) for i, x in enumerate(range(355, 672, 28)))      # upright lines of characters
    else: fill += box(332, 639.75, 692, 723.75, STONE_LOW, 3)
    return [step, corners(x0, top, x1, low)], fill


def memorial(side):
    px, left = LINE * 1024 / 5, 512 - (127.5 if side == 'east' else 127) * SEAT
    def at_y(y): return 'translate(%g %g) scale(%g)' % (left, y, SEAT)
    robe_t, chair_t, head_y = at_y(ROBE_Y), at_y(CHAIR_Y[side]), ROBE_Y - RAISE * SEAT
    (ps, pf), (cs, cf), (rs, rf), (hs, hf), (bs, bf) = pedestal(side), chair(side), robe(side), head(side), slab()
    far = [(120, 112), (160, 112)] + ellipse(160, 119, 9, 7)[-8:] + ellipse(160, 119, 9, 7)[:9] + [(160, 140), (120, 140)]
    layers = {'Slab': stroked('Slab', [bs], px, '', ('Bronze slab', bf, '')), 'Chair': stroked('Chair', cs, px, chair_t, ('Armchair', cf, chair_t)),
              'Robe': stroked('Robe', rs, px, robe_t, ('Cloth', rf, robe_t)), 'Head': stroked('Head', hs, px, at_y(head_y), ('Face', hf, at_y(head_y))),
              'Far': stroked('Far arm', [far], px, chair_t, ('Far armrest', poly(far, LIGHT) + box(120, 124, 172, 142, SHADE), chair_t))}
    order = {'south': 'Slab Chair Robe Head', 'north': 'Slab Robe Head Chair', 'east': 'Slab Far Robe Chair Head'}[side].split()
    figure = [bs] + [[(left + x * SEAT, y0 + y * SEAT) for x, y in p] for shapes, y0 in ((cs + ([far] if side == 'east' else []), CHAIR_Y[side]), (rs, ROBE_Y), (hs, head_y)) for p in shapes]
    red = ''.join('<polygon points="%s" fill="#ff0000" stroke="#ff0000" stroke-width="7" stroke-linejoin="round"/>' % pts(p) for p in figure)
    name = 'ChiangMemorial_' + side
    d, n = document(name, 1024, [stroked('Pedestal', ps, px, '', ('Stone', pf, ''))] + [layers[k] for k in order] + [
        ('Mask ground', box(0, 0, 1024, 1024, '#000000'), ''), ('Mask figure', red, '')])
    export(d, n, OUT + name + '.png')
    export(d, n, OUT + name + 'm.png', 'Mask')
    save(d, n, name)


# ------------------------------------------------------------------ living bronze (Anomaly)
"""The same two figures come to life, off their plinth and pedestal, with glowing eyes. Canvas centre = where the pawn stands.
The glow is not in the mask, so it keeps its colour; bronze_awakened.py makes the allied set with blue light from these."""
GLOW = '#e23521'


def living(kind, side):
    global PUPIL
    great = kind == 'LivingGreat'
    face = 'east' if side == 'west' else side
    size, cells = (1024, 5) if great else (512, 3)
    scale = SEAT if great else 1.25
    px, left = LINE * size / cells, size / 2 - {'south': 127, 'north': 127, 'east': 128}[face] * scale
    pupil, PUPIL = PUPIL, GLOW
    hs, hf = head(face)
    PUPIL = pupil
    up = 240 if great else 104                                           # from where the statue's figure lies to the middle of the canvas
    base = (ROBE_Y if great else 256 - FOOT * scale) + up
    def at_y(y): return 'translate(%g %g) scale(%g)' % (left, y, scale) if side != 'west' else 'translate(%g %g) scale(%g %g)' % (size - left, y, -scale, scale)
    head_y = base - RAISE * scale
    if great:
        chair_y = CHAIR_Y[side] + up
        (cs, cf), (bs, bf) = chair(side), robe(side)
        parts = {'Chair': (cs, cf, chair_y), 'Robe': (bs, bf, base), 'Head': (hs, hf, head_y)}
        if side == 'east':
            far = [(120, 112), (160, 112)] + ellipse(160, 119, 9, 7)[-8:] + ellipse(160, 119, 9, 7)[:9] + [(160, 140), (120, 140)]
            parts['Far'] = ([far], poly(far, LIGHT) + box(120, 124, 172, 142, SHADE), chair_y)
        order = {'south': 'Chair Robe Head', 'north': 'Robe Head Chair', 'east': 'Far Robe Chair Head'}[side].split()
    else:
        (bs, bf), (cs, cf) = full(side), cane({'south': 86, 'north': 168, 'east': 164, 'west': 164}[side])
        parts = {'Suit': (bs, bf, base), 'Cane': (cs, cf, base), 'Head': (hs, hf, head_y)}
        order = ('Suit Cane Head' if side in ('south', 'east') else 'Cane Suit Head').split()
    red = ''
    for k in order:
        shapes, fill, y = parts[k]
        red += '<g transform="%s">%s</g>' % (at_y(y), ''.join('<polygon points="%s" fill="#ff0000" stroke="#ff0000" stroke-width="%g" stroke-linejoin="round"/>' % (pts(p), 7 / scale) for p in shapes))
    eyes = {'south': ('left', 'right'), 'east': ('side',), 'north': ()}[face]
    dark = '<g transform="%s">%s</g>' % (at_y(head_y), ''.join(poly(EYE[e], '#000000') for e in eyes))
    name = 'LivingBronze' + ('Great' if great else '')
    d, n = document('%s_%s' % (name, side), size, [stroked(k, parts[k][0], px, at_y(parts[k][2]), (k + ' fill', parts[k][1], at_y(parts[k][2]))) for k in order] + [
        ('Mask ground', box(0, 0, size, size, '#000000'), ''), ('Mask figure', red, ''), ('Mask glow', dark, '')])
    folder = TEX + '/Pawn/Entity/ROCA/'
    export(d, n, folder + '%s_%s.png' % (name, side))
    export(d, n, folder + '%sMask_%s.png' % (name, side), 'Mask')
    save(d, n, '%s_%s' % (name, side))


import builtins
KINDS = getattr(builtins, 'STATUE_KINDS', ('Statue', 'Bust', 'Memorial', 'Living'))      # set builtins.STATUE_KINDS to redraw only some
for kind in KINDS:
    for side in ('south', 'east', 'north', 'west') if kind in ('Statue', 'Living') else ('south', 'east', 'north'):
        memorial(side) if kind == 'Memorial' else living(kind, side) if kind.startswith('Living') else view(kind, side)
