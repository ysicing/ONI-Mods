using System;
using System.Linq;

namespace OniLift
{
    internal static class LiftTests
    {
        private static void Check(bool pass, string text)
        {
            if (!pass) throw new Exception(text);
            Console.WriteLine(text + " passed");
        }

        private static void Main()
        {
            var defaults = new Settings();
            Check(defaults.Speed == 4 && defaults.Capacity == 3 && defaults.Standby == 10
                && defaults.Energy == 2 && defaults.Wait == 20, "v1 defaults");
            var edited = new Settings { Speed = float.NaN, Capacity = 0, Standby = 80, Energy = -1, Wait = 0,
                MaxHeight = 2, WearDistance = 0, MinSpeedPercent = 102, OilReduction = 100, AutoRepairPercent = 0 };
            edited.Validate();
            Check(edited.Speed == 4 && edited.Capacity == 3 && edited.Energy == 2 &&
                edited.Standby == 80 && edited.Wait == 0 && edited.MaxHeight == 20 && edited.WearDistance == 10000 &&
                edited.MinSpeedPercent == 85 && edited.OilReduction == 100 && edited.AutoRepairPercent == 75,
                "invalid fields do not overwrite valid options");
            Check(defaults.Fits(80, 100) && !defaults.Fits(80, 101), "height measured between platform floors");
            Check(Dispatch.Watts(0, .2f) == 10 && Dispatch.Watts(-.8f, .2f) == 8010 &&
                Math.Abs((Dispatch.Watts(.2f, .2f) - 10) * .2f - 400) < .001,
                "standby, downward travel and fractional final step");

            var maintenance = new LiftCondition();
            maintenance.Travel(7499.5);
            Check(!maintenance.RepairDue, "no automatic repair before threshold");
            maintenance.Travel(.5);
            Check(maintenance.RepairDue, "automatic repair at exact threshold");
            maintenance.Repair();
            Settings.Current.AutoRepairPercent = 100;
            for (int i = 0; i < 10000; i++) maintenance.Travel(1);
            Check(maintenance.RepairDue, "full wear threshold despite accumulated rounding");
            Settings.Current = defaults;

            var car = new Dispatch(4);
            var drive = car.Condition;
            Check(car.Cost(24, 4) == 216, "empty return and trip at maximum height");
            drive.Travel(5000);
            Check(Math.Abs(drive.Speed - 3.7f) < .0001f && car.Cost(24, 4) == 233, "wear affects pickup and trip costs");
            drive.Lubricate();
            drive.Travel(1999.5f);
            drive.Travel(1.5f);
            Check(drive.OilLeft == 0 && Math.Abs(drive.Wear - .5501) < .000001, "oil expires inside a step");
            drive.Travel(10000);
            Check(drive.Wear == 1 && Math.Abs(drive.Speed - 3.4f) < .0001f && car.Cost(24, 4) == 252,
                "maximum wear still fits one navigation link");
            drive.Lubricate();
            Check(drive.Wear == 1, "lubrication does not repair");
            drive.Repair();
            Check(drive.Speed == 4 && drive.OilLeft == 2000, "repair keeps unused oil");
            byte idle = car.Cost(4, 16);
            var up = new Ride(4, 16);
            var down = new Ride(8, 4);
            var pickup = new Ride(10, 20);
            car.Waiting.AddRange(new[] { up, down, pickup, new Ride(4, 6) });
            Check(car.NextStop() == 4 && car.BoardNext(4) == up && car.BoardNext(4).To == 6 &&
                car.BoardNext(4) == null && car.NextStop() == 6, "oldest call and first drop-off");
            car.Riders.RemoveAt(1);
            car.Position = 6;
            Check(car.NextStop() == 10 && car.BoardNext(8) == null && car.BoardNext(10) == pickup &&
                car.NextStop() == 16, "skip opposite direction and collect on the way");
            car.Position = 10;
            car.Waiting.AddRange(new[] { new Ride(10, 17), new Ride(10, 18), new Ride(12, 19) });
            Check(car.BoardNext(10).To == 17 && car.BoardNext(10) == null && car.NextStop() == 16 &&
                car.Waiting.Count == 3, "capacity and no stops for pickups when full");
            Check(car.Cost(4, 16) > idle && car.Cost(4, 512) == 255, "route accounts for waiting and cannot overflow");
            car.Riders.Clear();
            Check(car.NextStop() == 8 && car.BoardNext(10) == null && car.BoardNext(8) == down &&
                car.NextStop() == 4, "head of queue survives shared trips");
            car = new Dispatch(30);
            car.Waiting.AddRange(new[] { new Ride(14, 4), new Ride(30, 40), new Ride(10, 1) });
            Check(car.NextStop() == 14 && car.BoardNext(30) == null && car.BoardNext(14) != null,
                "empty car cannot bypass the oldest call");
            car.Position = 14;
            Check(car.NextStop() == 10 && car.EstimateWait(10, 2) == 1, "downward pickup and wait estimate");
            car.Position = 10;
            Check(car.NextStop() == 10 && car.BoardNext(10).To == 1 && car.NextStop() == 4,
                "arriving at a pickup floor keeps the doors scheduled until boarding");

            var en = I18n.Read("en");
            foreach (string lang in new[] { "zh", "zh-Hant", "ko", "ru" })
            {
                var values = I18n.Read(lang);
                Check(en.Count == values.Count && en.Keys.All(k => values.ContainsKey(k) &&
                    !string.IsNullOrWhiteSpace(values[k]) && string.Format(values[k], 1, 2, 3, 4).Length > 0),
                    "complete " + lang + " catalog");
            }
        }
    }
}
