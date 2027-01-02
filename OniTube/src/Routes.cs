using static OniTube.I18n;

namespace OniTube
{
    internal static class Routes
    {
        // 分段试算时沿用原版门禁和装备判断。第一段只走到入口，第二段要求从该入口发射。
        private sealed class ProbeAbilities : MinionPathFinderAbilities
        {
            private readonly int launch;

            internal ProbeAbilities(Navigator nav, int launch) : base(nav)
            {
                this.launch = launch;
            }

            public override bool TraversePath(ref PathFinder.PotentialPath path, int from_cell,
                NavType from_nav_type, int cost, int transition_id, bool submerged)
            {
                if (launch < 0 && path.navType == NavType.Tube) return false;
                if (from_cell == launch && from_nav_type == NavType.Floor && path.navType != NavType.Tube)
                    return false;
                return base.TraversePath(ref path, from_cell, from_nav_type, cost, transition_id, submerged);
            }
        }

        private sealed class EntranceQuery : PathFinderQuery
        {
            internal PathFinder.PotentialPath.Flags Flags;
            private int best = int.MaxValue;

            public override bool IsMatch(int cell, int parent_cell, int cost, PathFinder.PotentialPath.Flags flags)
            {
                if (!Grid.HasTubeEntrance[cell] || cost >= best) return false;
                best = cost;
                Flags = flags;
                return true;
            }
        }

        private static PathFinder.Path Find(Navigator nav, PathFinder.PotentialPath start,
            PathFinderQuery target, int launch = -1)
        {
            // 不复用或覆盖复制人的当前路径、目标、预约和寻路能力。
            var path = new PathFinder.Path();
            var abilities = new ProbeAbilities(nav, launch);
            abilities.Refresh();
            PathFinder.UpdatePath(nav.NavGrid, abilities, start, target, ref path);
            return path;
        }

        private static TubeInspector InspectorAt(int cell)
        {
            var building = Grid.Objects[cell, (int)ObjectLayer.Building];
            return building == null ? null : building.GetComponent<TubeInspector>();
        }

        internal static Report Inspect(Navigator nav)
        {
            var nodes = nav.path.nodes;
            if (nav.CurrentNavType == NavType.Tube) return new Report(T("Inside"));
            if (!nav.IsMoving() || !nav.path.IsValid()) return new Report(T("Idle"));
            int tube = nodes.FindIndex(n => n.navType == NavType.Tube);
            if (tube == 0) return new Report(T("Inside"));
            if (tube > 0)
            {
                // 旧路径仍可能指向刚刚停用、拆除或名额已用完的入口。
                int cell = nodes[tube - 1].cell;
                var planned = InspectorAt(cell);
                if (planned == null) return new Report(T("Removed"), cell);
                var problem = planned.Inspect(nav);
                return problem == null ? new Report(T("Planned"), cell)
                    : new Report(T("Interrupted") + "\n" + problem.Text, problem.Focus);
            }

            var origin = new PathFinder.PotentialPath(nodes[0].cell, nodes[0].navType, nav.flags);
            int target = nodes[nodes.Count - 1].cell;
            var query = new EntranceQuery();
            var walk = Find(nav, origin, query);
            if (walk.nodes == null || walk.nodes.Count == 0) return new Report(T("Unreachable"));
            var end = walk.nodes[walk.nodes.Count - 1];
            var inspector = InspectorAt(end.cell);
            if (inspector == null || end.navType != NavType.Floor) return new Report(T("Unreachable"));
            var failure = inspector.Inspect(nav);
            if (failure != null) return new Report(T("Nearby") + "\n" + failure.Text, failure.Focus);

            var launch = new PathFinder.PotentialPath(end.cell, NavType.Floor, query.Flags);
            var ride = Find(nav, launch, new CellQuery().Reset(target), end.cell);
            if (!ride.IsValid() || ride.nodes[1].navType != NavType.Tube)
                return new Report(T("NoRoute"), end.cell);

            var direct = Find(nav, origin, new CellQuery().Reset(target));
            if (!direct.IsValid()) return new Report(T("Changed"), end.cell);
            int via = walk.cost + ride.cost;
            string reason = direct.cost < via ? "Cheaper" : direct.cost == via ? "Equal" : "Changed";
            return new Report(T(reason) + "\n\n" + T("Costs", direct.cost, via), end.cell);
        }
    }
}
