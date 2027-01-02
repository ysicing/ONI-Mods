using System;
using KSerialization;
using UnityEngine;
using EmissionHandle = HandleVector<Game.ComplexCallbackInfo<Sim.MassEmittedCallback>>.Handle;

namespace OniFlora
{
    internal enum PodAction { Idle, Store, Release }

    public sealed partial class ColonyPlant
    {
        [Serialize] private float stored;
        [Serialize] private int used;
        [Serialize] private bool rescuing;
        [Serialize] private float rescueTime;
        [Serialize] private float rescueOutput;
        [Serialize] private float rescueRequested;
        private float reserved;
        private float outgoing;
        private int pendingTransfers;
        [Serialize] private bool paired;

        [Serialize] private float storedTemperature;
        [Serialize] private byte storedGerm = byte.MaxValue;
        [Serialize] private int storedGerms;
        private int outgoingGerms;

        // 旧存档只有存量。没有历史温度时沿用旧版的植株温度。
        private float StoredTemperature => storedTemperature > 0 ? storedTemperature : body.Temperature;

        internal static PodAction PodMode(bool day, float oxygen, float reserve, float pressure)
        {
            var s = Settings.Current;
            if (day && oxygen > s.PodStoreAbove / 1000f && reserve < s.PodCapacity)
                return PodAction.Store;
            if (reserve <= 0 || pressure > s.PodMaxPressure / 1000f) return PodAction.Idle;
            if (oxygen < s.PodReleaseBelow / 1000f || (!day && oxygen < s.PodNightBelow / 1000f))
                return PodAction.Release;
            return PodAction.Idle;
        }

        private static void BottleOxygen(int origin, float kg, float temperature, byte germ, int count)
        {
            GasSourceManager.Instance.CreateChunk(SimHashes.Oxygen, kg, temperature, germ, count,
                Grid.CellToPosCBC(origin, Grid.SceneLayer.Ore));
        }

        private string PodVolume => "pod" + Mathf.Clamp(Mathf.RoundToInt(8 * stored / Settings.Current.PodCapacity), 0, 8);

        private void Store(float dt)
        {
            var s = Settings.Current;
            int source = Habitat.Richest(cell, SimHashes.Oxygen);
            float pressure = Habitat.Pressure(cell);
            var mode = PodMode(Habitat.Day(cell, House), Habitat.Mass(source, SimHashes.Oxygen), stored, pressure);
            string volume = PodVolume;
            // 模拟器可能跨两个调度帧才回报。允许同向交换连续进行，换向前先结清在途库存。
            if ((reserved > 0 && mode == PodAction.Release) || (outgoing > 0 && mode == PodAction.Store)) return;
            if (mode == PodAction.Store)
            {
                if (storedGerms > 0 && Grid.DiseaseCount[source] > 0 && Grid.DiseaseIdx[source] != storedGerm)
                {
                    Show("MixedGerms", volume);
                    return;
                }
                Show("Storing", volume);
                float amount = Math.Min(s.PodIntake * .001f * dt, s.PodCapacity - stored - reserved);
                if (amount <= 0) return;
                pendingTransfers++;
                reserved += amount;
                int origin = cell;
                int ticket = Game.Instance.massConsumedCallbackManager.Add((sample, _) =>
                {
                    // 最后一笔结清时直接归零，避免浮点残差阻止后续换向。
                    pendingTransfers--;
                    reserved = pendingTransfers == 0 ? 0 : Math.Max(0, reserved - amount);
                    if (sample.mass <= 0) return;
                    if (this == null || removed ||
                        (storedGerms > 0 && sample.diseaseCount > 0 && storedGerm != sample.diseaseIdx))
                    {
                        BottleOxygen(origin, sample.mass, sample.temperature, sample.diseaseIdx, sample.diseaseCount);
                        return;
                    }
                    storedTemperature = (StoredTemperature * stored + sample.temperature * sample.mass) / (stored + sample.mass);
                    stored += sample.mass;
                    if (sample.diseaseCount > 0)
                    {
                        storedGerm = sample.diseaseIdx;
                        storedGerms += sample.diseaseCount;
                    }
                }, null, name).index;
                SimMessages.ConsumeMass(source, SimHashes.Oxygen, amount, (byte)1, (byte)1, ticket);
            }
            else if (mode == PodAction.Release)
            {
                Show("Releasing", volume);
                float available = stored - outgoing;
                if (available > 0) ReleaseReserve(source, Math.Min(available, s.PodRelease * .001f * dt));
            }
            else if (stored > 0 && pressure > s.PodMaxPressure / 1000f) Show("HighPressure", volume);
            else Show(stored >= s.PodCapacity ? "Full" : "Resting", volume);
        }

