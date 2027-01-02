using System.Collections.Generic;
using KSerialization;
using UnityEngine;
using static OniKit.I18n;

namespace OniKit
{
    internal enum FanSpeed { FanLow, FanMedium, FanHigh }

    [SerializationConfig(MemberSerialization.OptIn)]
    public sealed class AirPurifier : KMonoBehaviour, ISim1000ms
    {
        internal const int LowWatts = 30;
        public Kind Model = Kind.AirPurifier;
        private Design design;
        private static StatusItem status;
        [Serialize] private FanSpeed speed;
        private Operational operational;
        private EnergyConsumer power;
        private KBatchedAnimController anim;
        private RangeVisualizer range;
        private int outlet, world;
        private readonly List<int> air = new List<int>();
        private readonly HashSet<int> reachable = new HashSet<int>();

        internal static FanSpeed Next(FanSpeed current) =>
            current == FanSpeed.FanHigh ? FanSpeed.FanLow : current + 1;

        private static int Strength(FanSpeed fan) => 1 << (int)fan;
        internal static float Rate(FanSpeed fan) => .25f * Strength(fan);
        internal static int Watts(FanSpeed fan, bool autoBoost) =>
            autoBoost && fan == FanSpeed.FanLow ? 0 : LowWatts * Strength(fan);
        private FanSpeed AutomaticSpeed => power.IsPowered ? FanSpeed.FanHigh : FanSpeed.FanLow;
        private int Radius => 2 + 2 * (int)speed;

        internal static int GermsToRemove(FanSpeed fan, int count)
        {
            // 向上取整，防止最后几个病菌永远留在格子里。
            int divisor = fan == FanSpeed.FanLow ? 10 : fan == FanSpeed.FanMedium ? 4 : 2;
            return count > 0 ? 1 + (count - 1) / divisor : 0;
        }

        protected override void OnPrefabInit()
        {
            base.OnPrefabInit();
            Subscribe((int)GameHashes.CopySettings, CopySettings);
        }

        protected override void OnSpawn()
        {
            base.OnSpawn();
            design = Design.For(Model);
            outlet = Grid.CellAbove(GetComponent<Building>().GetCell());
            world = Grid.WorldIdx[outlet];
            operational = GetComponent<Operational>();
            power = GetComponent<EnergyConsumer>();
            anim = GetComponent<KBatchedAnimController>();
            range = GetComponent<RangeVisualizer>();
            range.TestLineOfSight = false;
            range.BlockingCb = cell => !reachable.Contains(cell);
            ApplySpeed();
            Subscribe((int)GameHashes.ActiveChanged, _ => PlayAnimation());
            if (!design.GasConverter) Subscribe((int)GameHashes.RefreshUserMenu, SpeedButton);
            if (status == null)
                status = new StatusItem("OniKitPurifier", T("AirPurifier"), "", "",
                    StatusItem.IconType.Info, NotificationType.Neutral, false, OverlayModes.None.ID)
                    .SetResolveStringCallback((_, data) => ((AirPurifier)data).StatusText());
            GetComponent<KSelectable>().AddStatusItem(status, this);
        }

        private string StatusText()
        {
            string mode = design.GasConverter ? T(speed == FanSpeed.FanHigh ? "PurifierBoost" : "PortNormal") :
                T(speed.ToString());
            string state = operational.IsActive ? T("Purifying") + " · " + power.BaseWattageRating + " W" : T("AirIdle");
            return mode + " · " + state;
        }

        private void SpeedButton(object data)
        {
            if (!Modules.Current.Resources) return;
            var next = Next(speed);
            Game.Instance.userMenu.AddButton(gameObject, new KIconButtonMenu.ButtonInfo("action_control",
                T("SwitchAir", T(next.ToString())), () =>
                {
                    speed = next;
                    ApplySpeed();
                    Game.Instance.userMenu.Refresh(gameObject);
                }, tooltipText: T("AirPurifierHint")), 0f);
        }

        private void CopySettings(object data)
        {
            var other = ((GameObject)data).GetComponent<AirPurifier>();
            if (Model != Kind.AirPurifier || other == null || other.Model != Model) return;
            speed = other.speed;
            if (operational != null) ApplySpeed();
        }

        private void ApplySpeed()
        {
            if (design.GasConverter) speed = AutomaticSpeed;
            power.BaseWattageRating = Watts(speed, design.GasConverter);
            range.RangeMin = new Vector2I(-Radius, 1 - Radius);
            range.RangeMax = new Vector2I(Radius, 1 + Radius);
            SampleAir();
            PlayAnimation();
        }

