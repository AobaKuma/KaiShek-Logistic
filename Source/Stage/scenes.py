"""The scenes of the Workshop pictures, written as stage files for the running game (run_stage.ps1).

python Source/Stage/scenes.py <data folder> [name ...]      e.g. 02_front 04_fire; without names: all of them
Positions are cells of a 60 x 40 stage; the camera line gives the middle and half the height of the picture."""
import os, sys

KIT = 'bare=1 wear=ROCA_BDUPants,ROCA_Apparel_FieldUniform,ROCA_Apparel_TacVest,'
H, COVER, EYES = 'ROCA_Apparel_Helmet', 'ROCA_Apparel_HelmetCover', 'ROCA_Apparel_HelmetEyeCover'
RADIO, AVENGER = ',ROCA_Apparel_RadioBackpack', ',ROCA_Apparel_Avenger,ROCA_Apparel_AvengerAutocannon,ROCA_Apparel_AvengerRocketPod'
S = {}
HALF = [5]
MIDDLE = [30]
CELLS = [False]


def at(px, py):
    """A point of the finished 1680 x 945 page, as cells of the stage. Scenes with cells=True give cells to begin with."""
    if CELLS[0]: return f'{px:.2f} {py:.2f}'
    k = 945 / (2 * HALF[0])
    return f'{MIDDLE[0] + (px - 840) / k:.2f} {20 - (py - 472.5) / k:.2f}'


def camo(id, px, py, face, gun, hat=H, seed=1, wear='', more=''):
    return f'pawn {id} ROCA_Trooper player {at(px, py)} {face} {KIT}{hat}{wear} paint=ROCA_Paint_Camo weapon={gun} seed={seed} {more}'


def black(*a, **k): return camo(*a, **k).replace('Paint_Camo', 'Paint_Black')


def old(id, px, py, face, gun, seed, wear=''):
    return f'pawn {id} ROCA_Trooper player {at(px, py)} {face} {KIT}ROCA_Apparel_M1Helmet{wear} weapon={gun} seed={seed}'


def crew(id, px, py, face, seed, wear='ROCA_Apparel_MechanicCoverall,ROCA_Apparel_FieldCap paint=ROCA_Paint_Camo'):
    return f'pawn {id} ROCA_Trooper player {at(px, py)} {face} bare=1 wear=ROCA_BDUPants,{wear} weapon=none seed={seed} drafted=0'


def officer(id, px, py, face, seed): return crew(id, px, py, face, seed, 'ROCA_Apparel_FieldUniform,ROCA_Apparel_FieldCap paint=ROCA_Paint_Camo')
def mech(id, kind, px, py, face='W', more=''): return f'pawn {id} ROCA_{kind} ROCA_PLAN {at(px, py)} {face} {more}'
def thing(id, name, px, py, more=''): return f'thing {id} {name} {at(px, py)} {more}'
def shoot(id, px, py, start, burst=0): return f'shoot {id} {at(px, py)} from={start} burst={burst}'
def aim(id, px, py): return f'aim {id} {at(px, py)}'
def boom(px, py, radius, time): return f'explosion {at(px, py)} {radius} {time}'
def smoke(*spots): return [f'gas {at(x, y)} {a}' for x, y, a in spots]
def fires(*spots): return [thing(f'fire{i}', 'Fire', x, y, f'fire={s}') for i, (x, y, s) in enumerate(spots)]
def grass(n, seed=2, growth=.6): return f'scatter Plant_Grass 14 8 32 24 {n} seed={seed} growth={growth}'


def scene(name, half, build, hour=12, shots=(('0.2', ''),), middle=30, z=20, cells=False, weather='Clear'):
    """half: half the height of the picture in cells. middle: the cell in the middle of its width. shots: (second of the animation, suffix of the file)."""
    HALF[0], MIDDLE[0], CELLS[0] = half, middle, cells
    flat = []
    for l in build(): flat += l if isinstance(l, list) else [l]
    # A painted soldier is drawn by the game and only aims: a hidden twin, an actor of the Studio, fires the shots.
    painted = {l.split()[1]: l for l in flat if l.startswith('pawn') and ' paint=' in l}
    for l in list(flat):
        w = l.split()
        if w[0] == 'shoot' and w[1] in painted:
            twin = painted[w[1]].split(); twin[1] += '_twin'
            flat += [' '.join(x for x in twin if not x.startswith('paint=')) + ' ghost=1', l.replace('shoot ' + w[1], f'shoot {w[1]}_twin'), ' '.join(['aim'] + w[1:4])]
            flat.remove(l)
    S[name] = '\n'.join(flat + [f'camera {middle} {z} {half}', f'hour {hour}', f'weather {weather}'] + [f'shot {t} {s}' for t, s in shots])


