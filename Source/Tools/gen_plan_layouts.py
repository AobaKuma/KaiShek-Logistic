"""
Generates 1.7/Defs/Quests/ROCA_PLANOutpost_Layouts.xml (FFF_StructureDef layouts for the PLAN outposts)
from the ASCII maps below. Edit the maps, then run:  python Source/Tools/gen_plan_layouts.py

Top row of a map = north edge. Legend (one cell each unless noted):
  ' '  untouched ground            '.'  concrete floor, nothing on it
  '#'  steel wall                  'D'  steel door
  's'  sandbags (cloth)            'x'  razor wire (AncientRazorWire)
  'o'  concrete barrier            'B'  steel barricade
  '-'  power conduit (on concrete)
  'M'  sensor mast (self-powered alarm scanner)
  'c'  wall camera: must touch exactly one wall; it is rotated to face that wall and watches away from it
  'F'  fire support uplink (powered)       'R'  reinforcement uplink (powered)
  'G'  field generator, 2x2: write 'G' at the top-left cell and 'g' in the other three
  'K'  supply container, 2x3 (two wide, three deep), doors to the south: write 'K' at the top-left cell and 'k' in the other five
  'Q'  the same container with its doors to the north (also filled with 'k')
Enclosed cells (not reachable from outside without passing a wall or door) get a constructed roof and steel tile.

Checks: every powered building must sit within 5 cells of the generator's conduit network, and every
block marker must be complete.
"""
import os
import sys
from collections import deque

POWERED = {'F', 'R', 'c'}
WALLISH = {'#', 'D'}
SINGLE = {
    '#': ('Wall', 'Steel'),
    'D': ('Door', 'Steel'),
    's': ('Sandbags', 'Cloth'),
    'x': ('AncientRazorWire', None),
    'o': ('AncientConcreteBarrier', None),
    'B': ('Barricade', 'Steel'),
    '-': ('PowerConduit', None),
    'M': ('ROCA_PLAN_SensorMast', None),
    'F': ('ROCA_PLAN_FireSupportUplink', None),
    'R': ('ROCA_PLAN_ReinforcementUplink', None),
}
# marker: (def, filler, depth, rotation); all are two cells wide
BLOCKS = {'G': ('ROCA_PLAN_FieldGenerator', 'g', 2, None), 'K': ('ROCA_PLAN_SupplyContainer', 'k', 3, 2), 'Q': ('ROCA_PLAN_SupplyContainer', 'k', 3, 0)}
POWER_REACH = 5.0

LAYOUTS = [
    # ------------------------------------------------------------ forward observation post
    ('ROCA_PLAN_ObservationPost_A', 'ROCA_PLANOutpost_ObservationPost', [
        "       xxxxxxx       ",
        "     xx.......xx     ",
        "    x....sss....x    ",
        "   x...ss...ss...x   ",
        "  x...s.......s...x  ",
        "  x..s....M....s..x  ",
        " x...s.........s...x ",
        " x..s...F---Gg.s...x ",
        " x..s.......gg.s...x ",
        " x...s.........s...x ",
        "  x..s.........s..x  ",
        "  x...s.......s...x  ",
        "   x...ss...ss...x   ",
        "    x...........x    ",
        "     xx.......xx     ",
        "       xxx.xxx       ",
    ]),
    ('ROCA_PLAN_ObservationPost_B', 'ROCA_PLANOutpost_ObservationPost', [
        "   xxxxxxxxxxxxxxx   ",
        "  x...............x  ",
        "  x.ooo.......ooo.x  ",
        "  x.o...........o.x  ",
        "  x.o..#######..o.x  ",
        "  x....#.....#....x  ",
        "  x...c#.Gg-F#c...x  ",
        "  x....#.gg..#....x  ",
        "  x....#.....#....x  ",
        "  x....###D###..M.x  ",
        "  x.o...........o.x  ",
        "  x.o...sss.....o.x  ",
        "  x.ooo.......ooo.x  ",
        "  x...............x  ",
        "   xxxxxx...xxxxxx   ",
    ]),
    # ------------------------------------------------------------ forward supply depot
    ('ROCA_PLAN_SupplyDepot_A', 'ROCA_PLANOutpost_SupplyDepot', [
        "xxxxxxxxxxxxxxxxxxxxxxxxxxxxx",
        "x...........................x",
        "x.M.......................M.x",
        "x.....##############........x",
        "x.....#.Kk.Kk.Kk.Kk#........x",
        "x.....#.kk.kk.kk.kk#........x",
        "x.....#.kk.kk.kk.kk#........x",
        "x.....#............#........x",
        "x.....#Qk.Qk...Qk..#........x",
        "x.....#kk.kk...kk..#........x",
        "x.....#kk.kk...kk..#........x",
        "x.....######DD######........x",
        "x.......c..........c........x",
        "x....Kk.-----------....Kk...x",
        "x....kk.......Gg-R.....kk...x",
        "x....kk.......gg.......kk...x",
        "x..........ooo....F.........x",
        "x...ooo.....................x",
        "x..s.s...................s.sx",
        "x.M.......................M.x",
        "x...........................x",
        "xxxxxxxxxxxx.....xxxxxxxxxxxx",
    ]),
    # ------------------------------------------------------------ forward command node
    ('ROCA_PLAN_CommandNode_A', 'ROCA_PLANOutpost_CommandNode', [
        "   xxxxxxxxxxxxxxxxxxxxxxxxxxx   ",
        "  x...........................x  ",
        " x..M.......................M..x ",
        "x..ss.......................ss..x",
        "x...............................x",
        "x.....-.###################.-...x",
        "x.....-.#.......#.........#.-...x",
        "x.....-c#.Kk....#...Kk....#c-...x",
        "x.....-.#.kk....#...kk....#.-...x",
        "x.....-.#.kk....D...kk....#.-...x",
        "x.....-.#.......#.........#.-...x",
        "x.....-.####D####.........#.-...x",
        "x.....-.#.................#.-...x",
        "x.....-c#.................#c-...x",
        "x.....-.#.................#.-...x",
        "x.....-.#########D#########.-...x",
        "x.....-----------------------...x",
        "x....ooo.....F-R.........ooo....x",
        "x..Kk.........Gg................x",
        "x..kk.........gg................x",
        "x..kk...........................x",
        "x...............................x",
        " x..M.....s.s.........s.s...M..x ",
        "  x...........................x  ",
        "   xxxxxxxxxxxx.....xxxxxxxxxx   ",
    ]),
    # ------------------------------------------------------------ pickets (satellites around the main compound)
    ('ROCA_PLAN_Picket_A', 'ROCA_PLANPicket', [
        " sss ",
        "s...s",
        "s.M.s",
        "s...s",
        " s.s ",
    ]),
    ('ROCA_PLAN_Picket_B', 'ROCA_PLANPicket', [
        "ooo  ",
        "o.M.o",
        "o...o",
        "  ooo",
    ]),
]


