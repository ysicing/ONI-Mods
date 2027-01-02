using System;
using System.Collections.Generic;
using HarmonyLib;
using PeterHan.PLib.Core;
using PeterHan.PLib.Options;
using UnityEngine;

[assembly: System.Reflection.AssemblyVersion(OniFlora.Mod.Version)]

namespace OniFlora
{
    public sealed class Mod : KMod.UserMod2
    {
        internal const string Version = "0.4.0";

        public override void OnLoad(Harmony harmony)
        {
            I18n.Init(mod);
            PUtil.InitLibrary();
            Settings.Reload();
            new POptions().RegisterOptions(this, typeof(Settings));
            base.OnLoad(harmony);
            Debug.Log("[OniFlora] Loaded " + Version + " (" + I18n.Language + ")");
        }
    }

    public sealed class TemperatureRange
    {
        private const int ColdLimit = -100;
        private const int HeatLimit = 200;

        [Option(Settings.Prefix + "FREEZE"), Limit(ColdLimit, HeatLimit)]
        public int Freeze { get; set; }

        [Option(Settings.Prefix + "MINIMUM"), Limit(ColdLimit, HeatLimit)]
        public int Minimum { get; set; }

        [Option(Settings.Prefix + "MAXIMUM"), Limit(ColdLimit, HeatLimit)]
        public int Maximum { get; set; }

        [Option(Settings.Prefix + "OVERHEAT"), Limit(ColdLimit, HeatLimit)]
        public int Overheat { get; set; }

        public TemperatureRange() { }

        internal TemperatureRange(int freeze, int minimum, int maximum, int overheat)
        {
            Freeze = freeze;
            Minimum = minimum;
            Maximum = maximum;
            Overheat = overheat;
        }

        internal bool Valid => Freeze >= ColdLimit && Freeze <= Minimum && Minimum <= Maximum
            && Maximum <= Overheat && Overheat <= HeatLimit;
        internal bool Survives(float celsius) => celsius >= Freeze && celsius <= Overheat;
        internal bool Active(float celsius) => celsius >= Minimum && celsius <= Maximum;
    }

    [ModInfo(null, null, collapse: true)]
    [ConfigFile("settings.json", IndentOutput: true, SharedConfigLocation: true)]
    internal sealed partial class Settings : IOptions
    {
        internal static Settings Current { get; private set; } = new Settings();
        internal const int DefaultLight = 1000;
        internal const string Prefix = "STRINGS.UI.ONIFLORA.";

        [Option(Prefix + "USECLOCK", null, Prefix + "GENERAL")]
        public bool UseClock { get; set; } = false;

        [Option(Prefix + "LIGHT", null, Prefix + "GENERAL"), Limit(1, 5000)]
        public int LightThreshold { get; set; } = DefaultLight;

        [Option(Prefix + "STARTERLIGHT", null, Prefix + "GENERAL"), Limit(0, 5000)]
        public int StarterLight { get; set; } = DefaultLight;

        [Option(Prefix + "START", null, Prefix + "GENERAL")]
        public bool SpawnAtStart { get; set; } = true;

        [Option(Prefix + "SPAWNPOD", null, Prefix + "GENERAL")]
        public bool SpawnPod { get; set; } = true;

        [Option(Prefix + "SPAWNRESCUE", null, Prefix + "GENERAL")]
        public bool SpawnRescue { get; set; } = true;

        [Option(Prefix + "LILYCHANCE", null, Prefix + "GENERAL"), Limit(0, 100)]
        public int LilyChance { get; set; } = 30;

        [Option(Prefix + "MOSSCHANCE", null, Prefix + "GENERAL"), Limit(0, 100)]
        public int MossChance { get; set; } = 20;

        [Option(Prefix + "DAY", null, Prefix + "NAME"), Limit(1, 100)]
        public int OxygenProduced { get; set; } = 60;

        [Option(Prefix + "NIGHT", null, Prefix + "NAME"), Limit(1, 100)]
        public int OxygenConsumed { get; set; } = 15;

        [Option(Prefix + "CARBONINTAKE", null, Prefix + "NAME"), Limit(0.1, 50)]
        public float CarbonIntake { get; set; } = 1.0f;

        [Option(Prefix + "CARBONOUTPUT", null, Prefix + "NAME"), Limit(1, 100)]
        public int CarbonOutput { get; set; } = 8;

        [Option(Prefix + "MINPRESSURE", null, Prefix + "NAME"), Limit(0, 5000)]
        public int DawnMinPressure { get; set; } = 25;

