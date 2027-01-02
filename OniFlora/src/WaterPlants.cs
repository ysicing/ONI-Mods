using System;
using KSerialization;
using UnityEngine;
using EmissionHandle = HandleVector<Game.ComplexCallbackInfo<Sim.MassEmittedCallback>>.Handle;

namespace OniFlora
{
    internal enum WaterMode { Working, ColdOrHot, WrongLiquid, Submerged, Shallow, Wither }

    public sealed partial class ColonyPlant
    {
        [Serialize] private float exposure;
        [Serialize] private long killed;
        [Serialize] private float waterTime;
        private PrimaryElement waterBottle;
        private PrimaryElement residue;

        internal static WaterMode WaterConditions(Species kind, SimHashes element, float mass,
            float celsius, bool surface, float seconds)
        {
            var s = Settings.Current;
            var range = s.Climate(kind);
            if (!range.Survives(celsius)) return WaterMode.Wither;
            switch (kind)
            {
                case Species.WaterLily:
                    if (element != SimHashes.DirtyWater) return WaterMode.WrongLiquid;
                    if (!surface) return WaterMode.Submerged;
                    if (mass < s.CleanMinimum) return WaterMode.Shallow;
                    break;
                case Species.OxygenGrass:
                    if (element == SimHashes.DirtyWater && seconds >= s.PollutionSeconds) return WaterMode.Wither;
                    if (element != SimHashes.Water && element != SimHashes.SaltWater) return WaterMode.WrongLiquid;
                    if (!surface) return WaterMode.Submerged;
                    if (mass < s.GrassMinimum) return WaterMode.Shallow;
                    break;
                case Species.SaltAlgae:
                    if (element != SimHashes.SaltWater && element != SimHashes.Brine) return WaterMode.WrongLiquid;
                    if (mass < s.SaltMinimum) return WaterMode.Shallow;
                    break;
                default:
                    if (seconds >= s.DrySeconds) return WaterMode.Wither;
                    if (!Disinfectable(element)) return WaterMode.WrongLiquid;
                    break;
            }
            return range.Active(celsius) ? WaterMode.Working : WaterMode.ColdOrHot;
        }

        private static bool Disinfectable(SimHashes id) =>
            id == SimHashes.Water || id == SimHashes.DirtyWater || id == SimHashes.SaltWater;

        private Element RootElement => House == null ? Grid.Element[cell] :
            House.Basin?.Element ?? ElementLoader.FindElementByHash(SimHashes.Vacuum);