        private void ReleaseReserve(int outlet, float kg)
        {
            // 在途量不能再次释放或装瓶。等模拟器真正写入网格后才扣库存。
            float available = stored - outgoing;
            int remaining = storedGerms - outgoingGerms;
            int sent = kg >= available ? remaining : Mathf.RoundToInt(remaining * (kg / available));
            pendingTransfers++;
            outgoing += kg;
            outgoingGerms += sent;
            int origin = cell;
            float temperature = StoredTemperature;
            var callbacks = Game.Instance.massEmitCallbackManager;
            EmissionHandle ticket = default;
            ticket = callbacks.Add((sample, _) =>
            {
                callbacks.Release(ticket, "OniFlora.OxygenPod");
                float released = sample.suceeded == 0 ? 0 : sample.mass;
                int germs = released >= kg ? sent : Mathf.RoundToInt(sent * (released / kg));
                if (this == null || removed)
                {
                    if (released < kg) BottleOxygen(origin, kg - released, temperature, storedGerm, sent - germs);
                    return;
                }
                pendingTransfers--;
                outgoing = pendingTransfers == 0 ? 0 : Math.Max(0, outgoing - kg);
                outgoingGerms -= sent;
                stored = Math.Max(0, stored - released);
                storedGerms -= germs;
                if (storedGerms == 0) storedGerm = byte.MaxValue;
            }, null, "OniFlora.OxygenPod");
            // 储氧再释放不计入殖民地制氧量。
            SimMessages.EmitMass(outlet, ElementLoader.GetElementIndex(SimHashes.Oxygen), kg, temperature,
                storedGerm, sent, ticket.index);
        }

        private int UsedCharges => used + (rescuing ? 1 : 0);

        internal void RestoreCharges(int charges)
        {
            used = charges;
            UpdateSeedDrop();
        }

        private void UpdateSeedDrop()
        {
            GetComponent<SeedProducer>().seedInfo.newSeedsProduced = UsedCharges >= Settings.Current.RescueUses ? 0 : 1;
        }

        private void SaveCharges(object data)
        {
            // 正在急救时移栽也消耗这一次，不能靠反复拔种刷新单次限量。
            ((GameObject)data).GetComponent<RescueSeed>().Used = UsedCharges;
        }

        private void LeaveRot()
        {
            var rot = GameUtil.KInstantiate(Assets.GetPrefab(RotPileConfig.ID),
                Grid.CellToPosCBC(cell, Grid.SceneLayer.Ore), Grid.SceneLayer.Ore);
            var material = rot.GetComponent<PrimaryElement>();
            material.Mass = body.Mass;
            material.Temperature = body.Temperature;
            rot.SetActive(true);
        }

        internal static bool EndRescue(float oxygen, float seconds, float kg)
        {
            var s = Settings.Current;
            return oxygen >= s.RescueRecovery / 1000f || seconds >= s.RescueSeconds || kg >= s.RescueMass;
        }

        private bool NeedsRescue()
        {
            Grid.CellToXY(cell, out int x, out int y);
            foreach (var minion in Components.LiveMinionIdentities.Items)
            {
                int target = Grid.PosToCell(minion.gameObject);
                if (!Grid.IsValidCell(target) || Grid.WorldIdx[target] != Grid.WorldIdx[cell]
                    || Grid.GetCellDistance(cell, target) > Settings.Current.RescueRadius) continue;
                var breath = minion.GetComponent<OxygenBreather>();
                if (breath == null || !breath.IsOutOfOxygen ||
                    minion.GetComponent<SuitEquipper>()?.IsWearingAirtightSuit() != null) continue;
                Grid.CellToXY(target, out int tx, out int ty);
                if (Grid.IsPhysicallyAccessible(x, y, tx, ty)) return true;
            }
            return false;
        }