        [Option(Prefix + "MAXPRESSURE", null, Prefix + "NAME"), Limit(1, 9000)]
        public int DawnMaxPressure { get; set; } = 1800;

        [Option(Prefix + "NIGHTRESERVE", null, Prefix + "NAME"), Limit(0, 5000)]
        public int NightReserve { get; set; } = 100;

        [Option(Prefix + "TEMPERATURE", null, Prefix + "NAME")]
        public TemperatureRange DawnBloomTemperature { get; set; } = new TemperatureRange(-10, 5, 40, 65);

        [Option(Prefix + "PODCAPACITY", null, Prefix + "OXYGENPOD"), Limit(1, 100)]
        public int PodCapacity { get; set; } = 15;

        [Option(Prefix + "PODINTAKE", null, Prefix + "OXYGENPOD"), Limit(1, 100)]
        public int PodIntake { get; set; } = 20;

        [Option(Prefix + "PODRELEASE", null, Prefix + "OXYGENPOD"), Limit(1, 200)]
        public int PodRelease { get; set; } = 40;

        [Option(Prefix + "PODSTOREABOVE", null, Prefix + "OXYGENPOD"), Limit(1, 9000)]
        public int PodStoreAbove { get; set; } = 500;

        [Option(Prefix + "PODRELEASEBELOW", null, Prefix + "OXYGENPOD"), Limit(0, 9000)]
        public int PodReleaseBelow { get; set; } = 300;

        [Option(Prefix + "PODNIGHTBELOW", null, Prefix + "OXYGENPOD"), Limit(0, 9000)]
        public int PodNightBelow { get; set; } = 800;

        [Option(Prefix + "MAXPRESSURE", null, Prefix + "OXYGENPOD"), Limit(1, 9000)]
        public int PodMaxPressure { get; set; } = 1800;

        [Option(Prefix + "TEMPERATURE", null, Prefix + "OXYGENPOD")]
        public TemperatureRange OxygenPodTemperature { get; set; } = new TemperatureRange(-15, 0, 45, 70);

        [Option(Prefix + "RESCUETHRESHOLD", null, Prefix + "RESCUEBLOOM"), Limit(1, 5000)]
        public int RescueThreshold { get; set; } = 50;

        [Option(Prefix + "RESCUERECOVERY", null, Prefix + "RESCUEBLOOM"), Limit(1, 9000)]
        public int RescueRecovery { get; set; } = 300;

        [Option(Prefix + "RESCUERADIUS", null, Prefix + "RESCUEBLOOM"), Limit(1, 20)]
        public int RescueRadius { get; set; } = 3;

        [Option(Prefix + "RESCUEUSES", null, Prefix + "RESCUEBLOOM"), Limit(1, 10)]
        public int RescueUses { get; set; } = 3;

        [Option(Prefix + "RESCUERATE", null, Prefix + "RESCUEBLOOM"), Limit(1, 500)]
        public int RescueRate { get; set; } = 200;

        [Option(Prefix + "RESCUESECONDS", null, Prefix + "RESCUEBLOOM"), Limit(1, 600)]
        public int RescueSeconds { get; set; } = 60;

        [Option(Prefix + "RESCUEMASS", null, Prefix + "RESCUEBLOOM"), Limit(0.1, 100)]
        public float RescueMass { get; set; } = 12f;

        [Option(Prefix + "MAXPRESSURE", null, Prefix + "RESCUEBLOOM"), Limit(1, 9000)]
        public int RescueMaxPressure { get; set; } = 1800;

        [Option(Prefix + "TEMPERATURE", null, Prefix + "RESCUEBLOOM")]
        public TemperatureRange RescueBloomTemperature { get; set; } = new TemperatureRange(-15, 0, 40, 65);

        [Option(Prefix + "LILYINTAKE", null, Prefix + "CARBONLILY"), Limit(0.1, 50)]
        public float LilyIntake { get; set; } = 2.0f;

        [Option(Prefix + "LILYOXYGEN", null, Prefix + "CARBONLILY"), Limit(1, 100)]
        public int LilyOxygen { get; set; } = 20;

        [Option(Prefix + "LILYMINCARBON", null, Prefix + "CARBONLILY"), Limit(0, 9000)]
        public int LilyMinCarbon { get; set; } = 200;

        [Option(Prefix + "LILYMAXOXYGEN", null, Prefix + "CARBONLILY"), Limit(1, 9000)]
        public int LilyMaxOxygen { get; set; } = 1500;

        [Option(Prefix + "MAXPRESSURE", null, Prefix + "CARBONLILY"), Limit(1, 9000)]
        public int LilyMaxPressure { get; set; } = 2500;