def fail(msg):
    print('ERROR: ' + msg)
    sys.exit(1)


def build(name, tag, rows):
    width = max(len(r) for r in rows)
    rows = [r.ljust(width) for r in rows]
    h = len(rows)
    at = lambda r, c: rows[r][c] if 0 <= r < h and 0 <= c < width else ' '
    pos = lambda r, c: (c, h - 1 - r)  # (x, z)
    els = []

    # blocks
    claimed = set()
    blocks = []
    for r in range(h):
        for c in range(width):
            ch = at(r, c)
            if ch in BLOCKS:
                d, filler, depth, rot = BLOCKS[ch]
                for (rr, cc) in [(r + i, c + j) for i in range(depth) for j in (0, 1) if i or j]:
                    if at(rr, cc) != filler:
                        fail(f'{name}: {ch} at row {r} col {c} needs {filler!r} at row {rr} col {cc}')
                    claimed.add((rr, cc))
                claimed.add((r, c))
                # A building turned south has its anchor in the right of its two columns, otherwise in the left; both depths put it in the second row.
                x, z = pos(r + 1, c + (rot == 2))
                blocks.append((d, x, z, ch, r, c, rot))
    for r in range(h):
        for c in range(width):
            if at(r, c) in ('g', 'k') and (r, c) not in claimed:
                fail(f'{name}: stray {at(r, c)!r} at row {r} col {c}')

    # enclosed cells: flood from outside through anything that is not a wall/door
    outside = set()
    q = deque((r, c) for r in range(-1, h + 1) for c in (-1, width) )
    q.extend((r, c) for c in range(-1, width + 1) for r in (-1, h))
    while q:
        r, c = q.popleft()
        if (r, c) in outside:
            continue
        if not (-1 <= r <= h and -1 <= c <= width):
            continue
        if at(r, c) in WALLISH:
            continue
        outside.add((r, c))
        q.extend(((r + 1, c), (r - 1, c), (r, c + 1), (r, c - 1)))
    interior = {(r, c) for r in range(h) for c in range(width) if (r, c) not in outside and at(r, c) not in WALLISH}

    # power network: generator footprint + conduits connected to it
    gens = [(r, c) for (d, x, z, ch, r, c, rot) in blocks if ch == 'G']
    net = set()
    q = deque()
    for (r, c) in gens:
        for cell in ((r, c), (r, c + 1), (r + 1, c), (r + 1, c + 1)):
            net.add(cell)
            q.append(cell)
    while q:
        r, c = q.popleft()
        for n in ((r + 1, c), (r - 1, c), (r, c + 1), (r, c - 1)):
            if n not in net and at(*n) == '-':
                net.add(n)
                q.append(n)
    for r in range(h):
        for c in range(width):
            if at(r, c) in POWERED:
                if not any(((r - a) ** 2 + (c - b) ** 2) ** 0.5 <= POWER_REACH for (a, b) in net):
                    fail(f'{name}: powered {at(r, c)!r} at row {r} col {c} is out of reach of the generator network')

    # terrain
    for r in range(h):
        for c in range(width):
            if at(r, c) == ' ':
                continue
            x, z = pos(r, c)
            terr = 'MetalTile' if (r, c) in interior else 'Concrete'
            if at(r, c) == 'x':
                continue  # leave the wire on natural ground
            els.append(('TerrainRect', terr, x, z, 1, 1, None, None))
    # roofs over the interior (and the walls around it)
    for r in range(h):
        for c in range(width):
            if (r, c) in interior or (at(r, c) in WALLISH and any(n in interior for n in ((r + 1, c), (r - 1, c), (r, c + 1), (r, c - 1), (r + 1, c + 1), (r - 1, c - 1), (r + 1, c - 1), (r - 1, c + 1)))):
                x, z = pos(r, c)
                els.append(('RoofRect', 'RoofConstructed', x, z, 1, 1, None, None))
    # single things
    for r in range(h):
        for c in range(width):
            ch = at(r, c)
            x, z = pos(r, c)
            if ch == 'c':
                walls = [(rot, n) for rot, n in ((0, (r - 1, c)), (1, (r, c + 1)), (2, (r + 1, c)), (3, (r, c - 1))) if at(*n) == '#']
                if len(walls) != 1:
                    fail(f'{name}: camera at row {r} col {c} must touch exactly one wall, touches {len(walls)}')
                els.append(('Thing', 'ROCA_PLAN_Camera', x, z, None, None, None, walls[0][0]))
            elif ch in SINGLE:
                d, stuff = SINGLE[ch]
                els.append(('Thing', d, x, z, None, None, stuff, None))
    for (d, x, z, ch, r, c, rot) in blocks:
        els.append(('Thing', d, x, z, None, None, None, rot))
    return width, h, merge(els), rows


