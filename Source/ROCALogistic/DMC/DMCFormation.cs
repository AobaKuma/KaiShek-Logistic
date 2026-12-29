using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.QuestGen;
using UnityEngine;
using Verse;

namespace ROCALogistic
{
    /// <summary>A supply slot as the colony can use it now.</summary>
    public class DMCIssueSlot
    {
        public ROCA_SupplySlot slot;
        public List<ThingDef> items;

        public string Label => slot.Label;

        public int Quota(int soldiers) => slot.Quota(soldiers);
    }

    /// <summary>The command post of the colony's own unit at one echelon (排長、連長、營長、旅長).</summary>
    public class DMCPost : IExposable
    {
        public ROCA_EchelonDef echelon;
        public Pawn commander;

        public void ExposeData()
        {
            WorldComponent_DMC.LookOptionalDef(ref echelon, "echelon");
            if (Scribe.mode == LoadSaveMode.Saving && commander != null && commander.Destroyed)
            {
                commander = null;
            }
            Scribe_References.Look(ref commander, "commander");
        }
    }

    /// <summary>
    /// A sister unit off the map (虛編單位): a platoon, company or battalion beside the colony's own.
    /// It never appears and brings no equipment, only the support calls of its type, each with its own cooldown.
    /// </summary>
    public class DMCSupportUnit : IExposable
    {
        public ROCA_EchelonDef size;

        /// <summary>2 to 4; number 1 is always the colony's own unit.</summary>
        public int index;

        public ROCA_UnitTypeDef type;

        private Dictionary<ROCA_SupportDef, int> lastUsed = new Dictionary<ROCA_SupportDef, int>();

        public ROCA_UnitFormation Formation => type?.FormationFor(size);

        public string Label => "ROCA_DMC_SupportUnitLabel".Translate(size.NodeLabel(index), Formation?.label ?? "-");

        public static float CooldownDays(ROCA_SupportDef s) =>
            s.cooldownDays * ROCA_DMCSettingsDef.Settings.unitSupportCooldownFactor * WorldComponent_DMC.SupportCooldownFactor;

        public int CooldownTicksLeft(ROCA_SupportDef s) => lastUsed.TryGetValue(s, out int last)
            ? Mathf.Max(0, last + (int)(CooldownDays(s) * GenDate.TicksPerDay) - Find.TickManager.TicksGame)
            : 0;

        public void Notify_SupportUsed(ROCA_SupportDef s) => lastUsed[s] = Find.TickManager.TicksGame;

        public void ResetCooldowns() => lastUsed.Clear();

        public void ExposeData()
        {
            WorldComponent_DMC.LookOptionalDef(ref size, "size");
            Scribe_Values.Look(ref index, "index");
            WorldComponent_DMC.LookOptionalDef(ref type, "type");
            Scribe_Collections.Look(ref lastUsed, "lastUsed", LookMode.Def, LookMode.Value);
            lastUsed ??= new Dictionary<ROCA_SupportDef, int>();
        }
    }

    /// <summary>
    /// Order of battle (編制). At every echelon the colony itself is unit no. 1 and needs an appointed commander;
    /// below the echelon it has reached there are three more units of each size that only give support.
    /// Filling an empty slot is free, changing a formed unit takes staff paperwork.
    /// See DESIGN_SupplyRequisition.md §3.
    /// </summary>
    public partial class WorldComponent_DMC
    {
        public const int UnitsPerParent = 4;

        private List<DMCPost> posts = new List<DMCPost>();
        private List<DMCSupportUnit> supportUnits = new List<DMCSupportUnit>();

        /// <summary>Whether the player has chosen the main unit's type at its present size; until then choosing is free.</summary>
        private bool mainFormed;

        /// <summary>The brigade's name with a placeholder for its type, while the player keeps a suggested one.</summary>
        private string brigadeNameTemplate;

        public bool MainFormed => mainFormed;

        public IReadOnlyList<DMCSupportUnit> SupportUnits => supportUnits;

        public string UnitLabel => UnitType.LabelCap;

        /// <summary>Echelon of the unit whose type the player chooses: the company, or the platoon while there is no company.</summary>
        public ROCA_EchelonDef MainEchelon => ROCA_EchelonDef.Ordered.LastOrDefault(e => e.choosesType && Reached(e));

