using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using static OniKit.I18n;

namespace OniKit
{
    internal static class StockCatalog
    {
        internal static void Configure(GameObject go, Design design)
        {
            if (!design.Feeder)
            {
                var store = go.AddOrGet<Storage>();
                store.capacityKg = 100000f;
                store.showInUI = true;
                store.allowItemRemoval = true;
                store.SetDefaultStoredItemModifiers(Storage.StandardInsulatedStorage);
                store.storageFilters = new List<Tag>(TUNING.STORAGEFILTERS.NOT_EDIBLE_SOLIDS);
                store.storageFilters.AddRange(new[] { GameTags.Edible, GameTags.Seed, GameTags.Egg,
                    GameTags.Medicine, GameTags.Clothes, GameTags.Suit, GameTags.Other });
            }
            foreach (var store in go.GetComponents<Storage>())
            {
                store.allowSettingOnlyFetchMarkedItems = false;
                store.allowUIItemRemoval = true;
            }
            if (!design.SelectStock) return;
            // 保留原生喂食器对上下储物格的绑定。取消选择只影响下一次补货。
            var filter = go.AddOrGet<TreeFilterable>();
            filter.dropIncorrectOnFilterChange = false;
            filter.autoSelectStoredOnLoad = false;
            filter.filterByStorageCategoriesOnSpawn = false;
            filter.preventAutoAddOnDiscovery = true;
            filter.tintOnNoFiltersSet = false;
            filter.showUserMenu = true;
            filter.copySettingsEnabled = true;
            filter.allResourceFilterLabelString = T("AllStock");
            filter.uiHeight = TreeFilterable.UISideScreenHeight.Tall;
        }

        internal static float StableTemperature(float value, float low, float high)
        {
            float margin = System.Math.Min(1f, (high - low) / 2f);
            if (value >= high) return high - margin;
            if (value <= low) return low + margin;
            return value;
        }

        internal static float Temperature(Element element) => StableTemperature(element.defaultValues.temperature,
            System.Math.Max(Sim.MinTemperature, element.lowTemp), System.Math.Min(Sim.MaxTemperature, element.highTemp));

        internal static HashSet<Tag> DietTags(Storage store)
        {
            // 喂食器的过滤表是可投喂的动物 ID。物资种类要从各自的固体食谱展开。
            var tags = new HashSet<Tag>();
            if (store.storageFilters == null || DietManager.Instance == null) return tags;
            foreach (var species in store.storageFilters)
            {
                var animal = Assets.TryGetPrefab(species);
                var diet = animal != null ? DietManager.Instance.GetPrefabDiet(animal) : null;
                if (diet?.solidEdiblesInfo == null) continue;
                foreach (var food in diet.solidEdiblesInfo)
                    tags.UnionWith(food.consumedTags);
            }
            return tags;
        }

        internal static bool Eligible(Kind kind, KPrefabID id, HashSet<Tag> foods)
        {
            if (id == null || !id.PrefabTag.IsValid || id.GetComponent<Pickupable>() == null ||
                id.HasTag(GameTags.BaseMinion) || id.HasTag(GameTags.Creature) || id.HasTag(GameTags.Robot) ||
                id.HasTag(GameTags.Compostable) || id.HasTag(GameTags.Artifact) || id.HasTag(GameTags.Keepsake) ||
                id.HasTag(GameTags.Corpse) || id.HasTag(GameTags.Dead) || id.GetComponent<Brain>() != null ||
                id.GetComponent<Building>() != null || (id.GetComponent<Storage>() != null && !id.HasTag(GameTags.Suit)))
                return false;
            var primary = id.GetComponent<PrimaryElement>();
            if (primary == null || primary.MassPerUnit <= 0 || primary.Element == null || !primary.Element.IsSolid)
                return false;
            var tag = id.PrefabTag;
            if (ElementLoader.elementTagTable.TryGetValue(tag, out var element) &&
                (element.substance == null || !element.IsSolid || element.hardness >= 255 ||
                 element.id == SimHashes.Creature || element.id == SimHashes.Unobtanium || element.id == SimHashes.Void))
                return false;
            bool medicine = id.HasTag(GameTags.Medicine) || id.HasTag(GameTags.MedicalSupplies);
            switch (kind)
            {
                case Kind.Lumber: return tag == WoodLogConfig.ID;
                case Kind.Fridge: return id.GetComponent<Edible>()?.FoodInfo?.CaloriesPerUnit > 0;
                case Kind.Seeds: return id.HasTag(GameTags.Seed) || id.HasTag(GameTags.Egg);
                case Kind.Medicine: return medicine;
                case Kind.Wardrobe: return id.HasTag(GameTags.Clothes) || id.HasTag(GameTags.Suit);
                case Kind.Feeder:
                case Kind.Fish:
                    return foods != null && (foods.Contains(tag) || foods.Overlaps(id.Tags));
                case Kind.Stock:
                    return !id.HasTag(GameTags.Seed) && !id.HasTag(GameTags.Egg) && !medicine
                        && !id.HasTag(GameTags.Clothes) && !id.HasTag(GameTags.Suit) && id.GetComponent<Edible>() == null;
                default: return false;
            }
        }

