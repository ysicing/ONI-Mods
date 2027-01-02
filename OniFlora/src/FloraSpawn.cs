using System;
using System.Collections.Generic;
using HarmonyLib;
using Klei.CustomSettings;
using UnityEngine;
using Random = System.Random;
using static OniFlora.DawnBloomConfig;

namespace OniFlora
{
    // 仅初始复制人落地时调用。读档、发现新星球或重建打印舱都不重复派发。
    [HarmonyPatch(typeof(NewBaseScreen), "SpawnMinions")]
    internal static class FloraSpawn
    {
        private static void Postfix(GameObject start_pad)
        {
            int center = Grid.PosToCell(start_pad);
            var s = Settings.Current;
            var sites = new List<int>();
            for (int distance = 1; distance <= 8; distance++)
            {
                foreach (int sign in new[] { 1, -1 })
                {
                    if (!Grid.IsCellOffsetValid(center, distance * sign, 0)) continue;
                    int cell = Grid.OffsetCell(center, distance * sign, 0);
                    if (Grid.WorldIdx[cell] == Grid.WorldIdx[center] && Ground(cell)) sites.Add(cell);
                }
            }
            if (s.SpawnAtStart) Starter(Species.DawnBloom, center, sites);
            if (s.SpawnPod) Starter(Species.OxygenPod, center, sites);
            if (s.SpawnRescue) Starter(Species.RescueBloom, center, sites);

            int.TryParse(CustomGameSettings.Instance.GetCurrentQualitySetting(CustomGameSettingConfigs.WorldgenSeed)?.id,
                out int seed);
            Explore(center, new Random(seed ^ center));
        }

        private static bool Ground(int cell)
        {
            int below = Grid.CellBelow(cell);
            return Habitat.Free(cell) && Habitat.Air(cell) && Habitat.Air(Grid.CellAbove(cell))
                && Grid.IsValidCell(below) && Grid.Solid[below];
        }

        private static void Starter(Species kind, int center, List<int> sites)
        {
            if (sites.Count == 0)
            {
                // 封闭式自定义开局不拆地形，保留种子。
                Drop(kind, center);
                return;
            }
            int best = sites[0];
            foreach (int cell in sites)
                if (Grid.LightIntensity[cell] > Grid.LightIntensity[best]) best = cell;
            sites.Remove(best);
            Place(kind, best, true);
        }

        internal static ColonyPlant Place(Species kind, int cell, bool starter = false)
        {
            var layer = Grid.SceneLayer.BuildingFront;
            var go = GameUtil.KInstantiate(Assets.GetPrefab(IdFor(kind)), Grid.CellToPosCBC(cell, layer), layer);
            var plant = go.GetComponent<ColonyPlant>();
            if (starter && !Settings.Current.UseClock)
            {
                // 只补足打印舱边缘的光照差，不随玩家调高的阈值增加。
                int lux = Math.Max(0, Settings.Current.StarterLight - Grid.LightIntensity[cell]);
                if (kind == Species.DawnBloom) go.GetComponent<DawnBloom>().StarterLux = lux;
                if (kind == Species.OxygenPod) plant.StarterLux = lux;
            }
            go.SetActive(true);
            return plant;
        }

        private static void Drop(Species kind, int cell)
        {
            if (cell == Grid.InvalidCell) return;
            var layer = Grid.SceneLayer.Ore;
            var go = GameUtil.KInstantiate(Assets.GetPrefab(IdFor(kind) + "Seed"), Grid.CellToPosCCC(cell, layer), layer);
            go.SetActive(true);
        }

        internal static bool Roll(int percent, Random random) => random.Next(100) < percent;

        private static void Explore(int center, Random random)
        {
            var s = Settings.Current;
            bool lily = Roll(s.LilyChance, random);
            bool moss = Roll(s.MossChance, random);
            int pool = Grid.InvalidCell, bottom = Grid.InvalidCell;
            var land = new List<int>();
            var fresh = new List<int>();
            var saline = new List<int>();
            var zones = World.Instance.zoneRenderData;
            var origin = zones.GetSubWorldZoneType(center);
            // 只在新局扫描一次，不生成额外地形。盐池也允许在同星群的其他星球。
            for (int cell = 0; cell < Grid.CellCount; cell++)
            {
                if (Grid.WorldIdx[cell] == byte.MaxValue || Grid.Solid[cell]) continue;
                bool home = Grid.WorldIdx[cell] == Grid.WorldIdx[center];
                int distance = home ? Grid.GetCellDistance(center, cell) : int.MaxValue;
                var id = Grid.Element[cell].id;
                if (id == SimHashes.DirtyWater && distance <= 50 && Habitat.Free(cell))
                {
                    if (lily && Habitat.Air(Grid.CellAbove(cell)) &&
                        (pool == Grid.InvalidCell || distance < Grid.GetCellDistance(center, pool))) pool = cell;
                    if (moss && Grid.IsValidCell(Grid.CellBelow(cell)) && Grid.Solid[Grid.CellBelow(cell)] &&
                        (bottom == Grid.InvalidCell || distance < Grid.GetCellDistance(center, bottom))) bottom = cell;
                }
                if (distance < 25 || Grid.IsVisible(cell)) continue;
                if (home && distance <= 85 && Ground(cell) && Grid.Element[cell].IsGas &&
                    Grid.Temperature[cell] >= 253.15f && Grid.Temperature[cell] <= 333.15f)
                    land.Add(cell);
                if (id != SimHashes.Water && id != SimHashes.SaltWater && id != SimHashes.Brine) continue;
                if (!Habitat.Free(cell)) continue;
                if (id != SimHashes.Water && Grid.Mass[cell] >= s.SaltMinimum) saline.Add(cell);
                if (id != SimHashes.Brine && Grid.Mass[cell] >= s.GrassMinimum
                    && (!home || zones.GetSubWorldZoneType(cell) != origin))
                    fresh.Add(cell);
            }
            Drop(Species.WaterLily, pool);
            if (bottom != Grid.InvalidCell) Place(Species.GermMoss, bottom);
            Drop(Species.CarbonLily, Pick(land, random));
            int pair = Pick(land, random);
            Drop(Species.SunTwin, pair);
            Drop(Species.MoonTwin, pair);
            Drop(Species.RoamingMoss, Pick(land, random));
            Drop(Species.OxygenGrass, Pick(fresh, random));
            Drop(Species.SaltAlgae, Pick(saline, random));
            // 追加在原有抽选之后，旧地图种子的其他植物落点保持不变。
            if (Roll(s.CloudChance, random)) Drop(Species.CloudBloom, Pick(land, random));
        }

        private static int Pick(List<int> cells, Random random)
        {
            if (cells.Count == 0) return Grid.InvalidCell;
            int index = random.Next(cells.Count);
            int cell = cells[index];
            cells.RemoveAt(index);
            return cell;
        }
    }
}
