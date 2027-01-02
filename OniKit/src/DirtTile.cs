using UnityEngine;
using static OniKit.I18n;

namespace OniKit
{
    public sealed class KitDirtTileConfig : IBuildingConfig
    {
        internal const string ID = "OniKitDirtTile";
        internal const float Mass = 100f;
        internal static Sprite Icon => Def.GetUISprite(SimHashes.Dirt.CreateTag(), "ui", false).first;

        internal static void Localize()
        {
            string prefix = "STRINGS.BUILDINGS.PREFABS." + ID.ToUpperInvariant();
            Strings.Add(prefix + ".NAME", T("DirtTile"));
            Strings.Add(prefix + ".DESC", T("DirtTileDesc"));
            Strings.Add(prefix + ".EFFECT", T("DirtTileEffect"));
        }

        public override BuildingDef CreateBuildingDef()
        {
            var def = BuildingTemplates.CreateBuildingDef(ID, 1, 1, "floor_basic_kanim", 100, 3f,
                new[] { Mass }, new[] { SimHashes.Dirt.ToString() }, 1600f, BuildLocationRule.Tile,
                new EffectorValues(0, 0), TUNING.NOISE_POLLUTION.NONE);
            BuildingTemplates.CreateFoundationTileDef(def);
            def.Floodable = def.Overheatable = def.Entombable = def.UseStructureTemperature = false;
            def.SceneLayer = Grid.SceneLayer.TileMain;
            def.DragBuild = true;
            def.ShowInBuildMenu = Modules.Current.Work;
            def.AddSearchTerms(STRINGS.ELEMENTS.DIRT.NAME);
            return def;
        }

        public override void ConfigureBuildingTemplate(GameObject go, Tag prefab_tag)
        {
            GeneratedBuildings.MakeBuildingAlwaysOperational(go);
            BuildingConfigManager.Instance.IgnoreDefaultKComponent(typeof(RequiresFoundation), prefab_tag);
        }

        public override void DoPostConfigureComplete(GameObject go)
        {
            go.AddOrGet<DirtTile>();
        }
    }

    internal sealed class DirtTile : KMonoBehaviour
    {
        protected override void OnSpawn()
        {
            base.OnSpawn();
            // 只借用地砖的施工流程。直接销毁完工物，避免拆除时再次返还已压成土块的泥土。
            var soil = GetComponent<PrimaryElement>();
            Place(Grid.PosToCell(this), soil.Temperature, soil.DiseaseIdx, soil.DiseaseCount);
            Util.KDestroyGameObject(gameObject);
        }

        internal static void Place(int cell, float temperature, byte disease = byte.MaxValue, int germs = 0)
        {
            SimMessages.ReplaceAndDisplaceElement(cell, SimHashes.Dirt, CellEventLogger.Instance.SimCellOccupierOnSpawn,
                KitDirtTileConfig.Mass, temperature, disease, germs, -1);
        }
    }
}
