using PeterHan.PLib.Options;
using PeterHan.PLib.UI;
using UnityEngine;
using static OniKit.I18n;

namespace OniKit
{
    // 将资源子项放在同一个 PLib 选项下，随模块开关收起。编辑期间只改控件内的草稿。
    internal sealed class ResourceOptions : CheckboxOptionsEntry
    {
        private readonly SelectOneOptionsEntry research = new SelectOneOptionsEntry(
            nameof(Modules.ResearchLevel), new OptionAttribute(T("Research"), T("RestartHint")), typeof(UnlockMode));
        private readonly CheckboxOptionsEntry ice = new CheckboxOptionsEntry(
            nameof(Modules.ShowAllIceRecipes), new OptionAttribute(T("ShowAllIceRecipes")));
        private readonly IntOptionsEntry weight = StockEntry(nameof(Modules.StockKg), "kg", Modules.MaxKg);
        private readonly IntOptionsEntry units = StockEntry(nameof(Modules.StockUnits), T("Units"), Modules.MaxUnits);
        private readonly ButtonOptionsEntry reset = new ButtonOptionsEntry("ResetStock", new OptionAttribute(T("ResetStock")));
        private System.Action<bool> showSection;

        private static IntOptionsEntry StockEntry(string field, string unit, int maximum)
        {
            // 默认的 G3 格式会把重量上限显示为 1E+05。
            var label = new OptionAttribute(T(field) + " (" + unit + ")", T("StockRange")) { Format = "0" };
            return new IntOptionsEntry(field, label, new LimitAttribute(1, maximum));
        }

        public ResourceOptions(string field) : base(field, new OptionAttribute(T("Resources"), T("ModulesHint")))
        {
            OnRealize += button => button.GetComponentInChildren<MultiToggle>().onClick += Refresh;
            reset.Value = new System.Action<object>(_ =>
            {
                weight.Value = Modules.DefaultKg;
                units.Value = Modules.DefaultUnits;
            });
        }

        public override void CreateUIEntry(PGridPanel parent, ref int row)
        {
            base.CreateUIEntry(parent, ref row);
            var options = new PGridPanel("ResourceOptions") { FlexSize = Vector2.right };
            options.AddColumn(new GridColumnSpec(0, 1)).AddColumn(new GridColumnSpec(0, 0));
            options.AddOnRealize(panel => showSection = panel.SetActive);
            int index = 0;
            foreach (var entry in new OptionsEntry[] { research, ice, weight, units, reset })
            {
                options.AddRow(new GridRowSpec(0, 0));
                entry.CreateUIEntry(options, ref index);
                index++;
            }
            parent.AddRow(new GridRowSpec(0, 0));
            row++;
            parent.AddChild(options, new GridComponentSpec(row, 0) { ColumnSpan = 2 });
        }

        private void Refresh() => showSection?.Invoke((bool)Value);

        public override void ReadFrom(object settings)
        {
            base.ReadFrom(settings);
            // 全局重置时先展开控件，PLib 才能找到输入框并刷新显示值。
            if ((bool)Value) Refresh();
            research.ReadFrom(settings);
            ice.ReadFrom(settings);
            weight.ReadFrom(settings);
            units.ReadFrom(settings);
            if (!(bool)Value) Refresh();
        }

        public override bool WriteTo(object settings)
        {
            bool changed = base.WriteTo(settings);
            changed |= research.WriteTo(settings);
            changed |= ice.WriteTo(settings);
            changed |= weight.WriteTo(settings);
            changed |= units.WriteTo(settings);
            // PLib 的全局重置会创建新草稿，不能仅比较下拉框与草稿中的默认值。
            RestartRequired = ((Modules)settings).ResearchLevel != Modules.Current.ResearchLevel;
            return changed || RestartRequired;
        }
    }
}
