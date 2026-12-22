using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.Sound;

namespace ROCALogistic
{
    public class CompProperties_ROCASupplyRequest : CompProperties_Transporter
    {
        /// <summary>Leaving skyfaller played on delivery/departure (visual only).</summary>
        public ThingDef leavingSkyfaller;
        /// <summary>Unowned platform left behind after lift-off (deconstructible); null = none.</summary>
        public ThingDef platformDef;

        public CompProperties_ROCASupplyRequest()
        {
            compClass = typeof(CompROCASupplyRequest);
        }
    }

    /// <summary>
    /// Cargo lifter comp. Extends CompTransporter to reuse the vanilla load dialog, leftToLoad and hauling jobs;
    /// adds category counting, auto-designation and a "confirm delivery" gizmo. Ported from DMS CompSupplyRequest.
    /// </summary>
    public class CompROCASupplyRequest : CompTransporter
    {
        public ThingCategoryDef requestedCategory;
        public int requestedCount;
        /// <summary>Specific-cargo mode (long-term storage pickup): only these things, installed or minified, count.</summary>
        public List<Thing> requestedThings;
        /// <summary>Label of the requested goods when not a category (specific-cargo mode).</summary>
        public string requestLabel;
        private bool sent;

        public new CompProperties_ROCASupplyRequest Props => (CompProperties_ROCASupplyRequest)props;

        public bool Sent => sent;

        private bool SpecificMode => !requestedThings.NullOrEmpty();

        public string RequestLabel => requestLabel ?? requestedCategory?.label ?? "?";

        public bool Matches(Thing t)
        {
            if (SpecificMode)
            {
                return requestedThings.Contains(t) || (t is MinifiedThing m && m.InnerThing != null && requestedThings.Contains(m.InnerThing));
            }
            return requestedCategory != null && t.def.IsWithinCategory(requestedCategory);
        }

        public int MatchingCount
        {
            get
            {
                int n = 0;
                foreach (Thing t in innerContainer)
                {
                    if (Matches(t))
                    {
                        n += t.stackCount;
                    }
                }
                return n;
            }
        }

        public bool Satisfied => MatchingCount >= requestedCount;

        private int MatchingPlannedCount
        {
            get
            {
                if (leftToLoad == null)
                {
                    return 0;
                }
                int n = 0;
                for (int i = 0; i < leftToLoad.Count; i++)
                {
                    TransferableOneWay tr = leftToLoad[i];
                    if (tr.HasAnyThing && Matches(tr.AnyThing))
                    {
                        n += tr.CountToTransfer;
                    }
                }
                return n;
            }
        }

        public override string CompInspectStringExtra()
        {
            string baseStr = base.CompInspectStringExtra();
            string mine = "ROCA_SupplyPod_Progress".Translate(MatchingCount, requestedCount, RequestLabel.CapitalizeFirst());
            return baseStr.NullOrEmpty() ? mine : baseStr + "\n" + mine;
        }

        public override IEnumerable<Gizmo> CompGetGizmosExtra()
        {
            foreach (Gizmo g in base.CompGetGizmosExtra())
            {
                yield return g;
            }
            if (parent.Faction != Faction.OfPlayer || sent)
            {
                yield break;
            }

            // Vanilla only adds "open related quest" for pawns, shuttles and so on; plain buildings need it added here.
            foreach (Gizmo g in QuestUtility.GetQuestRelatedGizmos(parent))
            {
                yield return g;
            }

            // Vanilla only offers "cancel load" once something is inside; cover the "listed but nothing loaded yet" case.
            if (LoadingInProgressOrReadyToLaunch && !innerContainer.Any && AnythingLeftToLoad)
            {
                yield return new Command_Action
                {
                    defaultLabel = "CommandCancelLoad".Translate(),
                    defaultDesc = "CommandCancelLoadDesc".Translate(),
                    icon = ContentFinder<Texture2D>.Get("UI/Designators/Cancel"),
                    action = () =>
                    {
                        SoundDefOf.Designate_Cancel.PlayOneShotOnCamera();
                        CancelLoad();
                    },
                };
            }

            yield return new Command_Action
            {
                defaultLabel = "ROCA_SupplyPod_AutoDesignate".Translate(),
                defaultDesc = "ROCA_SupplyPod_AutoDesignateDesc".Translate(RequestLabel),
                icon = ContentFinder<Texture2D>.Get("UI/Commands/LoadTransporter"),
                action = AutoDesignate,
            };

            Command_Action deliver = new Command_Action
            {
                defaultLabel = "ROCA_SupplyPod_Deliver".Translate(),
                defaultDesc = "ROCA_SupplyPod_DeliverDesc".Translate(requestedCount, RequestLabel),
                icon = ContentFinder<Texture2D>.Get("UI/Commands/LaunchShip"),
                action = Deliver,
            };
            if (!Satisfied)
            {
                deliver.Disable("ROCA_SupplyPod_NotEnough".Translate(MatchingCount, requestedCount));
            }
            yield return deliver;
        }

