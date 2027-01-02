using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using HarmonyLib;
using Newtonsoft.Json;
using PeterHan.PLib;
using PeterHan.PLib.Core;
using PeterHan.PLib.Options;
using PeterHan.PLib.UI;
using UnityEngine;
using static OniKit.I18n;

[assembly: System.Reflection.AssemblyVersion(OniKit.Mod.Version)]

namespace OniKit
{
    public sealed class Mod : KMod.UserMod2
    {
        internal const string Version = "0.4.0";

        public override void OnLoad(Harmony harmony)
        {
            I18n.Init(mod);
            PUtil.InitLibrary();
            Modules.Load(POptions.GetConfigFilePath(typeof(Modules)),
                Path.Combine(KMod.Manager.GetDirectory(), "config", "ysicing.OniKit", "modules.json"));
            new POptions().RegisterOptions(this, typeof(Modules));
            base.OnLoad(harmony);
            Debug.Log("[OniKit] Loaded " + Version + " (" + Language + ")");
        }
    }

    internal enum Module { Capture, Work, Resources, Art, Capsules }

    // 数值与 0.3.0 的 ResearchLevel 一致，切换语言不会改变存档中的选择。
    internal enum UnlockMode
    {
        [Option("STRINGS.UI.ONIKIT.NORESEARCH")] NoResearch = 0,
        [Option("STRINGS.UI.ONIKIT.BASIC")] Basic = 1,
        [Option("STRINGS.UI.ONIKIT.ADVANCED")] Advanced = 2
    }

    [ConfigFile("modules.json", IndentOutput: true, SharedConfigLocation: true)]
    internal sealed class Modules : IOptions
    {
        internal const int DefaultKg = 1000, DefaultUnits = 10;
        internal const int MaxKg = 100000, MaxUnits = 100;
        internal static Modules Current { get; private set; } = new Modules();
        internal bool AnyEnabled => Capture || Work || Resources || Art || Capsules;

        [Option("STRINGS.UI.ONIKIT.CAPTURE", "STRINGS.UI.ONIKIT.MODULESHINT")]
        public bool Capture { get; set; } = true;

        [Option("STRINGS.UI.ONIKIT.WORK", "STRINGS.UI.ONIKIT.MODULESHINT")]
        public bool Work { get; set; } = true;

        private bool? capsules;
        [Option("STRINGS.UI.ONIKIT.CAPSULES", "STRINGS.UI.ONIKIT.MODULESHINT")]
        public bool Capsules
        {
            get => capsules ?? true;
            set => capsules = value;
        }

        [Option("STRINGS.UI.ONIKIT.ART", "STRINGS.UI.ONIKIT.MODULESHINT")]
        public bool Art { get; set; } = true;

        [DynamicOption(typeof(ResourceOptions))]
        public bool Resources { get; set; } = true;

        public UnlockMode ResearchLevel { get; set; }
        public int StockKg { get; set; } = DefaultKg;
        public int StockUnits { get; set; } = DefaultUnits;

        [OnDeserialized]
        private void Validate(StreamingContext context)
        {
            // 旧配置缺少胶囊开关时，保留用户主动关闭整个工具箱的选择。
            if (!capsules.HasValue) Capsules = Capture || Work || Resources || Art;
            if (!Enum.IsDefined(typeof(UnlockMode), ResearchLevel)) ResearchLevel = UnlockMode.NoResearch;
            if (StockKg < 1 || StockKg > MaxKg) StockKg = DefaultKg;
            if (StockUnits < 1 || StockUnits > MaxUnits) StockUnits = DefaultUnits;
        }

        internal static void Load(string path, string legacyPath)
        {
            Current = new Modules();
            try
            {
                // PLib 以程序集名建目录。只在新文件不存在时导入，保留旧文件供回退使用。
                bool migrate = !File.Exists(path) && File.Exists(legacyPath);
                string source = migrate ? legacyPath : path;
                if (!File.Exists(source)) return;
                Current = JsonConvert.DeserializeObject<Modules>(File.ReadAllText(source)) ?? new Modules();
                if (migrate)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    File.Copy(legacyPath, path);
                }
            }
            catch (Exception error) { Debug.LogWarning("[OniKit] " + error.Message); }
        }

        internal bool Enabled(Module module)
        {
            switch (module)
            {
                case Module.Capture: return Capture;
                case Module.Work: return Work;
                case Module.Capsules: return Capsules;
                case Module.Resources: return Resources;
                default: return Art;
            }
        }

        public IEnumerable<IOptionsEntry> CreateOptions() => Array.Empty<IOptionsEntry>();

        public void OnOptionsChanged()
        {
            // PLib 写入失败也会通知模组。回读通过后再切换工具和建造入口。
            var saved = POptions.ReadSettings<Modules>();
            if (saved == null || JsonConvert.SerializeObject(saved) != JsonConvert.SerializeObject(this))
            {
                PUIElements.ShowMessageDialog(null, T("SaveFailed"));
                return;
            }
            Current = saved;
            foreach (var design in Design.All)
            {
                var def = Assets.GetBuildingDef(design.Id);
                if (def != null) def.ShowInBuildMenu = saved.Enabled(design.Group);
            }
        }
    }
}
