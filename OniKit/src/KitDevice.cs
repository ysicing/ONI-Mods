using System;
using System.Collections.Generic;
using KSerialization;
using UnityEngine;
using static OniKit.I18n;

namespace OniKit
{
    [SerializationConfig(MemberSerialization.OptIn)]
    public sealed partial class KitDevice : KMonoBehaviour, ISim200ms
    {
        public Kind Kind;
        [Serialize] internal bool Running;
        [Serialize] internal string Product;
        [Serialize] internal float Amount;
        [Serialize] internal float Celsius = 22f;
        [Serialize] internal int Radius = 5;
        [Serialize] internal int ColorIndex, Pattern;
        [Serialize] internal int NightPercent = 100;
        [Serialize] internal EightDirection Direction = EightDirection.Up;
        [Serialize] private bool initialized;

        internal Design Design => Design.For(Kind);
        private Operational operational;
        private Building building;
        private Storage storage;
        private Generator generator;
        private float elapsed;
        internal Light2D Lamp { get; private set; }
        private Artwork art;

        protected override void OnSpawn()
        {
            base.OnSpawn();
            building = GetComponent<Building>();
            operational = GetComponent<Operational>();
            storage = GetComponent<Storage>();
            generator = GetComponent<Generator>();
            Lamp = GetComponent<Light2D>();
            if (!initialized) Defaults();
            InitSettings();
            if (Kind == Kind.Display) return;
            if (Design.HasControls) Subscribe((int)GameHashes.RefreshUserMenu, RefreshMenu);
            if (Design.Group == Module.Art)
            {
                art = new Artwork(this);
                RefreshArt();
            }
        }

        private void Defaults()
        {
            initialized = true;
            Running = Design.StartsRunning;
            switch (Kind)
            {
                case Kind.Power: Amount = 1000; break;
                case Kind.GasSource: Product = "Oxygen"; Amount = 1; break;
                case Kind.LiquidSource: Product = "Water"; Amount = 10; break;
                case Kind.Rail: Product = "Dirt"; Amount = 20; break;
                case Kind.Bin: Product = "Dirt"; break;
                case Kind.Radbolt: Amount = 50; break;
                case Kind.Grow: Amount = 10000; Radius = 7; break;
                case Kind.Night: Amount = 1000; NightPercent = 10; break;
                case Kind.Mood: Amount = 500; ColorIndex = 2; break;
                default: Amount = 1800; break;
            }
        }

        private void RefreshMenu(object data)
        {
            if (Panel.Instance == null || !Modules.Current.Enabled(Design.Group)) return;
            Game.Instance.userMenu.AddButton(gameObject, new KIconButtonMenu.ButtonInfo("action_control",
                "OniKit · " + T("Adjust"), () => Panel.Instance.OpenDevice(this),
                tooltipText: T(Kind.ToString())), 0f);
        }

        internal void RefreshArt()
        {
            if (art != null)
                art.Refresh(Running && Modules.Current.Art && operational.IsOperational,
                    GameClock.Instance != null && GameClock.Instance.IsNighttime());
        }

        public void Sim200ms(float dt)
        {
            if (Kind == Kind.Display) return;
            if (art != null) { RefreshArt(); return; }
            if (!Running || !Modules.Current.Resources || !operational.IsOperational)
            {
                ShowState(false);
                return;
            }
            if (Kind == Kind.Heater)
            {
                // 只加热炉体所在格，真空中不产生热量。
                int cell = building.GetCell();
                bool heat = Grid.Mass[cell] > 0 && Grid.Temperature[cell] < 313.15f;
                if (heat) SimMessages.ModifyEnergy(cell, 18f * dt, 313.15f, SimMessages.EnergySourceID.Burner);
                ShowState(heat);
                return;
            }
            if (Kind == Kind.Power)
            {
                float joules = Mathf.Min(Amount * dt, generator.Capacity - generator.JoulesAvailable);
                if (joules > 0) generator.GenerateJoules(joules, false);
                ShowState(joules > 0);
                return;
            }
            if (Kind == Kind.GasSource || Kind == Kind.LiquidSource || Kind == Kind.GasSink || Kind == Kind.LiquidSink)
            {
                Fluid(dt);
                return;
            }
            elapsed += dt;
            if (elapsed < (Kind == Kind.Radbolt ? 2f : 1f)) return;
            elapsed = 0;
            if (Kind == Kind.Rail || Kind == Kind.RailSink) ShowState(Rail());
            else if (Kind == Kind.Radbolt) ShowState(Launch());
            else if (Kind == Kind.Bin || Design.Bottles) ShowState(Discard());
            else if (Design.Inventory)
            {
                Refill();
                ShowState(storage != null && storage.items.Count > 0);
            }
        }

