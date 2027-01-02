using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using PeterHan.PLib;
using PeterHan.PLib.Options;
using static OniKit.I18n;

namespace OniKit
{
    internal static class KitTests
    {
        private static void Check(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException(message);
        }

        private static void Languages()
        {
            var en = Read("en");
            foreach (var lang in new[] { "en", "zh", "zh-Hant", "ko", "ru" })
            {
                var table = Read(lang);
                Check(table.Count == en.Count, lang);
                foreach (var entry in en)
                {
                    var value = table[entry.Key];
                    Check(!string.IsNullOrWhiteSpace(value), lang + " " + entry.Key);
                    var tokens = new Regex(@"\{[0-9]+\}");
                    Check(tokens.Matches(value).Cast<Match>().Select(m => m.Value).OrderBy(x => x)
                        .SequenceEqual(tokens.Matches(entry.Value).Cast<Match>().Select(m => m.Value).OrderBy(x => x)), entry.Key);
                    if (entry.Key == "AirState") string.Format(value, 1, table["AirCooling"]);
                    else string.Format(value, 42);
                }
                foreach (var type in new[] { typeof(Tool), typeof(Kind), typeof(Module), typeof(UnlockMode),
                    typeof(AirMode), typeof(PortMode), typeof(FanSpeed) })
                    foreach (var key in Enum.GetNames(type)) Check(table.ContainsKey(key), lang + " " + key);
                foreach (var design in Design.All) Check(table.ContainsKey(design.Hint), lang + " " + design.Hint);
                foreach (var key in new[] { "DirtTile", "DirtTileDesc", "DirtTileEffect", "ShowAllIceRecipes",
                    "NoCrowding", "NoCrowdingHint",
                    "AutoEject", "AutoEjectHint", "PurifierBoost", "WaterTooCold", "WaterTooHot", "WaterTemperatureHint", "WaterNoPower",
                    "WaterThrough", "AirOverheated", "HydroWaiting", "AlgaeSeed", "AlgaeCarbon", "AlgaePressure",
                    "AlgaeGrowing" })
                    Check(table.ContainsKey(key), lang + " " + key);
                Check(!table["WaterPurifierHint"].Contains("∶"), lang + " unsupported ratio glyph");
                foreach (var tool in CapsuleArt.Tools)
                    Check(table.ContainsKey(new Selection { Tool = tool, Capsule = true }.Title), lang + " pod " + tool);
            }
            Select("zh_klei");
            Check(T("Kit") == "基地工具箱", "zh");
            Select("zh", new[] { "msgid \"\"", "\"Language: zh_TW\\n\"" });
            Check(Language == "zh-Hant", "PO locale");
            Select("zh-Hans-HK");
            Check(Language == "zh", "script priority");
            Select("zh-MO");
            Check(Language == "zh-Hant", "Macau");
            Select("ko_klei");
            Check(Language == "ko", "Korean");
            Select("ru_RU");
            Check(Language == "ru", "Russian");
            Select("de-DE");
            Check(Language == "en", "fallback");
            Select(null);
            Check(Language == "en", "clear");
            Console.WriteLine("5 languages, " + en.Count + " keys, placeholders and game locale changes passed");
        }