        private void WaterStep(float dt)
        {
            var house = House;
            var basin = house?.Basin;
            var liquid = house == null ? Grid.Element[cell] :
                basin?.Element ?? ElementLoader.FindElementByHash(SimHashes.Vacuum);
            float mass = house == null ? Grid.Mass[cell] : basin?.Mass ?? 0;
            float celsius = basin == null ? Habitat.Celsius(cell, body) : basin.Temperature - 273.15f;
            int above = Grid.CellAbove(cell);
            bool exposed = (Kind == Species.OxygenGrass && liquid.id == SimHashes.DirtyWater)
                || (Kind == Species.GermMoss && !liquid.IsLiquid);
            exposure = exposed ? exposure + dt : 0;
            var condition = WaterConditions(Kind, liquid.id, mass, celsius,
                Habitat.Air(above), exposure);
            if (condition == WaterMode.Wither)
            {
                GetComponent<Uprootable>().Uproot();
                return;
            }
            if (condition != WaterMode.Working)
            {
                waterTime = 0;
                bool yellow = Kind == Species.OxygenGrass && liquid.id == SimHashes.DirtyWater;
                Show(yellow ? "Polluted" : condition.ToString(), yellow ? "yellow" : "idle");
                return;
            }
            var settings = Settings.Current;
            bool grass = Kind == Species.OxygenGrass;
            if (grass && (!Habitat.Day(cell, house) || Grid.Mass[above] > settings.GrassMaxPressure / 1000f))
            {
                waterTime = 0;
                Show(Habitat.Day(cell, house) ? "HighPressure" : "Resting");
                return;
            }
            int drop = house == null ? cell : Grid.CellRight(cell);
            if ((Kind == Species.SaltAlgae || grass) && SaltFraction(liquid.id) > 0)
            {
                drop = house == null ? SaltOutlet(cell) : GardenSaltOutlet(cell);
                if (drop == Grid.InvalidCell)
                {
                    waterTime = 0;
                    Show("Blocked");
                    return;
                }
            }
            if (!Grow(dt, out float efficiency)) return;
            bool clean = Kind == Species.WaterLily;
            Show(grass ? "Oxygenating" : Kind == Species.GermMoss ? "Disinfecting" : clean ? "Purifying" : "Desalting", "active");
            // 百分比按每秒一次计算，不能在 200 ms 的每帧都扣除完整比例。
            waterTime += dt;
            if (waterTime < 1) return;
            waterTime -= 1;
            if (Kind == Species.GermMoss)
            {
                if (basin == null) Disinfect(cell, settings.GermRate * efficiency);
                else if (basin.DiseaseCount > 0 && Treatable(basin.DiseaseIdx))
                {
                    int count = Mathf.CeilToInt(basin.DiseaseCount * settings.GermRate * .01f * efficiency);
                    basin.ModifyDiseaseCount(-count, "OniFlora.GermMoss");
                    killed += count;
                }
                for (int d = 0; d < Habitat.Directions.Length; d++)
                    Disinfect(Habitat.Neighbour(cell, d), settings.NearbyRate * efficiency);
                return;
            }
            float rate = (grass ? settings.GrassRate : clean ? settings.CleanRate :
                liquid.id == SimHashes.Brine ? settings.BrineRate : settings.SaltRate) * efficiency;
            // 同一株只从一个来源扣水。两条路径共用实际收量、病菌和副产物的结算。
            if (house != null)
            {
                ConvertWater(cell, drop, house.TakeWater(liquid.id, rate * .001f));
                return;
            }
            int root = cell;
            int ticket = Game.Instance.massConsumedCallbackManager.Add((sample, _) =>
                ConvertWater(root, drop, sample), null, name).index;
            SimMessages.ConsumeMass(root, liquid.id, rate * .001f, (byte)1, (byte)1, ticket);
        }

        private static bool Anchored(int origin)
        {
            for (int d = 0; d < Habitat.Directions.Length; d++)
            {
                if (d == 2) continue;
                int next = Habitat.Neighbour(origin, d);
                if (Grid.IsValidCell(next) && Grid.Solid[next]) return true;
            }
            return false;
        }

        private static int SaltOutlet(int origin)
        {
            for (int d = 0; d < Habitat.Directions.Length; d++)
            {
                int next = Habitat.Neighbour(origin, d);
                if (Habitat.Free(next)) return next;
            }
            return Grid.InvalidCell;
        }

        private static int GardenSaltOutlet(int root)
        {
            int right = Grid.OffsetCell(root, 2, 0);
            if (Habitat.Free(right)) return right;
            int left = Grid.OffsetCell(root, -2, 0);
            return Habitat.Free(left) ? left : Grid.InvalidCell;
        }

        private static float SaltFraction(SimHashes id)
        {
            if (id == SimHashes.SaltWater) return Settings.Current.SaltPercent / 100f;
            if (id == SimHashes.Brine) return Settings.Current.BrinePercent / 100f;
            return 0;
        }

        internal static float FreshMass(SimHashes id, float kg)
        {
            if (id == SimHashes.DirtyWater) return kg * (Settings.Current.CleanYield / 100f);
            if (id == SimHashes.Water || id == SimHashes.SaltWater || id == SimHashes.Brine)
                return kg * (1 - SaltFraction(id));
            return 0;
        }

