using System;
using System.Collections.Generic;
using static OniFlora.I18n;
using LightEmitter = LightGridManager.LightGridEmitter;

namespace OniFlora
{
    internal static class Habitat
    {
        internal static readonly CellOffset[] Directions = {
            new CellOffset(1, 0), new CellOffset(-1, 0), new CellOffset(0, 1), new CellOffset(0, -1)
        };

        internal static bool Air(int cell) => Grid.IsValidCell(cell) && !Grid.Solid[cell]
            && (Grid.Element[cell].IsGas || Grid.Element[cell].IsVacuum);

        internal static bool Free(int cell) => Grid.IsValidCell(cell) && !Grid.Solid[cell]
            && Grid.Objects[cell, (int)ObjectLayer.Building] == null
            && Grid.Objects[cell, (int)ObjectLayer.Plants] == null;

        internal static int Neighbour(int cell, int direction)
        {
            var offset = Directions[direction];
            if (!Grid.IsCellOffsetValid(cell, offset)) return Grid.InvalidCell;
            int target = Grid.OffsetCell(cell, offset);
            return Grid.WorldIdx[target] == Grid.WorldIdx[cell] ? target : Grid.InvalidCell;
        }

        internal static float Mass(int cell, SimHashes gas) =>
            Air(cell) && Grid.Element[cell].id == gas ? Grid.Mass[cell] : 0;

        // 周围气体按最浓的一格判断，取气和判定使用同一格，不能把隔墙的空气算进来。
        internal static int Richest(int cell, SimHashes gas)
        {
            int best = cell;
            for (int d = 0; d < Directions.Length; d++)
            {
                int next = Neighbour(cell, d);
                if (Mass(next, gas) > Mass(best, gas)) best = next;
            }
            return best;
        }

        internal static float Pressure(int cell)
        {
            float max = Air(cell) ? Grid.Mass[cell] : 0;
            for (int d = 0; d < Directions.Length; d++)
            {
                int next = Neighbour(cell, d);
                if (Air(next)) max = Math.Max(max, Grid.Mass[next]);
            }
            return max;
        }

        internal static float Celsius(int cell, PrimaryElement body) =>
            (Grid.Element[cell].IsVacuum ? body.Temperature : Grid.Temperature[cell]) - 273.15f;

        private static bool UsesDaylight(Species kind) => kind == Species.DawnBloom || kind == Species.OxygenPod
            || kind == Species.SunTwin || kind == Species.OxygenGrass;

        internal static void Describe(Species kind, List<Descriptor> descriptors)
        {
            var s = Settings.Current;
            var t = s.Climate(kind);
            const Descriptor.DescriptorType need = Descriptor.DescriptorType.Requirement;
            var culture = s.Culture(kind);
            descriptors.Add(new Descriptor(T("GrowTime", culture.Cycles, Math.Round(culture.Cycles * 100d / s.WildSpeed, 2)),
                T("WildInfo", s.WildSpeed, culture.WildPercent), need));
            descriptors.Add(new Descriptor(T("Comfort", t.Minimum, t.Maximum), T("Survival", t.Freeze, t.Overheat), need));
            if (UsesDaylight(kind) && !s.UseClock)
                descriptors.Add(new Descriptor(T("Daylight", s.LightThreshold), DawnBloomConfig.Description(kind), need));
            int liquid = kind == Species.WaterLily ? s.CleanMinimum :
                kind == Species.OxygenGrass ? s.GrassMinimum : kind == Species.SaltAlgae ? s.SaltMinimum : 0;
            if (liquid > 0)
                descriptors.Add(new Descriptor(T("WaterNeeded", GameUtil.GetFormattedMass(liquid)), DawnBloomConfig.Description(kind), need));
            int limit;
            switch (kind)
            {
                case Species.DawnBloom:
                    descriptors.Add(new Descriptor(T("GasRange", GameUtil.GetFormattedMass(s.DawnMinPressure / 1000f),
                        GameUtil.GetFormattedMass(s.DawnMaxPressure / 1000f)), DawnBloomConfig.Care(kind), need));
                    return;
                case Species.OxygenPod: limit = s.PodMaxPressure; break;
                case Species.RescueBloom: limit = s.RescueMaxPressure; break;
                case Species.CarbonLily: limit = s.LilyMaxPressure; break;
                case Species.CloudBloom:
                    descriptors.Add(new Descriptor(T("CloudNeed", s.CloudMinCarbon), DawnBloomConfig.Care(kind), need));
                    limit = s.CloudMaxPressure;
                    break;
                case Species.SunTwin: limit = s.SunMaxPressure; break;
                case Species.RoamingMoss: limit = s.MossMaxPressure; break;
                case Species.OxygenGrass: limit = s.GrassMaxPressure; break;
                default: return;
            }
            descriptors.Add(new Descriptor(T("GasLimit", GameUtil.GetFormattedMass(limit / 1000f)), DawnBloomConfig.Description(kind), need));
        }

        internal static string Conditions(Species kind, int cell, EcoGreenhouse house = null)
        {
            var s = Settings.Current;
            var range = s.Climate(kind);
            string text = T("Comfort", range.Minimum, range.Maximum) + " · " + T("Survival", range.Freeze, range.Overheat);
            if (UsesDaylight(kind) && house != null && house.Lit) return text + "\n" + T("GardenLight");
            if (UsesDaylight(kind))
                text += "\n" + (s.UseClock ? T("ClockMode") : T("Reading", Grid.LightIntensity[cell], s.LightThreshold));
            return text;
        }

        internal static bool Day(int cell, EcoGreenhouse house = null)
        {
            if (house != null && house.Lit) return true;
            var s = Settings.Current;
            return s.UseClock ? !GameClock.Instance.IsNighttime() : Grid.LightIntensity[cell] >= s.LightThreshold;
        }

        internal static LightEmitter Illuminate(int cell, int lux)
        {
            if (lux <= 0 || Settings.Current.UseClock) return null;
            var lamp = LightEmitter.State.DEFAULT;
            lamp.origin = cell;
            lamp.radius = 0;
            lamp.intensity = lux;
            var light = new LightEmitter();
            light.Refresh(lamp, true);
            return light;
        }

        internal static void RetireLight(ref LightEmitter light, ref int lux)
        {
            if (lux == 0) return;
            if (GameClock.Instance.GetCycle() == 0 && !GameClock.Instance.IsNighttime() && !Settings.Current.UseClock)
                return;
            light?.RemoveFromGrid();
            light = null;
            lux = 0;
        }
    }
}
