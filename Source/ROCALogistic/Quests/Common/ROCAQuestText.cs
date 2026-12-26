using RimWorld;
using Verse;
using Verse.Grammar;

namespace ROCALogistic
{
    /// <summary>
    /// Resolves runtime letter/message text from a RulePackDef, so each letter can pick from several phrasings.
    /// Ported from DMS SupplyChainText.
    /// </summary>
    public static class ROCAQuestText
    {
        public static string Resolve(RulePackDef pack, string rootKeyword, params string[] keyValuePairs)
        {
            GrammarRequest request = default;
            request.Includes.Add(pack);
            for (int i = 0; i + 1 < keyValuePairs.Length; i += 2)
            {
                request.Rules.Add(new Rule_String(keyValuePairs[i], keyValuePairs[i + 1]));
            }
            return GrammarResolver.Resolve(rootKeyword, request, "ROCA_QuestText");
        }
    }

    [DefOf]
    public static class ROCA_QuestDefOf
    {
        public static QuestScriptDef ROCA_OfficerTraining;
        public static QuestScriptDef ROCA_RefresherTraining;
        public static QuestScriptDef ROCA_OfficerConferral;
        public static QuestScriptDef ROCA_ReorganizationPaperwork;

        public static RulePackDef ROCA_OfficerTrainingLetters;
        public static RulePackDef ROCA_SupplyChainLetters;
        public static RulePackDef ROCA_QuestDocumentRules;

        public static JobDef ROCA_ProcessQuestDocument;
        public static ThingDef ROCA_QuestDocument;

        public static FactionDef ROCA_GarrisonCommand;
        public static FactionDef ROCA_PLAN;

        static ROCA_QuestDefOf()
        {
            DefOfHelper.EnsureInitializedInCtor(typeof(ROCA_QuestDefOf));
        }
    }
}
