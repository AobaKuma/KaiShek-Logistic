"""The plain in-game screenshots for the Workshop gallery: bases and battles seen as a player sees them, no text on them.

python Source/Stage/show.py <data folder> [name ...]      Positions are cells of the 60 x 40 stage; z goes up."""
import itertools, random
import scenes
from scenes import *

S.clear()
count = itertools.count()
NV = EYES + ',ROCA_Apparel_Balaclava'


def P(name, x, z, more=''): return f'put o{next(count)} {name} {x} {z} {more}'
def row(name, xs, z, more=''): return [P(name, x, z, more) for x in xs]
def col(name, x, zs, more=''): return [P(name, x, z, more) for z in zs]
def ground(name, x, z, w, h): return f'ground {name} {x} {z} {w} {h}'
def lamps(*at, glow=''): return [P('StandingLamp', x, z, f'glow={glow}' if glow else '') for x, z in at]


def room(x, z, w, h, floor, doors=(), gaps=(), stuff='BlocksSlate', roof=True):
    edge = [(i, j) for i in range(x, x + w) for j in range(z, z + h) if i in (x, x + w - 1) or j in (z, z + h - 1)]
    return [ground(floor, x, z, w, h)] + [P('Wall', i, j, f'stuff={stuff}') for i, j in edge if (i, j) not in doors and (i, j) not in gaps] + \
        [P('Door', i, j, 'stuff=Steel') for i, j in doors] + ([f'roof {x} {z} {w} {h}'] if roof else [])


def rocks(cells, seed=1):
    """A mountain: cells is a function (x, z) -> depth inside it, above 0 is rock, above 2 is black."""
    out = []
    for x in range(60):
        for z in range(40):
            d = cells(x, z)
            if d > 0: out += [P('Granite', x, z), f'roof {x} {z} 1 1 RoofRockThick'] + ([f'fog {x} {z} 1 1'] if d > 2 else [])
    return out


def worker(id, x, z, face, seed, gun='none'): return crew(id, x, z, face, seed).replace('weapon=none', f'weapon={gun}')
def uniform(id, x, z, face, seed): return officer(id, x, z, face, seed)


def asleep(id, bed, berth, x, z, seed): return f'pawn {id} ROCA_Trooper player {x} {z} S bare=1 weapon=none seed={seed} drafted=0 bed={bed} berth={berth}'


def pilot(id, x, z, face, seed, more=''): return camo(id, x, z, face, 'none', H, seed, AVENGER, more)


# ---------------------------------------------------------------- the garrison

