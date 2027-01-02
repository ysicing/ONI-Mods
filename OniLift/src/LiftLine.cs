using System;
using System.Collections.Generic;
using UnityEngine;

namespace OniLift
{
    internal sealed class LiftLine
    {
        internal readonly List<LiftStation> Stops;
        internal readonly Dispatch Car;
        internal LiftMaintenance Service;
        internal bool Connected => Stops.Count > 1;
        internal bool Blocked { get; private set; }
        internal LiftStation Base => Stops[0];
        private LiftStation Top => Stops[Stops.Count - 1];
        private readonly Cabin cabin;
        private LiftStation drive;
        private float paidPosition, requestedPosition, stepSpeed;
        private int opening = 4;
        private float refreshIn;
        private bool wasBusy;

        internal LiftLine(List<LiftStation> stops)
        {
            Stops = stops;
            // 只有底站持有车况。连接旧线路时保留较大的磨损和剩余润滑里程，不重复累加。
            if (Base.Condition == null) Base.Condition = new LiftCondition();
            foreach (var stop in Stops)
            {
                if (stop == Base || stop.Condition == null) continue;
                Base.Condition.Wear = Math.Max(Base.Condition.Wear, stop.Condition.Wear);
                Base.Condition.OilLeft = Math.Max(Base.Condition.OilLeft, stop.Condition.OilLeft);
                stop.Condition = null;
            }
            float saved = Mathf.Clamp(Base.SavedPosition, Base.Floor, Top.Floor);
            Car = new Dispatch(saved, Base.Condition);
            int landing = NearestExit(null);
            Car.Position = paidPosition = Grid.CellRow(landing);
            foreach (var station in Stops)
            {
                station.SetLine(this);
                foreach (var reference in station.Occupants)
                {
                    var nav = reference.Get();
                    if (nav != null) Place(nav, landing);
                }
                station.Occupants.Clear();
            }
            if (Connected)
            {
                cabin = new Cabin(Base);
                cabin.Draw(Car.Position, opening);
            }
            RefreshRoutes();
        }

        internal bool Contains(int cell) => cell >= Base.Cell && cell <= Top.Cell &&
            Grid.CellColumn(cell) == Grid.CellColumn(Base.Cell);

        internal void RefreshRoutes()
        {
            var grid = Pathfinding.Instance.GetNavGrid(GameNavGrids.MINION);
            foreach (var stop in Stops) grid.AddDirtyCell(stop.Cell);
            refreshIn = 1f;
        }

        private bool Obstructed()
        {
            int width = Grid.WidthInCells;
            for (int c = Base.Cell; c <= Top.Cell + 2 * width; c += width)
                if (Grid.Solid[c] || Grid.Solid[c + 1]) return true;
            return false;
        }

        private LiftStation At(int floor) => LiftNetwork.Stations[Base.Cell + (floor - Base.Floor) * Grid.WidthInCells];

        internal void Prepare(float dt)
        {
            if (Car.Position != paidPosition) Move(dt);
            Blocked = Obstructed();
            foreach (var stop in Stops) stop.Refresh();
            if (!Connected) return;

            if (Blocked || !CheckPassengers(dt))
            {
                if (Car.Busy || opening != 4) Evacuate(null);
                return;
            }

            refreshIn -= dt;
            if (wasBusy != Car.Busy || (Car.Busy && refreshIn <= 0)) RefreshRoutes();
            wasBusy = Car.Busy;
            if (!Car.Busy)
            {
                // 最后一名候车者离开时，空车仍要按实际距离耗电，直到就近停靠。
                if (opening == 4) return;
                int landing = Grid.CellRow(NearestExit(null));
                if (Car.Position == landing)
                {
                    Open(4);
                    RefreshRoutes();
                }
                else RequestMove(At(landing), landing, dt);
                return;
            }

            int floor = (int)Car.Position;
            if (Car.Position == Car.NextStop())
            {
                if (opening < 4)
                {
                    Open(opening + 2);
                    return;
                }
                Serve(floor);
                if (!Car.Busy) return;
            }
            if (opening > 0)
            {
                Open(opening - 2);
                return;
            }

            var call = Car.Riders.Count > 0 ? Car.Riders[0] : Car.Waiting[0];
            var source = At(call.From);
            // 乘客已上车后出发站可以禁用，此时由仍在服务的目的站供电。
            RequestMove(source.Enabled ? source : At(call.To), Car.NextStop(), dt);
        }

        private void RequestMove(LiftStation source, int next, float dt)
        {
            drive = source;
            // 一次电网结算内锁定速度，维修和磨损从下一段开始改变功率。
            stepSpeed = Car.Condition.Speed;
            float step = stepSpeed * dt;
            requestedPosition = Math.Abs(next - Car.Position) <= step + .0001f
                ? next : Mathf.MoveTowards(Car.Position, next, step);
            drive.Power.BaseWattageRating = Dispatch.Watts(requestedPosition - Car.Position, dt);
        }

        internal void Settle()
        {
            // 读档后第一次电网结算前，已接线的站点也会暂时报告断电，不能据此撤单。
            LiftMaintenance.UpdateOrders(this);
            if (drive == null) return;
            if (drive.Enabled) paidPosition = requestedPosition;
            else Evacuate(null);
            drive = null;
        }

