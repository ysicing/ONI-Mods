using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static OniKit.I18n;

namespace OniKit
{
    // 在原生筛选器内复用游戏按钮和列表滚动区域。关闭面板时保留行，换目标后重新绑定。
    internal sealed class StockContents
    {
        // 游戏滚动条覆盖列表右边缘，给按钮留出拖动空间。
        private const int Scrollbar = 14;
        private readonly GameObject tabs;
        private readonly Transform parent;
        private readonly LocText template;
        private readonly KButton choose, contents;
        private readonly LocText total;
        private readonly List<Entry> entries = new List<Entry>();
        private readonly GameObject buttonPrefab;
        private Storage storage;
        internal bool Visible { get; private set; }

        internal StockContents(GameObject group, LocText label, System.Action update)
        {
            parent = group.transform;
            template = label;
            buttonPrefab = Traverse.Create(ScreenPrefabs.Instance.ConfirmDialogScreen)
                .Field<GameObject>("confirmButton").Value;
            tabs = Row("OniKitStockTabs", 39);
            choose = Button(tabs, "OniKitChooseTab", 0, .5f);
            contents = Button(tabs, "OniKitStockTab", .5f, 1);
            choose.onClick += () => { Visible = false; update(); };
            contents.onClick += () => { Visible = true; update(); };
            total = Label(Row("OniKitStockTotal", 31), 8, 8);
        }

        internal void Open(Storage target)
        {
            storage = target;
            tabs.transform.SetAsFirstSibling();
            tabs.SetActive(true);
            SetText(choose, T("SelectStock"));
            SetText(contents, T("InStock"));
            Refresh("");
        }

        internal void Close()
        {
            storage = null;
            Visible = false;
            tabs.SetActive(false);
            total.transform.parent.gameObject.SetActive(false);
            foreach (var entry in entries) entry.Root.SetActive(false);
        }

        internal void Refresh(string search)
        {
            choose.isInteractable = Visible;
            contents.isInteractable = !Visible;
            total.transform.parent.gameObject.SetActive(Visible);
            int index = 0;
            if (Visible)
            {
                total.transform.parent.SetSiblingIndex(1);
                total.SetText(storage.MassStored().ToString("N1") + " / " + storage.capacityKg.ToString("N0") + " kg");
                var groups = storage.items.Where(item => item != null).GroupBy(item => item.PrefabID());
                foreach (var group in groups.OrderBy(g => g.Key.ProperNameStripLink()))
                {
                    var tag = group.Key;
                    string name = tag.ProperNameStripLink();
                    if (!string.IsNullOrEmpty(search) && name.IndexOf(search, StringComparison.CurrentCultureIgnoreCase) < 0)
                        continue;
                    if (index == entries.Count) entries.Add(new Entry(this));
                    var entry = entries[index++];
                    entry.Root.transform.SetSiblingIndex(index + 1);
                    entry.Root.SetActive(true);
                    entry.Tag = tag;
                    var sprite = Def.GetUISprite(tag, "ui", false);
                    entry.Icon.sprite = sprite.first;
                    entry.Icon.color = sprite.second;
                    var primary = group.First().GetComponent<PrimaryElement>();
                    string amount = StockView.Amount(storage, tag);
                    entry.Caption.SetText(name + "\n<size=80%>" + amount + "  " +
                        GameUtil.GetFormattedTemperature(primary.Temperature) + "</size>");
                }
            }
            for (; index < entries.Count; index++) entries[index].Root.SetActive(false);
        }

        private sealed class Entry
        {
            internal readonly GameObject Root;
            internal readonly Image Icon;
            internal readonly LocText Caption;
            internal Tag Tag;

            internal Entry(StockContents owner)
            {
                Root = owner.Row("OniKitStockItem", 54);
                Icon = new GameObject("Icon", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
                Icon.transform.SetParent(Root.transform, false);
                Icon.preserveAspect = true;
                Icon.raycastTarget = false;
                var rect = Icon.rectTransform;
                rect.anchorMin = rect.anchorMax = new Vector2(0, .5f);
                rect.anchoredPosition = new Vector2(21, 0);
                rect.sizeDelta = new Vector2(29, 29);
                Caption = owner.Label(Root, 42, 75 + Scrollbar);
                var take = owner.Button(Root, "OniKitTake", 1, 1);
                ((RectTransform)take.transform).offsetMin = new Vector2(-72 - Scrollbar, 8);
                ((RectTransform)take.transform).offsetMax = new Vector2(-4 - Scrollbar, -8);
                SetText(take, T("TakeStock"));
                take.onClick += () =>
                {
                    if (owner.storage != null && owner.Visible) owner.storage.Drop(Tag);
                };
            }
        }

        private GameObject Row(string name, int height)
        {
            var row = new GameObject(name, typeof(RectTransform), typeof(LayoutElement));
            row.transform.SetParent(parent, false);
            // 原生筛选行的布局组按子项的首选宽度排版，纯锚点子控件不会贡献宽度。
            var rect = (RectTransform)row.transform;
            rect.sizeDelta = new Vector2(252, height);
            var layout = row.GetComponent<LayoutElement>();
            layout.minWidth = layout.preferredWidth = 252;
            layout.flexibleWidth = 1;
            layout.minHeight = layout.preferredHeight = height;
            return row;
        }

        private static void SetText(KButton button, string text)
        {
            var caption = button.GetComponentInChildren<LocText>(true);
            caption.key = "";
            caption.SetText(text);
            caption.enableAutoSizing = true;
            caption.fontSizeMin = 10;
            caption.fontSizeMax = 16;
        }

        private KButton Button(GameObject row, string name, float from, float to)
        {
            var button = Util.KInstantiateUI<KButton>(buttonPrefab, row, true);
            button.name = name;
            button.ClearOnClick();
            var rect = (RectTransform)button.transform;
            rect.anchorMin = new Vector2(from, 0);
            rect.anchorMax = new Vector2(to, 1);
            rect.offsetMin = new Vector2(2 - from * Scrollbar, 2);
            rect.offsetMax = new Vector2(-2 - to * Scrollbar, -2);
            return button;
        }

        private LocText Label(GameObject row, float left, float right)
        {
            var label = Util.KInstantiateUI<LocText>(template.gameObject, row, true);
            label.key = "";
            label.raycastTarget = false;
            label.margin = Vector4.zero;
            label.alignment = TextAlignmentOptions.MidlineLeft;
            label.enableAutoSizing = true;
            label.fontSizeMin = 11;
            label.fontSizeMax = 16;
            var rect = label.rectTransform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(left, 0);
            rect.offsetMax = new Vector2(-right, 0);
            return label;
        }
    }
}
