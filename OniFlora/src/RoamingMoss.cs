using System.Collections.Generic;
using KSerialization;

namespace OniFlora
{
    public sealed partial class ColonyPlant
    {
        private static readonly Dictionary<byte, List<ColonyPlant>> MossByWorld = new Dictionary<byte, List<ColonyPlant>>();
        private List<ColonyPlant> moss;
        private byte world;
        private static readonly CellOffset[] MossSupports = {
            new CellOffset(0, -1), new CellOffset(-1, 0), new CellOffset(1, 0)
        };
        [Serialize] private double born = -1;
        [Serialize] private float sinceSpread;
        [Serialize] private int direction = -1;
        [Serialize] private int pendingCell = Grid.InvalidCell;
        [Serialize] private int pendingDirection;

        private void MonitorSupports()
        {
            // 三面都要监听。任一面能支撑就保留，失去最后一面时由原版拔除。
            var roots = GetComponent<UprootedMonitor>();
            roots.monitorCells = MossSupports;
            roots.customFoundationCheckFn = _ => Anchored(cell);
        }

        private void UnregisterMoss()
        {
            if (moss != null && moss.Remove(this) && moss.Count == 0) MossByWorld.Remove(world);
        }

        private void RegisterMoss()
        {
            // 种植箱和农用砖沿用原版支撑判定。野生种子初次落地后，氧苔也可以依附侧墙。
            if (!GetComponent<ReceptacleMonitor>().Replanted)
            {
                var roots = GetComponent<UprootedMonitor>();
                if (born < 0 && direction < 0 && !roots.IsSuitableFoundation(cell)) return;
                MonitorSupports();
                if (!Anchored(cell)) return;
            }
            bool climbing = born < 0 && direction == 2;
            if (born < 0) born = GameClock.Instance.GetTimeAsDouble();
            world = Grid.WorldIdx[cell];
            if (!MossByWorld.TryGetValue(world, out moss))
                MossByWorld.Add(world, moss = new List<ColonyPlant>());
            moss.Add(this);
            if (climbing) Sprout();
            // 读档实例化顺序可能变化，必须按实际生长时间淘汰。自然更新不产种子。
            moss.Sort((a, b) => a.born.CompareTo(b.born));
            if (moss.Count > Settings.Current.MossLimit) moss[0].Remove(null);
        }

        private static int WallSide(int target)
        {
            for (int d = 0; d < Habitat.Directions.Length; d++)
            {
                var offset = Habitat.Directions[d];
                if (offset.y != 0) continue;
                int side = Habitat.Neighbour(target, d);
                if (Grid.IsValidCell(side) && Grid.Solid[side]) return offset.x;
            }
            return 0;
        }

        private static bool CanSpread(int target, int direction) => Habitat.Free(target) && Habitat.Air(target)
            && Habitat.Mass(target, SimHashes.Oxygen) < Settings.Current.MossSpreadBelow / 1000f
            && Habitat.Pressure(target) <= Settings.Current.MossMaxPressure / 1000f
            && (Grid.Element[target].IsVacuum || Settings.Current.RoamingMossTemperature.Active(Grid.Temperature[target] - 273.15f))
            && (Habitat.Directions[direction].y > 0 ? WallSide(target) != 0 : Anchored(target));

        private void Sprout()
        {
            string art = MossArt(out var source);
            if (source == null) return;
            // 两格同帧接上，避免下方苔垫等到下一次模拟才伸到新芽下方。
            source.Show(source.phase, source.MossArt(out _));
            // 存档和后续模拟只记录终态，拆墙时 Show 能立即切换到新姿态。
            clip = art;
            anim.PlaySpeedMultiplier = 2f;
            anim.Play("grow_" + art, KAnim.PlayMode.Once);
            anim.Queue(art, KAnim.PlayMode.Loop);
        }

        private ColonyPlant MossAt(int target)
        {
            if (moss == null || !Habitat.Air(target)) return null;
            foreach (var patch in moss)
                if (patch.cell == target) return patch;
            return null;
        }

        private int ClimbingSide()
        {
            int below = Grid.CellBelow(cell);
            if (!Grid.IsValidCell(below) || Grid.Solid[below] || GetComponent<ReceptacleMonitor>().Replanted)
                return 0;
            return WallSide(cell);
        }

