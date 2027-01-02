using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using KSerialization;
using UnityEngine;
using static OniLift.I18n;

namespace OniLift
{
    [SerializationConfig(MemberSerialization.OptIn)]
    internal class LiftPart : KMonoBehaviour
    {
        private const byte Seal = (byte)(Sim.Cell.Properties.GasImpermeable | Sim.Cell.Properties.LiquidImpermeable);
        internal int Cell { get; private set; }
        private bool registered;

        protected override void OnSpawn()
        {
            base.OnSpawn();
            var building = GetComponent<Building>();
            Cell = building.GetCell();
            GetComponent<KBatchedAnimController>().Play("idle", KAnim.PlayMode.Loop);
            // 密封边界固定在建筑上，轿门只改变动画，移动途中不搬运、不替换格内元素。
            building.RunOnArea(c => SimMessages.SetCellProperties(c, Seal, -1));
            LiftNetwork.Register(this);
            registered = true;
            Subscribe((int)GameHashes.QueueDestroyObject, Remove);
        }

        private void Remove(object data)
        {
            if (!registered) return;
            registered = false;
            LiftNetwork.Unregister(this);
            if (!Game.IsQuitting())
                GetComponent<Building>().RunOnArea(c => SimMessages.ClearCellProperties(c, Seal, -1));
        }

        protected override void OnCleanUp()
        {
            Remove(null);
            base.OnCleanUp();
        }
    }

    [SerializationConfig(MemberSerialization.OptIn)]
    internal sealed class LiftStation : LiftPart, ISim33ms
    {
        // 每条竖井由最低站保存乘客引用。原版任务和路径会在读档时重建，不能恢复半段移动。
        [Serialize] internal List<Ref<Navigator>> Occupants = new List<Ref<Navigator>>();
        [Serialize] internal float SavedPosition = -1;
        [Serialize] internal LiftCondition Condition;
        internal LiftLine Line;
        internal LiftMaintenance Maintenance;
        internal EnergyConsumer Power;
        internal bool HeightLimit;
        internal int GapAbove = Grid.InvalidCell, GapBelow = Grid.InvalidCell;
        internal int Floor => Grid.CellRow(Cell);
        internal bool Enabled => operational.IsOperational && Power.IsPowered && Power.IsConnected;
        internal bool Available => Line != null && Line.Connected && !Line.Blocked && Enabled;
        internal int ExitCell
        {
            get
            {
                for (int c = Cell; c <= Cell + 1; c++)
                    if (!Grid.Solid[c] && !Grid.Solid[Grid.CellAbove(c)]) return c;
                return Grid.InvalidCell;
            }
        }
        private Operational operational;
        private KBatchedAnimController anim;
        private string state;
        private bool wasAvailable, showedLimit;
        private static StatusItem status, obstruction, heightLimit, condition;

        protected override void OnSpawn()
        {
            operational = GetComponent<Operational>();
            Power = GetComponent<EnergyConsumer>();
            Maintenance = GetComponent<LiftMaintenance>();
            anim = GetComponent<KBatchedAnimController>();
            base.OnSpawn();
            Power.BaseWattageRating = Settings.Current.Standby;
            if (status == null)
            {
                status = new StatusItem(StationConfig.Id, T("Station"), T("StationEffect"), "",
                    StatusItem.IconType.Info, NotificationType.Neutral, false, OverlayModes.None.ID,
                    showWorldIcon: false).SetResolveStringCallback((_, data) => ((LiftStation)data).Summary());
                obstruction = new StatusItem("OniLiftBlocked", T("Blocked"), T("BlockedTip"), "",
                    StatusItem.IconType.Exclamation, NotificationType.BadMinor, false, OverlayModes.None.ID);
                heightLimit = new StatusItem("OniLiftHeight", T("HeightLimit", Settings.Current.MaxHeight),
                    T("HeightTip"), "", StatusItem.IconType.Exclamation, NotificationType.BadMinor, false,
                    OverlayModes.None.ID, showWorldIcon: false);
                condition = new StatusItem("OniLiftCondition", T("Maintenance"), T("MaintenanceTip"), "",
                    StatusItem.IconType.Info, NotificationType.Neutral, false, OverlayModes.None.ID,
                    showWorldIcon: false).SetResolveStringCallback((_, data) => ((LiftStation)data).ConditionSummary());
            }
            GetComponent<KSelectable>().AddStatusItem(status, this);
        }

        private string ConditionSummary()
        {
            if (Line == null) return "";
            var drive = Line.Car.Condition;
            return T("Condition", drive.Wear * 100, drive.Speed);
        }

        private string Summary()
        {
            if (Line == null || !Line.Connected) return T("Disconnected");
            if (Line.Blocked) return T("Stopped");
            return T("Status", Line.Stops.Count, Line.Car.Riders.Count, Line.Car.Waiting.Count);
        }

