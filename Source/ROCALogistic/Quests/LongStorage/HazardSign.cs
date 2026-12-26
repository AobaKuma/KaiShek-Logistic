using System.Collections.Generic;
using System.Linq;
using System.Text;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace ROCALogistic
{
    /// <summary>Fire division of a kind of cargo: 1 (all of it detonates at once) to 4 (burns, no blast to speak of). Cargo without this extension has none.</summary>
    public class ROCAFireDivisionExtension : DefModExtension
    {
        public int division;

        public override IEnumerable<string> ConfigErrors()
        {
            if (division < 1 || division > 4)
            {
                yield return "fire division must be 1 to 4";
            }
        }
    }

    /// <summary>
    /// Fire division sign. Hangs on the south face of a wall and shows the most dangerous cargo in the room behind that wall,
    /// or, when nothing there has a division, in the room it hangs in.
    /// Texture: the def's texPath + "_0" (blank) to "_4".
    /// </summary>
    public class Building_ROCAFireDivisionSign : Building
    {
        /// <summary>How far north to look for the room behind the wall, so that thick walls work too.</summary>
        private const int MaxWallThickness = 4;

        private static List<ThingDef> ratedDefs;

        /// <summary>0 = blank.</summary>
        private int division;
        private ThingDef cargo;

        public int Division => division;

        private static List<ThingDef> RatedDefs => ratedDefs ??= DefDatabase<ThingDef>.AllDefs.Where(d => d.HasModExtension<ROCAFireDivisionExtension>()).ToList();

        // GraphicDatabase caches by path, so this is a dictionary lookup, and only when the map mesh is redrawn.
        public override Graphic Graphic => GraphicDatabase.Get<Graphic_Single>(def.graphicData.texPath.Substring(0, def.graphicData.texPath.Length - 1) + division,
            def.graphicData.Graphic.Shader, def.graphicData.drawSize, Color.white, Color.white, def.graphicData);

        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            // Rooms are not ready while a game loads; the saved division is shown until the first tick.
            if (!respawningAfterLoad)
            {
                Refresh();
            }
        }

        public override void TickRare()
        {
            base.TickRare();
            Refresh();
        }

        /// <summary>Reads the cargo again; redraws only when the division has changed.</summary>
        public void Refresh()
        {
            int before = division;
            ReadRoom(Position, Map, out division, out cargo);
            if (division != before)
            {
                DirtyMapMesh(Map);
            }
        }

        /// <summary>The room a sign at this place reads, or null when neither side of the wall is a closed room.</summary>
        public static Room ReadRoom(IntVec3 pos, Map map, out int division, out ThingDef cargo)
        {
            Room behind = Closed(RoomBehind(pos, map)), own = Closed(pos.GetRoom(map));
            Worst(behind, map, out division, out cargo);
            if (division == 0 && own != null)
            {
                Worst(own, map, out division, out cargo);
                if (division != 0)
                {
                    return own;
                }
            }
            return behind ?? own;
        }

        private static Room Closed(Room room) => room == null || room.TouchesMapEdge || room.IsDoorway ? null : room;

        private static Room RoomBehind(IntVec3 pos, Map map)
        {
            for (int i = 2; i <= MaxWallThickness + 1; i++)
            {
                IntVec3 c = pos + new IntVec3(0, 0, i);
                if (!c.InBounds(map))
                {
                    return null;
                }
                // Cells filled by a wall belong to no room.
                Room room = c.GetRoom(map);
                if (room != null)
                {
                    return room;
                }
            }
            return null;
        }

        /// <summary>Goes through the rated cargo on the map, not through the contents of the room: there are a few crates at most.</summary>
        private static void Worst(Room room, Map map, out int division, out ThingDef cargo)
        {
            division = 0;
            cargo = null;
            if (room == null)
            {
                return;
            }
            foreach (ThingDef d in RatedDefs)
            {
                int its = d.GetModExtension<ROCAFireDivisionExtension>().division;
                if (division != 0 && its >= division)
                {
                    continue;
                }
                List<Thing> things = map.listerThings.ThingsOfDef(d);
                for (int i = 0; i < things.Count; i++)
                {
                    if (things[i].Position.GetRoom(map) == room)
                    {
                        division = its;
                        cargo = d;
                        break;
                    }
                }
            }
        }

        public override void DrawExtraSelectionOverlays()
        {
            base.DrawExtraSelectionOverlays();
            ReadRoom(Position, Map, out _, out _)?.DrawFieldEdges();
        }

        public override string GetInspectString()
        {
            StringBuilder sb = new StringBuilder(base.GetInspectString());
            if (sb.Length > 0)
            {
                sb.Append('\n');
            }
            if (division == 0)
            {
                return sb.Append("ROCA_FireDivision_None".Translate()).ToString();
            }
            sb.Append("ROCA_FireDivision_Inspect".Translate(division, ("ROCA_FireDivision_" + division).Translate()));
            if (cargo != null)
            {
                sb.Append('\n').Append("ROCA_FireDivision_Cargo".Translate(cargo.label));
            }
            return sb.ToString();
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref division, "fireDivision");
            Scribe_Defs.Look(ref cargo, "fireDivisionCargo");
        }
    }

    /// <summary>Only on the south face of a wall, where the number faces the player. Shows the room it would read.</summary>
    public class PlaceWorker_ROCASouthFaceOfWall : Placeworker_AttachedToWall
    {
        public override AcceptanceReport AllowsPlacing(BuildableDef checkingDef, IntVec3 loc, Rot4 rot, Map map, Thing thingToIgnore = null, Thing thing = null)
        {
            // An attachment's rotation points at its wall.
            if (rot != Rot4.North || GenConstruct.GetWallAttachedTo(loc, Rot4.North, map) == null)
            {
                return "ROCA_FireDivision_SouthFaceOnly".Translate();
            }
            return base.AllowsPlacing(checkingDef, loc, rot, map, thingToIgnore, thing);
        }

        public override void DrawGhost(ThingDef def, IntVec3 center, Rot4 rot, Color ghostCol, Thing thing = null)
        {
            Map map = Find.CurrentMap;
            if (thing == null && center.InBounds(map) && GenConstruct.GetWallAttachedTo(center, Rot4.North, map) != null)
            {
                Building_ROCAFireDivisionSign.ReadRoom(center, map, out _, out _)?.DrawFieldEdges();
            }
        }
    }

    /// <summary>The game turns any wall attachment to the nearest wall under the cursor, even one that is not rotatable. The sign must stay facing south.</summary>
    [HarmonyPatch(typeof(Designator_Place), "HandleRotation")]
    public static class Patch_DesignatorPlace_FireDivisionSign
    {
        public static bool Prefix(Designator_Place __instance) =>
            !(__instance.PlacingDef is ThingDef d && typeof(Building_ROCAFireDivisionSign).IsAssignableFrom(d.thingClass));
    }
}