def base():
    o = ['ground Soil', grass(260, 3, .7), 'scatter Plant_TreePine 2 2 7 36 26 seed=5 growth=1', 'scatter Plant_Bush 2 2 8 36 12 seed=8',
         ground('PackedDirt', 50, 4, 5, 32), ground('Concrete', 11, 7, 39, 27), ground('PavedTile', 11, 18, 39, 5), ground('Gravel', 9, 7, 2, 27)]
    # barracks
    o += room(11, 23, 15, 10, 'TileSlate', doors=[(18, 23), (25, 27)])
    o += row('ROCA_Footlocker', (12, 13, 15, 16, 18, 19, 21, 22, 24), 31, 'rot=N')
    bunks = [(12, 28, 'S'), (15, 28, 'S'), (18, 28, 'S'), (21, 28, 'S'), (12, 24, 'E'), (20, 24, 'N'), (23, 24, 'N')]
    o += [f'put bunk{i} ROCA_BunkBed_Aluminium {x} {z} stuff=Steel rot={r}' for i, (x, z, r) in enumerate(bunks)]
    o += [asleep(f'z{i}{k}', f'bunk{i}', k, *bunks[i][:2], 400 + 4 * i + k) for i, berths in ((3, range(4)), (4, range(2)), (5, range(3)), (6, range(1))) for k in berths]
    o += lamps((17, 24), (17, 29), (24, 29)) + [P('Table1x2c', 15, 24, 'stuff=Steel rot=E')]
    o += [uniform('b1', 18.5, 26.5, 'N', 201), uniform('b2', 20.5, 27.4, 'W', 202), worker('b3', 14.5, 30.3, 'N', 203), worker('b4', 20.5, 30.3, 'N', 204), uniform('b5', 15.5, 25.4, 'S', 205)]
    # command post
    o += room(25, 23, 12, 10, 'MetalTile', doors=[(31, 23), (25, 27), (36, 27)])
    o += [P('CommsConsole', 27, 30, 'rot=S'), P('MegascreenTelevision', 31, 31, 'rot=S'), P('MultiAnalyzer', 34, 30), P('Table3x3c', 30, 26, 'stuff=Steel'), P('HiTechResearchBench', 26, 24, 'rot=N')]
    o += [P('DiningChair', x, z, f'stuff=Steel rot={r}') for x, z, r in ((29, 27, 'E'), (33, 27, 'W'), (31, 29, 'S'), (30, 25, 'N'), (32, 25, 'N'))] + lamps((26, 29), (35, 24), (34, 29)) + [P('ROCA_Intel_OrderOfBattle', 30, 28), P('ROCA_Intel_FireControl', 32, 27), P('ROCA_Intel_CipherKey', 31, 26)]
    o += [uniform('c1', 29.5, 27.5, 'E', 211), uniform('c2', 33.5, 27.5, 'W', 212), uniform('c3', 31.5, 29.5, 'S', 213), uniform('c4', 28.5, 29.4, 'N', 214), camo('c5', 35.5, 26.5, 'W', 'ROCA_T91AR', H, 215)]
    # armoury
    o += room(36, 23, 12, 10, 'ROCA_PalletFloor', doors=[(42, 23), (36, 27)])
    guns = ['ROCA_T65AR', 'ROCA_T91AR', 'ROCA_M249SAW', 'ROCA_XT98SR', 'ROCA_T57R', 'ROCA_FNMAG', 'ROCA_T85GL', 'ROCA_T93K1SR', 'ROCA_XT107SMG', 'ROCA_T91SAR']
    for i in range(5): o += [P('Shelf', 37 + 2 * i, 31, 'stuff=Steel rot=S')] + [P(guns[(2 * i + k) % 10], 37 + 2 * i + k, 31, 'angle=-8') for k in (0, 1)]
    for i in range(3): o += [P('Shelf', 41 + 2 * i, 28, 'stuff=Steel rot=S')] + [P(g, 41 + 2 * i + k, 28, 'angle=-8') for k, g in enumerate((('ROCA_M72Rocket', 'ROCA_KestrelII'), ('ROCA_T91AR', 'ROCA_T91AR_UBGL'), ('ROCA_T77SMG', 'ROCA_T75K2HG'))[i])]
    o += [P('TableMachining', 37, 24, 'rot=N'), P('ToolCabinet', 40, 24, 'rot=N stuff=Steel'), P('ROCA_StorageCrate_Gun_Medium', 45, 24), P('ROCA_StorageCrate_Ammo_Medium', 43, 24)] + lamps((37, 29), (46, 26))
    o += [worker('a1', 38.5, 26, 'S', 221), worker('a2', 42.5, 30.4, 'N', 222), camo('a3', 44.5, 27.4, 'N', 'none', H, 223, '', 'drafted=0')]
    # warehouse
    o += room(11, 7, 15, 11, 'ROCA_PalletFloor', doors=[(14, 17)], gaps=[(25, 11), (25, 12), (25, 13)])
    for i, k in enumerate(('Ammo', 'Missile', 'Gun', 'Fuel', 'Chemical', 'Instrument', 'Gun', 'Ammo')):
        x, z = 12 + 3 * (i % 4), 14 if i < 4 else 9
        o += [P('ROCA_Pallet_Medium', x, z), P(f'ROCA_StorageCrate_{k}_Medium', x, z)]
    o += [P('ROCA_StorageCrate_Large', 17, 12), P('ROCA_StorageCrate_Small', 13, 11, 'rot=E'), P('ROCA_PalletJack', 22, 11, 'rot=E')] + lamps((24, 15), (12, 12), (24, 9))
    o += [worker('w1', 21.4, 12.3, 'E', 231), worker('w2', 15.5, 12.3, 'E', 232), uniform('w3', 17.5, 11.4, 'N', 233)]
    # transport and its pad
    o += [P('ROCA_LoadingDock', 27, 8), P('ROCA_LiaisonTransport', 30, 11, 'rot=S')]
    o += [P('ROCA_StorageCrate_Ammo_Medium', 27, 15), P('ROCA_StorageCrate_Gun_Small', 34, 15), P('ROCA_StorageCrate_Ammo_Tiny', 33, 15)]
    o += [worker('t1', 29.3, 14.3, 'E', 241), worker('t2', 33.5, 13.5, 'W', 242), camo('t3', 28.5, 9.5, 'S', 'ROCA_T91AR', H, 243)]
    # walker bay
    o += room(37, 7, 12, 11, 'MetalTile', gaps=[(41, 17), (42, 17), (43, 17), (44, 17)])
    o += [P('MF_Building_MaintenanceBay', 38, 13, 'rot=S'), P('MF_Building_MaintenanceBay', 45, 13, 'rot=S'), P('MF_Building_ComponentStorage', 38, 8, 'rot=N'), P('MF_Building_ComponentStorage', 42, 8, 'rot=N'), P('ToolCabinet', 46, 8, 'rot=N stuff=Steel')] + lamps((42, 12), (47, 11), (38, 11))
    o += [P('MF_Building_Scaffold', 42, 14, 'rot=N'), P('MF_Building_Wreckage', 44, 10), P('Steel', 46, 10, 'stack=75'), P('Plasteel', 47, 10, 'stack=60'), P('ComponentIndustrial', 46, 11, 'stack=30'), P('ROCA_StorageCrate_Instrument_Small', 41, 10)]
    o += [pilot('v1', 39.5, 14.4, 'S', 251), pilot('v2', 42.9, 19.2, 'S', 252), worker('v3', 41.5, 13.5, 'W', 253), worker('v4', 43.5, 10.8, 'E', 254), worker('v5', 40.4, 10.3, 'N', 255)]
    # parade ground
    o += [P('ROCA_Memorial_ChiangKaiShek', 30, 19, 'rot=S'), P('ROCA_DecoyStation', 47, 20)] + row('AncientLamppost', (27, 35), 18)
    o += [camo(f'f{r}{k}', 15.5 + 1.5 * k, 21.4 - 1.5 * r, 'E', 'none', H, 260 + 6 * r + k, '', 'drafted=0') for r in range(3) for k in range(6)] + [uniform('f9', 26.5, 20, 'W', 280)]
    o += [camo('p1', 37.5, 20.5, 'E', 'ROCA_T91AR', COVER, 281, RADIO), camo('p2', 39, 19.6, 'E', 'ROCA_M249SAW', H, 282), camo('p3', 40.5, 20.6, 'E', 'ROCA_T91AR', H, 283)]
    # the east line
    o += col('Sandbags', 52, [z for z in range(7, 34) if z not in (19, 20, 21)]) + [P('ROCA_Turret_T91GMG', 51, 28, 'rot=E'), P('ROCA_Turret_TOW', 51, 15, 'rot=E'), P('ROCA_InfantrySearchRadar', 50, 24, 'rot=E'), P('ROCA_Turret_FNMAG', 51, 10, 'rot=E'), P('ROCA_Turret_Mortar81mm', 50, 31, 'rot=E')]
    o += [camo('l1', 51.5, 17.5, 'E', 'ROCA_T91AR', H, 291), camo('l2', 51.5, 22.5, 'E', 'ROCA_T91AR', COVER, 292), camo('l3', 50.5, 28.5, 'E', 'none', H, 293), camo('l4', 50.5, 15.5, 'E', 'none', H, 294)]
    return o


