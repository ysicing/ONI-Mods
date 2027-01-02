using System;
using System.Collections.Generic;
using KSerialization;

namespace OniLift
{
    internal sealed class Ride
    {
        internal readonly int From, To;
        internal readonly Navigator Passenger;
        internal float Waited;
        internal float NextLadderCheck = Settings.Current.Wait;
        internal int Direction => Math.Sign(To - From);

        internal Ride(int from, int to, Navigator passenger = null)
        {
            From = from;
            To = to;
            Passenger = passenger;
        }
    }

    [SerializationConfig(MemberSerialization.OptIn)]
    internal sealed class LiftCondition
    {
        [Serialize] internal double Wear;
        [Serialize] internal double OilLeft;

        internal float Speed => Settings.Current.Speed *
            (float)(1 - Wear * (100 - Settings.Current.MinSpeedPercent) / 100);

        // 逐帧累计后可能比整百分比小一个浮点尾差，尤其是阈值设为 100% 时。
        internal bool RepairDue => Wear + 1e-9 >= Settings.Current.AutoRepairPercent / 100d;

        internal void Travel(double distance)
        {
            // 同一段内可能刚好用完润滑油。只对有油的部分减磨，空驶也计里程。
            var settings = Settings.Current;
            double lubricated = Math.Min(distance, OilLeft);
            OilLeft -= lubricated;
            double unprotected = distance - lubricated * settings.OilReduction / 100;
            Wear = Math.Min(1, Wear + unprotected / settings.WearDistance);
        }

        internal void Repair() => Wear = 0;
        internal void Lubricate() => OilLeft = Settings.Current.OilDistance;
    }

    // 每部电梯只维护一份队列。空车优先接最早的呼叫，载客后才允许顺路停靠。
    internal sealed class Dispatch
    {
        internal const float DoorSeconds = .8f;
        internal readonly List<Ride> Waiting = new List<Ride>();
        internal readonly List<Ride> Riders = new List<Ride>();
        internal readonly LiftCondition Condition;
        internal float Position;
        internal bool Busy => Waiting.Count + Riders.Count > 0;

        internal Dispatch(float position, LiftCondition condition = null)
        {
            Position = position;
            Condition = condition ?? new LiftCondition();
        }

        internal int NextStop()
        {
            if (Riders.Count == 0) return Waiting[0].From;
            int stop = Riders[0].To;
            int direction = Riders[0].Direction;
            foreach (var rider in Riders)
                if ((rider.To - stop) * direction < 0) stop = rider.To;

            if (Riders.Count < Settings.Current.Capacity)
                foreach (var call in Waiting)
                    if (call.Direction == direction && (call.From - Position) * direction >= 0
                        && (call.From - stop) * direction < 0) stop = call.From;
            return stop;
        }

        internal Ride BoardNext(int floor)
        {
            if (Waiting.Count == 0 || Riders.Count >= Settings.Current.Capacity) return null;
            if (Riders.Count == 0 && Waiting[0].From != floor) return null;
            int direction = Riders.Count > 0 ? Riders[0].Direction : Waiting[0].Direction;
            for (int i = 0; i < Waiting.Count; i++)
            {
                Ride call = Waiting[i];
                if (call.From != floor || call.Direction != direction) continue;
                Waiting.RemoveAt(i);
                Riders.Add(call);
                return call;
            }
            return null;
        }

        internal float EstimateWait(int from, int to)
        {
            float speed = Condition.Speed;
            float distance = Math.Abs(Position - from);
            if (!Busy) return distance / speed;

            // 在途同向且有空位时只算接车路程。其余呼叫估算当前批次和前方候车批次的耗时。
            float end = Position;
            if (Riders.Count > 0)
            {
                int direction = Riders[0].Direction;
                foreach (var rider in Riders)
                    if ((rider.To - end) * direction > 0) end = rider.To;
                if (Riders.Count < Settings.Current.Capacity && (to - from) * direction > 0
                    && (from - Position) * direction >= 0 && (end - from) * direction >= 0)
                    return distance / speed;
            }
            float wait = Riders.Count > 0 ? Math.Abs(end - Position) / speed + DoorSeconds : 0;
            for (int i = 0; i < Waiting.Count; i++)
            {
                var first = Waiting[i];
                wait += Math.Abs(end - first.From) / speed;
                end = first.To;
                int count = 1;
                while (count < Settings.Current.Capacity && i + 1 < Waiting.Count)
                {
                    var next = Waiting[i + 1];
                    if (next.From != first.From || next.Direction != first.Direction) break;
                    if ((next.To - end) * first.Direction > 0) end = next.To;
                    count++;
                    i++;
                }
                if (count < Settings.Current.Capacity && from == first.From
                    && Math.Sign(to - from) == first.Direction) return wait;
                wait += 2 * DoorSeconds + Math.Abs(end - first.From) / speed;
            }
            return wait + Math.Abs(end - from) / speed;
        }

        internal byte Cost(int from, int to)
        {
            // 原版每格步行约 10 点，按每秒 2 格折算。导航边的成本字段只有一个字节。
            float seconds = EstimateWait(from, to) + DoorSeconds + Math.Abs(to - from) / Condition.Speed;
            return (byte)Math.Min(byte.MaxValue, Math.Ceiling(seconds * 20));
        }

        internal static float Watts(float distance, float dt) =>
            Settings.Current.Standby + Math.Abs(distance) * Settings.Current.Energy * 1000f / dt;
    }
}
