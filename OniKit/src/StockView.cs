using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using static OniKit.I18n;

namespace OniKit
{
    // 原生页面和行对象会在建筑之间复用。隐藏或换目标时解绑，避免影响普通储物箱。
    internal sealed class StockView : MonoBehaviour
    {
        private TreeFilterableSideScreen screen;
        private TreeFilterable filter;
        private Storage storage;
        private Dictionary<Tag, TreeFilterableSideScreenRow> rows;
        private GameObject selectionRow;
        private MultiToggle toggle;
        private LocText title;
        private bool onlySelected, dirty;
        private StockContents contents;
        private GameObject options;
        private int subscription;
        private readonly Dictionary<TreeFilterableSideScreenRow, TreeFilterableSideScreenElement[]> entries =
            new Dictionary<TreeFilterableSideScreenRow, TreeFilterableSideScreenElement[]>();

        internal void Bind(TreeFilterableSideScreen parent, GameObject source, TreeFilterable target, Storage store,
            Dictionary<Tag, TreeFilterableSideScreenRow> groups, GameObject group, GameObject config)
        {
            // 同一建筑发现新资源时只补充新行，保留当前页、筛选状态和已有订阅。
            bool sameTarget = filter == target && storage == store;
            if (!sameTarget) Clear();
            rows = groups;
            foreach (var row in rows.Values)
                if (!entries.ContainsKey(row))
                    entries[row] = row.GetComponentsInChildren<TreeFilterableSideScreenElement>(true);
            dirty = true;
            if (sameTarget) return;

            screen = parent;
            filter = target;
            storage = store;
            options = config;
            if (selectionRow == null)
            {
                selectionRow = Util.KInstantiateUI(source, source.transform.parent.gameObject, true);
                selectionRow.name = "OniKitSelectedOnly";
                selectionRow.transform.SetSiblingIndex(source.transform.GetSiblingIndex());
                title = selectionRow.GetComponentInChildren<LocText>(true);
                title.key = "";
                contents = new StockContents(group, title, ApplySearch);
                toggle = selectionRow.GetComponentInChildren<MultiToggle>(true);
                toggle.onClick = () =>
                {
                    onlySelected = !onlySelected;
                    toggle.ChangeState(onlySelected ? 1 : 0);
                    ApplySearch();
                };
            }
            foreach (var tip in selectionRow.GetComponentsInChildren<ToolTip>(true))
                tip.SetSimpleTooltip(T("SelectedOnly"));
            selectionRow.SetActive(true);
            contents.Open(storage);
            onlySelected = false;
            toggle.ChangeState(0, true);
            filter.OnFilterChanged += SelectionChanged;
            subscription = storage.Subscribe((int)GameHashes.OnStorageChange, ContentsChanged);
        }

        private void OnDisable() => Clear();

        internal void Clear()
        {
            if (filter != null) filter.OnFilterChanged -= SelectionChanged;
            if (storage != null) storage.Unsubscribe(ref subscription);
            if (selectionRow != null) selectionRow.SetActive(false);
            contents?.Close();
            if (options != null) options.SetActive(true);
            options = null;
            filter = null;
            storage = null;
            rows = null;
            entries.Clear();
        }

        private void SelectionChanged(HashSet<Tag> selected) => dirty = true;
        private void ContentsChanged(object data) => dirty = true;

        internal static string Amount(Storage store, Tag tag)
        {
            bool units = KitDevice.CountByUnit(store.GetComponent<KitDevice>().Kind, tag);
            float amount = units ? store.GetUnitsAvailable(tag) : store.GetMassAvailable(tag);
            return amount <= 0 ? "—" : amount.ToString("0.##") + " " + (units ? T("Units") : "kg");
        }

        private void LateUpdate()
        {
            if (filter == null || !dirty) return;
            dirty = false;
            title.SetText(T("SelectedOnly") + "  (" + filter.AcceptedTags.Count + ")");
            foreach (var group in entries.Values)
            {
                foreach (var choice in group)
                {
                    var tag = choice.GetElementTag();
                    string stock = Amount(storage, tag);
                    choice.GetComponentInChildren<LocText>(true).SetText(tag.ProperNameStripLink() + "   " + stock);
                }
            }
            if (onlySelected || contents.Visible) ApplySearch();
        }

        internal void ApplySearch()
        {
            if (filter == null) return;
            bool browsing = contents.Visible;
            options.SetActive(!browsing && string.IsNullOrEmpty(screen.CurrentSearchValue));
            contents.Refresh(screen.CurrentSearchValue);
            foreach (var pair in rows)
            {
                var row = pair.Value;
                if (browsing)
                {
                    row.gameObject.SetActive(false);
                    continue;
                }
                row.FilterAgainstSearch(pair.Key, screen.CurrentSearchValue);
                if (!onlySelected) continue;
                bool visible = false;
                foreach (var choice in entries[row])
                {
                    bool match = choice.gameObject.activeSelf && filter.ContainsTag(choice.GetElementTag());
                    choice.gameObject.SetActive(match);
                    visible |= match;
                }
                row.gameObject.SetActive(visible);
                if (visible && !row.ArrowExpanded) row.SetArrowToggleState(true);
            }
        }

        [HarmonyPatch(typeof(TreeFilterableSideScreen), "UpdateSearchFilter")]
        private static class Search
        {
            private static void Postfix(TreeFilterableSideScreen __instance)
            {
                var view = __instance.GetComponent<StockView>();
                if (view != null && view.filter != null && (view.onlySelected || view.contents.Visible)) view.ApplySearch();
            }
        }
    }
}