def show(name, half, x, z, build, hour, shots=(('0.2', ''),), **k): scene(name, half, build, hour, shots, middle=x, z=z, cells=True, **k)


show('show_base', 14.1, 31, 20.2, base, 15)
show('show_barracks', 6.95, 23.9, 27.7, base, 13)
show('show_bay', 6.4, 42.5, 14, base, 13)
show('show_yard', 7.9, 24.6, 14.4, base, 10)


# ---------------------------------------------------------------- holding the line

def line():
    random.seed(4)
    o = ['ground Soil', grass(230, 12, .7), ground('PackedDirt', 14, 4, 9, 32), 'scatter Plant_TreePine 5 4 8 32 34 seed=5 growth=1', 'scatter BurnedTree 32 6 22 28 9 seed=4', 'scatter Filth_RubbleRock 26 6 26 28 40 seed=6', 'scatter Filth_Ash 28 8 22 22 70 seed=11', 'scatter Plant_Grass 24 8 3 24 20 seed=4 growth=.5']
    o += rocks(lambda x, z: x - 40 - abs(z - 40) * 1.25 + (1 if (x * 7 + z * 3) % 5 < 2 else 0) if z > 28 else 0)
    o += col('Sandbags', 23, [z for z in range(8, 33) if z not in (14, 25)]) + row('Sandbags', (21, 22), 14) + row('Sandbags', (21, 22), 25)
    o += [P('AncientRazorWire', 26, z) for z in range(7, 33) if z not in (13, 14, 19, 20, 27)] + [P('AncientTankTrap', x, z) for x, z in ((28, 10), (28, 16), (28, 22), (28, 28))]
    o += [P('CraterMedium', 32, 12), P('CraterSmall', 36, 24), P('CraterSmall', 30, 19), P('CraterLarge', 38, 14), P('AncientTank', 33, 27, 'rot=N'), P('ROCA_StorageCrate_Ammo_Medium', 17, 19), P('ROCA_StorageCrate_Ammo_Tiny', 20, 15), P('ROCA_StorageCrate_Missile_Small', 19, 23)]
    o += [P('ROCA_Turret_T91GMG', 22, 22, 'rot=E'), P('ROCA_Turret_TOW', 22, 11, 'rot=E'), P('ROCA_Turret_FNMAG', 22, 28, 'rot=E'), P('ROCA_Turret_Mortar81mm', 15, 13, 'rot=E'), P('ROCA_Turret_Mortar81mm', 15, 16, 'rot=E'), P('ROCA_InfantrySearchRadar', 18, 27, 'rot=E')]
    gun = ['ROCA_T91AR', 'ROCA_M249SAW', 'ROCA_T91AR_UBGL', 'ROCA_T91AR', 'ROCA_FNMAG', 'ROCA_T91AR', 'ROCA_XT98SR', 'ROCA_T91AR']
    zs = [8.6, 10, 13, 16.3, 18, 20, 24, 27, 30]
    for i, z in enumerate(zs): o += [camo(f'r{i}', 22.4, z, 'E', gun[i % 8], (H, COVER, EYES)[i % 3], 300 + i)]
    o += [camo('m1', 14.5, 13.6, 'E', 'none', H, 320, '', 'drafted=0'), camo('m2', 14.5, 16.6, 'E', 'none', H, 321, '', 'drafted=0'), camo('rt', 18.6, 17.6, 'E', 'none', COVER, 322, RADIO, 'drafted=0'), uniform('of', 19.8, 18.2, 'E', 323),
          camo('k1', 21.5, 15.5, 'E', 'ROCA_KestrelII', H, 324), pilot('av', 25, 20, 'E', 325), camo('q1', 21.3, 22.5, 'E', 'none', H, 326), camo('q2', 21.3, 11.5, 'E', 'none', H, 327), camo('q3', 21.3, 28.5, 'E', 'none', H, 329), black('sf', 20.4, 25.9, 'E', 'ROCA_T93K1SR', EYES, 328)]
    o += [mech('t', 'Mech_Type59Tank', 42, 20.5), mech('w1', 'Mech_ArmouredWalker', 38, 25.6, 'W', 'weapon=ROCA_MechGun_LightRapidGun'), mech('w2', 'Mech_ArmouredWalker', 42, 11.5, 'W', 'weapon=ROCA_MechGun_LightRapidGun'), mech('c', 'Mech_FieldCommandVehicle', 47.2, 16.2)]
    o += [mech('g%d' % i, 'Mech_MGWalker', x, z) for i, (x, z) in enumerate(((36.5, 20), (35, 10.2), (40.5, 15.8), (39.4, 29)))] + [mech('d%d' % i, 'Drone_LightDogge', x, z) for i, (x, z) in enumerate(((31.5, 21.8), (33, 17), (30.6, 14.8), (32.4, 24.2), (34, 13)))]
    o += [mech('s%d' % i, 'Mech_PLANSynthroid_' + k, x, z) for i, (x, z, k) in enumerate(((39.6, 18, 'Rifle'), (38.5, 9, 'LMG'), (40.4, 23.3, 'Rifle'), (44.4, 24, 'DMR'), (45.5, 13.4, 'Rifle'), (34.6, 22.6, 'Rifle'), (35.4, 15.2, 'LMG'), (43, 27.3, 'Rifle'), (47.5, 21.5, 'Rifle')))]
    goal = [(35, 10), (35, 10), (42, 11), (33, 17), (36.5, 20), (42, 20), (38, 25), (37, 29), (38, 25)]
    o += [shoot(f'r{i}', *goal[i], .35 + .1 * (i % 4), 12 if gun[i % 8] in ('ROCA_M249SAW', 'ROCA_FNMAG') else 0) for i in range(9)] + [shoot('k1', 42, 11.5, .9), shoot('sf', 44, 24, .6)]
    o += [shoot('g%d' % i, 23, z, .5) for i, z in enumerate((20, 10, 16, 28))] + [shoot('s%d' % i, 23, z, .6) for i, z in enumerate((18, 9, 24, 27, 13, 23, 15, 28, 20))] + [shoot('t', 24, 20, 1.0), shoot('w1', 23, 25, .6), shoot('w2', 23, 12, .6)]
    o += [boom(33, 13, 2.4, 1.0), boom(44.5, 21.5, 2.9, 1.06), boom(36, 27, 1.9, 1.02), boom(27, 9, 1.9, 1.1)]
    o += smoke((33, 13, 180), (45, 22, 220), (36, 27, 150), (27, 9, 120), (34, 28, 200), (47, 12, 200), (42, 23, 200), (40, 9, 180), (29, 24, 120), (49, 18, 220)) + fires((34, 26, .9), (36, 27, .7), (37, 14, .8), (39, 12, .6), (45, 23, .9), (43, 24, .7), (30, 13, .6), (48, 10, .9), (47, 27, .8), (34, 28, 1), (35, 27, .8), (44, 23, 1), (33, 11, .8), (46, 20, .7), (38, 16, .6), (28, 8, .6), (49, 26, .9))
    return o


