using HarmonyLib;
using UnityEngine;

namespace OniKit
{
    public sealed class WildPlanterConfig : KitConfig
    {
        public WildPlanterConfig() : base(Kind.WildPlanter) { }

        public override BuildingDef CreateBuildingDef()
        {
            var d = Design.For(Kind.WildPlanter);
            var def = BuildingTemplates.CreateBuildingDef(d.Id, d.Width, d.Height, d.Animation,
                50, 3f, new[] { 10f }, new[] { SimHashes.Dirt.ToString() }, 1600f, d.Placement,
                new EffectorValues(0, 0), TUNING.NOISE_POLLUTION.NONE);
            def.ShowInBuildMenu = Modules.Current.Enabled(d.Group);
            def.Floodable = def.Overheatable = false;
            def.PermittedRotations = PermittedRotations.FlipV;
            return def;
        }

        public override void ConfigureBuildingTemplate(GameObject go, Tag prefab_tag)
        {
            GeneratedBuildings.MakeBuildingAlwaysOperational(go);
            BuildingTemplates.CreateDefaultStorage(go, false).SetDefaultStoredItemModifiers(Storage.StandardSealedStorage);
            var plot = go.AddOrGet<WildPlanter>();
            plot.occupyingObjectRelativePosition = Vector3.zero;
            plot.plantLayer = Grid.SceneLayer.BuildingFront;
            plot.AddDepositTag(GameTags.CropSeed);
            plot.AddDepositTag(GameTags.DecorSeed);
            plot.AddDepositTag(GameTags.WaterSeed);
            plot.SetFertilizationFlags(false, false);
            go.AddOrGet<CopyBuildingSettings>();
        }

        public override void DoPostConfigureComplete(GameObject go)
        {
            FarmTileConfig.SetUpFarmPlotTags(go);
        }
    }

    public sealed class WildPlanter : PlantablePlot
    {
        protected override void OnPrefabInit()
        {
            base.OnPrefabInit();
            // 原版不会把筛选委托从建筑预制体复制给实例，读档和新建时都要注册。
            AddAdditionalCriteria(SupportsSeed);
        }

        private bool SupportsSeed(GameObject candidate)
        {
            var seed = candidate.GetComponent<PlantableSeed>();
            return seed != null && !seed.requireBackWallPlantable && FarmTileConfig.ForbiddenTags(candidate) &&
                (seed.Direction == Direction || seed.Direction == ReceptacleDirection.Any) &&
                Assets.GetPrefab(seed.PlantID) != null && Assets.GetPrefab(seed.PreviewID) != null;
        }

        public override void SetPreview(Tag entityTag, bool solid = false)
        {
            // 盒子本身已占据建筑层，不能让原版的实体预览覆盖盒子。
            base.SetPreview(entityTag, false);
        }

        private bool CanPlant(PlantableSeed seed)
        {
            int cell = Grid.PosToCell(this);
            int world = this.GetMyWorldId();
            int support = Direction == ReceptacleDirection.Bottom ? Grid.CellAbove(cell) : Grid.CellBelow(cell);
            if (!Grid.IsValidCellInWorld(support, world) || !Grid.Solid[support]) return false;
            if (seed.replantGroundTag.IsValid && !Grid.Element[support].HasTag(seed.replantGroundTag)) return false;

            // 原版野生播种禁止人工地砖。仅在此处允许地砖，仍按植株的真实占地复查送种期间的变化。
            var plant = Assets.GetPrefab(seed.PlantID);
            var roots = plant.GetComponent<UprootedMonitor>();
            if (roots != null && !roots.IsSuitableFoundation(cell)) return false;
            var area = plant.GetComponent<OccupyArea>();
            if (area == null) return false;
            foreach (var offset in area.OccupiedCellsOffsets)
            {
                int target = Grid.OffsetCell(cell, offset);
                if (!Grid.IsValidCellInWorld(target, world) || Grid.Solid[target] ||
                    Grid.Objects[target, (int)ObjectLayer.Plants] != null) return false;
                var building = Grid.Objects[target, (int)ObjectLayer.Building];
                if (building != null && building != gameObject) return false;
            }
            return true;
        }

        protected override void OnDepositObject(GameObject depositedObject)
        {
            CancelActiveRequest();
            var pickup = depositedObject.GetComponent<Pickupable>();
            if (storage.items.Contains(depositedObject)) storage.Drop(depositedObject);
            if (pickup == null || pickup.TotalAmount < 1f || !SupportsSeed(depositedObject) ||
                !CanPlant(depositedObject.GetComponent<PlantableSeed>())) return;

            // 复用原版种子变异与生成逻辑，不把植株登记为盒内作物，保留野生状态。
            var plant = SpawnOccupyingObject(depositedObject);
            if (plant == null) return;
            Util.KDestroyGameObject(pickup.TakeUnit(1f).gameObject);
            Util.KDestroyGameObject(gameObject);
        }
    }

    [HarmonyPatch(typeof(EntityPreview), "ValidTest")]
    internal static class WildPlanterPreview
    {
        // 只允许预览与自己的盒子重叠，其他格仍由游戏检查并监听占用变化。
        private static void Postfix(int cell, object data, ref bool __result)
        {
            if (__result || !(data is EntityPreview preview) || preview.objectLayer != ObjectLayer.Building ||
                !Grid.IsValidCell(cell) || Grid.Solid[cell]) return;
            var parent = preview.transform.parent;
            if (parent != null && Grid.Objects[cell, (int)ObjectLayer.Building] == parent.gameObject &&
                parent.GetComponent<WildPlanter>() != null) __result = true;
        }
    }
}