        private bool CheckPassengers(float dt)
        {
            for (int i = Car.Waiting.Count - 1; i >= 0; i--)
            {
                var ride = Car.Waiting[i];
                var nav = ride.Passenger;
                var from = At(ride.From);
                if (nav == null || !from.Enabled || !At(ride.To).Enabled)
                {
                    Car.Waiting.RemoveAt(i);
                    if (nav != null) nav.Stop(false, true);
                    continue;
                }
                ride.Waited += dt;
                if (ride.Waited < ride.NextLadderCheck) continue;
                // 旁边可能只有断梯。一次失败后不必每个电网周期都跑全图寻路。
                ride.NextLadderCheck = ride.Waited + 2f;
                if (LiftNavigation.TryLadder(nav, from.Cell))
                {
                    Car.Waiting.RemoveAt(i);
                    Resume(nav);
                }
            }
            foreach (var ride in Car.Riders)
                if (ride.Passenger == null || !At(ride.To).Enabled || !At(ride.From).Power.IsPowered)
                    return false;
            return true;
        }

        private void Serve(int floor)
        {
            for (int i = Car.Riders.Count - 1; i >= 0; i--)
            {
                var ride = Car.Riders[i];
                if (ride.To != floor) continue;
                Car.Riders.RemoveAt(i);
                Release(ride, At(floor).Cell);
                Resume(ride.Passenger);
            }
            Ride next;
            while ((next = Car.BoardNext(floor)) != null)
            {
                Base.Occupants.Add(new Ref<Navigator>(next.Passenger));
                var breather = next.Passenger.GetComponent<OxygenBreather>();
                if (breather != null) breather.AddGasProvider(cabin);
            }
            PositionRiders();
        }

        private void Open(int amount)
        {
            opening = amount;
            cabin.Draw(Car.Position, amount);
        }

        internal void Move(float dt)
        {
            if (Car.Position == paidPosition) return;
            float previous = Car.Position;
            Car.Position = Mathf.MoveTowards(previous, paidPosition, stepSpeed * dt);
            Car.Condition.Travel(Math.Abs(Car.Position - previous));
            Base.SavedPosition = Car.Position;
            cabin.Draw(Car.Position, opening);
            PositionRiders();
        }

        private void PositionRiders()
        {
            for (int i = 0; i < Car.Riders.Count; i++)
            {
                var nav = Car.Riders[i].Passenger;
                if (nav == null) continue;
                // 保持原有搬运关系，直接移动复制人，手持物随原版挂点同步。
                var position = Grid.CellToPosRBC(Base.Cell, nav.sceneLayer);
                position.x += (i - (Car.Riders.Count - 1) * .5f) * Mathf.Min(.42f, 1.2f / Car.Riders.Count);
                position.y = Car.Position + .04f;
                nav.transform.SetPosition(position);
            }
        }

        private static void Place(Navigator nav, int cell)
        {
            nav.transform.SetPosition(Grid.CellToPosCBC(cell, nav.sceneLayer));
            nav.cachedCell = cell;
            nav.SetCurrentNavType(NavType.Floor);
        }

        private static void Resume(Navigator nav)
        {
            nav.transitionDriver.EndTransition();
            nav.AdvancePath(true);
        }

        private void Release(Ride ride, int cell)
        {
            var nav = ride.Passenger;
            Base.Occupants.RemoveAll(reference => reference.Get() == nav);
            if (nav == null) return;
            var breather = nav.GetComponent<OxygenBreather>();
            if (breather != null) breather.RemoveGasProvider(cabin);
            Place(nav, cell);
        }

        internal void Cancel(Ride ride)
        {
            if (Car.Waiting.Remove(ride) || !Car.Riders.Remove(ride)) return;
            int cell = NearestExit(null);
            Release(ride, cell);
            if (Car.Riders.Count == 0) Park(cell);
        }

        private int NearestExit(LiftStation removed)
        {
            LiftStation best = null;
            foreach (var stop in Stops)
            {
                if (stop == removed || stop.ExitCell == Grid.InvalidCell) continue;
                if (best == null || Math.Abs(stop.Floor - Car.Position) < Math.Abs(best.Floor - Car.Position))
                    best = stop;
            }
            if (best != null) return best.ExitCell;
            // 最后一站也被埋住时，优先找同一世界、站旁有两格净空的可站立位置。
            var grid = Pathfinding.Instance.GetNavGrid(GameNavGrids.MINION);
            for (int radius = 1; radius <= 8; radius++)
            {
                foreach (var stop in Stops)
                {
                    foreach (int c in new[] { stop.Cell - radius, stop.Cell + radius + 1 })
                    {
                        if (Grid.IsValidCellInWorld(c, Grid.WorldIdx[stop.Cell]) && Grid.CellRow(c) == stop.Floor
                            && grid.NavTable.IsValid(c, NavType.Floor) && !Grid.Solid[c]
                            && !Grid.Solid[Grid.CellAbove(c)]) return c;
                    }
                }
            }
            return Base.Cell;
        }

        private void Park(int cell)
        {
            Base.SavedPosition = Car.Position = paidPosition = Grid.CellRow(cell);
            Open(4);
        }

        private void Evacuate(LiftStation removed)
        {
            int cell = NearestExit(removed);
            Park(cell);
            while (Car.Riders.Count > 0)
            {
                var ride = Car.Riders[0];
                Car.Riders.RemoveAt(0);
                Release(ride, cell);
                if (ride.Passenger != null) ride.Passenger.Stop(false, true);
            }
            while (Car.Waiting.Count > 0)
            {
                var ride = Car.Waiting[0];
                Car.Waiting.RemoveAt(0);
                if (ride.Passenger != null) ride.Passenger.Stop(false, true);
            }
            RefreshRoutes();
        }

        internal void Close(LiftStation removed)
        {
            if (!Game.IsQuitting())
            {
                if (Car.Busy) Evacuate(removed);
                if (removed == Base && Connected) Stops[1].Condition = Base.Condition;
                foreach (var stop in Stops) stop.Power.BaseWattageRating = Settings.Current.Standby;
                RefreshRoutes();
            }
            foreach (var stop in Stops) stop.Line = null;
            cabin?.Destroy();
        }
    }
}
