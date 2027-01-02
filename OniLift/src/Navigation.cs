using System;
using System.Collections.Generic;
using HarmonyLib;

namespace OniLift
{
    [HarmonyPatch(typeof(GameNavGrids), "CreateDuplicantNavigation")]
    internal static class LiftNavigation
    {
        internal static byte TransitionId { get; private set; } = byte.MaxValue;

        private static void Postfix(GameNavGrids __instance)
        {
            NavGrid grid = __instance.DuplicantGrid;
            var transitions = grid.transitions;
            if (transitions.Length >= byte.MaxValue)
            {
                TransitionId = byte.MaxValue;
                Debug.LogError("[OniLift] No free duplicant navigation transition.");
                return;
            }
            // 仅加入按编号查找的表。实际连接由站点提供，不能把电梯生成到每个地面格。
            TransitionId = (byte)transitions.Length;
            Array.Resize(ref transitions, transitions.Length + 1);
            transitions[TransitionId] = new NavGrid.Transition {
                id = TransitionId, start = NavType.Floor, end = NavType.Floor,
                anim = "", preAnim = "", animSpeed = 1f, voidOffsets = Array.Empty<CellOffset>(),
                solidOffsets = Array.Empty<CellOffset>(), validNavOffsets = Array.Empty<NavOffset>(),
                invalidNavOffsets = Array.Empty<NavOffset>()
            };
            grid.transitions = transitions;
            grid.OnNavGridUpdateComplete += dirty => AddLinks(grid, dirty);
        }

        private static void AddLinks(NavGrid grid, List<int> dirty)
        {
            if (LiftNetwork.Stations.Count == 0) return;
            foreach (int cell in dirty)
            {
                if (!LiftNetwork.Stations.TryGetValue(cell, out var station) || !station.Available ||
                    !grid.NavTable.IsValid(cell, NavType.Floor)) continue;
                int index = cell * grid.maxLinksPerCell;
                int end = index + grid.maxLinksPerCell - 1;
                while (index < end && grid.Links[index].link != Grid.InvalidCell) index++;

                // 极高竖井先保留上下相邻站，剩余槽位给直达站，末尾必须保留原版结束标记。
                var stops = station.Line.Stops;
                int at = stops.IndexOf(station);
                for (int offset = 1; offset < stops.Count && index < end; offset++)
                {
                    if (at + offset < stops.Count)
                        AddLink(grid, ref index, station, stops[at + offset]);
                    if (at >= offset && index < end)
                        AddLink(grid, ref index, station, stops[at - offset]);
                }
                grid.Links[index].link = Grid.InvalidCell;
            }
        }

        private static void AddLink(NavGrid grid, ref int index, LiftStation from, LiftStation to)
        {
            if (!to.Available || !grid.NavTable.IsValid(to.Cell, NavType.Floor)) return;
            grid.Links[index++] = new NavGrid.Link(to.Cell, NavType.Floor, NavType.Floor, TransitionId,
                from.Line.Car.Cost(from.Floor, to.Floor));
        }

        // 超时只为这一名候车者重算，沿用原版门禁、危险区和目标格校验，不临时修改共享导航图。
        private sealed class WalkingAbilities : MinionPathFinderAbilities
        {
            internal WalkingAbilities(Navigator navigator) : base(navigator) { }

            public override bool TraversePath(ref PathFinder.PotentialPath path, int from_cell,
                NavType from_nav_type, int cost, int transition_id, bool submerged)
            {
                return transition_id != TransitionId &&
                    base.TraversePath(ref path, from_cell, from_nav_type, cost, transition_id, submerged);
            }
        }

        internal static bool TryLadder(Navigator nav, int cell)
        {
            if (!Grid.HasLadder[Grid.CellLeft(cell)] && !Grid.HasLadder[Grid.CellRight(cell + 1)]) return false;
            int target = nav.GetReservedCell();
            if (!Grid.IsValidCell(target)) return false;
            var path = new PathFinder.Path();
            var start = new PathFinder.PotentialPath(cell, NavType.Floor, nav.flags);
            var abilities = new WalkingAbilities(nav);
            abilities.Refresh();
            PathFinder.UpdatePath(nav.NavGrid, abilities, start,
                new CellQuery().Reset(target), ref path);
            if (!path.IsValid() || !path.nodes.Exists(node => node.navType == NavType.Ladder)) return false;
            nav.path = path;
            return true;
        }
    }

    [HarmonyPatch(typeof(Navigator), "OnSpawn")]
    internal static class AddLiftTravel
    {
        private static void Postfix(Navigator __instance)
        {
            if (LiftNavigation.TransitionId != byte.MaxValue && __instance.NavGridName == GameNavGrids.MINION)
                __instance.transitionDriver.overrideLayers.Add(new LiftTravel(__instance));
        }
    }

    internal sealed class LiftTravel : TransitionDriver.OverrideLayer
    {
        private LiftLine line;
        private Ride ride;

        internal LiftTravel(Navigator nav) : base(nav) { }

        public override void BeginTransition(Navigator nav, Navigator.ActiveTransition transition)
        {
            if (transition.navGridTransition.id != LiftNavigation.TransitionId) return;
            nav.animController.Play(nav.NavGrid.GetIdleAnim(NavType.Floor), KAnim.PlayMode.Loop);
            var nodes = nav.path.nodes;
            if (nav.path.IsValid() && LiftNetwork.Stations.TryGetValue(nodes[0].cell, out var from)
                && LiftNetwork.Stations.TryGetValue(nodes[1].cell, out var to)
                && from.Available && to.Available && from.Line == to.Line)
            {
                line = from.Line;
                ride = new Ride(from.Floor, to.Floor, nav);
                line.Car.Waiting.Add(ride);
                return;
            }

            // 站点可能在寻路后被拆掉。等原版完成本帧的 BeginTransition，再结束这段失效路径。
            GameScheduler.Instance.ScheduleNextGameTick("OniLift.InvalidStop", _ =>
            {
                if (nav != null && ride == null && nav.transitionDriver.GetTransition == transition)
                    nav.Stop(false, true);
            });
        }

        public override void EndTransition(Navigator nav, Navigator.ActiveTransition transition)
        {
            // 原版可能因任务取消、受伤或目标改变而提前终止移动。
            if (ride == null) return;
            line.Cancel(ride);
            line = null;
            ride = null;
        }
    }
}
