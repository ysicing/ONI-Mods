using System;
using System.Collections.Generic;
using System.Linq;
using ProcGen;
using Klei.CustomSettings;
using UnityEngine;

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
                GUILayout.Label(c.worldPlacements.Count + " 颗星球   ·   起始星  " + start, small);
                GUILayout.EndHorizontal();
            }
            if (!found) GUILayout.Label("没有匹配的星群，试试星群名或起始星名。", small);
            GUILayout.EndScrollView();
        }

        private void DrawWorlds()
        {
            GUILayout.BeginVertical(GUILayout.Width(973));
            if (!Ready)
            {
                GUILayout.Label("选择「新游戏」并进入选星界面后，再打开星群编辑器。", small);
                if (draft.Map != null && Click("停用已保存的星群", 226)) draft.Map = null;
                GUILayout.EndVertical();
                return;
            }
            string current = CurrentTemplate();
            var map = draft.Map;
            if (map == null || picking)
            {
                GUILayout.BeginHorizontal();
                if (current != null && SettingsCache.clusterLayouts.clusterCache.ContainsKey(current) &&
                    Click("编辑当前星群   " + LayoutName(current), 420, true)) Import(current);
                if (map != null && Click("返回已编辑的星群", 197)) picking = false;
                GUILayout.EndHorizontal();
                GUILayout.Label(map == null ? "选择要编辑的星群。保存后，该星群将使用你指定的星球组合。" :
                    "选择其他星群并保存，会替换当前星群设置。", small);
                DrawTemplateList(Import);
            }
            else
            {
                GUILayout.BeginHorizontal();
                if (Click(LayoutName(map.Template) + "   换星群", 233)) { picking = true; ResetScroll(); }
                int next = Tabs(worldPage, "星球", "类型", "星球特质", "陨石季", "资源点");
                if (next != worldPage) { worldPage = next; ResetScroll(); }
                if (Click("恢复原版", 104)) { draft.Map = null; ResetScroll(); }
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
                    GUILayout.Label("新游戏请选择「" + LayoutName(map.Template) + "」使此配置生效。", small);
            }
            GUILayout.EndVertical();
        }

        private void PlanetList(StarMap map)
        {
            planet = Mathf.Clamp(planet, 0, map.Worlds.Count - 1);
            side = GUILayout.BeginScrollView(side, GUILayout.Height(393));
            for (int i = 0; i < map.Worlds.Count; i++)
                if (Click((i == 0 ? "起始  " : i + "   ") + WorldName(map.Worlds[i].Id), 199, i == planet))
                {
                    planet = i;
                    scroll = Vector2.zero;
                    query = "";
                }
            GUILayout.EndScrollView();
            GUILayout.BeginHorizontal();
            if (Click("新增星球") && map.Worlds.Count < 24)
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
            if (planet != 0 && Click("移除"))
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
                GUILayout.Label("找不到星球，请更换模板。");
                return;
            }
            if (worldPage == 0)
            {
                int rings = Step("星群环数", map.Rings, 2, 30);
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
                w.Width = Step("宽度", w.Width, Math.Max(64, original.worldsize.x / 2), Math.Min(1024, original.worldsize.x * 2), 8, " 格");
                w.Height = Step("高度", w.Height, Math.Max(64, original.worldsize.y / 2), Math.Min(1024, original.worldsize.y * 2), 8, " 格");
                if (Click("原始尺寸   " + original.worldsize.x + " × " + original.worldsize.y, 229))
                {
                    w.Width = original.worldsize.x;
                    w.Height = original.worldsize.y;
                }
                GUILayout.Space(10);
                if (planet == 0) GUILayout.Label("起始星位于星图中心", small);
                else
                {
                    GUILayout.BeginHorizontal();
                    if (Click("按星环放置", 183, !w.Pinned)) w.Pinned = false;
                    if (Click("固定六角坐标", 183, w.Pinned))
                    {
                        w.Pinned = true;
                        if (w.Distance == 0) w.Q = w.Min;
                    }
                    GUILayout.EndHorizontal();
                    if (w.Pinned)
                    {
                        w.Q = Step("坐标 Q", w.Q, 1 - map.Rings, map.Rings - 1);
                        w.R = Step("坐标 R", w.R, 1 - map.Rings, map.Rings - 1);
                    }
                    else
                    {
                        w.Min = Step("最近星环", w.Min, 1, w.Max);
                        w.Max = Step("最远星环", w.Max, w.Min, map.Rings - 1);
                    }
                    w.Buffer = Step("随机放置间距", w.Buffer, 0, map.Rings - 1, 1, " 格");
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
                    GUILayout.Label(size.x + " × " + size.y + " 格", small);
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
                if (Click("沿用原版", 148, !specified)) specified = false;
                if (Click("手选  ·  " + selection.Count + " 项", 158, specified)) specified = true;
                if (Click(traits ? "无特质" : "无陨石季", 165))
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
                case "MeteorShowers": return "常规陨石季";
                case "TemporalTearMeteorShowers": return "时空裂口";
                case "SpacedOutStyleStartMeteorShowers": return "眼冒金星 · 起始星";
                case "SpacedOutStyleRocketMeteorShowers": return "眼冒金星 · 火箭星";
                case "SpacedOutStyleWarpMeteorShowers": return "眼冒金星 · 传送星";
                case "ClassicStyleStartMeteorShowers": return "经典 · 起始星";
                case "ClassicStyleWarpMeteorShowers": return "经典 · 传送星";
                case "CeresMeteorShowers": return "谷神星";
                case "PrehistoricMeteorShowers": return "史前星球";
            }
            var world = SettingsCache.worlds.worldCache.Values.FirstOrDefault(w => w.seasons.Contains(id));
            return world != null ? Clean(world.GetProperName()) : id.Replace("MeteorShowers", "陨石季");
        }

        private void ResourceList(StarMap map)
        {
            group = Mathf.Clamp(group, 0, Math.Max(0, map.Resources.Count - 1));
            side = GUILayout.BeginScrollView(side, GUILayout.Height(388));
            for (int i = 0; i < map.Resources.Count; i++)
            {
                var g = map.Resources[i];
                if (Click("第 " + (i + 1) + " 组     " + g.Count + " 处   " + g.Min + "–" + g.Max + " 环", 199, group == i))
                {
                    group = i;
                    query = "";
                    scroll = Vector2.zero;
                }
            }
            GUILayout.EndScrollView();
            GUILayout.BeginHorizontal();
            if (Click("新增资源组"))
            {
                map.Resources.Add(new ResourceGroup { Min = 1, Max = map.Rings - 1, Count = 1, Duplicates = true });
                group = map.Resources.Count - 1;
                ResetScroll();
            }
            if (map.Resources.Count > 0 && Click("移除"))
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
            g.Count = Step("资源点数量", g.Count, 1, 100);
            g.Min = Step("最近星环", g.Min, 1, g.Max);
            g.Max = Step("最远星环", g.Max, g.Min, map.Rings - 1);
            GUILayout.BeginHorizontal();
            if (Click("允许重复", 171, g.Duplicates)) g.Duplicates = !g.Duplicates;
            if (Click("分散放置", 171, g.Spread)) g.Spread = !g.Spread;
            if (Click("优先保证生成", 171, g.Guarantee)) g.Guarantee = !g.Guarantee;
            GUILayout.EndHorizontal();
            Search();
            scroll = GUILayout.BeginScrollView(scroll, GUILayout.Height(241));
            Choices(Stars.Resources(), id => Local("STRINGS.UI.SPACEDESTINATIONS.HARVESTABLE_POI." +
                id.Substring("HarvestableSpacePOI_".Length).ToUpperInvariant() + ".NAME"), g.Ids);
            GUILayout.EndScrollView();
        }
    }
}
