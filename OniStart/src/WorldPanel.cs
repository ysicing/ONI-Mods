using System;
using System.Collections.Generic;
using System.Linq;
using ProcGen;
using Klei.CustomSettings;
using UnityEngine;
using static OniStart.I18n;

namespace OniStart
{
    internal sealed partial class Panel
    {
        private int group;
        private bool picking;
        private static bool Ready
        {
            get
            {
                return SettingsCache.clusterLayouts?.clusterCache?.Count > 0 && SettingsCache.worlds?.worldCache?.Count > 0;
            }
        }

        private static string WorldName(string id)
        {
            ProcGen.World w;
            return SettingsCache.worlds.worldCache.TryGetValue(id, out w) ? Clean(w.GetProperName()) : id;
        }

        private static string LayoutName(string id)
        {
            ClusterLayout c;
            return SettingsCache.clusterLayouts.clusterCache.TryGetValue(id, out c) ? Local(c.name) : id;
        }

        private static string CurrentTemplate()
        {
            // 主菜单只加载了模板目录，选星页才会初始化当前选项的等级表。
            if (!Visible(Destination) || CustomGameSettings.Instance == null) return null;
            return CustomGameSettings.Instance.GetCurrentQualitySetting(CustomGameSettingConfigs.ClusterLayout)?.id;
        }

        private void Import(string id)
        {
            if (draft.Map?.Template == id)
            {
                picking = false;
                return;
            }
            draft.Map = Stars.Import(id, SettingsCache.clusterLayouts.clusterCache[id]);
            group = planet = worldPage = 0;
            focus = -1;
            picking = false;
            ResetScroll();
        }

        private void DrawTemplateList(System.Action<string> select)
        {
            Search();
            scroll = GUILayout.BeginScrollView(scroll, GUILayout.Height(413));
            bool found = false;
            foreach (var pair in SettingsCache.clusterLayouts.clusterCache.OrderBy(c => c.Value.menuOrder))
            {
                var c = pair.Value;
                if (c.clusterCategory == ClusterLayout.ClusterCategory.Vanilla || c.numRings < 2 ||
                    c.skip != ClusterLayout.Skip.Never || c.worldPlacements.Count == 0 ||
                    c.worldPlacements.Any(p => !SettingsCache.worlds.worldCache.ContainsKey(p.world))) continue;
                var name = Local(c.name);
                string start = WorldName(c.GetStartWorld());
                if ((name + start + c.coordinatePrefix).IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0) continue;
                found = true;
                GUILayout.BeginHorizontal();
                if (Click(name, 380)) select(pair.Key);
                GUILayout.Label(T("ClusterSummary", c.worldPlacements.Count, start), small);
                GUILayout.EndHorizontal();
            }
            if (!found) GUILayout.Label(T("NoCluster"), small);
            GUILayout.EndScrollView();
        }

        private void DrawWorlds()
        {
            GUILayout.BeginVertical(GUILayout.Width(973));
            if (!Ready)
            {
                GUILayout.Label(T("NeedCluster"), small);
                if (draft.Map != null && Click(T("DisableCluster"), 226)) draft.Map = null;
                GUILayout.EndVertical();
                return;
            }
            string current = CurrentTemplate();
            var map = draft.Map;
            if (map == null || picking)
            {
                GUILayout.BeginHorizontal();
                if (current != null && SettingsCache.clusterLayouts.clusterCache.ContainsKey(current) &&
                    Click(T("EditCluster", LayoutName(current)), 420, true)) Import(current);
                if (map != null && Click(T("BackToCluster"), 197)) picking = false;
                GUILayout.EndHorizontal();
                GUILayout.Label(map == null ? T("PickLayout") :
                    T("ReplaceCluster"), small);
                DrawTemplateList(Import);
            }
            else
            {
                GUILayout.BeginHorizontal();
                if (Click(LayoutName(map.Template) + "   " + T("SwitchCluster"), 233)) { picking = true; ResetScroll(); }
                int next = Tabs(worldPage, T("Worlds"), T("Type"), T("WorldTraits"), T("Meteors"), T("Resources"));
                if (next != worldPage) { worldPage = next; ResetScroll(); }
                if (Click(T("Restore"), 104)) { draft.Map = null; ResetScroll(); }
                GUILayout.EndHorizontal();
                GUILayout.BeginHorizontal();
                GUILayout.BeginVertical(GUILayout.Width(228));
                if (worldPage == 4) ResourceList(map); else PlanetList(map);
                GUILayout.EndVertical();
                GUILayout.Space(12);
                GUILayout.BeginVertical(GUILayout.Width(723));
                if (worldPage == 4) ResourceDetails(map);
                else PlanetDetails(map);
                GUILayout.EndVertical();
                GUILayout.EndHorizontal();
                if (string.IsNullOrEmpty(message) && current != map.Template)
                    GUILayout.Label(T("UseCluster", LayoutName(map.Template)), small);
            }
            GUILayout.EndVertical();
        }