        public bool Reached(ROCA_EchelonDef e) => e != null && Echelon != null && e.order <= Echelon.order;

        /// <summary>Support units of a size exist once the force is one echelon above it.</summary>
        public bool SupportUnitsOpen(ROCA_EchelonDef size) => size?.Next != null && Reached(size.Next);

        public DMCSupportUnit SupportUnit(ROCA_EchelonDef size, int index) =>
            supportUnits.FirstOrDefault(u => u.size == size && u.index == index);

        // ================================================================== commanders

        /// <summary>Who commands the colony's unit at this echelon. Null while the post is vacant.</summary>
        public Pawn Commander(ROCA_EchelonDef e)
        {
            Pawn p = posts.FirstOrDefault(x => x.echelon == e)?.commander;
            return p != null && CanHold(p, e) ? p : null;
        }

        /// <summary>Highest post the pawn holds, or null.</summary>
        public ROCA_EchelonDef PostOf(Pawn p) =>
            posts.Where(x => x.commander == p && Commander(x.echelon) == p).Select(x => x.echelon).OrderByDescending(e => e.order).FirstOrDefault();

        /// <summary>Still ours, enlisted, and senior enough. Skills are only checked on appointment.</summary>
        private bool CanHold(Pawn p, ROCA_EchelonDef e) =>
            Reached(e) && !p.Dead && !p.Destroyed && p.IsFreeColonist && !p.IsQuestLodger() && !PawnUtility.IsKidnappedPawn(p)
            && ROCARankUtil.GetRank(p) is ROCA_RankDef r && (e.commanderRank == null || r.rankOrder >= e.commanderRank.rankOrder);

        public AcceptanceReport CanAppoint(Pawn p, ROCA_EchelonDef e)
        {
            if (!Active || p == null || !Reached(e))
            {
                return false;
            }
            if (!CanHold(p, e))
            {
                return "ROCA_DMC_PostNeedRank".Translate(e.commanderRank?.LabelCap ?? "-");
            }
            ROCA_SkillReq lacking = e.commanderSkills.FirstOrDefault(s => !s.Satisfied(p));
            if (lacking != null)
            {
                return "ROCA_DMC_PostNeedSkill".Translate(lacking.skill.LabelCap, lacking.minLevel, lacking.CurrentLevel(p));
            }
            return true;
        }

        /// <summary>Puts someone in command; whoever held the post leaves it, and so does the appointee their old one.</summary>
        public bool Appoint(Pawn p, ROCA_EchelonDef e)
        {
            if (!CanAppoint(p, e).Accepted)
            {
                return false;
            }
            posts.RemoveAll(x => x.echelon == e || x.commander == p);
            posts.Add(new DMCPost { echelon = e, commander = p });
            AddLog(0f, "ROCA_DMC_Log_Appointed".Translate(p.LabelShortCap, e.commanderTitle));
            return true;
        }

        public void Relieve(ROCA_EchelonDef e) => posts.RemoveAll(x => x.echelon == e);

        /// <summary>Echelons whose post is vacant.</summary>
        public IEnumerable<ROCA_EchelonDef> VacantPosts => ROCA_EchelonDef.Ordered.Where(e => Reached(e) && Commander(e) == null);

        /// <summary>Hourly: clears the posts of those who died, left the service or lost the rank, and tells the player.</summary>
        private void CheckPosts()
        {
            foreach (DMCPost post in posts.ToList())
            {
                if (post.echelon != null && post.commander != null && CanHold(post.commander, post.echelon))
                {
                    continue;
                }
                posts.Remove(post);
                if (post.echelon != null && post.commander != null)
                {
                    Find.LetterStack.ReceiveLetter("ROCA_DMC_PostVacantLabel".Translate(post.echelon.commanderTitle),
                        "ROCA_DMC_PostVacantText".Translate(post.commander.LabelShortCap, post.echelon.commanderTitle), LetterDefOf.NeutralEvent);
                }
            }
        }

        // ================================================================== forming and reorganising

        /// <summary>The reorganisation whose paperwork is being done, or null. Only one runs at a time.</summary>
        public static QuestPart_ROCAReorganization PendingReorganization =>
            Find.QuestManager.QuestsListForReading.Where(q => q.State == QuestState.Ongoing)
                .SelectMany(q => q.PartsListForReading).OfType<QuestPart_ROCAReorganization>().FirstOrDefault();

