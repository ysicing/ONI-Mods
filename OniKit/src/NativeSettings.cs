using System;
using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using static OniKit.I18n;

namespace OniKit
{
    // 使用游戏的详情面板和数值输入框。只扩展自己建筑的目标判断，不调整原版面板顺序。
    [HarmonyPatch(typeof(FilterSideScreen), nameof(FilterSideScreen.IsValidForTarget))]
    internal static class NativeSettings
    {
        private static void Postfix(FilterSideScreen __instance, GameObject target, ref bool __result)
        {
            if (!__result && !__instance.isLogicFilter && Modules.Current.Resources &&
                target.GetComponent<KitDevice>()?.Design.Source == true)
                __result = true;
        }

        internal static string Key(string key) => "STRINGS.UI.ONIKIT." + key.ToUpperInvariant();

        internal static void Localize()
        {
            foreach (string key in new[] { "Adjust", "Temp", "Watts", "Flow", "Payload", "Lux", "Radius", "NightLevel",
                "Capture", "Work", "Capsules", "Art", "ModulesHint", "NoResearch", "Basic", "Advanced",
                "PairNumber", "SetPoint", "NoCrowding", "NoCrowdingHint" })
                Strings.Add(Key(key), T(key));
            foreach (var tool in CapsuleArt.Tools)
                Strings.Add(Key("Pod" + tool), T("Pod" + tool));
        }
    }

    // 气液源只有一个出口。原版过滤器与它们复用面板，切换目标时只恢复我们隐藏过的行。
    [HarmonyPatch(typeof(FilterSideScreen), nameof(FilterSideScreen.SetTarget))]
    internal sealed class SourceFilterRows : MonoBehaviour
    {
        private readonly List<GameObject> hidden = new List<GameObject>(4);

        private static void Postfix(FilterSideScreen __instance, GameObject target)
        {
            if (__instance.isLogicFilter) return;
            var rows = __instance.GetComponent<SourceFilterRows>();
            // 首次打开详情时游戏会临时禁用面板。只在真正切换目标时恢复过滤器标题。
            if (target == null || target.GetComponent<KitDevice>()?.Design.Source != true)
            {
                if (rows != null) rows.Restore();
                return;
            }
            if (rows == null) rows = __instance.gameObject.AddComponent<SourceFilterRows>();
            rows.Hide(__instance.outputElementHeaderLabel);
            rows.Hide(__instance.everythingElseHeaderLabel);
            rows.Hide(__instance.selectElementHeaderLabel);
            rows.Hide(__instance.currentSelectionLabel);
        }

        private void Hide(LocText label)
        {
            if (label == null) return;
            var row = label.transform.parent;
            if (row == null || row.parent != transform || !row.gameObject.activeSelf) return;
            hidden.Add(row.gameObject);
            row.gameObject.SetActive(false);
        }

        private void Restore()
        {
            foreach (var row in hidden)
                if (row != null) row.SetActive(true);
            hidden.Clear();
        }
    }

    [HarmonyPatch(typeof(HighEnergyParticleDirectionSideScreen), nameof(HighEnergyParticleDirectionSideScreen.IsValidForTarget))]
    internal static class DirectionPanel
    {
        private static void Postfix(GameObject target, ref bool __result)
        {
            if (!__result && Modules.Current.Resources && target.GetComponent<KitDirection>() != null) __result = true;
        }
    }

    public sealed class KitDirection : KMonoBehaviour, IHighEnergyParticleDirection
    {
        public EightDirection Direction
        {
            get => GetComponent<KitDevice>().Direction;
            set => GetComponent<KitDevice>().Direction = value;
        }
    }

    // 游戏能在同一个面板组合多个按钮。物品列表保留搜索，绘图时才打开调色板。
    public sealed class KitChoice : KMonoBehaviour, ISidescreenButtonControl
    {
        private KitDevice Device => GetComponent<KitDevice>();
        public string SidescreenTitle => "OniKit";
        public string SidescreenButtonText => Device.Design.HasChoice ? Device.ProductName : T("Customize");
        public string SidescreenButtonTooltip => T(Device.Design.HasChoice ? "ChooseItem" : "Customize");
        public bool SidescreenEnabled() => Modules.Current.Enabled(Device.Design.Group);
        public bool SidescreenButtonInteractable() => SidescreenEnabled();
        public void SetButtonTextOverride(ButtonMenuTextOverride textOverride) { }
        public int HorizontalGroupID() => -1;
        public int ButtonSideScreenSortOrder() => -10;

        public void OnSidescreenButtonPressed()
        {
            if (Device.Design.HasChoice) Panel.Instance.OpenProduct(Device);
            else Panel.Instance.OpenDevice(Device);
        }
    }

    public sealed partial class KitDevice : ISidescreenButtonControl, IMultiSliderControl
    {
        internal const float ConfirmationSeconds = 5f;
        private float confirmUntil;
        private ISliderControl[] controls;
        internal string ProductName => string.IsNullOrEmpty(Product) ? T(Design.Source ? "Pick" : "ChooseItem") : new Tag(Product).ProperNameStripLink();

