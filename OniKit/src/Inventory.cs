using System.Collections.Generic;
using UnityEngine;

namespace OniKit
{
    public sealed partial class KitDevice
    {
        private TreeFilterable inventory;
        private readonly List<Tag> supplies = new List<Tag>();
        private int cursor;
        private HashSet<Tag> foods;

        private void InitInventory()
        {
            if (Kind == Kind.Lumber) supplies.Add(WoodLogConfig.ID);
            else
            {
                inventory = GetComponent<TreeFilterable>();
                storage = inventory.GetFilterStorage() ?? storage;
                if (Design.Feeder) foods = StockCatalog.DietTags(storage);
                // 旧版用 Product 保存单选。只迁移已运行的配方，避免旧空柜开始造钢。
                if (Running && !string.IsNullOrEmpty(Product) && inventory.AcceptedTags.Count == 0)
                    inventory.AddTagToFilter(new Tag(Product));
                Product = "";
                inventory.OnFilterChanged += RefreshSupplies;
                RefreshSupplies(inventory.AcceptedTags);
            }
            Running = true;
        }

        private void RefreshSupplies(HashSet<Tag> selected)
        {
            supplies.Clear();
            supplies.AddRange(selected);
            cursor = 0;
        }

        private void Refill()
        {
            if (storage == null || supplies.Count == 0) return;
            // 全选数百种物资时轮流补货，限制单个模拟帧内的实例化开销。
            int created = 0;
            int checks = Mathf.Min(24, supplies.Count);
            for (int i = 0; i < checks && created < 6; i++)
            {
                if (cursor >= supplies.Count) cursor = 0;
                var tag = supplies[cursor++];
                if (TrySupply(tag)) created++;
            }
        }

        internal static bool CountByUnit(Kind kind, Tag tag)
        {
            if (ElementLoader.elementTagTable.ContainsKey(tag)) return false;
            return kind == Kind.Seeds || kind == Kind.Medicine || kind == Kind.Wardrobe ||
                kind == Kind.Fridge || Assets.IsTagCountable(tag);
        }

        private bool TrySupply(Tag tag)
        {
            var prefab = Assets.TryGetPrefab(tag);
            if (prefab == null || !StockCatalog.Eligible(Kind, prefab.GetComponent<KPrefabID>(), foods)) return false;
            var primary = prefab.GetComponent<PrimaryElement>();
            bool ore = ElementLoader.elementTagTable.TryGetValue(tag, out var element);
            bool single = Kind == Kind.Wardrobe || prefab.HasTag(GameTags.Egg) || prefab.GetComponent<Equippable>() != null;
            bool pieces = CountByUnit(Kind, tag);
            float target = pieces ? Modules.Current.StockUnits : Modules.Current.StockKg;
            float mass = pieces ? primary.MassPerUnit : 1f;
            float stored = pieces ? storage.GetUnitsAvailable(tag) : storage.GetMassAvailable(tag);
            if (stored >= target) return false;
            float need = Deficit(target, stored, (storage.capacityKg - storage.MassStored()) / mass);
            if (pieces && Kind != Kind.Fridge) need = Mathf.Floor(need);
            if (single) need = Mathf.Min(need, 1f);
            if (need < .001f) return false;
            if (ore)
            {
                storage.AddOre(element.id, need * mass, StockCatalog.Temperature(element), byte.MaxValue, 0, false, false);
            }
            else
            {
                // 预制物品沿用游戏或物品模组提供的初温。装备和蛋每件独立生成。
                var obj = GameUtil.KInstantiate(prefab, transform.GetPosition(), Grid.SceneLayer.Ore);
                obj.GetComponent<PrimaryElement>().Mass = need * mass;
                obj.SetActive(true);
                storage.Store(obj, true, false, false, false);
            }
            return true;
        }
    }
}