        /// <summary>Whether giving the unit a type needs paperwork: only a unit that has already been formed does.</summary>
        public bool NeedsPaperwork(ROCA_EchelonDef size, int index) => index == 1 ? mainFormed : SupportUnit(size, index) != null;

        /// <summary>Whether a unit can be given this type now. Number 1 is the colony's own unit.</summary>
        public AcceptanceReport CanForm(ROCA_EchelonDef size, int index, ROCA_UnitTypeDef def)
        {
            if (!Active || def == null || size == null)
            {
                return false;
            }
            bool main = index == 1;
            if (main ? size != MainEchelon || def.supportOnly : index < 1 || index > UnitsPerParent || !SupportUnitsOpen(size))
            {
                return false;
            }
            if (def == (main ? UnitType : SupportUnit(size, index)?.type))
            {
                return "ROCA_DMC_UnitCurrent".Translate();
            }
            AcceptanceReport report = DMCRequirement.Report(def.Requirements(this, main));
            if (!report.Accepted)
            {
                return report;
            }
            if (!main)
            {
                if (def.FormationFor(size) == null)
                {
                    return false;
                }
                if (Commander(size.Next) == null)
                {
                    return "ROCA_DMC_FormNeedCommander".Translate(size.Next.commanderTitle);
                }
            }
            if (NeedsPaperwork(size, index))
            {
                if (PendingReorganization != null)
                {
                    return "ROCA_DMC_ReorganizePending".Translate();
                }
                if (DMCIssue.HomeMap(null) == null)
                {
                    return "ROCA_DMC_SupplyNoHome".Translate();
                }
            }
            return true;
        }

        /// <summary>Forms an empty unit at once, or starts the paperwork that turns a formed one into another type.</summary>
        public bool Form(ROCA_EchelonDef size, int index, ROCA_UnitTypeDef def, Map map = null)
        {
            if (!CanForm(size, index, def).Accepted)
            {
                return false;
            }
            if (!NeedsPaperwork(size, index))
            {
                SetType(size, index, def);
                return true;
            }
            Slate slate = new Slate();
            slate.Set("map", DMCIssue.HomeMap(map));
            slate.Set("reorgSize", size);
            slate.Set("reorgIndex", index);
            slate.Set("reorgType", def);
            slate.Set("unitName", UnitName(size, index));
            slate.Set("newTypeName", TypeName(size, index, def));
            slate.Set("documentCount", size.reorganizeDocuments);
            Quest quest = QuestUtility.GenerateQuestAndMakeAvailable(ROCA_QuestDefOf.ROCA_ReorganizationPaperwork, slate);
            quest.Accept(null);
            AddLog(0f, "ROCA_DMC_Log_ReorganizeStarted".Translate(UnitName(size, index), TypeName(size, index, def)));
            return true;
        }

        /// <summary>"2nd platoon (mortar platoon)"</summary>
        public string UnitName(ROCA_EchelonDef size, int index) => index == 1
            ? "ROCA_DMC_SupportUnitLabel".Translate(size.NodeLabel(1), UnitType.label).ToString()
            : SupportUnit(size, index)?.Label ?? size.NodeLabel(index);

        public static string TypeName(ROCA_EchelonDef size, int index, ROCA_UnitTypeDef def) =>
            index == 1 ? def.label : def.FormationFor(size)?.label ?? def.label;

        public void SetType(ROCA_EchelonDef size, int index, ROCA_UnitTypeDef def)
        {
            if (index == 1)
            {
                ROCA_UnitTypeDef old = UnitType;
                unitType = def;
                mainFormed = true;
                RenameBrigade(old, def);
            }
            else
            {
                supportUnits.RemoveAll(u => u.size == size && u.index == index);
                supportUnits.Add(new DMCSupportUnit { size = size, index = index, type = def });
            }
            AddLog(0f, "ROCA_DMC_Log_Reorganized".Translate(size.NodeLabel(index), TypeName(size, index, def)));
        }

        // ================================================================== support

