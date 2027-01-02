using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;
using static OniKit.I18n;

namespace OniKit
{
    public enum Kind
    {
        Power, GasSource, LiquidSource, Stock, Fridge, Feeder, Fish, Seeds, Rail, Radbolt,
        GasSink, LiquidSink, RailSink, Bin,
        Ceiling, Sconce, Lamp, Night, Grow, GlowTile, Frame, Statue, Wall, Mood,
        Medicine, Wardrobe, BottleBin, CanisterBin, Display, Lumber, Heater, HydroBattery,
        PressureVent, GasIntake, IndoorUnit, OutdoorUnit, FloorUnit, AirPurifier, WaterPurifier,
        AlgaeGreenhouse,
        CarbonPurifier, ChlorinePurifier, OxygenPurifier, NaturalGasPurifier, HydrogenPurifier,
        WildPlanter
    }

    internal sealed class Design
    {
        internal readonly Kind Kind;
        internal readonly string Category, Relative, Animation, Icon;
        internal readonly int Width, Height;
        internal readonly SimHashes InputGas = SimHashes.Vacuum, Product = SimHashes.Vacuum;
        internal readonly BuildLocationRule Placement;
        internal string Id => "OniKit" + Kind;
        internal Module Group => (Kind >= Kind.Ceiling && Kind <= Kind.Mood) || Kind == Kind.Display ? Module.Art : Module.Resources;
        internal bool Light => Group == Module.Art && Kind != Kind.Frame && Kind != Kind.Wall && Kind != Kind.Display;
        internal bool Source => Kind == Kind.GasSource || Kind == Kind.LiquidSource;
        internal bool StartsRunning => !Hazard;
        internal bool GasPort => Kind == Kind.PressureVent || Kind == Kind.GasIntake;
        internal bool Indoor => Kind == Kind.IndoorUnit || Kind == Kind.FloorUnit;
        internal bool SplitUnit => Indoor || Kind == Kind.OutdoorUnit;
        internal bool Purifier => InputGas != SimHashes.Vacuum;
        internal bool GasConverter => Purifier && Kind != Kind.AirPurifier;
        private bool Dedicated => GasPort || SplitUnit || Purifier ||
            Kind == Kind.WaterPurifier || Kind == Kind.HydroBattery || Kind == Kind.AlgaeGreenhouse ||
            Kind == Kind.WildPlanter;
        internal bool HasControls => !Inventory && !Dedicated && Kind != Kind.Heater && Kind != Kind.Display;
        internal bool SelectStock => Inventory && Kind != Kind.Lumber;
        internal string Hint => Kind == Kind.Power ? "PowerHint" : Source ? "SourceHint" :
            Dedicated ? Kind + "Hint" :
            Kind == Kind.Lumber ? "LumberHint" : Kind == Kind.Heater ? "HeaterHint" :
            Inventory ? "InventoryHint" : Kind == Kind.Radbolt ? "BoltHint" :
            Bottles ? "BottleHint" : Kind == Kind.Display ? "DisplayHint" : Sink ? "WarnSink" :
            Group == Module.Resources ? "EnableHint" : "ArtHint";
        internal bool Bottles => Kind == Kind.BottleBin || Kind == Kind.CanisterBin;
        internal bool Sink => Bottles || (Kind >= Kind.GasSink && Kind <= Kind.Bin);
        internal bool Inventory => (Kind >= Kind.Stock && Kind <= Kind.Seeds) || Kind == Kind.Medicine || Kind == Kind.Wardrobe || Kind == Kind.Lumber;
        internal bool HasChoice => Source ||
            Kind == Kind.Rail || Kind == Kind.Bin;
        internal bool Hazard => Sink || Kind == Kind.Radbolt;
        internal bool Feeder => Kind == Kind.Feeder || Kind == Kind.Fish;

        private Design(Kind kind, string category, string relative, int height = 1,
            BuildLocationRule rule = BuildLocationRule.OnFloor, int width = 1)
        {
            Kind = kind;
            Category = category;
            Relative = relative;
            Icon = "onikit_" + kind.ToString().ToLowerInvariant() + "_kanim";
            Animation = Icon;
            Width = width;
            Height = height;
            Placement = rule;
        }

