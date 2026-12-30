"""The flying canteen: the liaison transport repainted blue and rebuilt after the "little bee" pickups that sell food to troops on exercise.

Writes TransportShuttleCanteen_* (standing, awnings up) and TransportShuttleCanteen_Flying_* (sides shut). The drawing itself is
krita_liaison_transport.py; whatever changes there changes here. Run with the texture skill's krita_run.py, flush() in a second call."""
import io, os, sys
LIVERY = 'canteen'
AIRCRAFT = os.path.join(os.path.dirname(sys._getframe().f_code.co_filename), 'krita_liaison_transport.py')      # beside this file
exec(compile(io.open(AIRCRAFT, encoding='utf-8').read(), AIRCRAFT, 'exec'), globals())