        private string MossArt(out ColonyPlant source)
        {
            source = null;
            var upper = MossAt(Habitat.Neighbour(cell, 2));
            int nextSide = upper == null ? 0 : upper.ClimbingSide();
            int side = ClimbingSide();
            if (side == 0)
            {
                if (nextSide != 0) return nextSide < 0 ? "corner_left" : "corner_right";
                int wall = WallSide(cell);
                if (wall != 0) return wall < 0 ? "foot_left" : "foot_right";
                return direction < 0 ? "idle" : "spread" + direction;
            }

            // 只拼接同一面墙上的苔垫。用格子坐标决定叶形，拆掉一段不会让整面墙换样子。
            var lower = MossAt(Habitat.Neighbour(cell, 3));
            int links = nextSide == side ? 2 : 0;
            if (lower != null)
            {
                int previousSide = lower.ClimbingSide();
                if (previousSide == 0 || previousSide == side) links |= 1;
            }
            if (links == 1) source = lower;
            Grid.CellToXY(cell, out int x, out int y);
            return (side < 0 ? "wall_left" : "wall_right") + ((x + y) % 4) + "_" + links;
        }

        private bool CanGrow()
        {
            var s = Settings.Current;
            return growth.Mature && Habitat.Air(cell) && s.RoamingMossTemperature.Active(Habitat.Celsius(cell, body))
                && Habitat.Mass(cell, SimHashes.Oxygen) <= s.MossRestAbove / 1000f
                && Habitat.Pressure(cell) <= s.MossMaxPressure / 1000f;
        }

        private void MossOxygen(float dt)
        {
            if (moss == null) return;
            var s = Settings.Current;
            string art = MossArt(out _);
            if (Habitat.Pressure(cell) > s.MossMaxPressure / 1000f)
            {
                Show("HighPressure", art);
                return;
            }
            if (Habitat.Mass(cell, SimHashes.Oxygen) > s.MossRestAbove / 1000f)
            {
                Show("EnoughOxygen", art);
                return;
            }
            if (!Grow(dt, out float efficiency)) return;
            Show("Oxygenating", art);
            Emit(cell, s.MossRate * .001f * dt * efficiency);
        }

        // 每颗星球只有最新一株计时。它即使休眠，也能让其他仍在工作的苔藓按同一间隔蔓延。
        private void AdvanceSpread(float dt)
        {
            if (moss == null || moss.Count == 0 || moss[moss.Count - 1] != this) return;
            var s = Settings.Current;
            if (s.MossLimit == 1) return;
            if (pendingCell != Grid.InvalidCell)
            {
                int target = pendingCell;
                pendingCell = Grid.InvalidCell;
                if (moss.Count < s.MossLimit && CanSpread(target, pendingDirection))
                    FloraSpawn.Place(Species.RoamingMoss, target).direction = pendingDirection;
                return;
            }
            sinceSpread += dt;
            if (sinceSpread < s.SpreadSeconds) return;
            sinceSpread = 0;
            for (int n = moss.Count - 1; n >= 0; n--)
            {
                var patch = moss[n];
                if (!patch.CanGrow()) continue;
                int next = Grid.InvalidCell;
                int chosen = -1;
                for (int d = 0; d < Habitat.Directions.Length; d++)
                {
                    int target = Habitat.Neighbour(patch.cell, d);
                    if (!CanSpread(target, d)) continue;
                    float oxygen = Habitat.Mass(target, SimHashes.Oxygen);
                    if (chosen >= 0 && oxygen >= Habitat.Mass(next, SimHashes.Oxygen)) continue;
                    next = target;
                    chosen = d;
                }
                if (chosen < 0) continue;
                patch.direction = chosen;
                if (moss.Count < s.MossLimit)
                    FloraSpawn.Place(Species.RoamingMoss, next).direction = chosen;
                else
                {
                    // 游戏在帧末才实际销毁旧株，下一次模拟时重新检查落点，避免短暂出现第九株。
                    pendingCell = next;
                    pendingDirection = chosen;
                    moss[0].Remove(null);
                }
                return;
            }
        }
    }
}
