using RimWorld;
using Verse;

namespace ROCALogistic
{
    [DefOf]
    public static class ROCA_DefOf
    {
        public static HediffDef ROCA_Hediff_SoldierRank;

        public static ThoughtDef ROCA_Thought_Promoted;
        public static ThoughtDef ROCA_Thought_PromotionCeremony;
        public static ThoughtDef ROCA_Thought_PromotedBy;
        public static ThoughtDef ROCA_Thought_AttendedPromotion;

        public static PawnRelationDef ROCA_Relation_Mentor;
        public static PawnRelationDef ROCA_Relation_Protege;

        static ROCA_DefOf()
        {
            DefOfHelper.EnsureInitializedInCtor(typeof(ROCA_DefOf));
        }
    }
}