        [Option(Prefix + "TEMPERATURE", null, Prefix + "CARBONLILY")]
        public TemperatureRange CarbonLilyTemperature { get; set; } = new TemperatureRange(-5, 10, 45, 65);

        [Option(Prefix + "SUNRATE", null, Prefix + "SUNTWIN"), Limit(1, 100)]
        public int SunRate { get; set; } = 25;

        [Option(Prefix + "MAXPRESSURE", null, Prefix + "SUNTWIN"), Limit(1, 9000)]
        public int SunMaxPressure { get; set; } = 1800;

        [Option(Prefix + "UNPAIREDPERCENT", null, Prefix + "SUNTWIN"), Limit(0, 100)]
        public int UnpairedPercent { get; set; } = 20;

        [Option(Prefix + "LOWCARBONPERCENT", null, Prefix + "SUNTWIN"), Limit(0, 100)]
        public int LowCarbonPercent { get; set; } = 50;

        [Option(Prefix + "TEMPERATURE", null, Prefix + "SUNTWIN")]
        public TemperatureRange SunTwinTemperature { get; set; } = new TemperatureRange(-10, 10, 40, 60);

        [Option(Prefix + "MOONRATE", null, Prefix + "MOONTWIN"), Limit(0.1, 50)]
        public float MoonRate { get; set; } = 1.5f;

        [Option(Prefix + "TEMPERATURE", null, Prefix + "MOONTWIN")]
        public TemperatureRange MoonTwinTemperature { get; set; } = new TemperatureRange(-15, 0, 35, 55);

        [Option(Prefix + "MOSSRATE", null, Prefix + "ROAMINGMOSS"), Limit(1, 100)]
        public int MossRate { get; set; } = 5;

        [Option(Prefix + "SPREADSECONDS", null, Prefix + "ROAMINGMOSS"), Limit(1, 600)]
        public int SpreadSeconds { get; set; } = 60;

        [Option(Prefix + "MOSSLIMIT", null, Prefix + "ROAMINGMOSS"), Limit(1, 100)]
        public int MossLimit { get; set; } = 8;

        [Option(Prefix + "MOSSSPREADBELOW", null, Prefix + "ROAMINGMOSS"), Limit(1, 9000)]
        public int MossSpreadBelow { get; set; } = 300;

        [Option(Prefix + "MOSSRESTABOVE", null, Prefix + "ROAMINGMOSS"), Limit(1, 9000)]
        public int MossRestAbove { get; set; } = 800;

        [Option(Prefix + "MAXPRESSURE", null, Prefix + "ROAMINGMOSS"), Limit(1, 9000)]
        public int MossMaxPressure { get; set; } = 1800;

        [Option(Prefix + "TEMPERATURE", null, Prefix + "ROAMINGMOSS")]
        public TemperatureRange RoamingMossTemperature { get; set; } = new TemperatureRange(-20, 0, 40, 65);

        [Option(Prefix + "CLEANRATE", null, Prefix + "WATERLILY"), Limit(1, 250)]
        public int CleanRate { get; set; } = 50;

        [Option(Prefix + "CLEANYIELD", null, Prefix + "WATERLILY"), Limit(1, 100)]
        public float CleanYield { get; set; } = 90.0f;

        [Option(Prefix + "MINWATER", null, Prefix + "WATERLILY"), Limit(1, 2000)]
        public int CleanMinimum { get; set; } = 100;

        [Option(Prefix + "TEMPERATURE", null, Prefix + "WATERLILY")]
        public TemperatureRange WaterLilyTemperature { get; set; } = new TemperatureRange(-5, 5, 40, 60);

        [Option(Prefix + "GRASSRATE", null, Prefix + "OXYGENGRASS"), Limit(1, 100)]
        public int GrassRate { get; set; } = 10;

        [Option(Prefix + "MINWATER", null, Prefix + "OXYGENGRASS"), Limit(1, 2000)]
        public int GrassMinimum { get; set; } = 50;

        [Option(Prefix + "MAXPRESSURE", null, Prefix + "OXYGENGRASS"), Limit(1, 9000)]
        public int GrassMaxPressure { get; set; } = 1800;

        [Option(Prefix + "POLLUTIONSECONDS", null, Prefix + "OXYGENGRASS"), Limit(1, 6000)]
        public int PollutionSeconds { get; set; } = 1200;

        [Option(Prefix + "TEMPERATURE", null, Prefix + "OXYGENGRASS")]
        public TemperatureRange OxygenGrassTemperature { get; set; } = new TemperatureRange(-10, 0, 35, 55);

