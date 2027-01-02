using System;
using System.Collections.Generic;
using KSerialization;
using UnityEngine;
using static OniFlora.I18n;
using static OniFlora.DawnBloomConfig;

namespace OniFlora
{
    [SerializationConfig(MemberSerialization.OptIn)]
    public sealed partial class EcoGreenhouse : KMonoBehaviour, ISim200ms
    {
        private const int Land = 0, Water = 1, Empty = -1;
        private static readonly Species[][] Choices = {
            new[] { Species.DawnBloom, Species.OxygenPod, Species.RescueBloom },
            new[] { Species.WaterLily, Species.OxygenGrass, Species.SaltAlgae, Species.GermMoss }
        };
        private static StatusItem status;
        [Serialize] private int[] orders = { Empty, Empty };
        private readonly FetchList2[] deliveries = new FetchList2[2];
        private readonly GameObject[] plants = new GameObject[2];
        private int choosing = Empty;
        private int center, inlet;
        private Storage storage;
        private Operational operational;
        private KBatchedAnimController anim;
        private GardenVisit visit;
        private Chore viewing;
        internal bool Lit => operational != null && operational.IsOperational;

        internal static bool CanPlant(Species kind) =>
            Array.IndexOf(Choices[IsAquatic(kind) ? Water : Land], kind) >= 0;

        protected override void OnSpawn()
        {
            base.OnSpawn();
            var building = GetComponent<Building>();
            center = building.GetCell();
            inlet = building.GetUtilityInputCell();
            storage = GetComponent<Storage>();
            operational = GetComponent<Operational>();
            anim = GetComponent<KBatchedAnimController>();
            visit = GetComponent<GardenVisit>();
            visit.SetOffsets(new[] { new CellOffset(-1, 0), new CellOffset(1, 0) });
            Subscribe((int)GameHashes.RefreshUserMenu, Menu);
            Subscribe((int)GameHashes.OperationalChanged, UpdateLight);
            Subscribe((int)GameHashes.QueueDestroyObject, EmptyGarden);
            if (status == null)
            {
                status = new StatusItem(EcoGreenhouseConfig.Id, T("Greenhouse"), T("GardenWater"), "",
                    StatusItem.IconType.Info, NotificationType.Neutral, false, OverlayModes.None.ID,
                    showWorldIcon: false).SetResolveStringCallback((_, data) => ((EcoGreenhouse)data).Status());
            }
            GetComponent<KSelectable>().AddStatusItem(status, this);
            UpdateLight(null);
        }

        protected override void OnCleanUp()
        {
            for (int i = 0; i < deliveries.Length; i++) deliveries[i]?.Cancel("Greenhouse removed");
            viewing?.Cancel("Greenhouse removed");
            base.OnCleanUp();
        }

        private void EmptyGarden(object data)
        {
            if (Game.IsQuitting()) return;
            foreach (var plant in plants)
                if (plant != null) plant.GetComponent<Uprootable>().Uproot();
            visit.EndVisits();
        }

        private void UpdateLight(object data)
        {
            operational.SetActive(Lit);
            anim.Play(Lit ? "on" : "off", KAnim.PlayMode.Loop);
        }

        // 由植株保存所属温室，种植和读档共用挂接流程。支撑由温室提供。
        internal static void AttachPlant(GameObject plant)
        {
            var other = plant.GetComponent<ColonyPlant>();
            var planter = other == null ? plant.GetComponent<DawnBloom>().Planter : other.Planter;
            var house = planter?.Get();
            if (house == null) return;
            bool lower = other != null && IsAquatic(other.Kind);
            house.plants[lower ? Water : Land] = plant;
            plant.GetComponent<UprootedMonitor>().monitorCells = Array.Empty<CellOffset>();
            var visual = plant.GetComponent<KBatchedAnimController>();
            // KAnim 原始比例由游戏给定。两格高的净水莲需把根须和叶面一起放入下层。
            float scale = lower ? .86f : .91f;
            if (lower && other.Kind == Species.WaterLily) scale = .5f;
            visual.animScale *= scale;
            visual.Offset = new Vector3(0, lower ? .38f : .46f, 0);
            // 激活植株和回填种植位不在同一帧，等挂接完成后再把「种植」切换为「拔除」。
            if (house.operational != null) Game.Instance.userMenu.Refresh(house.gameObject);
        }