        public string SidescreenTitle => "OniKit";
        public string SidescreenButtonText => T(Running ? "Stop" : Confirming ? "Confirm" : "Start") +
            (Design.Source && !string.IsNullOrEmpty(Product) ? "  ·  " + ProductName : "");
        public string SidescreenButtonTooltip => T(Design.Bottles ? "BottleHint" : Design.Sink ? "WarnSink" :
            Kind == Kind.Radbolt ? "BoltHint" : Running ? "Stop" : "Start");
        public bool SidescreenEnabled() => Design.HasControls && (Design.Hazard || Design.Group == Module.Art) && Modules.Current.Enabled(Design.Group);
        public bool SidescreenButtonInteractable() => SidescreenEnabled() &&
            (Running || !Design.HasChoice || !string.IsNullOrEmpty(Product));
        public void SetButtonTextOverride(ButtonMenuTextOverride textOverride) { }
        public int HorizontalGroupID() => -1;
        public int ButtonSideScreenSortOrder() => -10;

        private bool Confirming => confirmUntil > Time.realtimeSinceStartup;

        public void OnSidescreenButtonPressed()
        {
            if (!SidescreenButtonInteractable()) return;
            if (!Running && Design.Hazard && !Confirming)
            {
                confirmUntil = Time.realtimeSinceStartup + ConfirmationSeconds;
                StartCoroutine(ExpireConfirmation());
            }
            else SetRunning(!Running);
            RefreshDetails();
        }

        private IEnumerator ExpireConfirmation()
        {
            yield return new WaitForSecondsRealtime(ConfirmationSeconds);
            if (confirmUntil == 0 || Confirming) yield break;
            confirmUntil = 0;
            RefreshDetails();
        }

        internal void SetRunning(bool on)
        {
            confirmUntil = 0;
            Running = on && (!Design.HasChoice || !string.IsNullOrEmpty(Product));
            RefreshArt();
            if (Design.Group == Module.Resources) ShowState(false);
        }

        internal void RefreshDetails()
        {
            if (DetailsScreen.Instance != null && DetailsScreen.Instance.target == gameObject)
                DetailsScreen.Instance.Refresh(gameObject);
        }

        public string SidescreenTitleKey => NativeSettings.Key("Adjust");
        public ISliderControl[] sliderControls => controls ?? (controls = CreateSliders());
        bool IMultiSliderControl.SidescreenEnabled() => Modules.Current.Enabled(Design.Group) && sliderControls.Length > 0;

        private ISliderControl[] CreateSliders()
        {
            var list = new List<ISliderControl>();
            if (Design.Light)
            {
                list.Add(new Setting(this, "Lux", "lx", 0, 100000));
                list.Add(new Setting(this, "Radius", T("Cells"), 1, 16));
                list.Add(new Setting(this, "NightLevel", "%", 0, 100));
            }
            else if (Kind == Kind.Power) list.Add(new Setting(this, "Watts", "W", 100, 40000));
            else if (Kind == Kind.Radbolt) list.Add(new Setting(this, "Payload", "", 1, 500));
            else if (Design.Source || Kind == Kind.Rail)
                list.Add(new Setting(this, "Flow", "kg/s", .01f, MaxFlow, 2));
            if (Design.Source)
                list.Add(new Setting(this, "Temp", "", 0, 0, 1));
            return list.ToArray();
        }

        internal float MaxFlow => Kind == Kind.GasSource ? 1f : Kind == Kind.LiquidSource ? 10f : 20f;

        private sealed class Setting : ISliderControl
        {
            private readonly KitDevice device;
            private readonly string key;
            private readonly float min, max;
            private readonly int decimals;
            public string SliderUnits => key == "Temp" ? GameUtil.GetTemperatureUnitSuffix() : units;
            private readonly string units;
            public string SliderTitleKey => NativeSettings.Key(key);

            internal Setting(KitDevice device, string key, string units, float min, float max, int decimals = 0)
            {
                this.device = device;
                this.key = key;
                this.units = units;
                this.min = min;
                this.max = max;
                this.decimals = decimals;
            }

            public int SliderDecimalPlaces(int index) => decimals;
            public float GetSliderMin(int index) => key == "Temp" ? Convert(device.MinCelsius) : min;
            public float GetSliderMax(int index) => key == "Temp" ? Convert(device.MaxCelsius) : max;
            public string GetSliderTooltip(int index) => T(key);
            public string GetSliderTooltipKey(int index) => SliderTitleKey;
            private static float Convert(float celsius) => GameUtil.GetConvertedTemperature(celsius + 273.15f, false);

            public float GetSliderValue(int index)
            {
                switch (key)
                {
                    case "Temp": return Convert(device.Celsius);
                    case "Radius": return device.Radius;
                    case "NightLevel": return device.NightPercent;
                    default: return device.Amount;
                }
            }

            public void SetSliderValue(float value, int index)
            {
                if (float.IsNaN(value) || float.IsInfinity(value)) return;
                value = Mathf.Clamp((float)Math.Round(value, decimals), GetSliderMin(index), GetSliderMax(index));
                switch (key)
                {
                    case "Temp":
                        device.Celsius = Mathf.Clamp(GameUtil.GetTemperatureConvertedToKelvin(value) - 273.15f,
                            device.MinCelsius, device.MaxCelsius);
                        break;
                    case "Radius": device.Radius = Mathf.RoundToInt(value); break;
                    case "NightLevel": device.NightPercent = Mathf.RoundToInt(value); break;
                    default: device.Amount = value; break;
                }
                device.RefreshArt();
            }
        }
    }
}