        // 直接检查打包后供游戏读取的符号。单看文件数量无法发现所有状态误用同一帧。
        private static void Animation(Design d, string path)
        {
            var frames = new Dictionary<string, List<uint>>();
            using (var reader = new BinaryReader(File.OpenRead(path + "_anim.bytes")))
            {
                reader.BaseStream.Position = 16;
                int count = reader.ReadInt32();
                for (int i = 0; i < count; i++)
                {
                    var state = new string(reader.ReadChars(reader.ReadInt32()));
                    var layers = new List<uint>();
                    frames.Add(state, layers);
                    reader.BaseStream.Position += 8;
                    int length = reader.ReadInt32();
                    for (int j = 0; j < length; j++)
                    {
                        reader.BaseStream.Position += 4;
                        float centerY = reader.ReadSingle();
                        float width = reader.ReadSingle();
                        float height = reader.ReadSingle();
                        if (d.Kind == Kind.PressureVent && state == "working")
                            Check(width > 200 && height > 200 && centerY == -100,
                                "vent airflow must extend beyond the grille without shifting the building");
                        if (d.Kind == Kind.PressureVent && (state == "off" || state == "place"))
                            Check(width == 200 && height == 200, "no airflow on idle vent or blueprint");
                        int n = reader.ReadInt32();
                        for (int k = 0; k < n; k++)
                        {
                            layers.Add(reader.ReadUInt32());
                            reader.BaseStream.Position += 56;
                        }
                    }
                }
            }
            Check(frames["ui"].Count == 1, "missing menu icon " + d.Id);
            Check(!frames["ui"].Intersect(frames["place"]).Any(), "preview reused menu icon " + d.Id);
            if (d.Group == Module.Resources)
            {
                Check(!frames["off"].SequenceEqual(frames["on"]), "inactive appearance " + d.Id);
                Check(frames["working"].Distinct().Count() >= 5, "work frames " + d.Id);
            }
            if (d.Kind == Kind.HydroBattery)
            {
                Check(frames["meter"].Distinct().Count() == 11 && frames["water"].Distinct().Count() == 11 &&
                    !frames["meter"].Intersect(frames["water"]).Any(), "independent charge and water meters");
                Check(frames["logicmeter"].Distinct().Count() == 2, "generator signal light");
            }
            if (d.GasPort)
                Check(frames["working_loop"].SequenceEqual(frames["working"]) && frames.ContainsKey("closed"),
                    "native gas controller animations " + d.Id);
            if (d.GasConverter)
                Check(frames["working"].Distinct().Count() >= 5 && frames["high"].Distinct().Count() >= 5 &&
                    !frames["working"].SequenceEqual(frames["high"]), "automatic boost animations " + d.Id);
            if (d.Kind == Kind.AirPurifier)
                Check(frames["medium"].Distinct().Count() >= 5 && frames["high"].Distinct().Count() >= 5 &&
                    !frames["working"].SequenceEqual(frames["medium"]) && !frames["medium"].SequenceEqual(frames["high"]),
                    "distinct fan speed animations");
            if (d.Kind == Kind.AlgaeGreenhouse)
                Check(frames["working"].Except(frames["on"]).Count() == 12 &&
                    frames["on"].Except(frames["off"]).Count() == 1, "bubbles only when cultivating, light when powered");
            if (d.SplitUnit)
                Check(frames["heating"].Distinct().Count() >= 5 && !frames["heating"].SequenceEqual(frames["working"]),
                    "distinct heating and cooling animations " + d.Id);
            if (d.Kind == Kind.Wall)
            {
                Check(frames["mosaic"].Distinct().Count() == 9, "individual wall cells");
                Check(Enumerable.Range(1, Artwork.PatternCount).Select(i => frames["style" + i].Single())
                    .Distinct().Count() == Artwork.PatternCount, "wall preview patterns");
            }
        }

        private static void Options(string folder)
        {
            string legacy = Path.Combine(folder, "legacy.json");
            string settings = Path.Combine(folder, "OniKit", "modules.json");
            var attr = (ConfigFileAttribute)Attribute.GetCustomAttribute(typeof(Modules), typeof(ConfigFileAttribute));
            Check(attr.UseSharedConfigLocation && attr.ConfigFileName == "modules.json", "PLib shared configuration");
            var resources = typeof(Modules).GetProperty(nameof(Modules.Resources));
            var option = (DynamicOptionAttribute)Attribute.GetCustomAttribute(resources, typeof(DynamicOptionAttribute));
            Check(option.Handler == typeof(ResourceOptions) && typeof(IOptions).IsAssignableFrom(typeof(Modules)),
                "resource controls and save notification must be registered with PLib");

            Modules.Load(settings, legacy);
            Check(Enum.GetValues(typeof(Module)).Cast<Module>().All(Modules.Current.Enabled),
                "all modules default to enabled");
            Check(!Modules.Current.NoCrowding, "crowding rules remain unchanged by default");
            Check(!File.Exists(settings), "opening options should not write a blank configuration");
            const string old = "{\"Resources\":false,\"ResearchLevel\":2,\"StockKg\":250,\"StockUnits\":7}";
            File.WriteAllText(legacy, old);
            Modules.Load(settings, legacy);
            Check(!Modules.Current.Resources && Modules.Current.Capture && Modules.Current.Work && Modules.Current.Art,
                "preserve previous choices and default missing fields to on");
            Check(Modules.Current.ResearchLevel == UnlockMode.Advanced && Modules.Current.StockKg == 250 &&
                Modules.Current.StockUnits == 7 && File.ReadAllText(legacy) == old, "import 0.3.0 without editing legacy file");

            var draft = JsonConvert.DeserializeObject<Modules>(File.ReadAllText(settings));
            draft.Capture = draft.Work = draft.Art = draft.Capsules = false;
            draft.ResearchLevel = UnlockMode.Basic;
            draft.StockKg = Modules.MaxKg;
            Check(!draft.ShowAllIceRecipes, "older settings hide undiscovered ice recipes");
            Check(!draft.NoCrowding, "older settings preserve vanilla critter density");
            draft.NoCrowding = true;
            draft.ShowAllIceRecipes = true;
            draft.StockUnits = 1;
            Check(!draft.AnyEnabled && Modules.Current.AnyEnabled && !Modules.Current.NoCrowding &&
                File.ReadAllText(settings) == old,
                "cancel must leave active modules and saved stock untouched");
            File.WriteAllText(settings, JsonConvert.SerializeObject(draft));
            Modules.Load(settings, legacy);
            Check(!Modules.Current.AnyEnabled && Modules.Current.ResearchLevel == UnlockMode.Basic &&
                Modules.Current.StockKg == Modules.MaxKg && Modules.Current.StockUnits == 1 && Modules.Current.ShowAllIceRecipes,
                "newer PLib settings must win over the legacy file");
            Check(Modules.Current.NoCrowding && !Modules.Current.Resources,
                "critter crowding is independent of resource buildings");
            var disabled = JsonConvert.DeserializeObject<Modules>(
                "{\"Capture\":false,\"Work\":false,\"Resources\":false,\"Art\":false}");
            Check(!disabled.AnyEnabled, "upgrades must not reopen a disabled toolbox");
            disabled.Capsules = true;
            Check(disabled.AnyEnabled && disabled.Enabled(Module.Capsules), "standalone capsules");
            File.WriteAllText(settings, "{\"Work\":false}");
            Modules.Load(settings, legacy);
            Check(!Modules.Current.Work && Modules.Current.Resources && Modules.Current.StockKg == 1000 &&
                Modules.Current.StockUnits == 10, "legacy settings use stock defaults");
            File.WriteAllText(settings, "{\"ResearchLevel\":9,\"StockKg\":-1,\"StockUnits\":101}");
            Modules.Load(settings, legacy);
            Check(Modules.Current.ResearchLevel == UnlockMode.NoResearch && Modules.Current.StockKg == 1000 &&
                Modules.Current.StockUnits == 10, "invalid research and stock limits");
            Console.WriteLine("PLib options, legacy migration, module drafts, stock limits and research settings passed");
        }

