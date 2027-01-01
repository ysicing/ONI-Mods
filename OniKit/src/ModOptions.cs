using System;
using System.Collections;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static OniKit.I18n;

namespace OniKit
{
    // 原版和 Mod Manager 都会重建列表。始终按模组 ID 找到本行，不依赖语言和显示顺序。
    [HarmonyPatch(typeof(ModsScreen), "BuildDisplay")]
    internal static class ModOptions
    {
        private const string ButtonName = "OniKitOptions";

        private static void Postfix(ModsScreen __instance, IList ___displayedMods)
        {
            var mods = Global.Instance.modManager.mods;
            foreach (var row in ___displayedMods)
            {
                var info = Traverse.Create(row);
                int index = info.Field<int>("mod_index").Value;
                if (index < 0 || index >= mods.Count || mods[index].staticID != "ysicing.OniKit") continue;
                var entry = info.Field<RectTransform>("rect_transform").Value;
                if (entry == null || entry.Find(ButtonName) != null) return;
                var references = entry.GetComponent<HierarchyReferences>();
                var manage = references?.TryGetReference<KButton>("ManageButton");
                var toggle = references?.TryGetReference<MultiToggle>("EnabledToggle");
                if (manage == null || toggle == null) return;

                var button = Util.KInstantiateUI<KButton>(manage.gameObject, entry.gameObject, true);
                button.name = ButtonName;
                button.transform.SetSiblingIndex(manage.transform.GetSiblingIndex());
                var size = button.gameObject.AddOrGet<LayoutElement>();
                size.minWidth = size.preferredWidth = 92;
                size.minHeight = size.preferredHeight = 36;
                button.ClearOnClick();
                button.isInteractable = true;
                button.GetComponentInChildren<LocText>().SetText(T("Settings"));
                button.GetComponent<ToolTip>()?.SetSimpleTooltip("OniKit · " + T("Settings"));
                // Mod Manager 和原版的勾选索引相反，跟随这一行实际使用的状态。
                int checkedState = mods[index].IsEnabledForActiveDlc() ? toggle.CurrentState : 1 - toggle.CurrentState;
                button.onClick += () => Open(__instance, toggle, checkedState);
                return;
            }
        }

        private static void Open(ModsScreen screen, MultiToggle template, int checkedState)
        {
            var draft = Modules.Current.Edit();
            var dialog = (ConfirmDialogScreen)KScreenManager.Instance.StartScreen(
                ScreenPrefabs.Instance.ConfirmDialogScreen.gameObject, screen.gameObject);
            var note = Traverse.Create(dialog).Field<LocText>("popupMessage").Value;
            KInputTextField kg = null, units = null;
            dialog.deactivateOnConfirmAction = false;
            dialog.deactivateOnConfigurableAction = false;
            dialog.PopupConfirmDialog(T("ModulesHint"), () =>
            {
                if (!int.TryParse(kg.text, out int weight) || weight < 1 || weight > Modules.MaxKg ||
                    !int.TryParse(units.text, out int count) || count < 1 || count > Modules.MaxUnits)
                {
                    note.SetText(T("StockRange"));
                    return;
                }
                draft.StockKg = weight;
                draft.StockUnits = count;
                if (!draft.Save())
                {
                    note.SetText(T("SaveFailed"));
                    return;
                }
                // 建筑定义必须保留以加载已有存档。原版建造、搜索和复制按钮共用这一标志。
                foreach (var design in Design.All)
                {
                    var def = Assets.GetBuildingDef(design.Id);
                    if (def != null) def.ShowInBuildMenu = draft.Enabled(design.Group);
                }
                dialog.Deactivate();
            }, () => { }, T("ResetStock"), () =>
            {
                kg.text = Modules.DefaultKg.ToString();
                units.text = Modules.DefaultUnits.ToString();
                note.SetText(T("ModulesHint"));
            }, "OniKit · " + T("Settings"), T("Save"), T("Cancel"), null);

            var parent = (RectTransform)note.transform.parent;
            parent.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, 510);
            var modules = Section(note, "Modules", 90);
            var research = Section(note, "Research", 76);
            Label(note, research, T("Research"), 12, 0, 460, 30);
            var stock = Section(note, "Stock", 94);
            kg = StockEntry(note, stock, "StockKg", "kg", draft.StockKg, 0);
            units = StockEntry(note, stock, "StockUnits", T("Units"), draft.StockUnits, 46);
            var levels = new MultiToggle[3];
            System.Action refresh = () =>
            {
                research.gameObject.SetActive(draft.Resources);
                stock.gameObject.SetActive(draft.Resources);
                for (int i = 0; i < levels.Length; i++)
                    levels[i].ChangeState(draft.ResearchLevel == i ? checkedState : 1 - checkedState, true);
                note.SetText(T(ResearchGate.Level == draft.ResearchLevel ? "ModulesHint" : "RestartHint"));
            };
            foreach (Module module in Enum.GetValues(typeof(Module)))
            {
                int column = (int)module % 2;
                int row = (int)module / 2;
                var check = Option(template, note, modules, T(module.ToString()), column * 237, row * 46, 237);
                check.ChangeState(draft.Enabled(module) ? checkedState : 1 - checkedState, true);
                check.onClick = () =>
                {
                    draft.Toggle(module);
                    check.ChangeState(draft.Enabled(module) ? checkedState : 1 - checkedState);
                    refresh();
                };
            }
            for (int i = 0; i < levels.Length; i++)
            {
                int level = i;
                levels[i] = Option(template, note, research, T(ResearchGate.Label(i)), i * 158, 34, 158);
                levels[i].onClick = () => { draft.ResearchLevel = level; refresh(); };
            }
            refresh();
        }