        private void PlayAnimation()
        {
            string clip = speed == FanSpeed.FanLow ? "working" :
                speed == FanSpeed.FanMedium ? "medium" : "high";
            anim.Play(operational.IsActive ? clip : "off", KAnim.PlayMode.Loop);
        }

        private void AddGas(int cell)
        {
            if (Grid.IsValidCellInWorld(cell, world) && !Grid.Solid[cell] && Grid.Element[cell].IsGas &&
                Grid.Mass[cell] > 0 && reachable.Add(cell)) air.Add(cell);
        }

        private void SampleAir()
        {
            // 高亮和实际净化共享同一次搜索。按气流走过的格数计算，无法穿过墙或水封。
            reachable.Clear();
            air.Clear();
            AddGas(outlet);
            int start = 0;
            for (int depth = 0; depth < Radius && start < air.Count; depth++)
            {
                int end = air.Count;
                for (; start < end; start++)
                {
                    int cell = air[start];
                    AddGas(Grid.CellAbove(cell));
                    AddGas(Grid.CellBelow(cell));
                    AddGas(Grid.CellLeft(cell));
                    AddGas(Grid.CellRight(cell));
                }
            }
        }

        private static void Filter(int cell, float kg, int destination, Design model)
        {
            // 多台净化器可能同时取同一格，只返还模拟器实际扣除的质量和温度。
            int ticket = Game.Instance.massConsumedCallbackManager.Add((sample, _) =>
            {
                if (sample.mass <= 0) return;
                if (model.GasConverter)
                {
                    // 按实际吸入量在机身底部掉落固体或瓶装水，回调不依赖建筑仍然存在。
                    var product = ElementLoader.FindElementByHash(model.Product);
                    product.substance.SpawnResource(Grid.CellToPosCBC(destination, Grid.SceneLayer.Ore),
                        sample.mass, sample.temperature, sample.diseaseIdx, sample.diseaseCount);
                    return;
                }
                int target = Grid.Solid[destination] || Grid.Element[destination].IsLiquid ? cell : destination;
                SimMessages.AddRemoveSubstance(target, model.Product, CellEventLogger.Instance.CO2FilterOxygen,
                    sample.mass, sample.temperature, byte.MaxValue, 0, false, -1);
            }, null, "OniKit.AirPurifier").index;
            SimMessages.ConsumeMass(cell, model.InputGas, kg, (byte)1, (byte)1, ticket);
        }

        private bool Purify(float dt)
        {
            int destination = design.GasConverter ? Grid.CellBelow(outlet) : Grid.InvalidCell;
            int source = Grid.InvalidCell;
            bool working = false;
            foreach (int cell in air)
            {
                if (Grid.Element[cell].id == design.InputGas &&
                    (source == Grid.InvalidCell || Grid.Mass[cell] > Grid.Mass[source])) source = cell;
                if (design.GasConverter) continue;
                if (destination == Grid.InvalidCell && Grid.Element[cell].id == SimHashes.Oxygen) destination = cell;
                int count = GermsToRemove(speed, Grid.DiseaseCount[cell]);
                if (count == 0) continue;
                SimMessages.ModifyDiseaseOnCell(cell, Grid.DiseaseIdx[cell], -count);
                working = true;
            }
            if (source == Grid.InvalidCell) return working;
            // 取气请求异步执行，优先选择目标气体最多的格子，减少气体流动造成的空抽。
            if (destination == Grid.InvalidCell) destination = source;
            float remaining = Rate(speed) * dt;
            if (Grid.Mass[source] >= remaining)
            {
                Filter(source, remaining, destination, design);
                return true;
            }
            foreach (int cell in air)
            {
                if (Grid.Element[cell].id != design.InputGas) continue;
                float kg = Mathf.Min(remaining, Grid.Mass[cell]);
                Filter(cell, kg, destination, design);
                remaining -= kg;
                if (remaining <= 0) break;
            }
            return true;
        }

        public void Sim1000ms(float dt)
        {
            if (design.GasConverter && speed != AutomaticSpeed) ApplySpeed();
            else SampleAir();
            bool active = Modules.Current.Resources && operational.IsOperational && Purify(dt);
            operational.SetActive(active);
            if (active && power.BaseWattageRating > 0f)
            {
                // 按本机风速向建筑本体发热，不能改写所有机器共用的 BuildingDef。
                var temperatures = GameComps.StructureTemperatures;
                float heat = .25f * Strength(speed);
                temperatures.ProduceEnergy(temperatures.GetHandle(gameObject), heat * dt, T(Model.ToString()), dt);
            }
        }
    }
}