        /// <summary>Support calls the pawn can make as a commander: those of every support unit below their post.</summary>
        public IEnumerable<(DMCSupportUnit unit, ROCA_SupportDef support)> UnitSupports(Pawn p)
        {
            ROCA_EchelonDef post = Active ? PostOf(p) : null;
            if (post == null)
            {
                yield break;
            }
            foreach (DMCSupportUnit u in supportUnits.Where(u => u.size.order < post.order && u.Formation != null).OrderByDescending(u => u.size.order).ThenBy(u => u.index))
            {
                foreach (ROCA_SupportDef s in u.Formation.supports)
                {
                    yield return (u, s);
                }
            }
        }

        public AcceptanceReport CanCallUnitSupport(Pawn p, DMCSupportUnit unit, ROCA_SupportDef s)
        {
            if (!UnitSupports(p).Contains((unit, s)))
            {
                return "ROCA_DMC_SupportNotCommander".Translate();
            }
            if (PendingReorganization is QuestPart_ROCAReorganization r && r.size == unit.size && r.index == unit.index)
            {
                return "ROCA_DMC_SupportReorganizing".Translate();
            }
            int cd = unit.CooldownTicksLeft(s);
            return cd > 0 ? "ROCA_Support_Cooldown".Translate(cd.ToStringTicksToPeriod()) : (AcceptanceReport)true;
        }

        // ================================================================== brigade name

        private const string TypePlaceholder = "@@";

        /// <summary>Only a brigade is named, and the type in its name follows the unit type.</summary>
        public bool CanNameBrigade => Active && Echelon != null && Echelon.Next == null;

        /// <summary>A name from the player faction's name table, with <see cref="TypePlaceholder"/> where the type goes.</summary>
        public static string NewBrigadeTemplate() => NameGenerator.GenerateName(ROCA_DMC_DefOf.ROCA_PlayerFaction,
            rootKeyword: "r_brigade", extraRules: new List<Verse.Grammar.Rule> { new Verse.Grammar.Rule_String("BrigadeType", TypePlaceholder) });

        public string BrigadeName(string template, ROCA_UnitTypeDef type) => template.Replace(TypePlaceholder, type.brigadeTag);

        /// <param name="template">What the name was made from; null when the player typed their own.</param>
        public void NameBrigade(string name, string template)
        {
            NamePlayerFactionDialogUtility.Named(name);
            brigadeNameTemplate = template;
        }

        /// <summary>Swaps the type in the brigade's name, unless the player has written another name since.</summary>
        private void RenameBrigade(ROCA_UnitTypeDef from, ROCA_UnitTypeDef to)
        {
            if (!brigadeNameTemplate.NullOrEmpty() && Faction.OfPlayer.HasName && Faction.OfPlayer.Name == BrigadeName(brigadeNameTemplate, from))
            {
                Faction.OfPlayer.Name = BrigadeName(brigadeNameTemplate, to);
            }
        }

        // ================================================================== issue

        /// <summary>Everything the colony can request at this level, by slot, on the equipment or the ammunition form.</summary>
        public List<DMCIssueSlot> IssueSlots(int cooperationLevel, bool ammo) => IssueSlots(UnitType, cooperationLevel, ammo);

        public static List<DMCIssueSlot> IssueSlots(ROCA_UnitTypeDef unit, int cooperationLevel, bool ammo) =>
            unit.supplySlots.Concat(S.ammoSlots).Where(s => s.ammo == ammo).Select(s => new DMCIssueSlot { slot = s, items = s.ItemsAt(cooperationLevel).ToList() }).Where(s => s.items.Count > 0).ToList();

        // ================================================================== saving

