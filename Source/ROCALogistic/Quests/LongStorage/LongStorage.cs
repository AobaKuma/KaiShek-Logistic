using System.Collections.Generic;
using System.Linq;
using System.Text;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using UnityEngine;
using Verse;
using Verse.AI.Group;

namespace ROCALogistic
{
    // ====================================================================== storage conditions

    /// <summary>One storage standard the quest can ask for; the strictest one whose minPoints is met is chosen.</summary>
    public class ROCAStorageStandard
    {
        public string key = "Basic";
        public float minPoints;
        public bool roofed = true;
        public bool indoors;
        public bool temperature;
        public FloatRange temperatureRange = new FloatRange(-10f, 40f);
        public bool pallet;
        public bool clean;
        /// <summary>Garrison version: reward multiplier for meeting this standard.</summary>
        public float rewardFactor = 1f;

        public ROCAStorageStandard Copy() => (ROCAStorageStandard)MemberwiseClone();

        public void Expose()
        {
            Scribe_Values.Look(ref key, "key", "Basic");
            Scribe_Values.Look(ref roofed, "roofed", true);
            Scribe_Values.Look(ref indoors, "indoors");
            Scribe_Values.Look(ref temperature, "temperature");
            Scribe_Values.Look(ref temperatureRange, "temperatureRange", new FloatRange(-10f, 40f));
            Scribe_Values.Look(ref pallet, "pallet");
            Scribe_Values.Look(ref clean, "clean");
            Scribe_Values.Look(ref rewardFactor, "rewardFactor", 1f);
        }

        /// <summary>Bullet list of the requirements, for the quest description and letters.</summary>
        public string Describe()
        {
            StringBuilder sb = new StringBuilder();
            void Line(string s) => sb.AppendLine("  - " + s);
            if (roofed) Line("ROCA_Storage_Cond_Roofed".Translate());
            if (indoors) Line("ROCA_Storage_Cond_Indoors".Translate());
            if (temperature) Line("ROCA_Storage_Cond_Temperature".Translate(temperatureRange.min.ToStringTemperature("F0"), temperatureRange.max.ToStringTemperature("F0")));
            if (pallet) Line("ROCA_Storage_Cond_Pallet".Translate());
            if (clean) Line("ROCA_Storage_Cond_Clean".Translate());
            return sb.ToString().TrimEndNewlines();
        }
    }

    public class CompProperties_ROCAStoredCargo : CompProperties
    {
        public CompProperties_ROCAStoredCargo()
        {
            compClass = typeof(CompROCAStoredCargo);
        }
    }

    /// <summary>
    /// Long-term storage container. Holds the cargo integrity and the storage standard of its quest.
    /// Driven hourly by <see cref="QuestPart_ROCALongStorage"/> (comps do not tick while minified).
    /// </summary>
    public class CompROCAStoredCargo : ThingComp
    {
        public float integrity = 1f;
        public bool active;
        public ROCAStorageStandard standard;
        public TerrainDef palletTerrain;
        private bool wasViolated;

        // Move order for the carry job (CrateCarry.cs): a spot on the map, or the cargo lifter.
        public IntVec3 moveCell = IntVec3.Invalid;
        public Rot4 moveRot = Rot4.North;
        public Thing moveOnto;

        public bool HasMoveOrder => moveCell.IsValid || (moveOnto != null && !moveOnto.Destroyed);

        public void OrderMove(IntVec3 cell, Rot4 rot)
        {
            moveCell = cell;
            moveRot = rot;
            moveOnto = null;
        }

        public void OrderLoadOnto(Thing lifter)
        {
            moveOnto = lifter;
            moveCell = IntVec3.Invalid;
        }

        public void CancelMove()
        {
            moveCell = IntVec3.Invalid;
            moveOnto = null;
        }

        public override IEnumerable<Gizmo> CompGetGizmosExtra()
        {
            foreach (Gizmo g in base.CompGetGizmosExtra())
            {
                yield return g;
            }
            if (!parent.Spawned || parent.Faction != Faction.OfPlayer)
            {
                yield break;
            }
            yield return new Command_Action
            {
                defaultLabel = "ROCA_Carry_Move".Translate(),
                defaultDesc = "ROCA_Carry_MoveDesc".Translate(),
                icon = ContentFinder<Texture2D>.Get("UI/Designators/Reinstall", false) ?? BaseContent.BadTex,
                action = BeginMoveTargeting,
            };
            if (HasMoveOrder)
            {
                yield return new Command_Action
                {
                    defaultLabel = "ROCA_Carry_Cancel".Translate(),
                    defaultDesc = "ROCA_Carry_CancelDesc".Translate(),
                    icon = ContentFinder<Texture2D>.Get("UI/Designators/Cancel", false) ?? BaseContent.BadTex,
                    action = CancelMove,
                };
            }
        }

