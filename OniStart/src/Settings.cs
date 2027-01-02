using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using Newtonsoft.Json;
using static OniStart.I18n;

[assembly: System.Reflection.AssemblyVersion(OniStart.Mod.Version)]

namespace OniStart
{
    public sealed class Mod : KMod.UserMod2
    {
        internal const string Version = "0.9.0";

        public override void OnLoad(Harmony harmony)
        {
            I18n.Init(mod);
            var root = Directory.GetParent(mod.ContentPath).Parent.FullName;
            Settings.Load(Path.Combine(root, "config", "ysicing.OniStart", "settings.json"));
            base.OnLoad(harmony);
            UnityEngine.Debug.Log("[OniStart] Loaded " + Version + " (" + Language + ")");
        }
    }

    internal sealed class Settings
    {
        internal const int MaxAttributeLevel = 100;
        internal const int MinRoomSize = 120;
        internal const int DefaultRoomSize = 240;
        internal const int MaxRoomSize = 480;
        internal static Settings Active = new Settings();
        internal static bool LoadFailed;
        private static string file;
        public bool Advanced;
        // 非随机时，0 沿用游戏按兴趣数和特质分配的初始属性。
        public int InterestLevel;
        public bool RandomInterestLevels;
        public int InterestMin = 1;
        public int InterestMax = MaxAttributeLevel;
        public int RoomSize = DefaultRoomSize;
        public Dictionary<string, int> RoomSizeOverrides = new Dictionary<string, int>();
        public StarMap Map;
        // 默认队员仅用于新配置。Json.NET 否则会向已有列表追加。
        [JsonProperty(ObjectCreationHandling = ObjectCreationHandling.Replace)]
        public List<Member> Crew = new List<Member> { new Member(), new Member(), new Member() };
        public Dictionary<string, List<Member>> Presets = new Dictionary<string, List<Member>>();
        public Printer Pod = new Printer();

        internal int RoomSizeFor(string id)
        {
            return RoomSizeOverrides.TryGetValue(id, out int size) ? size : RoomSize;
        }

        internal static T Copy<T>(T value)
        {
            return JsonConvert.DeserializeObject<T>(JsonConvert.SerializeObject(value));
        }

        internal static void Load(string path)
        {
            file = path;
            if (!File.Exists(path)) return;
            try
            {
                var loaded = JsonConvert.DeserializeObject<Settings>(File.ReadAllText(file));
                loaded.Validate();
                Active = loaded;
            }
            catch (Exception e)
            {
                LoadFailed = true;
                UnityEngine.Debug.LogWarning("[OniStart] " + e.Message);
            }
        }

        internal void Save()
        {
            Validate();
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            string temporary = file + ".tmp";
            File.WriteAllText(temporary, JsonConvert.SerializeObject(this, Formatting.Indented));
            if (File.Exists(file)) File.Replace(temporary, file, file + ".bak");
            else File.Move(temporary, file);
            Active = this;
            LoadFailed = false;
        }

        internal void Validate()
        {
            Check(Crew.Count >= 1 && Crew.Count <= 12, T("InvalidCrew"));
            Check(InterestLevel >= 0 && InterestLevel <= MaxAttributeLevel, T("InvalidMember"));
            Check(InterestMin >= 1 && InterestMin <= InterestMax && InterestMax <= MaxAttributeLevel, T("InvalidMember"));
            Check(RoomSize >= MinRoomSize && RoomSize <= MaxRoomSize && RoomSizeOverrides != null &&
                RoomSizeOverrides.Values.All(size => size >= MinRoomSize && size <= MaxRoomSize),
                T("InvalidRoomSize", MinRoomSize, MaxRoomSize));
            Check(Pod.Candidates.Count <= 8 && Pod.Packages >= 0 && Pod.Packages <= 8 &&
                (!Pod.Custom || Pod.Candidates.Count + Pod.Packages > 0), T("NeedOffer"));
            Check(Pod.Cycles >= 0 && Pod.Cycles <= 100 && Pod.Cap >= 0 && Pod.Cap <= 500 &&
                Pod.Points >= 0 && Pod.Points <= 50 && Pod.Experience >= 0 && Pod.Experience <= 20 &&
                Pod.Quantity >= 1 && Pod.Quantity <= 100, T("InvalidPod"));
            Check(Pod.Items.All(s => !string.IsNullOrWhiteSpace(s)), T("InvalidItem"));
            foreach (var pair in Presets)
                Check(!string.IsNullOrWhiteSpace(pair.Key) && pair.Value.Count >= 1 && pair.Value.Count <= 12, T("InvalidPreset"));
            foreach (var member in Crew.Concat(Pod.Candidates).Concat(Presets.Values.SelectMany(v => v)))
            {
                Check(member.Interests.Count <= 12 && member.Good.Count <= 8 && member.Bad.Count <= 8 &&
                    member.Levels.Values.All(v => v >= 0 && v <= MaxAttributeLevel), T("InvalidMember"));
            }
            if (Map != null) Map.Validate();
        }