        /// <summary>Units of a mod that is gone are dropped quietly, like the unit type.</summary>
        private void ExposeFormation()
        {
            Scribe_Collections.Look(ref posts, "posts", LookMode.Deep);
            Scribe_Collections.Look(ref supportUnits, "supportUnits", LookMode.Deep);
            Scribe_Values.Look(ref mainFormed, "mainFormed", unitType != null, forceSave: true);
            Scribe_Values.Look(ref brigadeNameTemplate, "brigadeNameTemplate");
            if (Scribe.mode == LoadSaveMode.LoadingVars)
            {
                posts ??= new List<DMCPost>();
                supportUnits ??= new List<DMCSupportUnit>();
                supportUnits.RemoveAll(u => u?.Formation == null);

                // Saves from when platoons of other types were attached for their equipment.
                List<string> attached = null;
                Scribe_Collections.Look(ref attached, "attachments", LookMode.Value);
                ROCA_EchelonDef platoon = ROCA_EchelonDef.Lowest;
                int index = 2;
                foreach (ROCA_UnitTypeDef t in (attached ?? new List<string>()).Select(DefDatabase<ROCA_UnitTypeDef>.GetNamedSilentFail))
                {
                    if (t?.FormationFor(platoon) != null && SupportUnit(platoon, index) == null)
                    {
                        supportUnits.Add(new DMCSupportUnit { size = platoon, index = index++, type = t });
                    }
                }
            }
        }

        // ================================================================== dev

        [LudeonTK.DebugAction("ROCA DMC", "Finish reorganization paperwork", allowedGameStates = LudeonTK.AllowedGameStates.Playing)]
        private static void DebugFinishPaperwork() => PendingReorganization?.Finish();

        [LudeonTK.DebugAction("ROCA DMC", "Reset support unit cooldowns", allowedGameStates = LudeonTK.AllowedGameStates.Playing)]
        private static void DebugResetUnitCooldowns() => Get?.supportUnits.ForEach(u => u.ResetCooldowns());
    }

    /// <summary>Names the brigade: suggestions carry its unit type, but any name may be typed.</summary>
    public class Dialog_NameBrigade : Dialog_GiveName
    {
        private readonly WorldComponent_DMC dmc;
        private string template;
        private string suggested;

        public Dialog_NameBrigade(WorldComponent_DMC dmc)
        {
            this.dmc = dmc;
            nameGenerator = Suggest;
            curName = Suggest();
            nameMessageKey = "ROCA_DMC_NameBrigadeMessage";
            gainedNameMessageKey = "ROCA_DMC_NameBrigadeDone";
            invalidNameMessageKey = "PlayerFactionNameIsInvalid";
            closeOnCancel = true;
            doCloseX = true;
        }

        private string Suggest()
        {
            template = WorldComponent_DMC.NewBrigadeTemplate();
            return suggested = dmc.BrigadeName(template, dmc.UnitType);
        }

        protected override bool IsValidName(string s) => NamePlayerFactionDialogUtility.IsValidName(s);

        protected override void Named(string s) => dmc.NameBrigade(s, s == suggested ? template : null);
    }

    /// <summary>"Command post vacant": a unit has no commander although someone qualifies.</summary>
    public class Alert_ROCACommandVacant : Alert
    {
        private const int RecheckTicks = 300;
        private int lastCheck = -99999;
        private readonly List<Pawn> candidates = new List<Pawn>();
        private readonly List<string> vacant = new List<string>();

        public Alert_ROCACommandVacant()
        {
            defaultLabel = "ROCA_DMC_AlertVacantLabel".Translate();
            defaultPriority = AlertPriority.Medium;
        }

        private void Recalc()
        {
            int now = Find.TickManager.TicksGame;
            if (now >= lastCheck && now - lastCheck < RecheckTicks)
            {
                return;
            }
            lastCheck = now;
            candidates.Clear();
            vacant.Clear();
            WorldComponent_DMC c = WorldComponent_DMC.Get;
            if (c == null || !c.Active)
            {
                return;
            }
            List<Pawn> free = ROCARankUtil.AllSoldiers().Where(p => c.PostOf(p) == null).ToList();
            foreach (ROCA_EchelonDef e in c.VacantPosts)
            {
                List<Pawn> fit = free.Where(p => c.CanAppoint(p, e).Accepted).ToList();
                if (fit.Count > 0)
                {
                    vacant.Add("  - " + e.commanderTitle.CapitalizeFirst() + ": " + string.Join(", ", fit.Select(p => p.LabelShort)));
                    candidates.AddRange(fit.Where(p => !candidates.Contains(p)));
                }
            }
        }

        public override TaggedString GetExplanation() => "ROCA_DMC_AlertVacantDesc".Translate(string.Join("\n", vacant));

        public override AlertReport GetReport()
        {
            Recalc();
            return AlertReport.CulpritsAre(candidates);
        }
    }
}