        private Design(Kind kind, SimHashes gas, SimHashes product) : this(kind, "HVAC", "GasPump", 2)
        {
            InputGas = gas;
            Product = product;
        }

        internal static readonly Design[] All =
        {
            new Design(Kind.Power, "Power", "Battery", 2),
            new Design(Kind.GasSource, "HVAC", "GasVent", 1, BuildLocationRule.Anywhere),
            new Design(Kind.LiquidSource, "Plumbing", "LiquidVent", 1, BuildLocationRule.Anywhere),
            new Design(Kind.Stock, "Base", "StorageLocker", 2),
            new Design(Kind.Fridge, "Food", "Refrigerator", 2),
            new Design(Kind.Feeder, "Food", "CreatureFeeder", 2),
            new Design(Kind.Fish, "Food", "FishFeeder", 3, BuildLocationRule.Anywhere),
            new Design(Kind.Seeds, "Base", "StorageLocker", 2),
            new Design(Kind.Rail, "Conveyance", "SolidConduitInbox", 2, BuildLocationRule.Anywhere),
            new Design(Kind.Radbolt, "HEP", "HighEnergyParticleSpawner", 2, BuildLocationRule.NotInTiles),
            new Design(Kind.GasSink, "HVAC", "GasVent", 1, BuildLocationRule.Anywhere),
            new Design(Kind.LiquidSink, "Plumbing", "LiquidVent", 1, BuildLocationRule.Anywhere),
            new Design(Kind.RailSink, "Conveyance", "SolidConduitOutbox", 2, BuildLocationRule.Anywhere),
            new Design(Kind.Bin, "Base", "StorageLocker", 2),
            new Design(Kind.Ceiling, "Furniture", "CeilingLight", 1, BuildLocationRule.OnCeiling),
            new Design(Kind.Sconce, "Furniture", "CeilingLight", 1, BuildLocationRule.OnWall),
            new Design(Kind.Lamp, "Furniture", "FloorLamp", 2),
            new Design(Kind.Night, "Furniture", "FloorLamp", 2),
            new Design(Kind.Grow, "Furniture", "CeilingLight", 1, BuildLocationRule.OnCeiling),
            new Design(Kind.GlowTile, "Base", "Tile", 1, BuildLocationRule.Tile),
            new Design(Kind.Frame, "Furniture", "Canvas", 2, BuildLocationRule.Anywhere, 2),
            new Design(Kind.Statue, "Furniture", "Sculpture", 3),
            new Design(Kind.Wall, "Base", "ExteriorWall", 1, BuildLocationRule.Anywhere),
            new Design(Kind.Mood, "Furniture", "FloorLamp"),
            new Design(Kind.Medicine, "Medical", "Apothecary", 2),
            new Design(Kind.Wardrobe, "Furniture", "StorageLocker", 2),
            new Design(Kind.BottleBin, "Plumbing", "LiquidPumpingStation", 2),
            new Design(Kind.CanisterBin, "HVAC", "GasBottler", 2),
            new Design(Kind.Display, "Furniture", "ItemPedestal", 1, BuildLocationRule.OnWall),
            new Design(Kind.Lumber, "Base", "StorageLocker", 2, BuildLocationRule.OnFloor, 3),
            new Design(Kind.Heater, "Utilities", "SpaceHeater", 2),
            new Design(Kind.HydroBattery, "Power", "BatterySmart", 4, width: 4),
            new Design(Kind.PressureVent, "HVAC", "GasVentHighPressure", 1, BuildLocationRule.Anywhere),
            new Design(Kind.GasIntake, "HVAC", "GasPump", 1, BuildLocationRule.Anywhere),
            new Design(Kind.IndoorUnit, "Utilities", "SpaceHeater", 1, BuildLocationRule.Anywhere, 2),
            new Design(Kind.OutdoorUnit, "Utilities", "SpaceHeater", 2, BuildLocationRule.OnFloor, 2),
            new Design(Kind.FloorUnit, "Utilities", "SpaceHeater", 3),
            new Design(Kind.AirPurifier, SimHashes.ContaminatedOxygen, SimHashes.Oxygen),
            new Design(Kind.WaterPurifier, "Plumbing", "LiquidFilter", 2, width: 2),
            new Design(Kind.AlgaeGreenhouse, "Oxygen", "AlgaeHabitat", 4, width: 3),
            new Design(Kind.CarbonPurifier, SimHashes.CarbonDioxide, SimHashes.Carbon),
            new Design(Kind.ChlorinePurifier, SimHashes.ChlorineGas, SimHashes.BleachStone),
            new Design(Kind.OxygenPurifier, SimHashes.Oxygen, SimHashes.OxyRock),
            new Design(Kind.NaturalGasPurifier, SimHashes.Methane, SimHashes.Fertilizer),
            new Design(Kind.HydrogenPurifier, SimHashes.Hydrogen, SimHashes.Water),
            new Design(Kind.WildPlanter, "Farm", "PlanterBox", 1, BuildLocationRule.OnFoundationRotatable)
        };

