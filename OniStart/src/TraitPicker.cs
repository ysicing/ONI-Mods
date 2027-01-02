using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using ProcGen;
using UnityEngine;
using static OniStart.I18n;

namespace OniStart
{
    [HarmonyPatch(typeof(ColonyDestinationSelectScreen), "OnSpawn")]
    internal static class Destination
    {
        private static void Prefix(ColonyDestinationSelectScreen __instance)
        {
            TraitSelection.Current = null;
            Panel.Destination = __instance;
            Panel.Cluster = null;
        }

        private static void Postfix(KButton ___customizeButton)
        {
            var button = Panel.CopyButton(___customizeButton, "OniStart.Traits", T("ChooseWorldTraits"));
            button.transform.SetSiblingIndex(___customizeButton.transform.GetSiblingIndex());
            button.onClick += () => Panel.Instance?.BeginTraits();
            button.GetComponent<ToolTip>()?.SetSimpleTooltip(T("TraitTip"));
            if (Settings.Active.Advanced)
            {
                var layout = Panel.CopyButton(___customizeButton, "OniStart.Layout", T("ClusterLayout"));
                layout.transform.SetSiblingIndex(___customizeButton.transform.GetSiblingIndex());
                layout.onClick += () => Panel.Instance?.BeginLayout();
            }
        }
    }

    [HarmonyPatch(typeof(AsteroidDescriptorPanel), nameof(AsteroidDescriptorPanel.SelectWholeClusterDetails))]
    internal static class SelectCluster
    {
        private static void Postfix(ColonyDestinationAsteroidBeltData cluster)
        {
            Panel.Cluster = cluster;
            Panel.SelectedSlot = cluster.Layout.startWorldIndex;
        }
    }

    [HarmonyPatch(typeof(AsteroidDescriptorPanel), "SelectAsteroidInCluster")]
    internal static class SelectAsteroid
    {
        private static void Postfix(ColonyDestinationAsteroidBeltData cluster, ProcGen.World asteroid)
        {
            Panel.SelectedSlot = PreviewLayout.Slot(cluster, asteroid);
        }
    }

    internal sealed partial class Panel
    {
        internal static ColonyDestinationAsteroidBeltData Cluster;
        internal static int SelectedSlot;
        private TraitSelection traitDraft;
        private List<List<string>> rolledTraits;
        private string traitDetail;
        private int traitFilter;

        internal void BeginTraits()
        {
            if (Open || !Visible(Destination) || Cluster == null || Cluster.Layout.worldPlacements.Count == 0) return;
            var layout = Cluster.Layout;
            var selection = TraitSelection.Edit(Cluster.beltPath, layout);
            var rolls = new List<List<string>>();
            // 预览从起始星开始展示，生成种子却按原始槽位递增。
            for (int i = 0; i < selection.Worlds.Count; i++)
            {
                var world = SettingsCache.worlds.GetWorldData(selection.Worlds[i].Id);
                rolls.Add(SettingsCache.GetRandomTraits(Cluster.seed > 0 ? Cluster.seed + i : Cluster.seed, world));
            }
            rolledTraits = rolls;
            traitDraft = selection;
            planet = Mathf.Clamp(SelectedSlot, 0, selection.Worlds.Count - 1);
            traitFilter = 0;
            focus = -1;
            query = message = traitDetail = "";
            scroll = side = Vector2.zero;
            blocker.SetActive(true);
        }

        private void ApplyTraits()
        {
            Settings.Check(Visible(Destination) && Cluster?.beltPath == traitDraft.Template, T("ClusterChanged"));
            foreach (var w in traitDraft.Worlds)
                if (w.SetTraits) Stars.ResolveTraits(w, SettingsCache.worlds.GetWorldData(w.Id));
            TraitSelection.Current = traitDraft;
            Close();
            Destination.RefreshRowsAndDescriptions();
        }

        private void NextPlanet(int direction)
        {
            int count = traitDraft.Worlds.Count;
            int start = Cluster.Layout.startWorldIndex;
            int index = planet == start ? 0 : planet < start ? planet + 1 : planet;
            index = (index + count + direction) % count;
            SelectPlanet(index == 0 ? start : index <= start ? index - 1 : index);
            side.y = Mathf.Max(0, (index - 10) * 37);
        }

        private void SelectPlanet(int index)
        {
            planet = index;
            traitFilter = 0;
            scroll = Vector2.zero;
            focus = -1;
            query = message = traitDetail = "";
            GUI.FocusControl(null);
        }

