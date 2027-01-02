using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using static OniKit.I18n;

namespace OniKit
{
    internal sealed partial class Panel
    {
        private enum Purpose { Filter, Material, Layer, Product }
        private Purpose purpose;
        private int targetLayer, listPage;
        private string query;
        private HashSet<SimHashes> pendingFilter;
        private readonly List<KeyValuePair<Tag, string>> options = new List<KeyValuePair<Tag, string>>();

        private static string Name(SimHashes hash) => ElementLoader.FindElementByHash(hash).tag.ProperNameStripLink();

        // 大型内容模组会增加数十种元素，常见材料放在第一页，其余按游戏显示名排序。
        private static readonly SimHashes[] Common =
        {
            SimHashes.Oxygen, SimHashes.ContaminatedOxygen, SimHashes.CarbonDioxide, SimHashes.ChlorineGas,
            SimHashes.Hydrogen, SimHashes.Methane, SimHashes.Steam, SimHashes.Water, SimHashes.DirtyWater,
            SimHashes.SaltWater, SimHashes.CrudeOil, SimHashes.Naphtha, SimHashes.Petroleum,
            SimHashes.Steel, SimHashes.Polypropylene, SimHashes.Copper, SimHashes.Iron,
            SimHashes.Dirt, SimHashes.Algae, SimHashes.SandStone, SimHashes.Granite, SimHashes.Sand
        };

        private static int Rank(Tag tag)
        {
            if (!ElementLoader.elementTagTable.TryGetValue(tag, out var element)) return int.MaxValue;
            int rank = Array.IndexOf(Common, element.id);
            return rank >= 0 ? rank : int.MaxValue;
        }

        private bool Accept(Element e)
        {
            if (e == null || e.IsVacuum || e.id == SimHashes.Void || e.id == SimHashes.Unobtanium ||
                e.id == SimHashes.Creature || e.substance == null || (!e.IsGas && !e.IsLiquid && !e.IsSolid)) return false;
            switch (purpose)
            {
                case Purpose.Layer: return e.IsLiquid;
                case Purpose.Material: return selection.Tool == Tool.Habitat ? e.IsGas : e.IsSolid && e.hardness < 255;
                case Purpose.Product:
                    if (device.Kind == Kind.LiquidSource) return e.IsLiquid;
                    if (device.Kind == Kind.GasSource) return e.IsGas;
                    return e.IsSolid && e.hardness < 255 && Assets.TryGetPrefab(e.tag)?.GetComponent<Pickupable>() != null;
                default:
                    switch (selection.Tool)
                    {
                        case Tool.Gas: return e.IsGas;
                        case Tool.Sphere:
                        case Tool.Liquid: return e.IsLiquid;
                        case Tool.Mine: return e.IsSolid;
                        case Tool.Vacuum:
                        case Tool.Release: return !e.IsSolid;
                        default: return true;
                    }
            }
        }

        internal void OpenProduct(KitDevice target)
        {
            OpenDevice(target);
            Pick(Purpose.Product);
            parent = Page.Closed;
        }

        private void Pick(Purpose reason)
        {
            purpose = reason;
            parent = page;
            listPage = 0;
            query = "";
            if (reason == Purpose.Filter) pendingFilter = new HashSet<SimHashes>(selection.Filter);
            options.Clear();
            foreach (var element in ElementLoader.elements)
                if (Accept(element)) options.Add(new KeyValuePair<Tag, string>(element.tag, Name(element.id)));
            options.Sort((a, b) =>
            {
                int order = Rank(a.Key).CompareTo(Rank(b.Key));
                return order != 0 ? order : string.Compare(a.Value, b.Value, StringComparison.CurrentCultureIgnoreCase);
            });
            SetPage(Page.Pick);
        }

        private void Picker()
        {
            GUI.Label(new Rect(20, 62, 103, 36), T("Search"), label);
            string input = GUI.TextField(new Rect(125, 62, 486, 37), query, 50);
            if (input != query) { query = input; listPage = 0; }
            const int perPage = 15;
            var matches = options.Where(pair => pair.Value.IndexOf(query, StringComparison.CurrentCultureIgnoreCase) >= 0).ToList();
            for (int i = 0; i < perPage && i + listPage * perPage < matches.Count; i++)
            {
                var pair = matches[i + listPage * perPage];
                bool selected = purpose == Purpose.Filter && pendingFilter.Contains(ElementLoader.elementTagTable[pair.Key].id);
                if (!Press(Box(i % 3, 3, 110 + i / 3 * 46, 41), pair.Value, selected)) continue;
                if (purpose == Purpose.Product)
                {
                    device.ChooseProduct(pair.Key);
                }
                else
                {
                    var id = ElementLoader.elementTagTable[pair.Key].id;
                    if (purpose == Purpose.Filter)
                    {
                        if (!pendingFilter.Add(id)) pendingFilter.Remove(id);
                        return;
                    }
                    if (purpose == Purpose.Material) selection.Material = id;
                    else if (selection.Matrix) selection.Pattern[targetLayer] = id;
                    else selection.Layers[targetLayer] = id;
                }
                SetPage(parent);
                return;
            }
            int pages = (matches.Count + perPage - 1) / perPage;
            if (pages == 0) GUI.Label(new Rect(20, 198, Width - 40, 44), T("NoMatches"), button);
            if (pages > 1)
            {
                if (Press(new Rect(20, 346, 90, 38), "‹")) listPage = (listPage + pages - 1) % pages;
                GUI.Label(new Rect(112, 346, 408, 38), (listPage + 1) + " / " + pages, button);
                if (Press(new Rect(522, 346, 90, 38), "›")) listPage = (listPage + 1) % pages;
            }
            if (purpose == Purpose.Layer && selection.Matrix && Press(Box(2, 3, 400), T("LeaveEmpty")))
            {
                selection.Pattern[targetLayer] = SimHashes.Vacuum;
                Back();
                return;
            }
            if (purpose != Purpose.Filter) return;
            if (Press(new Rect(201, 400, 168, 42), T("All"))) pendingFilter.Clear();
            string count = pendingFilter.Count == 0 ? T("All") : pendingFilter.Count.ToString();
            if (Press(new Rect(383, 400, 229, 42), T("Apply") + "  " + count, false, true))
            {
                selection.Filter.Clear();
                selection.Filter.UnionWith(pendingFilter);
                Back();
            }
        }
    }
}
