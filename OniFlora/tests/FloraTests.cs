using System;
using System.Linq;
using Newtonsoft.Json;
using System.Text.RegularExpressions;
using OniFlora;

internal static class FloraTests
{
    private static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception(message);
        Console.WriteLine("PASS " + message);
    }

    private static string[] Placeholders(string text) =>
        Regex.Matches(text, @"\{[^}]+\}").Cast<Match>().Select(match => match.Value).OrderBy(x => x).ToArray();

    private static void Main()
    {
        var defaults = new Settings();
        Check(defaults.SpawnAtStart && defaults.LightThreshold == 1000 &&
            defaults.OxygenProduced == 60 && defaults.OxygenConsumed == 15, "starter and default rates");
        Check(FloraGrowth.StageAt(.24999, defaults) == GrowthStage.Seedling &&
            FloraGrowth.StageAt(.25, defaults) == GrowthStage.Leafing &&
            FloraGrowth.StageAt(.59999, defaults) == GrowthStage.Leafing &&
            FloraGrowth.StageAt(.6, defaults) == GrowthStage.Budding &&
            FloraGrowth.StageAt(1, defaults) == GrowthStage.Mature, "four maturity thresholds");
        var cloud = defaults.CloudCultivation;
        Check(FloraGrowth.Advance(0, 1800, true, cloud, defaults) == 1 &&
            FloraGrowth.Advance(0, 1800, false, cloud, defaults) == .25 &&
            FloraGrowth.Advance(.75, 1801, false, cloud, defaults) == 1,
            "three farm cycles, twelve wild cycles, maturation capped");
        Check(FloraGrowth.Rate(GrowthStage.Seedling, true, cloud, defaults) == 0 &&
            FloraGrowth.Rate(GrowthStage.Leafing, true, cloud, defaults) == .25f &&
            FloraGrowth.Rate(GrowthStage.Budding, false, cloud, defaults) == .125f &&
            FloraGrowth.Rate(GrowthStage.Mature, false, cloud, defaults) * defaults.CloudOxygen == 10 &&
            FloraGrowth.Rate(GrowthStage.Mature, false, defaults.DawnCultivation, defaults) == 1,
            "stage and wild rates compose without reducing starter output");
        Check(!SeedPackages.Eligible(defaults, Species.CloudBloom, 5, 0) &&
            SeedPackages.Eligible(defaults, Species.CloudBloom, 6, 9) &&
            !SeedPackages.Eligible(defaults, Species.CloudBloom, 6, 10) &&
            !SeedPackages.Eligible(defaults, Species.MoonTwin, 6, 0) &&
            SeedPackages.Eligible(defaults, Species.SunTwin, 6, 0), "cycle, admission roll and one paired package");
        var partial = JsonConvert.DeserializeObject<Settings>(
            "{'LeafStart':90,'BudStart':80,'WildSpeed':0,'CloudWater':0,'CloudDirt':-1," +
            "'CloudCultivation':{'Cycles':0,'Seeds':0,'PackageChance':100},'GermCultivation':null}");
        partial.Validate();
        Check(partial.BudStart > partial.LeafStart && partial.WildSpeed == 25 &&
            partial.CloudWater == 0 && partial.CloudDirt == 4 && partial.CloudCultivation.Seeds == 1 &&
            partial.CloudCultivation.WildPercent == 25 && partial.GermCultivation.Cycles == 1 &&
            FloraGrowth.Advance(0, .2f, false, partial.CloudCultivation, partial) == 1 &&
            SeedPackages.Eligible(partial, Species.CloudBloom, 6, 99),
            "partial and invalid cultivation settings, instant growth, guaranteed pool entry");
        partial.SeedPackages = false;
        Check(!SeedPackages.Eligible(partial, Species.CloudBloom, 6, 0), "package opt-out overrides admission");
        var beds = new[] { Species.DawnBloom, Species.OxygenPod, Species.RescueBloom,
            Species.WaterLily, Species.OxygenGrass, Species.SaltAlgae, Species.GermMoss };
        Check(Enum.GetValues(typeof(Species)).Cast<Species>().Where(EcoGreenhouse.CanPlant).SequenceEqual(beds),
            "only the seven greenhouse plants are offered");
        var liquids = new[] { SimHashes.Water, SimHashes.DirtyWater, SimHashes.SaltWater,
            SimHashes.Brine, SimHashes.CrudeOil };
        // 野外滤盐藻能处理浓盐水，温室水槽则只接收盐水。
        Check(liquids.Where(id => EcoGreenhouse.Accepts(Species.WaterLily, id)).SequenceEqual(new[] { SimHashes.DirtyWater })
            && liquids.Where(id => EcoGreenhouse.Accepts(Species.OxygenGrass, id)).SequenceEqual(new[] { SimHashes.Water, SimHashes.SaltWater })
            && liquids.Where(id => EcoGreenhouse.Accepts(Species.SaltAlgae, id)).SequenceEqual(new[] { SimHashes.SaltWater })
            && liquids.Where(id => EcoGreenhouse.Accepts(Species.GermMoss, id)).SequenceEqual(liquids.Take(3))
            && beds.Take(3).All(kind => !liquids.Any(id => EcoGreenhouse.Accepts(kind, id))),
            "basin whitelist is narrower than the wild habitat");
        Check(DawnBloom.Evaluate(true, 0, 0, 0) == BloomState.LowPressure &&
            DawnBloom.Evaluate(true, 1f, 0, .024f) == BloomState.LowPressure &&
            DawnBloom.Evaluate(true, .025f, .025f, .025f) == BloomState.Producing,
            "local minimum pressure without a carbon requirement");
        Check(DawnBloom.Evaluate(true, 1.8f, 0, 1.8f) == BloomState.Producing &&
            DawnBloom.Evaluate(true, 1.801f, 1.801f, 1.801f) == BloomState.HighPressure,
            "pressure boundary");
        Check(DawnBloom.Evaluate(false, .101f, .101f, .101f) == BloomState.Breathing &&
            DawnBloom.Evaluate(false, .1f, .1f, .1f) == BloomState.LowOxygen &&
            DawnBloom.Evaluate(false, 1f, 0, 1f) == BloomState.LowOxygen,
            "dark respiration checks the local oxygen mass, not total gas");
        var custom = JsonConvert.DeserializeObject<Settings>(
            "{'SpawnAtStart':false,'LightThreshold':500,'OxygenProduced':20,'OxygenConsumed':2}");
        custom.Validate();
        Check(!custom.SpawnAtStart && custom.LightThreshold == 500 &&
            custom.OxygenProduced == 20 && custom.OxygenConsumed == 2, "custom options");
        custom.OxygenConsumed = 0;
        custom.OxygenProduced = -10;
        custom.LightThreshold = int.MaxValue;
        custom.Validate();
        Check(!custom.SpawnAtStart && custom.LightThreshold == 1000 &&
            custom.OxygenProduced == 60 && custom.OxygenConsumed == 15, "invalid rates cannot invert gas flow");

        var legacy = JsonConvert.DeserializeObject<Settings>(
            "{'MossRate':10,'SunRate':50,'GrassRate':25,'GermRate':10,'NearbyRate':4,'RescueUses':7}");
        legacy.Validate();
        Check(legacy.SunRate == 50 && legacy.MossRate == 10 && legacy.GrassRate == 25 && legacy.NearbyRate == 4 &&
            legacy.GermRate == 10 && legacy.RescueUses == 7 && legacy.MossLimit == 8 && legacy.StarterLight == 1000,
            "pre-update options survive, omitted settings use new defaults");
        var ranges = JsonConvert.DeserializeObject<Settings>(
            "{'OxygenPodTemperature':null,'WaterLilyTemperature':{'Minimum':29,'Maximum':16}," +
            "'SunTwinTemperature':{'Minimum':-2},'RescueThreshold':500,'RescueRecovery':400," +
            "'MossLimit':0,'MossSpreadBelow':900,'NearbyRate':0.25,'SaltPercent':120}");
        ranges.Validate();
        Check(ranges.OxygenPodTemperature.Minimum == 0 && ranges.WaterLilyTemperature.Minimum == 5 &&
            ranges.SunTwinTemperature.Minimum == -2 && ranges.SunTwinTemperature.Maximum == 40 &&
            ranges.RescueRecovery > ranges.RescueThreshold && ranges.MossLimit == 8 &&
            ranges.MossSpreadBelow <= ranges.MossRestAbove && ranges.NearbyRate == .25f && ranges.SaltPercent == 7,
            "invalid ranges isolated, partial temperature settings and decimal rates retained");
        foreach (Species kind in Enum.GetValues(typeof(Species)))
        {
            var t = defaults.Climate(kind);
            Check(t.Valid && t.Active(t.Minimum) && t.Active(t.Maximum) && !t.Active(t.Maximum + .01f) &&
                t.Survives(t.Freeze) && t.Survives(t.Overheat) && !t.Survives(t.Freeze - .1f) &&
                !t.Survives(t.Overheat + .1f), kind + " inclusive dormancy and lethal limits");
        }
        Check(defaults.SunRate == 25 && defaults.LowCarbonPercent == 50 && defaults.UnpairedPercent == 20 &&
            defaults.MossRate == 5 && defaults.MossRestAbove == 800 && defaults.GrassRate == 10 &&
            defaults.GermRate == 2 && defaults.NearbyRate == .5f, "auxiliary default outputs");
        Check(!defaults.UseClock && defaults.SpawnPod && defaults.SpawnRescue && defaults.PodCapacity == 15
            && defaults.LilyChance == 30 && defaults.MossChance == 20, "v1 defaults and new-game switches");
        Check(ColonyPlant.PodMode(true, .5f, 0, 1f) == PodAction.Idle &&
            ColonyPlant.PodMode(true, .51f, 0, 1f) == PodAction.Store &&
            ColonyPlant.PodMode(true, .6f, 15, 1f) == PodAction.Idle, "daytime storage threshold and capacity");
        Check(ColonyPlant.PodMode(true, .29f, 1, 1f) == PodAction.Release &&
            ColonyPlant.PodMode(true, .3f, 1, 1f) == PodAction.Idle &&
            ColonyPlant.PodMode(false, .8f, 1, 1f) == PodAction.Idle &&
            ColonyPlant.PodMode(false, .79f, 1, 1.8f) == PodAction.Release &&
            ColonyPlant.PodMode(false, 0, 1, 1.801f) == PodAction.Idle &&
            ColonyPlant.PodMode(false, .2f, 0, 1f) == PodAction.Idle, "reserve release never generates oxygen");
        Check(!ColonyPlant.EndRescue(.299f, 59, 11) && ColonyPlant.EndRescue(.3f, 8, 1)
            && ColonyPlant.EndRescue(.02f, 60, 8) && ColonyPlant.EndRescue(0, 48, 12), "three rescue stop conditions");
        Check(ColonyPlant.WaterConditions(Species.WaterLily, SimHashes.DirtyWater, 100, 5, true, 0) == WaterMode.Working &&
            ColonyPlant.WaterConditions(Species.WaterLily, SimHashes.DirtyWater, 99, 40, true, 0) == WaterMode.Shallow &&
            ColonyPlant.WaterConditions(Species.WaterLily, SimHashes.DirtyWater, 100, 25, false, 0) == WaterMode.Submerged &&
            ColonyPlant.WaterConditions(Species.WaterLily, SimHashes.Water, 100, 25, true, 0) == WaterMode.WrongLiquid,
            "filter lily needs a surface and enough polluted water");
        Check(ColonyPlant.WaterConditions(Species.WaterLily, SimHashes.DirtyWater, 100, -5, true, 0) == WaterMode.ColdOrHot &&
            ColonyPlant.WaterConditions(Species.WaterLily, SimHashes.DirtyWater, 100, 61, true, 0) == WaterMode.Wither &&
            ColonyPlant.WaterConditions(Species.SaltAlgae, SimHashes.Brine, 50, -2, false, 0) == WaterMode.Working &&
            ColonyPlant.WaterConditions(Species.SaltAlgae, SimHashes.SaltWater, 50, 70, false, 0) == WaterMode.ColdOrHot &&
            ColonyPlant.WaterConditions(Species.SaltAlgae, SimHashes.SaltWater, 50, -11, false, 0) == WaterMode.Wither,
            "dormancy and lethal temperatures differ");
        Check(ColonyPlant.WaterConditions(Species.OxygenGrass, SimHashes.DirtyWater, 50, 5, true, 1199) == WaterMode.WrongLiquid &&
            ColonyPlant.WaterConditions(Species.OxygenGrass, SimHashes.DirtyWater, 50, 5, true, 1200) == WaterMode.Wither &&
            ColonyPlant.WaterConditions(Species.OxygenGrass, SimHashes.SaltWater, 50, 35, true, 0) == WaterMode.Working &&
            ColonyPlant.WaterConditions(Species.GermMoss, SimHashes.Brine, 100, 25, false, 0) == WaterMode.WrongLiquid &&
            ColonyPlant.WaterConditions(Species.GermMoss, SimHashes.Oxygen, 1, 25, false, 600) == WaterMode.Wither,
            "pollution and dehydration timers, brine dormancy");
        Check(Math.Abs(ColonyPlant.FreshMass(SimHashes.DirtyWater, .05f) - .045f) < 1e-6 &&
            Math.Abs(ColonyPlant.FreshMass(SimHashes.SaltWater, .03f) - .0279f) < 1e-6 &&
            Math.Abs(ColonyPlant.FreshMass(SimHashes.Brine, .015f) - .0105f) < 1e-6 &&
            Math.Abs(ColonyPlant.FreshMass(SimHashes.Brine, .003f) - .0021f) < 1e-6, "actual liquid yield including partial intake");
        Check(ColonyPlant.FreshMass(SimHashes.Water, .01f) == .01f &&
            Math.Abs(ColonyPlant.FreshMass(SimHashes.SaltWater, .01f) - .0093f) < 1e-6 &&
            ColonyPlant.FreshMass(SimHashes.Oxygen, .01f) == 0, "grass converts only the water fraction");
        var random = new Random(4);
        Check(!FloraSpawn.Roll(0, random) && FloraSpawn.Roll(100, random), "probability endpoints");
        var english = I18n.Read("en");
        foreach (var type in new[] { typeof(Settings), typeof(Cultivation), typeof(TemperatureRange) })
            foreach (var property in type.GetProperties())
            {
                var option = property.GetCustomAttributesData().FirstOrDefault(a => a.AttributeType.Name == "OptionAttribute");
                if (option == null) continue;
                foreach (var value in option.ConstructorArguments.Select(a => a.Value as string))
                    if (value != null && value.StartsWith(Settings.Prefix) &&
                        !english.Keys.Any(k => Settings.Prefix + k.ToUpperInvariant() == value))
                        throw new Exception("Missing option translation " + value);
            }
        foreach (var code in new[] { "en", "zh", "zh-Hant", "ko", "ru" })
        {
            I18n.Select(code);
            var catalog = I18n.Read(code);
            foreach (Species kind in Enum.GetValues(typeof(Species)))
            {
                var description = DawnBloomConfig.Description(kind) + DawnBloomConfig.Care(kind);
                if (description.Contains("{")) throw new Exception(code + " unfilled placeholder for " + kind);
            }
            Check(catalog.Count == english.Count && english.Keys.All(key => catalog.ContainsKey(key)
                && !string.IsNullOrWhiteSpace(I18n.T(key, 1, 2, 3, 4, 5, 6))
                && Placeholders(english[key]).SequenceEqual(Placeholders(catalog[key]))), code + " translations and placeholders");
        }
        I18n.Select("zh", new[] { "\"Language: zh_TW\\n\"" });
        Check(I18n.Language == "zh-Hant", "traditional Chinese locale from PO header");
        I18n.Select("fr");
        Check(I18n.T("Name") == english["Name"], "English fallback");
    }
}