        private void AutoDesignate()
        {
            Map map = parent.Map;
            int need = requestedCount - MatchingCount - MatchingPlannedCount;
            if (need <= 0)
            {
                Messages.Message("ROCA_SupplyPod_AlreadyDesignated".Translate(), parent, MessageTypeDefOf.RejectInput, false);
                return;
            }
            // Never list the same Thing twice (the transferable count would double).
            HashSet<Thing> alreadyPlanned = new HashSet<Thing>();
            if (leftToLoad != null)
            {
                for (int i = 0; i < leftToLoad.Count; i++)
                {
                    alreadyPlanned.AddRange(leftToLoad[i].things);
                }
            }
            bool any = false;
            bool uninstallMarked = false;
            bool carryMarked = false;
            if (SpecificMode)
            {
                // Installed storage crates are carried aboard whole (CrateCarry.cs); anything else is uninstalled first.
                foreach (Thing t in requestedThings)
                {
                    if (t == null || !t.Spawned || t.Map != map)
                    {
                        continue;
                    }
                    CompROCAStoredCargo crate = t.TryGetComp<CompROCAStoredCargo>();
                    if (crate != null)
                    {
                        if (crate.moveOnto != parent)
                        {
                            crate.OrderLoadOnto(parent);
                            carryMarked = true;
                        }
                    }
                    else if (t.def.Minifiable && map.designationManager.DesignationOn(t, DesignationDefOf.Uninstall) == null)
                    {
                        map.designationManager.AddDesignation(new Designation(t, DesignationDefOf.Uninstall));
                        uninstallMarked = true;
                    }
                }
            }
            foreach (Thing t in map.listerThings.ThingsInGroup(ThingRequestGroup.HaulableEver))
            {
                if (need <= 0)
                {
                    break;
                }
                if (!Matches(t) || !t.Spawned || t.IsForbidden(Faction.OfPlayer) || alreadyPlanned.Contains(t))
                {
                    continue;
                }
                if (!map.reachability.CanReach(parent.Position, t, PathEndMode.Touch, TraverseParms.For(TraverseMode.PassDoors, Danger.Deadly)))
                {
                    continue;
                }
                int take = Mathf.Min(need, t.stackCount);
                TransferableOneWay tr = new TransferableOneWay();
                tr.things.Add(t);
                AddToTheToLoadList(tr, take);
                need -= take;
                any = true;
            }
            if (any)
            {
                // Re-initiating while loading would reset groupID and break haulers' jobs.
                if (!LoadingInProgressOrReadyToLaunch)
                {
                    TransporterUtility.InitiateLoading(Gen.YieldSingle((CompTransporter)this));
                }
                Messages.Message("ROCA_SupplyPod_Designated".Translate(), parent, MessageTypeDefOf.TaskCompletion, false);
            }
            if (carryMarked)
            {
                Messages.Message("ROCA_SupplyPod_CarryMarked".Translate(), parent, MessageTypeDefOf.TaskCompletion, false);
            }
            if (uninstallMarked)
            {
                Messages.Message("ROCA_SupplyPod_UninstallMarked".Translate(), parent, MessageTypeDefOf.TaskCompletion, false);
            }
            else if (!any && !carryMarked)
            {
                Messages.Message("ROCA_SupplyPod_NoneFound".Translate(RequestLabel), parent, MessageTypeDefOf.RejectInput, false);
            }
        }

        public void Deliver()
        {
            if (sent || !Satisfied)
            {
                return;
            }
            // Consume the requested count, summing actual market value (quality, HP and taint all count).
            int toConsume = requestedCount;
            float deliveredValue = 0f;
            List<Thing> matching = innerContainer.Where(Matches).ToList();
            for (int i = 0; i < matching.Count && toConsume > 0; i++)
            {
                int take = Mathf.Min(toConsume, matching[i].stackCount);
                Thing taken = innerContainer.Take(matching[i], take);
                toConsume -= take;
                deliveredValue += taken.MarketValue * taken.stackCount;
                if (!taken.Destroyed)
                {
                    taken.Destroy();
                }
            }
            QuestUtility.SendQuestTargetSignals(parent.questTags, "Delivered", parent.Named("SUBJECT"), deliveredValue.Named("VALUE"));
            SendAway();
        }

        /// <summary>On delivery or deadline: unload leftovers, remove the building, leave the platform, play lift-off.</summary>
        public void SendAway()
        {
            if (sent)
            {
                return;
            }
            sent = true;

            // Still falling (inside the incoming skyfaller) or off-map: just remove it.
            // DestroyMode.QuestLogic keeps vanilla from sending "pod.Destroyed", which would read as a failure.
            if (!parent.Spawned || parent.Map == null)
            {
                if (!parent.Destroyed)
                {
                    parent.Destroy(DestroyMode.QuestLogic);
                }
                return;
            }

            CancelLoad();
            Map map = parent.Map;
            IntVec3 pos = parent.Position;
            innerContainer.TryDropAll(pos, map, ThingPlaceMode.Near);
            ThingDef leaving = Props.leavingSkyfaller;
            // A lifter on a loading dock pad leaves no platform behind: the pad stays clear for the next one.
            ThingDef platformDef = CompROCALoadingDock.IsPadCenter(map, pos) ? null : Props.platformDef;
            parent.Destroy(DestroyMode.QuestLogic);
            if (platformDef != null)
            {
                Thing platform = ThingMaker.MakeThing(platformDef);
                platform.SetFactionDirect(null);
                GenSpawn.Spawn(platform, pos, map);
            }
            if (leaving != null)
            {
                SkyfallerMaker.SpawnSkyfaller(leaving, pos, map);
            }
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Defs.Look(ref requestedCategory, "requestedCategory");
            Scribe_Values.Look(ref requestedCount, "requestedCount");
            Scribe_Collections.Look(ref requestedThings, "requestedThings", LookMode.Reference);
            Scribe_Values.Look(ref requestLabel, "requestLabel");
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                requestedThings?.RemoveAll(t => t == null);
            }
            Scribe_Values.Look(ref sent, "sent");
        }
    }
}