        internal void Vacate(GameObject plant)
        {
            for (int i = 0; i < plants.Length; i++)
            {
                if (plants[i] != plant) continue;
                plants[i] = null;
                if (i == Water) Drain();
                UpdateViewing();
                Game.Instance.userMenu.Refresh(gameObject);
                return;
            }
        }

        private static Tag Seed(Species kind) => (IdFor(kind) + "Seed").ToTag();

        private void Order(int slot, Species kind)
        {
            if (plants[slot] != null || orders[slot] != Empty || Array.IndexOf(Choices[slot], kind) < 0) return;
            orders[slot] = (int)kind;
            choosing = Empty;
            Game.Instance.userMenu.Refresh(gameObject);
        }

        private void Cancel(int slot)
        {
            var tag = Seed((Species)orders[slot]);
            orders[slot] = Empty;
            deliveries[slot]?.Cancel("Planting cancelled");
            deliveries[slot] = null;
            storage.Drop(tag);
            Game.Instance.userMenu.Refresh(gameObject);
        }

        private void Sow(int slot)
        {
            var kind = (Species)orders[slot];
            var tag = Seed(kind);
            var seed = storage.FindFirst(tag);
            if (seed == null)
            {
                if (deliveries[slot] != null) return;
                var fetch = new FetchList2(storage, Db.Get().ChoreTypes.FarmFetch);
                deliveries[slot] = fetch;
                fetch.Add(tag, null, Assets.GetPrefab(tag).GetComponent<PrimaryElement>().MassPerUnit,
                    Operational.State.Functional);
                fetch.Submit(() => deliveries[slot] = null, true);
                return;
            }
            // 种子也可能由其他途径进入库存，不再需要原来的搬运单和缺种提示。
            deliveries[slot]?.Cancel("Seed already in storage");
            deliveries[slot] = null;
            var layer = Grid.SceneLayer.BuildingFront;
            int cell = slot == Water ? center : Grid.CellAbove(center);
            var plant = GameUtil.KInstantiate(Assets.GetPrefab(IdFor(kind)), Grid.CellToPosCBC(cell, layer), layer);
            // 必须在激活前取消建筑层占位，否则植株会把温室从格子中挤掉。
            plant.GetComponent<OccupyArea>().ApplyToCells = false;
            var planter = new Ref<EcoGreenhouse>(this);
            if (kind == Species.DawnBloom) plant.GetComponent<DawnBloom>().Planter = planter;
            else plant.GetComponent<ColonyPlant>().Planter = planter;
            FloraGrowth.Sow(plant);
            seed.GetComponent<RescueSeed>()?.Restore(plant);
            storage.ConsumeIgnoringDisease(tag, seed.GetComponent<PrimaryElement>().MassPerUnit);
            orders[slot] = Empty;
            plant.SetActive(true);
        }

        private void Button(string icon, string label, System.Action action, string tip)
        {
            Game.Instance.userMenu.AddButton(gameObject, new KIconButtonMenu.ButtonInfo(icon, label, action,
                tooltipText: tip), 0f);
        }

        private void Choose(int slot)
        {
            choosing = slot;
            Game.Instance.userMenu.Refresh(gameObject);
        }

        private void Menu(object data)
        {
            if (choosing != Empty)
            {
                int slot = choosing;
                foreach (var kind in Choices[slot])
                    Button("action_control", NameOf(kind), () => Order(slot, kind), Description(kind));
                Button("action_cancel", T("GardenBack"), () => Choose(Empty), T("GardenBack"));
                return;
            }
            SlotButton(Land);
            SlotButton(Water);
            if (Basin != null) Button("action_empty_contents", T("EmptyBasin"), Drain, T("GardenWater"));
        }

