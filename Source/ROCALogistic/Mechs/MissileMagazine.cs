using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;

namespace ROCALogistic
{
    // ======================================================================
    //  機械體飛彈彈艙：直接使用技能（Ability）本身的 charges 當彈艙存量。
    //  - AbilityDef 設 <charges> = 彈艙容量，且不可設 cooldownTicksRange：
    //    原版 Ability.StartCooldown 會把 charges 補滿，有冷卻就等於免費裝填。
    //  - 新生成的機體彈艙全滿（原版 Ability.Initialize），之後只能靠裝填補充。
    //  - 殖民者右鍵點選自家機體 →「裝填飛彈」：拿飛彈物品、走到機體旁、補進 charges。
    //  - 一臺機體可以有多個彈艙（每個技能一個），以 ammoDef 區分；同一臺機體的 ammoDef 不可重複。
    // ======================================================================

    public class CompProperties_AbilityMissileAmmo : CompProperties_AbilityEffect
    {
        public ThingDef ammoDef;
        public int loadTicks = 180;

        public CompProperties_AbilityMissileAmmo()
        {
            compClass = typeof(CompAbilityEffect_MissileAmmo);
        }

        public override IEnumerable<string> ConfigErrors(AbilityDef parentDef)
        {
            foreach (string e in base.ConfigErrors(parentDef))
            {
                yield return e;
            }
            if (ammoDef == null)
            {
                yield return "CompProperties_AbilityMissileAmmo has no ammoDef.";
            }
            if (parentDef.charges <= 0)
            {
                yield return "CompProperties_AbilityMissileAmmo needs the ability to have charges (the magazine size).";
            }
            if (parentDef.cooldownTicksRange != default(IntRange))
            {
                yield return "CompProperties_AbilityMissileAmmo: the ability must not have a cooldown, or the cooldown refills the magazine for free.";
            }
        }
    }

    public class CompAbilityEffect_MissileAmmo : CompAbilityEffect
    {
        public new CompProperties_AbilityMissileAmmo Props => (CompProperties_AbilityMissileAmmo)props;

        public int Loaded => parent.RemainingCharges;

        public int Capacity => parent.maxCharges;

        public int Missing => Capacity - Loaded;

        public override bool GizmoDisabled(out string reason)
        {
            if (Loaded <= 0)
            {
                reason = "ROCA_MissileMagazine_Empty".Translate(Props.ammoDef.label);
                return true;
            }
            reason = null;
            return false;
        }

        /// <summary>從 ammo 堆疊裝入最多 Missing 發，回傳實際裝入數量。</summary>
        public int Load(Thing ammo)
        {
            if (ammo == null || ammo.def != Props.ammoDef || Missing <= 0)
            {
                return 0;
            }
            int n = System.Math.Min(ammo.stackCount, Missing);
            ammo.SplitOff(n).Destroy();
            parent.RemainingCharges = Loaded + n;
            return n;
        }

        public override string ExtraTooltipPart()
        {
            return "ROCA_MissileMagazine_LoadHint".Translate(Props.ammoDef.label);
        }

        /// <summary>機體上裝這種飛彈的彈艙；沒有為 null。</summary>
        public static CompAbilityEffect_MissileAmmo FindOn(Pawn pawn, ThingDef ammoDef)
        {
            foreach (CompAbilityEffect_MissileAmmo comp in AllOn(pawn))
            {
                if (comp.Props.ammoDef == ammoDef)
                {
                    return comp;
                }
            }
            return null;
        }

        public static IEnumerable<CompAbilityEffect_MissileAmmo> AllOn(Pawn pawn)
        {
            List<Ability> abilities = pawn?.abilities?.AllAbilitiesForReading;
            if (abilities == null)
            {
                yield break;
            }
            for (int i = 0; i < abilities.Count; i++)
            {
                CompAbilityEffect_MissileAmmo comp = abilities[i].CompOfType<CompAbilityEffect_MissileAmmo>();
                if (comp != null)
                {
                    yield return comp;
                }
            }
        }
    }

    // ====================================================================== load order

    /// <summary>選取殖民者右鍵自家有飛彈技能的機體：每個彈艙一個「裝填飛彈」選項。</summary>
    public class FloatMenuOptionProvider_LoadMissileMagazine : FloatMenuOptionProvider
    {
        protected override bool Drafted => true;
        protected override bool Undrafted => true;
        protected override bool Multiselect => false;

