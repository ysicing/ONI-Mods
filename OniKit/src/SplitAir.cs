using System;
using System.Collections.Generic;
using KSerialization;
using UnityEngine;
using static OniKit.I18n;

namespace OniKit
{
    internal enum AirMode { AirAuto, AirCool, AirHeat }

    internal static class HeatExchange
    {
        // Sim.MinTemperature 是 0 K，ModifyEnergy 要求传入严格大于 0 的边界。
        internal const float MinimumKelvin = 1f;

        // 正值为室内得热。两端共用同一个能量预算，临近设定值时按实际需要减小功率。
        internal static float Transfer(AirMode mode, float demand, float capacity, float available, float dt,
            bool floor = false)
        {
            if (capacity <= 0 || available <= 0 || Mathf.Abs(demand) <= .5f * capacity ||
                (mode == AirMode.AirCool && demand > 0) || (mode == AirMode.AirHeat && demand < 0)) return 0;
            float limit = Mathf.Min((floor ? 20f : 12f) * dt, available);
            return Mathf.Clamp(demand, -limit, limit);
        }
    }

    [SerializationConfig(MemberSerialization.OptIn)]
    public sealed class SplitAir : KMonoBehaviour, ISim1000ms, IMultiSliderControl
    {
        private static readonly List<SplitAir> Units = new List<SplitAir>();
        private static StatusItem status;
        private const int MaxChannel = 99;
        public bool Indoor;
        [Serialize] private int channel;
        [Serialize] private float target = 295.15f;
        [Serialize] private AirMode mode;
        private int world;
        private bool floor;
        private PrimaryElement body;
        private Overheatable thermal;
        private int[] exchangeCells;
        private SplitAir partner;
        private Operational operational;
        private KBatchedAnimController anim;
        private string state;
        private ISliderControl[] controls;
        private readonly List<int> air = new List<int>();

        protected override void OnPrefabInit()
        {
            base.OnPrefabInit();
            Subscribe((int)GameHashes.CopySettings, CopySettings);
        }

        protected override void OnSpawn()
        {
            base.OnSpawn();
            var building = GetComponent<Building>();
            int cell = building.GetCell();
            world = Grid.WorldIdx[cell];
            // 立式机的出风口在机顶，不能从底座或隔壁格穿墙送风。
            floor = Indoor && building.Def.HeightInCells > 1;
            exchangeCells = floor
                ? new[] { Grid.OffsetCell(cell, 0, building.Def.HeightInCells - 1) }
                : building.PlacementCells;
            operational = GetComponent<Operational>();
            body = GetComponent<PrimaryElement>();
            thermal = GetComponent<Overheatable>();
            anim = GetComponent<KBatchedAnimController>();
            if (channel == 0) channel = FreeChannel();
            Units.Add(this);
            Pair(world, channel);
            if (Indoor) Subscribe((int)GameHashes.RefreshUserMenu, ModeButton);
            if (status == null)
                status = new StatusItem("OniKitSplitAir", T("PairNumber"), T("PairHint"), "",
                    StatusItem.IconType.Info, NotificationType.Neutral, false, OverlayModes.None.ID)
                    .SetResolveStringCallback((_, data) => ((SplitAir)data).StatusText());
            GetComponent<KSelectable>().AddStatusItem(status, this);
        }

        protected override void OnCleanUp()
        {
            if (Units.Remove(this)) Pair(world, channel);
            base.OnCleanUp();
        }

        private string StatusText() => T("AirState", channel, T(state));

        private int FreeChannel()
        {
            foreach (var unit in Units)
                if (unit.world == world && unit.Indoor != Indoor && unit.state == "AirWaiting") return unit.channel;
            for (int i = 1; i <= MaxChannel; i++)
            {
                bool used = false;
                foreach (var unit in Units)
                    if (unit.world == world && unit.channel == i) { used = true; break; }
                if (!used) return i;
            }
            return MaxChannel;
        }

        // 只在建造、改号和拆除时重新配对。同号冲突时整组停机，不能靠载入顺序决定谁换热。
        private static void Pair(int world, int number)
        {
            SplitAir inside = null, outside = null;
            bool conflict = false;
            foreach (var unit in Units)
            {
                if (unit.world != world || unit.channel != number) continue;
                if (unit.Indoor) { conflict |= inside != null; inside = unit; }
                else { conflict |= outside != null; outside = unit; }
            }
            foreach (var unit in Units)
            {
                if (unit.world != world || unit.channel != number) continue;
                unit.partner = conflict ? null : unit.Indoor ? outside : inside;
                unit.SetState(conflict ? "AirConflict" : unit.partner == null ? "AirWaiting" : "AirIdle");
            }
        }

        private void ModeButton(object data)
        {
            if (!Modules.Current.Resources) return;
            var next = mode == AirMode.AirHeat ? AirMode.AirAuto : mode + 1;
            Game.Instance.userMenu.AddButton(gameObject, new KIconButtonMenu.ButtonInfo("action_control",
                T("SwitchAir", T(next.ToString())), () =>
                {
                    mode = next;
                    Game.Instance.userMenu.Refresh(gameObject);
                }, tooltipText: T("AirModeHint", T(mode.ToString()))), 0f);
        }

        private void CopySettings(object data)
        {
            var other = ((GameObject)data).GetComponent<SplitAir>();
            if (!Indoor || other == null || !other.Indoor) return;
            // 两台室内机不能共用一台室外机，复制设置保留目的地的编号。
            mode = other.mode;
            target = other.target;
        }

        public string SidescreenTitleKey => NativeSettings.Key("Adjust");
        public bool SidescreenEnabled() => Modules.Current.Resources;
        public ISliderControl[] sliderControls => controls ?? (controls = Indoor
            ? new ISliderControl[] { new AirSlider(this, true), new AirSlider(this, false) }
            : new ISliderControl[] { new AirSlider(this, false) });

