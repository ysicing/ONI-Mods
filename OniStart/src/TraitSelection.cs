using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using ObjectCloner;
using ProcGen;
using WorldSpec = ProcGen.World;

namespace OniStart
{
    // 本次开局的选择只在内存中保留。应用后交给生成线程，下一次编辑使用独立副本。
    internal sealed class TraitSelection
    {
        internal static TraitSelection Current;
        internal readonly string Template;
        internal readonly List<Planet> Worlds;

        private TraitSelection(string template, List<Planet> worlds)
        {
            Template = template;
            Worlds = worlds;
        }

        internal static TraitSelection For(string template)
        {
            var current = Current;
            if (current != null && current.Template == template) return current;
            var saved = Settings.Active.Map;
            return saved != null && saved.Template == template ? new TraitSelection(template, saved.Worlds) : null;
        }

        internal Planet At(int index, string id)
        {
            // 同类型星球可出现多次，同一槽位也可能被 DLC 混搭换成另一颗星球。
            return index >= 0 && index < Worlds.Count && Worlds[index].Id == id ? Worlds[index] : null;
        }

        internal static TraitSelection Edit(string template, ClusterLayout layout)
        {
            var source = For(template);
            var planets = new List<Planet>();
            foreach (var placement in layout.worldPlacements)
            {
                var previous = source?.At(planets.Count, placement.world);
                var planet = new Planet { Id = placement.world };
                if (previous?.SetTraits == true)
                {
                    planet.SetTraits = true;
                    planet.Traits.AddRange(previous.Traits);
                }
                planets.Add(planet);
            }
            return new TraitSelection(template, planets);
        }
    }

    [HarmonyPatch(typeof(ColonyDestinationAsteroidBeltData), nameof(ColonyDestinationAsteroidBeltData.RemixClusterLayout))]
    internal static class PreviewLayout
    {
        private static void Postfix(ColonyDestinationAsteroidBeltData __instance, MutatedClusterLayout ___mutatedClusterLayout,
            ref WorldSpec ___startWorld)
        {
            // 原版以 World 对象为左栏行的键。自定义星群有重复星球时为重复项保留独立对象。
            var layout = ___mutatedClusterLayout?.layout;
            if (layout?.worldPlacements == null || layout.worldPlacements.Count == 0) return;
            var map = Settings.Active.Map;
            if (map?.Template != __instance.beltPath)
            {
                if (___startWorld != null && ___startWorld.filePath != layout.GetStartWorld())
                    ___startWorld = SettingsCache.worlds.GetWorldData(layout.GetStartWorld());
                return;
            }
            try
            {
                Stars.CheckCatalog(map);
                var seen = new HashSet<string>();
                var worlds = map.Worlds.Select(w =>
                {
                    var world = SettingsCache.worlds.GetWorldData(w.Id);
                    return seen.Add(w.Id) ? world : SerializingCloner.Copy(world);
                }).ToList();
                layout.worldPlacements = map.Worlds.Select(Stars.Placement).ToList();
                layout.startWorldIndex = 0;
                ___startWorld = worlds[0];
                __instance.worlds.Clear();
                __instance.worlds.AddRange(worlds.Skip(1));
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning("[OniStart] Keeping original preview. " + e.Message);
            }
        }

        internal static int Slot(ColonyDestinationAsteroidBeltData cluster, WorldSpec world)
        {
            // 迷你星群的起始星可能排在传送目标之后。worlds 列表恰好跳过起始星。
            int start = cluster.Layout.startWorldIndex;
            if (world == cluster.GetStartWorld) return start;
            int index = cluster.worlds.IndexOf(world);
            return index >= start ? index + 1 : index;
        }
    }

    [HarmonyPatch(typeof(ColonyDestinationAsteroidBeltData), nameof(ColonyDestinationAsteroidBeltData.GetWorldTraits))]
    internal static class PreviewTraits
    {
        private static void Postfix(ColonyDestinationAsteroidBeltData __instance, WorldSpec singleWorld, ref List<WorldTrait> __result)
        {
            var selection = TraitSelection.For(__instance.beltPath);
            if (selection == null || singleWorld == null) return;
            var planet = selection.At(PreviewLayout.Slot(__instance, singleWorld), singleWorld.filePath);
            if (planet?.SetTraits != true) return;
            try
            {
                __result = Stars.ResolveTraits(planet, singleWorld);
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning("[OniStart] Keeping original traits. " + e.Message);
            }
        }
    }
}
