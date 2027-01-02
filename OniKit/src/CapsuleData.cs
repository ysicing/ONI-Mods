using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using HarmonyLib;
using KSerialization;
using UnityEngine;
using Zone = ProcGen.SubWorld.ZoneType;

namespace OniKit
{
    [HarmonyPatch(typeof(SaveGame), "OnPrefabInit")]
    internal static class CapsuleSave
    {
        private static void Postfix(SaveGame __instance) => __instance.gameObject.AddOrGet<CapsuleData>();
    }

    [SerializationConfig(MemberSerialization.OptIn)]
    public sealed class CapsuleData : KMonoBehaviour
    {
        [Serialize] private Dictionary<int, int> points = new Dictionary<int, int>();
        [Serialize] private List<int> spaceCells = new List<int>();
        [Serialize] internal List<LiquidPortion> Liquids = new List<LiquidPortion>();
        internal int Revision { get; private set; }
        internal static CapsuleData Current => SaveGame.Instance == null ? null : SaveGame.Instance.GetComponent<CapsuleData>();

        // 只匹配本次提交给模拟器的矿格。回调前若目标被堵，让游戏原地掉落。
        private readonly Dictionary<int, (int target, SimHashes element)> ore = new Dictionary<int, (int, SimHashes)>();
        private double oreExpiry;

        internal void SendOre(int cell, int world)
        {
            double now = GameClock.Instance.GetTimeAsDouble();
            if (now > oreExpiry) ore.Clear();
            oreExpiry = now + 1;
            ore[cell] = (Point(world, 2), Grid.Element[cell].id);
        }

        internal Vector3 OrePosition(Vector3 original, int cell, ushort element)
        {
            if (!ore.TryGetValue(cell, out var pending)) return original;
            ore.Remove(cell);
            if (GameClock.Instance.GetTimeAsDouble() > oreExpiry || pending.element != ElementLoader.elements[element].id ||
                !Grid.IsValidCellInWorld(pending.target, Grid.WorldIdx[cell]) || Grid.Solid[pending.target] ||
                Grid.Objects[pending.target, (int)ObjectLayer.Building] != null) return original;
            return Grid.CellToPosCBC(pending.target, Grid.SceneLayer.Ore);
        }

        internal int Point(int world, int phase)
        {
            int cell;
            return points.TryGetValue(world * 3 + phase, out cell) && Grid.IsValidCellInWorld(cell, world) ? cell : -1;
        }

        internal void SetPoint(int world, int phase, int cell)
        {
            int key = world * 3 + phase;
            if (cell < 0) points.Remove(key);
            else if (Grid.IsValidCellInWorld(cell, world)) points[key] = cell;
        }

        internal void Collect(int center, SimHashes element, float mass, float kelvin, byte disease, int count)
        {
            // 不同菌种不能合并成一个样本。按实际扣取的质量计算混合温度。
            var portion = Liquids.Find(p => p.Center == center && p.Element == element && p.Disease == disease);
            if (portion == null)
            {
                portion = new LiquidPortion { Center = center, Element = element, Disease = disease };
                Liquids.Add(portion);
            }
            portion.Kelvin += (kelvin - portion.Kelvin) * (mass / (mass + portion.Kg));
            portion.Kg += mass;
            portion.Germs += count;
            Revision++;
        }

        internal int Release(int center)
        {
            var release = new Dispenser(ClusterManager.Instance.activeWorldId);
            int count = 0;
            foreach (var p in Liquids.Where(p => p.Center == center && p.Available).OrderByDescending(p => p.Density).ToList())
            {
                float before = p.Kg;
                release.Spread(p);
                if (p.Kg == before) continue;
                if (p.Kg <= 0) Liquids.Remove(p);
                Revision++;
                count++;
            }
            return count;
        }