        private sealed class AirSlider : ISliderControl
        {
            private readonly SplitAir unit;
            private readonly bool temperature;
            internal AirSlider(SplitAir unit, bool temperature)
            {
                this.unit = unit;
                this.temperature = temperature;
            }

            public string SliderUnits => temperature ? GameUtil.GetTemperatureUnitSuffix() : "";
            public string SliderTitleKey => NativeSettings.Key(temperature ? "SetPoint" : "PairNumber");
            public string GetSliderTooltip(int index) => T(temperature ? "SetPoint" : "PairHint");
            public string GetSliderTooltipKey(int index) => SliderTitleKey;
            public int SliderDecimalPlaces(int index) => temperature ? 1 : 0;
            public float GetSliderMin(int index) => temperature ? GameUtil.GetConvertedTemperature(223.15f, false) : 1;
            public float GetSliderMax(int index) => temperature ? GameUtil.GetConvertedTemperature(373.15f, false) : MaxChannel;
            public float GetSliderValue(int index) => temperature ? GameUtil.GetConvertedTemperature(unit.target, false) : unit.channel;
            public void SetSliderValue(float value, int index)
            {
                if (float.IsNaN(value) || float.IsInfinity(value)) return;
                value = Mathf.Clamp(value, GetSliderMin(index), GetSliderMax(index));
                if (temperature) { unit.target = GameUtil.GetTemperatureConvertedToKelvin(value); return; }
                int old = unit.channel;
                unit.channel = Mathf.RoundToInt(value);
                if (old == unit.channel || unit.operational == null) return;
                Pair(unit.world, old);
                Pair(unit.world, unit.channel);
            }
        }

        private void SetState(string next)
        {
            // 两次换热之间的短暂断电或红灯会清除原版运行标记，模式不变也要恢复耗电。
            bool active = next == "AirCooling" || next == "AirHeating";
            if (state == next && operational.IsActive == active) return;
            state = next;
            operational.SetActive(active);
            anim.Play(!active ? "off" : state == "AirHeating" ? "heating" : "working", KAnim.PlayMode.Loop);
        }

        // 原版过热会先损坏建筑。空调任一端达到材料修正后的过热温度就暂停换热。
        private bool TooHot => body.Temperature >= thermal.OverheatTemperature;

        public void Sim1000ms(float dt)
        {
            if (!Indoor || partner == null) return;
            string next;
            if (TooHot || partner.TooHot) next = "AirOverheated";
            else if (!Modules.Current.Resources || !operational.IsOperational || !partner.operational.IsOperational)
                next = "AirIdle";
            else next = Exchange(dt);
            SetState(next);
            partner.SetState(next);
        }

        private static float Capacity(int c) => Grid.Mass[c] * Grid.Element[c].specificHeatCapacity;

        private void AddGas(int c)
        {
            if (!Grid.IsValidCellInWorld(c, world) || Grid.Solid[c] || !Grid.Element[c].IsGas ||
                Grid.Mass[c] <= .001f || air.Contains(c) || (Indoor && partner.air.Contains(c))) return;
            air.Add(c);
        }

        private void Sample()
        {
            air.Clear();
            foreach (int c in exchangeCells) AddGas(c);
            if (!Indoor) return;

            // 墙、门和真空会挡住送风。复用列表作为队列。
            int start = 0;
            int radius = floor ? 6 : 4;
            for (int depth = 0; depth < radius && start < air.Count; depth++)
            {
                int end = air.Count;
                for (; start < end; start++)
                {
                    int c = air[start];
                    AddGas(Grid.CellAbove(c));
                    AddGas(Grid.CellBelow(c));
                    AddGas(Grid.CellLeft(c));
                    AddGas(Grid.CellRight(c));
                }
            }
        }

        private string Exchange(float dt)
        {
            partner.Sample();
            if (partner.air.Count == 0) return "AirDry";
            Sample();
            if (air.Count == 0) return "AirDry";

            float capacity = 0, heat = 0, cool = 0;
            foreach (int c in air)
            {
                float massHeat = Capacity(c);
                float delta = (target - Grid.Temperature[c]) * massHeat;
                capacity += massHeat;
                if (delta > 0) heat += delta;
                else cool -= delta;
            }

            float demand = heat - cool;
            // 室外侧每秒最多变温 5 K，稀薄空气会降低换热能力。
            float step = 5f * dt, outsideCapacity = 0;
            foreach (int c in partner.air)
            {
                outsideCapacity += Capacity(c);
                step = Mathf.Min(step, demand > 0 ? Grid.Temperature[c] - HeatExchange.MinimumKelvin :
                    Sim.MaxTemperature - Grid.Temperature[c]);
            }
            float transfer = HeatExchange.Transfer(mode, demand, capacity, outsideCapacity * step, dt, floor);
            if (transfer == 0) return "AirIdle";

            float ratio = Mathf.Abs(transfer) / (transfer > 0 ? heat : cool);
            foreach (int c in air)
            {
                float delta = target - Grid.Temperature[c];
                if (delta * transfer > 0) ChangeEnergy(c, Capacity(c) * delta * ratio, target);
            }
            foreach (int c in partner.air)
                ChangeEnergy(c, -transfer * Capacity(c) / outsideCapacity,
                    transfer > 0 ? HeatExchange.MinimumKelvin : Sim.MaxTemperature);
            return transfer > 0 ? "AirHeating" : "AirCooling";
        }

        private static void ChangeEnergy(int c, float energy, float limit) =>
            SimMessages.ModifyEnergy(c, energy, limit, SimMessages.EnergySourceID.LiquidCooledFan);
    }
}