show('show_line', 10.6, 32, 19.5, line, 16.8, ACTION)


# ---------------------------------------------------------------- a street in a dead town

def street():
    o = ['ground Soil', ground('Concrete', 8, 10, 46, 22), ground('BrokenAsphalt', 8, 17, 46, 7), grass(60, 5, .6), 'scatter Filth_RubbleBuilding 8 8 46 26 90 seed=3', 'scatter Filth_RubbleRock 8 8 46 26 30 seed=7', 'scatter ChunkSlagSteel 26 10 24 20 9 seed=5']
    def ruin(x, z, w, h, seed, stuff='BlocksGranite'):
        random.seed(seed)
        gone = [(i, j) for i in range(x, x + w) for j in range(z, z + h) if random.random() < .24]
        return room(x, z, w, h, 'AncientTile', gaps=gone, stuff=stuff, roof=False)
    o += ruin(14, 25, 10, 8, 1) + ruin(26, 25, 9, 8, 2, 'BlocksSandstone') + ruin(38, 25, 11, 8, 3) + ruin(13, 7, 10, 9, 4, 'BlocksSandstone') + ruin(27, 7, 10, 9, 5) + ruin(40, 7, 9, 9, 6)
    o += [P('AncientRustedCar', 27, 21, 'rot=E'), P('AncientRustedTruck', 34, 17, 'rot=W'), P('AncientRustedCarFrame', 20, 17, 'rot=E'), P('AncientAPC', 41, 22, 'rot=N'), P('AncientPodCar', 15, 22)]
    o += row('AncientLamppost', (18, 30, 44), 24) + row('AncientLamppost', (24, 38), 16) + [P('AncientHydrant', 25, 24), P('AncientVendingMachine', 28, 26), P('AncientPostbox', 22, 16), P('AncientATM', 41, 26), P('CraterMedium', 30, 18), P('CraterSmall', 38, 20)]
    o += [P('AncientConcreteBarrier', 24, z) for z in (17, 18, 20, 21)] + [P('Barricade', 24, z, 'stuff=Steel') for z in (22, 23)] + row('Sandbags', (21, 22, 23), 24) + [P('ROCA_Turret_TOW', 23, 19, 'rot=E'), P('ROCA_StorageCrate_Missile_Small', 21, 19), P('ROCA_StorageCrate_Ammo_Tiny', 21, 21)]
    o += [camo('a', 23.4, 17.5, 'E', 'ROCA_T91AR', H, 401), camo('b', 23.4, 21.5, 'E', 'ROCA_M249SAW', COVER, 402), camo('c', 23.4, 23, 'E', 'ROCA_T91AR_UBGL', EYES, 403), camo('e', 22.2, 19.5, 'E', 'none', H, 404), camo('f', 19.5, 20.5, 'E', 'ROCA_T91AR', H, 405, RADIO),
          camo('j', 24.6, 26.6, 'E', 'ROCA_KestrelII', H, 406), camo('j2', 22, 26.5, 'E', 'ROCA_T91AR', COVER, 407), black('k', 21.3, 13.5, 'E', 'ROCA_XT98SR', EYES, 408), camo('k2', 21.4, 11.6, 'E', 'ROCA_T91AR', H, 409), pilot('av', 26.3, 19.3, 'E', 410)]
    o += [mech('t', 'Mech_Type59Tank', 39.6, 19.6), mech('w', 'Mech_ArmouredWalker', 45, 21.4, 'W', 'weapon=ROCA_MechGun_LightRapidGun'), mech('g', 'Mech_MGWalker', 36.8, 23.2), mech('g2', 'Mech_MGWalker', 38.6, 14.2), mech('d', 'Drone_LightDogge', 33, 20.6), mech('d2', 'Drone_LightDogge', 34.6, 16.6),
          mech('s1', 'Mech_PLANSynthroid_Rifle', 36.4, 26.5), mech('s2', 'Mech_PLANSynthroid_LMG', 41.6, 17.2), mech('s3', 'Mech_PLANSynthroid_Rifle', 32.6, 17.2)]
    o += [shoot('a', 37, 17, .4), shoot('b', 37, 23, .4, 12), shoot('c', 39, 20, .8), shoot('j', 39.5, 19.6, .85), shoot('j2', 36, 26, .5), shoot('k', 38, 14, .6), shoot('g', 24, 22, .5), shoot('g2', 22, 13, .5), shoot('s1', 23, 27, .6), shoot('s2', 24, 18, .5, 12), shoot('t', 26, 19, 1.05), shoot('w', 24, 21, .5)]
    o += [boom(41.5, 22, 1.9, 1.0), boom(30.5, 15, 1.9, 1.08)] + smoke((42, 23, 240), (31, 15, 180), (28, 22, 150), (46, 18, 180)) + fires((42, 24, 1), (43, 23, .9), (28, 22, .8), (46, 10, 1), (47, 11, .8), (31, 28, .9), (32, 27, .7), (35, 18, .6))
    return o