        [Option(Prefix + "SALTRATE", null, Prefix + "SALTALGAE"), Limit(1, 250)]
        public int SaltRate { get; set; } = 30;

        [Option(Prefix + "BRINERATE", null, Prefix + "SALTALGAE"), Limit(1, 250)]
        public int BrineRate { get; set; } = 15;

        [Option(Prefix + "MINWATER", null, Prefix + "SALTALGAE"), Limit(1, 2000)]
        public int SaltMinimum { get; set; } = 50;

        [Option(Prefix + "SALTPERCENT", null, Prefix + "SALTALGAE"), Limit(0, 99)]
        public float SaltPercent { get; set; } = 7.0f;

        [Option(Prefix + "BRINEPERCENT", null, Prefix + "SALTALGAE"), Limit(0, 99)]
        public float BrinePercent { get; set; } = 30.0f;

        [Option(Prefix + "TEMPERATURE", null, Prefix + "SALTALGAE")]
        public TemperatureRange SaltAlgaeTemperature { get; set; } = new TemperatureRange(-10, -2, 45, 70);

        [Option(Prefix + "GERMRATE", null, Prefix + "GERMMOSS"), Limit(0, 100)]
        public float GermRate { get; set; } = 2.0f;

        [Option(Prefix + "NEARBYRATE", null, Prefix + "GERMMOSS"), Limit(0, 100)]
        public float NearbyRate { get; set; } = 0.5f;

        [Option(Prefix + "DRYSECONDS", null, Prefix + "GERMMOSS"), Limit(1, 6000)]
        public int DrySeconds { get; set; } = 600;

        [Option(Prefix + "TEMPERATURE", null, Prefix + "GERMMOSS")]
        public TemperatureRange GermMossTemperature { get; set; } = new TemperatureRange(-15, 0, 50, 75);

        internal TemperatureRange Climate(Species kind)
        {
            switch (kind)
            {
                case Species.DawnBloom: return DawnBloomTemperature;
                case Species.OxygenPod: return OxygenPodTemperature;
                case Species.RescueBloom: return RescueBloomTemperature;
                case Species.CarbonLily: return CarbonLilyTemperature;
                case Species.CloudBloom: return CloudBloomTemperature;
                case Species.SunTwin: return SunTwinTemperature;
                case Species.MoonTwin: return MoonTwinTemperature;
                case Species.RoamingMoss: return RoamingMossTemperature;
                case Species.WaterLily: return WaterLilyTemperature;
                case Species.OxygenGrass: return OxygenGrassTemperature;
                case Species.SaltAlgae: return SaltAlgaeTemperature;
                case Species.GermMoss: return GermMossTemperature;
                default: throw new ArgumentOutOfRangeException(nameof(kind));
            }
        }

        internal static void Reload()
        {
            var saved = POptions.ReadSettings<Settings>() ?? new Settings();
            saved.Validate();
            Current = saved;
        }

        internal void Validate()
        {
            // 手改 JSON 也要遵守选项面板的范围。只重置无效字段，保留旧版已经保存的速率。
            ValidateFields(this, new Settings());
            if (LeafStart >= BudStart) BudStart = LeafStart + 1;
            if (LeafYield > BudYield) BudYield = LeafYield;
            if (DawnMinPressure > DawnMaxPressure) DawnMinPressure = DawnMaxPressure;
            if (PodReleaseBelow > PodStoreAbove) PodReleaseBelow = PodStoreAbove;
            if (RescueRecovery <= RescueThreshold) RescueRecovery = RescueThreshold + 1;
            if (MossSpreadBelow > MossRestAbove) MossSpreadBelow = MossRestAbove;
        }

        private static void ValidateFields(object settings, object defaults)
        {
            foreach (var property in settings.GetType().GetProperties())
            {
                var value = property.GetValue(settings);
                if (value is Cultivation culture)
                {
                    ValidateFields(culture, property.GetValue(defaults));
                    continue;
                }
                if (property.PropertyType == typeof(TemperatureRange))
                {
                    if (value is TemperatureRange range && range.Valid) continue;
                }
                else if (value != null)
                {
                    var limit = (LimitAttribute)Attribute.GetCustomAttribute(property, typeof(LimitAttribute));
                    if (limit == null) continue;
                    double number = Convert.ToDouble(value);
                    if (number >= limit.Minimum && number <= limit.Maximum) continue;
                }
                property.SetValue(settings, property.GetValue(defaults));
            }
        }

        public IEnumerable<IOptionsEntry> CreateOptions() => Array.Empty<IOptionsEntry>();

        public void OnOptionsChanged() => Reload();
    }
}
