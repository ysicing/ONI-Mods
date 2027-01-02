using HarmonyLib;
using UnityEngine;

namespace OniLift
{
    public sealed class StationConfig : IBuildingConfig
    {
        internal const string Id = "OniLiftStation";

        public override BuildingDef CreateBuildingDef()
        {
            var def = BuildingTemplates.CreateBuildingDef(Id, 2, 3, "onilift_station_kanim",
                50, 30f, new[] { 200f }, TUNING.MATERIALS.REFINED_METALS, 1600f,
                BuildLocationRule.Anywhere, new EffectorValues(0, 0), TUNING.NOISE_POLLUTION.NONE, .2f);
            def.AudioCategory = "Metal";
            def.SceneLayer = Grid.SceneLayer.BuildingBack;
            def.Floodable = def.Overheatable = def.Entombable = false;
            def.RequiresPowerInput = true;
            def.PowerInputOffset = CellOffset.none;
            def.EnergyConsumptionWhenActive = Settings.Current.Standby;
            def.LogicInputPorts = LogicOperationalController.CreateSingleInputPortList(new CellOffset(1, 0));
            return def;
        }

        public override void DoPostConfigureComplete(GameObject go)
        {
            go.AddOrGet<LogicOperationalController>();
            go.AddOrGet<EnergyConsumer>();
            // 站台自带踏板，楼板不能横穿贯通的两格竖井。
            var platform = go.AddOrGet<FakeFloorAdder>();
            platform.floorOffsets = new[] { new CellOffset(0, -1), new CellOffset(1, -1) };
            platform.initiallyActive = true;
            go.AddOrGet<LiftStation>();
            var storage = go.AddOrGet<Storage>();
            storage.capacityKg = Mathf.Max(Settings.Current.RepairMetal, Settings.Current.OilMass);
            storage.allowItemRemoval = false;
            storage.showInUI = true;
            storage.SetDefaultStoredItemModifiers(Storage.StandardSealedStorage);
            go.AddOrGet<LiftMaintenance>();
        }
    }

    public sealed class ShaftConfig : IBuildingConfig
    {
        internal const string Id = "OniLiftShaft";

        public override BuildingDef CreateBuildingDef()
        {
            var def = BuildingTemplates.CreateBuildingDef(Id, 2, 1, "onilift_shaft_kanim",
                50, 10f, new[] { 100f }, TUNING.MATERIALS.RAW_METALS, 1600f,
                BuildLocationRule.Anywhere, new EffectorValues(0, 0), TUNING.NOISE_POLLUTION.NONE, .2f);
            def.AudioCategory = "Metal";
            def.SceneLayer = Grid.SceneLayer.BuildingBack;
            def.Floodable = def.Overheatable = def.Entombable = false;
            def.DragBuild = true;
            return def;
        }

        public override void ConfigureBuildingTemplate(GameObject go, Tag prefab_tag)
        {
            GeneratedBuildings.MakeBuildingAlwaysOperational(go);
        }

        public override void DoPostConfigureComplete(GameObject go) => go.AddOrGet<LiftPart>();
    }

    [HarmonyPatch(typeof(GeneratedBuildings), nameof(GeneratedBuildings.LoadGeneratedBuildings))]
    internal static class LiftMenu
    {
        private static void Prefix()
        {
            string section = TUNING.BUILDINGS.PLANSUBCATEGORYSORTING[LadderConfig.ID];
            foreach (string id in new[] { StationConfig.Id, ShaftConfig.Id })
            {
                TUNING.BUILDINGS.PLANSUBCATEGORYSORTING[id] = section;
                ModUtil.AddBuildingToPlanScreen("Base", id, section, LadderConfig.ID);
            }
        }
    }

    [HarmonyPatch(typeof(Database.TechItems), nameof(Database.TechItems.Init))]
    internal static class LiftResearch
    {
        private static void Prefix()
        {
            var tech = Db.Get().Techs.Get("Smelting");
            foreach (string id in new[] { StationConfig.Id, ShaftConfig.Id })
                if (!tech.unlockedItemIDs.Contains(id)) tech.AddUnlockedItemIDs(id);
        }
    }
}