        private void BeginMoveTargeting()
        {
            Map map = parent.Map;
            Rot4 rot = parent.Rotation;
            TargetingParameters parms = new TargetingParameters { canTargetLocations = true, canTargetPawns = false, canTargetBuildings = false };
            bool Valid(LocalTargetInfo t) => t.IsValid && ROCACrateCarry.FootprintFree(map, t.Cell, rot, parent.def.size, parent);
            Find.Targeter.BeginTargeting(parms,
                action: t =>
                {
                    if (Valid(t))
                    {
                        OrderMove(t.Cell, rot);
                    }
                    else
                    {
                        Messages.Message("ROCA_Carry_Blocked".Translate(), MessageTypeDefOf.RejectInput, false);
                    }
                },
                highlightAction: t =>
                {
                    if (t.IsValid)
                    {
                        GenDraw.DrawFieldEdges(GenAdj.OccupiedRect(t.Cell, rot, parent.def.size).Cells.ToList(), Valid(t) ? Color.green : Color.red);
                    }
                },
                targetValidator: Valid);
        }

        public override void PostDrawExtraSelectionOverlays()
        {
            base.PostDrawExtraSelectionOverlays();
            if (moveCell.IsValid)
            {
                GenDraw.DrawFieldEdges(GenAdj.OccupiedRect(moveCell, moveRot, parent.def.size).Cells.ToList(), Color.cyan);
                GenDraw.DrawLineBetween(parent.TrueCenter(), GenAdj.OccupiedRect(moveCell, moveRot, parent.def.size).CenterVector3, SimpleColor.Cyan);
            }
            else if (moveOnto != null && moveOnto.Spawned)
            {
                GenDraw.DrawLineBetween(parent.TrueCenter(), moveOnto.TrueCenter(), SimpleColor.Cyan);
            }
        }

        /// <summary>Unmet requirements right now. Not installed (minified, carried) counts as unmet.</summary>
        public List<string> Violations()
        {
            List<string> list = new List<string>();
            if (standard == null)
            {
                return list;
            }
            if (!parent.Spawned)
            {
                list.Add("ROCA_Storage_Viol_NotInstalled".Translate());
                return list;
            }
            Map map = parent.Map;
            CellRect rect = parent.OccupiedRect();
            if (standard.roofed && rect.Cells.Any(c => !map.roofGrid.Roofed(c)))
            {
                list.Add("ROCA_Storage_Cond_Roofed".Translate());
            }
            Room room = parent.GetRoom();
            if (standard.indoors && (room == null || room.PsychologicallyOutdoors))
            {
                list.Add("ROCA_Storage_Cond_Indoors".Translate());
            }
            if (standard.temperature && !standard.temperatureRange.Includes(parent.AmbientTemperature))
            {
                list.Add("ROCA_Storage_Cond_Temperature".Translate(standard.temperatureRange.min.ToStringTemperature("F0"), standard.temperatureRange.max.ToStringTemperature("F0")));
            }
            if (standard.pallet && palletTerrain != null && rect.Cells.Any(c => map.terrainGrid.TerrainAt(c) != palletTerrain))
            {
                list.Add("ROCA_Storage_Cond_Pallet".Translate());
            }
            if (standard.clean && (room == null || room.PsychologicallyOutdoors || room.GetStat(RoomStatDefOf.Cleanliness) < 0f))
            {
                list.Add("ROCA_Storage_Cond_Clean".Translate());
            }
            return list;
        }

        /// <summary>Hourly check. Returns true when the cargo has just started being stored badly (for a warning).</summary>
        public bool HourlyCheck(float lossPerHour)
        {
            if (!active)
            {
                return false;
            }
            bool violated = Violations().Count > 0;
            if (violated)
            {
                integrity = Mathf.Max(0f, integrity - lossPerHour);
            }
            bool started = violated && !wasViolated;
            wasViolated = violated;
            return started;
        }

