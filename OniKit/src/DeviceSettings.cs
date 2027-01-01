using System;
using KSerialization;
using UnityEngine;

namespace OniKit
{
    public sealed partial class KitDevice
    {
        [Serialize] internal bool UnsafeTemperature;
        [Serialize] internal int[] WallColors = new int[9];
        private Filterable filter;
        private KBatchedAnimController model;
        private string lastState;

        protected override void OnPrefabInit()
        {
            base.OnPrefabInit();
            // 新建筑可在 OnSpawn 前接收原版复制工具发送的设置。
            Subscribe((int)GameHashes.CopySettings, CopyFrom);
        }

        private void InitSettings()
        {
            if (Kind == Kind.Display) return;
            model = GetComponent<KBatchedAnimController>();
            if (Design.Inventory) InitInventory();
            else if (Design.Group == Module.Resources && Design.StartsRunning)
                Running = !Design.HasChoice || !string.IsNullOrEmpty(Product);
            if (Design.Source)
            {
                filter = GetComponent<Filterable>();
                filter.SelectedTag = string.IsNullOrEmpty(Product) ? GameTags.Void : new Tag(Product);
                filter.onFilterChanged += FilterChanged;
            }
            ClampTemperature();
            if (Design.Group == Module.Resources) ShowState(false);
        }

        protected override void OnCleanUp()
        {
            if (filter != null) filter.onFilterChanged -= FilterChanged;
            if (inventory != null) inventory.OnFilterChanged -= RefreshSupplies;
            base.OnCleanUp();
        }

        private void FilterChanged(Tag tag)
        {
            string next = tag == GameTags.Void || !tag.IsValid ? "" : tag.Name;
            if (Product == next) return;
            Product = next;
            ClampTemperature();
            // 选好介质即供给。建筑禁用和自动化信号仍由原版 Operational 控制。
            SetRunning(Design.StartsRunning && !string.IsNullOrEmpty(next));
            RefreshDetails();
        }

        internal void ChooseProduct(Tag tag)
        {
            if (Design.Source) filter.SelectedTag = tag;
            else FilterChanged(tag);
        }

        internal void CopyFrom(object data)
        {
            var other = (data as GameObject)?.GetComponent<KitDevice>();
            if (other == null || other.Kind != Kind || other == this || Kind == Kind.Display) return;
            initialized = true;
            Product = other.Product;
            Amount = other.Amount;
            Radius = other.Radius;
            ColorIndex = other.ColorIndex;
            Pattern = other.Pattern;
            WallColors = (int[])other.WallColors.Clone();
            NightPercent = other.NightPercent;
            Direction = other.Direction;
            UnsafeTemperature = other.UnsafeTemperature;
            Celsius = other.Celsius;
            ClampTemperature();
            if (filter != null) filter.SelectedTag = string.IsNullOrEmpty(Product) ? GameTags.Void : new Tag(Product);
            // 复制参数不能绕过销毁物资或发射辐射粒子的确认。
            SetRunning(Design.Group == Module.Resources ? Design.StartsRunning : other.Running);
            RefreshDetails();
        }

        private Element Material
        {
            get
            {
                if (string.IsNullOrEmpty(Product)) return null;
                ElementLoader.elementTagTable.TryGetValue(new Tag(Product), out var element);
                return element;
            }
        }

        // 向物态区间内取整到 0.1°C。固态超级冷却剂和气态钨分别超出常用温度的两端。
        internal static float Lower(float kelvin) =>
            (float)Math.Ceiling((Math.Max(Sim.MinTemperature, kelvin) - 273.15f) * 10) / 10f;
        internal static float Upper(float kelvin) =>
            (float)Math.Floor((Math.Min(Sim.MaxTemperature, kelvin) - 273.15f) * 10) / 10f;

        internal float MinCelsius => Lower(UnsafeTemperature ? Sim.MinTemperature : Material?.lowTemp ?? Sim.MinTemperature);
        internal float MaxCelsius
        {
            get
            {
                if (UnsafeTemperature) return Upper(Sim.MaxTemperature);
                var element = Material;
                if (element == null) return 3000;
                if (element.highTemp >= Sim.MaxTemperature && Lower(element.lowTemp) < 3000) return 3000;
                return Upper(element.highTemp);
            }
        }

        internal void ClampTemperature()
        {
            if (!Design.Source || UnsafeTemperature) return;
            var low = MinCelsius;
            var high = MaxCelsius;
            if (Celsius < low || Celsius > high) Celsius = Mathf.Clamp(22f, low, high);
        }

        private void ShowState(bool working)
        {
            if (model == null) return;
            string state = !Running || !Modules.Current.Resources || !operational.IsOperational ? "off" :
                working ? "working" : "on";
            if (state != lastState)
            {
                model.Play(state, KAnim.PlayMode.Loop);
                lastState = state;
            }
        }
    }
}