        internal static Design For(Kind kind) => All[(int)kind];

        internal static void Localize()
        {
            NativeSettings.Localize();
            KitDirtTileConfig.Localize();
            foreach (var design in All)
            {
                string prefix = "STRINGS.BUILDINGS.PREFABS." + design.Id.ToUpperInvariant();
                Strings.Add(prefix + ".NAME", T(design.Kind.ToString()));
                Strings.Add(prefix + ".DESC", "OniKit · " + T(design.Group.ToString()));
                Strings.Add(prefix + ".EFFECT", T(design.Hint));
            }
        }
    }

    [HarmonyPatch(typeof(PlanBuildingToggle), nameof(PlanBuildingToggle.Config))]
    internal static class PlanIcon
    {
        private static void Postfix(BuildingDef def, Image ___buildingIcon, ref Sprite ___sprite)
        {
            if (___buildingIcon == null || def.BuildingComplete == null) return;
            if (def.PrefabID == KitDirtTileConfig.ID)
            {
                ___sprite = KitDirtTileConfig.Icon;
                return;
            }
            if (!def.PrefabID.StartsWith("OniKit", StringComparison.Ordinal)) return;
            // 网格视图的第二行名称会占用图标下沿。固定锚点，切换分类时不会反复上移。
            var rect = ___buildingIcon.rectTransform;
            rect.pivot = new Vector2(rect.pivot.x, .27f);
        }
    }

    [HarmonyPatch(typeof(GeneratedBuildings), nameof(GeneratedBuildings.LoadGeneratedBuildings))]
    internal static class Register
    {
        internal static bool Ready;
        private static void Prefix()
        {
            Design.Localize();
            Ready = true;
            string tiles = TUNING.BUILDINGS.PLANSUBCATEGORYSORTING[TileConfig.ID];
            TUNING.BUILDINGS.PLANSUBCATEGORYSORTING[KitDirtTileConfig.ID] = tiles;
            ModUtil.AddBuildingToPlanScreen("Base", KitDirtTileConfig.ID, tiles, TileConfig.ID);
            foreach (var d in Design.All)
            {
                if (!TUNING.BUILDINGS.PLANSUBCATEGORYSORTING.TryGetValue(d.Relative, out var sub))
                    sub = "uncategorized";
                TUNING.BUILDINGS.PLANSUBCATEGORYSORTING[d.Id] = sub;
                ModUtil.AddBuildingToPlanScreen(d.Category, d.Id, sub);
            }
        }
    }

    // 原版根据端口列出必接水管。这两种建筑可以只靠瓶装水运行。
    [HarmonyPatch(typeof(Building), nameof(Building.CollectRequirementDescriptors))]
    internal static class SupplyRequirement
    {
        private static readonly string StationId = Design.For(Kind.HydroBattery).Id;
        private static readonly string GreenhouseId = Design.For(Kind.AlgaeGreenhouse).Id;

        private static void Postfix(BuildingDef def, List<Descriptor> descs)
        {
            if (def.PrefabID == GreenhouseId)
            {
                descs.RemoveAll(d => d.text == (string)STRINGS.UI.BUILDINGEFFECTS.REQUIRESLIQUIDINPUT ||
                    d.text == (string)STRINGS.UI.BUILDINGEFFECTS.REQUIRESLIQUIDOUTPUT);
                return;
            }
            if (def.PrefabID != StationId) return;
            int index = descs.FindLastIndex(d => d.text == (string)STRINGS.UI.BUILDINGEFFECTS.REQUIRESLIQUIDINPUT);
            if (index >= 0)
                descs[index] = new Descriptor(T("HydroWater"), T("HydroSupply"), Descriptor.DescriptorType.Requirement, false);
        }
    }

