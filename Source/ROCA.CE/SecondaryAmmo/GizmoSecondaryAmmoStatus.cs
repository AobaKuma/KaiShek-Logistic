using UnityEngine;
using Verse;

namespace ROCALogistic.CE
{
    /// <summary>Shows the ammo set and magazine of the launcher that is not in use.</summary>
    [StaticConstructorOnStartup]
    public class GizmoSecondaryAmmoStatus : Gizmo
    {
        private static readonly Texture2D FullTex = SolidColorMaterials.NewSolidColorTexture(new Color(0.2f, 0.2f, 0.24f));
        private static readonly Texture2D BGTex = ContentFinder<Texture2D>.Get("UI/Widgets/DesButBG");

        private readonly CompSecondaryAmmo comp;

        public GizmoSecondaryAmmoStatus(CompSecondaryAmmo comp)
        {
            this.comp = comp;
        }

        public override float GetWidth(float maxWidth) => 120f;

        public override GizmoResult GizmoOnGUI(Vector2 topLeft, float maxWidth, GizmoRenderParms parms)
        {
            Rect rect = new Rect(topLeft.x, topLeft.y, GetWidth(maxWidth), Height);
            Widgets.DrawBox(rect);
            GUI.DrawTexture(rect, BGTex);
            Rect inner = rect.ContractedBy(6f);

            Rect labelRect = inner;
            labelRect.height = rect.height / 2f;
            Text.Font = GameFont.Tiny;
            Widgets.Label(labelRect, comp.InactiveAmmoSetLabel);

            int magSize = comp.InactiveMagSize;
            if (magSize > 0)
            {
                Rect barRect = inner;
                barRect.yMin = rect.y + rect.height / 2f;
                Widgets.FillableBar(barRect, (float)comp.InactiveMagCount / magSize, FullTex);
                Text.Font = GameFont.Small;
                Text.Anchor = TextAnchor.MiddleCenter;
                Widgets.Label(barRect, comp.InactiveMagCount + " / " + magSize);
                Text.Anchor = TextAnchor.UpperLeft;
            }
            Text.Font = GameFont.Small;

            TooltipHandler.TipRegion(rect, "ROCA_SecondaryAmmo_NotInUse".Translate());
            return new GizmoResult(GizmoState.Clear);
        }

        public override bool GroupsWith(Gizmo other) => other is GizmoSecondaryAmmoStatus;
    }
}
