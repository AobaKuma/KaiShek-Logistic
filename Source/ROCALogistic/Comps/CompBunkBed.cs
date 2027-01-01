using RimWorld;
using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace ROCALogistic
{
    /// <summary>
    /// Turns a 2x2 Building_Bed into a two-tier bunk with four berths: two lanes, each with a lower and an upper berth.
    /// Vanilla derives the number of berths from the width of the bed, so HarmonyPatches/Patch_BunkBed.cs answers for these beds instead.
    /// </summary>
    public class CompProperties_BunkBed : CompProperties
    {
        /// <summary>The upper deck alone, on the same canvas as the def's own picture, which shows the whole bed.
        /// It is printed a second time above the lower sleepers, so that the deck hides them.</summary>
        public GraphicData upperGraphicData;

        public CompProperties_BunkBed()
        {
            compClass = typeof(CompBunkBed);
        }

        public override void ResolveReferences(ThingDef parentDef)
        {
            base.ResolveReferences(parentDef);
            // Vanilla has set this from the width of the bed by now (CompProperties_AssignableToPawn.PostLoadSpecial).
            CompProperties_AssignableToPawn owners = parentDef.GetCompProperties<CompProperties_AssignableToPawn>();
            if (owners != null)
            {
                owners.maxAssignedPawnsCount = CompBunkBed.Berths;
                owners.compClass = typeof(CompAssignableToPawn_BunkBed);
            }
            if (upperGraphicData != null)
            {
                upperGraphicData.drawOffset.y = CompBunkBed.DeckAltitude - parentDef.Altitude;
            }
        }

        public override IEnumerable<string> ConfigErrors(ThingDef parentDef)
        {
            foreach (string error in base.ConfigErrors(parentDef)) { yield return error; }
            if (parentDef.size != new IntVec2(2, 2)) { yield return "CompProperties_BunkBed needs a 2x2 bed: every berth has a cell of its own"; }
            if (upperGraphicData == null) { yield return "CompProperties_BunkBed without upperGraphicData"; }
        }
    }

    /// <summary>
    /// Berths 0 and 1 are the lower ones, 2 and 3 the upper ones above them. Each has its own cell, because vanilla finds the sleeper of
    /// a berth by cell. Where a sleeper is drawn is a separate matter: the camera looks from the south, so the upper deck is drawn
    /// further up (Rise...) and covers the north end of the lower berths. In a bed that faces south that hides the heads of the
    /// lower sleepers; everything that marks them (name, click, selection) is at the open south end instead.
    /// </summary>
    public class CompBunkBed : ThingComp
    {
        public const int Berths = 4;
        private const int Lanes = 2;

        // Where the pillows are in the picture, in cells from the centre of the bed (Source/Art/krita_bunkbed.py).
        private const float RiseVertical = 0.70f;
        private const float LaneX = 0.45f;
        private const float SouthHeadZ = -0.66f;
        private const float NorthHeadZ = 0.50f;
        private const float RiseHorizontal = 1.17f;
        private const float HeadX = 0.67f;
        private const float NearZ = -0.64f;
        private const float FarZ = -0.11f;

        private static readonly float SleeperAltitude = AltitudeLayer.LayingPawn.AltitudeFor();
        /// <summary>Above the lower sleepers, below the upper ones and everybody who is standing.</summary>
        public static readonly float DeckAltitude = AltitudeLayer.LayingPawn.AltitudeFor(3f);
        private static readonly float UpperSleeperAltitude = AltitudeLayer.LayingPawn.AltitudeFor(5f);

        public CompProperties_BunkBed Props => (CompProperties_BunkBed)props;

        private static bool Upper(int berth) => berth >= Lanes;

        public IntVec3 CellOf(int berth)
        {
            bool head = Upper(berth) == (parent.Rotation == Rot4.South);
            return head ? BedUtility.GetSleepingSlotPos(berth % Lanes, parent.Position, parent.Rotation, parent.def.size) : FootCellOf(berth);
        }

        public IntVec3 FootCellOf(int berth) => BedUtility.GetFeetSlotPos(berth % Lanes, parent.Position, parent.Rotation, parent.def.size);

        private int BerthAt(IntVec3 cell)
        {
            for (int i = 0; i < Berths; i++)
            {
                if (CellOf(i) == cell) { return i; }
            }
            return -1;
        }

        /// <summary>The bunk a humanlike pawn is lying in. Also called from the parallel pre-draw threads.</summary>
        public static bool TryGetBerth(Pawn pawn, out CompBunkBed bunk, out int berth)
        {
            bunk = null;
            berth = -1;
            // The field first: this runs for every pawn on the screen.
            if (pawn.jobs == null || !pawn.jobs.posture.InBed() || !pawn.Spawned || !pawn.RaceProps.Humanlike || !pawn.GetPosture().InBed()) { return false; }
            bunk = (pawn.Position.GetEdifice(pawn.Map) as Building_Bed)?.GetComp<CompBunkBed>();
            if (bunk == null) { return false; }
            berth = bunk.BerthAt(pawn.Position);
            return berth >= 0;
        }

        /// <summary>Where to mark the sleeper: on the head, or on the part of the berth that shows if the upper deck covers the head.</summary>
        public Vector3 MarkPos(int berth)
        {
            Rot4 rot = parent.Rotation;
            Vector3 center = parent.TrueCenter();
            Vector3 lane = BedUtility.GetSleepingSlotPos(berth % Lanes, parent.Position, rot, parent.def.size).ToVector3Shifted() - center;
            Vector3 head;
            if (rot.IsHorizontal)
            {
                head = new Vector3(Mathf.Sign(lane.x) * HeadX, 0f, lane.z < 0f ? NearZ : FarZ);
            }
            else
            {
                head = new Vector3(Mathf.Sign(lane.x) * LaneX, 0f, Upper(berth) && rot == Rot4.South ? NorthHeadZ : SouthHeadZ);
            }
            if (Upper(berth)) { head.z += rot.IsHorizontal ? RiseHorizontal : RiseVertical; }
            return (center + head).WithY(Upper(berth) ? UpperSleeperAltitude : SleeperAltitude);
        }

        /// <summary>Where the head of the sleeper is drawn.</summary>
        public Vector3 HeadPos(int berth)
        {
            Vector3 pos = MarkPos(berth);
            if (UnderDeck(berth)) { pos.z += NorthHeadZ - SouthHeadZ; }
            return pos;
        }

        /// <summary>The upper deck covers the head of this sleeper.</summary>
        private bool UnderDeck(int berth) => parent.Rotation == Rot4.South && !Upper(berth);

        /// <summary>Names go on the blanket, so that they do not cover the sleeper one berth further down.</summary>
        public Vector2 LabelPos(int berth)
        {
            Vector3 pos = MarkPos(berth);
            Rot4 rot = parent.Rotation;
            if (rot.IsHorizontal) { pos.x += rot == Rot4.East ? 0.85f : -0.85f; }
            else if (Upper(berth)) { pos.z += rot == Rot4.South ? -0.55f : 0.65f; }
            else if (!UnderDeck(berth)) { pos.z -= 0.4f; }
            return pos.MapToUIPosition();
        }

        /// <summary>Teal mattresses as in the barracks; medical, prisoner and slave beds keep vanilla's colours. The same as in the build menu.</summary>
        public Color SheetColor => parent.def.uiIconColorTwo;

        public override void PostPrintOnto(SectionLayer layer)
        {
            GraphicData data = Props.upperGraphicData;
            data?.Graphic.GetColoredVersion(data.Graphic.Shader, parent.DrawColor, parent.DrawColorTwo).Print(layer, parent, 0f);
        }
    }

    /// <summary>Everybody has a berth of their own, so nobody has to agree to share a bed.</summary>
    public class CompAssignableToPawn_BunkBed : CompAssignableToPawn_Bed
    {
        public override bool IdeoligionForbids(Pawn pawn) => false;

        /// <summary>In the order of claiming, not by pawn ID as in vanilla: a new owner would push sleepers into other berths, which wakes them.</summary>
        protected override void SortAssignedPawns()
        {
            assignedPawns.RemoveAll(p => p == null);
        }
    }
}
