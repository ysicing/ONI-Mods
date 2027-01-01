using System;
using System.IO;
using HarmonyLib;
using Newtonsoft.Json;
using UnityEngine;
using static OniKit.I18n;

[assembly: System.Reflection.AssemblyVersion(OniKit.Mod.Version)]

namespace OniKit
{
    public sealed class Mod : KMod.UserMod2
    {
        internal const string Version = "0.3.0";

        public override void OnLoad(Harmony harmony)
        {
            I18n.Init(mod);
            var root = Directory.GetParent(mod.ContentPath).Parent.FullName;
            Modules.Load(Path.Combine(root, "config", "ysicing.OniKit", "modules.json"));
            base.OnLoad(harmony);
            Debug.Log("[OniKit] Loaded " + Version + " (" + Language + ")");
        }
    }

    internal enum Module { Capture, Work, Resources, Art }

    internal sealed class Modules
    {
        public bool Capture = true, Work = true, Resources = true, Art = true;
        public int ResearchLevel;
        internal const int DefaultKg = 1000, DefaultUnits = 10;
        internal const int MaxKg = 100000, MaxUnits = 100;
        public int StockKg = DefaultKg, StockUnits = DefaultUnits;
        private static string path;
        internal static Modules Current { get; private set; } = new Modules();
        internal bool AnyEnabled => Capture || Work || Resources || Art;

        internal Modules Edit() => (Modules)MemberwiseClone();

        internal static void Load(string file)
        {
            path = file;
            Current = new Modules();
            try
            {
                if (File.Exists(path))
                    Current = JsonConvert.DeserializeObject<Modules>(File.ReadAllText(path)) ?? new Modules();
                if (Current.StockKg < 1 || Current.StockKg > MaxKg) Current.StockKg = DefaultKg;
                if (Current.StockUnits < 1 || Current.StockUnits > MaxUnits) Current.StockUnits = DefaultUnits;
            }
            catch (Exception error) { Debug.LogWarning("[OniKit] " + error.Message); }
        }

        internal bool Enabled(Module module)
        {
            switch (module)
            {
                case Module.Capture: return Capture;
                case Module.Work: return Work;
                case Module.Resources: return Resources;
                default: return Art;
            }
        }

        internal void Toggle(Module module)
        {
            switch (module)
            {
                case Module.Capture: Capture = !Capture; break;
                case Module.Work: Work = !Work; break;
                case Module.Resources: Resources = !Resources; break;
                case Module.Art: Art = !Art; break;
            }
        }

        internal bool Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path, JsonConvert.SerializeObject(this, Formatting.Indented));
                Current = this;
                return true;
            }
            catch (Exception error)
            {
                Debug.LogWarning("[OniKit] " + error.Message);
                return false;
            }
        }
    }
}
