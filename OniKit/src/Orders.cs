using System;
using System.Collections.Generic;
using UnityEngine;

namespace OniKit
{
    internal static class Orders
    {
        // 同一种材料可占用两个材料栏，必须按合计质量检查，否则同一堆会被计算两次。
        internal static bool CanBuild(Constructable plan, bool creative, bool supply)
        {
            if (plan == null || plan.GetWorker() != null)
                return false;
            var storage = plan.GetComponent<Storage>();
            var building = plan.GetComponent<Building>();
            if (storage == null || building == null) return false;
            // 部分蓝图在材料送达前一直保留 isDiggingRequired 初始值，按实际占地检查。
            foreach (int cell in building.PlacementCells)
            {
                if (!Grid.IsValidCellInWorld(cell, ClusterManager.Instance.activeWorldId) || !Grid.IsVisible(cell) ||
                    Grid.Objects[cell, (int)ObjectLayer.Plants] != null ||
                    (building.Def.ObjectLayer == ObjectLayer.Backwall && BackwallManager.HasBackwall(cell))) return false;
                if (plan.IsReplacementTile)
                {
                    // 替换流程交给游戏处理材料返还与管线重连，候选建筑失效时不强行覆盖。
                    var old = building.Def.GetReplacementCandidate(cell);
                    if (old == null || old == plan.gameObject || old.GetComponent<BuildingComplete>() == null) return false;
                    var removal = old.GetComponent<Deconstructable>();
                    if (removal != null && (removal.GetWorker() != null || removal.IsMarkedForDeconstruction())) return false;
                }
                else if (Grid.Solid[cell]) return false;
            }
            var masses = building.Def.Mass;
            var tags = plan.SelectedElementsTags;
            if (tags == null || tags.Count != masses.Length) return false;
            var missing = new Dictionary<Tag, float>();
            for (int i = 0; i < tags.Count; i++)
            {
                var tag = tags[i];
                if (!missing.ContainsKey(tag)) missing[tag] = -storage.GetMassAvailable(tag);
                missing[tag] += masses[i];
            }
            foreach (var pair in missing)
            {
                if (pair.Value <= 0.0001f) continue;
                if (!creative || !ElementLoader.elementTagTable.TryGetValue(pair.Key, out var element)
                    || !element.IsSolid) return false;
            }
            if (supply)
                foreach (var pair in missing)
                    if (pair.Value > 0.0001f)
                        storage.AddOre(ElementLoader.elementTagTable[pair.Key].id, pair.Value, 295.15f, byte.MaxValue, 0, false, false);
            return true;
        }

        internal static Workable Find(GameObject obj, Selection s)
        {
            switch (s.Tool)
            {
                case Tool.Build:
                    var plan = obj.GetComponent<Constructable>();
                    return CanBuild(plan, s.Creative, false) ? plan : null;
                case Tool.Dismantle:
                    var job = obj.GetComponent<Deconstructable>();
                    return job != null && job.allowDeconstruction && job.GetWorker() == null &&
                        job.IsMarkedForDeconstruction() ? job : null;
                case Tool.Repair:
                    var hp = obj.GetComponent<BuildingHP>();
                    return hp != null && hp.NeedsRepairs && hp.GetWorker() == null ? hp : null;
                default: return null;
            }
        }

        internal static void Complete(Workable job, bool creative)
        {
            if (job is BuildingHP hp) hp.Repair(hp.MaxHitPoints - hp.HitPoints);
            else if (!(job is Constructable plan) || CanBuild(plan, creative, true)) job.CompleteWork(null);
        }
    }
}