        // 先扣水，按实收量排氧。若模拟器回报前水面被封、超压或植株已拔除，未排出的水在根部装瓶。
        private void Oxygenate(int root, float water, float temperature, byte germ, int germs)
        {
            int above = Grid.CellAbove(root);
            if (this == null || removed || !Habitat.Air(above) || Grid.Mass[above] > Settings.Current.GrassMaxPressure / 1000f)
            {
                Output(ref waterBottle, root, SimHashes.Water, water, temperature, germ, germs);
                return;
            }
            var callbacks = Game.Instance.massEmitCallbackManager;
            EmissionHandle ticket = default;
            ticket = callbacks.Add((sample, _) =>
            {
                callbacks.Release(ticket, "OniFlora.OxygenGrass");
                float oxygen = sample.suceeded == 0 ? 0 : sample.mass;
                if (oxygen < water)
                    Output(ref waterBottle, root, SimHashes.Water, water - oxygen, temperature, germ,
                        Mathf.RoundToInt(germs * (1 - oxygen / water)));
                OnEmission(sample, this);
            }, null, "OniFlora.OxygenGrass");
            SimMessages.EmitMass(above, ElementLoader.GetElementIndex(SimHashes.Oxygen), water, temperature,
                germ, germs, ticket.index);
        }

        private void ConvertWater(int root, int drop, Sim.MassConsumedCallback sample)
        {
            if (sample.mass <= 0) return;
            var input = ElementLoader.elements[sample.elemIdx].id;
            bool clean = input == SimHashes.DirtyWater;
            float water = FreshMass(input, sample.mass);
            byte germ = sample.diseaseIdx;
            int count = sample.diseaseCount;
            if (clean && germ == Db.Get().Diseases.GetIndex(Klei.AI.FoodGerms.ID))
            {
                germ = byte.MaxValue;
                count = 0;
            }
            // 清水装瓶以免挤走根格原液。温室左侧收瓶、右侧收污染土，避开中央的水生植株。
            bool grass = Kind == Species.OxygenGrass;
            if (grass) Oxygenate(root, water, sample.temperature, germ, count);
            else Output(ref waterBottle, House == null ? root : Grid.CellLeft(root), SimHashes.Water,
                water, sample.temperature, germ, count);
            Output(ref residue, drop, clean ? SimHashes.ToxicSand : SimHashes.Salt, sample.mass - water,
                sample.temperature, byte.MaxValue, 0);
            if (this == null || removed || cycle != GameClock.Instance.GetCycle()) return;
            taken += sample.mass;
            if (!grass) made += water;
        }

        // 只合并本株还在落点的产物，已经搬走、入库或病菌种类不同的瓶子保持原样。
        private static void Output(ref PrimaryElement pile, int target, SimHashes id, float kg,
            float temperature, byte germ, int germs)
        {
            if (kg <= 0) return;
            if (pile != null && pile.ElementID == id && !pile.HasTag(GameTags.Stored)
                && Grid.PosToCell(pile) == target && (germs == 0 || pile.DiseaseCount == 0 || pile.DiseaseIdx == germ))
            {
                float total = pile.Mass + kg;
                pile.Temperature += (temperature - pile.Temperature) * kg / total;
                pile.Mass = total;
                if (germs > 0) pile.AddDisease(germ, germs, "OniFlora");
                return;
            }
            var pos = Grid.CellToPosCBC(target, Grid.SceneLayer.Ore);
            if (id == SimHashes.Water)
                pile = LiquidSourceManager.Instance.CreateChunk(id, kg, temperature, germ, germs, pos).GetComponent<PrimaryElement>();
            else
                pile = ElementLoader.FindElementByHash(id).substance.SpawnResource(pos, kg, temperature, germ, germs,
                    false, true, false).GetComponent<PrimaryElement>();
        }

        private void Disinfect(int target, float percent)
        {
            if (percent <= 0 || !Grid.IsValidCell(target) || !Disinfectable(Grid.Element[target].id)
                || Grid.DiseaseCount[target] <= 0) return;
            if (Treatable(Grid.DiseaseIdx[target]))
                SimMessages.ConsumeDisease(target, percent * .01f, int.MaxValue, disinfection.index);
        }

        private static bool Treatable(byte disease)
        {
            var db = Db.Get().Diseases;
            return disease == db.GetIndex(Klei.AI.FoodGerms.ID) || disease == db.GetIndex(Klei.AI.SlimeGerms.ID);
        }

        private static void OnGerms(Sim.DiseaseConsumptionCallback sample, object data)
        {
            var plant = (ColonyPlant)data;
            if (plant != null && plant.cycle == GameClock.Instance.GetCycle()) plant.killed += sample.diseaseCount;
        }
    }
}
