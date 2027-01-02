using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using static OniFlora.I18n;

namespace OniFlora
{
    internal enum Species
    {
        DawnBloom, OxygenPod, RescueBloom, CarbonLily, SunTwin, MoonTwin, RoamingMoss,
        WaterLily, OxygenGrass, SaltAlgae, GermMoss, CloudBloom
    }

    public sealed class DawnBloomConfig : IMultiEntityConfig
    {
        internal const string Id = "OniFloraDawnBloom";
        internal static string IdFor(Species kind) => "OniFlora" + kind;
        internal static string NameOf(Species kind) => T(kind == Species.DawnBloom ? "Name" : kind.ToString());
        internal static string Description(Species kind)
        {
            var s = Settings.Current;
            switch (kind)
            {
                case Species.DawnBloom: return T("PlantDesc");
                case Species.OxygenPod: return T("OxygenPodDesc", s.PodStoreAbove, s.PodReleaseBelow,
                    s.PodNightBelow, s.PodMaxPressure);
                case Species.RescueBloom: return T("RescueBloomDesc", s.RescueRadius, s.RescueThreshold,
                    s.RescueRecovery, s.RescueSeconds, s.RescueMass, s.RescueMaxPressure);
                case Species.CarbonLily: return T("CarbonLilyDesc", s.LilyMinCarbon, s.LilyMaxOxygen, s.LilyMaxPressure);
                case Species.CloudBloom: return T("CloudBloomDesc", s.CloudMinCarbon, s.CloudCarbon,
                    s.CloudOxygen, s.CloudMaxPressure);
                case Species.SunTwin: return T("SunTwinDesc", s.UnpairedPercent, s.LowCarbonPercent, s.SunMaxPressure);
                case Species.MoonTwin: return T("MoonTwinDesc", s.UnpairedPercent);
                case Species.RoamingMoss: return T("RoamingMossDesc", s.MossSpreadBelow, s.MossLimit,
                    s.MossRestAbove, s.MossMaxPressure, s.SpreadSeconds);
                case Species.WaterLily: return T("WaterLilyDesc", s.CleanMinimum, s.CleanYield);
                case Species.OxygenGrass: return T("OxygenGrassDesc", s.GrassMinimum, s.GrassRate,
                    s.PollutionSeconds, s.GrassMaxPressure);
                case Species.SaltAlgae: return T("SaltAlgaeDesc", s.SaltMinimum, s.SaltPercent, s.BrinePercent);
                case Species.GermMoss: return T("GermMossDesc", s.GermRate, s.NearbyRate, s.DrySeconds);
                default: throw new ArgumentOutOfRangeException(nameof(kind));
            }
        }

        internal static string Care(Species kind)
        {
            var s = Settings.Current;
            if (kind == Species.DawnBloom) return T("Care", s.DawnMinPressure, s.DawnMaxPressure, s.NightReserve);
            if (kind == Species.CloudBloom) return T("CloudCare", s.CloudWater, s.CloudDirt);
            return T(IsAquatic(kind) ? "WaterCare" : "LandCare");
        }

        internal static bool IsAquatic(Species kind) => kind == Species.WaterLily || kind == Species.OxygenGrass
            || kind == Species.SaltAlgae || kind == Species.GermMoss;

        public List<GameObject> CreatePrefabs()
        {
            var result = new List<GameObject>();
            foreach (Species kind in Enum.GetValues(typeof(Species)))
                result.Add(CreatePlant(kind));
            return result;
        }