        protected override void OnSpawn()
        {
            base.OnSpawn();
            // 引擎会按星球的原始地形重新生成分区纹理。读档也要恢复模拟层。
            if (spaceCells.Count != 0) SetSpace(spaceCells, true);
        }

        internal void Expose(IEnumerable<int> cells)
        {
            var added = cells.Except(spaceCells).ToList();
            spaceCells.AddRange(added);
            SetSpace(added, true);
        }

        internal void Redraw() => SetSpace(spaceCells, false);

        private static void SetSpace(List<int> cells, bool updateSim)
        {
            if (cells.Count == 0) return;
            var zones = World.Instance?.zoneRenderData;
            if (zones?.worldZoneTypes == null) return;
            var colour = (Texture2D)AccessTools.Field(typeof(SubworldZoneRenderData), "colourTex").GetValue(zones);
            var index = (Texture2D)AccessTools.Field(typeof(SubworldZoneRenderData), "indexTex").GetValue(zones);
            bool dirty = false;
            foreach (var cell in cells)
            {
                if (!Grid.IsValidCell(cell)) continue;
                zones.worldZoneTypes[cell] = Zone.Space;
                if (updateSim) SimMessages.ModifyCellWorldZone(cell, (byte)Zone.Space);
                if (colour == null || index == null || Grid.WorldIdx[cell] != ClusterManager.Instance.activeWorldId) continue;
                Grid.CellToXY(cell, out int x, out int y);
                // U60 的区域贴图用 R=255 表示无背景纹理，蓝色通道存分区编号。
                colour.SetPixel(x, y, zones.zoneColours[(int)Zone.Space]);
                index.SetPixel(x, y, new Color32(255, 0, (byte)Zone.Space, 255));
                dirty = true;
            }
            if (!dirty) return;
            colour.Apply(false);
            index.Apply(false);
        }
    }

    // 只调整掉落坐标，不改传入的挖掘格。原版仍在原格清除损伤，并决定产量、温度和病菌。
    [HarmonyPatch(typeof(WorldDamage), nameof(WorldDamage.OnDigComplete))]
    internal static class OreDelivery
    {
        private static Vector3 Position(Vector3 original, int cell, ushort element)
        {
            var data = CapsuleData.Current;
            return data == null ? original : data.OrePosition(original, cell, element);
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var position = AccessTools.Method(typeof(OreDelivery), nameof(Position));
            bool patched = false;
            foreach (var line in instructions)
            {
                yield return line;
                if (patched || !(line.operand is System.Reflection.MethodInfo method) ||
                    method.DeclaringType != typeof(Grid) || method.Name != nameof(Grid.CellToPos) ||
                    method.ReturnType != typeof(Vector3)) continue;
                yield return new CodeInstruction(OpCodes.Ldarg_1);
                yield return new CodeInstruction(OpCodes.Ldarg_S, (byte)4);
                yield return new CodeInstruction(OpCodes.Call, position);
                patched = true;
            }
            if (!patched) Debug.LogWarning("[OniKit] Ore delivery unavailable. Mining drops remain in place.");
        }
    }

    [HarmonyPatch(typeof(SubworldZoneRenderData), nameof(SubworldZoneRenderData.OnActiveWorldChanged))]
    internal static class RestoreSpace
    {
        private static void Postfix() => CapsuleData.Current?.Redraw();
    }

    [SerializationConfig(MemberSerialization.OptIn)]
    public sealed class LiquidPortion
    {
        [Serialize] internal int Center;
        [Serialize] internal SimHashes Element;
        [Serialize] internal float Kg, Kelvin;
        [Serialize] internal byte Disease;
        [Serialize] internal int Germs;
        // 停用提供该液体的模组后，保留原样本，等元素恢复再参与渲染和释放。
        internal bool Available => ElementLoader.FindElementByHash(Element)?.IsLiquid == true;
        internal float Density => Mathf.Max(1f, ElementLoader.FindElementByHash(Element).maxMass);
    }
}