        private void Fluid(float dt)
        {
            bool gas = Kind == Kind.GasSource || Kind == Kind.GasSink;
            var flow = gas ? Game.Instance.gasConduitFlow : Game.Instance.liquidConduitFlow;
            int cell = Design.Sink ? building.GetUtilityInputCell() : building.GetUtilityOutputCell();
            if (!flow.HasConduit(cell)) { ShowState(false); return; }
            var contents = flow.GetContents(cell);
            if (Design.Sink)
            {
                if (contents.mass > 0)
                {
                    flow.RemoveElement(cell, contents.mass);
                    ShowState(true);
                }
                else ShowState(false);
                return;
            }
            if (ElementLoader.elementTagTable.TryGetValue(new Tag(Product), out var e) && (gas ? e.IsGas : e.IsLiquid)
                && (contents.mass == 0 || contents.element == e.id))
                ShowState(flow.AddElement(cell, e.id, Amount * dt, Celsius + 273.15f, byte.MaxValue, 0) > 0);
            else ShowState(false);
        }

        private bool Rail()
        {
            var flow = Game.Instance.solidConduitFlow;
            int cell = Design.Sink ? building.GetUtilityInputCell() : building.GetUtilityOutputCell();
            if (!flow.HasConduit(cell)) return false;
            bool full = flow.GetContents(cell).pickupableHandle.IsValid();
            if (Design.Sink)
            {
                if (!full) return false;
                var item = flow.RemovePickupable(cell);
                if (item == null) return false;
                Util.KDestroyGameObject(item.gameObject);
                return true;
            }
            else if (!full && ElementLoader.elementTagTable.TryGetValue(new Tag(Product), out var e) && e.IsSolid)
            {
                // 固体不是装瓶物。禁止与地面堆合并，否则会把玩家原有资源一并送上轨道。
                var chunk = e.substance.SpawnResource(Grid.CellToPosCBC(cell, Grid.SceneLayer.Ore),
                    Amount, StockCatalog.Temperature(e), byte.MaxValue, 0, true, true, false);
                var pickup = chunk != null ? chunk.GetComponent<Pickupable>() : null;
                if (pickup != null)
                {
                    flow.AddPickupable(cell, pickup);
                    return true;
                }
                Running = false;
            }
            return false;
        }

        private bool Launch()
        {
            int cell = building.GetHighEnergyParticleOutputCell();
            if (!Grid.IsValidCell(cell) || Grid.Solid[cell]) return false;
            var obj = GameUtil.KInstantiate(Assets.GetPrefab(HighEnergyParticleConfig.ID),
                Grid.CellToPosCCC(cell, Grid.SceneLayer.FXFront2), Grid.SceneLayer.FXFront2);
            obj.SetActive(true);
            var bolt = obj.GetComponent<HighEnergyParticle>();
            bolt.payload = Amount;
            bolt.SetDirection(Direction);
            return true;
        }

        internal static float Deficit(float target, float stored, float capacity) =>
            Math.Max(0, Math.Min(capacity, target - stored));

        private bool Discard()
        {
            // 垃圾桶只处理自身脚下的指定散装材料，不扫描整个星球或其他容器。
            var trash = new List<Pickupable>();
            foreach (var item in Materials.At(building.GetCell()))
            {
                if (Design.Bottles)
                {
                    if (item.GetComponent<SubstanceChunk>() == null) continue;
                    var element = item.GetComponent<PrimaryElement>().Element;
                    if (Kind == Kind.BottleBin ? element.IsLiquid : element.IsGas) trash.Add(item);
                }
                else if (item.GetComponent<KPrefabID>().PrefabTag == new Tag(Product)) trash.Add(item);
            }
            foreach (var item in trash) Util.KDestroyGameObject(item.gameObject);
            return trash.Count > 0;
        }
    }
}
