using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;
using static OniKit.I18n;

namespace OniKit
{
    internal sealed partial class Panel
    {
        private static readonly (Tool tool, string icon)[] CaptureTools =
        {
            (Tool.Vacuum, "overlay_oxygen"), (Tool.Gas, "ui_elements-gases"),
            (Tool.Liquid, "ui_elements-liquids"), (Tool.Mine, "icon_archetype_dig"),
            (Tool.Sweep, "icon_action_store"), (Tool.Release, "action_empty_contents")
        };

        private static readonly (Tool tool, string icon)[] WorkTools =
        {
            (Tool.Dig, "icon_action_dig"), (Tool.Build, "icon_errand_build"),
            (Tool.Dismantle, "icon_action_deconstruct"), (Tool.Move, "action_move_to_storage"),
            (Tool.WaterLock, "overlay_liquidvent"), (Tool.Fill, "ui_elements-solid"),
            (Tool.Background, "icon_inventory_geometric_wallpapers"), (Tool.Repair, "action_repair"),
            (Tool.Climate, "overlay_temperature"), (Tool.Sterilize, "icon_action_disinfect"),
            (Tool.Habitat, "overlay_rooms"), (Tool.DirtFill, null)
        };

        // 一次性工具复用建造栏分组和按钮，不给存档、研究树或材料清单添加占位建筑。
        [HarmonyPatch(typeof(PlanScreen), nameof(PlanScreen.ForceRefreshAllBuildingToggles))]
        private static class NativeTools
        {
            private static readonly Module[] Groups = { Module.Capsules, Module.Capture, Module.Work };

            private static void Prefix(PlanScreen __instance, Dictionary<string, GameObject> ___allSubCategoryObjects,
                GameObject ___subgroupPrefab, GameObject ___planButtonPrefab, bool ___useSubCategoryLayout,
                ref bool ___categoryPanelSizeNeedsRefresh)
            {
                var panel = Instance;
                if (panel == null) return;
                string query = BuildingGroupScreen.SearchIsEmpty ? "" : BuildingGroupScreen.Instance.inputField.text.Trim();
                foreach (var module in Groups)
                {
                    if (!Modules.Current.Enabled(module)) continue;
                    string category = module == Module.Capsules ? "HVAC" : "Utilities";
                    bool selected = __instance.ActiveCategoryToggleInfo?.userData is HashedString active && active == category;
                    string id = "OniKit" + module;
                    if (!___allSubCategoryObjects.TryGetValue(id, out var group))
                    {
                        if (!selected && query.Length == 0) continue;
                        group = Util.KInstantiateUI(___subgroupPrefab, __instance.GroupsTransform.gameObject, true);
                        group.name = id;
                        ___allSubCategoryObjects.Add(id, group);
                        var refs = group.GetComponent<HierarchyReferences>();
                        refs.GetReference<LocText>("HeaderLabel").SetText(T(module.ToString()));
                        Populate(panel, module, refs.GetReference<GridLayoutGroup>("Grid").gameObject, ___planButtonPrefab);
                    }
                    var layout = group.GetComponent<HierarchyReferences>();
                    layout.GetReference<RectTransform>("Header").gameObject.SetActive(___useSubCategoryLayout);
                    bool showGroup = query.Length == 0 ? selected :
                        T(module.ToString()).IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
                    bool any = false;
                    foreach (Transform child in layout.GetReference<GridLayoutGroup>("Grid").transform)
                    {
                        bool visible = showGroup || (query.Length > 0 &&
                            T(child.name).IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0);
                        if (child.name == "Undo" && !panel.undo.Available) visible = false;
                        // 连续两次搜索都没命中原版建筑时，也要重新计算工具列表高度。
                        if (child.gameObject.activeSelf != visible)
                        {
                            child.gameObject.SetActive(visible);
                            ___categoryPanelSizeNeedsRefresh = true;
                        }
                        if (!visible) continue;
                        child.GetComponent<PlanBuildingToggle>().SwitchViewMode(___useSubCategoryLayout);
                        any = true;
                    }
                    group.SetActive(any);
                }
            }

            private static void Populate(Panel panel, Module module, GameObject grid, GameObject prefab)
            {
                if (module == Module.Capsules)
                {
                    foreach (var tool in CapsuleArt.Tools)
                        if (Modules.Current.Allows(tool))
                            Add(grid, prefab, "Pod" + tool, panel.Pods.Icon(tool), () => panel.Choose(tool, true));
                    if (Modules.Current.PodSphere)
                        Add(grid, prefab, "Orbs", panel.Pods.OrbIcon, panel.OpenOrbs);
                }
                else
                {
                    foreach (var entry in module == Module.Capture ? CaptureTools : WorkTools)
                    {
                        var icon = entry.tool == Tool.DirtFill ? KitDirtTileConfig.Icon : Assets.GetSprite(entry.icon);
                        Add(grid, prefab, entry.tool.ToString(), icon, () => panel.Choose(entry.tool));
                    }
                }
                var moveGroup = Modules.Current.Capture ? Module.Capture : Modules.Current.Work ? Module.Work : Module.Capsules;
                if (module == moveGroup)
                    Add(grid, prefab, "Undo", Assets.GetSprite("arrow_back"), panel.UndoMove);
                if (module == Module.Capsules || (module == Module.Capture && !Modules.Current.Capsules))
                    Add(grid, prefab, "Routes", Assets.GetSprite("action_control"), panel.OpenRoutes);
            }

            private static void Add(GameObject grid, GameObject prefab, string key, Sprite sprite, System.Action use)
            {
                var obj = Util.KInstantiateUI(prefab, grid, true);
                obj.name = key;
                var toggle = obj.GetComponent<PlanBuildingToggle>();
                foreach (var text in obj.GetComponentsInChildren<LocText>(true))
                {
                    text.SetText(T(key));
                    text.enableAutoSizing = true;
                    text.fontSizeMax = PlanScreen.fontSizeStandardMode;
                    text.fontSizeMin = 12;
                    text.overflowMode = TMPro.TextOverflowModes.Ellipsis;
                    if (text.name == "NameLabel")
                        text.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 38);
                }
                foreach (string path in new[] { "BG/Image", "BG/Image_ListView" })
                {
                    var image = obj.transform.Find(path).GetComponent<Image>();
                    image.sprite = sprite;
                    image.preserveAspect = true;
                    image.rectTransform.sizeDelta = Vector2.one * (path == "BG/Image" ? 52 : 30);
                    if (path == "BG/Image") image.rectTransform.anchoredPosition = new Vector2(0, 19);
                }
                obj.transform.Find("FG").gameObject.SetActive(false);
                obj.GetComponent<MultiToggle>().ChangeState(0);
                obj.GetComponent<ToolTip>().SetSimpleTooltip(T(key));
                toggle.onClick += () =>
                {
                    toggle.isOn = false;
                    if (Instance == null || !Instance.Ready || Instance.Open) return;
                    PlanScreen.Instance.CloseRecipe(false);
                    PlanScreen.Instance.CloseCategoryPanel(false);
                    PlanScreen.Instance.ClearSelection();
                    use();
                };
            }
        }
    }
}