        private static float Breathable(int target) => Math.Max(Habitat.Mass(target, SimHashes.Oxygen),
            Habitat.Mass(target, SimHashes.ContaminatedOxygen));

        private void Rescue(float dt, float efficiency)
        {
            var s = Settings.Current;
            float local = Breathable(cell);
            float surrounding = local;
            for (int d = 0; d < Habitat.Directions.Length; d++)
                surrounding = Math.Max(surrounding, Breathable(Habitat.Neighbour(cell, d)));

            if (rescuing && EndRescue(surrounding, rescueTime, rescueRequested))
            {
                rescuing = false;
                used++;
            }
            if (used >= s.RescueUses)
            {
                UpdateSeedDrop();
                GetComponent<Uprootable>().Uproot();
                return;
            }
            if (Habitat.Pressure(cell) > s.RescueMaxPressure / 1000f)
            {
                Show("HighPressure");
                return;
            }
            if (!rescuing)
            {
                if (local >= s.RescueThreshold / 1000f || surrounding >= s.RescueRecovery / 1000f)
                {
                    Show("Resting");
                    return;
                }
                if (!NeedsRescue())
                {
                    Show("Standby");
                    return;
                }
                rescuing = true;
                UpdateSeedDrop();
                rescueOutput = rescueTime = rescueRequested = 0;
            }
            Show("Rescuing", "active");
            // 用在途请求限制上界，避免最后几帧的异步回调使总量越界。
            float step = Math.Min(dt, s.RescueSeconds - rescueTime);
            float amount = Math.Min(s.RescueRate * .001f * step * efficiency, s.RescueMass - rescueRequested);
            if (amount > 0) Emit(cell, amount);
            rescueRequested += amount;
            rescueTime += step;
        }

        private static bool LilyBlocked(int root, int outlet)
        {
            var s = Settings.Current;
            return Habitat.Pressure(root) > s.LilyMaxPressure / 1000f
                || Habitat.Mass(outlet, SimHashes.Oxygen) > s.LilyMaxOxygen / 1000f;
        }

        private void Scrub(float dt)
        {
            int carbon = Habitat.Richest(cell, SimHashes.CarbonDioxide);
            if (Habitat.Mass(carbon, SimHashes.CarbonDioxide) <= Settings.Current.LilyMinCarbon / 1000f)
            {
                Show("LowCarbon");
                return;
            }
            if (LilyBlocked(cell, Habitat.Richest(cell, SimHashes.Oxygen)))
            {
                Show("HighPressure");
                return;
            }
            if (!Grow(dt, out float efficiency)) return;
            Show("Scrubbing", "active");
            ConsumeCarbon(carbon, Settings.Current.LilyIntake * .001f * dt * efficiency);
        }

        private bool CrownOpen(int crown)
        {
            return Habitat.Air(Grid.CellAbove(cell)) && Habitat.Air(crown) &&
                Grid.WorldIdx[crown] == Grid.WorldIdx[cell] && Grid.Mass[crown] <= Settings.Current.CloudMaxPressure / 1000f;
        }

        private void CloudStep(float dt)
        {
            var s = Settings.Current;
            float carbon = Habitat.Mass(cell, SimHashes.CarbonDioxide);
            if (carbon <= 0 || carbon < s.CloudMinCarbon / 1000f)
            {
                Show("LowCarbon");
                return;
            }
            int crown = Grid.OffsetCell(cell, 0, 2);
            if (!CrownOpen(crown))
            {
                Show(Habitat.Air(crown) && Habitat.Air(Grid.CellAbove(cell)) ? "HighPressure" : "Submerged");
                return;
            }
            // 原版缺料信号比库存慢约一秒。先读库存，避免空箱播种和断供时白得进度或氧气。
            // 灌溉、施肥仍由原版监测器扣取，不能按气体交换量扣第二遍。
            if (growth.Domestic)
            {
                if (farmStorage == null)
                    farmStorage = GetComponent<ReceptacleMonitor>().GetReceptacle()?.GetComponent<Storage>();
                if (farmStorage == null || (s.CloudWater > 0 && farmStorage.GetMassAvailable(SimHashes.Water) <= 0)
                    || (s.CloudDirt > 0 && farmStorage.GetMassAvailable(SimHashes.Dirt) <= 0))
                {
                    Show("NeedsSupplies");
                    return;
                }
            }
            if (wilt.IsWilting())
            {
                Show("Wilted");
                return;
            }
            if (!Grow(dt, out float efficiency)) return;
            Show("Scrubbing", "active");
            ConsumeCarbon(cell, s.CloudCarbon * .001f * dt * efficiency);
        }