        private static GameObject CreatePlant(Species kind)
        {
            string id = IdFor(kind);
            string art = "oniflora_" + kind.ToString().ToLowerInvariant();
            int height = kind == Species.CloudBloom ? 3 : kind == Species.WaterLily ? 2 : 1;
            var animation = Assets.GetAnim(art + "_kanim");
            var plant = EntityTemplates.CreatePlacedEntity(id, NameOf(kind), Description(kind), 1f,
                animation, "idle_full", Grid.SceneLayer.BuildingFront, 1, height, default(EffectorValues));
            if (kind == Species.DawnBloom || kind == Species.RescueBloom || kind == Species.CarbonLily
                || kind == Species.SunTwin || kind == Species.RoamingMoss || kind == Species.OxygenGrass
                || kind == Species.CloudBloom)
                plant.AddTag(GameTags.PlantProducesOxygen);
            if (kind == Species.CloudBloom) ConfigureCloud(plant);
            plant.AddTag(GameTags.Plant);
            plant.AddOrGet<OccupyArea>().objectLayers = new[] { ObjectLayer.Building };
            plant.AddOrGet<ReceptacleMonitor>();
            plant.AddOrGet<EntombVulnerable>();
            if (!IsAquatic(kind)) plant.AddOrGet<DrowningMonitor>();
            plant.AddOrGet<Prioritizable>();
            plant.AddOrGet<Uprootable>();
            plant.AddOrGet<FloraGrowth>().Kind = kind;
            if (kind == Species.DawnBloom) plant.AddOrGet<DawnBloom>();
            else plant.AddOrGet<ColonyPlant>().Kind = kind;

            if (EcoGreenhouse.CanPlant(kind))
                plant.GetComponent<KPrefabID>().prefabSpawnFn += EcoGreenhouse.AttachPlant;

            var seed = EntityTemplates.CreateAndRegisterSeedForPlant(plant, null,
                SeedProducer.ProductionType.Hidden, id + "Seed", T("SeedName", NameOf(kind)),
                kind == Species.DawnBloom ? T("SeedDesc") : Care(kind),
                Assets.GetAnim(art + "_seed_kanim"), numberOfSeeds: 1,
                additionalTags: new List<Tag> { GameTags.CropSeed }, domesticatedDescription: Care(kind));
            if (kind == Species.RescueBloom)
            {
                // 不同余量的种子不能合堆，否则分堆时会丢失各自的次数。
                seed.AddOrGet<RescueSeed>();
                seed.GetComponent<Pickupable>().absorbable = false;
            }
            // 种子原点在碰撞圆心，离地 0.25 格。动画以底边为原点，另有约 0.05 格透明留白。
            seed.GetComponent<KBatchedAnimController>().Offset = new Vector3(0f, -.3f, 0f);
            seed.GetComponent<KPrefabID>().prefabSpawnFn += AlignGroundSeed;

            // 支撑检查会在 OnSpawn 立即触发拔除，植株和 SeedProducer 必须先订阅事件。
            plant.AddOrGet<UprootedMonitor>();
            EntityTemplates.CreateAndRegisterPreviewForPlant(seed, id + "_preview", animation, "place", 1, height);
            return plant;
        }

        public void OnPrefabInit(GameObject inst) { }
        public void OnSpawn(GameObject inst) { }

        private static void ConfigureCloud(GameObject plant)
        {
            var s = Settings.Current;
            var t = s.CloudBloomTemperature;
            // 沿用氧齿蕨的耕种任务、农砖库存和缺料监测。多年生植株没有可收割的作物。
            EntityTemplates.ExtendEntityToBasicPlant(plant, (Crop.CropVal)null, t.Freeze + 273.15f,
                t.Minimum + 273.15f, t.Maximum + 273.15f, t.Overheat + 273.15f,
                new[] { SimHashes.CarbonDioxide }, pressure_sensitive: false, can_tinker: false,
                require_solid_tile: false, should_grow_old: false,
                baseTraitId: IdFor(Species.CloudBloom) + "Original", baseTraitName: NameOf(Species.CloudBloom));
            if (s.CloudWater > 0)
                EntityTemplates.ExtendPlantToIrrigated(plant, new PlantElementAbsorber.ConsumeInfo {
                    tag = SimHashes.Water.CreateTag(), massConsumptionRate = s.CloudWater / Constants.SECONDS_PER_CYCLE
                });
            if (s.CloudDirt > 0)
                EntityTemplates.ExtendPlantToFertilizable(plant, new[] { new PlantElementAbsorber.ConsumeInfo {
                    tag = SimHashes.Dirt.CreateTag(), massConsumptionRate = s.CloudDirt / Constants.SECONDS_PER_CYCLE
                } });
        }