ACTION = (('1.15', 'a'), ('1.3', 'b'), ('1.5', 'c'))

scene('00_cover', 4.1, lambda: [
    'ground Soil', grass(150),
    mech('t', 'Mech_Type59Tank', 930, 215, 'E'), mech('w', 'Mech_ArmouredWalker', 560, 330, 'E', 'weapon=ROCA_MechGun_LightRapidGun'), mech('g', 'Mech_MGWalker', 250, 470, 'E'), mech('d', 'Drone_LightDogge', 800, 480, 'E'),
    camo('av', 1310, 400, 'S', 'none', H, 4, AVENGER),
    camo('a', 1070, 560, 'W', 'ROCA_T91AR', COVER, 11), camo('b', 1150, 740, 'W', 'ROCA_M249SAW', H, 12), camo('c', 1370, 690, 'S', 'ROCA_T91AR_UBGL', EYES, 13),
    black('e', 1560, 770, 'W', 'ROCA_XT107SMG', EYES, 14), camo('f', 1575, 560, 'W', 'ROCA_T91AR', H, 15, RADIO),
    shoot('a', 600, 420, .6), shoot('b', 450, 480, .4, 12), aim('e', 600, 500), aim('f', 800, 300),
    boom(640, 130, 2.4, 1.0), boom(330, 260, 1.9, 1.08), boom(1120, 120, 1.9, 1.02), smoke((640, 130, 150), (330, 250, 150), (1100, 120, 120)), fires((720, 120, .9), (300, 200, .8), (1160, 150, .8))], 17.9, ACTION)

scene('01_stranded', 4.3, lambda: [
    'ground Sand', grass(40, 3, .5), 'scatter Plant_Bush 18 12 26 18 6 seed=8', f'thing ship ROCA_CrashedTransport_B {at(1240, 440)} rot=E',
    thing('fire', 'Campfire', 640, 720), thing('c1', 'ROCA_StorageCrate_Small', 130, 470), thing('c2', 'ROCA_StorageCrate_Gun_Small', 240, 470), thing('c3', 'ROCA_StorageCrate_Ammo_Tiny', 350, 400),
    old('a', 330, 650, 'E', 'ROCA_T65AR', 21), old('b', 540, 560, 'S', 'ROCA_Weeder', 22), old('c', 770, 570, 'S', 'ROCA_M249SAW', 23), old('e', 920, 720, 'W', 'ROCA_T65AR', 24, RADIO), old('f', 430, 800, 'E', 'ROCA_T65AR', 25, ',ROCA_Apparel_JavelinLauncher'),
    f'pawn dog Husky player {at(1120, 800)} W seed=3'], 17.4)

scene('02_front', 5, lambda: [
    'ground Soil', grass(150, 4, .7), f'scatter Plant_TreePine 21 18 2.5 5 5 seed=5 growth=1', [thing(f's{i}', 'Sandbags', 660, 330 + 94.5 * i) for i in range(5)],
    camo('a', 545, 350, 'E', 'ROCA_T91AR', COVER, 31), camo('b', 545, 465, 'E', 'ROCA_M249SAW', H, 32), camo('c', 545, 580, 'E', 'ROCA_T91AR_UBGL', EYES, 33), camo('d', 545, 695, 'E', 'ROCA_FNMAG', H, 34),
    camo('e', 360, 520, 'E', 'ROCA_KestrelII', H, 35), camo('f', 340, 680, 'S', 'ROCA_T91AR', H, 36, RADIO),
    mech('t', 'Mech_Type59Tank', 1470, 420), mech('w', 'Mech_ArmouredWalker', 1230, 610, 'W', 'weapon=ROCA_MechGun_LightRapidGun'), mech('g', 'Mech_MGWalker', 1080, 390), mech('d1', 'Drone_LightDogge', 930, 540), mech('d2', 'Drone_LightDogge', 1560, 660),
    shoot('a', 1080, 390, .6), shoot('b', 1080, 420, .4, 12), shoot('c', 1230, 600, .9), shoot('d', 1230, 610, .4, 12), shoot('e', 1470, 420, .9), shoot('g', 660, 400, .5),
    boom(980, 690, 1.9, 1.1), boom(1350, 330, 1.9, 1.05), smoke((1000, 680, 120), (1350, 330, 120), (1560, 560, 90))], 15, ACTION)

