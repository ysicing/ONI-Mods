using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using HarmonyLib;
using Newtonsoft.Json;
using PeterHan.PLib;
using PeterHan.PLib.Core;
using PeterHan.PLib.Options;
using PeterHan.PLib.PatchManager;
using PeterHan.PLib.UI;
using UnityEngine;
using static OniKit.I18n;

[assembly: System.Reflection.AssemblyVersion(OniKit.Mod.Version)]

namespace OniKit
{
    public sealed class Mod : KMod.UserMod2
    {
        internal const string Version = "0.9.0";

        public override void OnLoad(Harmony harmony)
        {
            I18n.Init(mod);
            PUtil.InitLibrary();
            Modules.Load(POptions.GetConfigFilePath(typeof(Modules)),
                Path.Combine(KMod.Manager.GetDirectory(), "config", "ysicing.OniKit", "modules.json"));
            new POptions().RegisterOptions(this, typeof(Modules));
            // Door 的静态字段会缓存复制人操作门的动画，需等动画资源加载后再给 Door 打补丁。
            new PPatchManager(harmony).RegisterPatchClass(typeof(DoorSignals));
            base.OnLoad(harmony);
            Debug.Log("[OniKit] Loaded " + Version + " (" + Language + ")");
        }

        public override void OnAllModsLoaded(Harmony harmony, IReadOnlyList<KMod.Mod> mods)
        {
            base.OnAllModsLoaded(harmony, mods);
            // 等工坊模组实际加载后再判断，避免两个模组同时修改拥挤规则。
            if (mods.Any(m => m.label.id == "3566537088" && m.IsActive())) return;

            // 梳理站和修剪站从房间的动物列表选目标。只改群体判定，保留空间统计和单只动物的封闭判定。
            var analysis = typeof(OvercrowdingMonitor.RegionAnalysis);
            var filter = new HarmonyMethod(typeof(Mod), nameof(FilterCrowding));
            harmony.Patch(AccessTools.PropertyGetter(analysis, nameof(OvercrowdingMonitor.RegionAnalysis.IsOvercrowded)),
                postfix: filter);
            harmony.Patch(AccessTools.PropertyGetter(analysis, nameof(OvercrowdingMonitor.RegionAnalysis.IsFutureOvercrowded)),
                postfix: filter);
        }

        private static void FilterCrowding(ref bool __result)
        {
            if (Modules.Current.NoCrowding) __result = false;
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

        [Option("STRINGS.UI.ONIKIT.PODDIG", null, "STRINGS.UI.ONIKIT.CAPSULES")]
        public bool PodDig { get; set; } = true;
        [Option("STRINGS.UI.ONIKIT.PODBUILD", null, "STRINGS.UI.ONIKIT.CAPSULES")]
        public bool PodBuild { get; set; } = true;
        [Option("STRINGS.UI.ONIKIT.PODDISMANTLE", null, "STRINGS.UI.ONIKIT.CAPSULES")]
        public bool PodDismantle { get; set; } = true;
        [Option("STRINGS.UI.ONIKIT.PODWATERLOCK", null, "STRINGS.UI.ONIKIT.CAPSULES")]
        public bool PodWaterLock { get; set; } = true;
        [Option("STRINGS.UI.ONIKIT.PODGAS", null, "STRINGS.UI.ONIKIT.CAPSULES")]
        public bool PodGas { get; set; } = true;
        [Option("STRINGS.UI.ONIKIT.PODLIQUID", null, "STRINGS.UI.ONIKIT.CAPSULES")]
        public bool PodLiquid { get; set; } = true;
        [Option("STRINGS.UI.ONIKIT.PODSWEEP", null, "STRINGS.UI.ONIKIT.CAPSULES")]
        public bool PodSweep { get; set; } = true;
        [Option("STRINGS.UI.ONIKIT.PODVACUUM", null, "STRINGS.UI.ONIKIT.CAPSULES")]
        public bool PodVacuum { get; set; } = true;
        [Option("STRINGS.UI.ONIKIT.PODMINE", null, "STRINGS.UI.ONIKIT.CAPSULES")]
        public bool PodMine { get; set; } = true;
        [Option("STRINGS.UI.ONIKIT.PODPICKUP", null, "STRINGS.UI.ONIKIT.CAPSULES")]
        public bool PodPickup { get; set; } = true;
        [Option("STRINGS.UI.ONIKIT.PODBACKGROUND", null, "STRINGS.UI.ONIKIT.CAPSULES")]
        public bool PodBackground { get; set; } = true;
        [Option("STRINGS.UI.ONIKIT.PODSPHERE", null, "STRINGS.UI.ONIKIT.CAPSULES")]
        public bool PodSphere { get; set; } = true;

        internal bool Allows(Tool tool)
        {
            if (!Capsules) return false;
            switch (tool)
            {
                case Tool.Dig: return PodDig;
                case Tool.Build: return PodBuild;
                case Tool.Dismantle: return PodDismantle;
                case Tool.WaterLock: return PodWaterLock;
                case Tool.Gas: return PodGas;
                case Tool.Liquid: return PodLiquid;
                case Tool.Sweep: return PodSweep;
                case Tool.Vacuum: return PodVacuum;
                case Tool.Mine: return PodMine;
                case Tool.Pickup: return PodPickup;
                case Tool.Background: return PodBackground;
                case Tool.Sphere: return PodSphere;
                default: return false;
            }
        }

        [Option("STRINGS.UI.ONIKIT.ART", "STRINGS.UI.ONIKIT.MODULESHINT")]
        public bool Art { get; set; } = true;

        [Option("STRINGS.UI.ONIKIT.NOCROWDING", "STRINGS.UI.ONIKIT.NOCROWDINGHINT")]
        public bool NoCrowding { get; set; }

        [DynamicOption(typeof(ResourceOptions))]
        public bool Resources { get; set; } = true;

        public bool ShowAllIceRecipes { get; set; }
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
            var dirtTile = Assets.GetBuildingDef(KitDirtTileConfig.ID);
            if (dirtTile != null) dirtTile.ShowInBuildMenu = saved.Work;
            foreach (var design in Design.All)
            {
                var def = Assets.GetBuildingDef(design.Id);
                if (def != null) def.ShowInBuildMenu = saved.Enabled(design.Group);
            }
        }
    }
}
