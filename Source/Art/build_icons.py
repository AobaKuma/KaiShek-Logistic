"""FFF-style UI icon definitions (256x256). Writes Source/Art/Icons/*.svg and icons.json;
the same layers are then built in Krita (Source/Art/Krita/*.kra) and exported to Textures/UI.
Style: flat fills, 8 px pure black rounded outline behind every object;
parts of one object share a single outline, so no black line runs between them."""
import json, math, os
HERE = os.path.dirname(os.path.abspath(__file__))
LIGHT, MID, DARK, DEEP = '#c0c0c0', '#a6a6a6', '#727272', '#4a4a4a'
ORANGE, BLUE, TAN, TAN2, WHITE, BLACK = '#da5015', '#23b4ee', '#d6af6d', '#9b8754', '#f0f0f0', '#000000'

def obj(name, *parts, t=''):
    """parts: (path, fill) is outlined; (path, fill, 0) is inner detail without outline."""
    return dict(name=name, t=t, parts=[(p[0], p[1], len(p) == 2) for p in parts])
def poly(*pts): return 'M' + ' L'.join('%.2f %.2f' % p for p in pts) + ' Z'
def rect(x, y, w, h): return poly((x, y), (x+w, y), (x+w, y+h), (x, y+h))
def P(cx, cy, r, a): return cx + r*math.cos(math.radians(a)), cy + r*math.sin(math.radians(a))
def band(cx, cy, r, w, a0, a1):
    a, b, c, d = P(cx, cy, r+w/2, a0), P(cx, cy, r+w/2, a1), P(cx, cy, r-w/2, a1), P(cx, cy, r-w/2, a0)
    l = int(a1-a0 > 180)
    return 'M%.2f %.2f A%g %g 0 %d 1 %.2f %.2f L%.2f %.2f A%g %g 0 %d 0 %.2f %.2f Z' % (
        *a, r+w/2, r+w/2, l, *b, *c, r-w/2, r-w/2, l, *d)
def circle(cx, cy, r):
    return 'M%g %g A%g %g 0 1 1 %g %g A%g %g 0 1 1 %g %g Z' % (cx-r, cy, r, r, cx+r, cy, r, r, cx-r, cy)
def ring(cx, cy, r, w):
    a, b = r+w/2, r-w/2
    return circle(cx, cy, a) + ' M%g %g A%g %g 0 1 0 %g %g A%g %g 0 1 0 %g %g Z' % (cx-b, cy, b, b, cx+b, cy, b, b, cx-b, cy)
def star(cx, cy, r, k=.42):
    return poly(*[P(cx, cy, r if i % 2 == 0 else r*k, -90+36*i) for i in range(10)])
def cross(cx, cy, r, w):
    h = w/2
    return poly((cx-h,cy-r),(cx+h,cy-r),(cx+h,cy-h),(cx+r,cy-h),(cx+r,cy+h),(cx+h,cy+h),(cx+h,cy+r),(cx-h,cy+r),(cx-h,cy+h),(cx-r,cy+h),(cx-r,cy-h),(cx-h,cy-h))
def T(x, y, s=1, r=0): return 'translate(%g %g) rotate(%g) scale(%g)' % (x, y, r, s)

def cancel(cx, cy, r=36): return obj('cancel', (cross(0, 0, r*1.2, r*.44), ORANGE), t=T(cx, cy, 1, 45))
def soldier(name, x, y, s, body=LIGHT, helmet=DARK, face=MID):
    return obj(name,
        ('M2 122 L2 106 Q4 88 30 84 L70 84 Q96 88 98 106 L98 122 Z', body),
        ('M27 40 L73 40 L73 62 Q70 80 50 82 Q30 80 27 62 Z', face),
        ('M15 50 Q12 6 50 6 Q88 6 85 50 L74 50 L70 42 L30 42 L26 50 Z', helmet),
        (rect(34, 96, 10, 26), helmet, 0), (rect(56, 96, 10, 26), helmet, 0), t=T(x, y, s))
def rounds(x, y, n=3, w=22, h=46, gap=7):
    out = []
    for i in range(n):
        a = x+i*(w+gap)
        out.append((poly((a+w*.25, y), (a+w*.75, y), (a+w, y+h*.27), (a+w, y+h), (a, y+h), (a, y+h*.27)), TAN))
    return obj('rounds', *out)
def crosshair(cx, cy, r=46, w=12):
    return obj('crosshair', (ring(cx, cy, r, w), ORANGE), *[(rect(cx+dx-(w/2 if dx == 0 else 21), cy+dy-(w/2 if dy == 0 else 21), w if dx == 0 else 42, w if dy == 0 else 42), ORANGE)
        for dx, dy in ((0, -r), (0, r), (-r, 0), (r, 0))])
def pin(x, y, s=1):
    return obj('pin', ('M0 0 L-24 -40 Q-32 -56 -26 -70 A29 29 0 0 1 26 -70 Q32 -56 24 -40 Z', ORANGE), (circle(0, -60, 11), BLACK, 0), t=T(x, y, s))