        private static void Disposal()
        {
            foreach (Tool tool in Enum.GetValues(typeof(Tool)))
            {
                var s = new Selection { Tool = tool, Target = 27 };
                Check(!s.Removes && s.Destination == 27, "never discard by default " + tool);
                s.Output = Delivery.Eliminate;
                bool fluid = tool == Tool.Liquid || tool == Tool.Gas;
                Check(s.Removes == fluid && (!fluid || s.Destination < 0), "only selected fluids " + tool);
            }
            foreach (var tool in CapsuleArt.Tools)
            {
                var s = new Selection { Tool = tool, Capsule = true, Start = 12 };
                Check(s.Place && !s.NeedsPoint && s.Protect && !s.Creative, "safe placement " + tool);
                Check(!s.Removes, "every new capsule is non-destructive by default " + tool);
                Check(new Modules().Allows(tool), "listed capsule is enabled " + tool);
            }
            var hole = new Selection { Tool = Tool.Sweep, Capsule = true, Start = 12 };
            Check(hole.HandlesItems && hole.UsesFilter && hole.Destination == 12, "gather at center");
            hole.Target = 65;
            Check(!hole.Removes && hole.Destination == 65, "transfer to chosen cell");
            hole.Output = Delivery.Eliminate;
            Check(hole.Removes && hole.Destination < 0, "destruction must not reuse a transfer destination");
            var gas = new Selection { Capsule = true, Tool = Tool.Gas, Start = 14, MassLimit = 50 };
            gas.Output = Delivery.Gather;
            Check(!gas.Removes && gas.Destination == 14, "gather keeps the gas");
            gas.Output = Delivery.Point;
            gas.Target = 25;
            Check(gas.Destination == 25 && gas.Portion(65, 20) == 30 && gas.Portion(6, 50) == 0, "cap across cells");
            gas.Output = Delivery.Eliminate;
            Check(gas.Removes && gas.Destination == -1, "purge ignores old target");
            gas.Output = Delivery.Routes;
            Check(!gas.Removes && gas.Destination == -1, "routes ignore old target");
            var vacuum = new Selection { Tool = Tool.Vacuum, Capsule = true, PurgeDirty = true };
            Check(vacuum.Destructive && !vacuum.Purges(SimHashes.Water) && vacuum.Purges(SimHashes.DirtyWater),
                "purge only polluted water");
            var opts = JsonConvert.DeserializeObject<Modules>("{\"PodVacuum\":false,\"PodMine\":true}");
            Check(!opts.Allows(Tool.Vacuum) && opts.Allows(Tool.Mine) && opts.Allows(Tool.Sphere), "independent pods");
            opts.Capsules = false;
            Check(!opts.Allows(Tool.Mine), "master switch");
            var sphere = new Selection { Tool = Tool.Sphere, Radius = 5 };
            Check(sphere.InCircle(3, 4) && !sphere.InCircle(4, 4), "round capture");
            Console.WriteLine("Bottle defaults, disposal scope, capsule placement and black hole modes passed");
        }