    // 游戏按类型发现建筑。只使用已加载的动画引用，每一项分别注册独立的建筑与存档 ID。
    public abstract class KitConfig : IBuildingConfig
    {
        private readonly Design design;
        protected KitConfig(Kind kind) { design = Design.For(kind); }

        // 过热温度为基础摄氏度，材料修正交给原版 Overheatable。旧设备沿用原配方。
        private static (float kg, float seconds, bool refined, float overheat) Construction(Design design)
        {
            if (design.Purifier) return (100, 15, false, 75);
            switch (design.Kind)
            {
                case Kind.PressureVent: return (100, 15, true, 0);
                case Kind.GasIntake:
                case Kind.IndoorUnit: return (100, 20, false, 75);
                case Kind.FloorUnit: return (150, 30, false, 75);
                case Kind.OutdoorUnit: return (200, 30, true, 125);
                case Kind.AlgaeGreenhouse:
                case Kind.WaterPurifier: return (200, 30, false, 75);
                default: return (50, 5, false, 0);
            }
        }

        public override BuildingDef CreateBuildingDef()
        {
            var d = design;
            var cost = Construction(d);
            var materials = cost.refined ? TUNING.MATERIALS.REFINED_METALS : TUNING.MATERIALS.RAW_METALS;
            var def = BuildingTemplates.CreateBuildingDef(d.Id, d.Width, d.Height, d.Animation,
                50, cost.seconds, new[] { cost.kg }, materials, 1600f, d.Placement,
                d.Group == Module.Art ? new EffectorValues(d.Light ? 10 : 20, 4) : new EffectorValues(0, 0),
                new EffectorValues(0, 0), 0.2f);
            def.ShowInBuildMenu = Modules.Current.Enabled(d.Group);
            def.Floodable = def.Overheatable = cost.overheat > 0;
            if (def.Overheatable) def.OverheatTemperature = cost.overheat + 273.15f;
            def.AudioCategory = "Metal";
            def.UtilityInputOffset = CellOffset.none;
            def.UtilityOutputOffset = CellOffset.none;
            if (d.Light || d.Group == Module.Resources)
                def.LogicInputPorts = LogicOperationalController.CreateSingleInputPortList(
                    d.Kind == Kind.WaterPurifier ? new CellOffset(1, 0) : CellOffset.none);
            if (d.Purifier)
            {
                def.RequiresPowerInput = true;
                def.PowerInputOffset = CellOffset.none;
                def.EnergyConsumptionWhenActive = d.GasConverter ? 0f : AirPurifier.LowWatts;
            }
            switch (d.Kind)
            {
                case Kind.WaterPurifier:
                    def.RequiresPowerInput = true;
                    def.PowerInputOffset = CellOffset.none;
                    // 无菌水和浓盐水允许无电通过，按来液设置实际功率。
                    def.EnergyConsumptionWhenActive = 0f;
                    def.InputConduitType = def.OutputConduitType = ConduitType.Liquid;
                    def.UtilityInputOffset = new CellOffset(0, 1);
                    def.UtilityOutputOffset = new CellOffset(1, 1);
                    def.ViewMode = OverlayModes.LiquidConduits.ID;
                    GeneratedBuildings.RegisterWithOverlay(OverlayScreen.LiquidVentIDs, d.Id);
                    break;
                case Kind.PressureVent:
                case Kind.GasIntake:
                    def.RequiresPowerInput = true;
                    def.PowerInputOffset = CellOffset.none;
                    // 普通排气为 0 W 时，原版需求面板会回退读取建筑定义的额定功率。
                    def.EnergyConsumptionWhenActive = d.Kind == Kind.PressureVent ? 0f : GasPort.IntakeWatts;
                    if (d.Kind == Kind.PressureVent) def.InputConduitType = ConduitType.Gas;
                    else def.OutputConduitType = ConduitType.Gas;
                    def.ViewMode = OverlayModes.GasConduits.ID;
                    GeneratedBuildings.RegisterWithOverlay(OverlayScreen.GasVentIDs, d.Id);
                    break;
                case Kind.IndoorUnit:
                case Kind.FloorUnit:
                    def.RequiresPowerInput = true;
                    def.PowerInputOffset = CellOffset.none;
                    def.EnergyConsumptionWhenActive = d.Kind == Kind.FloorUnit ? 360f : 240f;
                    break;
                case Kind.Power:
                    def.RequiresPowerOutput = true;
                    def.GeneratorWattageRating = 40000f;
                    def.GeneratorBaseCapacity = 40000f;
                    def.PowerOutputOffset = CellOffset.none;
                    break;
                case Kind.GasSource: def.OutputConduitType = ConduitType.Gas; break;
                case Kind.LiquidSource: def.OutputConduitType = ConduitType.Liquid; break;
                case Kind.Rail: def.OutputConduitType = ConduitType.Solid; break;
                case Kind.GasSink: def.InputConduitType = ConduitType.Gas; break;
                case Kind.LiquidSink: def.InputConduitType = ConduitType.Liquid; break;
                case Kind.RailSink: def.InputConduitType = ConduitType.Solid; break;
                case Kind.Radbolt:
                    def.UseHighEnergyParticleOutputPort = true;
                    def.HighEnergyParticleOutputOffset = new CellOffset(0, 1);
                    break;
                case Kind.GlowTile:
                    BuildingTemplates.CreateFoundationTileDef(def);
                    def.Entombable = false;
                    def.UseStructureTemperature = false;
                    def.SceneLayer = Grid.SceneLayer.TileMain;
                    def.DragBuild = true;
                    break;
                case Kind.Wall:
                    def.ObjectLayer = ObjectLayer.Backwall;
                    def.SceneLayer = Grid.SceneLayer.Backwall;
                    def.Entombable = false;
                    def.DragBuild = true;
                    break;
            }
            return def;
        }

