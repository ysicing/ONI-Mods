using System.Linq;
using HarmonyLib;
using KSerialization;
using PeterHan.PLib.PatchManager;
using UnityEngine;
using UnityEngine.UI;
using State = Door.ControlState;
using Signals = STRINGS.UI.LOGIC_PORTS;
using Mode = STRINGS.BUILDING.STATUSITEMS.CURRENTDOORCONTROLSTATE;

namespace OniKit
{
    [SerializationConfig(MemberSerialization.OptIn)]
    [HarmonyPatch(typeof(Assets), nameof(Assets.AddBuildingDef))]
    internal sealed class DoorSignals : KMonoBehaviour
    {
        [Serialize] internal State Green = State.Opened;
        [Serialize] internal State Red = State.Locked;
        [MyCmpReq] private LogicPorts ports;

        internal bool Connected => Modules.Current.Resources && ports.IsPortConnected(Door.OPEN_CLOSE_PORT_ID);

        private static void Postfix(BuildingDef def)
        {
            // 遗迹内门由剧情控制，原版也会隐藏它的手动按钮。
            if (def.PrefabID == POIDoorInternalConfig.ID || def.BuildingComplete == null ||
                !def.BuildingComplete.TryGetComponent<Door>(out var door) || !door.allowAutoControl ||
                def.LogicInputPorts?.Any(p => p.id == Door.OPEN_CLOSE_PORT_ID) != true) return;

            // 注册建筑时所有模组都已加载，才能识别排在 OniKit 后面的工坊版。
            if (Global.Instance.modManager.mods.Any(m =>
                m.staticID == "Sanchozz.ONIMods.SmartLogicDoors" && m.IsActive())) return;
            def.BuildingComplete.AddOrGet<DoorSignals>();
        }

        protected override void OnSpawn()
        {
            base.OnSpawn();
            if (Modules.Current.Resources && (Green != State.Opened || Red != State.Locked)) UpdatePort();
        }

        private static string NameOf(State state)
        {
            switch (state)
            {
                case State.Opened: return Mode.OPENED;
                case State.Locked: return Mode.LOCKED;
                default: return Mode.AUTO;
            }
        }

        private void UpdatePort()
        {
            // 端口说明会出现在自动化概览和建筑详情中，不能改动其他门共用的预制体数据。
            var inputs = (LogicPorts.Port[])ports.inputPortInfo.Clone();
            for (int i = 0; i < inputs.Length; i++)
            {
                if (inputs[i].id != Door.OPEN_CLOSE_PORT_ID) continue;
                inputs[i].activeDescription = "<b><style=\"logic_on\">" + Signals.GATE_SINGLE_INPUT_ONE_ACTIVE +
                    "</style></b> · " + NameOf(Green);
                inputs[i].inactiveDescription = "<b><style=\"logic_off\">" + Signals.GATE_SINGLE_INPUT_ONE_INACTIVE +
                    "</style></b> · " + NameOf(Red);
            }
            ports.inputPortInfo = inputs;
        }

        [PLibPatch(RunAt.AfterDbInit, typeof(Door), nameof(Door.OnLogicValueChanged), PatchType = HarmonyPatchType.Postfix)]
        private static void ApplySignal(Door __instance, object data, ref State ___requestedState)
        {
            if (data is LogicValueChanged signal && signal.portID == Door.OPEN_CLOSE_PORT_ID &&
                __instance.TryGetComponent<DoorSignals>(out var settings) && settings.Connected)
            {
                // 原版已取消手动任务，并会在下一模拟步执行门控、寻路和动画更新。
                ___requestedState = LogicCircuitNetwork.IsBitActive(0, signal.newValue) ? settings.Green : settings.Red;
            }
        }

        internal void Choose(bool green, State state)
        {
            if (!Connected) return;
            if (green) Green = state;
            else Red = state;
            UpdatePort();
            int value = ports.GetInputValue(Door.OPEN_CLOSE_PORT_ID);
            if (green == LogicCircuitNetwork.IsBitActive(0, value)) Reapply(value);
        }

        private void Reapply(int value)
        {
            GetComponent<Door>().OnLogicValueChanged(new LogicValueChanged
                { portID = Door.OPEN_CLOSE_PORT_ID, newValue = value });
        }

