using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;
using ProcGen;
using ProcGenGame;
using WorldSpec = ProcGen.World;
using CellFilter = ProcGen.World.AllowedCellsFilter;
using TemplateRule = ProcGen.World.TemplateSpawnRules;
using ObjectCloner;
using static OniStart.I18n;

namespace OniStart
{
    internal static class Stars
    {
        internal static bool IsResource(string id) { return id.StartsWith("HarvestableSpacePOI_", StringComparison.Ordinal); }
        internal static bool IsMeteor(string id) { return id.IndexOf("Meteor", StringComparison.OrdinalIgnoreCase) >= 0; }

        internal static IEnumerable<string> Resources()
        {
            return SettingsCache.clusterLayouts.clusterCache.Values.Where(x => x.poiPlacements != null)
                .SelectMany(x => x.poiPlacements).SelectMany(x => x.pois).Where(IsResource).Distinct();
        }

        internal static IEnumerable<string> Meteors()
        {
            return Db.Get().GameplaySeasons.resources.Select(s => s.Id).Where(IsMeteor);
        }

        internal static StarMap Import(string id, ClusterLayout layout)
        {
            var result = new StarMap { Template = id, Rings = layout.numRings };
            var start = layout.worldPlacements[layout.startWorldIndex];
            for (int i = 0; i < layout.worldPlacements.Count; i++)
            {
                var p = layout.worldPlacements[i];
                var w = FromWorld(p.world);
                w.Buffer = p.buffer;
                w.Inner = p.locationType == WorldPlacement.LocationType.InnerCluster;
                if (i == layout.startWorldIndex)
                {
                    w.Min = w.Max = 0;
                    result.Worlds.Insert(0, w);
                }
                else
                {
                    // 迷你星群可能把别的星球放在中心。起始星移到中心后，把腾出的星环留给它。
                    var rings = p.allowedRings.min == 0 && start.allowedRings.min > 0
                        ? start.allowedRings : p.allowedRings;
                    w.Min = Math.Max(1, rings.min);
                    w.Max = Math.Min(result.Rings - 1, rings.max);
                    result.Worlds.Add(w);
                }
            }
            if (layout.poiPlacements != null)
                foreach (var g in layout.poiPlacements.Where(p => p.pois.All(IsResource)))
                    result.Resources.Add(new ResourceGroup
                    {
                        Ids = new List<string>(g.pois), Count = g.numToSpawn, Min = Math.Max(1, g.allowedRings.min),
                        Max = Math.Min(result.Rings - 1, g.allowedRings.max), Guarantee = g.guarantee,
                        Duplicates = g.canSpawnDuplicates, Spread = g.avoidClumping
                    });
            return result;
        }

        internal static Planet FromWorld(string id)
        {
            var original = SettingsCache.worlds.worldCache[id];
            return new Planet
            {
                Id = id, Width = original.worldsize.x, Height = original.worldsize.y,
                Meteors = original.seasons.Intersect(Meteors()).ToList()
            };
        }

        internal static bool Available(WorldTrait trait)
        {
            // 启用眼冒金星后，部分本体特质会由同名的 DLC 版本替代。
            return trait.forbiddenDLCIds == null || !trait.forbiddenDLCIds.Any(DlcManager.IsContentSubscribed);
        }

        internal static TemplateRule OptionalGeysers(WorldSpec world)
        {
            // 同一组随机喷口里可以同时出现本体和带 DLC 前缀的模板。
            return world.worldTemplateRules?.FirstOrDefault(r => r.listRule == TemplateRule.ListRule.TryOne &&
                r.times > 0 && r.names.Count > 0 && r.names.All(n => n.StartsWith("geysers/", StringComparison.Ordinal) ||
                    n.IndexOf("::geysers/", StringComparison.Ordinal) >= 0));
        }

        internal static bool UsesLocalGeysers(WorldSpec world, WorldTrait trait)
        {
            return trait.filePath == "traits/GeoDormant" &&
                world.worldTemplateRules?.Any(r => r.ruleId == "GenericGeysers") != true;
        }

        internal static string TraitRestriction(WorldSpec world, WorldTrait trait)
        {
            // 随机池的地貌偏好不限制手选。保留原版对特征数量缩放为零的检查。
            if (!trait.IsValid(world, false)) return "TraitTooSmall";
            if (UsesLocalGeysers(world, trait) && OptionalGeysers(world) == null) return "NoOptionalGeysers";
            return null;
        }