        private void PlanetList(StarMap map)
        {
            planet = Mathf.Clamp(planet, 0, map.Worlds.Count - 1);
            side = GUILayout.BeginScrollView(side, GUILayout.Height(393));
            for (int i = 0; i < map.Worlds.Count; i++)
                if (Click((i == 0 ? T("Start") + "  " : i + "   ") + WorldName(map.Worlds[i].Id), 199, i == planet))
                {
                    planet = i;
                    scroll = Vector2.zero;
                    query = "";
                }
            GUILayout.EndScrollView();
            GUILayout.BeginHorizontal();
            if (Click(T("AddWorld")) && map.Worlds.Count < 24)
            {
                var w = Stars.FromWorld(map.Worlds.Last().Id);
                w.Min = Math.Min(3, map.Rings - 1);
                w.Max = map.Rings - 1;
                w.Buffer = 1;
                map.Worlds.Add(w);
                planet = map.Worlds.Count - 1;
                worldPage = 1;
                ResetScroll();
            }
            if (planet != 0 && Click(T("Remove")))
            {
                map.Worlds.RemoveAt(planet--);
                ResetScroll();
            }
            GUILayout.EndHorizontal();
        }

        private void PlanetDetails(StarMap map)
        {
            var w = map.Worlds[planet];
            ProcGen.World original;
            if (!SettingsCache.worlds.worldCache.TryGetValue(w.Id, out original))
            {
                GUILayout.Label(T("NoWorld"));
                return;
            }
            if (worldPage == 0)
            {
                int rings = Step(T("Rings"), map.Rings, 2, 30);
                if (rings != map.Rings)
                {
                    map.Rings = rings;
                    foreach (var p in map.Worlds)
                    {
                        p.Max = Math.Min(p.Max, rings - 1);
                        p.Min = Math.Min(p.Min, p.Max);
                        p.Buffer = Math.Min(p.Buffer, rings - 1);
                    }
                    foreach (var g in map.Resources)
                    {
                        g.Max = Math.Min(g.Max, rings - 1);
                        g.Min = Math.Min(g.Min, g.Max);
                    }
                }
                GUILayout.Space(10);
                GUILayout.Label(WorldName(w.Id), headline);
                w.Width = Step(T("Width"), w.Width, Math.Max(64, original.worldsize.x / 2), Math.Min(1024, original.worldsize.x * 2), 8, T("Tiles", w.Width));
                w.Height = Step(T("Height"), w.Height, Math.Max(64, original.worldsize.y / 2), Math.Min(1024, original.worldsize.y * 2), 8, T("Tiles", w.Height));
                if (Click(T("OriginalSize", original.worldsize.x, original.worldsize.y), 229))
                {
                    w.Width = original.worldsize.x;
                    w.Height = original.worldsize.y;
                }
                GUILayout.Space(10);
                if (planet == 0) GUILayout.Label(T("CenterHint"), small);
                else
                {
                    GUILayout.BeginHorizontal();
                    if (Click(T("ByRing"), 183, !w.Pinned)) w.Pinned = false;
                    if (Click(T("FixedHex"), 183, w.Pinned))
                    {
                        w.Pinned = true;
                        if (w.Distance == 0) w.Q = w.Min;
                    }
                    GUILayout.EndHorizontal();
                    if (w.Pinned)
                    {
                        w.Q = Step(T("CoordQ"), w.Q, 1 - map.Rings, map.Rings - 1);
                        w.R = Step(T("CoordR"), w.R, 1 - map.Rings, map.Rings - 1);
                    }
                    else
                    {
                        w.Min = Step(T("MinRing"), w.Min, 1, w.Max);
                        w.Max = Step(T("MaxRing"), w.Max, w.Min, map.Rings - 1);
                    }
                    w.Buffer = Step(T("Spacing"), w.Buffer, 0, map.Rings - 1, 1, T("Gap", w.Buffer));
                }
            }
            if (worldPage == 1)
            {
                Search();
                var candidates = SettingsCache.clusterLayouts.clusterCache.Values.Where(c => c.clusterCategory != ClusterLayout.ClusterCategory.Vanilla && c.worldPlacements.Count > 0)
                    .SelectMany(c => c.worldPlacements.Where((p, i) => (i == c.startWorldIndex) == (planet == 0)))
                    .Select(p => p.world).Distinct().Where(SettingsCache.worlds.worldCache.ContainsKey);
                scroll = GUILayout.BeginScrollView(scroll, GUILayout.Height(388));
                foreach (string id in candidates)
                {
                    var name = WorldName(id);
                    if ((name + id).IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    GUILayout.BeginHorizontal();
                    if (Click(name, 242, w.Id == id) && id != w.Id)
                    {
                        var replacement = Stars.FromWorld(id);
                        replacement.Min = w.Min;
                        replacement.Max = w.Max;
                        replacement.Buffer = w.Buffer;
                        replacement.Inner = w.Inner;
                        replacement.Pinned = w.Pinned;
                        replacement.Q = w.Q;
                        replacement.R = w.R;
                        map.Worlds[planet] = replacement;
                    }
                    var size = SettingsCache.worlds.worldCache[id].worldsize;
                    GUILayout.Label(T("Tiles", size.x + " × " + size.y), small);
                    GUILayout.EndHorizontal();
                }
                GUILayout.EndScrollView();
            }
            if (worldPage == 2 || worldPage == 3)
            {
                bool traits = worldPage == 2;
                bool specified = traits ? w.SetTraits : w.SetMeteors;
                var selection = traits ? w.Traits : w.Meteors;
                GUILayout.BeginHorizontal();
                if (Click(T("UseDefault"), 148, !specified)) specified = false;
                if (Click(T("CustomCount", selection.Count), 158, specified)) specified = true;
                if (Click(traits ? T("NoTraits") : T("NoMeteors"), 165))
                {
                    specified = true;
                    selection.Clear();
                }
                GUILayout.EndHorizontal();
                if (traits) w.SetTraits = specified; else w.SetMeteors = specified;
                if (!specified) return;
                Search();
                scroll = GUILayout.BeginScrollView(scroll, GUILayout.Height(344));
                if (traits) DrawTraitChoices(w, selection, original);
                else Choices(Stars.Meteors(), SeasonName, selection);
                GUILayout.EndScrollView();
            }
        }

        private static string SeasonName(string id)
        {
            switch (id)
            {
                case "MeteorShowers": return T("Showers");
                case "TemporalTearMeteorShowers": return T("TemporalTear");
                case "SpacedOutStyleStartMeteorShowers": return T("SpacedStart");
                case "SpacedOutStyleRocketMeteorShowers": return T("SpacedRocket");
                case "SpacedOutStyleWarpMeteorShowers": return T("SpacedWarp");
                case "ClassicStyleStartMeteorShowers": return T("ClassicStart");
                case "ClassicStyleWarpMeteorShowers": return T("ClassicWarp");
                case "CeresMeteorShowers": return T("Ceres");
                case "PrehistoricMeteorShowers": return T("Prehistoric");
            }
            var world = SettingsCache.worlds.worldCache.Values.FirstOrDefault(w => w.seasons.Contains(id));
            return world != null ? Clean(world.GetProperName()) : id.Replace("MeteorShowers", T("Meteors"));
        }

        private void ResourceList(StarMap map)
        {
            group = Mathf.Clamp(group, 0, Math.Max(0, map.Resources.Count - 1));
            side = GUILayout.BeginScrollView(side, GUILayout.Height(388));
            for (int i = 0; i < map.Resources.Count; i++)
            {
                var g = map.Resources[i];
                if (Click(T("Group", i + 1, g.Count, g.Min, g.Max), 199, group == i))
                {
                    group = i;
                    query = "";
                    scroll = Vector2.zero;
                }
            }
            GUILayout.EndScrollView();
            GUILayout.BeginHorizontal();
            if (Click(T("AddGroup")))
            {
                map.Resources.Add(new ResourceGroup { Min = 1, Max = map.Rings - 1, Count = 1, Duplicates = true });
                group = map.Resources.Count - 1;
                ResetScroll();
            }
            if (map.Resources.Count > 0 && Click(T("Remove")))
            {
                map.Resources.RemoveAt(group);
                group = 0;
                ResetScroll();
            }
            GUILayout.EndHorizontal();
        }

        private void ResourceDetails(StarMap map)
        {
            if (map.Resources.Count == 0) return;
            var g = map.Resources[group];
            g.Count = Step(T("Sites"), g.Count, 1, 100);
            g.Min = Step(T("MinRing"), g.Min, 1, g.Max);
            g.Max = Step(T("MaxRing"), g.Max, g.Min, map.Rings - 1);
            GUILayout.BeginHorizontal();
            if (Click(T("Duplicates"), 171, g.Duplicates)) g.Duplicates = !g.Duplicates;
            if (Click(T("Spread"), 171, g.Spread)) g.Spread = !g.Spread;
            if (Click(T("Guarantee"), 171, g.Guarantee)) g.Guarantee = !g.Guarantee;
            GUILayout.EndHorizontal();
            Search();
            scroll = GUILayout.BeginScrollView(scroll, GUILayout.Height(241));
            Choices(Stars.Resources(), id => Local("STRINGS.UI.SPACEDESTINATIONS.HARVESTABLE_POI." +
                id.Substring("HarvestableSpacePOI_".Length).ToUpperInvariant() + ".NAME"), g.Ids);
            GUILayout.EndScrollView();
        }
    }
}
