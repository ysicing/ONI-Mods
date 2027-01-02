using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using ProcGen;
using UnityEngine;
using UnityEngine.UI;
using static OniStart.I18n;

namespace OniStart
{
    [HarmonyPatch(typeof(ModsScreen), "BuildDisplay")]
    internal static class ModOptions
    {
        private static void Postfix(ModsScreen __instance, IEnumerable ___displayedMods)
        {
            if (Game.Instance != null) return;
            // displayedMods 只包含当前筛选结果，不能用行号查找模组。
            var mods = Global.Instance.modManager.mods;
            foreach (var entry in ___displayedMods)
            {
                var row = Traverse.Create(entry);
                int index = row.Field<int>("mod_index").Value;
                if (index < 0 || index >= mods.Count || mods[index].staticID != "ysicing.OniStart") continue;
                var root = row.Field<RectTransform>("rect_transform").Value;
                if (root == null || root.Find("ModSettingsButton") != null) continue;
                var refs = root.GetComponent<HierarchyReferences>();
                var source = refs.GetReference<KButton>("ManageButton");
                var toggle = refs.GetReference<MultiToggle>("EnabledToggle");
                var options = Panel.CopyButton(source, "ModSettingsButton", T("Options"));
                var size = options.GetComponent<LayoutElement>();
                size.minWidth = size.preferredWidth = options.GetComponentInChildren<LocText>().preferredWidth + 22;
                options.transform.SetSiblingIndex(toggle.transform.GetSiblingIndex());
                options.onClick += () => Panel.Instance?.BeginOptions(__instance);
            }
        }
    }

    internal sealed partial class Panel
    {
        private enum ManagerPage { Printer, Skills, Team, Presets, StartTraits, Worlds, Rooms }
        private ManagerPage managerPage;
        private StarMap quickMap;

        internal static KButton CopyButton(KButton source, string name, string text)
        {
            var button = Util.KInstantiateUI<KButton>(source.gameObject, source.transform.parent.gameObject, true);
            button.name = name;
            button.ClearOnClick();
            var label = button.GetComponentInChildren<LocText>(true);
            label.key = "";
            label.SetText(text);
            button.GetComponent<ToolTip>()?.SetSimpleTooltip(text);
            return button;
        }

        private void Navigate(ManagerPage next)
        {
            ApplyQuickMap();
            quickMap = null;
            managerPage = next;
            if (next == ManagerPage.Rooms) PrepareRooms();
            picking = false;
            focus = -1;
            section = next == ManagerPage.Team ? 1 : 0;
            planet = member = worldPage = group = 0;
            traitFilter = 0;
            scroll = side = Vector2.zero;
            message = query = traitDetail = "";
        }

        internal void Back()
        {
            if (draft != null && picking && (draft.Map != null || quickMap != null))
            {
                picking = false;
                focus = -1;
                return;
            }
            Close();
        }

        private void DrawDetails()
        {
            GUILayout.BeginHorizontal();
            var next = managerPage;
            if (source is ModsScreen)
            {
                next = (ManagerPage)Tabs((int)managerPage, T("PodOptions"), T("Skills"), T("EditStarters"),
                    T("Presets"), T("StartTraits"), T("ClusterLayout"), T("RoomSizes"));
            }
            else if (source is MinionSelectScreen && Settings.Active.Advanced)
            {
                if (Click(T("EditCrew"), 0, managerPage == ManagerPage.Team)) next = ManagerPage.Team;
                if (Click(T("Presets"), 0, managerPage == ManagerPage.Presets)) next = ManagerPage.Presets;
            }
            else GUILayout.Label(T(source is MinionSelectScreen ? "Presets" : "ClusterLayout"), headline);
            GUILayout.EndHorizontal();
            if (next != managerPage)
            {
                GUI.FocusControl(null);
                Navigate(next);
            }
            GUILayout.Space(12);
            GUILayout.BeginHorizontal(GUILayout.Height(550));
            switch (managerPage)
            {
                case ManagerPage.Team: DrawTeam(false); break;
                case ManagerPage.StartTraits: DrawStartTraits(); break;
                case ManagerPage.Printer: DrawPrinter(); break;
                case ManagerPage.Worlds: DrawWorlds(); break;
                case ManagerPage.Presets: DrawPresets(); break;
                case ManagerPage.Skills: DrawSkills(); break;
                case ManagerPage.Rooms: DrawRooms(); break;
            }
            GUILayout.EndHorizontal();
        }

        private static string IntervalText(int cycles)
        {
            if (cycles == 0) return T("Default");
            return cycles == 1 ? T("Cycle", cycles) : T("Cycles", cycles);
        }

        private static string TraitNames(Planet w)
        {
            return string.Join(T("ListSeparator"), w.Traits.Select(id => Local(SettingsCache.GetCachedWorldTrait(id, false)?.name) ?? id));
        }

        private void PreviewStart(string id)
        {
            if (draft.Map?.Template == id) quickMap = null;
            else quickMap = Stars.Import(id, SettingsCache.clusterLayouts.clusterCache[id]);
            picking = false;
            focus = -1;
            query = message = "";
            scroll = Vector2.zero;
        }

        private void ApplyQuickMap()
        {
            // 等换页或保存时再替换星群，试选后切回「跟随地图」应保留原有布局。
            if (quickMap != null && quickMap.Worlds[0].SetTraits) draft.Map = quickMap;
        }

        private void DrawStartTraits()
        {
            GUILayout.BeginVertical(GUILayout.Width(972));
            if (!Ready) GUILayout.Label(T("NeedCluster"), small);
            else if (picking || (draft.Map == null && quickMap == null))
            {
                GUILayout.Label(T("PickCluster"), headline);
                GUILayout.Label(draft.Map == null ? T("OneGameHint") :
                    T("ReplaceLayout", LayoutName(draft.Map.Template)), small);
                DrawTemplateList(PreviewStart);
            }
            else
            {
                var map = quickMap ?? draft.Map;
                var w = map.Worlds[0];
                GUILayout.BeginHorizontal();
                GUILayout.Label(LayoutName(map.Template) + "  /  " + WorldName(w.Id), headline, GUILayout.Width(397));
                if (Click(T("SwitchCluster"), 121)) { picking = true; ResetScroll(); }
                ProcGen.World world;
                if (!SettingsCache.worlds.worldCache.TryGetValue(w.Id, out world))
                {
                    GUILayout.EndHorizontal();
                    GUILayout.Label(T("NoStart"), small);
                    GUILayout.EndVertical();
                    return;
                }
                MapTraitMode(w);
                GUILayout.EndHorizontal();
                GUILayout.Label(!w.SetTraits ? T("PickMultipleTraits") :
                    w.Traits.Count == 0 ? T("NoTraits") : TraitNames(w), small, GUILayout.Height(49));
                DrawTraitChoices(w, w.SetTraits ? w.Traits : new List<string>(), world, 309, 47, 310);
                GUILayout.Label(T("LayoutScope", LayoutName(map.Template)), small);
            }
            GUILayout.EndVertical();
        }
    }
}
