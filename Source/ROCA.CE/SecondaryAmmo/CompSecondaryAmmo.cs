using System.Collections.Generic;
using System.Linq;
using CombatExtended;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace ROCALogistic.CE
{
    /// <summary>
    /// Lets a CE gun switch between its own ammo/verb and a second launcher (CompProperties_SecondaryAmmo).
    /// Switching swaps CompAmmoUser.props and the primary verb's verbProps, and parks the magazine of the
    /// launcher going out of use in an AmmoData until it is switched back.
    /// Derives from CompRangedGizmoGiver so CE shows its gizmos on the wielder.
    /// </summary>
    public class CompSecondaryAmmo : CompRangedGizmoGiver
    {
        // Save labels are kept from the old WeaponUtility.dll so existing saves still load.
        private bool useSecondaryAmmo;
        private AmmoData mainAmmo;
        private AmmoData secondaryAmmo;

        private CompAmmoUser compAmmo;
        private CompEquippable compEquippable;
        private bool? isSharedAmmo;

        public CompProperties_SecondaryAmmo Props => (CompProperties_SecondaryAmmo)props;

        public bool IsSecondaryAmmoSelected => useSecondaryAmmo;

        public CompAmmoUser CompAmmo => compAmmo ??= parent.TryGetComp<CompAmmoUser>();

        private CompEquippable CompEquippable => compEquippable ??= parent.TryGetComp<CompEquippable>();

        private Verb PrimaryVerb => CompEquippable?.PrimaryVerb;

        public Pawn Holder => CompAmmo?.Holder;

        private CompProperties_AmmoUser MainAmmoProps => parent.def.GetCompProperties<CompProperties_AmmoUser>();

        private CompProperties_AmmoUser SecondaryAmmoProps => Props.secondaryAmmoProps;

        private VerbProperties MainVerbProps => parent.def.Verbs.FirstOrDefault();

        /// <summary>True when both launchers take the same ammo types, so there is nothing separate to track.</summary>
        public bool IsSharedAmmo => isSharedAmmo ??= ComputeSharedAmmo();

        public AmmoData MainAmmoData => mainAmmo ??= new AmmoData(0, MainAmmoProps?.ammoSet?.ammoTypes.FirstOrDefault()?.ammo);

        public AmmoData SecondaryAmmoData => secondaryAmmo ??= new AmmoData(0, SecondaryAmmoProps?.ammoSet?.ammoTypes.FirstOrDefault()?.ammo);

        /// <summary>The launcher that is not in use; its magazine is the one parked in AmmoData.</summary>
        private AmmoData InactiveAmmoData => useSecondaryAmmo ? MainAmmoData : SecondaryAmmoData;

        private CompProperties_AmmoUser InactiveAmmoProps => useSecondaryAmmo ? MainAmmoProps : SecondaryAmmoProps;

        public AmmoDef InactiveAmmo => InactiveAmmoData.selectedAmmo;

        public int InactiveMagCount => InactiveAmmoData.curMagCount;

        public int InactiveMagSize => InactiveAmmoProps?.magazineSize ?? 0;

        public string InactiveAmmoSetLabel => InactiveAmmoProps?.ammoSet?.LabelCap ?? "";

        private bool ComputeSharedAmmo()
        {
            List<AmmoLink> main = MainAmmoProps?.ammoSet?.ammoTypes;
            List<AmmoLink> secondary = SecondaryAmmoProps?.ammoSet?.ammoTypes;
            if (main == null || secondary == null || main.Count != secondary.Count)
            {
                return false;
            }
            HashSet<AmmoDef> secondaryAmmoDefs = new HashSet<AmmoDef>(secondary.Select(l => l.ammo));
            return main.All(l => secondaryAmmoDefs.Contains(l.ammo));
        }

        private void SwitchLauncher()
        {
            if (CompAmmo == null || PrimaryVerb == null)
            {
                return;
            }
            StoreActiveMagazine();
            useSecondaryAmmo = !useSecondaryAmmo;
            ApplyActiveLauncher();

            if (CompAmmo.CurMagCount == 0 && CompAmmo.IsEquippedGun)
            {
                TryReload();
            }
            Holder?.TryGetComp<CompInventory>()?.UpdateInventory();
        }

        /// <summary>Copies the live magazine of the launcher in use into its AmmoData.</summary>
        private void StoreActiveMagazine()
        {
            AmmoData active = useSecondaryAmmo ? SecondaryAmmoData : MainAmmoData;
            active.curMagCount = CompAmmo.CurMagCount;
            active.selectedAmmo = CompAmmo.SelectedAmmo;
        }

        /// <summary>Points CompAmmoUser and the primary verb at the launcher in use and loads its magazine.</summary>
        private void ApplyActiveLauncher()
        {
            CompProperties_AmmoUser ammoProps = useSecondaryAmmo ? SecondaryAmmoProps : MainAmmoProps;
            if (ammoProps != null)
            {
                CompAmmo.props = ammoProps;
            }
            VerbProperties verbProps = useSecondaryAmmo ? Props.secondaryVerb : MainVerbProps;
            if (PrimaryVerb != null && verbProps != null)
            {
                PrimaryVerb.verbProps = verbProps;
            }
            if (!IsSharedAmmo)
            {
                AmmoData data = useSecondaryAmmo ? SecondaryAmmoData : MainAmmoData;
                CompAmmo.ResetAmmoCount(data.selectedAmmo);
                CompAmmo.CurMagCount = data.curMagCount;
                CompAmmo.SelectedAmmo = data.selectedAmmo;
            }
        }

        private void TryReload()
        {
            Pawn holder = CompAmmo.Holder;
            if (holder?.jobs == null || !holder.Spawned)
            {
                return;
            }
            Job job = CompAmmo.TryMakeReloadJob();
            if (job == null)
            {
                return;
            }
            job.playerForced = true;
            holder.jobs.StartJob(job, JobCondition.InterruptForced, resumeCurJobAfterwards: holder.CurJob?.def != job.def);
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            if (Scribe.mode == LoadSaveMode.Saving && CompAmmo != null)
            {
                StoreActiveMagazine();
            }
            Scribe_Values.Look(ref useSecondaryAmmo, "CE_useSecondaryAmmo");
            Scribe_Deep.Look(ref mainAmmo, "CE_mainAmmoData");
            Scribe_Deep.Look(ref secondaryAmmo, "CE_secondaryAmmoProps");
            if (Scribe.mode == LoadSaveMode.PostLoadInit && useSecondaryAmmo && CompAmmo != null)
            {
                ApplyActiveLauncher();
            }
        }

        public override IEnumerable<Gizmo> CompGetGizmosExtra()
        {
            if (CompAmmo != null && !CompAmmo.UseAmmo)
            {
                yield break;
            }
            Pawn holder = Holder;
            if (holder != null && holder.Faction != Faction.OfPlayer)
            {
                yield break;
            }
            yield return new Command_Action
            {
                action = SwitchLauncher,
                defaultLabel = useSecondaryAmmo ? Props.secondaryWeaponLabel : Props.mainWeaponLabel,
                defaultDesc = Props.description,
                icon = ContentFinder<Texture2D>.Get(useSecondaryAmmo ? Props.secondaryCommandIcon : Props.mainCommandIcon, reportFailure: false),
            };
            if (!IsSharedAmmo)
            {
                yield return new GizmoSecondaryAmmoStatus(this);
            }
        }
    }
}
