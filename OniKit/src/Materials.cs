using System.Collections.Generic;
using UnityEngine;

namespace OniKit
{
    internal static class Materials
    {
        internal static bool Movable(Pickupable item)
        {
            if (item == null || !item.gameObject.activeInHierarchy || item.storage != null ||
                item.ReservedAmount > 0 || item.IsEntombed || item.GetComponent<Brain>() != null ||
                item.GetComponent<Building>() != null || item.GetComponent<PrimaryElement>() == null)
                return false;
            var id = item.GetComponent<KPrefabID>();
            return id != null && !id.HasTag(GameTags.Stored) && !id.HasTag(GameTags.StoredPrivate)
                && !id.HasTag(GameTags.BaseMinion) && !id.HasTag(GameTags.Creature)
                && !id.HasTag(GameTags.Egg) && !id.HasTag(GameTags.Corpse);
        }

        internal static IEnumerable<Pickupable> At(int cell)
        {
            var first = Grid.Objects[cell, (int)ObjectLayer.Pickupables];
            if (first == null) yield break;
            var item = first.GetComponent<Pickupable>();
            if (item == null) yield break;
            for (var node = item.objectLayerListItem; node != null; node = node.nextItem)
                if (Movable(node.pickupable) && Grid.PosToCell(node.gameObject) == cell)
                    yield return node.pickupable;
        }

        // 黑洞可搬运这些物资，但不能连同容器内部的物品或独有藏品一起删除。
        internal static bool Disposable(Pickupable item)
        {
            var id = item.GetComponent<KPrefabID>();
            return item.GetComponent<Storage>() == null && !id.HasTag(GameTags.Robot) &&
                !id.HasTag(GameTags.Artifact) && !id.HasTag(GameTags.Keepsake) && !id.HasTag(GameTags.Dead);
        }

        internal static void Move(Pickupable item, int cell)
        {
            item.transform.SetPosition(Grid.CellToPosCBC(cell, Grid.SceneLayer.Ore));
            item.UpdateCachedCell(cell);
        }

        internal static bool CanPour(Pickupable item, int cell)
        {
            if (item.GetComponent<SubstanceChunk>() == null) return false;
            var primary = item.GetComponent<PrimaryElement>();
            return primary.Mass > 0 && (primary.Element.IsLiquid || primary.Element.IsGas)
                && (Grid.Element[cell].IsVacuum || Grid.Element[cell].id == primary.ElementID);
        }

        internal static void Pour(Pickupable item, int cell)
        {
            var p = item.GetComponent<PrimaryElement>();
            SimMessages.AddRemoveSubstance(cell, p.ElementID, CellEventLogger.Instance.Dumpable,
                p.Mass, p.Temperature, p.DiseaseIdx, p.DiseaseCount, false, -1);
            Util.KDestroyGameObject(item.gameObject);
        }
    }

    internal sealed class LastMove
    {
        private readonly List<(Pickupable item, int from, float mass, int to)> items =
            new List<(Pickupable, int, float, int)>();
        private int world;
        internal bool Available => items.Count > 0 && world == ClusterManager.Instance.activeWorldId;

        internal void Clear() => items.Clear();

        internal void Move(Pickupable item, int from, int to)
        {
            world = ClusterManager.Instance.activeWorldId;
            items.Add((item, from, item.TotalAmount, to));
            Materials.Move(item, to);
        }

        internal int Restore(Selection area)
        {
            int count = 0;
            foreach (var record in items)
            {
                var item = record.item;
                // 已合堆、被拿走或已被任务预留的物品不再属于这次搬运。
                if (Materials.Movable(item) && Grid.PosToCell(item.gameObject) == record.to &&
                    item.TotalAmount == record.mass && area.Open(record.from))
                {
                    Materials.Move(item, record.from);
                    count++;
                }
            }
            Clear();
            return count;
        }
    }
}