        private void ConsumeCarbon(int source, float kg)
        {
            int ticket = Game.Instance.massConsumedCallbackManager.Add(OnCarbon, this, name).index;
            SimMessages.ConsumeMass(source, SimHashes.CarbonDioxide, kg, (byte)1, (byte)1, ticket);
        }

        private static void OnCarbon(Sim.MassConsumedCallback sample, object data)
        {
            var plant = (ColonyPlant)data;
            if (plant == null || plant.removed || sample.mass <= 0) return;
            if (plant.cycle == GameClock.Instance.GetCycle()) plant.taken += sample.mass;
            var s = Settings.Current;
            if (plant.Kind == Species.CloudBloom)
            {
                int crown = Grid.OffsetCell(plant.cell, 0, 2);
                if (plant.CrownOpen(crown))
                    plant.Emit(crown, sample.mass * s.CloudOxygen / s.CloudCarbon);
                return;
            }
            if (plant.Kind != Species.CarbonLily) return;
            int outlet = Habitat.Richest(plant.cell, SimHashes.Oxygen);
            if (!LilyBlocked(plant.cell, outlet))
                plant.Emit(outlet, sample.mass * s.LilyOxygen / s.LilyIntake);
        }

        private void Twins(float dt)
        {
            bool sun = Kind == Species.SunTwin;
            var partner = sun ? Species.MoonTwin : Species.SunTwin;
            var s = Settings.Current;
            bool supplied = false;
            int links = 0;
            // Directions 的前两项是右、左，位序与 link 动画一致。幼株不能给成株提供伴生加成。
            for (int d = 0; growth.Mature && d < 2; d++)
            {
                int other = Habitat.Neighbour(cell, d);
                if (!Grid.IsValidCell(other)) continue;
                var obj = Grid.Objects[other, (int)ObjectLayer.Building];
                var twin = obj == null ? null : obj.GetComponent<ColonyPlant>();
                if (twin == null || twin.removed || twin.Kind != partner || twin.growth == null || !twin.growth.Mature || !Habitat.Air(other)
                    || !s.Climate(partner).Active(Habitat.Celsius(other, twin.body))) continue;
                links |= 1 << d;
                if (sun && Habitat.Mass(Habitat.Richest(other, SimHashes.CarbonDioxide), SimHashes.CarbonDioxide) > 0)
                    supplied = true;
            }
            paired = links != 0;
            string pose = "link" + links;
            float scale = PairEfficiency(sun && paired && !supplied);
            if (sun)
            {
                if (!Habitat.Day(cell)) Show("Resting", pose);
                else if (Habitat.Pressure(cell) > s.SunMaxPressure / 1000f) Show("HighPressure", pose);
                else
                {
                    Show(paired && !supplied ? "CarbonLimited" : "Oxygenating", pose);
                    Emit(cell, s.SunRate * .001f * scale * dt);
                }
            }
            else
            {
                int carbon = Habitat.Richest(cell, SimHashes.CarbonDioxide);
                if (Habitat.Mass(carbon, SimHashes.CarbonDioxide) <= 0) Show("LowCarbon", pose);
                else if (scale <= 0) Show("Resting", pose);
                else
                {
                    Show("Scrubbing", pose);
                    ConsumeCarbon(carbon, s.MoonRate * .001f * scale * dt);
                }
            }
        }

        private float PairEfficiency(bool lowCarbon)
        {
            var s = Settings.Current;
            if (!paired) return s.UnpairedPercent / 100f;
            return lowCarbon ? s.LowCarbonPercent / 100f : 1;
        }
    }
}