        public override void ConfigureBuildingTemplate(GameObject go, Tag prefab_tag)
        {
            // 可选供电设备不能因缺电被原版停机。
            if (design.GasConverter || design.Kind == Kind.PressureVent || design.Kind == Kind.WaterPurifier)
                go.AddOrGet<NonEssentialEnergyConsumer>();
            switch (design.Kind)
            {
                case Kind.Feeder: new CreatureFeederConfig().ConfigureBuildingTemplate(go, prefab_tag); break;
                case Kind.Fish: new FishFeederConfig().ConfigureBuildingTemplate(go, prefab_tag); break;
                case Kind.Display:
                    new ItemPedestalConfig().ConfigureBuildingTemplate(go, prefab_tag);
                    go.GetComponent<SingleEntityReceptacle>().occupyingObjectRelativePosition = new Vector3(0, .26f, -1f);
                    break;
                case Kind.GlowTile:
                    var tile = go.AddOrGet<SimCellOccupier>();
                    tile.doReplaceElement = true;
                    tile.notifyOnMelt = true;
                    break;
            }
        }

        public override void ConfigurePost(BuildingDef def)
        {
            // 原版在所有动物注册后才生成饲料筛选表，缺少该步骤会使建筑详情界面报错。
            if (design.Kind == Kind.Feeder) new CreatureFeederConfig().ConfigurePost(def);
            if (design.Kind == Kind.Fish) new FishFeederConfig().ConfigurePost(def);
        }