        private static void GasModes()
        {
            Check(GasPort.Next(PortMode.PortNormal, false) == PortMode.PortBoost &&
                GasPort.Next(PortMode.PortBoost, false) == PortMode.PortAuto &&
                GasPort.Next(PortMode.PortAuto, false) == PortMode.PortNormal, "vent cycle");
            Check(GasPort.Next(PortMode.PortNormal, true) == PortMode.PortBoost &&
                GasPort.Next(PortMode.PortBoost, true) == PortMode.PortNormal, "no auto on intake");
            Check(!GasPort.Boost(PortMode.PortAuto, 19.999f, true) &&
                GasPort.Boost(PortMode.PortAuto, 20f, true) &&
                !GasPort.Boost(PortMode.PortAuto, 100f, false), "automatic boost needs 20 kg and power");
            Check(!GasPort.Boost(PortMode.PortNormal, 100f, true) &&
                GasPort.Boost(PortMode.PortBoost, 0f, true), "manual settings ignore pressure");
            Check(GasPort.Room(20f, false) == 0 && GasPort.Room(25.7f, false) == 0 &&
                GasPort.Room(25f, true) == 75f && GasPort.Room(100f, true) == 0,
                "exhaust respects each receiving cell's pressure limit");
            float reserved = GasPort.Room(19.98f, false);
            Check(Math.Abs(reserved - .02f) < .00001f && GasPort.Room(19.98f, false, reserved) == 0 &&
                Math.Abs(GasPort.Room(19.98f, true, reserved) - 80f) < .00001f,
                "overlapping vents share only the remaining space for the current simulation step");
            Console.WriteLine("Gas port mode cycles and automatic pressure and power limits passed");
        }

        private static void Purifier()
        {
            var design = Design.For(Kind.AirPurifier);
            Check((int)Kind.FloorUnit == 36 && design.Id == "OniKitAirPurifier" && design.Category == "HVAC" &&
                design.Width == 1 && design.Height == 2 && design.Placement == BuildLocationRule.OnFloor &&
                !design.HasControls && !design.GasPort && !design.SplitUnit, "standalone purifier, preserve save ids");
            Check(AirPurifier.Next(FanSpeed.FanLow) == FanSpeed.FanMedium &&
                AirPurifier.Next(FanSpeed.FanMedium) == FanSpeed.FanHigh &&
                AirPurifier.Next(FanSpeed.FanHigh) == FanSpeed.FanLow, "fan speed cycle");
            Check(AirPurifier.GermsToRemove(FanSpeed.FanLow, 100) == 10 &&
                AirPurifier.GermsToRemove(FanSpeed.FanMedium, 100) == 25 &&
                AirPurifier.GermsToRemove(FanSpeed.FanHigh, int.MaxValue) == 1073741824 &&
                AirPurifier.GermsToRemove(FanSpeed.FanLow, 1) == 1 &&
                AirPurifier.GermsToRemove(FanSpeed.FanHigh, 0) == 0, "airborne germ reduction");
            Check(!design.GasConverter && design.InputGas == SimHashes.ContaminatedOxygen &&
                design.Product == SimHashes.Oxygen && AirPurifier.Watts(FanSpeed.FanLow, false) == 30,
                "original purifier still needs power");
            Check(AirPurifier.Rate(FanSpeed.FanLow) == .25f && AirPurifier.Watts(FanSpeed.FanLow, true) == 0 &&
                AirPurifier.Rate(FanSpeed.FanHigh) == 1 && AirPurifier.Watts(FanSpeed.FanHigh, true) == 120,
                "passive and powered treatment");
            var conversions = new[]
            {
                (Kind.CarbonPurifier, SimHashes.CarbonDioxide, SimHashes.Carbon),
                (Kind.ChlorinePurifier, SimHashes.ChlorineGas, SimHashes.BleachStone),
                (Kind.OxygenPurifier, SimHashes.Oxygen, SimHashes.OxyRock),
                (Kind.NaturalGasPurifier, SimHashes.Methane, SimHashes.Fertilizer),
                (Kind.HydrogenPurifier, SimHashes.Hydrogen, SimHashes.Water)
            };
            foreach (var conversion in conversions)
            {
                var (kind, gas, product) = conversion;
                var d = Design.For(kind);
                Check(d.GasConverter && !d.HasControls && d.InputGas == gas && d.Product == product &&
                    d.Category == "HVAC" && d.Width == 1 && d.Height == 2, "gas conversion " + d.Id);
                Check(ResearchGate.Requirement(d, 1) == "ImprovedGasPiping" &&
                    ResearchGate.Requirement(d, 2) == "DirectedAirStreams", "gas research " + d.Id);
            }
            Console.WriteLine("Air purifier fan speeds, disinfection and five automatic gas conversions passed");
        }

