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
                    string.Format(value, 42);
                }
                foreach (var type in new[] { typeof(Tool), typeof(Kind), typeof(Module), typeof(UnlockMode) })
                    foreach (var key in Enum.GetNames(type)) Check(table.ContainsKey(key), lang + " " + key);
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
                        reader.BaseStream.Position += 16;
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
            draft.StockUnits = 1;
            Check(!draft.AnyEnabled && Modules.Current.AnyEnabled && File.ReadAllText(settings) == old,
                "cancel must leave active modules and saved stock untouched");
            File.WriteAllText(settings, JsonConvert.SerializeObject(draft));
            Modules.Load(settings, legacy);
            Check(!Modules.Current.AnyEnabled && Modules.Current.ResearchLevel == UnlockMode.Basic &&
                Modules.Current.StockKg == Modules.MaxKg && Modules.Current.StockUnits == 1,
                "newer PLib settings must win over the legacy file");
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

        private static void Main(string[] args)
        {
            Languages();
            Options(args[0]);
            Disposal();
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
                Check(area.NeedsCreative == (tool == Tool.Habitat || tool == Tool.WaterLock || tool == Tool.Fill), tool.ToString());
                Check(area.NeedsPoint == (tool == Tool.Sweep || tool == Tool.Move || tool == Tool.Release), tool.ToString());
            }
            Check(Design.All.Length == 31 && Design.All.Select(d => d.Id).Distinct().Count() == 31, "distinct ids");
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
            Check(Design.All.Count(d => d.Group == Module.Resources) == 20, "resource count");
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
            Console.WriteLine("31 distinct building icons, packaged KAnim files and custom feeder animations passed");
            Check(KitDevice.Deficit(100, 40, 100) == 60, "refill");
            Check(KitDevice.Deficit(100, 120, 60) == 0, "keep excess stock");
            Check(KitDevice.Deficit(100, 80, 5) == 5, "capacity");
            Check(Artwork.Lux(1500, false, 0) == 1500 && Artwork.Lux(1500, true, 0) == 0 &&
                Artwork.Lux(1500, true, 10) == 150, "night");
            Console.WriteLine("Area, filters, lock protection, creative mode, 31 buildings, stock limits and night lighting passed");
        }
    }
}
