using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using Newtonsoft.Json;

namespace OniFlora
{
    internal static class I18n
    {
        private static readonly Dictionary<string, string> English = Read("en");
        private static Dictionary<string, string> current = English;
        private static KMod.Mod owner;
        internal static string Language { get; private set; } = "en";

        internal static void Init(KMod.Mod mod)
        {
            owner = mod;
            Select(Localization.GetLocale()?.Code);
        }

        internal static Dictionary<string, string> Read(string language)
        {
            var stream = typeof(I18n).Assembly.GetManifestResourceStream("OniFlora." + language + ".json");
            using (var reader = new StreamReader(stream))
                return JsonConvert.DeserializeObject<Dictionary<string, string>>(reader.ReadToEnd());
        }

        private static string Resolve(string code)
        {
            var parts = (code ?? "").Trim().ToLowerInvariant().Replace('_', '-').Split('-');
            switch (parts[0])
            {
                case "zh":
                    if (parts.Contains("hans")) return "zh";
                    return parts.Any(p => p == "hant" || p == "tw" || p == "hk" || p == "mo") ? "zh-Hant" : "zh";
                case "ko": return "ko";
                case "ru": return "ru";
                default: return "en";
            }
        }

        internal static void Select(string code, string[] lines = null)
        {
            // U60 会把 zh-TW 和 zh-Hant 合并为 zh，重载语言时从已载入的 PO 文件头保留地区信息。
            if (code == "zh" && lines != null)
            {
                const string prefix = "\"Language:";
                var header = lines.FirstOrDefault(s => s.StartsWith(prefix, StringComparison.Ordinal));
                if (header != null) code = header.Substring(prefix.Length).Replace("\\n", "").TrimEnd('"').Trim();
            }
            string language = Resolve(code);
            if (language != Language)
            {
                current = language == "en" ? English : Read(language);
                Language = language;
            }
            if (owner != null)
            {
                foreach (var entry in current)
                    Strings.Add("STRINGS.UI.ONIFLORA." + entry.Key.ToUpperInvariant(), entry.Value);
                string building = "STRINGS.BUILDINGS.PREFABS." + EcoGreenhouseConfig.Id.ToUpperInvariant();
                Strings.Add(building + ".NAME", T("Greenhouse"));
                Strings.Add(building + ".DESC", T("GardenDesc"));
                Strings.Add(building + ".EFFECT", T("GardenEffect"));
                const string plant = "STRINGS.CREATURES.SPECIES.";
                foreach (Species kind in Enum.GetValues(typeof(Species)))
                {
                    string id = DawnBloomConfig.IdFor(kind).ToUpperInvariant();
                    string name = DawnBloomConfig.NameOf(kind);
                    Strings.Add(plant + id + ".NAME", name);
                    Strings.Add(plant + id + ".DESC", DawnBloomConfig.Description(kind));
                    Strings.Add(plant + id + ".DOMESTICATEDDESC", DawnBloomConfig.Care(kind));
                    Strings.Add(plant + "SEEDS." + id + ".NAME", T("SeedName", name));
                    Strings.Add(plant + "SEEDS." + id + ".DESC", DawnBloomConfig.Care(kind));
                }
                owner.title = "OniFlora · " + T("Flora");
                owner.description = T("Description");
            }
        }

        internal static string T(string key)
        {
            string text;
            if (current.TryGetValue(key, out text) || English.TryGetValue(key, out text)) return text;
            return key;
        }

        internal static string T(string key, params object[] args)
        {
            return string.Format(T(key), args);
        }
    }

    // 游戏加载模组后会重新载入翻译，预览语言时不应提前切换。
    [HarmonyPatch(typeof(Localization), "LoadTranslationFromLines")]
    internal static class LoadLanguage
    {
        private static void Postfix(bool __result, string[] lines)
        {
            if (__result) I18n.Select(Localization.GetLocale()?.Code, lines);
        }
    }

    [HarmonyPatch(typeof(Localization), nameof(Localization.ClearLanguage))]
    internal static class ClearLanguage
    {
        private static void Postfix() { I18n.Select(null); }
    }
}
