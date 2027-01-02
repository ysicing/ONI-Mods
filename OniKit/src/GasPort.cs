using KSerialization;
using UnityEngine;
using static OniKit.I18n;

namespace OniKit
{
    internal enum PortMode { PortNormal, PortBoost, PortAuto }

    [SerializationConfig(MemberSerialization.OptIn)]
    public sealed class GasPort : KMonoBehaviour, ISim200ms
    {
        private const float VentWatts = 220f;
        internal const float IntakeWatts = 120f;
        private static readonly Operational.Flag Enabled =
            new Operational.Flag("OniKitGasPort", Operational.Flag.Type.Requirement);
        private static StatusItem status;
        [Serialize] private PortMode mode;
        private Operational operational;
        private EnergyConsumer power;
        private Storage storage;
        private ElementConsumer intake;
        private int cell, world;
        private bool boosted;
        private readonly int[] cells = new int[9];

        internal static void Configure(GameObject go, bool inlet)
        {
            go.AddOrGet<Storage>().capacityKg = 1f;
            go.AddOrGet<CopyBuildingSettings>();
            go.AddOrGet<RangeVisualizer>();
            go.AddOrGetDef<OperationalController.Def>();
            if (inlet)
            {
                go.AddOrGet<EnergyConsumer>();
                var consumer = go.AddOrGet<ElementConsumer>();
                consumer.configuration = ElementConsumer.Configuration.AllGas;
                consumer.consumptionRate = .5f;
                // 原版只在注册时读取半径。保持单格取样，切换时移动取样点。
                consumer.consumptionRadius = 1;
                consumer.storeOnConsume = true;
                consumer.showInStatusPanel = false;
                var output = go.AddOrGet<ConduitDispenser>();
                output.conduitType = ConduitType.Gas;
                // 堵管停吸后仍需排空缓冲，否则无法恢复。
                output.alwaysDispense = true;
                go.GetComponent<KPrefabID>().AddTag(GameTags.OverlayBehindConduits);
            }
            else
            {
                var requirements = go.GetComponent<RequireInputs>();
                requirements.RequiresPower = false;
                requirements.requireConduitHasMass = false;
                var input = go.AddOrGet<ConduitConsumer>();
                input.conduitType = ConduitType.Gas;
                input.ignoreMinMassCheck = true;
                go.GetComponent<KPrefabID>().AddTag(GameTags.OverlayInFrontOfConduits);
            }
            go.AddOrGet<GasPort>();
        }

        protected override void OnPrefabInit()
        {
            base.OnPrefabInit();
            Subscribe((int)GameHashes.CopySettings, CopySettings);
        }

        protected override void OnSpawn()
        {
            base.OnSpawn();
            cell = GetComponent<Building>().GetCell();
            world = Grid.WorldIdx[cell];
            operational = GetComponent<Operational>();
            power = GetComponent<EnergyConsumer>();
            storage = GetComponent<Storage>();
            intake = GetComponent<ElementConsumer>();
            var range = GetComponent<RangeVisualizer>();
            range.RangeMin = new Vector2I(-1, -1);
            range.RangeMax = new Vector2I(1, 1);
            range.TestLineOfSight = false;
            range.BlockingCb = Blocked;
            ApplyMode();
            Subscribe((int)GameHashes.RefreshUserMenu, ModeButton);
            if (status == null)
                status = new StatusItem("OniKitGasMode", T("PortNormal"), "", "",
                    StatusItem.IconType.Info, NotificationType.Neutral, false, OverlayModes.None.ID)
                    .SetResolveStringCallback((_, data) => ((GasPort)data).ModeText());
            GetComponent<KSelectable>().AddStatusItem(status, this);
        }

        internal static PortMode Next(PortMode current, bool inlet)
        {
            if (current == PortMode.PortNormal) return PortMode.PortBoost;
            if (current == PortMode.PortBoost && !inlet) return PortMode.PortAuto;
            return PortMode.PortNormal;
        }

        internal static bool Boost(PortMode selected, float gasKg, bool powered) =>
            selected == PortMode.PortBoost || (selected == PortMode.PortAuto && powered && gasKg >= 20f);

        private string ModeText()
        {
            if (intake == null && mode == PortMode.PortBoost && !power.IsPowered) return T("PortNoPower");
            string detail = intake != null ? T(boosted ? "IntakeHigh" : "IntakeLow") :
                T(boosted ? "VentHigh" : "VentLow");
            return T(mode.ToString()) + " · " + detail;
        }

