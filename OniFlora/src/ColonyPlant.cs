using System;
using System.Collections.Generic;
using KSerialization;
using UnityEngine;
using static OniFlora.I18n;
using LightEmitter = LightGridManager.LightGridEmitter;

namespace OniFlora
{
    [SerializationConfig(MemberSerialization.OptIn)]
    public sealed partial class ColonyPlant : KMonoBehaviour, ISim200ms, IGameObjectEffectDescriptor
    {
        [SerializeField] internal Species Kind;
        [Serialize] internal Ref<EcoGreenhouse> Planter;
        private EcoGreenhouse House => Planter?.Get();
        [Serialize] internal int StarterLux;
        [Serialize] private int cycle;
        [Serialize] private float taken;
        [Serialize] private float made;
        private int cell;
        private bool removed;
        private KAnimControllerBase anim;
        private PrimaryElement body;
        private FloraGrowth growth;
        private WiltCondition wilt;
        private Storage farmStorage;
        [Serialize] private string clip;
        [Serialize] private string phase = "Resting";
        private LightEmitter starterLight;
        private static readonly Dictionary<Species, StatusItem> Items = new Dictionary<Species, StatusItem>();
        private HandleVector<Game.ComplexCallbackInfo<Sim.MassEmittedCallback>>.Handle emission;
        private HandleVector<Game.ComplexCallbackInfo<Sim.DiseaseConsumptionCallback>>.Handle disinfection;

        public List<Descriptor> GetDescriptors(GameObject go)
        {
            var descriptors = new List<Descriptor>();
            CollectDescriptors(go, descriptors);
            return descriptors;
        }

        public void CollectDescriptors(GameObject go, List<Descriptor> descriptors) =>
            Habitat.Describe(Kind, descriptors);

        [System.Runtime.Serialization.OnDeserialized]
        private void RestoreBed()
        {
            if (Planter != null) GetComponent<OccupyArea>().ApplyToCells = false;
        }

        protected override void OnSpawn()
        {
            base.OnSpawn();
            cell = Grid.PosToCell(gameObject);
            anim = GetComponent<KBatchedAnimController>();
            body = GetComponent<PrimaryElement>();
            growth = GetComponent<FloraGrowth>();
            if (Kind == Species.CloudBloom) wilt = GetComponent<WiltCondition>();
            // 共享编码器默认 5 帧/秒。朝株的 48 帧微光按 15 帧/秒播放，完整循环 3.2 秒。
            if (Kind == Species.SunTwin) anim.PlaySpeedMultiplier = 3f;
            // 旧存档的伴生动画还包含上下两位。读档时只保留右（1）和左（2），暂停时也显示正确。
            if (clip != null && clip.StartsWith("link", StringComparison.Ordinal)
                && int.TryParse(clip.Substring(4), out int links))
            {
                links &= 3;
                paired = links != 0;
                clip = "link" + links;
            }
            if (!growth.Mature) clip = growth.Pose("idle");
            if (!string.IsNullOrEmpty(clip)) anim.Play(clip, KAnim.PlayMode.Loop);
            Subscribe((int)GameHashes.Uprooted, Remove);
            Subscribe((int)GameHashes.Died, Remove);
            starterLight = Habitat.Illuminate(cell, StarterLux);
            if (Kind == Species.RescueBloom)
            {
                Subscribe((int)GameHashes.SeedProduced, SaveCharges);
                UpdateSeedDrop();
            }
            if (Kind == Species.GermMoss)
            {
                if (House == null && !GetComponent<ReceptacleMonitor>().Replanted) MonitorSupports();
                disinfection = Game.Instance.diseaseConsumptionCallbackManager.Add(OnGerms, this, name);
            }
            if (Kind == Species.RoamingMoss) RegisterMoss();
            if (!Items.TryGetValue(Kind, out var item))
            {
                item = new StatusItem(DawnBloomConfig.IdFor(Kind), DawnBloomConfig.NameOf(Kind),
                    DawnBloomConfig.Description(Kind), "", StatusItem.IconType.Info, NotificationType.Neutral,
                    false, OverlayModes.None.ID, showWorldIcon: false);
                item.SetResolveStringCallback((_, data) => ((ColonyPlant)data).Status());
                item.resolveTooltipCallback = (_, data) => ((ColonyPlant)data).Tooltip();
                Items.Add(Kind, item);
            }
            GetComponent<KSelectable>().AddStatusItem(item, this);
        }

        protected override void OnCleanUp()
        {
            if (Kind == Species.RoamingMoss) UnregisterMoss();
            starterLight?.RemoveFromGrid();
            if (emission.IsValid()) Game.Instance.massEmitCallbackManager.Release(emission, name);
            if (disinfection.IsValid()) Game.Instance.diseaseConsumptionCallbackManager.Release(disinfection, name);
            base.OnCleanUp();
        }

        private void Remove(object data)
        {
            if (removed) return;
            removed = true;
            if (Kind == Species.RoamingMoss) UnregisterMoss();
            if (Kind == Species.OxygenPod && stored > outgoing)
                BottleOxygen(House == null ? cell : Grid.CellLeft(cell), stored - outgoing, StoredTemperature,
                    storedGerm, storedGerms - outgoingGerms);
            if (Kind == Species.RescueBloom && UsedCharges >= Settings.Current.RescueUses)
                LeaveRot();
            House?.Vacate(gameObject);
            DawnBloomConfig.Remove(gameObject);
        }