        [PLibPatch(RunAt.AfterDbInit, typeof(Door), "OnCopySettings", PatchType = HarmonyPatchType.Prefix)]
        private static bool Copy(Door __instance, object data)
        {
            if (!Modules.Current.Resources || !__instance.TryGetComponent<DoorSignals>(out var target) ||
                !(data is GameObject source)) return true;

            // 手动气闸也属于门的复制组，但没有信号规则，保留目标门原有的两档设置。
            if (source.TryGetComponent<DoorSignals>(out var other))
            {
                target.Green = other.Green;
                target.Red = other.Red;
                target.UpdatePort();
            }
            if (!target.Connected) return true;
            // 接线门只复制规则，不能将来源门的瞬时状态变成目的门的手动开关任务。
            target.Reapply(target.ports.GetInputValue(Door.OPEN_CLOSE_PORT_ID));
            return false;
        }
    }

    [HarmonyPatch(typeof(DoorToggleSideScreen), nameof(DoorToggleSideScreen.SetTarget))]
    internal sealed class DoorSignalRows : MonoBehaviour
    {
        private static readonly State[] States = { State.Opened, State.Auto, State.Locked };
        private DoorSignals target;
        private KToggle[] green, red;
        private State shownGreen, shownRed;

        private static void Postfix(DoorToggleSideScreen __instance, GameObject target,
            KToggle ___openButton, KToggle ___autoButton, KToggle ___closeButton, LocText ___description)
        {
            if (!Modules.Current.Resources) return;
            var door = target.GetComponent<DoorSignals>();
            var view = __instance.GetComponent<DoorSignalRows>();
            if (door == null && view == null) return;
            if (view == null)
            {
                view = __instance.gameObject.AddComponent<DoorSignalRows>();
                var templates = new[] { ___openButton, ___autoButton, ___closeButton };
                view.green = view.Row(templates, ___description, true);
                view.red = view.Row(templates, ___description, false);
            }
            view.target = door;
            view.Refresh();
        }

        private KToggle[] Row(KToggle[] templates, LocText description, bool isGreen)
        {
            // 只复用原版三枚按钮，避免误复制其他模组插入的控件。
            var row = new GameObject(isGreen ? "OniKitDoorGreen" : "OniKitDoorRed",
                typeof(RectTransform), typeof(HorizontalLayoutGroup));
            row.transform.SetParent(templates[0].transform.parent.parent, false);
            var layout = row.GetComponent<HorizontalLayoutGroup>();
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.spacing = 4f;
            layout.padding = new RectOffset(0, 0, 4, 0);
            var label = Util.KInstantiateUI<LocText>(description.gameObject, row, true);
            label.SetText(isGreen ? "<color=#167343>" + Signals.GATE_SINGLE_INPUT_ONE_ACTIVE + "</color>" :
                "<color=#B22D44>" + Signals.GATE_SINGLE_INPUT_ONE_INACTIVE + "</color>");
            label.alignment = TMPro.TextAlignmentOptions.MidlineLeft;
            label.textWrappingMode = TMPro.TextWrappingModes.NoWrap;
            label.enableAutoSizing = true;
            label.fontSizeMin = 10f;
            label.fontSizeMax = 14f;
            var size = label.gameObject.AddOrGet<LayoutElement>();
            size.minWidth = size.preferredWidth = 72;
            size.flexibleWidth = 0;
            var buttons = new KToggle[States.Length];
            for (int i = 0; i < buttons.Length; i++)
            {
                var button = Util.KInstantiateUI<KToggle>(templates[i].gameObject, row, true);
                buttons[i] = button;
                var state = States[i];
                button.GetComponent<LayoutElement>().flexibleWidth = 1;
                var text = button.GetComponentInChildren<LocText>(true);
                text.textWrappingMode = TMPro.TextWrappingModes.NoWrap;
                text.enableAutoSizing = true;
                text.fontSizeMin = 9f;
                text.fontSizeMax = 14f;
                button.ClearOnClick();
                button.GetComponent<ImageToggleStateThrobber>().enabled = false;
                button.onClick += () =>
                {
                    target.Choose(isGreen, state);
                    Refresh();
                };
            }
            return buttons;
        }

        // 只检查当前可见的门设置面板。接线、断线和复制设置都可能发生在不切换选中目标时。
        private void LateUpdate()
        {
            bool visible = target != null && target.Connected;
            if (visible != green[0].transform.parent.gameObject.activeSelf ||
                (visible && (shownGreen != target.Green || shownRed != target.Red))) Refresh();
        }

        private void Refresh()
        {
            bool visible = target != null && target.Connected;
            green[0].transform.parent.gameObject.SetActive(visible);
            red[0].transform.parent.gameObject.SetActive(visible);
            if (!visible) return;
            shownGreen = target.Green;
            shownRed = target.Red;
            for (int i = 0; i < States.Length; i++)
            {
                green[i].isOn = States[i] == shownGreen;
                red[i].isOn = States[i] == shownRed;
            }
        }
    }
}
