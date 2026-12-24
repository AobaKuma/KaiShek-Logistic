using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace ROCALogistic
{
    /// <summary>
    /// Shows the ROCA rank on vanilla's character card, in the row of faction / ideoligion / role chips,
    /// right before the royal titles. Clicking it opens the 軍籍 tab.
    /// </summary>
    [HarmonyPatch(typeof(CharacterCardUtility), "DoTopStack")]
    public static class Patch_CharacterCardRank
    {
        private const float InsigniaWidth = 33f;

        public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            List<CodeInstruction> codes = instructions.ToList();
            // "pawn.royalty != null" starts the title chips: the pawn is on the stack there, so no label has to move.
            int index = codes.FindIndex(c => c.LoadsField(AccessTools.Field(typeof(Pawn), nameof(Pawn.royalty))));
            if (index < 0)
            {
                Log.Warning("[ROCA] CharacterCardUtility.DoTopStack has changed; ranks are not shown on the character card.");
                return codes;
            }
            codes.InsertRange(index, new[]
            {
                new CodeInstruction(OpCodes.Dup),
                new CodeInstruction(OpCodes.Ldsfld, AccessTools.Field(typeof(CharacterCardUtility), "tmpStackElements")),
                CodeInstruction.Call(typeof(Patch_CharacterCardRank), nameof(AddRank)),
            });
            return codes;
        }

        public static void AddRank(Pawn pawn, List<GenUI.AnonymousStackElement> elements)
        {
            Hediff_ROCARank record = ROCARankUtil.RankHediff(pawn);
            if (record?.rank == null)
            {
                return;
            }
            string label = record.rank.LabelCap;
            elements.Add(new GenUI.AnonymousStackElement
            {
                drawer = r => Draw(r, pawn, record, label),
                width = Text.CalcSize(label).x + InsigniaWidth + 10f,
            });
        }

        private static void Draw(Rect r, Pawn pawn, Hediff_ROCARank record, string label)
        {
            Color color = GUI.color;
            GUI.color = CharacterCardUtility.StackElementBackground;
            GUI.DrawTexture(r, BaseContent.WhiteTex);
            GUI.color = color;
            Widgets.DrawHighlightIfMouseover(r);
            ROCAInsignia.Draw(new Rect(r.x, r.y, InsigniaWidth, r.height), record.rank);
            Widgets.Label(new Rect(r.x + InsigniaWidth + 5f, r.y, r.width - InsigniaWidth - 5f, r.height), label);

            // The card is also drawn in dialogs and for corpses, where there is no service tab to open.
            bool canOpen = Current.ProgramState == ProgramState.Playing
                && Find.Selector.SingleSelectedThing == pawn
                && !Find.WindowStack.AnyWindowAbsorbingAllInput
                && Find.WindowStack.WindowOfType<Dialog_InfoCard>() == null;
            if (canOpen && Widgets.ButtonInvisible(r))
            {
                InspectPaneUtility.OpenTab(typeof(ITab_ROCAService));
            }
            if (Mouse.IsOver(r))
            {
                TooltipHandler.TipRegion(r, () => Tip(record, canOpen), pawn.thingIDNumber ^ 0x524F4341);
            }
        }

        private static string Tip(Hediff_ROCARank record, bool canOpen)
        {
            string tip = record.Label.AsTipTitle() + "\n" + record.TimeInRankText;
            if (!record.rank.description.NullOrEmpty())
            {
                tip += "\n\n" + record.rank.description;
            }
            if (canOpen)
            {
                tip += "\n\n" + "ROCA_CardRank_ClickToView".Translate().Colorize(ColoredText.SubtleGrayColor);
            }
            return tip;
        }
    }
}
