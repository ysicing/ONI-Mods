using HarmonyLib;

namespace OniKit
{
    // TechItems.Init 会从科技树反查每个建筑的前置科技。只在本次启动初始化时挂接，
    // 不改玩家已完成的研究，也不从已建成的建筑移除功能。
    [HarmonyPatch(typeof(Database.TechItems), nameof(Database.TechItems.Init))]
    internal static class ResearchGate
    {
        internal static int Level { get; private set; }

        internal static string Requirement(Design design, int level)
        {
            if (level == 0 || design.Group != Module.Resources) return null;
            bool late = level == 2;
            if (design.GasPort || design.Purifier) return late ? "DirectedAirStreams" : "ImprovedGasPiping";
            switch (design.Kind)
            {
                case Kind.IndoorUnit:
                case Kind.FloorUnit:
                case Kind.OutdoorUnit: return late ? "HVAC" : "TemperatureModulation";
                case Kind.HydroBattery: return late ? "RenewableEnergy" : "Acoustics";
                case Kind.Heater:
                case Kind.Power: return late ? "ImprovedCombustion" : "PowerRegulation";
                case Kind.GasSink:
                case Kind.GasSource:
                case Kind.CanisterBin: return late ? "DirectedAirStreams" : "GasPiping";
                case Kind.WildPlanter: return late ? "Agriculture" : "FarmingTech";
                case Kind.AlgaeGreenhouse: return late ? "ImprovedOxygen" : "FarmingTech";
                case Kind.WaterPurifier: return late ? "LiquidFiltering" : "LiquidPiping";
                case Kind.LiquidSink:
                case Kind.LiquidSource:
                case Kind.BottleBin: return late ? "AdvancedFiltration" : "LiquidPiping";
                case Kind.Medicine: return late ? "MedicineIII" : "MedicineI";
                case Kind.Radbolt: return late ? "NuclearPropulsion" : "NuclearResearch";
                case Kind.Feeder:
                case Kind.Fish:
                case Kind.Fridge:
                case Kind.Seeds: return late ? "Ranching" : "FarmingTech";
                case Kind.Rail:
                case Kind.RailSink: return late ? "SolidManagement" : "SolidTransport";
                default: return late ? "SolidTransport" : "Jobs";
            }
        }

        private static void Prefix()
        {
            Level = (int)Modules.Current.ResearchLevel;
            foreach (var design in Design.All)
            {
                var id = Requirement(design, Level);
                if (id == null) continue;
                var tech = Db.Get().Techs.TryGet(id);
                if (tech != null && !tech.unlockedItemIDs.Contains(design.Id))
                    tech.AddUnlockedItemIDs(design.Id);
            }
        }

        internal static Tech Required(Design design)
        {
            if (Level == 0 || design.Group != Module.Resources) return null;
            var item = Db.Get().TechItems.TryGet(design.Id);
            return PlanScreen.TechRequirementsMet(item) ? null : item.ParentTech;
        }
    }
}