        private static Tag Category(KPrefabID id)
        {
            if (ElementLoader.elementTagTable.TryGetValue(id.PrefabTag, out var element) &&
                element.materialCategory.IsValid) return element.materialCategory;
            if (id.HasTag(GameTags.Egg)) return GameTags.Egg;
            if (id.HasTag(GameTags.Seed)) return GameTags.Seed;
            if (id.HasTag(GameTags.MedicalSupplies)) return GameTags.MedicalSupplies;
            if (id.HasTag(GameTags.Medicine)) return GameTags.Medicine;
            if (id.HasTag(GameTags.Suit)) return GameTags.Suit;
            if (id.HasTag(GameTags.Clothes)) return GameTags.Clothes;
            if (id.HasTag(GameTags.Edible)) return GameTags.Edible;
            if (id.HasTag(GameTags.IndustrialIngredient)) return GameTags.IndustrialIngredient;
            foreach (var group in GameTags.MaterialCategories)
                if (id.HasTag(group)) return group;
            return GameTags.Other;
        }

        // 打开面板时再读取预制体，兼容晚于 OniKit 注册的模组物品。
        internal static IEnumerable<IGrouping<Tag, KPrefabID>> Groups(Kind kind, Storage store, TreeFilterable filter)
        {
            var foods = Design.For(kind).Feeder ? DietTags(store) : null;
            return Assets.Prefabs.Where(id => Eligible(kind, id, foods) && !filter.ForbiddenTags.Contains(id.PrefabTag))
                .GroupBy(Category).OrderBy(group => group.Key.ProperNameStripLink());
        }
    }

    // 喂食器保留动物进食及鱼食投放组件，自动补货时不再从殖民地发布搬运任务。
    [HarmonyPatch(typeof(FilteredStorage), "OnFilterChanged")]
    internal static class FeederDelivery
    {
        private static bool Prefix(Storage ___storage) =>
            ___storage == null || ___storage.GetComponent<KitDevice>()?.Design.Feeder != true;
    }

    // 仅替换本模组储物柜的数据来源。复选、搜索、复制设置及存档仍由游戏处理。
    [HarmonyPatch(typeof(TreeFilterableSideScreen), "CreateCategories")]
    internal static class StockRows
    {
        private static bool Prefix(TreeFilterableSideScreen __instance, TreeFilterable ___targetFilterable,
            GameObject ___onlyallowTransportItemsRow, GameObject ___configurationRowsContainer, Storage ___storage,
            UIPool<TreeFilterableSideScreenRow> ___rowPool, GameObject ___rowGroup,
            Dictionary<Tag, TreeFilterableSideScreenRow> ___tagRowMap, ref bool ___visualDirty)
        {
            var kit = ___targetFilterable?.GetComponent<KitDevice>();
            if (kit == null || !kit.Design.SelectStock)
            {
                __instance.GetComponent<StockView>()?.Clear();
                return true;
            }
            foreach (var group in StockCatalog.Groups(kit.Kind, ___storage, ___targetFilterable))
            {
                // OnDiscover 会保留原有行并再次调用 SetTarget。与原版 AddRow 一样，只补缺少的分类。
                if (___tagRowMap.ContainsKey(group.Key)) continue;
                var choices = new Dictionary<Tag, bool>();
                foreach (var item in group.OrderBy(id => id.PrefabTag.ProperNameStripLink()))
                    choices[item.PrefabTag] = ___targetFilterable.ContainsTag(item.PrefabTag);
                var row = ___rowPool.GetFreeElement(___rowGroup, true);
                row.Parent = __instance;
                row.standardCommodity = true;
                ___tagRowMap.Add(group.Key, row);
                row.SetElement(group.Key, false, choices);
                row.transform.SetAsLastSibling();
            }
            __instance.gameObject.AddOrGet<StockView>().Bind(__instance, ___onlyallowTransportItemsRow,
                ___targetFilterable, ___storage, ___tagRowMap, ___rowGroup, ___configurationRowsContainer);
            ___visualDirty = true;
            return false;
        }
    }
}
