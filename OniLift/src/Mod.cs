using System;
using HarmonyLib;
using PeterHan.PLib.Core;
using PeterHan.PLib.Options;

[assembly: System.Reflection.AssemblyVersion(OniLift.Mod.Version)]

namespace OniLift
{
    public sealed class Mod : KMod.UserMod2
    {
        internal const string Version = "0.3.0";

        public override void OnLoad(Harmony harmony)
        {
            PUtil.InitLibrary();
            Settings.Current = POptions.ReadSettings<Settings>() ?? new Settings();
            Settings.Current.Validate();
            I18n.Init(mod);
            new POptions().RegisterOptions(this, typeof(Settings));
            base.OnLoad(harmony);
            Debug.Log("[OniLift] Loaded " + Version + " (" + I18n.Language + ")");
        }
    }

    [ConfigFile("settings.json", IndentOutput: true, SharedConfigLocation: true)]
    [RestartRequired]
    internal sealed class Settings
    {
        internal const string Prefix = "STRINGS.UI.ONILIFT.";
        private const string Maintenance = Prefix + "MAINTENANCE";
        internal static Settings Current = new Settings();

        [Option(Prefix + "SPEED"), Limit(1, 12)]
        public float Speed { get; set; } = 4f;

        [Option(Prefix + "CAPACITY"), Limit(1, 12)]
        public int Capacity { get; set; } = 3;

        [Option(Prefix + "MAXHEIGHT", Prefix + "HEIGHTTIP"), Limit(3, 100)]
        public int MaxHeight { get; set; } = 20;

        [Option(Prefix + "ENERGY"), Limit(0, 20)]
        public float Energy { get; set; } = 2f;

        [Option(Prefix + "STANDBY"), Limit(1, 1000)]
        public int Standby { get; set; } = 10;

        [Option(Prefix + "WAIT"), Limit(0, 120)]
        public float Wait { get; set; } = 20f;

        [Option(Prefix + "WEARDISTANCE", null, Maintenance), Limit(10, 1000000)]
        public int WearDistance { get; set; } = 10000;

        [Option(Prefix + "MINSPEEDPERCENT", null, Maintenance), Limit(10, 100)]
        public int MinSpeedPercent { get; set; } = 85;

        [Option(Prefix + "AUTOREPAIRPERCENT", Prefix + "THRESHOLDTIP", Maintenance), Limit(1, 100)]
        public int AutoRepairPercent { get; set; } = 75;

        [Option(Prefix + "REPAIRMETAL", null, Maintenance), Limit(1, 100)]
        public int RepairMetal { get; set; } = 5;

        [Option(Prefix + "OILMASS", null, Maintenance), Limit(1, 100)]
        public int OilMass { get; set; } = 5;

        [Option(Prefix + "OILDISTANCE", null, Maintenance), Limit(1, 100000)]
        public int OilDistance { get; set; } = 2000;

        [Option(Prefix + "OILREDUCTION", null, Maintenance), Limit(1, 100)]
        public int OilReduction { get; set; } = 75;

        [Option(Prefix + "SERVICETIME", null, Maintenance), Limit(1, 120)]
        public int ServiceTime { get; set; } = 10;

        internal bool Fits(int bottom, int top) => top - bottom <= MaxHeight;

        internal void Validate()
        {
            var defaults = new Settings();
            foreach (var property in typeof(Settings).GetProperties())
            {
                var limit = (LimitAttribute)Attribute.GetCustomAttribute(property, typeof(LimitAttribute));
                double value = Convert.ToDouble(property.GetValue(this));
                if (!(value >= limit.Minimum && value <= limit.Maximum))
                    property.SetValue(this, property.GetValue(defaults));
            }
        }
    }
}