scene('03_ranks', 4.3, lambda: [
    'ground Concrete', 'ground PavedTile 21 16 13 8',
    [camo(f'p{r}{k}', 130 + 138 * k, 385 + 190 * r, 'S', 'none', H, 40 + 8 * r + k, '', 'drafted=0 gender=' + ('Female' if (k * 3 + r) % 4 == 0 else 'Male')) for r in range(2) for k in range(8)],
    officer('o', 1420, 490, 'W', 60)], 11)

scene('04_fire', 4.8, lambda: [
    'ground Soil', grass(140, 6), [thing(f's{i}', 'Sandbags', 780, 440 + 98 * i) for i in range(5)],
    camo('r', 260, 560, 'E', 'none', H, 71, RADIO, 'drafted=0'), thing('m', 'ROCA_Turret_Mortar81mm', 480, 620, 'rot=E'), camo('l', 620, 470, 'E', 'ROCA_T91AR', COVER, 72), camo('g', 620, 760, 'E', 'ROCA_M249SAW', H, 73),
    shoot('l', 1130, 440, .6), shoot('g', 1000, 760, .4, 12),
    mech('t', 'Mech_Type59Tank', 1460, 620), mech('w', 'Mech_ArmouredWalker', 1150, 440, 'W', 'weapon=ROCA_MechGun_LightRapidGun'), mech('g1', 'Mech_MGWalker', 1080, 770), mech('d1', 'Drone_LightDogge', 940, 610),
    boom(1330, 480, 2.9, 1.0), boom(1230, 720, 1.9, 1.1), boom(1580, 780, 2.4, 1.04), boom(960, 360, 1.9, 1.07),
    smoke((1330, 470, 200), (1230, 720, 120), (1580, 780, 150), (960, 360, 100)), fires((1290, 560, 1), (1590, 700, .9), (1010, 420, .7))], 16, ACTION)

arms = ['ROCA_T75K2HG', 'ROCA_T77SMG', 'ROCA_T57R', 'ROCA_T65AR', 'ROCA_T91AR', 'ROCA_T91SAR', 'ROCA_T85GL', 'ROCA_XT107SMG', 'ROCA_XT98SR', 'ROCA_T93K1SR', 'ROCA_XT68AR', 'ROCA_FNMAG', 'ROCA_M249SAW', 'ROCA_M72Rocket', 'ROCA_KestrelII']
units = [('inf', 'ROCA_T91AR', ''), ('rec', 'ROCA_XT98SR', ''), ('wpn', 'ROCA_T91AR', 'ROCA_Turret_T91GMG'), ('mtr', 'ROCA_T91AR', 'ROCA_Turret_Mortar81mm'), ('at', 'ROCA_KestrelII', 'ROCA_Turret_TOW'), ('ad', 'ROCA_T91AR', 'ROCA_InfantrySearchRadar'), ('sf', 'ROCA_XT107SMG', ''), ('mp', 'ROCA_T91SAR', '')]


