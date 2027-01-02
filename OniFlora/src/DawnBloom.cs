using System;
using System.Collections.Generic;
using UnityEngine;
using KSerialization;
using static OniFlora.I18n;
using LightEmitter = LightGridManager.LightGridEmitter;

namespace OniFlora
{
    internal enum BloomState { Producing, Breathing, HighPressure, LowPressure, LowOxygen, ColdOrHot, Wilted }

    [SerializationConfig(MemberSerialization.OptIn)]
    public sealed class DawnBloom : KMonoBehaviour, ISim200ms, IGameObjectEffectDescriptor
    {
        private static readonly CellOffset[] Neighbours = {
            new CellOffset(0, 0), new CellOffset(0, -1), new CellOffset(1, 0),
            new CellOffset(-1, 0), new CellOffset(0, 1)
        };

        [Serialize] internal Ref<EcoGreenhouse> Planter;
        private EcoGreenhouse House => Planter?.Get();
        [Serialize] internal int StarterLux;
        [Serialize] private int cycle;
        [Serialize] private float produced;
        private int cell;
        private KAnimControllerBase animation;
        private PrimaryElement body;
        private bool removed;
        private LightEmitter starterLight;
        private BloomState? state;
        private FloraGrowth growth;
        private string pose;
        private static StatusItem status;
        private HandleVector<Game.ComplexCallbackInfo<Sim.MassEmittedCallback>>.Handle oxygenCallback;

        public List<Descriptor> GetDescriptors(GameObject go)
        {
            var descriptors = new List<Descriptor>();
            CollectDescriptors(go, descriptors);
            return descriptors;
        }

        public void CollectDescriptors(GameObject go, List<Descriptor> descriptors) =>
            Habitat.Describe(Species.DawnBloom, descriptors);

        [System.Runtime.Serialization.OnDeserialized]
        private void RestoreBed()
        {
            if (Planter != null) GetComponent<OccupyArea>().ApplyToCells = false;
        }

        protected override void OnSpawn()
        {
            base.OnSpawn();
            cell = Grid.PosToCell(gameObject);
            animation = GetComponent<KBatchedAnimController>();
            body = GetComponent<PrimaryElement>();
            growth = GetComponent<FloraGrowth>();
            Subscribe((int)GameHashes.Uprooted, RemovePlant);
            Subscribe((int)GameHashes.Died, RemovePlant);
            starterLight = Habitat.Illuminate(cell, StarterLux);
            oxygenCallback = Game.Instance.massEmitCallbackManager.Add(OnOxygenEmitted, this, DawnBloomConfig.Id);
            if (status == null)
            {
                status = new StatusItem(DawnBloomConfig.Id, T("Name"), DawnBloomConfig.Care(Species.DawnBloom), "",
                    StatusItem.IconType.Info, NotificationType.Neutral, false, OverlayModes.None.ID,
                    showWorldIcon: false).SetResolveStringCallback((_, data) => ((DawnBloom)data).Status());
                status.resolveTooltipCallback = (_, data) => ((DawnBloom)data).Tooltip();
            }
            GetComponent<KSelectable>().AddStatusItem(status, this);
            UpdateState();
        }

        protected override void OnCleanUp()
        {
            starterLight?.RemoveFromGrid();
            if (oxygenCallback.IsValid())
                Game.Instance.massEmitCallbackManager.Release(oxygenCallback, DawnBloomConfig.Id);
            base.OnCleanUp();
        }

        private void RemovePlant(object data)
        {
            if (removed) return;
            removed = true;
            House?.Vacate(gameObject);
            DawnBloomConfig.Remove(gameObject);
        }

        internal static BloomState Evaluate(bool day, float pressure, float oxygen, float localPressure)
        {
            var s = Settings.Current;
            if (!day)
                return oxygen > s.NightReserve / 1000f ? BloomState.Breathing : BloomState.LowOxygen;
            if (pressure > s.DawnMaxPressure / 1000f) return BloomState.HighPressure;
            return localPressure < s.DawnMinPressure / 1000f ? BloomState.LowPressure : BloomState.Producing;
        }

        private bool Open(int target) => Habitat.Air(target) && Grid.WorldIdx[cell] == Grid.WorldIdx[target];

        private void UpdateState(float dt = 0)
        {
            var clock = GameClock.Instance;
            if (cycle != clock.GetCycle())
            {
                cycle = clock.GetCycle();
                produced = 0;
            }
            bool wasLit = starterLight != null;
            Habitat.RetireLight(ref starterLight, ref StarterLux);
            if (wasLit && StarterLux == 0 && !Settings.Current.UseClock)
                gameObject.AddOrGet<Notifier>().Add(new Notification(T("LightEnded"), NotificationType.Neutral,
                    (_, data) => T("LightAdvice", Settings.Current.LightThreshold), click_focus: transform));

            float celsius = Habitat.Celsius(cell, body);
            var range = Settings.Current.DawnBloomTemperature;
            if (!range.Survives(celsius))
            {
                GetComponent<Uprootable>().Uproot();
                return;
            }
            BloomState next;
            if (!range.Active(celsius)) next = BloomState.ColdOrHot;
            else if (!Open(cell) || !Habitat.Air(Grid.CellAbove(cell))) next = BloomState.Wilted;
            else next = Evaluate(Habitat.Day(cell, House), Habitat.Pressure(cell), Habitat.Mass(cell, SimHashes.Oxygen),
                Grid.Mass[cell]);
            if (next == BloomState.Producing) growth.Grow(dt);
            string art = growth.Pose(next == BloomState.Producing ? "day" :
                next == BloomState.Breathing ? "night" : "wilt");
            if (state == next && pose == art) return;
            state = next;
            pose = art;
            animation.Play(art, KAnim.PlayMode.Loop);
            if (next == BloomState.Producing || next == BloomState.Breathing)
                gameObject.RemoveTag(GameTags.Wilting);
            else
                gameObject.AddTag(GameTags.Wilting);
        }

