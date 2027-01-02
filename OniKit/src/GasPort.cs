using System.Collections.Generic;
using HarmonyLib;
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
        private const float NormalLimit = 20f;
        private const float BoostLimit = 100f;
        internal const float IntakeWatts = 120f;
        private static readonly Operational.Flag Enabled =
            new Operational.Flag("OniKitGasPort", Operational.Flag.Type.Requirement);
        // 排气消息要等模拟器推进后才反映到 Grid.Mass。同一步内相邻的排气口不能重复占用余量。
        private static readonly Dictionary<int, float> PendingGas = new Dictionary<int, float>();

        [HarmonyPatch(typeof(SimMessages), nameof(SimMessages.NewGameFrame))]
        private static class VentFrame
        {
            private static void Postfix(float elapsed_seconds)
            {
                if (elapsed_seconds > 0 && PendingGas.Count > 0) PendingGas.Clear();
            }
        }

        private static StatusItem status;
        [Serialize] private PortMode mode;
        private Operational operational;
        private EnergyConsumer power;
        private Storage storage;
        private ElementConsumer intake;
        private KBatchedAnimController ventAnim;
        private int airflowTicks;
        private bool overpressure;
        private float[] room;
        private int cell, world;
        private bool boosted;
        private readonly int[] cells = new int[9];

        internal static void Configure(GameObject go, bool inlet)
        {
            go.AddOrGet<Storage>().capacityKg = 1f;
            go.AddOrGet<CopyBuildingSettings>();
            go.AddOrGet<RangeVisualizer>();
            if (inlet)
            {
                go.AddOrGetDef<OperationalController.Def>();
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
            if (intake == null)
            {
                ventAnim = GetComponent<KBatchedAnimController>();
                ventAnim.Play("off");
                room = new float[cells.Length];
            }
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
            selected == PortMode.PortBoost || (selected == PortMode.PortAuto && powered && gasKg >= NormalLimit);

        internal static float Room(float mass, bool boost, float pending = 0f) =>
            Mathf.Max(0f, (boost ? BoostLimit : NormalLimit) - mass - pending);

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
            return !Open(0, 0) || !Reachable(offset.x, offset.y) ||
                (intake == null && Room(Grid.Mass[target], boosted) <= 0);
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

        private int ReceivingCells(int count)
        {
            int open = 0;
            for (int i = 0; i < count; i++)
            {
                int target = cells[i];
                PendingGas.TryGetValue(target, out float pending);
                float space = Room(Grid.Mass[target], boosted, pending);
                if (space <= 0) continue;
                cells[open] = target;
                room[open++] = space;
            }
            bool full = count > 0 && open == 0;
            if (overpressure != full)
            {
                overpressure = full;
                GetComponent<KSelectable>().ToggleStatusItem(Db.Get().BuildingStatusItems.GasVentOverPressure, full);
            }
            return open;
        }

        private bool Release(int count, float dt)
        {
            var gas = storage.FindFirstWithMass(GameTags.Gas, 0f);
            if (gas == null) return false;
            // 先算出真正能排出的总量。优先填满余量不足的格子，剩余气体再均分。
            float capacity = 0;
            bool limited = false;
            for (int i = 0; i < count; i++)
            {
                capacity += room[i];
                if (room[i] < dt) limited = true;
            }
            if (limited) System.Array.Sort(room, cells, 0, count);
            var element = gas.Element;
            storage.ConsumeAndGetDisease(element.tag, Mathf.Min(dt, capacity), out float kg, out var germs, out float kelvin);
            if (kg <= 0) return false;
            for (int i = 0; i < count && kg > 0; i++)
            {
                float mass = Mathf.Min(room[i], kg / (count - i));
                int disease = i == count - 1 ? germs.count : (int)(germs.count * (double)mass / kg);
                PendingGas.TryGetValue(cells[i], out float pending);
                PendingGas[cells[i]] = pending + mass;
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
            if (intake != null)
            {
                operational.SetActive(count > 0 && Pump(count));
                return;
            }

            count = ReceivingCells(count);
            // 接通空管也满足运行条件，只有实际排出气体才启动动画和耗电。
            bool emitted = count > 0 && Release(count, dt);
            operational.SetActive(emitted);
            if (emitted)
            {
                float speed = boosted ? 3f : 2f;
                if (airflowTicks == 0 || ventAnim.GetPlaySpeed() != speed)
                    ventAnim.Play("working", KAnim.PlayMode.Loop, speed);
                // 气包之间可能短暂停供。用 5 次 200 ms 更新衔接一秒内的气流，不延长耗电。
                airflowTicks = 5;
            }
            else if (airflowTicks > 0)
            {
                // 红灯、断电停机或堵住出口时不保留尾流。
                airflowTicks = count > 0 ? airflowTicks - 1 : 0;
                if (airflowTicks == 0) ventAnim.Play("off");
            }
        }
    }
}