        internal bool CanView => !removed && phase != "Wilted" && phase != "ColdOrHot" && phase != "HighPressure" &&
            phase != "WrongLiquid" && phase != "Submerged" && phase != "Shallow" && phase != "Polluted";

        private void Show(string mode, string animation = "idle")
        {
            phase = mode;
            animation = growth.Pose(animation);
            if (clip == animation) return;
            clip = animation;
            anim.Play(animation, KAnim.PlayMode.Loop);
        }

        public void Sim200ms(float dt)
        {
            if (removed) return;
            int now = GameClock.Instance.GetCycle();
            if (cycle != now)
            {
                cycle = now;
                made = taken = 0;
                killed = 0;
            }
            Habitat.RetireLight(ref starterLight, ref StarterLux);
            if (DawnBloomConfig.IsAquatic(Kind))
            {
                WaterStep(dt);
                return;
            }
            if (Kind == Species.RoamingMoss) AdvanceSpread(dt);
            var range = Settings.Current.Climate(Kind);
            float celsius = Habitat.Celsius(cell, body);
            if (!range.Survives(celsius))
            {
                GetComponent<Uprootable>().Uproot();
                return;
            }
            if (!range.Active(celsius) || !Habitat.Air(cell))
            {
                paired = false;
                string pose = Kind == Species.RoamingMoss ? MossArt(out _) : Kind == Species.OxygenPod ? PodVolume : "idle";
                Show(range.Active(celsius) ? "Wilted" : "ColdOrHot", pose);
                return;
            }
            if (Kind == Species.CloudBloom)
            {
                CloudStep(dt);
                return;
            }
            if (Kind == Species.CarbonLily)
            {
                Scrub(dt);
                return;
            }
            if (Kind == Species.RoamingMoss)
            {
                MossOxygen(dt);
                return;
            }
            if (Kind == Species.SunTwin && !growth.Mature && !Habitat.Day(cell))
            {
                Show("Resting");
                return;
            }
            if (!Grow(dt, out float efficiency)) return;
            switch (Kind)
            {
                case Species.OxygenPod: Store(dt * efficiency); break;
                case Species.RescueBloom: Rescue(dt, efficiency); break;
                case Species.SunTwin:
                case Species.MoonTwin: Twins(dt * efficiency); break;
            }
        }

        private bool Grow(float dt, out float efficiency)
        {
            efficiency = growth.Grow(dt);
            if (efficiency > 0) return true;
            Show("Growing");
            return false;
        }

        private void Emit(int outlet, float kg)
        {
            if (kg <= 0 || !Habitat.Air(outlet)) return;
            if (!emission.IsValid())
                emission = Game.Instance.massEmitCallbackManager.Add(OnEmission, this, name);
            SimMessages.EmitMass(outlet, ElementLoader.GetElementIndex(SimHashes.Oxygen), kg,
                body.Temperature, byte.MaxValue, 0, emission.index);
        }

        private static void OnEmission(Sim.MassEmittedCallback sample, object data)
        {
            var plant = (ColonyPlant)data;
            if (plant == null || plant.removed) return;
            if (sample.suceeded == 0) return;
            if (plant.cycle == GameClock.Instance.GetCycle()) plant.made += sample.mass;
            if (plant.Kind == Species.RescueBloom) plant.rescueOutput += sample.mass;
            ReportManager.Instance.ReportValue(ReportManager.ReportType.OxygenCreated, sample.mass,
                DawnBloomConfig.NameOf(plant.Kind));
        }

        private static string Mass(float kg) => GameUtil.GetFormattedMass(kg);

        internal string Activity()
        {
            if (phase == "WrongLiquid" && House != null && House.Basin == null) return T("AwaitWater");
            return T(phase);
        }

        private string Status()
        {
            var s = Settings.Current;
            if (Kind == Species.SunTwin || Kind == Species.MoonTwin)
                return growth.Summary(PairEfficiency(phase == "CarbonLimited")) + "\n" +
                    T(paired ? "Paired" : "Alone") + " · " + Activity();
            string mode = growth.Summary() + "\n" + Activity();
            switch (Kind)
            {
                case Species.OxygenPod:
                    return mode + "\n" + T("Reserve", Mass(stored), s.PodCapacity);
                case Species.RescueBloom:
                    return mode + "\n" + T("Charges", Math.Max(0, s.RescueUses - UsedCharges), Mass(rescueOutput));
                case Species.CarbonLily:
                case Species.CloudBloom:
                    return mode + "\n" + T("CarbonTotal", Mass(taken)) + "\n" + T("Total", Mass(made));
                case Species.RoamingMoss:
                    return mode + "\n" + T("Coverage", moss?.Count ?? 0, s.MossLimit);
                case Species.WaterLily:
                    return mode + "\n" + T("Filtered", Mass(taken));
                case Species.OxygenGrass:
                    return mode + "\n" + RootElement.name;
                case Species.SaltAlgae:
                    return mode + " · " + RootElement.name + "\n" + T("SaltTotal", Mass(made), Mass(taken - made));
                case Species.GermMoss:
                    return mode + "\n" + T("Disinfected", killed);
                default: return mode;
            }
        }

        private string Tooltip()
        {
            string text = DawnBloomConfig.Description(Kind) + "\n" + Habitat.Conditions(Kind, cell, House);
            return starterLight == null ? text : text + "\n" + T("Starter");
        }
    }
}