        public override string CompInspectStringExtra()
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("ROCA_Storage_Integrity".Translate(integrity.ToStringPercent()));
            if (HasMoveOrder)
            {
                sb.AppendLine();
                sb.Append(moveOnto != null ? "ROCA_Carry_PendingLifter".Translate() : "ROCA_Carry_Pending".Translate());
            }
            if (!active)
            {
                if (standard != null)
                {
                    sb.Append(" (" + "ROCA_Storage_Inactive".Translate() + ")");
                }
                return sb.ToString();
            }
            List<string> v = Violations();
            sb.AppendLine();
            sb.Append(v.Count == 0
                ? "ROCA_Storage_AllMet".Translate().Resolve()
                : "ROCA_Storage_Unmet".Translate(string.Join(", ", v)).Resolve());
            return sb.ToString();
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref integrity, "integrity", 1f);
            Scribe_Values.Look(ref active, "active");
            Scribe_Values.Look(ref wasViolated, "wasViolated");
            Scribe_Defs.Look(ref palletTerrain, "palletTerrain");
            Scribe_Values.Look(ref moveCell, "moveCell", IntVec3.Invalid);
            Scribe_Values.Look(ref moveRot, "moveRot", Rot4.North);
            Scribe_References.Look(ref moveOnto, "moveOnto");
            if (Scribe.mode == LoadSaveMode.Saving && standard == null)
            {
                return;
            }
            if (Scribe.EnterNode("standard"))
            {
                try
                {
                    standard ??= new ROCAStorageStandard();
                    standard.Expose();
                }
                finally
                {
                    Scribe.ExitNode();
                }
            }
        }
    }

    // ====================================================================== quest root

    /// <summary>
    /// 長期倉儲 (DESIGN_LogisticsQuest.md; DMC mission M7).
    /// Accept → sealed containers arrive by drop pod (uninstalled) → keep them installed to the storage standard for
    /// the storage period (integrity drops every hour the standard is not met; PLAN may raid) → a cargo lifter lands
    /// and the containers must be uninstalled, loaded and handed over within the delivery window.
    /// </summary>
    public class QuestNode_Root_ROCALongStorage : QuestNode
    {
        public List<ThingDef> containerDefs = new List<ThingDef>();
        public IntRange containerCount = new IntRange(1, 3);
        public FloatRange storageDays = new FloatRange(15f, 30f);
        public float deliveryDays = 3f;
        public float integrityLossPerHour = 0.01f;
        public float minIntegrity = 0.5f;
        public IntRange raidCount = new IntRange(0, 2);
        public float raidPointsFactor = 0.8f;
        /// <summary>Variant B: chance that a raid goes for the cargo itself, and leaves once it has done this fraction of damage to it.</summary>
        public float cargoRaidChance = 0.5f;
        public float cargoRaidDamageFraction = 0.4f;
        /// <summary>Variant A: chance that command sends an inspector during the storage period.</summary>
        public float inspectionChance = 0.5f;
        public float inspectionDays = 1f;
        public float inspectionPassRatio = 0.75f;
        public float inspectionBonus = 0.1f;
        public float inspectionPenalty = 0.15f;
        public PawnKindDef inspectorKind;
        public PawnKindDef escortKind;
        public List<ROCAStorageStandard> standards = new List<ROCAStorageStandard>();
        public TerrainDef palletTerrain;
        public ThingDef lifterDef;
        public ThingDef lifterSkyfaller;
        /// <summary>
        /// Garrison version (non-DMC): set to the issuing faction. The quest then comes from an asker of that faction,
        /// pays a reward choice on success and costs goodwill on failure, instead of the DMC front/merit rules.
        /// </summary>
        public FactionDef giverFactionDef;
        public PawnKindDef askerKind;
        /// <summary>Reward value per container per storage day, before the standard's rewardFactor.</summary>
        public float rewardValuePerContainerDay = 12f;
        public int goodwillOnFail = -15;

        private bool GarrisonMode => giverFactionDef != null;

        private Map MapFor(Slate slate) => GarrisonMode ? slate.Get<Map>("map") ?? QuestGen_Get.GetMap(false, null) : DMCQuestGen.MapFromSlate(slate);

        private Faction Giver()
        {
            Faction f = giverFactionDef != null ? Find.FactionManager.FirstFactionOfDef(giverFactionDef) : null;
            return f != null && !f.defeated && !f.HostileTo(Faction.OfPlayer) ? f : null;
        }

        protected override bool TestRunInt(Slate slate)
        {
            if (GarrisonMode && Giver() == null)
            {
                return false;
            }
            return MapFor(slate) != null && containerDefs.Count > 0 && lifterDef != null && lifterSkyfaller != null;
        }

        protected override void RunInt()
        {
            Slate slate = QuestGen.slate;
            Quest quest = QuestGen.quest;
            Map map = MapFor(slate);
            slate.Set("map", map);
            float points = slate.Get("points", StorytellerUtility.DefaultThreatPointsNow(map));

            ROCAStorageStandard standard = standards.Where(s => points >= s.minPoints).OrderByDescending(s => s.minPoints).FirstOrDefault()?.Copy()
                ?? new ROCAStorageStandard();
            ThingDef containerDef = containerDefs.RandomElement();
            int count = containerCount.RandomInRange;
            float days = storageDays.RandomInRange;

            QuestPart_ROCALongStorage part = new QuestPart_ROCALongStorage
            {
                inSignalEnable = GarrisonMode ? quest.InitiateSignal : DMCQuestGen.InSignal(slate),
                mapParent = map.Parent,
                containerDef = containerDef,
                containerCount = count,
                storageTicks = Mathf.RoundToInt(days * GenDate.TicksPerDay),
                deliveryTicks = Mathf.RoundToInt(deliveryDays * GenDate.TicksPerDay),
                lossPerHour = integrityLossPerHour,
                minIntegrity = minIntegrity,
                raids = raidCount.RandomInRange,
                raidPoints = points * raidPointsFactor,
                cargoRaidChance = cargoRaidChance,
                cargoRaidDamageFraction = cargoRaidDamageFraction,
                inspection = inspectorKind != null && Rand.Chance(inspectionChance),
                inspectionTicks = Mathf.RoundToInt(inspectionDays * GenDate.TicksPerDay),
                inspectionPassRatio = inspectionPassRatio,
                inspectionBonus = inspectionBonus,
                inspectionPenalty = inspectionPenalty,
                inspectorKind = inspectorKind,
                escortKind = escortKind,
                standard = standard,
                palletTerrain = palletTerrain,
                lifterDef = lifterDef,
                lifterSkyfaller = lifterSkyfaller,
                lifterTag = QuestGenUtility.HardcodedTargetQuestTagWithQuestID("storageLifter"),
            };
            part.lifterDeliveredSignal = part.lifterTag + ".Delivered";
            quest.AddPart(part);

            if (GarrisonMode)
            {
                Faction giver = Giver();
                part.issuer = giver;
                part.successSignal = QuestGenUtility.HardcodedSignalWithQuestID("storage.Success");
                part.failSignal = QuestGenUtility.HardcodedSignalWithQuestID("storage.Fail");
                Pawn asker = QuestGen_Pawns.GetPawn(quest, new QuestGen_Pawns.GetPawnParms
                {
                    mustBeOfKind = askerKind,
                    mustBeOfFaction = giver,
                    mustBeWorldPawn = true,
                    canGeneratePawn = true,
                    ifWorldPawnThenMustBeFree = true,
                    mustBeNonHostileToPlayer = true,
                });
                slate.Set("asker", asker);
                slate.Set("faction", giver);
                // Vanilla GiveRewards reads asker.royalty when giverFaction is set: no asker → items only.
                Faction rewardFaction = asker != null ? giver : null;
                QuestGen_Rewards.GiveRewards(quest, new RewardsGeneratorParams
                {
                    rewardValue = rewardValuePerContainerDay * count * days * standard.rewardFactor,
                    thingRewardItemsOnly = true,
                    allowGoodwill = rewardFaction != null,
                    giverFaction = rewardFaction,
                }, part.successSignal, null, null, asker: asker);
                quest.AddPart(new QuestPart_FactionGoodwillChange { inSignal = part.failSignal, faction = giver, change = goodwillOnFail });
                QuestGen.AddQuestDescriptionRules(new List<Verse.Grammar.Rule>
                {
                    new Verse.Grammar.Rule_String("goodwillOnFail", (-goodwillOnFail).ToString()),
                    new Verse.Grammar.Rule_String("issuerFactionName", giver.Name),
                });
            }
            else
            {
                DMCQuestGen.AddRewards();
            }
            QuestGen.AddQuestDescriptionRules(new List<Verse.Grammar.Rule>
            {
                new Verse.Grammar.Rule_String("containerCount", count.ToString()),
                new Verse.Grammar.Rule_String("containerLabel", count > 1 ? Find.ActiveLanguageWorker.Pluralize(containerDef.label, count) : containerDef.label),
                new Verse.Grammar.Rule_String("storageDays", days.ToString("0")),
                new Verse.Grammar.Rule_String("deliveryDays", deliveryDays.ToString("0.#")),
                new Verse.Grammar.Rule_String("minIntegrity", minIntegrity.ToStringPercent()),
                new Verse.Grammar.Rule_String("storageStandard", ("ROCA_Storage_Standard_" + standard.key).Translate().Resolve()),
                new Verse.Grammar.Rule_String("storageConditions", standard.Describe()),
            });
        }
    }

    // ====================================================================== quest part

    public class QuestPart_ROCALongStorage : QuestPartActivable
    {
        private const int CheckInterval = 250;

        public MapParent mapParent;
        public ThingDef containerDef;
        public int containerCount;
        public int storageTicks;
        public int deliveryTicks;
        public float lossPerHour = 0.01f;
        public float minIntegrity = 0.5f;
        public int raids;
        public float raidPoints;
        public float cargoRaidChance;
        public float cargoRaidDamageFraction = 0.4f;
        public bool inspection;
        public int inspectionTicks;
        public float inspectionPassRatio = 0.75f;
        public float inspectionBonus = 0.1f;
        public float inspectionPenalty = 0.15f;
        public PawnKindDef inspectorKind;
        public PawnKindDef escortKind;
        public ROCAStorageStandard standard;
        public TerrainDef palletTerrain;
        public ThingDef lifterDef;
        public ThingDef lifterSkyfaller;
        public string lifterTag;
        public string lifterDeliveredSignal;
        /// <summary>Garrison version: the issuing faction (null = the DMC), and signals sent when the order ends.</summary>
        public Faction issuer;
        public string successSignal;
        public string failSignal;

        private enum Phase { Waiting, Storing, Pickup, Done }

        private Phase phase = Phase.Waiting;
        private int storeStartTick = -1;
        private int pickupStartTick = -1;
        private List<Thing> containers = new List<Thing>();
        private List<int> raidTicks = new List<int>();
        private Thing lifter;
        private int inspectionTick = -1;
        private Pawn inspector;
        private int inspectionHours;
        private int inspectionCompliantHours;

        private IEnumerable<Thing> LiveContainers => containers.Where(c => c != null && !c.Destroyed);

        /// <summary>Who issued the order: the garrison faction in the garrison version, else the DMC.</summary>
        private Faction Issuer => issuer ?? WorldComponent_DMC.Get?.Faction;

        private string IssuerName => Issuer?.Name ?? "ROCA_Storage_FallbackIssuer".Translate().ToString();

        private static Thing Outermost(Thing t) => t.ParentHolder is MinifiedThing m ? m : t;

        public override IEnumerable<GlobalTargetInfo> QuestLookTargets
        {
            get
            {
                foreach (Thing c in LiveContainers)
                {
                    Thing o = Outermost(c);
                    if (o.Spawned)
                    {
                        yield return o;
                    }
                }
                if (lifter != null && lifter.Spawned)
                {
                    yield return lifter;
                }
                if (inspector != null && inspector.Spawned)
                {
                    yield return inspector;
                }
            }
        }

        public override IEnumerable<GlobalTargetInfo> QuestSelectTargets => QuestLookTargets;

        public override string DescriptionPart
        {
            get
            {
                if (phase != Phase.Storing && phase != Phase.Pickup)
                {
                    return null;
                }
                int now = Find.TickManager.TicksGame;
                string time = phase == Phase.Storing
                    ? "ROCA_Storage_DescStoring".Translate((storeStartTick + storageTicks - now).ToStringTicksToPeriod())
                    : "ROCA_Storage_DescPickup".Translate((pickupStartTick + deliveryTicks - now).ToStringTicksToPeriod());
                return time + "\n" + "ROCA_Storage_DescIntegrity".Translate(AverageIntegrity().ToStringPercent(), minIntegrity.ToStringPercent());
            }
        }

        private float AverageIntegrity()
        {
            List<CompROCAStoredCargo> comps = containers.Where(c => c != null).Select(c => c.TryGetComp<CompROCAStoredCargo>()).Where(c => c != null).ToList();
            return comps.Count == 0 ? 0f : comps.Average(c => c.integrity);
        }

        protected override void Enable(SignalArgs receivedArgs)
        {
            base.Enable(receivedArgs);
            Map map = mapParent?.Map;
            if (map == null)
            {
                quest.End(QuestEndOutcome.Unknown);
                return;
            }
            List<Thing> drops = new List<Thing>();
            for (int i = 0; i < containerCount; i++)
            {
                Thing c = ThingMaker.MakeThing(containerDef);
                c.SetFactionDirect(Faction.OfPlayer);
                CompROCAStoredCargo comp = c.TryGetComp<CompROCAStoredCargo>();
                if (comp != null)
                {
                    comp.active = true;
                    comp.integrity = 1f;
                    comp.standard = standard.Copy();
                    comp.palletTerrain = palletTerrain;
                }
                containers.Add(c);
                drops.Add(c.def.Minifiable ? c.MakeMinified() : c);
            }
            IntVec3 spot = DropCellFinder.TradeDropSpot(map);
            DropPodUtility.DropThingsNear(spot, map, drops, 110, false, false, true, false, true);

            int now = Find.TickManager.TicksGame;
            phase = Phase.Storing;
            storeStartTick = now;
            for (int i = 0; i < raids; i++)
            {
                raidTicks.Add(now + Mathf.RoundToInt(storageTicks * Rand.Range(0.2f, 0.9f)));
            }
            if (inspection)
            {
                // Leave the inspector room to finish before the storage period ends.
                int latest = Mathf.Max(GenDate.TicksPerDay, storageTicks - inspectionTicks - GenDate.TicksPerDay);
                inspectionTick = now + Mathf.RoundToInt(Rand.Range(Mathf.Min(GenDate.TicksPerDay * 2, latest * 0.5f), latest));
            }
            Find.LetterStack.ReceiveLetter("ROCA_Storage_ArrivedLabel".Translate(),
                "ROCA_Storage_ArrivedText".Translate(containerCount, containerDef.label, (storageTicks / (float)GenDate.TicksPerDay).ToString("0"),
                    ("ROCA_Storage_Standard_" + standard.key).Translate(), standard.Describe(), minIntegrity.ToStringPercent(), IssuerName),
                LetterDefOf.PositiveEvent, new LookTargets(new TargetInfo(spot, map)), null, quest);
        }

        public override void QuestPartTick()
        {
            base.QuestPartTick();
            if (phase != Phase.Storing && phase != Phase.Pickup)
            {
                return;
            }
            int now = Find.TickManager.TicksGame;
            if (now % CheckInterval != 0)
            {
                return;
            }
            Map map = mapParent?.Map;
            if (map == null)
            {
                Finish(QuestEndOutcome.Fail, null);
                return;
            }
            // A container destroyed, sold, or taken off the map fails the order.
            foreach (Thing c in containers)
            {
                if (c == null || c.Destroyed || Outermost(c).Destroyed || c.MapHeld != map)
                {
                    Finish(QuestEndOutcome.Fail, "ROCA_Storage_FailLost".Translate());
                    return;
                }
            }

            if (now % GenDate.TicksPerHour == 0)
            {
                bool warn = false;
                foreach (Thing c in containers)
                {
                    CompROCAStoredCargo comp = c.TryGetComp<CompROCAStoredCargo>();
                    if (comp == null)
                    {
                        continue;
                    }
                    // During pickup the cargo is expected to be uninstalled; only count real damage to the standard while storing.
                    warn |= phase == Phase.Storing && comp.HourlyCheck(lossPerHour);
                    if (comp.integrity <= 0f)
                    {
                        Finish(QuestEndOutcome.Fail, "ROCA_Storage_FailSpoiled".Translate());
                        return;
                    }
                }
                if (warn)
                {
                    Messages.Message("ROCA_Storage_Warning".Translate(), new LookTargets(QuestLookTargets), MessageTypeDefOf.NegativeEvent);
                }
                if (InspectionUnderway(map))
                {
                    inspectionHours++;
                    if (containers.All(c => c.TryGetComp<CompROCAStoredCargo>()?.Violations().Count == 0))
                    {
                        inspectionCompliantHours++;
                    }
                }
            }

            if (inspection && inspectionTick >= 0 && inspector == null && now >= inspectionTick && phase == Phase.Storing)
            {
                StartInspection(map);
            }
            if (inspector != null && CheckInspection(map))
            {
                return;
            }

            for (int i = raidTicks.Count - 1; i >= 0; i--)
            {
                if (now >= raidTicks[i])
                {
                    raidTicks.RemoveAt(i);
                    TryRaid(map);
                }
            }

            if (phase == Phase.Storing && now - storeStartTick >= storageTicks)
            {
                BeginPickup(map);
            }
            else if (phase == Phase.Pickup)
            {
                if (lifter == null || lifter.Destroyed)
                {
                    Finish(QuestEndOutcome.Fail, "ROCA_Storage_FailLifter".Translate());
                }
                else if (now - pickupStartTick >= deliveryTicks)
                {
                    Finish(QuestEndOutcome.Fail, "ROCA_Storage_FailDeadline".Translate());
                }
            }
        }

        private void BeginPickup(Map map)
        {
            raidTicks.Clear();
            inspectionTick = -1;
            Thing pod = ThingMaker.MakeThing(lifterDef);
            pod.SetFactionDirect(Faction.OfPlayer);
            CompROCASupplyRequest comp = pod.TryGetComp<CompROCASupplyRequest>();
            if (comp != null)
            {
                comp.requestedThings = containers.ToList();
                comp.requestedCount = containers.Count;
                comp.requestLabel = containerDef.label;
            }
            QuestUtility.AddQuestTag(pod, lifterTag);
            IntVec3 cell = QuestPart_ROCASpawnSupplyPod.FindLandingCell(map);
            SkyfallerMaker.SpawnSkyfaller(lifterSkyfaller, pod, cell, map);
            lifter = pod;
            phase = Phase.Pickup;
            pickupStartTick = Find.TickManager.TicksGame;
            Find.LetterStack.ReceiveLetter("ROCA_Storage_PickupLabel".Translate(),
                "ROCA_Storage_PickupText".Translate(containers.Count, containerDef.label, (deliveryTicks / (float)GenDate.TicksPerDay).ToString("0.#")),
                LetterDefOf.NeutralEvent, new LookTargets(new TargetInfo(cell, map)), null, quest);
        }

        private void TryRaid(Map map)
        {
            Faction plan = Find.FactionManager.FirstFactionOfDef(ROCA_DMCMission_DefOf.ROCA_PLAN);
            if (plan == null || plan.defeated)
            {
                return;
            }
            if (Rand.Chance(cargoRaidChance) && TryCargoRaid(map, plan))
            {
                return;
            }
            IncidentParms parms = new IncidentParms
            {
                target = map,
                faction = plan,
                points = Mathf.Max(raidPoints, plan.def.MinPointsToGeneratePawnGroup(PawnGroupKindDefOf.Combat, null)),
                raidStrategy = RaidStrategyDefOf.ImmediateAttack,
                raidArrivalMode = PawnsArrivalModeDefOf.EdgeWalkIn,
                forced = true,
                quest = quest,
                customLetterLabel = "ROCA_Storage_RaidLabel".Translate(),
                customLetterText = "ROCA_Storage_RaidText".Translate(IssuerName),
            };
            IncidentDefOf.RaidEnemy.Worker.TryExecute(parms);
        }

        /// <summary>
        /// Variant B (劫貨襲擊): the raiders go for the cargo itself rather than the colony, and pull out once they have
        /// done <see cref="cargoRaidDamageFraction"/> of its hit points in damage.
        /// </summary>
        public bool TryCargoRaid(Map map, Faction plan)
        {
            List<Thing> targets = LiveContainers.Select(Outermost).Where(t => t.Spawned && t.Map == map).ToList();
            if (targets.Count == 0)
            {
                return false;
            }
            IncidentParms parms = new IncidentParms
            {
                target = map,
                faction = plan,
                points = Mathf.Max(raidPoints, plan.def.MinPointsToGeneratePawnGroup(PawnGroupKindDefOf.Combat, null)),
                raidStrategy = RaidStrategyDefOf.ImmediateAttack,
                raidArrivalMode = PawnsArrivalModeDefOf.EdgeWalkIn,
                forced = true,
                quest = quest,
            };
            if (!parms.raidArrivalMode.Worker.TryResolveRaidSpawnCenter(parms))
            {
                return false;
            }
            List<Pawn> pawns = PawnGroupMakerUtility.GeneratePawns(IncidentParmsUtility.GetDefaultPawnGroupMakerParms(PawnGroupKindDefOf.Combat, parms, true)).ToList();
            if (pawns.Count == 0)
            {
                return false;
            }
            parms.raidArrivalMode.Worker.Arrive(pawns, parms);
            LordMaker.MakeNewLord(plan, new LordJob_AssaultThings(plan, targets, cargoRaidDamageFraction, useAvoidGridSmart: true), map, pawns);
            Find.LetterStack.ReceiveLetter("ROCA_Storage_CargoRaidLabel".Translate(), "ROCA_Storage_CargoRaidText".Translate(plan.Name),
                LetterDefOf.ThreatBig, new LookTargets(pawns.Cast<Thing>().Concat(targets)), plan, quest);
            return true;
        }

        // ------------------------------------------------------------------ variant A: inspection

        private bool InspectionUnderway(Map map) => inspector != null && inspector.Spawned && inspector.Map == map && !inspector.Downed;

        /// <summary>Variant A (NPC 檢查): a command inspector and escort walk in and stay by the cargo for the inspection period.</summary>
        public bool StartInspection(Map map)
        {
            inspectionTick = -1;
            Faction dmc = Issuer;
            Thing anchor = LiveContainers.Select(Outermost).FirstOrDefault(t => t.Spawned && t.Map == map);
            if (dmc == null || inspectorKind == null || anchor == null
                || !RCellFinder.TryFindRandomPawnEntryCell(out IntVec3 entry, map, CellFinder.EdgeRoadChance_Friendly))
            {
                return false;
            }
            List<Pawn> group = new List<Pawn>();
            inspector = PawnGenerator.GeneratePawn(new PawnGenerationRequest(inspectorKind, dmc, PawnGenerationContext.NonPlayer, map.Tile, mustBeCapableOfViolence: false));
            group.Add(inspector);
            if (escortKind != null)
            {
                group.Add(PawnGenerator.GeneratePawn(new PawnGenerationRequest(escortKind, dmc, PawnGenerationContext.NonPlayer, map.Tile)));
            }
            foreach (Pawn p in group)
            {
                GenSpawn.Spawn(p, CellFinder.RandomClosewalkCellNear(entry, map, 4), map);
            }
            if (!CellFinder.TryFindRandomCellNear(anchor.Position, map, 6, c => c.Standable(map) && !c.Fogged(map), out IntVec3 spot))
            {
                spot = anchor.Position;
            }
            LordMaker.MakeNewLord(dmc, new LordJob_VisitColony(dmc, spot, inspectionTicks), map, group);
            inspectionHours = 0;
            inspectionCompliantHours = 0;
            Find.LetterStack.ReceiveLetter("ROCA_Storage_InspectionLabel".Translate(),
                "ROCA_Storage_InspectionText".Translate(inspector.LabelShort, (inspectionTicks / (float)GenDate.TicksPerDay).ToString("0.#"),
                    inspectionPassRatio.ToStringPercent(), inspectionBonus.ToStringPercent(), inspectionPenalty.ToStringPercent(), dmc.Name),
                LetterDefOf.NeutralEvent, new LookTargets(group), null, quest);
            return true;
        }

        /// <summary>Ends the inspection when the inspector has left (or died). Returns true if the order failed.</summary>
        private bool CheckInspection(Map map)
        {
            if (inspector.Dead)
            {
                inspector = null;
                Finish(QuestEndOutcome.Fail, "ROCA_Storage_FailInspector".Translate(IssuerName));
                return true;
            }
            if (inspector.Spawned && inspector.Map == map && phase == Phase.Storing)
            {
                return false;
            }
            // Left the map, or the storage period ended while still here: grade the hours seen.
            FinishInspection();
            return false;
        }

        public void FinishInspection()
        {
            float ratio = inspectionHours == 0 ? 1f : inspectionCompliantHours / (float)inspectionHours;
            bool passed = ratio >= inspectionPassRatio;
            foreach (Thing c in containers)
            {
                CompROCAStoredCargo comp = c?.TryGetComp<CompROCAStoredCargo>();
                if (comp != null)
                {
                    comp.integrity = Mathf.Clamp01(comp.integrity + (passed ? inspectionBonus : -inspectionPenalty));
                }
            }
            Find.LetterStack.ReceiveLetter(passed ? "ROCA_Storage_InspectionPassLabel".Translate() : "ROCA_Storage_InspectionFailLabel".Translate(),
                (passed ? "ROCA_Storage_InspectionPassText" : "ROCA_Storage_InspectionFailText").Translate(ratio.ToStringPercent(), inspectionPassRatio.ToStringPercent(),
                    (passed ? inspectionBonus : inspectionPenalty).ToStringPercent(), AverageIntegrity().ToStringPercent()),
                passed ? LetterDefOf.PositiveEvent : LetterDefOf.NegativeEvent, new LookTargets(QuestLookTargets), null, quest);
            inspector = null;
        }

        public override void Notify_QuestSignalReceived(Signal signal)
        {
            base.Notify_QuestSignalReceived(signal);
            if (phase != Phase.Pickup || signal.tag != lifterDeliveredSignal)
            {
                return;
            }
            float avg = AverageIntegrity();
            if (avg >= minIntegrity)
            {
                Finish(QuestEndOutcome.Success, null);
                Messages.Message("ROCA_Storage_Delivered".Translate(avg.ToStringPercent()), MessageTypeDefOf.PositiveEvent);
            }
            else
            {
                Finish(QuestEndOutcome.Fail, "ROCA_Storage_FailRejected".Translate(avg.ToStringPercent(), minIntegrity.ToStringPercent(), IssuerName));
            }
        }

        private void Finish(QuestEndOutcome outcome, string reason)
        {
            if (phase == Phase.Done)
            {
                return;
            }
            phase = Phase.Done;
            if (!reason.NullOrEmpty())
            {
                Find.LetterStack.ReceiveLetter("ROCA_Storage_FailLabel".Translate(), reason, LetterDefOf.NegativeEvent, new LookTargets(QuestLookTargets), null, quest);
            }
            string signal = outcome == QuestEndOutcome.Success ? successSignal : outcome == QuestEndOutcome.Fail ? failSignal : null;
            if (!signal.NullOrEmpty())
            {
                // Reward / goodwill parts listen for these; they act synchronously, before the quest ends.
                Find.SignalManager.SendSignal(new Signal(signal));
            }
            quest.End(outcome, sendLetter: false);
        }

        public override void Cleanup()
        {
            base.Cleanup();
            if (lifter != null && !lifter.Destroyed)
            {
                lifter.TryGetComp<CompROCASupplyRequest>()?.SendAway();
            }
            lifter = null;
            // Whatever is left stays as plain, deconstructible containers.
            foreach (Thing c in containers)
            {
                CompROCAStoredCargo comp = c?.TryGetComp<CompROCAStoredCargo>();
                if (comp != null)
                {
                    comp.active = false;
                    comp.CancelMove();
                }
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(ref mapParent, "mapParent");
            Scribe_Defs.Look(ref containerDef, "containerDef");
            Scribe_Values.Look(ref containerCount, "containerCount");
            Scribe_Values.Look(ref storageTicks, "storageTicks");
            Scribe_Values.Look(ref deliveryTicks, "deliveryTicks");
            Scribe_Values.Look(ref lossPerHour, "lossPerHour", 0.01f);
            Scribe_Values.Look(ref minIntegrity, "minIntegrity", 0.5f);
            Scribe_Values.Look(ref raids, "raids");
            Scribe_Values.Look(ref raidPoints, "raidPoints");
            Scribe_Values.Look(ref cargoRaidChance, "cargoRaidChance");
            Scribe_Values.Look(ref cargoRaidDamageFraction, "cargoRaidDamageFraction", 0.4f);
            Scribe_Values.Look(ref inspection, "inspection");
            Scribe_Values.Look(ref inspectionTicks, "inspectionTicks");
            Scribe_Values.Look(ref inspectionPassRatio, "inspectionPassRatio", 0.75f);
            Scribe_Values.Look(ref inspectionBonus, "inspectionBonus", 0.1f);
            Scribe_Values.Look(ref inspectionPenalty, "inspectionPenalty", 0.15f);
            Scribe_Defs.Look(ref inspectorKind, "inspectorKind");
            Scribe_Defs.Look(ref escortKind, "escortKind");
            Scribe_Values.Look(ref inspectionTick, "inspectionTick", -1);
            Scribe_References.Look(ref inspector, "inspector");
            Scribe_Values.Look(ref inspectionHours, "inspectionHours");
            Scribe_Values.Look(ref inspectionCompliantHours, "inspectionCompliantHours");
            Scribe_Defs.Look(ref palletTerrain, "palletTerrain");
            Scribe_Defs.Look(ref lifterDef, "lifterDef");
            Scribe_Defs.Look(ref lifterSkyfaller, "lifterSkyfaller");
            Scribe_Values.Look(ref lifterTag, "lifterTag");
            Scribe_Values.Look(ref lifterDeliveredSignal, "lifterDeliveredSignal");
            Scribe_References.Look(ref issuer, "issuer");
            Scribe_Values.Look(ref successSignal, "successSignal");
            Scribe_Values.Look(ref failSignal, "failSignal");
            Scribe_Values.Look(ref phase, "phase", Phase.Waiting);
            Scribe_Values.Look(ref storeStartTick, "storeStartTick", -1);
            Scribe_Values.Look(ref pickupStartTick, "pickupStartTick", -1);
            // Containers live inside MinifiedThings, drop pods or the lifter; they are always deep-saved somewhere else.
            Scribe_Collections.Look(ref containers, "containers", LookMode.Reference);
            Scribe_Collections.Look(ref raidTicks, "raidTicks", LookMode.Value);
            Scribe_References.Look(ref lifter, "lifter");
            if (Scribe.EnterNode("standard"))
            {
                try
                {
                    standard ??= new ROCAStorageStandard();
                    standard.Expose();
                }
                finally
                {
                    Scribe.ExitNode();
                }
            }
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                containers ??= new List<Thing>();
                raidTicks ??= new List<int>();
                standard ??= new ROCAStorageStandard();
            }
        }
    }
}
