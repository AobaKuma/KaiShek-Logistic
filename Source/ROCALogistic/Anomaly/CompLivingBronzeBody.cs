using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.Sound;

namespace ROCALogistic
{
    public class CompProperties_LivingBronzeBody : CompProperties
    {
        /// <summary>How long the map has to be free of enemies before the ones that were called go back.</summary>
        public int clearTicksToLeave = 600;
        /// <summary>The statue that one of them may turn into instead of going back, and how likely that is.</summary>
        public ThingDef remains;
        public float remainsChance = 0.25f;
        /// <summary>The statue is made of its default material and painted, as there is no bronze to make it of.</summary>
        public ColorDef remainsPaint;

        public CompProperties_LivingBronzeBody()
        {
            compClass = typeof(CompLivingBronzeBody);
        }

        public override IEnumerable<string> ConfigErrors(ThingDef parentDef)
        {
            foreach (string e in base.ConfigErrors(parentDef)) { yield return e; }
            if (remains != null && (remains.category != ThingCategory.Building || remains.size != IntVec2.One))
            {
                yield return "remains must be a building of one cell";
            }
        }
    }

    /// <summary>
    /// A walking bronze. One that was called goes back when there is nobody left to fight, or when its time is up.
    /// Now and then one stays behind where it stands, as an ordinary statue.
    /// </summary>
    public class CompLivingBronzeBody : ThingComp
    {
        private const int CheckInterval = 60;

        private int leaveTick = -1;
        private int clearTicks;

        public CompProperties_LivingBronzeBody Props => (CompProperties_LivingBronzeBody)props;

        public void StayUntil(int tick) => leaveTick = tick;

        public override void CompTick()
        {
            // All of a group look at the same moment, so they leave together.
            if (leaveTick < 0 || !parent.Spawned || Find.TickManager.TicksGame % CheckInterval != 0)
            {
                return;
            }
            clearTicks = GenHostility.AnyHostileActiveThreatTo(parent.Map, parent.Faction) ? 0 : clearTicks + CheckInterval;
            if (clearTicks >= Props.clearTicksToLeave || Find.TickManager.TicksGame >= leaveTick)
            {
                Leave();
            }
        }

        private void Leave()
        {
            Map map = parent.Map;
            IntVec3 cell = parent.Position;
            if (Props.remains != null && Rand.Chance(Props.remainsChance) && TryFindPlace(map, out IntVec3 place))
            {
                Rot4 facing = parent.Rotation;
                Faction faction = parent.Faction;
                parent.Destroy();
                Thing statue = ThingMaker.MakeThing(Props.remains, Props.remains.MadeFromStuff ? GenStuff.DefaultStuffFor(Props.remains) : null);
                statue.SetFaction(faction);
                if (Props.remainsPaint != null) { (statue as Building)?.ChangePaint(Props.remainsPaint); }
                statue.TryGetComp<CompQuality>()?.SetQuality(QualityUtility.GenerateQualityRandomEqualChance(), ArtGenerationContext.Outsider);
                GenSpawn.Spawn(statue, place, map, facing);
                FleckMaker.ThrowDustPuffThick(place.ToVector3Shifted(), map, 1.6f, new UnityEngine.Color(0.51f, 0.38f, 0.29f));
                Tell("ROCA_BronzeRemains".Translate(), statue, MessageTypeDefOf.PositiveEvent);
                return;
            }
            EffecterDefOf.Skip_EntryNoDelay.Spawn(cell, map).Cleanup();
            SoundDefOf.Psycast_Skip_Entry.PlayOneShot(new TargetInfo(cell, map));
            parent.Destroy();
            Tell("ROCA_BronzeLeft".Translate(), new TargetInfo(cell, map), MessageTypeDefOf.NeutralEvent);
        }

        /// <summary>Where it stands, or right beside it: not in a doorway, on another building or in front of a workbench.</summary>
        private bool TryFindPlace(Map map, out IntVec3 place)
        {
            foreach (IntVec3 c in GenRadial.RadialCellsAround(parent.Position, 2.9f, true))
            {
                if (c.InBounds(map) && c.GetEdifice(map) == null && GenConstruct.CanPlaceBlueprintAt_NewTemp(Props.remains, c, parent.Rotation, map, thingToIgnore: parent).Accepted
                    && GenSight.LineOfSight(parent.Position, c, map))
                {
                    place = c;
                    return true;
                }
            }
            place = IntVec3.Invalid;
            return false;
        }

        /// <summary>One message for a whole group.</summary>
        private static void Tell(string text, LookTargets at, MessageTypeDef type)
        {
            if (MessagesRepeatAvoider.MessageShowAllowed(text, 5f))
            {
                Messages.Message(text, at, type);
            }
        }

        public override string CompInspectStringExtra()
        {
            return leaveTick < 0 ? null : (string)"ROCA_BronzeStays".Translate((leaveTick - Find.TickManager.TicksGame).ToStringTicksToPeriod().Named("TIME"));
        }

        public override void PostExposeData()
        {
            Scribe_Values.Look(ref leaveTick, "leaveTick", -1);
            Scribe_Values.Look(ref clearTicks, "clearTicks", 0);
        }
    }
}