        private static KInputTextField StockEntry(LocText note, RectTransform parent, string key, string suffix, int value, int y)
        {
            Label(note, parent, T(key), 12, y, 302, 40);
            Label(note, parent, suffix, 425, y, 62, 40);
            var template = Traverse.Create(ScreenPrefabs.Instance.FileNameDialog).Field<KInputTextField>("inputField").Value;
            var field = Util.KInstantiateUI<KInputTextField>(template.gameObject, parent.gameObject, true);
            field.name = key;
            field.contentType = TMP_InputField.ContentType.IntegerNumber;
            field.characterLimit = 6;
            field.text = value.ToString();
            field.textComponent.alignment = TextAlignmentOptions.MidlineRight;
            var rect = (RectTransform)field.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.up;
            rect.anchoredPosition = new Vector2(316, -y);
            rect.sizeDelta = new Vector2(100, 40);
            return field;
        }

        private static RectTransform Section(LocText note, string name, int height)
        {
            var obj = new GameObject(name, typeof(RectTransform), typeof(LayoutElement));
            obj.transform.SetParent(note.transform.parent, false);
            obj.transform.SetSiblingIndex(note.transform.GetSiblingIndex());
            var layout = obj.GetComponent<LayoutElement>();
            layout.preferredWidth = 486;
            layout.preferredHeight = height;
            return (RectTransform)obj.transform;
        }

        private static MultiToggle Option(MultiToggle template, LocText note, RectTransform section,
            string text, int x, int y, int width)
        {
            var check = Util.KInstantiateUI<MultiToggle>(template.gameObject, section.gameObject, true);
            var rect = (RectTransform)check.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.up;
            rect.anchoredPosition = new Vector2(x + 15, -y - 4);
            rect.sizeDelta = new Vector2(32, 32);
            check.GetComponent<ToolTip>()?.SetSimpleTooltip(text);
            // 文字放在同一复选框下，点击整行都能切换。
            Label(note, rect, text, 42, -4, width - 42, 40);
            return check;
        }

        private static void Label(LocText note, RectTransform parent, string text, int x, int y, int width, int height)
        {
            var label = Util.KInstantiateUI<LocText>(note.gameObject, parent.gameObject, true);
            label.key = "";
            label.margin = Vector4.zero;
            label.alignment = TextAlignmentOptions.MidlineLeft;
            label.raycastTarget = true;
            label.SetText(text);
            var rect = label.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.up;
            rect.anchoredPosition = new Vector2(x, -y);
            rect.sizeDelta = new Vector2(width, height);
        }
    }
}
