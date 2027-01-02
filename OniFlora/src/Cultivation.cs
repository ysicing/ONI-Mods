using System;
using PeterHan.PLib.Options;

namespace OniFlora
{
    public sealed class Cultivation
    {
        [Option(Settings.Prefix + "GROWCYCLES"), Limit(0, 100)]
        public float Cycles { get; set; }

        [Option(Settings.Prefix + "WILDYIELD"), Limit(1, 100)]
        public int WildPercent { get; set; }

        [Option(Settings.Prefix + "PACKCHANCE"), Limit(0, 100)]
        public int PackageChance { get; set; }

        [Option(Settings.Prefix + "PACKCOUNT"), Limit(1, 20)]
        public int Seeds { get; set; }

        public Cultivation() : this(1, 25, 25, 1) { }

        internal Cultivation(float cycles, int wild, int chance, int seeds)
        {
            Cycles = cycles;
            WildPercent = wild;
            PackageChance = chance;
            Seeds = seeds;
        }
    }

    internal sealed partial class Settings
    {
        [Option(Prefix + "WILDSPEED", null, Prefix + "GROWTH"), Limit(1, 100)]
        public int WildSpeed { get; set; } = 25;

        [Option(Prefix + "LEAFSTART", null, Prefix + "GROWTH"), Limit(1, 98)]
        public int LeafStart { get; set; } = 25;

        [Option(Prefix + "BUDSTART", null, Prefix + "GROWTH"), Limit(2, 99)]
        public int BudStart { get; set; } = 60;

        [Option(Prefix + "LEAFYIELD", null, Prefix + "GROWTH"), Limit(0, 100)]
        public int LeafYield { get; set; } = 25;

        [Option(Prefix + "BUDYIELD", null, Prefix + "GROWTH"), Limit(0, 100)]
        public int BudYield { get; set; } = 50;

        [Option(Prefix + "SEEDPACKS", null, Prefix + "GROWTH")]
        public bool SeedPackages { get; set; } = true;

        [Option(Prefix + "PACKCYCLE", null, Prefix + "GROWTH"), Limit(1, 1000)]
        public int PackageCycle { get; set; } = 6;

        [Option(Prefix + "CULTIVATION", null, Prefix + "NAME")]
        public Cultivation DawnCultivation { get; set; } = new Cultivation(.5f, 100, 5, 1);

        [Option(Prefix + "CULTIVATION", null, Prefix + "OXYGENPOD")]
        public Cultivation PodCultivation { get; set; } = new Cultivation(1, 100, 20, 1);

        [Option(Prefix + "CULTIVATION", null, Prefix + "RESCUEBLOOM")]
        public Cultivation RescueCultivation { get; set; } = new Cultivation(.5f, 100, 20, 1);

        [Option(Prefix + "CULTIVATION", null, Prefix + "CARBONLILY")]
        public Cultivation CarbonCultivation { get; set; } = new Cultivation(2, 25, 60, 2);

        [Option(Prefix + "TWINCULTIVATION", null, Prefix + "SUNTWIN")]
        public Cultivation TwinCultivation { get; set; } = new Cultivation(2, 25, 20, 1);

        [Option(Prefix + "CULTIVATION", null, Prefix + "ROAMINGMOSS")]
        public Cultivation MossCultivation { get; set; } = new Cultivation(.25f, 25, 20, 1);

        [Option(Prefix + "CULTIVATION", null, Prefix + "WATERLILY")]
        public Cultivation WaterCultivation { get; set; } = new Cultivation(2, 25, 60, 2);

        [Option(Prefix + "CULTIVATION", null, Prefix + "OXYGENGRASS")]
        public Cultivation GrassCultivation { get; set; } = new Cultivation(1, 25, 60, 2);

        [Option(Prefix + "CULTIVATION", null, Prefix + "SALTALGAE")]
        public Cultivation SaltCultivation { get; set; } = new Cultivation(2, 25, 60, 2);

        [Option(Prefix + "CULTIVATION", null, Prefix + "GERMMOSS")]
        public Cultivation GermCultivation { get; set; } = new Cultivation(1, 25, 20, 1);

        [Option(Prefix + "CULTIVATION", null, Prefix + "CLOUDBLOOM")]
        public Cultivation CloudCultivation { get; set; } = new Cultivation(3, 25, 10, 1);

        [Option(Prefix + "LILYOXYGEN", null, Prefix + "CLOUDBLOOM"), Limit(1, 100)]
        public int CloudOxygen { get; set; } = 40;

        [Option(Prefix + "LILYINTAKE", null, Prefix + "CLOUDBLOOM"), Limit(0.1, 50)]
        public float CloudCarbon { get; set; } = 2;

        [Option(Prefix + "CLOUDMIN", null, Prefix + "CLOUDBLOOM"), Limit(0, 9000)]
        public int CloudMinCarbon { get; set; } = 100;

        [Option(Prefix + "CLOUDMAX", null, Prefix + "CLOUDBLOOM"), Limit(1, 9000)]
        public int CloudMaxPressure { get; set; } = 1800;

        [Option(Prefix + "CLOUDWATER", null, Prefix + "CLOUDBLOOM"), Limit(0, 100)]
        public float CloudWater { get; set; } = 24;

        [Option(Prefix + "CLOUDDIRT", null, Prefix + "CLOUDBLOOM"), Limit(0, 100)]
        public float CloudDirt { get; set; } = 4;

        [Option(Prefix + "CLOUDCHANCE", null, Prefix + "CLOUDBLOOM"), Limit(0, 100)]
        public int CloudChance { get; set; } = 100;

        [Option(Prefix + "TEMPERATURE", null, Prefix + "CLOUDBLOOM")]
        public TemperatureRange CloudBloomTemperature { get; set; } = new TemperatureRange(-10, 10, 40, 65);

        internal Cultivation Culture(Species kind)
        {
            switch (kind)
            {
                case Species.DawnBloom: return DawnCultivation;
                case Species.OxygenPod: return PodCultivation;
                case Species.RescueBloom: return RescueCultivation;
                case Species.CarbonLily: return CarbonCultivation;
                case Species.SunTwin:
                case Species.MoonTwin: return TwinCultivation;
                case Species.RoamingMoss: return MossCultivation;
                case Species.WaterLily: return WaterCultivation;
                case Species.OxygenGrass: return GrassCultivation;
                case Species.SaltAlgae: return SaltCultivation;
                case Species.GermMoss: return GermCultivation;
                case Species.CloudBloom: return CloudCultivation;
                default: throw new ArgumentOutOfRangeException(nameof(kind));
            }
        }
    }
}