        internal static bool Recommended(WorldSpec world, WorldTrait trait)
        {
            // 部分剧情星的固定特质不参加随机抽取，但原版预览已经包含它们。
            return world.worldTraitRules != null && (world.IsValidTrait(trait) ||
                world.worldTraitRules.Any(r => r.specificTraits?.Contains(trait.filePath) == true));
        }

        internal static bool Conflicts(WorldTrait a, WorldTrait b)
        {
            // U60 的互斥组由两个特质共享，和随机池筛选用的 traitTags 无关。
            return a.filePath == b.filePath || a.exclusiveWith?.Contains(b.filePath) == true ||
                b.exclusiveWith?.Contains(a.filePath) == true ||
                (a.exclusiveWithTags != null && b.exclusiveWithTags != null && a.exclusiveWithTags.Intersect(b.exclusiveWithTags).Any());
        }

        internal static List<WorldTrait> ResolveTraits(Planet planet, WorldSpec world)
        {
            var chosen = new List<WorldTrait>();
            foreach (var key in planet.Traits)
            {
                var trait = SettingsCache.GetCachedWorldTrait(key, false);
                Settings.Check(trait != null && Available(trait) && TraitRestriction(world, trait) == null, T("WrongTrait", key));
                Settings.Check(!chosen.Any(other => Conflicts(trait, other)), T("Incompatible", key));
                chosen.Add(trait);
            }
            return chosen;
        }

        internal static void CheckCatalog(StarMap map)
        {
            var catalog = SettingsCache.clusterLayouts.clusterCache;
            Settings.Check(catalog.ContainsKey(map.Template), T("NoTemplate"));
            var start = map.Worlds[0];
            Settings.Check(catalog.Values.Any(c => c.worldPlacements.Count > 0 && c.GetStartWorld() == start.Id), T("NoPod"));
            Settings.Check(start.Pinned ? start.Distance == 0 : start.Min == 0 && start.Max == 0, T("NotCentered"));
            var meteors = new HashSet<string>(Meteors());
            var resources = new HashSet<string>(Resources());
            foreach (var w in map.Worlds)
            {
                WorldSpec original;
                Settings.Check(SettingsCache.worlds.worldCache.TryGetValue(w.Id, out original), T("UnknownWorld", w.Id));
                if (w != start) Settings.Check(w.Pinned ? w.Distance > 0 : w.Min > 0, T("CenterTaken"));
                if (w.SetMeteors) Settings.Check(w.Meteors.All(meteors.Contains), T("InvalidMeteors"));
                if (w.SetTraits) ResolveTraits(w, original);
            }
            foreach (var g in map.Resources)
                Settings.Check(g.Ids.All(resources.Contains) && (g.Duplicates || g.Count <= g.Ids.Count), T("UnavailableResources"));
        }

        internal static WorldPlacement Placement(Planet w, int index)
        {
            return new WorldPlacement
            {
                world = w.Id, buffer = w.Buffer,
                allowedRings = w.Pinned ? new MinMaxI(w.Distance, w.Distance) : new MinMaxI(w.Min, w.Max),
                locationType = index == 0 ? WorldPlacement.LocationType.Startworld :
                    w.Inner ? WorldPlacement.LocationType.InnerCluster : WorldPlacement.LocationType.Cluster
            };
        }
    }

    // 初始化在生成线程上运行。只替换本次生成使用的副本，保持缓存、读档及其他模板原样。
    [HarmonyPatch(typeof(Cluster), nameof(Cluster.InitializeWorlds))]
    internal sealed class Generation
    {
        [ThreadStatic] internal static Generation Current;
        internal static readonly ConditionalWeakTable<Cluster, StarMap> Generated = new ConditionalWeakTable<Cluster, StarMap>();
        internal readonly Dictionary<WorldPlacement, WorldSpec> Worlds = new Dictionary<WorldPlacement, WorldSpec>();
        internal readonly Dictionary<WorldPlacement, List<string>> Traits = new Dictionary<WorldPlacement, List<string>>();
        internal StarMap Map;
        internal TraitSelection Selection;

        private static void Prefix(Cluster __instance, bool reuseWorldgen, bool isRunningWorldgenDebug, out Generation __state)
        {
            __state = Current;
            Current = null;
            if (reuseWorldgen || isRunningWorldgenDebug) return;
            var selection = TraitSelection.For(__instance.Id);
            if (selection == null) return;
            var selected = Settings.Active.Map;
            try
            {
                var generation = new Generation { Selection = selection };
                if (selected?.Template == __instance.Id)
                {
                    Stars.CheckCatalog(selected);
                    generation.Map = selected;
                    Generated.Add(__instance, selected);
                }
                Current = generation;
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning("[OniStart] Keeping original cluster. " + e.Message);
            }
        }