def squads():
    out = ['ground Concrete', 'ground PavedTile 20 20 20 4', 'ground PavedTile 20 16 20 3']
    for i, (n, gun, heavy) in enumerate(units):
        x, y = 256 + 389 * (i % 4), 365 + 300 * (i // 4)
        make, hat = (black, EYES) if n in ('sf', 'mp') else (camo, H)
        out += [make(n + '1', x - 115, y, 'S', gun, hat, 80 + i), make(n + '2', x + 115, y, 'S', gun, COVER, 90 + i)]
        out += [thing(n + 'h', heavy, x, y + 55, 'rot=S') if heavy else make(n + '3', x, y + 14, 'S', gun, H, 100 + i)]
    return out


scene('05_units', 4.86, squads, 12, middle=30.5)     # four cells to a card, the heavy weapon on a cell in its middle
scene('06_armory', 3.5, lambda: ['ground ROCA_PalletFloor', [thing(f'a{i}', g, 200 + 320 * (i % 5), 385 + 185 * (i // 5), 'scale=2.15 angle=' + ('37' if 'XT68' in g else '-8')) for i, g in enumerate(arms)]], 12)

scene('07_enemy', 4.3, lambda: [
    'ground Soil', grass(50, 9, .5), mech('t', 'Mech_Type59Tank', 620, 540), mech('c', 'Mech_FieldCommandVehicle', 1060, 410), mech('w', 'Mech_ArmouredWalker', 1460, 430), mech('k', 'Mech_MGCarrier', 1060, 715),
    mech('g', 'Mech_MGWalker', 1460, 730), mech('s', 'Mech_PLANSynthroid_Rifle', 220, 480, 'S'), mech('d', 'Drone_LightDogge', 230, 760), aim('g', 200, 730),
    fires((800, 290, .9), (1270, 560, .9), (390, 400, .8), (420, 840, .7), (1260, 850, .7)), smoke((840, 340, 200), (1250, 330, 200), (400, 360, 180), (1620, 560, 150), (1260, 800, 150))], 17.4)

for n, k in (('1', 'Mech_FieldCommandVehicle'), ('2', 'Mech_ArmouredWalker'), ('3', 'Mech_Type59Tank')):
    scene('08_boss' + n, 1.9, lambda: ['ground Soil', grass(50, 9, .5), mech('b', k, 850, 480, 'W', 'weapon=ROCA_MechGun_LightRapidGun' if n == '2' else ''), fires((180, 250, .5), (1480, 300, .6)), smoke((250, 200, 200), (1400, 200, 200), (850, 100, 150))], 17.3)
scene('08_station', 4.3, lambda: ['ground Soil', grass(90, 9, .5), thing('s', 'ROCA_DecoyStation', 1420, 190), camo('a', 1630, 205, 'W', 'ROCA_T91AR', COVER, 3)], 16)

scene('09_logistics', 5.6, lambda: [
    'ground Concrete', 'ground ROCA_PalletFloor 20 15 9 5', thing('ship', 'ROCA_LiaisonTransport', 1280, 430, 'rot=E'),
    thing('k1', 'ROCA_CargoContainer_Medium', 190, 370, 'rot=E'), thing('k2', 'ROCA_CargoContainer_Medium', 530, 370, 'rot=E'),
    [thing(f'p{i}', 'ROCA_Pallet_Medium', 140 + 253 * (i % 3), 620 + 170 * (i // 3)) for i in range(6)],
    [thing(f'g{i}', f'ROCA_StorageCrate_{k}_Medium', 140 + 253 * (i % 3), 620 + 170 * (i // 3)) for i, k in enumerate(['Ammo', 'Missile', 'Fuel', 'Gun', 'Chemical', 'Instrument'])],
    thing('j', 'ROCA_PalletJack', 920, 800), crew('a', 1000, 640, 'S', 3), crew('b', 1110, 700, 'N', 5), officer('o', 1270, 760, 'W', 9), camo('c', 1540, 740, 'W', 'ROCA_T91AR', H, 6)], 13)

scene('10_avenger', 2.5, lambda: [
    'ground Soil', grass(90, 5), camo('av', 840, 590, 'S', 'none', H, 4, AVENGER), fires((560, 800, .5), (1130, 830, .5)), smoke((560, 330, 200), (1120, 340, 200), (840, 250, 150))], 17.4)

scene('11_compat', 2.6, lambda: [
    'ground PavedTile', 'scatter Filth_RubbleRock 20 12 20 16 30 seed=5', f'pawn x ROCA_LivingBronze ROCA_PLAN {at(1475, 600)} S scale=1.5', thing('t1', 'TorchLamp', 1385, 420), thing('t2', 'TorchLamp', 1567, 420)], 20.5, middle=30.5)

def write():
    for n in sys.argv[2:] or S:
        name = os.path.join(sys.argv[1], 'Stage', 'in', n)
        open(name + '.tmp', 'w', encoding='utf-8').write(S[n])
        os.replace(name + '.tmp', name + '.txt')        # the game never sees half a file


if __name__ == '__main__': write()
