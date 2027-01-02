using HarmonyLib;
using KSerialization;
using UnityEngine;
using static OniKit.I18n;

namespace OniKit
{
    [SerializationConfig(MemberSerialization.OptIn)]
    internal sealed class BottlerEject : KMonoBehaviour, ISim1000ms
    {
        [Serialize] private bool autoEject;
        private Bottler bottler;

        [HarmonyPatch(typeof(Bottler), "OnPrefabInit")]
        private static class Install
        {
            private static void Postfix(Bottler __instance)
            {
                if (__instance.TryGetComponent<BuildingComplete>(out _))
                    __instance.gameObject.AddOrGet<BottlerEject>();
            }
        }

        protected override void OnSpawn()
        {
            base.OnSpawn();
            // 工坊版只接管液体装桶器，按实际挂载的控制器逐台让位，气体装罐器仍可用。
            if (GetComponent("AutoEjectController") != null) return;
            bottler = GetComponent<Bottler>();
            Subscribe((int)GameHashes.RefreshUserMenu, RefreshMenu);
            Subscribe((int)GameHashes.CopySettings, CopySettings);
        }

        private void RefreshMenu(object data)
        {
            if (!Modules.Current.Resources) return;
            string state = autoEject ? "<color=#92E6A7>" + T("On") + "</color>" : T("Off");
            Game.Instance.userMenu.AddButton(gameObject, new KIconButtonMenu.ButtonInfo("action_control",
                T("AutoEject", state), () =>
                {
                    autoEject = !autoEject;
                    Game.Instance.userMenu.Refresh(gameObject);
                }, tooltipText: T("AutoEjectHint")), UserMenu.AUTOBOTTLE_PRIORITY);
        }

        private void CopySettings(object data)
        {
            if (Modules.Current.Resources && data is GameObject source &&
                source.TryGetComponent<BottlerEject>(out var other) && other.bottler != null)
                autoEject = other.autoEject;
        }

        public void Sim1000ms(float dt)
        {
            if (!autoEject || !Modules.Current.Resources || bottler == null) return;
            var storage = bottler.storage;
            float limit = bottler.UserMaxCapacity;
            if (limit <= 0 || bottler.AmountStored < limit || !gameObject.HasTag(GameTags.Operational)) return;
            if (!storage.allowItemRemoval)
            {
                // 滑条调到当前存量时没有入库事件。让原版重新检查满载，完成装填动画后再取出。
                storage.Trigger((int)GameHashes.OnStorageChange);
                return;
            }
            if (bottler.worker != null ||
                GetComponent<KSelectable>().HasStatusItem(Db.Get().BuildingStatusItems.AwaitingEmptyBuilding)) return;
            foreach (var item in storage.items)
                if (item.GetComponent<Pickupable>().ReservedAmount > 0) return;

            // 让原版的库存变更事件解除取用绑定，保留原瓶罐的质量、温度和病菌。
            storage.DropAll();
        }
    }
}
