using System.Linq;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace ROCALogistic
{
    /// <summary>
    /// The garrison and NORIMCO used to be left out of every world made on the "Create world" page: it only takes factions
    /// with maxConfigurableAtWorldCreation. Saves from then get them once. Worlds made since do not, so a garrison that the
    /// player took off the list stays away.
    /// </summary>
    public class WorldComponent_ROCAFactions : WorldComponent
    {
        private bool settled;
        private bool norimcoNamed;

        public WorldComponent_ROCAFactions(World world) : base(world)
        {
        }

        public override void FinalizeInit(bool fromLoad)
        {
            base.FinalizeInit(fromLoad);
            settled |= !fromLoad;
            norimcoNamed |= !fromLoad;
        }

        // Not while loading: the leader, the bases and the letter need a running game.
        public override void WorldComponentTick()
        {
            if (!norimcoNamed)
            {
                norimcoNamed = true;
                RenameNorimco();
            }
            if (!settled)
            {
                settled = true;
                AddMissing();
            }
        }

        /// <summary>NORIMCO used to be named like a mechanoid hive. Saves from then get a name of its own once.</summary>
        public static void RenameNorimco()
        {
            Faction norimco = Find.FactionManager.FirstFactionOfDef(ROCA_QuestDefOf.ROCA_PLAN);
            if (norimco != null)
            {
                norimco.Name = NameGenerator.GenerateName(norimco.def.factionNameMaker);
            }
        }

        public static void AddMissing()
        {
            Faction garrison = Add(ROCA_QuestDefOf.ROCA_GarrisonCommand);
            Faction norimco = Add(ROCA_QuestDefOf.ROCA_PLAN);
            WorldComponent_DMC.Get?.EnsureNorimcoRelations();
            if (garrison == null && norimco == null)
            {
                return;
            }
            LookTargets bases = LookTargets.Invalid;
            string text = "";
            if (garrison != null)
            {
                int count = AddBases(garrison);
                WorldComponent_ROCAStorage.Get?.Notify_GarrisonAdded();
                bases = new LookTargets(Find.WorldObjects.Settlements.Where(s => s.Faction == garrison));
                text = "ROCA_Factions_AddedGarrison".Translate(garrison.NameColored, count).Resolve();
            }
            if (norimco != null)
            {
                text += (text.Length > 0 ? "\n\n" : "") + "ROCA_Factions_AddedNorimco".Translate(norimco.def.LabelCap).Resolve();
            }
            Find.LetterStack.ReceiveLetter("ROCA_Factions_AddedLabel".Translate(), text, LetterDefOf.NeutralEvent, bases, garrison);
        }

        private static Faction Add(FactionDef def)
        {
            if (def == null || Find.FactionManager.FirstFactionOfDef(def) != null)
            {
                return null;
            }
            FactionGenerator.CreateFactionAndAddToManager(def);
            Log.Message("[ROCA] Added missing faction " + def.defName + " to this save.");
            return Find.FactionManager.FirstFactionOfDef(def);
        }

        /// <summary>A new faction has one base. Gives it as many as the others have on average, and returns how many that is.</summary>
        private static int AddBases(Faction faction)
        {
            PlanetLayer surface = Find.WorldGrid.Surface;
            int Bases(Faction f) => Find.WorldObjects.Settlements.Count(s => s.Faction == f && s.Tile.Layer == surface);
            int[] others = Find.FactionManager.AllFactionsVisible.Where(f => f != faction && !f.IsPlayer && !f.temporary).Select(Bases).Where(n => n > 0).ToArray();
            int wanted = others.Length == 0 ? 1 : GenMath.RoundRandom((float)others.Average());
            int count = Bases(faction);
            for (; count < wanted; count++)
            {
                PlanetTile tile = TileFinder.RandomSettlementTileFor(surface, faction);
                if (!tile.Valid || Find.WorldObjects.AnyWorldObjectAt(tile))
                {
                    break;
                }
                Settlement settlement = (Settlement)WorldObjectMaker.MakeWorldObject(WorldObjectDefOf.Settlement);
                settlement.SetFaction(faction);
                settlement.Tile = tile;
                settlement.Name = SettlementNameGenerator.GenerateSettlementName(settlement);
                Find.WorldObjects.Add(settlement);
            }
            return count;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref settled, "settled");
            Scribe_Values.Look(ref norimcoNamed, "norimcoNamed");
        }
    }
}