show('show_street', 8.2, 32, 19.6, street, 16.9, ACTION)


# ---------------------------------------------------------------- night raid on a command node of the enemy (the mod's own layout, 33 x 25, its lower left at 14, 8)

def raid():
    o = ['ground Soil', grass(300, 7, .7), 'scatter Plant_TreePine 2 2 11 36 30 seed=5 growth=1', 'scatter Plant_TreePine 12 1 36 6 14 seed=9 growth=1', 'structure ROCA_PLAN_CommandNode_A 30 20']
    red, warm = '217,60,40', '240,180,110'
    o += lamps((24, 19), (30, 26), (38, 19), (45, 14), glow=red) + lamps((17, 24), (36, 11), (31, 23), (23, 25), glow=warm)
    o += [P('CommsConsole', 33, 24, 'rot=S'), P('AncientSystemRack', 38, 23), P('AncientSystemRack', 37, 23), P('AncientDisplayBank', 26, 19, 'rot=S')]
    for i, (x, z, g, a) in enumerate(((21, 12.4, 'ROCA_XT107SMG', NV), (22.6, 11, 'ROCA_XT107SMG', NV), (25.4, 13.6, 'ROCA_T91SAR', NV), (26.8, 12, 'ROCA_T91SAR', NV), (17.2, 15.5, 'ROCA_XT98SR', NV), (26.4, 16.3, 'ROCA_T91SAR', NV), (23.6, 15.6, 'ROCA_XT107SMG', NV), (20.6, 14.2, 'ROCA_T91SAR', NV))): o += [black(f'n{i}', x, z, 'E' if i != 5 else 'E', g, a, 500 + i)]
    o += [mech('w', 'Mech_ArmouredWalker', 41, 13.2, 'W', 'weapon=ROCA_MechGun_LightRapidGun'), mech('g1', 'Mech_MGWalker', 36.4, 13.3), mech('g2', 'Mech_MGWalker', 34.5, 19.4, 'S'), mech('c', 'Mech_FieldCommandVehicle', 34.6, 21.5), mech('d1', 'Drone_LightDogge', 33, 12), mech('s1', 'Mech_PLANSynthroid_Rifle', 31.5, 17.6, 'W'), mech('s2', 'Mech_PLANSynthroid_LMG', 38.3, 16.4), mech('s3', 'Mech_PLANSynthroid_Rifle', 42.6, 17), mech('d2', 'Drone_LightDogge', 44, 20)]
    o += [shoot('n0', 36, 13, .5), shoot('n1', 33, 12, .5), shoot('n2', 31, 18, .5), shoot('n3', 36, 13, .4), shoot('n4', 41, 13, .5), shoot('n5', 31, 17.5, .5), shoot('n6', 33, 12, .6), shoot('n7', 36, 13, .5), shoot('g1', 26, 13, .4), shoot('s1', 26, 16.3, .5), shoot('s2', 27, 12, .4, 12), shoot('w', 22, 12, .5)]
    o += [boom(39, 11, 1.9, 1.0)] + smoke((39, 11, 200), (29, 17, 120)) + fires((40, 10, 1), (39, 11, .8), (28, 13, .5))
    return o


