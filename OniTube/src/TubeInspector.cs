using UnityEngine;
using static OniTube.I18n;

namespace OniTube
{
    // 只记最近一次入口不可用的原因，读档后从头观察。完整路线仅在点击时检查。
    [SkipSaveFileSerialization]
    internal sealed class TubeInspector : KMonoBehaviour, ISim200ms
    {
        private TravelTubeEntrance entry;
        private EnergyConsumerSelfSustaining power;
        private Operational operation;
        private BuildingEnabledButton button;
        private int cell, port;
        private string lastIssue;
        private float lastTime;

        protected override void OnSpawn()
        {
            base.OnSpawn();
            entry = GetComponent<TravelTubeEntrance>();
            power = GetComponent<EnergyConsumerSelfSustaining>();
            operation = GetComponent<Operational>();
            button = GetComponent<BuildingEnabledButton>();
            cell = Grid.PosToCell(this);
            port = Grid.OffsetCell(cell, new CellOffset(0, 2));
            Subscribe((int)GameHashes.RefreshUserMenu, Menu);
        }

        private void Menu(object data)
        {
            Game.Instance.userMenu.AddButton(gameObject, new KIconButtonMenu.ButtonInfo("action_control",
                T("Scan"), () => Inspect().Show(T("Name")), tooltipText: T("ScanTip")), 0f);
        }

        public void Sim200ms(float dt)
        {
            if (Grid.HasUsableTubeEntrance(cell, -1)) return;
            lastIssue = UnavailableReason();
            lastTime = GameClock.Instance.GetTime();
        }

        private string UnavailableReason()
        {
            if (button != null && !button.IsEnabled) return "Disabled";
            if (operation.Flags.TryGetValue(LogicOperationalController.LogicOperationalFlag, out bool signal)
                && !signal) return "Signal";
            if (!Grid.IsValidCell(port) || !Grid.HasTube[port] ||
                Game.Instance.travelTubeSystem.GetConnections(port, true) != UtilityConnections.Up)
                return "Port";
            // 原版入口可以靠存电发射。外部断电不能直接判定为停用。
            if (!entry.HasLaunchPower && !power.IsExternallyPowered)
                return power.IsConnected ? "NoPower" : "NoWire";
            if (!operation.IsOperational) return "Stopped";
            return entry.AvailableJoules < entry.UsageJoules ? "Charging" : "Booked";
        }

        internal Report Inspect(Navigator nav = null)
        {
            var grid = Pathfinding.Instance.GetNavGrid(GameNavGrids.MINION);
            var scan = TubeScan.Inspect(cell, port, grid.Links, grid.maxLinksPerCell);
            // 通用检查针对新来者。检查特定复制人时要保留其已经预约的名额。
            bool usable = nav != null ? entry.IsTraversable(nav) : Grid.HasUsableTubeEntrance(cell, -1);
            string issue = usable ? null : UnavailableReason();
            int focus = cell;
            if (issue == "Port") focus = port;
            if (issue == null && !scan.Connected)
            {
                issue = "NoLink";
                focus = port;
            }
            if (issue == null && scan.ExitCount == 0)
            {
                issue = "NoExit";
                focus = scan.End;
            }
            if (nav != null && issue == null) return null;

            string result = T(issue ?? "Ready");
            if (issue != null) result += "\n" + T(issue + "Tip");
            result += "\n\n" + T("Charge", entry.AvailableJoules / 1000f, entry.UsageJoules / 1000f);
            if (scan.Connected) result += "\n" + T("Outlets", scan.ExitCount);
            if (issue == null)
            {
                focus = scan.Exit;
                if (!power.IsExternallyPowered) result += "\n" + T("Battery");
                if (lastIssue != null)
                {
                    int age = Mathf.Max(0, Mathf.RoundToInt(GameClock.Instance.GetTime() - lastTime));
                    result += "\n" + T("History", age, T(lastIssue));
                }
            }
            return new Report(result, focus);
        }
    }
}