        private static void Greenhouse()
        {
            var design = Design.For(Kind.AlgaeGreenhouse);
            Check((int)Kind.WaterPurifier == 38 && design.Id == "OniKitAlgaeGreenhouse" && design.Category == "Oxygen" &&
                design.Width == 3 && design.Height == 4 && design.Placement == BuildLocationRule.OnFloor &&
                !design.HasControls, "greenhouse in native oxygen menu");
            Check(ResearchGate.Requirement(design, 0) == null && ResearchGate.Requirement(design, 1) == "FarmingTech" &&
                ResearchGate.Requirement(design, 2) == "ImprovedOxygen", "greenhouse research");
            float input = AlgaeGreenhouse.AlgaeIn + AlgaeGreenhouse.WaterIn + AlgaeGreenhouse.CarbonIn;
            float output = AlgaeGreenhouse.AlgaeOut + AlgaeGreenhouse.OxygenOut + AlgaeGreenhouse.WasteOut;
            Check(Math.Abs(input - output) < .000001f && Math.Abs(input - .45f) < .000001f &&
                Math.Abs(AlgaeGreenhouse.AlgaeOut - AlgaeGreenhouse.AlgaeIn - .02f) < .000001f,
                "conserve mass including polluted water and net algae");
            Check(AlgaeGreenhouse.GrowthState(.18f, .12f, .15f, 9.8f, 1.75f) == "AlgaeGrowing" &&
                AlgaeGreenhouse.GrowthState(.179f, .12f, .15f, 0, 0) == "AlgaeSeed" &&
                AlgaeGreenhouse.GrowthState(.18f, .119f, .15f, 0, 0) == "WaterWaiting" &&
                AlgaeGreenhouse.GrowthState(.18f, .12f, .149f, 0, 0) == "AlgaeCarbon", "one second input thresholds");
            Check(!AlgaeGreenhouse.WasteFull(9.8f) && AlgaeGreenhouse.WasteFull(9.95f),
                "bottle partial waste after disconnect if another batch cannot fit");
            Check(AlgaeGreenhouse.GrowthState(1, 1, 1, 9.81f, 0) == "WasteBlocked" &&
                AlgaeGreenhouse.GrowthState(1, 1, 1, 0, 1.76f) == "AlgaePressure", "reserve space for both outputs");
        }

        private static void IceMaker()
        {
            Check(IceRecipes.Target(253.15f, 265.65f) == 253.15f &&
                IceRecipes.Target(253.15f, 190.65f) == 180.65f, "keep the normal target or cool 10 K below freezing");
            var salt = IceRecipes.Split(10, 101, .77f);
            Check(Math.Abs(salt.mainMass - 2.3f) < .00001f && Math.Abs(salt.extraMass - 7.7f) < .00001f &&
                salt.mainGerms == 24 && salt.extraGerms == 77, "brine and ice retain all mass and germs");
            var milk = IceRecipes.Split(10, 101, 0);
            Check(milk.mainMass == 10 && milk.mainGerms == 101 && milk.extraMass == 0 && milk.extraGerms == 0,
                "single-product ice keeps the full batch");
            Console.WriteLine("Ice maker temperature limits, split yields and germ conservation passed");
        }