        private static void Finalizer(Generation __state) { Current = __state; }

        internal void Apply(ClusterLayout copy)
        {
            var map = Map;
            copy.startWorldIndex = 0;
            copy.numRings = map.Rings;
            copy.worldPlacements.Clear();
            foreach (var w in map.Worlds)
            {
                var placement = Stars.Placement(w, copy.worldPlacements.Count);
                copy.worldPlacements.Add(placement);
                var world = SerializingCloner.Copy(SettingsCache.worlds.worldCache[w.Id]);
                AccessTools.PropertySetter(typeof(WorldSpec), "worldsize").Invoke(world, new object[] { new Vector2I(w.Width, w.Height) });
                if (w.SetMeteors) world.ReplaceSeasons(world.seasons.Where(s => !Stars.IsMeteor(s)).Concat(w.Meteors).ToList());
                Worlds.Add(placement, world);
            }

            if (copy.poiPlacements == null) copy.poiPlacements = new List<SpaceMapPOIPlacement>();
            copy.poiPlacements.RemoveAll(p => p.pois.All(Stars.IsResource));
            foreach (var p in copy.poiPlacements)
                p.allowedRings = new MinMaxI(Math.Min(p.allowedRings.min, map.Rings - 1), Math.Min(p.allowedRings.max, map.Rings - 1));
            foreach (var g in map.Resources)
            {
                var group = new SpaceMapPOIPlacement
                {
                    allowedRings = new MinMaxI(g.Min, g.Max), numToSpawn = g.Count,
                    canSpawnDuplicates = g.Duplicates, guarantee = g.Guarantee, avoidClumping = g.Spread
                };
                AccessTools.PropertySetter(typeof(SpaceMapPOIPlacement), "pois").Invoke(group, new object[] { new List<string>(g.Ids) });
                copy.poiPlacements.Add(group);
            }
            UnityEngine.Debug.Log("[OniStart] Generating " + map.Template + " worlds=" + map.Worlds.Count + " resourceGroups=" + map.Resources.Count);
        }
    }

    [HarmonyPatch(typeof(WorldgenMixing), nameof(WorldgenMixing.DoWorldMixing))]
    internal static class LayoutPatch
    {
        private static bool Prefix(ClusterLayout layout, ref MutatedClusterLayout __result)
        {
            if (Generation.Current?.Map == null) return true;
            // 手选的星球不能再被游戏的随机星球混合替换。
            __result = new MutatedClusterLayout(layout);
            Generation.Current.Apply(__result.layout);
            return false;
        }

        private static void Postfix(MutatedClusterLayout __result)
        {
            // 只选特质时让游戏先完成 DLC 混搭，再按实际的星球和位置绑定。
            var generation = Generation.Current;
            if (generation == null || __result == null) return;
            var placements = __result.layout.worldPlacements;
            for (int i = 0; i < placements.Count; i++)
            {
                var placement = placements[i];
                var planet = generation.Selection.At(i, placement.world);
                if (planet?.SetTraits == true) generation.Traits[placement] = planet.Traits;
            }
        }
    }

    [HarmonyPatch(typeof(Worlds), nameof(Worlds.GetWorldData), typeof(WorldPlacement), typeof(int))]
    internal static class WorldPatch
    {
        private static void Postfix(WorldPlacement placement, ref WorldSpec __result)
        {
            WorldSpec world;
            if (Generation.Current != null && Generation.Current.Worlds.TryGetValue(placement, out world)) __result = world;
        }
    }

    [HarmonyPatch(typeof(WorldGenSettings), MethodType.Constructor, typeof(WorldPlacement), typeof(int),
        typeof(List<string>), typeof(List<string>), typeof(bool))]
    internal static class TraitPatch
    {
        private static void Prefix(WorldPlacement placement, ref List<string> worldTraits)
        {
            List<string> traits;
            if (Generation.Current != null && Generation.Current.Traits.TryGetValue(placement, out traits))
                worldTraits = new List<string>(traits);
        }