        public void Sim200ms(float dt)
        {
            if (removed) return;
            UpdateState(dt);
            if (removed || growth.Efficiency <= 0) return;
            dt *= growth.Efficiency;
            var settings = Settings.Current;
            if (state == BloomState.Producing)
            {
                AbsorbCarbonDioxide(settings.CarbonIntake * .001f * dt);
                SimMessages.EmitMass(cell, ElementLoader.GetElementIndex(SimHashes.Oxygen),
                    settings.OxygenProduced * .001f * dt, body.Temperature, byte.MaxValue, 0, oxygenCallback.index);
            }
            else if (state == BloomState.Breathing)
            {
                float available = Grid.Mass[cell] - settings.NightReserve / 1000f;
                float intake = Math.Min(available, settings.OxygenConsumed * .001f * dt);
                if (intake <= 0) return;
                int ticket = Game.Instance.massConsumedCallbackManager.Add(Exhale, this, DawnBloomConfig.Id).index;
                SimMessages.ConsumeMass(cell, SimHashes.Oxygen, intake,
                    (byte)1, (byte)1, ticket);
            }
        }

        // 每次只从本格和四邻共吸收一份，不穿墙查找，也不把二氧化碳作为产氧条件。
        private void AbsorbCarbonDioxide(float remaining)
        {
            if (House != null)
            {
                House.ConsumeCarbon(remaining);
                return;
            }
            foreach (var offset in Neighbours)
            {
                int source = Grid.OffsetCell(cell, offset);
                if (!Open(source) || Grid.Element[source].id != SimHashes.CarbonDioxide) continue;
                float amount = Math.Min(remaining, Grid.Mass[source]);
                SimMessages.ConsumeMass(source, SimHashes.CarbonDioxide, amount, (byte)1, (byte)1, -1);
                remaining -= amount;
                if (remaining <= 0) break;
            }
        }

        // 一格只能容纳一种气体。在根部呼气会挤走氧气，导致每次呼吸后立刻萎蔫。
        private int ExhaleCell()
        {
            int outlet = cell;
            foreach (var offset in Neighbours)
            {
                int adjacent = Grid.OffsetCell(cell, offset);
                if (adjacent == cell || !Open(adjacent)) continue;
                if (Grid.Element[adjacent].id == SimHashes.CarbonDioxide) return adjacent;
                if (outlet == cell) outlet = adjacent;
            }
            return outlet;
        }

        // 同时有其他耗氧者时可能只扣到部分氧气。按实际消耗折算呼气时间。
        private static void Exhale(Sim.MassConsumedCallback sample, object data)
        {
            var plant = (DawnBloom)data;
            if (plant == null || sample.mass <= 0) return;
            float mass = sample.mass * Settings.Current.CarbonOutput / Settings.Current.OxygenConsumed;
            SimMessages.EmitMass(plant.ExhaleCell(), ElementLoader.GetElementIndex(SimHashes.CarbonDioxide),
                mass, sample.temperature, byte.MaxValue, 0);
        }

        private static void OnOxygenEmitted(Sim.MassEmittedCallback sample, object data)
        {
            var plant = (DawnBloom)data;
            if (sample.suceeded == 0 || plant == null) return;
            if (plant.cycle == GameClock.Instance.GetCycle()) plant.produced += sample.mass;
            ReportManager.Instance.ReportValue(ReportManager.ReportType.OxygenCreated, sample.mass, T("Name"));
        }

        internal string Activity()
        {
            switch (state)
            {
                case BloomState.Producing: return growth.Efficiency <= 0 ? T("Growing") :
                    T("Producing", Math.Round(Settings.Current.OxygenProduced * growth.Efficiency, 2));
                case BloomState.Breathing: return growth.Efficiency <= 0 ? T("Resting") :
                    T("Breathing", Math.Round(Settings.Current.OxygenConsumed * growth.Efficiency, 2));
                default: return T(state.ToString());
            }
        }

        private string Status() => growth.Summary() + "\n" + Activity() + "\n" + T("Total", GameUtil.GetFormattedMass(produced));

        private string Tooltip()
        {
            string text = DawnBloomConfig.Care(Species.DawnBloom) + "\n" + Habitat.Conditions(Species.DawnBloom, cell, House);
            return starterLight == null ? text : text + "\n" + T("Starter");
        }
    }
}