        private void DrawTraitPicker()
        {
            int start = Cluster.Layout.startWorldIndex;
            var planets = traitDraft.Worlds;
            GUILayout.BeginHorizontal();
            GUILayout.Label(T("WorldTraits"), headline, GUILayout.Width(255));
            GUILayout.Label(LayoutName(traitDraft.Template), headline);
            GUILayout.FlexibleSpace();
            if (Click(T("ResetAll"), 132))
            {
                foreach (var p in planets) p.SetTraits = false;
                message = "";
            }
            GUILayout.EndHorizontal();
            GUILayout.Space(12);
            GUILayout.BeginHorizontal(GUILayout.Height(550));
            GUILayout.BeginVertical(GUILayout.Width(247));
            side = GUILayout.BeginScrollView(side, GUILayout.Height(536));
            for (int row = 0; row < planets.Count; row++)
            {
                int index = row == 0 ? start : row <= start ? row - 1 : row;
                var p = planets[index];
                string badge = index == start ? T("Start") + "  " : row + "   ";
                if (Click(badge + WorldName(p.Id) + (p.SetTraits ? "  ✓" : ""), 222, index == planet))
                    SelectPlanet(index);
            }
            GUILayout.EndScrollView();
            GUILayout.EndVertical();
            GUILayout.Space(10);
            GUILayout.BeginVertical(GUILayout.Width(708));
            var w = planets[planet];
            GUILayout.BeginHorizontal();
            GUILayout.Label(WorldName(w.Id), headline, GUILayout.Width(224));
            if (Click(T("UseSeed"), 144, !w.SetTraits))
            {
                w.SetTraits = false;
                message = "";
            }
            bool manual = w.SetTraits && w.Traits.Count > 0;
            if (Click(manual ? T("CustomCount", w.Traits.Count) : T("LockTraits"), 136, manual) && !manual)
            {
                w.Traits = new List<string>(rolledTraits[planet]);
                w.SetTraits = true;
                message = "";
            }
            if (Click(T("NoTraits"), 144, w.SetTraits && w.Traits.Count == 0))
            {
                w.Traits.Clear();
                w.SetTraits = true;
                message = "";
            }
            GUILayout.EndHorizontal();
            var current = w.SetTraits ? w.Traits : rolledTraits[planet];
            var names = current.Select(id => Local(SettingsCache.GetCachedWorldTrait(id, false)?.name) ?? id);
            GUILayout.Label(current.Count == 0 ? T("NoTraits") : string.Join("  ·  ", names), small, GUILayout.Height(47));
            DrawTraitChoices(w, current, SettingsCache.worlds.GetWorldData(w.Id), 334, 66);
            GUILayout.EndVertical();
            GUILayout.EndHorizontal();
        }

        private void MapTraitMode(Planet w)
        {
            if (Click(T("MapDefault"), 141, !w.SetTraits)) { w.SetTraits = false; message = ""; }
            if (Click(T("NoTraits"), 126, w.SetTraits && w.Traits.Count == 0))
            {
                w.SetTraits = true;
                w.Traits.Clear();
                message = "";
            }
            if (!w.SetTraits && w.Traits.Count > 0 && Click(T("RestoreTraits"), 146))
            {
                w.SetTraits = true;
                message = "";
            }
        }

        private void DrawTraitChoices(Planet w, List<string> current, ProcGen.World world, int height, int detailHeight, int buttonWidth = 222)
        {
            var catalog = SettingsCache.GetCachedWorldTraits().Where(Stars.Available).ToList();
            var recommended = new HashSet<WorldTrait>(catalog.Where(t => Stars.Recommended(world, t)));
            var chosen = current.Select(id => SettingsCache.GetCachedWorldTrait(id, false)).Where(t => t != null).ToList();
            GUILayout.BeginHorizontal();
            int next = Tabs(traitFilter, T("AllTraits", catalog.Count), T("RecommendedTraits", recommended.Count),
                T("SelectedTraits", chosen.Count));
            if (next != traitFilter)
            {
                traitFilter = next;
                scroll = Vector2.zero;
                message = "";
            }
            Search();
            GUILayout.EndHorizontal();

            scroll = GUILayout.BeginScrollView(scroll, GUILayout.Height(height));
            int count = 0;
            if (Event.current.type == EventType.Repaint) traitDetail = "";
            foreach (var trait in catalog)
            {
                bool selected = current.Contains(trait.filePath);
                bool extra = !recommended.Contains(trait);
                if ((traitFilter == 1 && extra) || (traitFilter == 2 && !selected)) continue;
                var title = Local(trait.name);
                if ((title + trait.filePath).IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0) continue;
                string restriction = selected ? null : Stars.TraitRestriction(world, trait);
                var conflict = selected ? null : chosen.FirstOrDefault(other => Stars.Conflicts(other, trait));
                string reason = restriction != null ? T(restriction, title) :
                    conflict != null ? T("TraitConflict", title, Local(conflict.name)) : null;
                if (count++ % 3 == 0) GUILayout.BeginHorizontal();
                string text = (selected ? "✓  " : reason != null ? "×  " : extra ? "+  " : "") + title;
                if (Click(text, buttonWidth, selected))
                {
                    if (reason != null) message = reason;
                    else
                    {
                        message = "";
                        if (!w.SetTraits) w.Traits = new List<string>(current);
                        w.SetTraits = true;
                        if (selected) w.Traits.Remove(trait.filePath);
                        else w.Traits.Add(trait.filePath);
                    }
                }
                if (Event.current.type == EventType.Repaint && (focus == buttonIndex - 1 ||
                    (focus < 0 && GUILayoutUtility.GetLastRect().Contains(Event.current.mousePosition))))
                    traitDetail = reason ?? (extra ? T("ExtraTrait", title) : title) + "    " + Local(trait.description);
                if (count % 3 == 0) GUILayout.EndHorizontal();
            }
            if (count % 3 != 0) GUILayout.EndHorizontal();
            if (count == 0) GUILayout.Label(T("NoAvailableTraits"), small);
            GUILayout.EndScrollView();
            GUILayout.Label(traitDetail, small, GUILayout.Height(detailHeight));
        }
    }
}