        private void ModeButton(object data)
        {
            if (!Modules.Current.Resources) return;
            var next = Next(mode, intake != null);
            Game.Instance.userMenu.AddButton(gameObject, new KIconButtonMenu.ButtonInfo("action_control",
                T("SwitchAir", T(next.ToString())), () =>
                {
                    mode = next;
                    ApplyMode();
                    Game.Instance.userMenu.Refresh(gameObject);
                }, tooltipText: T(intake != null ? "GasIntakeHint" : "PressureVentHint")), 0f);
        }

        private void CopySettings(object data)
        {
            var other = ((GameObject)data).GetComponent<GasPort>();
            if (other == null) return;
            mode = other.mode;
            if (operational != null) ApplyMode();
        }

        private void ApplyMode()
        {
            boosted = Boost(mode, Grid.Element[cell].IsGas ? Grid.Mass[cell] : 0, power.IsPowered);
            if (intake != null)
            {
                power.BaseWattageRating = boosted ? 360f : IntakeWatts;
                intake.consumptionRate = boosted ? 1f : .5f;
                intake.sampleCellOffset = Vector3.zero;
                intake.RefreshConsumptionRate();
            }
            else power.BaseWattageRating = boosted ? VentWatts : 0f;
            bool needsPower = intake == null && mode == PortMode.PortBoost;
            operational.SetFlag(Enabled, Modules.Current.Resources && (!needsPower || power.IsPowered));
            if (!operational.IsOperational) operational.SetActive(false);
        }

        private bool Open(int x, int y)
        {
            if (!Grid.IsCellOffsetValid(cell, x, y)) return false;
            int c = Grid.OffsetCell(cell, x, y);
            return Grid.IsValidCellInWorld(c, world) && !Grid.Solid[c] &&
                (Grid.Element[c].IsGas || Grid.Element[c].IsVacuum);
        }

        private bool Reachable(int x, int y)
        {
            // 对角格必须经由至少一个相邻的通气格，不能穿过封死的墙角。
            if (x != 0 && y != 0 && (!boosted || (!Open(x, 0) && !Open(0, y)))) return false;
            return Open(x, y);
        }

        private bool Blocked(int target)
        {
            var offset = Grid.CellToXY(target) - Grid.CellToXY(cell);
            return !Open(0, 0) || !Reachable(offset.x, offset.y);
        }

        private int CollectCells()
        {
            if (!Open(0, 0)) return 0;
            int count = 0;
            for (int y = -1; y <= 1; y++)
            {
                for (int x = -1; x <= 1; x++)
                    if (Reachable(x, y)) cells[count++] = Grid.OffsetCell(cell, x, y);
            }
            return count;
        }

        private bool Pump(int count)
        {
            if (storage.IsFull() || !power.IsPowered) return false;
            int source = cell;
            for (int i = 0; i < count; i++)
                if (Grid.Mass[cells[i]] > Grid.Mass[source]) source = cells[i];
            if (Grid.Mass[source] <= 0 || !Grid.Element[source].IsGas) return false;
            var offset = Grid.CellToPos(source) - Grid.CellToPos(cell);
            if (offset != intake.sampleCellOffset)
            {
                intake.sampleCellOffset = offset;
                intake.RefreshConsumptionRate();
            }
            return true;
        }

        private bool Release(int count, float dt)
        {
            var gas = storage.FindFirstWithMass(GameTags.Gas, 0f);
            if (gas == null) return false;
            var element = gas.Element;
            storage.ConsumeAndGetDisease(element.tag, dt, out float kg, out var germs, out float kelvin);
            if (kg <= 0) return false;
            // 按剩余格数分摊，最后一格接收余数，不能复制气包或丢掉整数病菌。
            for (int i = 0; i < count; i++)
            {
                float mass = kg / (count - i);
                int disease = germs.count / (count - i);
                SimMessages.AddRemoveSubstance(cells[i], element.id, CellEventLogger.Instance.ExhaustSimUpdate,
                    mass, kelvin, germs.idx, disease, true, -1);
                kg -= mass;
                germs.count -= disease;
            }
            return true;
        }

        public void Sim200ms(float dt)
        {
            if (intake == null && mode != PortMode.PortNormal) ApplyMode();
            int count = operational.IsOperational ? CollectCells() : 0;
            operational.SetActive(count > 0 && (intake != null ? Pump(count) : Release(count, dt)));
        }
    }
}