        private void SlotButton(int slot)
        {
            string label = T(slot == Land ? "UpperBed" : "LowerBed");
            if (plants[slot] != null)
            {
                var root = plants[slot].GetComponent<Uprootable>();
                bool cancel = root.IsMarkedForUproot;
                Button(cancel ? "action_cancel" : "action_uproot", T(cancel ? "KeepPlant" : "RemovePlant", label), () =>
                {
                    if (cancel) root.ForceCancelUproot(null);
                    else root.MarkForUproot(false);
                    Game.Instance.userMenu.Refresh(gameObject);
                }, T("GardenBed", label, plants[slot].GetProperName()));
            }
            else if (orders[slot] != Empty)
                Button("action_cancel", T("StopPlanting", NameOf((Species)orders[slot])), () => Cancel(slot), label);
            else Button("action_control", T("PlantBed", label), () => Choose(slot),
                T(slot == Land ? "GardenEffect" : "GardenWater"));
        }

        private string SlotStatus(int slot)
        {
            string label = T(slot == Land ? "UpperBed" : "LowerBed");
            if (orders[slot] != Empty) return T("GardenBed", label, T("AwaitSeed", NameOf((Species)orders[slot])));
            var plant = plants[slot];
            if (plant == null) return T("GardenBed", label, T("FreeBed"));
            string activity = plant.GetComponent<ColonyPlant>()?.Activity() ?? plant.GetComponent<DawnBloom>().Activity();
            var growth = plant.GetComponent<FloraGrowth>();
            return T("GardenBed", label, plant.GetProperName()) + " · " + activity
                + (growth.Mature ? "" : "\n" + growth.Summary());
        }

        private string Status() => SlotStatus(Land) + "\n" + SlotStatus(Water);

        private bool Living(int slot)
        {
            var plant = plants[slot];
            if (plant == null || plant.HasTag(GameTags.Wilting)) return false;
            var other = plant.GetComponent<ColonyPlant>();
            return other == null || other.CanView;
        }

        private void UpdateViewing()
        {
            bool alive = Living(Land) || Living(Water);
            if (!alive) visit.EndVisits();
            if (!alive || !Lit)
            {
                viewing?.Cancel("Garden unavailable");
                viewing = null;
                return;
            }
            if (viewing != null && !viewing.isComplete) return;
            var db = Db.Get();
            viewing = new WorkChore<RecreationWorkable>(db.ChoreTypes.Relax, visit,
                allow_in_red_alert: false, schedule_block: db.ScheduleBlockTypes.Recreation,
                is_preemptable: false, allow_prioritization: false, priority_class: PriorityScreen.PriorityClass.personalNeeds);
            viewing.AddPrecondition(ChorePreconditions.instance.CanDoWorkerPrioritizable, visit);
        }

        public void Sim200ms(float dt)
        {
            for (int slot = 0; slot < orders.Length; slot++)
                if (orders[slot] != Empty) Sow(slot);
            if (Lit && (plants[Land] != null || plants[Water] != null))
            {
                CollectCarbon(dt);
                if (plants[Water] != null) FillBasin(plants[Water].GetComponent<ColonyPlant>().Kind, dt);
            }
            UpdateViewing();
        }
    }

    [SerializationConfig(MemberSerialization.OptIn)]
    public sealed class GardenVisit : RecreationWorkable
    {
        [SerializationConfig(MemberSerialization.OptIn)]
        private struct Visit
        {
            [Serialize] internal Ref<Klei.AI.Effects> Visitor;
            [Serialize] internal double Expires;
        }

        [Serialize] private List<Visit> visits = new List<Visit>();

        protected override void OnPrefabInit()
        {
            base.OnPrefabInit();
            showProgressBar = false;
        }

        protected override void OnCompleteWork(WorkerBase worker)
        {
            base.OnCompleteWork(worker);
            double now = GameClock.Instance.GetTimeAsDouble();
            visits.RemoveAll(v => v.Expires <= now);
            var effects = worker.GetComponent<Klei.AI.Effects>();
            visits.Add(new Visit
            {
                Visitor = new Ref<Klei.AI.Effects>(effects),
                Expires = now + effects.Get(trackingEffect).timeRemaining
            });
        }

        internal void EndVisits()
        {
            // 旧效果到期后，复制人可能已在别处观赏。只撤销本温室尚未到期的效果。
            if (visits.Count == 0) return;
            double now = GameClock.Instance.GetTimeAsDouble();
            foreach (var visit in visits)
                if (visit.Expires > now) visit.Visitor.Get()?.Remove(trackingEffect);
            visits.Clear();
        }
    }
}