show('show_raid', 8.8, 31.5, 18.2, raid, 23, ACTION)


# ---------------------------------------------------------------- morning muster

def muster():
    o = ['ground Soil', grass(200, 7, .7), ground('Concrete', 9, 9, 42, 22), ground('PavedTile', 14, 11, 32, 15), ground('TileMarble', 26, 25, 9, 5), 'scatter Plant_TreePine 2 31 56 7 22 seed=5 growth=1', 'scatter Plant_TreePine 2 2 7 30 10 seed=6 growth=1']
    o += [P('ROCA_Memorial_ChiangKaiShek', 29, 27, 'rot=S')] + [P('Column', x, z, 'stuff=BlocksMarble') for x in (26, 34) for z in (25, 29)] + [P('Brazier', x, 26) for x in (28, 32)]
    pots = (16, 18, 20, 22, 24, 36, 38, 40, 42, 44)
    o += [P('PlantPot', x, 30, 'stuff=BlocksMarble') for x in pots] + [P('Plant_Rose', x, 30, 'growth=1') for x in pots]
    for b, x0 in enumerate((16.6, 33.2)):
        for r in range(4):
            for k in range(8): o += [camo(f'f{b}{r}{k}', x0 + 1.6 * k, 20.3 - 1.9 * r, 'N', 'ROCA_T65AR' if r == 0 else 'none', H, 600 + 40 * b + 8 * r + k, '', 'drafted=' + ('1' if r == 0 else '0'))]
    o += [uniform('o1', 30.5, 24, 'S', 690), uniform('o2', 29, 23.5, 'S', 691), uniform('o3', 32, 23.5, 'S', 692), uniform('o4', 22.2, 22.3, 'N', 693), uniform('o5', 38.8, 22.3, 'N', 694)]
    o += [black('h1', 27.5, 25.5, 'S', 'ROCA_T91SAR', EYES, 695), black('h2', 33.5, 25.5, 'S', 'ROCA_T91SAR', EYES, 696), pilot('a1', 38.5, 27, 'S', 697), pilot('a2', 42.5, 27, 'S', 698)]
    o += [P('ROCA_CanteenTransport', 18, 25, 'rot=E'), P('ROCA_StorageCrate_Small', 24, 26), uniform('o6', 24, 25.1, 'W', 699)]
    return o


