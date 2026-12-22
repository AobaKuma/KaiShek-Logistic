using RimWorld;
using UnityEngine;
using Verse;

namespace ROCALogistic
{
    /// <summary>Standing alert while the Defense Mobilization Command's front is in the critical band.</summary>
    public class Alert_DMCFrontCritical : Alert_Critical
    {
        public Alert_DMCFrontCritical()
        {
            defaultLabel = "ROCA_DMC_AlertLabel".Translate();
        }

        public override AlertReport GetReport()
        {
            WorldComponent_DMC c = WorldComponent_DMC.Get;
            return c != null && c.Active && c.Band == DMCFrontBand.Critical;
        }

        public override TaggedString GetExplanation()
        {
            WorldComponent_DMC c = WorldComponent_DMC.Get;
            if (c == null)
            {
                return "";
            }
            return "ROCA_DMC_AlertText".Translate(Mathf.RoundToInt(c.front), Mathf.RoundToInt(ROCA_DMCSettingsDef.Settings.frontMax),
                c.ForecastDays.ToString("0"));
        }
    }
}