        public override IEnumerable<FloatMenuOption> GetOptionsFor(Pawn clickedPawn, FloatMenuContext context)
        {
            if (clickedPawn.Faction != Faction.OfPlayer || clickedPawn.Dead)
            {
                yield break;
            }
            Pawn loader = context.FirstSelectedPawn;
            if (loader == null || loader == clickedPawn || !loader.IsColonistPlayerControlled || !loader.RaceProps.Humanlike)
            {
                yield break;
            }
            foreach (CompAbilityEffect_MissileAmmo mag in CompAbilityEffect_MissileAmmo.AllOn(clickedPawn))
            {
                yield return OptionFor(mag, clickedPawn, loader);
            }
        }

        private static FloatMenuOption OptionFor(CompAbilityEffect_MissileAmmo mag, Pawn clickedPawn, Pawn loader)
        {
            ThingDef ammoDef = mag.Props.ammoDef;
            string label = "ROCA_MissileMagazine_Load".Translate(ammoDef.label, mag.Loaded, mag.Capacity);
            if (mag.Missing <= 0)
            {
                return new FloatMenuOption(label + ": " + "ROCA_MissileMagazine_Full".Translate(), null);
            }
            if (!loader.CanReach(clickedPawn, PathEndMode.Touch, Danger.Deadly))
            {
                return new FloatMenuOption(label + ": " + "NoPath".Translate().CapitalizeFirst(), null);
            }
            Thing ammo = GenClosest.ClosestThingReachable(loader.Position, loader.Map, ThingRequest.ForDef(ammoDef),
                PathEndMode.ClosestTouch, TraverseParms.For(loader), 9999f,
                t => !t.IsForbidden(loader) && loader.CanReserve(t));
            if (ammo == null)
            {
                return new FloatMenuOption(label + ": " + "ROCA_MissileMagazine_NoAmmo".Translate(ammoDef.label), null);
            }
            return FloatMenuUtility.DecoratePrioritizedTask(new FloatMenuOption(label, () =>
            {
                Job job = JobMaker.MakeJob(ROCA_MechDefOf.ROCA_LoadMissileMagazine, clickedPawn, ammo);
                job.count = System.Math.Min(mag.Missing, ammo.stackCount);
                loader.jobs.TryTakeOrderedJob(job, JobTag.Misc);
            }), loader, clickedPawn);
        }
    }

    /// <summary>A = 機體、B = 飛彈物品：拿起飛彈 → 走到機體旁 → 裝填。</summary>
    public class JobDriver_LoadMissileMagazine : JobDriver
    {
        private const TargetIndex MechInd = TargetIndex.A;
        private const TargetIndex AmmoInd = TargetIndex.B;

        private Pawn Mech => (Pawn)job.GetTarget(MechInd).Thing;

        private CompAbilityEffect_MissileAmmo Magazine => CompAbilityEffect_MissileAmmo.FindOn(Mech, job.GetTarget(AmmoInd).Thing?.def);

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return pawn.Reserve(job.GetTarget(AmmoInd), job, 1, job.count, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedOrNull(MechInd);
            this.FailOn(() => Mech.Dead || Magazine == null || Magazine.Missing <= 0);

            yield return Toils_Goto.GotoThing(AmmoInd, PathEndMode.ClosestTouch)
                .FailOnDespawnedNullOrForbidden(AmmoInd)
                .FailOnSomeonePhysicallyInteracting(AmmoInd);
            yield return Toils_Haul.StartCarryThing(AmmoInd, putRemainderInQueue: false, subtractNumTakenFromJobCount: false);
            yield return Toils_Goto.GotoThing(MechInd, PathEndMode.Touch);

            Toil wait = Toils_General.Wait(Magazine?.Props.loadTicks ?? 180, MechInd)
                .WithProgressBarToilDelay(MechInd);
            wait.FailOn(() => !pawn.CanReachImmediate(Mech, PathEndMode.Touch));
            wait.AddPreInitAction(() => Mech.pather?.StopDead());
            yield return wait;

            Toil load = ToilMaker.MakeToil("LoadMissileMagazine");
            load.initAction = () =>
            {
                Thing carried = pawn.carryTracker.CarriedThing;
                Magazine?.Load(carried);
                if (carried != null && !carried.Destroyed && pawn.carryTracker.CarriedThing == carried)
                {
                    pawn.carryTracker.TryDropCarriedThing(pawn.Position, ThingPlaceMode.Near, out _);
                }
            };
            load.defaultCompleteMode = ToilCompleteMode.Instant;
            yield return load;
        }
    }

    [DefOf]
    public static class ROCA_MechDefOf
    {
        public static JobDef ROCA_LoadMissileMagazine;

        static ROCA_MechDefOf()
        {
            DefOfHelper.EnsureInitializedInCtor(typeof(ROCA_MechDefOf));
        }
    }
}
