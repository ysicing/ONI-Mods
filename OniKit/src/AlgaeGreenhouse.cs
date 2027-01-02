using UnityEngine;
using static OniKit.I18n;

namespace OniKit
{
    public sealed class AlgaeGreenhouseConfig : KitConfig
    {
        private const int Lux = 1000;
        private const float Range = 2f;

        public AlgaeGreenhouseConfig() : base(Kind.AlgaeGreenhouse) { }

        public override BuildingDef CreateBuildingDef()
        {
            var def = base.CreateBuildingDef();
            def.RequiresPowerInput = true;
            def.PowerInputOffset = CellOffset.none;
            def.EnergyConsumptionWhenActive = AlgaeGreenhouse.GrowWatts;
            def.ExhaustKilowattsWhenActive = .125f;
            def.InputConduitType = def.OutputConduitType = ConduitType.Liquid;
            def.UtilityInputOffset = new CellOffset(-1, 0);
            def.UtilityOutputOffset = new CellOffset(1, 0);
            def.ViewMode = OverlayModes.LiquidConduits.ID;
            def.BaseDecor = 10;
            def.BaseDecorRadius = 3;
            GeneratedBuildings.RegisterWithOverlay(OverlayScreen.LiquidVentIDs, def.PrefabID);
            return def;
        }

        public override void DoPostConfigurePreview(BuildingDef def, GameObject go)
        {
            var light = go.AddOrGet<LightShapePreview>();
            light.shape = LightShape.Circle;
            light.radius = Range;
            light.lux = Lux;
            light.offset = new CellOffset(0, 2);
        }

        public override void ConfigureBuildingTemplate(GameObject go, Tag prefab_tag)
        {
            var store = go.AddOrGet<Storage>();
            store.capacityKg = AlgaeGreenhouse.WaterCapacity + AlgaeGreenhouse.GasCapacity +
                AlgaeGreenhouse.HarvestAt + AlgaeGreenhouse.WasteCapacity;
            store.showInUI = true;
            store.SetDefaultStoredItemModifiers(Storage.StandardSealedStorage);
            // 只请求一批启动用的藻类。之后优先循环利用产物，不让搬运任务填满收获空间。
            Delivery(store, SimHashes.Algae, 1f, AlgaeGreenhouse.AlgaeIn);
            Delivery(store, SimHashes.Water, 72f, 12f);
            var converter = go.AddOrGet<ElementConverter>();
            converter.SetStorage(store);
            converter.consumedElements = new[]
            {
                new ElementConverter.ConsumedElement(SimHashes.Algae.CreateTag(), AlgaeGreenhouse.AlgaeIn),
                new ElementConverter.ConsumedElement(SimHashes.Water.CreateTag(), AlgaeGreenhouse.WaterIn),
                new ElementConverter.ConsumedElement(SimHashes.CarbonDioxide.CreateTag(), AlgaeGreenhouse.CarbonIn)
            };
            // 由原版一起结算三种原料、温度和病菌。藻类回到同一库存，只有氧气直接排到环境。
            converter.outputElements = new[]
            {
                new ElementConverter.OutputElement(AlgaeGreenhouse.AlgaeOut, SimHashes.Algae, 0, false, true),
                new ElementConverter.OutputElement(AlgaeGreenhouse.OxygenOut, SimHashes.Oxygen, 0, false, false, 0, 3),
                new ElementConverter.OutputElement(AlgaeGreenhouse.WasteOut, SimHashes.DirtyWater, 0, false, true)
            };
        }

        private static void Delivery(Storage store, SimHashes element, float capacity, float refill)
        {
            var delivery = store.gameObject.AddComponent<ManualDeliveryKG>();
            delivery.SetStorage(store);
            delivery.RequestedItemTag = element.CreateTag();
            delivery.capacity = capacity;
            delivery.refillMass = refill;
            delivery.MinimumMass = Mathf.Min(10f, capacity);
            delivery.choreTypeIDHash = Db.Get().ChoreTypes.FetchCritical.IdHash;
            delivery.operationalRequirement = Operational.State.Functional;
        }

        public override void DoPostConfigureComplete(GameObject go)
        {
            // 原版管道组件强制接管，且会把其他液体也送进储罐。这里的两个端口都可选。
            go.GetComponent<RequireInputs>().RequiresInputConduit = false;
            Object.DestroyImmediate(go.GetComponent<RequireOutputs>());
            Object.DestroyImmediate(go.GetComponent<ConduitConsumer>());
            Object.DestroyImmediate(go.GetComponent<ConduitDispenser>());
            go.AddOrGet<LogicOperationalController>();
            go.AddOrGet<EnergyConsumer>();
            var light = go.AddOrGet<Light2D>();
            light.autoRespondToOperational = true;
            light.drawOverlay = true;
            light.shape = LightShape.Circle;
            light.Range = Range;
            light.Lux = Modules.Current.Resources ? Lux : 0;
            light.FalloffRate = .5f;
            light.Offset = new Vector2(0, 2);
            light.Color = new Color(.42f, .52f, .32f);
            light.overlayColour = Color.white;
            go.AddOrGet<AlgaeGreenhouse>();
        }
    }