        private static void Postfix(WorldPlacement placement, WorldGenSettings __instance)
        {
            List<string> traits;
            if (Generation.Current == null || !Generation.Current.Traits.TryGetValue(placement, out traits)) return;
            var original = SettingsCache.worlds.GetWorldData(placement.world);
            var world = __instance.world;
            foreach (var id in traits)
            {
                var trait = SettingsCache.GetCachedWorldTrait(id, false);
                if (trait == null) continue;
                if (Stars.UsesLocalGeysers(original, trait))
                {
                    // 小汪洋星等没有通用喷口组。原版休眠性地质会凭空增加 9 个喷口。
                    foreach (var added in trait.additionalWorldTemplateRules) world.worldTemplateRules.Remove(added);
                    var rule = Stars.OptionalGeysers(world);
                    if (rule == null) continue;
                    if (rule.times == 1) world.worldTemplateRules.Remove(rule);
                    else AccessTools.PropertySetter(typeof(TemplateRule), "times").Invoke(rule, new object[] { rule.times - 1 });
                }
                if (trait.additionalUnknownCellFilters.Count > 0 && !Stars.Recommended(original, trait))
                    PreserveDepths(original, world, trait);
            }
        }

        private static void PreserveDepths(WorldSpec original, WorldSpec world, WorldTrait trait)
        {
            foreach (var filter in trait.additionalUnknownCellFilters)
            {
                if (filter.tag != "AtDepths" || filter.command != CellFilter.Command.Replace) continue;
                // 地核和油区整层替换会挤掉原星球必需的深渊、辐射区等地形。
                if (!original.unknownCellsAllowedSubworlds.Any(r => r.tag == filter.tag &&
                    r.minDistance <= filter.maxDistance && r.maxDistance >= filter.minDistance &&
                    original.subworldFiles.Any(s => s.minCount > 0 && r.subworldNames.Contains(s.name)))) continue;

                // 游戏只复制了世界，追加的筛选器和子世界仍由全局特质缓存共享。
                int index = world.unknownCellsAllowedSubworlds.IndexOf(filter);
                if (index < 0) continue;
                var local = SerializingCloner.Copy(filter);
                AccessTools.PropertySetter(typeof(CellFilter), "command").Invoke(local, new object[] { CellFilter.Command.UnionWith });
                // 原油区只占一块时，沉降后可能没有油井。让它在地核上方两层中分配两块。
                bool deepOil = trait.filePath == "traits/DeepOil";
                if (deepOil) AccessTools.PropertySetter(typeof(CellFilter), "maxDistance").Invoke(local, new object[] { 2 });
                world.unknownCellsAllowedSubworlds[index] = local;

                // 改为共存后，至少放置一块特质的主地形，保留地核原有的更高下限。
                string main = filter.subworldNames.FirstOrDefault();
                var terrain = trait.additionalSubworldFiles.FirstOrDefault(s => s.name == main);
                int minimum = deepOil ? 2 : 1;
                if (terrain == null || terrain.minCount >= minimum) continue;
                int slot = world.subworldFiles.IndexOf(terrain);
                if (slot < 0) continue;
                var copy = SerializingCloner.Copy(terrain);
                copy.minCount = minimum;
                world.subworldFiles[slot] = copy;
            }
        }
    }

    [HarmonyPatch(typeof(Cluster), nameof(Cluster.AssignClusterLocations))]
    internal static class Locations
    {
        // U60 在此处重新读取原始模板。让新星图与已打包的世界使用同一份星球表。
        private static List<WorldPlacement> Placements(ClusterLayout original, Cluster cluster)
        {
            StarMap map;
            return Generation.Generated.TryGetValue(cluster, out map) ? cluster.clusterLayout.worldPlacements : original.worldPlacements;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var getter = AccessTools.PropertyGetter(typeof(ClusterLayout), "worldPlacements");
            foreach (var instruction in instructions)
            {
                if (instruction.Calls(getter))
                {
                    yield return new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(instruction);
                    yield return CodeInstruction.Call(typeof(Locations), nameof(Placements));
                }
                else yield return instruction;
            }
        }

        private static void Postfix(Cluster __instance, bool __result)
        {
            StarMap map;
            if (!__result || !Generation.Generated.TryGetValue(__instance, out map)) return;
            for (int i = 0; i < map.Worlds.Count; i++)
            {
                var planet = map.Worlds[i];
                if (!planet.Pinned) continue;
                var world = __instance.worlds[i];
                // AxialI 的构造参数顺序为 r、q。同环交换避免挤掉原有星球或资源。
                var target = new AxialI(planet.R, planet.Q);
                var old = world.GetClusterLocation();
                if (old.Equals(target)) continue;
                var occupant = __instance.worlds.FirstOrDefault(x => x.GetClusterLocation().Equals(target));
                if (occupant != null) occupant.SetClusterLocation(old);
                string poi;
                if (__instance.poiPlacements.TryGetValue(target, out poi))
                {
                    __instance.poiPlacements.Remove(target);
                    __instance.poiPlacements[old] = poi;
                }
                world.SetClusterLocation(target);
            }
        }
    }
}
