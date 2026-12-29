# The flight recorder of M12: 256 px, one cell. Run with krita_run.py, see the skill.
# After common recorders with a crash-survivable memory unit: a rectangular electronics box and a horizontal cylinder on one mounting tray,
# all in dull orange with two reflective stripes. The cylinder is what tells it from any other box, so it is drawn large.
O1, O2, O3, O4 = '#b8663a', '#a85a32', '#8f4a28', '#6d381f'         # orange, light to dark; matt
STRIPE, TRAY, TRAY2, SOOT = '#b9b7ab', '#4d504b', '#35373a', '#3a302a'
tray = [(26, 176), (230, 176), (236, 206), (20, 206)]
case_top, case = [(44, 74), (124, 74), (128, 100), (36, 100)], corners(36, 100, 128, 188)
barrel = [(122, 92)] + [(206 + 22 * sin(k * pi / 12), 136 - 44 * cos(k * pi / 12)) for k in range(13)] + [(122, 180)]
art = poly(tray, TRAY) + box(26, 176, 230, 183, '#5c5f59') + box(20, 198, 236, 206, TRAY2)
art += shade(barrel, O1, O2, O4) + poly([(206 + 22 * sin(k * pi / 12), 136 - 44 * cos(k * pi / 12)) for k in range(13)] + [(206, 180), (206, 92)], O3)
art += box(128, 92, 136, 180, O4) + box(152, 92, 164, 180, STRIPE)
art += poly(case_top, O1) + poly(case, O2) + box(36, 100, 128, 104, O3) + box(36, 176, 128, 188, O4)
art += poly([(36, 128), (128, 128), (128, 142), (36, 142)], STRIPE) + box(62, 152, 102, 166, O4, 2)
art += poly([(96, 100), (128, 100), (128, 124), (116, 118), (110, 108)], SOOT) + poly([(178, 180), (186, 160), (198, 166), (206, 154), (212, 178), (206, 180)], SOOT)
d, n = document('FlightRecorder', 256, [stroked('Recorder', [tray, case_top, case, barrel], vanilla(1, 256), 'translate(0 0)', ('Art', art, 'translate(0 0)'))])
export(d, n, TEX + '/Item/Special/ROCA/FlightRecorder.png'); save(d, n, 'FlightRecorder')