        internal static void Check(bool valid, string message)
        {
            if (!valid) throw new InvalidDataException(message);
        }
    }

    internal sealed class Printer
    {
        public bool Refresh = true;
        public bool Custom;
        [JsonProperty(ObjectCreationHandling = ObjectCreationHandling.Replace)]
        public List<Member> Candidates = new List<Member> { new Member(), new Member(), new Member() };
        public int Packages = 1;
        public int Cap;
        public int Cycles;
        public int Points;
        public float Experience = 1;
        public int Quantity = 1;
        public List<string> Items = new List<string>();

        internal bool AtCapacity(int population) => Cap > 0 && population >= Cap;
    }

    internal sealed class Member
    {
        public string Name = "";
        public string Appearance = "";
        public bool SetInterests, SetGood, SetBad;
        public List<string> Interests = new List<string>();
        public List<string> Good = new List<string>();
        public List<string> Bad = new List<string>();
        public Dictionary<string, int> Levels = new Dictionary<string, int>();
    }

    internal sealed class StarMap
    {
        public string Template;
        public int Rings;
        public List<Planet> Worlds = new List<Planet>();
        public List<ResourceGroup> Resources = new List<ResourceGroup>();

        internal void Validate()
        {
            Settings.Check(!string.IsNullOrEmpty(Template) && Rings >= 2 && Rings <= 30, T("InvalidRings"));
            Settings.Check(Worlds.Count >= 1 && Worlds.Count <= 24, T("InvalidWorldCount"));
            var pinned = new HashSet<string>();
            foreach (var w in Worlds)
            {
                Settings.Check(!string.IsNullOrEmpty(w.Id) && w.Width >= 32 && w.Height >= 32 &&
                    w.Width <= 1024 && w.Height <= 1024, T("InvalidSize"));
                Settings.Check(w.Min >= 0 && w.Min <= w.Max && w.Max < Rings && w.Buffer >= 0 && w.Buffer <= Rings, T("InvalidPosition"));
                Settings.Check(w.Traits != null && w.Meteors != null, T("InvalidWorldOptions"));
                if (w.Pinned)
                    Settings.Check(w.Distance < Rings && pinned.Add(w.Q + "," + w.R), T("InvalidHex"));
            }
            foreach (var g in Resources)
                Settings.Check(g.Ids.Count > 0 && g.Min > 0 && g.Min <= g.Max && g.Max < Rings &&
                    g.Count >= 1 && g.Count <= 100, T("InvalidSites"));
        }
    }

    internal sealed class Planet
    {
        public string Id;
        public int Width, Height, Min, Max, Buffer;
        public bool Inner, Pinned, SetTraits, SetMeteors;
        public int Q, R;
        public List<string> Traits = new List<string>();
        public List<string> Meteors = new List<string>();
        internal int Distance { get { return Math.Max(Math.Max(Math.Abs(Q), Math.Abs(R)), Math.Abs(Q + R)); } }
    }

    internal sealed class ResourceGroup
    {
        public List<string> Ids = new List<string>();
        public int Min, Max, Count;
        public bool Guarantee, Duplicates, Spread;
    }
}