        public override void DoPostConfigureComplete(GameObject go)
        {
            if (design.Kind == Kind.GasSink || design.Kind == Kind.LiquidSink)
            {
                // 原版按输入端口自动添加消费者，会绕过停机开关并写入不存在的仓储。
                // 和管桥一样移除这对组件，由 KitDevice.Fluid 独占管道取料。
                UnityEngine.Object.DestroyImmediate(go.GetComponent<RequireInputs>());
                UnityEngine.Object.DestroyImmediate(go.GetComponent<ConduitConsumer>());
            }
            if (design.Group == Module.Resources || design.Light) go.AddOrGet<LogicOperationalController>();
            if (design.GasPort)
            {
                GasPort.Configure(go, design.Kind == Kind.GasIntake);
                return;
            }
            if (design.Purifier)
            {
                if (design.GasConverter)
                    go.GetComponent<RequireInputs>().RequiresPower = false;
                else
                {
                    go.AddOrGet<EnergyConsumer>();
                    go.AddOrGet<CopyBuildingSettings>();
                }
                go.AddOrGet<RangeVisualizer>();
                go.AddOrGet<AirPurifier>().Model = design.Kind;
                return;
            }
            if (design.SplitUnit)
            {
                if (design.Indoor)
                {
                    go.AddOrGet<EnergyConsumer>();
                    // 允许原版复制工具跨机型复制温度和模式。
                    go.AddOrGet<CopyBuildingSettings>().copyGroupTag = new Tag("OniKitIndoorUnit");
                }
                go.AddOrGet<SplitAir>().Indoor = design.Indoor;
                return;
            }
            if (design.Kind == Kind.Power) go.AddOrGet<Generator>();
            if (design.Kind == Kind.Feeder) new CreatureFeederConfig().DoPostConfigureComplete(go);
            if (design.Kind == Kind.Fish) new FishFeederConfig().DoPostConfigureComplete(go);
            if (design.Inventory) StockCatalog.Configure(go, design);
            if (design.Light)
            {
                var lamp = go.AddOrGet<Light2D>();
                lamp.autoRespondToOperational = false;
                lamp.drawOverlay = true;
                lamp.shape = LightShape.Circle;
                lamp.Range = 5f;
                lamp.Lux = 0;
                lamp.FalloffRate = 0.5f;
                lamp.Color = lamp.overlayColour = Color.white;
            }
            var device = go.AddOrGet<KitDevice>();
            device.Kind = design.Kind;
            if (design.Kind == Kind.Display) return;
            go.AddOrGet<CopyBuildingSettings>();
            if (design.Source)
                go.AddOrGet<Filterable>().filterElementState = design.Kind == Kind.GasSource
                    ? Filterable.ElementState.Gas : Filterable.ElementState.Liquid;
            if (design.Kind == Kind.Radbolt) go.AddOrGet<KitDirection>();
            if ((design.HasChoice && !design.Source) || design.Group == Module.Art)
                go.AddOrGet<KitChoice>();
        }
    }
    public sealed class PressureVentConfig : KitConfig { public PressureVentConfig() : base(Kind.PressureVent) { } }
    public sealed class GasIntakeConfig : KitConfig { public GasIntakeConfig() : base(Kind.GasIntake) { } }
    public sealed class AirPurifierConfig : KitConfig { public AirPurifierConfig() : base(Kind.AirPurifier) { } }
    public sealed class CarbonPurifierConfig : KitConfig { public CarbonPurifierConfig() : base(Kind.CarbonPurifier) { } }
    public sealed class ChlorinePurifierConfig : KitConfig { public ChlorinePurifierConfig() : base(Kind.ChlorinePurifier) { } }
    public sealed class OxygenPurifierConfig : KitConfig { public OxygenPurifierConfig() : base(Kind.OxygenPurifier) { } }
    public sealed class NaturalGasPurifierConfig : KitConfig { public NaturalGasPurifierConfig() : base(Kind.NaturalGasPurifier) { } }
    public sealed class HydrogenPurifierConfig : KitConfig { public HydrogenPurifierConfig() : base(Kind.HydrogenPurifier) { } }
    public sealed class KitWaterPurifierConfig : KitConfig
    {
        public KitWaterPurifierConfig() : base(Kind.WaterPurifier) { }

        private static void AddWastePort(GameObject go)
        {
            go.AddOrGet<ConduitSecondaryOutput>().portInfo =
                new ConduitPortInfo(ConduitType.Liquid, new CellOffset(1, 0));
        }

        public override void DoPostConfigurePreview(BuildingDef def, GameObject go) => AddWastePort(go);
        public override void DoPostConfigureUnderConstruction(GameObject go) => AddWastePort(go);