show('show_muster', 9.1, 30.5, 22.4, muster, 7.2)


# ---------------------------------------------------------------- the men left behind

def stranded():
    o = ['ground Soil', grass(260, 7, .6), ground('SoilRich', 12, 12, 9, 6), ground('PackedDirt', 23, 13, 15, 9), 'scatter Plant_TreePoplar 4 24 52 12 24 seed=5 growth=1', 'scatter Plant_TreePoplar 4 3 7 24 10 seed=8 growth=1', 'scatter Plant_Bush 6 24 40 8 12 seed=9']
    o += rocks(lambda x, z: x - 44 + abs(z - 22) * -.35 + (1 if (x * 5 + z * 3) % 4 < 2 else 0))
    o += [f'scatter Filth_RubbleBuilding {28 + i} {22 + i // 3} 3 3 5 seed={i}' for i in range(0, 12, 3)] + [P('ROCA_CrashedTransport_B', 34, 21, 'rot=E'), P('CraterSmall', 31, 22), P('ChunkSlagSteel', 32, 25), P('ChunkSlagSteel', 40, 20), P('ChunkSlagSteel', 30, 24)]
    o += [P('Plant_Potato', x, z, 'growth=.7') for x in range(12, 21) for z in range(12, 18)]
    o += [P('Campfire', 29, 16), P('ROCA_StorageCrate_Small', 33, 18), P('ROCA_StorageCrate_Gun_Small', 34, 18), P('ROCA_StorageCrate_Ammo_Tiny', 35, 18), P('ROCA_StorageCrate_Fuel_Small', 36, 18), P('ROCA_WeaponCrate_T65Rifle', 35, 19)]
    o += [P('Bedroll', x, 19, 'stuff=Cloth rot=N') for x in (24, 26, 28)] + [P('WoodLog', 27, 14, 'stack=40'), P('MealSurvivalPack', 32, 15, 'stack=10'), P('TableMachining', 35, 13, 'rot=N')]
    o += [P('Sandbags', x, 11) for x in range(25, 32)] + [P('Sandbags', 24, z) for z in (11, 12)]
    o += room(17, 20, 6, 5, 'StrawMatting', doors=[(20, 20)], gaps=[(22, 24), (22, 23), (21, 24)], stuff='WoodLog', roof=False) + [P('WoodLog', 23, 23, 'stack=75'), P('Bedroll', 18, 22, 'stuff=Cloth rot=N'), P('ROCA_Turret_FNMAG', 29, 12, 'rot=S'), P('Table1x2c', 32, 13, 'stuff=WoodLog rot=N')]
    o += ['scatter Filth_Ash 28 20 12 7 30 seed=3', P('Stool', 28, 15, 'stuff=WoodLog'), P('Stool', 30, 15, 'stuff=WoodLog'), old('h', 23.4, 21.6, 'W', 'none', 26)]
    o += [old('a', 27.6, 16.2, 'E', 'ROCA_T65AR', 21), old('b', 19.4, 15.2, 'W', 'ROCA_Weeder', 22), old('c', 30.6, 17.2, 'W', 'none', 24, RADIO), old('e', 28.5, 12.3, 'S', 'ROCA_M249SAW', 23), old('f', 33.4, 20.3, 'N', 'none', 25), 'pawn dog Husky player 31.2 15.1 W seed=3']
    return o


show('show_stranded', 7.1, 28.2, 17.9, stranded, 17.9)

if __name__ == '__main__': write()