    public sealed class AlgaeGreenhouse : KMonoBehaviour, ISim200ms
    {
        internal const float AlgaeIn = .18f, WaterIn = .12f, CarbonIn = .15f;
        internal const float AlgaeOut = .2f, OxygenOut = .05f, WasteOut = .2f;
        internal const float WaterCapacity = 360f, GasCapacity = 60f, HarvestAt = 90f, WasteCapacity = 10f;
        internal const float GrowWatts = 140f, IdleWatts = 20f;
        private static StatusItem status;
        private Storage store;
        private Operational operational;
        private EnergyConsumer power;
        private ElementConverter converter;
        private KBatchedAnimController anim;
        private ManualDeliveryKG seedDelivery, waterDelivery;
        private int center, inlet, outlet, vent;
        private string state;
        private float pendingWater, pendingGas;

        protected override void OnSpawn()
        {
            base.OnSpawn();
            store = GetComponent<Storage>();
            operational = GetComponent<Operational>();
            power = GetComponent<EnergyConsumer>();
            converter = GetComponent<ElementConverter>();
            converter.SetWorkSpeedMultiplier(0f);
            anim = GetComponent<KBatchedAnimController>();
            var building = GetComponent<Building>();
            center = building.GetCell();
            inlet = building.GetUtilityInputCell();
            outlet = building.GetUtilityOutputCell();
            vent = Grid.OffsetCell(center, 0, 3);
            foreach (var request in GetComponents<ManualDeliveryKG>())
            {
                if (request.RequestedItemTag == SimHashes.Algae.CreateTag()) seedDelivery = request;
                if (request.RequestedItemTag == SimHashes.Water.CreateTag()) waterDelivery = request;
            }
            // 教程根据这份清单判断殖民地是否已经建造制氧设备。
            if (Modules.Current.Resources) Tutorial.Instance.oxygenGenerators.Add(gameObject);
            if (status == null)
                status = new StatusItem("OniKitAlgaeGreenhouse", T("AlgaeGreenhouse"), T("AlgaeGreenhouseHint"), "",
                    StatusItem.IconType.Info, NotificationType.Neutral, false, OverlayModes.None.ID)
                    .SetResolveStringCallback((_, data) => ((AlgaeGreenhouse)data).StatusText());
            GetComponent<KSelectable>().AddStatusItem(status, this);
            Subscribe((int)GameHashes.ActiveChanged, UpdateAnimation);
            UpdateAnimation(null);
        }

        protected override void OnCleanUp()
        {
            Tutorial.Instance?.oxygenGenerators.Remove(gameObject);
            base.OnCleanUp();
        }

        private string StatusText() => !operational.IsActive ? T("AirIdle") :
            T(state) + " · " + power.BaseWattageRating + " W";

        private void UpdateAnimation(object data)
        {
            string clip = !operational.IsActive ? "off" : state == "AlgaeGrowing" ? "working" : "on";
            anim.Play(clip, KAnim.PlayMode.Loop);
        }

        // 每个格子只取实际可用的量，多个进水点共用一个预算。在途的质量也要预留罐容。
        private float Absorb(int cell, SimHashes element, float budget)
        {
            if (budget <= 0 || Grid.Element[cell].id != element || Grid.Mass[cell] <= 0) return 0f;
            float kg = Mathf.Min(budget, Grid.Mass[cell]);
            RequestSample(cell, element, kg);
            return kg;
        }

        private void RequestSample(int cell, SimHashes element, float kg)
        {
            bool water = element == SimHashes.Water;
            if (water) pendingWater += kg;
            else pendingGas += kg;
            int ticket = Game.Instance.massConsumedCallbackManager.Add((sample, _) =>
            {
                if (water) pendingWater -= kg;
                else pendingGas -= kg;
                if (sample.mass <= 0) return;
                // 等待模拟器回调时可能收到补货或被拆除。剩余质量和病菌退回原格。
                float capacity = water ? WaterCapacity : GasCapacity;
                float room = store == null ? 0f : Mathf.Max(0f, capacity - store.GetMassAvailable(element));
                float received = Mathf.Min(room, sample.mass);
                int germs = received == sample.mass ? sample.diseaseCount :
                    (int)(sample.diseaseCount * (double)received / sample.mass);
                if (received < sample.mass)
                    SimMessages.AddRemoveSubstance(cell, element, CellEventLogger.Instance.ExhaustSimUpdate,
                        sample.mass - received, sample.temperature, sample.diseaseIdx, sample.diseaseCount - germs, false, -1);
                if (received <= 0) return;
                if (water)
                    store.AddLiquid(element, received, sample.temperature, sample.diseaseIdx, germs, true, false);
                else
                    store.AddGasChunk(element, received, sample.temperature, sample.diseaseIdx, germs, true, false);
            }, null, "OniKit.AlgaeGreenhouse").index;
            SimMessages.ConsumeMass(cell, element, kg, 1, 1, ticket);
        }