        private static void AlignGroundSeed(GameObject seed)
        {
            // 旧存档的探索种子以圆心贴地生成，原版重力不会将已嵌入地面的种子抬起。
            int cell = Grid.PosToCell(seed);
            if (!Grid.IsValidCell(cell) || seed.HasTag(GameTags.Stored)) return;
            int below = Grid.CellBelow(cell);
            if (!Grid.IsValidCell(below) || !Grid.Solid[below]) return;
            float floor = Grid.CellToPosCBC(cell, Grid.SceneLayer.Ore).y;
            float overlap = floor - seed.GetComponent<KCollider2D>().bounds.min.y;
            if (overlap > 0f) seed.transform.SetPosition(seed.transform.position + Vector3.up * overlap);
        }

        internal static void Remove(GameObject plant)
        {
            // 种植箱会在拔除后继续引用旧株，必须在销毁前清理。
            var plot = plant.GetComponent<ReceptacleMonitor>().GetReceptacle();
            if (plot != null && plot.plant == plant.GetComponent<KPrefabID>()) plot.plant = null;
            CreatureHelpers.DeselectCreature(plant);
            Util.KDestroyGameObject(plant);
        }

        internal static bool Suitable(Tag plant, int cell)
        {
            if (!Grid.IsValidCell(cell)) return false;
            var component = Assets.GetPrefab(plant)?.GetComponent<ColonyPlant>();
            if (component != null && component.Kind == Species.CloudBloom)
            {
                if (!Grid.IsCellOffsetValid(cell, 0, 2)) return false;
                for (int y = 0; y < 3; y++)
                {
                    int target = Grid.OffsetCell(cell, 0, y);
                    if (Grid.WorldIdx[target] != Grid.WorldIdx[cell] || !Habitat.Free(target) || !Habitat.Air(target))
                        return false;
                }
                return true;
            }
            if (component == null || !IsAquatic(component.Kind)) return true;
            var liquid = Grid.Element[cell];
            if (!liquid.IsLiquid) return false;
            switch (component.Kind)
            {
                case Species.WaterLily:
                    return liquid.id == SimHashes.DirtyWater && Habitat.Air(Grid.CellAbove(cell));
                case Species.OxygenGrass:
                    return Habitat.Air(Grid.CellAbove(cell));
                case Species.SaltAlgae:
                    return liquid.id == SimHashes.SaltWater || liquid.id == SimHashes.Brine;
                default:
                    return true;
            }
        }
    }

    // 原版播种和野外种植是两条入口，都需要检查目标格。已经种下的植株由模拟逻辑休眠、恢复。
    [HarmonyPatch(typeof(SingleEntityReceptacle), nameof(SingleEntityReceptacle.IsValidEntity))]
    internal static class CheckPlot
    {
        private static void Postfix(SingleEntityReceptacle __instance, GameObject candidate, ref bool __result)
        {
            if (!__result || !(__instance is PlantablePlot) || candidate == null) return;
            var seed = candidate.GetComponent<PlantableSeed>();
            if (seed != null && seed.PlantID.ToString().StartsWith("OniFlora", StringComparison.Ordinal))
                __result = DawnBloomConfig.Suitable(seed.PlantID, Grid.CellAbove(Grid.PosToCell(__instance)));
        }
    }

    [HarmonyPatch(typeof(PlantableSeed), "TestSuitableGround")]
    internal static class CheckWildGround
    {
        private static void Postfix(PlantableSeed __instance, int cell, ref bool __result)
        {
            if (__result && __instance.PlantID.ToString().StartsWith("OniFlora", StringComparison.Ordinal))
                __result = DawnBloomConfig.Suitable(__instance.PlantID, cell);
        }
    }
}