        private static void WaterPurifier()
        {
            var design = Design.For(Kind.WaterPurifier);
            Check((int)Kind.AirPurifier == 37 && design.Id == "OniKitWaterPurifier" && design.Category == "Plumbing" &&
                design.Width == 2 && design.Height == 2 && design.Placement == BuildLocationRule.OnFloor &&
                !design.HasControls && !design.Source && !design.Sink, "inline purifier and previous save ids");
            Check(ResearchGate.Requirement(design, 1) == "LiquidPiping" &&
                ResearchGate.Requirement(design, 2) == "LiquidFiltering" &&
                ResearchGate.Requirement(Design.For(Kind.LiquidSource), 2) == "AdvancedFiltration",
                "only the purifier follows desalinator research");
            var polluted = new Element { id = SimHashes.DirtyWater };
            var salty = new Element { id = SimHashes.SaltWater, highTempTransitionOreID = SimHashes.Salt,
                highTempTransitionOreMassConversion = 0.07f };
            var brine = new Element { id = SimHashes.Brine, highTempTransitionOreID = SimHashes.Salt,
                highTempTransitionOreMassConversion = 0.30f };

            foreach (var id in new[] { SimHashes.CrudeOil, SimHashes.SugarWater, SimHashes.Steam })
                Check(DualWaterPurifier.WasteFraction(new Element { id = id }, brine, polluted, out _) < 0,
                    $"reject {id}");
            var water = new Element { id = SimHashes.Water, lowTemp = 272.5f, highTemp = 372.5f };
            Check(DualWaterPurifier.WasteFraction(water, brine, polluted, out var drain) == 0 && drain == null,
                "clean water needs no waste outlet capacity");
            CheckSplit(0, 10, 1, 10, 0, 10, 0);
            CheckSplit(0, 10, 1, .3f, 0, .3f, 0);
            Check(DualWaterPurifier.Watts(SimHashes.Water, 0) == 0 &&
                DualWaterPurifier.Watts(SimHashes.Water, 1) == 60 &&
                DualWaterPurifier.Watts(SimHashes.DirtyWater, 0) == 120 &&
                DualWaterPurifier.Watts(SimHashes.SaltWater, 10) == 240 &&
                DualWaterPurifier.Watts(SimHashes.Brine, 5) == 0 &&
                DualWaterPurifier.Watts(SimHashes.MurkyBrine, 5) == 0, "power follows actual treatment");
            Check(DualWaterPurifier.TemperatureIssue(272.5f, water) == "WaterTooCold" &&
                DualWaterPurifier.TemperatureIssue(372.5f, water) == "WaterTooHot" &&
                DualWaterPurifier.TemperatureIssue(272.51f, water) == null &&
                DualWaterPurifier.TemperatureIssue(372.49f, water) == null, "phase boundaries are exclusive");
            double pollutedRatio = DualWaterPurifier.WasteFraction(polluted, brine, polluted, out var dirtyTail);
            Check(dirtyTail == polluted && pollutedRatio == 0.2, "polluted water keeps 80/20 split");
            CheckSplit(pollutedRatio, 10, 1, 10, 10, 8, 2);
            CheckSplit(pollutedRatio, 8, 1, 0.3f, 10, 0.3f, 0.075f);
            Check(DualWaterPurifier.Split(0.1f, 1, 10, 10, pollutedRatio, out _, out _) == 0.1f,
                "small packet cleared in one update");
            foreach (var id in new[] { SimHashes.Brine, SimHashes.MurkyBrine })
            {
                var raw = new Element { id = id };
                double ratio = DualWaterPurifier.WasteFraction(raw, brine, polluted, out var tail);
                Check(tail == raw && ratio == 1, $"bypass preserves {id}");
                CheckSplit(ratio, 10, 1, 0, 10, 0, 10);
                CheckSplit(ratio, 10, 1, 10, 0.05f, 0, 0.05f);
                CheckSplit(ratio, 10, 1, 10, 0, 0, 0);
            }

            double fraction = DualWaterPurifier.WasteFraction(salty, brine, polluted, out var concentrate);
            Check(concentrate == brine && Math.Abs(fraction - 7d / 30d) < 0.000001,
                "salt water outputs brine at configured salinity");
            CheckSplit(fraction, 10, 1, 10, 10, 23f / 3, 7f / 3);
            CheckSplit(fraction, 10, 0.2f, 10, 10, 23f / 15, 7f / 15);
            CheckSplit(fraction, 8, 1, 0.3f, 10, 0.3f, 0.3f * 7 / 23);
            CheckSplit(fraction, 8, 1, 0.3f, 0.05f, 0.05f * 23 / 7, 0.05f);
            CheckSplit(fraction, 10, 1, 0, 10, 0, 0);
            CheckSplit(fraction, 10, 1, 10, 0, 0, 0);
            salty.highTempTransitionOreMassConversion = 0.06f;
            Check(Math.Abs(DualWaterPurifier.WasteFraction(salty, brine, polluted, out _) - 0.2) < 0.000001,
                "modified salinity changes the brine yield");
            brine.highTempTransitionOreMassConversion = 0f;
            Check(DualWaterPurifier.WasteFraction(salty, brine, polluted, out _) < 0,
                "invalid brine definition stops conversion");
            Console.WriteLine("Water purifier power, phase limits, clean water, 80/20 polluted water, salinity and bypass passed");
        }