def page(name, x, y, r, w, h, fill, *lines):
    return obj(name, (rect(0, 0, w, h), fill), *[(rect(*l), DARK, 0) for l in lines], t=T(x, y, 1, r))

def ubgl(active):
    g, r = (ORANGE, LIGHT) if active == 'grenade' else (LIGHT, ORANGE)
    d = DARK if active == 'grenade' else '#96370f'
    gun = obj('rifle',
        (poly((13,48),(62,48),(62,74),(13,74)), d),                                    # magazine
        (poly((13,90),(52,102),(45,124),(13,114)), d),                                 # grip
        (poly((-10,-84),(10,-84),(10,-10),(16,-10),(16,116),(4,128),(4,144),(32,164),(32,196),(-20,196),(-20,-10),(-10,-10)), r),  # body
        (poly((16,-40),(44,-40),(44,28),(16,28)), g),                                  # launcher
        t=T(158, 86, .88, 45))
    ammo = (obj('grenade', ('M190 214 L190 200 Q190 176 209 176 Q228 176 228 200 L228 214 Z', ORANGE), (rect(188, 214, 42, 30), TAN))
            if active == 'grenade' else rounds(168, 196, 3, 20, 46, 6))
    return [gun, ammo]

ICONS = {
 'Ability_Charge': [
    soldier('soldier_rear', 126, 8, 1.05, MID, DEEP, DARK), soldier('soldier_front', 34, 22, 1.2),
    obj('arrow', ('M14 196 L150 196 L150 168 L242 242 L14 242 Z', BLUE))],
 'Ability_CombatFirstAid': [
    obj('case', ('M72 84 L72 22 L184 22 L184 84 L164 84 L164 42 L92 42 L92 84 Z', DARK), (rect(14, 80, 228, 160), LIGHT)),
    obj('cross', (cross(128, 160, 60, 40), ORANGE, 0))],
 'Ability_FireSupport': [
    soldier('soldier_rear', 10, 40, 1.0, MID, DEEP, DARK), soldier('soldier_front', 40, 92, 1.24),
    crosshair(176, 78), rounds(162, 192)],
 'Ability_QuickFire': [
    obj('rifle', (poly((198,60),(204,36),(218,54),(240,44),(231,71),(240,98),(218,88),(204,106),(198,82)), ORANGE),
        (poly((64,86),(90,86),(82,132),(56,132)), DARK), (rect(106, 86, 28, 52), DARK),
        (poly((12,50),(150,50),(150,61),(200,61),(200,81),(150,81),(150,92),(64,92),(38,114),(12,114)), LIGHT)),
    obj('cycle', (band(190, 180, 44, 15, -40, 92), BLUE), (band(190, 180, 44, 15, 140, 272), BLUE),
        (poly((190,246),(190,202),(162,224)), BLUE), (poly((190,114),(190,158),(218,136)), BLUE)),
    rounds(181, 161, 1, 18, 38)],
 'Ability_AvengerStrafe': [
    obj('sweep', *[(poly((112,y0),(236,y1-9),(236,y1+9)), ORANGE) for y0, y1 in ((112, 34), (126, 88), (140, 146), (154, 204))]),
    obj('gun', (poly((14,92),(74,92),(74,176),(14,176)), LIGHT), (poly((74,112),(150,112),(150,154),(74,154)), DARK), (rect(28, 176, 34, 40), MID),
        (rect(28, 108, 32, 14), DARK, 0), (rect(28, 134, 32, 14), DARK, 0))],
 'Ability_Surrender': [
    obj('flag', (rect(150, 12, 11, 118), TAN2), ('M161 14 Q184 4 204 16 Q224 28 246 16 L246 76 Q224 88 204 76 Q184 64 161 74 Z', WHITE)),
    obj('waves', (band(112, 160, 62, 15, -32, 32), ORANGE), (band(112, 160, 92, 15, -32, 32), ORANGE), (band(112, 160, 122, 15, -30, 32), ORANGE)),
    obj('megaphone', (poly((44,184),(72,184),(84,236),(56,236)), DARK), (poly((10,136),(50,136),(50,186),(10,186)), DARK),
        (poly((48,134),(136,86),(136,236),(48,188)), LIGHT), (rect(122, 86, 14, 150), DARK, 0))],
 'Ability_SmokeGrenades': [
    obj('cloud', *[(circle(x, y, r), LIGHT) for x, y, r in ((98, 74, 38), (148, 52, 42), (204, 72, 40), (206, 130, 38), (152, 110, 48))], (circle(148, 54, 28), WHITE, 0), (circle(204, 76, 24), WHITE, 0), (circle(194, 134, 20), MID, 0)),
    obj('dischargers', (poly((170,150),(146,126),(84,188),(108,212)), DARK), (poly((132,112),(108,88),(46,150),(70,174)), DARK), (poly((170,150),(146,126),(132,140),(156,164)), ORANGE, 0), (poly((132,112),(108,88),(94,102),(118,126)), ORANGE, 0), (poly((118,206),(52,140),(20,172),(86,238)), MID))],
 'Command_CallSupport': [
    obj('radio', (rect(116, 14, 24, 100), DARK), (rect(60, 106, 136, 136), LIGHT), (rect(82, 128, 92, 40), DARK, 0)),
    obj('waves', *[(band(128, 56, q, 18, a-h, a+h), BLUE) for a in (0, 180) for q, h in ((50, 30), (88, 26))])],
 'Command_Ceremony': [
    obj('medal', (poly((76,10),(180,10),(152,122),(104,122)), BLUE), (poly((112,10),(144,10),(136,122),(120,122)), WHITE, 0), (rect(98, 112, 60, 18), DARK), (circle(128, 184, 60), TAN), (circle(128, 184, 46), TAN2, 0)),
    obj('star', (star(128, 187, 44, .45), WHITE, 0))],
 'Command_Discharge': [
    page('file', 34, 12, 0, 160, 214, MID, (96, 24, 46, 14), (96, 48, 46, 10), (96, 68, 30, 10), (18, 112, 124, 12), (18, 136, 124, 12), (18, 160, 80, 12), (18, 184, 60, 12)),
    obj('photo', (rect(52, 32, 62, 72), DEEP, 0), ('M56 104 Q56 82 74 80 L92 80 Q110 82 110 104 Z', LIGHT, 0), (circle(83, 62, 16), LIGHT, 0)),
    cancel(190, 190, 46)],
 'Command_Promote': [
    obj('chevrons', *[(poly((14,y+58),(84,y),(154,y+58),(154,y+100),(84,y+42),(14,y+100)), TAN) for y in (20, 80, 140)]),
    obj('arrow', (poly((207,60),(243,114),(222,114),(222,224),(192,224),(192,114),(171,114)), BLUE))],
 'Command_ServiceRecord': [
    page('back', 70, 10, 8, 150, 196, DARK),
    page('file', 22, 28, 0, 160, 214, LIGHT, (96, 24, 46, 14), (96, 48, 46, 10), (96, 68, 30, 10), (18, 112, 124, 12), (18, 136, 124, 12), (18, 160, 80, 12), (18, 184, 60, 12)),
    obj('photo', (rect(40, 48, 62, 72), DEEP, 0), ('M44 120 Q44 98 62 96 L80 96 Q98 98 98 120 Z', MID, 0), (circle(71, 78, 16), MID, 0)),
    obj('seal', (poly((166,200),(190,200),(186,246),(174,236),(160,246)), BLUE), (poly((194,200),(218,200),(224,246),(210,236),(198,246)), BLUE),
        (circle(192, 182, 36), BLUE), (star(192, 184, 26, .45), WHITE, 0))],
 'Command_UnlockContainer': [
    obj('container', (poly((14,72),(158,24),(236,56),(92,104)), LIGHT), (poly((14,72),(92,104),(92,212),(14,180)), DARK), (poly((92,104),(236,56),(236,164),(92,212)), MID),
        *[(poly((x,122-(x-92)/3),(x+14,122-(x-78)/3),(x+14,194-(x-78)/3),(x,194-(x-92)/3)), DARK, 0) for x in (106, 134, 162, 190, 218)],
        (poly((49,90),(57,93),(57,194),(49,191)), DEEP, 0), *[(poly((x,134+(x-14)*.41),(x+18,141.4+(x-14)*.41),(x+18,153.4+(x-14)*.41),(x,146+(x-14)*.41)), LIGHT, 0) for x in (26, 62)]),
    obj('padlock', ('M146 172 L146 128 A36 36 0 0 1 218 128 L218 140 L198 140 L198 128 A16 16 0 0 0 166 128 L166 172 Z', WHITE), (rect(126, 166, 116, 76), ORANGE),
        (circle(184, 196, 12), BLACK, 0), (poly((179,196),(189,196),(193,224),(175,224)), BLACK, 0))],
 'Icon_UBGL_icon_grenade': ubgl('grenade'),
 'Icon_UBGL_icon_rifle': ubgl('rifle'),
}

def layer(o):
    under = ''.join('<path d="%s" fill="#000000" stroke="#000000" stroke-width="16" stroke-linejoin="round"/>' % d for d, f, k in o['parts'] if k)
    over = ''.join('<path d="%s" fill="%s" fill-rule="evenodd" stroke="none"/>' % (d, f) for d, f, k in o['parts'])
    return '<g%s>%s%s</g>' % (' transform="%s"' % o['t'] if o['t'] else '', under, over)
HEAD = '<svg xmlns="http://www.w3.org/2000/svg" width="%s" height="%s" viewBox="0 0 256 256">'
if __name__ == '__main__':
    dump = {}
    for n, os_ in ICONS.items():
        dump[n] = [(o['name'], HEAD % ('256pt', '256pt') + layer(o) + '</svg>') for o in os_]
        open(os.path.join(HERE, 'Icons', n + '.svg'), 'w', encoding='utf-8').write(HEAD % (128, 128) + '\n' + '\n'.join(map(layer, os_)) + '\n</svg>\n')
    json.dump(dump, open(os.path.join(HERE, 'Krita', 'icons.json'), 'w'))