        public override void DoPostConfigureComplete(GameObject go)
        {
            AddWastePort(go);
            go.AddOrGet<LogicOperationalController>();
            // 自行按来液判定供电需求，并按两个出口的余量取水。
            UnityEngine.Object.DestroyImmediate(go.GetComponent<ConduitConsumer>());
            var requirements = go.GetComponent<RequireInputs>();
            requirements.RequiresInputConduit = false;
            requirements.RequiresPower = false;
            go.GetComponent<RequireOutputs>().ignoreFullPipe = true;
            go.AddOrGet<DualWaterPurifier>();
            go.GetComponent<KPrefabID>().AddTag(GameTags.OverlayBehindConduits);
        }
    }
    public sealed class IndoorUnitConfig : KitConfig { public IndoorUnitConfig() : base(Kind.IndoorUnit) { } }
    public sealed class FloorUnitConfig : KitConfig { public FloorUnitConfig() : base(Kind.FloorUnit) { } }
    public sealed class OutdoorUnitConfig : KitConfig { public OutdoorUnitConfig() : base(Kind.OutdoorUnit) { } }
    public sealed class KitLumberConfig : KitConfig { public KitLumberConfig() : base(Kind.Lumber) { } }
    public sealed class KitHeaterConfig : KitConfig { public KitHeaterConfig() : base(Kind.Heater) { } }
    public sealed class KitMedicineConfig : KitConfig { public KitMedicineConfig() : base(Kind.Medicine) { } }
    public sealed class KitWardrobeConfig : KitConfig { public KitWardrobeConfig() : base(Kind.Wardrobe) { } }
    public sealed class KitBottleBinConfig : KitConfig { public KitBottleBinConfig() : base(Kind.BottleBin) { } }
    public sealed class KitCanisterBinConfig : KitConfig { public KitCanisterBinConfig() : base(Kind.CanisterBin) { } }
    public sealed class KitDisplayConfig : KitConfig { public KitDisplayConfig() : base(Kind.Display) { } }
    public sealed class KitPowerConfig : KitConfig { public KitPowerConfig() : base(Kind.Power) { } }
    public sealed class KitGasSourceConfig : KitConfig { public KitGasSourceConfig() : base(Kind.GasSource) { } }
    public sealed class KitLiquidSourceConfig : KitConfig { public KitLiquidSourceConfig() : base(Kind.LiquidSource) { } }
    public sealed class KitStockConfig : KitConfig { public KitStockConfig() : base(Kind.Stock) { } }
    public sealed class KitFridgeConfig : KitConfig { public KitFridgeConfig() : base(Kind.Fridge) { } }
    public sealed class KitFeederConfig : KitConfig { public KitFeederConfig() : base(Kind.Feeder) { } }
    public sealed class KitFishConfig : KitConfig { public KitFishConfig() : base(Kind.Fish) { } }
    public sealed class KitSeedsConfig : KitConfig { public KitSeedsConfig() : base(Kind.Seeds) { } }
    public sealed class KitRailConfig : KitConfig { public KitRailConfig() : base(Kind.Rail) { } }
    public sealed class KitRadboltConfig : KitConfig { public KitRadboltConfig() : base(Kind.Radbolt) { } }
    public sealed class KitGasSinkConfig : KitConfig { public KitGasSinkConfig() : base(Kind.GasSink) { } }
    public sealed class KitLiquidSinkConfig : KitConfig { public KitLiquidSinkConfig() : base(Kind.LiquidSink) { } }
    public sealed class KitRailSinkConfig : KitConfig { public KitRailSinkConfig() : base(Kind.RailSink) { } }
    public sealed class KitBinConfig : KitConfig { public KitBinConfig() : base(Kind.Bin) { } }
    public sealed class KitCeilingConfig : KitConfig { public KitCeilingConfig() : base(Kind.Ceiling) { } }
    public sealed class KitSconceConfig : KitConfig { public KitSconceConfig() : base(Kind.Sconce) { } }
    public sealed class KitLampConfig : KitConfig { public KitLampConfig() : base(Kind.Lamp) { } }
    public sealed class KitNightConfig : KitConfig { public KitNightConfig() : base(Kind.Night) { } }
    public sealed class KitGrowConfig : KitConfig { public KitGrowConfig() : base(Kind.Grow) { } }
    public sealed class KitGlowTileConfig : KitConfig { public KitGlowTileConfig() : base(Kind.GlowTile) { } }
    public sealed class KitFrameConfig : KitConfig { public KitFrameConfig() : base(Kind.Frame) { } }
    public sealed class KitStatueConfig : KitConfig { public KitStatueConfig() : base(Kind.Statue) { } }
    public sealed class KitWallConfig : KitConfig { public KitWallConfig() : base(Kind.Wall) { } }
    public sealed class KitMoodConfig : KitConfig { public KitMoodConfig() : base(Kind.Mood) { } }
}
