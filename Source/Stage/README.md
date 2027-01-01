# Stage

Takes the in-game pictures of the Workshop page: scenes are set up with RimWorld Animation Studio (Workshop 3814460236) and photographed. Development only; nothing here is part of the mod.

1. Start the game and leave it running (isolated save-data folder, your mod list and saves are not touched). It builds the small helper mod into `<RimWorld>/Mods/_ROCA_Stage`; delete that folder when you are done.

   `run_stage.ps1 -Data <folder>`
2. Write scenes into it, all or by name. The pictures and a log of each appear in `<folder>/Stage/out`.

   `python scenes.py <folder> 02_front 04_fire` for the pages with text, `python show.py <folder> show_base` for the plain screenshots of the gallery
3. Cut them for `Source/Art/krita_workshop.py`: `python crop.py <folder> <sprites folder>`; the gallery goes to `Source/Art/Workshop/Screenshots`
4. An empty file `<folder>/Stage/in/quit` ends the game.

Changing `scenes.py` or `show.py` needs no restart; changing `Stage.cs` does. The commands of a scene file are the `case` lines in `Stage.cs`.

Worth knowing:

- **Look at every picture before using it.** Steam and Discord draw their notifications into the game's window, names and messages included.
- The Studio makes its actors new clothes from their Defs, which loses Fortified's paint, and painted clothes of an actor can be drawn below the skin. So a pawn with `paint=` is drawn by the game, and a hidden twin actor fires its shots.
- The Studio copies weapons the same way: `ROCA_T74GPMG` (a folded turret) comes out empty and its shots raise an error.
- Two pawns with the same id in a scene shoot with each other's weapons, and the Studio covers the picture with an error window.