def merge(els):
    """Collapse 1x1 terrain/roof cells into horizontal runs to keep the XML short."""
    out = []
    runs = {}
    for e in els:
        kind, d, x, z, w, hh, stuff, rot = e
        if kind in ('TerrainRect', 'RoofRect'):
            runs.setdefault((kind, d, z), []).append(x)
        else:
            out.append(e)
    rects = []
    for (kind, d, z), xs in runs.items():
        xs.sort()
        start = prev = xs[0]
        for x in xs[1:] + [None]:
            if x is not None and x == prev + 1:
                prev = x
                continue
            rects.append((kind, d, start, z, prev - start + 1, 1, None, None))
            if x is not None:
                start = prev = x
    rects.sort(key=lambda e: (e[0] != 'TerrainRect', e[3], e[2]))
    return rects + out


def xml_for(name, tag, width, h, els, rows):
    o = []
    o.append(f'  <!--')
    for r in rows:
        o.append(f'       |{r.replace("-", "=")}|')  # '--' is not allowed inside XML comments
    o.append(f'  -->')
    o.append('  <Fortified.Structures.FFF_StructureDef>')
    o.append(f'    <defName>{name}</defName>')
    o.append(f'    <size>({width}, {h})</size>')
    o.append('    <disableSuggestedRoof>True</disableSuggestedRoof>')
    o.append('    <elements>')
    for kind, d, x, z, w, hh, stuff, rot in els:
        o.append(f'      <li Class="Fortified.Structures.FFF_Element_{kind}">')
        o.append(f'        <def>{d}</def>')
        o.append(f'        <pos>({x}, 0, {z})</pos>')
        if w is not None:
            o.append(f'        <size>({w}, {hh})</size>')
        if rot is not None:
            o.append(f'        <rot>{rot}</rot>')
        if stuff:
            o.append(f'        <stuff>{stuff}</stuff>')
        o.append('      </li>')
    o.append('    </elements>')
    o.append('    <tags>')
    o.append(f'      <li>{tag}</li>')
    o.append('    </tags>')
    o.append('  </Fortified.Structures.FFF_StructureDef>')
    return '\n'.join(o)


def main():
    root = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
    out = os.path.join(root, '1.7', 'Defs', 'Quests', 'ROCA_PLANOutpost_Layouts.xml')
    parts = ['<?xml version="1.0" encoding="utf-8"?>',
             '<!-- GENERATED by Source/Tools/gen_plan_layouts.py from its ASCII maps. Edit the script, not this file.',
             '     In the map comments below, "=" is a power conduit (the script writes "-"). -->',
             '<Defs>', '']
    for name, tag, rows in LAYOUTS:
        width, h, els, rows = build(name, tag, rows)
        parts.append(xml_for(name, tag, width, h, els, rows))
        parts.append('')
        print(f'{name}: {width}x{h}, {len(els)} elements')
    parts.append('</Defs>')
    with open(out, 'w', encoding='utf-8', newline='\n') as f:
        f.write('\n'.join(parts) + '\n')
    print('wrote ' + out)


if __name__ == '__main__':
    main()