        private static void SetDeliveryPaused(ManualDeliveryKG delivery, bool paused)
        {
            if (delivery.IsPaused == paused) return;
            delivery.Pause(paused, "OniKitAlgaeSupply");
            if (!paused) delivery.UpdateDeliveryState();
        }

        private void Supply(float dt, ConduitFlow flow)
        {
            float room = WaterCapacity - store.GetMassAvailable(SimHashes.Water) - pendingWater;
            float water = Mathf.Min(room, 1.2f * dt);
            float gas = Mathf.Min(GasCapacity - store.GetMassAvailable(SimHashes.CarbonDioxide) - pendingGas, .1f * dt);
            bool pipe = flow.HasConduit(inlet);
            bool wet = false;
            for (int x = -1; x <= 1; x++)
            {
                int floor = Grid.OffsetCell(center, x, 0);
                wet |= Grid.Element[floor].id == SimHashes.Water && Grid.Mass[floor] > 0;
                float taken = Absorb(floor, SimHashes.Water, water);
                water -= taken;
                room -= taken;
                gas -= Absorb(floor, SimHashes.CarbonDioxide, gas);
                gas -= Absorb(Grid.CellAbove(floor), SimHashes.CarbonDioxide, gas);
            }
            SetDeliveryPaused(waterDelivery, pipe || wet);
            if (!pipe || room <= 0 || flow.GetContents(inlet).element != SimHashes.Water) return;
            var packet = flow.RemoveElement(inlet, Mathf.Min(room, 10f * dt));
            if (packet.mass > 0)
                store.AddLiquid(packet.element, packet.mass, packet.temperature, packet.diseaseIdx, packet.diseaseCount, true, false);
        }

        private void Drain(ConduitFlow flow)
        {
            var waste = store.FindPrimaryElement(SimHashes.DirtyWater);
            if (waste == null || waste.Mass <= 0) return;
            if (!flow.HasConduit(outlet))
            {
                // 拆管时可能留下不足整瓶的余量。装不下下一批就装瓶，避免永久堵塞。
                if (WasteFull(waste.Mass)) store.Drop(waste.gameObject);
                return;
            }
            float sent = flow.AddElement(outlet, waste.ElementID, waste.Mass, waste.Temperature,
                waste.DiseaseIdx, waste.DiseaseCount);
            if (sent > 0) store.ConsumeIgnoringDisease(waste.Element.tag, sent);
        }

        internal static bool WasteFull(float kg) => kg > WasteCapacity - WasteOut + .0001f;

        internal static string GrowthState(float algae, float water, float carbon, float waste, float pressure)
        {
            // 原版 ElementConverter 每秒结算一次，开工前为整批产物留出空间。
            if (WasteFull(waste)) return "WasteBlocked";
            if (pressure > 1.8f - OxygenOut) return "AlgaePressure";
            if (algae < AlgaeIn) return "AlgaeSeed";
            if (water < WaterIn) return "WaterWaiting";
            if (carbon < CarbonIn) return "AlgaeCarbon";
            return "AlgaeGrowing";
        }

        public void Sim200ms(float dt)
        {
            bool enabled = Modules.Current.Resources && operational.IsFunctional &&
                operational.GetFlag(LogicOperationalController.LogicOperationalFlag);
            float algae = store.GetMassAvailable(SimHashes.Algae);
            SetDeliveryPaused(seedDelivery, !enabled || algae >= AlgaeIn);
            if (enabled)
            {
                var flow = Game.Instance.liquidConduitFlow;
                Supply(dt, flow);
                Drain(flow);
                if (algae >= HarvestAt)
                    store.DropSome(SimHashes.Algae.CreateTag(), 10f, false, false, Vector3.zero, false, false);
            }
            else SetDeliveryPaused(waterDelivery, true);
            bool powered = enabled && operational.IsOperational;
            float pressure = Grid.Solid[vent] || Grid.Element[vent].IsLiquid ? float.PositiveInfinity : Grid.Mass[vent];
            string next = powered ? GrowthState(algae,
                store.GetMassAvailable(SimHashes.Water), store.GetMassAvailable(SimHashes.CarbonDioxide),
                store.GetMassAvailable(SimHashes.DirtyWater), pressure) : "AirIdle";
            bool growing = next == "AlgaeGrowing";
            power.BaseWattageRating = growing ? GrowWatts : IdleWatts;
            // 待机照明仍要计电，独立暂停转化，避免堵管或高压时继续消耗原料。
            converter.SetWorkSpeedMultiplier(growing ? 1f : 0f);
            operational.SetActive(powered);
            if (next == state) return;
            state = next;
            UpdateAnimation(null);
        }
    }
}