        internal void Refresh()
        {
            Power.BaseWattageRating = Settings.Current.Standby;
            operational.SetActive(Enabled);
            if (showedLimit != HeightLimit)
            {
                showedLimit = HeightLimit;
                GetComponent<KSelectable>().ToggleStatusItem(heightLimit, HeightLimit, this);
            }
            // 即使断点警告一直亮着，自动化信号也会改变另一侧可达的楼层。
            bool available = Available;
            if (wasAvailable != available)
            {
                wasAvailable = available;
                Line.RefreshRoutes();
            }
            // 地砖占用了原应铺设竖井段的位置时，两侧已是独立线路，仍需指出断点。
            bool blocked = Line.Blocked || IsPlugged(GapBelow) || IsPlugged(GapAbove);
            string next = blocked ? "blocked" : available ? "on" : "off";
            if (state == next) return;
            state = next;
            anim.Play(next, KAnim.PlayMode.Loop);
            GetComponent<KSelectable>().ToggleStatusItem(obstruction, blocked, this);
        }

        internal void SetLine(LiftLine line)
        {
            Line = line;
            GetComponent<KSelectable>().ToggleStatusItem(condition, line != null && line.Connected, this);
        }

        private static bool IsPlugged(int cell) =>
            cell != Grid.InvalidCell && (Grid.Solid[cell] || Grid.Solid[cell + 1]);

        public void Sim33ms(float dt)
        {
            if (Line != null && Line.Stops[0] == this) Line.Move(dt);
        }
    }

    // 只在建造和拆除时重新分组。不同世界、不同列以及中间缺段的竖井不共用轿厢。
    [HarmonyPatch(typeof(CircuitManager), nameof(CircuitManager.Sim200msLast))]
    internal static class LiftNetwork
    {
        internal static readonly Dictionary<int, LiftStation> Stations = new Dictionary<int, LiftStation>();
        private static readonly HashSet<int> Shafts = new HashSet<int>();
        private static readonly List<LiftLine> Lines = new List<LiftLine>();
        private static bool dirty;

        internal static void Register(LiftPart part)
        {
            if (part is LiftStation station) Stations[part.Cell] = station;
            else Shafts.Add(part.Cell);
            dirty = true;
        }

        internal static void Unregister(LiftPart part)
        {
            if (part is LiftStation) Stations.Remove(part.Cell);
            else Shafts.Remove(part.Cell);
            dirty = true;
            for (int i = Lines.Count - 1; i >= 0; i--)
            {
                var line = Lines[i];
                if (!line.Contains(part.Cell)) continue;
                Lines.RemoveAt(i);
                line.Close(part as LiftStation);
            }
        }

        private static void Rebuild()
        {
            dirty = false;
            foreach (var column in Stations.Values.GroupBy(s => (Grid.WorldIdx[s.Cell], Grid.CellColumn(s.Cell))))
            {
                var stops = new List<LiftStation>();
                foreach (var station in column.OrderBy(s => s.Cell))
                {
                    station.GapBelow = station.GapAbove = Grid.InvalidCell;
                    station.HeightLimit = false;
                    if (stops.Count != 0)
                    {
                        var lower = stops[stops.Count - 1];
                        int start = lower.Cell + 3 * Grid.WidthInCells;
                        int firstGap = Grid.InvalidCell, lastGap = Grid.InvalidCell;
                        for (int c = start; c < station.Cell; c += Grid.WidthInCells)
                        {
                            if (Shafts.Contains(c)) continue;
                            lastGap = c;
                            if (firstGap != Grid.InvalidCell) break;
                            firstGap = c;
                        }
                        if (firstGap != Grid.InvalidCell)
                        {
                            // 缺少多段属于尚未连接，不能把远处另一条竖井的楼板误报为堵塞。
                            if (firstGap == lastGap) lower.GapAbove = station.GapBelow = firstGap;
                            Connect(stops);
                            stops = new List<LiftStation>();
                        }
                        else if (!Settings.Current.Fits(stops[0].Floor, station.Floor))
                        {
                            // 按站台高差从下往上分段。分界两侧不能共享站点，否则仍会生成跨段路径。
                            lower.HeightLimit = station.HeightLimit = true;
                            Connect(stops);
                            stops = new List<LiftStation>();
                        }
                    }
                    stops.Add(station);
                }
                Connect(stops);
            }
        }

        private static void Connect(List<LiftStation> stops)
        {
            var existing = stops[0].Line;
            if (existing != null && existing.Stops.SequenceEqual(stops)) return;
            foreach (var station in stops)
            {
                if (station.Line == null) continue;
                Lines.Remove(station.Line);
                station.Line.Close(null);
            }
            Lines.Add(new LiftLine(stops));
        }

        // 电网每 200 ms 按 WattsUsed 结算，结算前只申报下一小段的功率，确认供电后才移动。
        private static void Prefix(float dt)
        {
            if (dirty) Rebuild();
            foreach (var line in Lines) line.Prepare(dt);
        }

        private static void Postfix()
        {
            foreach (var line in Lines) line.Settle();
        }
    }
}
