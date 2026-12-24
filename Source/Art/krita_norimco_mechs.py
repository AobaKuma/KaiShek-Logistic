# NORIMCO machines (shapes in norimco_mechs.py), run with the skill's krita_run.py.
# To draw some machines only, first set builtins.norimco_only = ['ArmouredWalker'] in Krita. The walker's east picture is the author's own file: see walker_east.py.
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
        _mirror = [(_side, 'translate(0 0)')] + ([('west', 'translate(512 0) scale(-1 1)')] if _name == 'MGWalker' and _side == 'east' else [])
        for _to, _t in _mirror:   # the old MGWalker has its own west picture, so west is written too
            _layers = [stroked('part %d' % i, [], _g['LINE'][_name], _t, ('part %d fill' % i, ''.join(_part(p, f) for p, f, k in parts), _t)) for i, parts in enumerate(_groups)]
            _mask = ''.join(''.join(_part(p, '#ff0000', 6) for p, f, k in parts if k) + ''.join(_part(p, '#ff0000' if k else '#000000') for p, f, k in parts) for parts in _groups)
            _d, _n = document(_name + '_' + _to, 512, _layers + [('Mask', _mask, _t)])
            _file = TEX + '/Pawn/Mechanoid/ROCA/' + _name + '_' + _to
            export(_d, _n, _file + '.png')
            if any(k for parts in _groups for p, f, k in parts): export(_d, _n, _file + 'm.png', visible='Mask')
            save(_d, _n, 'Mech_' + _name + '_' + _to)