        private static void CheckSplit(double fraction, float input, float dt, float pureRoom, float wasteRoom,
            float expectedPure, float expectedWaste)
        {
            float processed = DualWaterPurifier.Split(input, dt, pureRoom, wasteRoom, fraction,
                out float pure, out float waste);
            Check(Math.Abs(pure - expectedPure) < 0.00001f && Math.Abs(waste - expectedWaste) < 0.00001f &&
                pure <= pureRoom && waste <= wasteRoom && processed <= input &&
                Math.Abs(processed - pure - waste) < 0.00001f,
                $"water split for {input} kg, {dt} s, capacity {pureRoom}/{wasteRoom} kg");
        }

        private static void Main(string[] args)
        {
            Languages();
            Options(args[0]);
            Disposal();
            GasModes();
            Purifier();
            WaterPurifier();
            Greenhouse();
            IceMaker();
            Check(Selection.SafeSize(64, 32) && !Selection.SafeSize(65, 32) &&
                !Selection.SafeSize(int.MaxValue, int.MaxValue) && !Selection.SafeSize(0, 1), "area limits");
            var area = new Selection { Tool = Tool.Vacuum };
            Check(area.Protect && !area.Creative && area.Target < 0 && area.Matches(SimHashes.Water), "safe defaults");
            area.Filter.Add(SimHashes.Hydrogen);
            Check(!area.Matches(SimHashes.Oxygen) && area.Matches(SimHashes.Hydrogen), "include");
            area.Exclude = true;
            Check(area.Matches(SimHashes.Oxygen) && !area.Matches(SimHashes.Hydrogen), "exclude");
            Check(Selection.ProtectLiquid(.1f, true, true, false) && Selection.ProtectLiquid(50, false, false, false)
                && Selection.ProtectLiquid(50, true, true, true) && !Selection.ProtectLiquid(50, true, true, false), "locks");
            foreach (Tool tool in Enum.GetValues(typeof(Tool)))
            {
                area.Tool = tool;
                Check(area.NeedsCreative == (tool == Tool.Habitat || tool == Tool.WaterLock ||
                    tool == Tool.Fill || tool == Tool.DirtFill), tool.ToString());
                Check(area.NeedsPoint == (tool == Tool.Sweep || tool == Tool.Move || tool == Tool.Release), tool.ToString());
            }
            Check(Design.All.Length == 46 && Design.All.Select(d => d.Id).Distinct().Count() == 46, "distinct ids");
            Check(Design.All.Select(d => d.Icon).Distinct().Count() == Design.All.Length, "unique building icons");
            foreach (var d in Design.All)
            {
                Check(Design.For(d.Kind) == d, d.Id);
                string name = "onikit_" + d.Kind.ToString().ToLowerInvariant();
                Check(d.Icon == name + "_kanim", "icon does not match " + d.Id);
                string path = Path.Combine("build", "OniKit", "anim", "assets", name, name);
                foreach (var suffix in new[] { ".png", "_anim.bytes", "_build.bytes" })
                    Check(File.Exists(path + suffix) && new FileInfo(path + suffix).Length > 0, path + suffix);
                Animation(d, path);
                Check(d.Icon == d.Animation, "preview does not match " + d.Id);
            }
            Check(Design.For(Kind.Seeds).Id == "OniKitSeeds" && (int)Kind.Mood == 23, "old save ids");
            Check(Design.All.Count(d => d.Group == Module.Resources) == 35, "resource count");
            var planter = Design.For(Kind.WildPlanter);
            Check(planter.Id == "OniKitWildPlanter" && planter.Category == "Farm" && planter.Relative == "PlanterBox" &&
                !planter.HasControls && planter.Placement == BuildLocationRule.OnFoundationRotatable &&
                planter.Hint == "WildPlanterHint", "rotatable wild planter with native seed selection");
            Check(ResearchGate.Requirement(planter, 1) == "FarmingTech" &&
                ResearchGate.Requirement(planter, 2) == "Agriculture", "wild planter research");
            var wall = Design.For(Kind.IndoorUnit);
            var floor = Design.For(Kind.FloorUnit);
            Check(wall.Id == "OniKitIndoorUnit" && wall.Indoor && wall.Placement == BuildLocationRule.Anywhere &&
                wall.Width == 2 && wall.Height == 1, "existing hanging unit");
            Check(floor.Indoor && floor.Placement == BuildLocationRule.OnFloor && floor.Width == 1 && floor.Height == 3 &&
                !Design.For(Kind.OutdoorUnit).Indoor, "floor and outdoor unit roles");
            Check(new[] { 0, 1, 2 }.All(level => ResearchGate.Requirement(wall, level) ==
                ResearchGate.Requirement(floor, level)), "indoor units unlock together");
            Check((int)Kind.HydroBattery == 31 && Design.For(Kind.GasIntake).Category == "HVAC" &&
                ResearchGate.Requirement(Design.For(Kind.PressureVent), 1) == "ImprovedGasPiping", "vent catalog");
            Check(HeatExchange.Transfer(AirMode.AirAuto, -48, 4, 50, 1, true) == -20 &&
                HeatExchange.Transfer(AirMode.AirHeat, 48, 4, 50, .5f, true) == 10 &&
                HeatExchange.Transfer(AirMode.AirAuto, -48, 4, 50, 1) == -12 &&
                HeatExchange.Transfer(AirMode.AirAuto, 48, 4, 5, 1) == 5 &&
                HeatExchange.Transfer(AirMode.AirHeat, 4, 2, 50, 1) == 4, "bounded heat transfer");
            Check(HeatExchange.Transfer(AirMode.AirAuto, 1, 2, 50, 1) == 0 &&
                HeatExchange.Transfer(AirMode.AirHeat, -10, 2, 50, 1) == 0 &&
                HeatExchange.Transfer(AirMode.AirCool, 10, 2, 50, 1) == 0 &&
                HeatExchange.Transfer(AirMode.AirCool, -10, 2, 0, 1) == 0, "thermostat, direction and vacuum");
            Check((int)Kind.Heater == 30 && Design.For(Kind.HydroBattery).Relative == "BatterySmart", "power catalog");
            Check(HydroTank.DischargePerKg == 50000f && HydroTank.Capacity(0) == 0 && HydroTank.Capacity(50) == 100000 &&
                HydroTank.Capacity(101) == 200000, "water-limited energy");
            Check(HydroTank.EffectiveCapacity(0, 0) > 0 && HydroTank.EffectiveCapacity(0, 600) == 600 &&
                HydroTank.EffectiveCapacity(20, 60000) == 60000 && HydroTank.EffectiveCapacity(50, 60000) == 100000,
                "removing water preserves charge without allowing overfill");
            Check(HydroTank.RequestWater(34, false) && !HydroTank.RequestWater(35, false) &&
                HydroTank.RequestWater(70, true) && !HydroTank.RequestWater(70, false) &&
                !HydroTank.RequestWater(95, true), "refill hysteresis");
            Check(Design.All.Count(d => d.Group == Module.Art) == 11, "art count");
            foreach (var d in Design.All)
            {
                Check(ResearchGate.Requirement(d, 0) == null, "default unlock");
                if (d.Group == Module.Resources)
                    Check(ResearchGate.Requirement(d, 1) != ResearchGate.Requirement(d, 2), d.Id);
                else Check(ResearchGate.Requirement(d, 2) == null, "art research");
            }
            Check(Design.For(Kind.CanisterBin).Hazard && Design.For(Kind.BottleBin).Hazard, "confirm disposal");
            Check(KitDevice.Lower(273.15f) == 0 && KitDevice.Upper(373.15f) == 100, "phase bounds");
            Check(KitDevice.Lower(0) == -273.1f && KitDevice.Upper(10000) == 9726.8f, "simulation limits");
            Check(KitDevice.Lower(0) < KitDevice.Upper(2) && KitDevice.Upper(2) < -270, "solid super coolant");
            Check(KitDevice.Lower(3825) < KitDevice.Upper(5100) && KitDevice.Lower(6203) < KitDevice.Upper(10000),
                "molten carbon and tungsten gas");
            foreach (var d in Design.All.Where(d => d.Group == Module.Resources))
            {
                Check(d.StartsRunning != d.Hazard, "automatic supply / explicit hazardous action " + d.Id);
                if (d.Inventory) Check(!d.HasControls && !d.HasChoice, "no local stock sliders " + d.Id);
            }
            Check(StockCatalog.StableTemperature(232.15f, 0, 273.15f) == 232.15f, "ice");
            Check(StockCatalog.StableTemperature(300, 0, 1800) == 300, "steel");
            Check(StockCatalog.StableTemperature(295, 0, 2) == 1, "phase protection");
            Console.WriteLine("46 distinct building icons, packaged KAnim files, greenhouse, wall and floor AC units, vents, heat exchange, battery meters and feeders passed");
            Check(KitDevice.Deficit(100, 40, 100) == 60, "refill");
            Check(KitDevice.Deficit(100, 120, 60) == 0, "keep excess stock");
            Check(KitDevice.Deficit(100, 80, 5) == 5, "capacity");
            Check(Artwork.Lux(1500, false, 0) == 1500 && Artwork.Lux(1500, true, 0) == 0 &&
                Artwork.Lux(1500, true, 10) == 150, "night");
            Console.WriteLine("Area, filters, lock protection, creative mode, 46 buildings, stock limits and night lighting passed");
        }
    }
}
