using System;
using KSerialization;
using UnityEngine;
using static OniFlora.I18n;

namespace OniFlora
{
    internal enum GrowthStage { Seedling, Leafing, Budding, Mature }

    [SerializationConfig(MemberSerialization.OptIn)]
    public sealed class FloraGrowth : KMonoBehaviour
    {
        [SerializeField] internal Species Kind;
        // 只有播种会重置进度。旧存档、开局野株和氧苔的营养繁殖分株都从成熟状态接入。
        [Serialize] private double maturity = 1;
        private ReceptacleMonitor receptacle;
        private bool inGreenhouse;

        internal bool Domestic => inGreenhouse || (receptacle != null && receptacle.Replanted);
        internal bool Mature => maturity >= 1;
        internal GrowthStage Stage => StageAt(maturity, Settings.Current);
        internal float Efficiency => Rate(Stage, Domestic, Settings.Current.Culture(Kind), Settings.Current);

        protected override void OnSpawn()
        {
            base.OnSpawn();
            receptacle = GetComponent<ReceptacleMonitor>();
            inGreenhouse = Kind == Species.DawnBloom ? GetComponent<DawnBloom>().Planter != null :
                GetComponent<ColonyPlant>().Planter != null;
        }

        internal static void Sow(GameObject plant)
        {
            var growth = plant.GetComponent<FloraGrowth>();
            if (growth != null && Settings.Current.Culture(growth.Kind).Cycles > 0) growth.maturity = 0;
        }

        internal static GrowthStage StageAt(double progress, Settings s)
        {
            if (progress >= 1) return GrowthStage.Mature;
            if (progress >= s.BudStart / 100d) return GrowthStage.Budding;
            return progress >= s.LeafStart / 100d ? GrowthStage.Leafing : GrowthStage.Seedling;
        }

        internal static float Rate(GrowthStage stage, bool domestic, Cultivation culture, Settings s)
        {
            if (stage == GrowthStage.Seedling) return 0;
            int percent = stage == GrowthStage.Leafing ? s.LeafYield :
                stage == GrowthStage.Budding ? s.BudYield : 100;
            return percent * (domestic ? 100 : culture.WildPercent) / 10000f;
        }

        internal static double Advance(double progress, float dt, bool domestic, Cultivation culture, Settings s)
        {
            if (culture.Cycles <= 0) return 1;
            double duration = culture.Cycles * Constants.SECONDS_PER_CYCLE;
            double speed = domestic ? 1 : s.WildSpeed / 100d;
            return Math.Min(1, progress + dt * speed / duration);
        }

        internal float Grow(float dt)
        {
            if (!Mature)
            {
                var s = Settings.Current;
                maturity = Advance(maturity, dt, Domestic, s.Culture(Kind), s);
            }
            return Efficiency;
        }

        internal string Pose(string maturePose)
        {
            switch (Stage)
            {
                case GrowthStage.Seedling: return "seedling";
                case GrowthStage.Leafing: return "leafing";
                case GrowthStage.Budding: return "budding";
                default: return maturePose;
            }
        }

        internal string Summary(float factor = 1)
        {
            bool flowers = Kind == Species.DawnBloom || Kind == Species.CloudBloom || Kind == Species.RescueBloom
                || Kind == Species.CarbonLily || Kind == Species.WaterLily || Kind == Species.SunTwin || Kind == Species.MoonTwin;
            string stage = flowers && Stage == GrowthStage.Budding ? "FlowerBud" : Stage.ToString();
            return T("GrowthStatus", T(Domestic ? "Domestic" : "Wild"), T(stage),
                (int)(maturity * 100), Math.Round(Efficiency * factor * 100, 2));
        }
    }
}
