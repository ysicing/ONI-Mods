using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;
using ProcGen;
using ProcGenGame;
using WorldSpec = ProcGen.World;
using ObjectCloner;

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
            for (int i = 0; i < layout.worldPlacements.Count; i++)
            {
                var p = layout.worldPlacements[i];
                var w = FromWorld(p.world);
                w.Buffer = p.buffer;
                w.Min = Math.Max(0, p.allowedRings.min);
                w.Max = Math.Min(result.Rings - 1, p.allowedRings.max);
                w.Inner = p.locationType == WorldPlacement.LocationType.InnerCluster;
                if (i == layout.startWorldIndex)
                {
                    w.Min = w.Max = 0;
                    result.Worlds.Insert(0, w);
                }
                else result.Worlds.Add(w);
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

        internal static bool Allowed(ProcGen.World world, WorldTrait trait)
        {
            // 泰拉等起始星仅禁用随机特质。手选仍须通过尺寸与 DLC 检查。
            if (trait.forbiddenDLCIds != null && trait.forbiddenDLCIds.Any(DlcManager.IsContentSubscribed)) return false;
            return world.disableWorldTraits ? trait.IsValid(world, false) : world.IsValidTrait(trait);
        }

        private static bool Excludes(WorldTrait a, WorldTrait b)
        {
            return (a.exclusiveWith != null && a.exclusiveWith.Contains(b.filePath)) ||
                (a.exclusiveWithTags != null && b.traitTags != null && a.exclusiveWithTags.Intersect(b.traitTags).Any());
        }

        internal static void CheckCatalog(StarMap map)
        {
            var catalog = SettingsCache.clusterLayouts.clusterCache;
            Settings.Check(catalog.ContainsKey(map.Template), "当前 DLC 没有这个星群模板");
            var start = map.Worlds[0];
            Settings.Check(catalog.Values.Any(c => c.worldPlacements.Count > 0 && c.GetStartWorld() == start.Id), "起始星必须支持打印舱");
            Settings.Check(start.Pinned ? start.Distance == 0 : start.Min == 0 && start.Max == 0, "起始星应位于中心");
            var meteors = new HashSet<string>(Meteors());
            var resources = new HashSet<string>(Resources());
            foreach (var w in map.Worlds)
            {
                WorldSpec original;
                Settings.Check(SettingsCache.worlds.worldCache.TryGetValue(w.Id, out original), "找不到星球 " + w.Id);
                if (w != start) Settings.Check(w.Pinned ? w.Distance > 0 : w.Min > 0, "其他星球不能占用中心");
                if (w.SetMeteors) Settings.Check(w.Meteors.All(meteors.Contains), "所选陨石季不可用");
                if (!w.SetTraits) continue;
                var chosen = new List<WorldTrait>();
                foreach (var key in w.Traits)
                {
                    var t = SettingsCache.GetCachedWorldTrait(key, false);
                    Settings.Check(t != null && Allowed(original, t), "特质不适用于该星球 " + key);
                    Settings.Check(!chosen.Any(x => x == t || Excludes(t, x) || Excludes(x, t)), "存在互斥的世界特质 " + key);
                    chosen.Add(t);
                }
            }
            foreach (var g in map.Resources)
                Settings.Check(g.Ids.All(resources.Contains) && (g.Duplicates || g.Count <= g.Ids.Count), "资源点不可用，或数量超过类型数，请允许重复");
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
        private StarMap map;

        private static void Prefix(Cluster __instance, bool reuseWorldgen, bool isRunningWorldgenDebug, out Generation __state)
        {
            __state = Current;
            Current = null;
            var selected = Settings.Active.Map;
            if (selected == null || selected.Template != __instance.Id || reuseWorldgen || isRunningWorldgenDebug) return;
            try
            {
                Stars.CheckCatalog(selected);
                Current = new Generation { map = selected };
                Generated.Add(__instance, selected);
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning("[OniStart] 保留原始星群 " + e.Message);
            }
        }

        private static void Finalizer(Generation __state) { Current = __state; }

        internal void Apply(ClusterLayout copy)
        {
            copy.startWorldIndex = 0;
            copy.numRings = map.Rings;
            copy.worldPlacements.Clear();
            foreach (var w in map.Worlds)
            {
                var placement = new WorldPlacement
                {
                    world = w.Id, buffer = w.Buffer,
                    allowedRings = w.Pinned ? new MinMaxI(w.Distance, w.Distance) : new MinMaxI(w.Min, w.Max),
                    locationType = copy.worldPlacements.Count == 0 ? WorldPlacement.LocationType.Startworld :
                        w.Inner ? WorldPlacement.LocationType.InnerCluster : WorldPlacement.LocationType.Cluster
                };
                copy.worldPlacements.Add(placement);
                var world = SerializingCloner.Copy(SettingsCache.worlds.worldCache[w.Id]);
                AccessTools.PropertySetter(typeof(WorldSpec), "worldsize").Invoke(world, new object[] { new Vector2I(w.Width, w.Height) });
                if (w.SetMeteors) world.ReplaceSeasons(world.seasons.Where(s => !Stars.IsMeteor(s)).Concat(w.Meteors).ToList());
                Worlds.Add(placement, world);
                if (w.SetTraits) Traits.Add(placement, w.Traits);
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
            UnityEngine.Debug.Log("[OniStart] 生成 " + map.Template + " 星球 " + map.Worlds.Count + " 资源组 " + map.Resources.Count);
        }
    }

    [HarmonyPatch(typeof(WorldgenMixing), nameof(WorldgenMixing.DoWorldMixing))]
    internal static class LayoutPatch
    {
        private static bool Prefix(ClusterLayout layout, ref MutatedClusterLayout __result)
        {
            if (Generation.Current == null) return true;
            // 手选的星球不能再被游戏的随机星球混合替换。
            __result = new MutatedClusterLayout(layout);
            Generation.Current.Apply(__result.layout);
            return false;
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
