# Mission tier marks 1-6 of the DMC "Orders" board, all on one sheet: Krita/MissionTiers.kra. Run inside Krita with krita_run.py.
# Then cut the sheet into Textures/UI/ROCA_MissionTiers with: python Source/Art/mission_tiers_slice.py
# After the vanilla markers of Anomaly research (Basic: one #505050 square, Advanced: two stacked #a0a0a0 squares): plain grey squares,
# as many as the tier and lighter with each one. No outline, gradient or lettering, as in vanilla.
CELL, PX = 128, 4                 # one mark; one pixel in game (drawn 32 px wide) is PX here, so the edges stay sharp
SIDE, GAP = 8, 2                  # a square and the space between two, in game pixels
COLUMNS = [(1,), (2,), (3,), (2, 2), (3, 2), (3, 3)]
FIRST, LAST = 80, 160             # grey of tier 1 and of tier 6

def run(n): return n * SIDE + (n - 1) * GAP
def mark(n):
    grey = '#' + '%02x' % round(FIRST + (LAST - FIRST) * (n - 1) / 5) * 3
    cols = COLUMNS[n - 1]
    squares = [((32 - run(len(cols))) / 2 + i * (SIDE + GAP), (32 - run(rows)) / 2 + j * (SIDE + GAP)) for i, rows in enumerate(cols) for j in range(rows)]
    return ('Tier_%d' % n, ''.join(box(x * PX, y * PX, (x + SIDE) * PX, (y + SIDE) * PX, grey) for x, y in squares),
            'translate(%d %d)' % ((n - 1) % 3 * CELL, 64 + (n - 1) // 3 * CELL))

d, n = document('MissionTiers', 3 * CELL, [mark(i) for i in range(1, 7)])
save(d, n, 'MissionTiers')
