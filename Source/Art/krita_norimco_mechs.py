# NORIMCO machines (shapes in norimco_mechs.py), run with the skill's krita_run.py.
# To draw some machines only, first set builtins.norimco_only = ['ArmouredWalker'] in Krita. The east pictures are the author's own files: run walker_east.py too.
import builtins
import io
SHAPES = os.path.normpath(TEX + '/../../Source/Art') if os.path.exists(TEX + '/../../Source/Art/norimco_mechs.py') else ART
_g = {}
exec(compile(io.open(SHAPES + '/norimco_mechs.py', encoding='utf-8').read(), 'norimco_mechs.py', 'exec'), _g)


def _part(p, f, edge=1):
    """Each face carries a hairline of its own colour, so no dark seam shows where two faces meet."""
    if isinstance(f, str): return '<polygon points="%s" fill="%s" stroke="%s" stroke-width="%g" stroke-linejoin="round"/>' % (pts(p), f, f, edge)
    GRADIENTS[0] += 1
    g = 'shade%d' % GRADIENTS[0]
    x, y = (1, 0) if len(f) == 3 else (0, 1)
    return '<defs><linearGradient id="%s" x1="0" y1="0" x2="%d" y2="%d"><stop offset="0" stop-color="%s"/><stop offset="1" stop-color="%s"/></linearGradient></defs><polygon points="%s" fill="url(#%s)"/>' % (g, x, y, f[0], f[1], pts(p), g)


for _name, _sides in _g['VIEWS'].items():
    if _name not in (getattr(builtins, 'norimco_only', None) or [_name]): continue
    for _side, _groups in _sides.items():
        _layers = [stroked('part %d' % i, [], _g['LINE'][_name], 'translate(0 0)', ('part %d fill' % i, ''.join(_part(p, f) for p, f, k in parts), 'translate(0 0)')) for i, parts in enumerate(_groups)]
        # paint reaches a little over its bare neighbours, or a pale line shows between the two
        _mask = ''.join(''.join(_part(p, '#ff0000', 6) for p, f, k in parts if k) + ''.join(_part(p, '#ff0000' if k else '#000000', 3 if k else 0) for p, f, k in parts) for parts in _groups)
        _d, _n = document(_name + '_' + _side, 512, _layers + [('Mask', _mask, 'translate(0 0)')])
        _file = TEX + '/Pawn/Mechanoid/ROCA/' + _name + '_' + _side
        export(_d, _n, _file + '.png')
        if any(k for parts in _groups for p, f, k in parts): export(_d, _n, _file + 'm.png', visible='Mask')
        save(_d, _n, 'Mech_' + _name + '_' + _side)

# MGWalker east is the author's own file, and west its mirror image: only the west .kra is written here, from the shapes in the east one; walker_east.py writes both pictures.
if 'MGWalker' in (getattr(builtins, 'norimco_only', None) or ['MGWalker']):
    import re, zipfile
    _z = zipfile.ZipFile(SHAPES + '/Krita/Mech_MGWalker_east.kra')
    _shown = [re.search('filename="([^"]*)"', t).group(1) for t in re.findall('<layer [^>]*>', _z.read('maindoc.xml').decode('utf-8')) if 'nodetype="shapelayer"' in t and 'visible="1"' in t]
    _paths = ''.join(re.sub(r' sodipodi:\w+="[^"]*"', '', p) for n in _shown[::-1] for p in re.findall('<path [^>]*/>', _z.read(next(f for f in _z.namelist() if f.endswith('/%s.shapelayer/content.svg' % n))).decode('utf-8')))
    _bare = ('#4a4a4a', '#3a3a3a', '#2c2c2c', '#3e3e3e', '#252525')
    _mask = re.sub('#[0-9a-f]{6}', lambda m: '#000000' if m.group(0) in _bare else '#ff0000', _paths)
    _west = 'translate(512 0) scale(-1 1)'
    _d, _n = document('MGWalker_west', 512, [stroked('part 0', [], _g['LINE']['MGWalker'], _west, ('part 0 fill', _paths, _west)), ('Mask', _mask, _west)])
    save(_d, _n, 'Mech_MGWalker_west')
