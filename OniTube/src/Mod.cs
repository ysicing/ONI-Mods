using HarmonyLib;
using UnityEngine;
using static OniTube.I18n;

[assembly: System.Reflection.AssemblyVersion(OniTube.Mod.Version)]

namespace OniTube
{
    public sealed class Mod : KMod.UserMod2
    {
        internal const string Version = "0.1.0";

        public override void OnLoad(Harmony harmony)
        {
            I18n.Init(mod);
            base.OnLoad(harmony);
            Debug.Log("[OniTube] Loaded " + Version);
        }
    }

    [HarmonyPatch(typeof(TravelTubeEntranceConfig), nameof(TravelTubeEntranceConfig.DoPostConfigureComplete))]
    internal static class AddInspector
    {
        private static void Postfix(GameObject go) => go.AddOrGet<TubeInspector>();
    }

    [HarmonyPatch(typeof(MinionIdentity), "OnSpawn")]
    internal static class CheckRouteButton
    {
        private static void Postfix(MinionIdentity __instance)
        {
            __instance.Subscribe((int)GameHashes.RefreshUserMenu, _ =>
            {
                var nav = __instance.GetComponent<Navigator>();
                if (nav == null || nav.NavGridName != GameNavGrids.MINION) return;
                Game.Instance.userMenu.AddButton(__instance.gameObject, new KIconButtonMenu.ButtonInfo(
                    "action_control", T("Route"), () => Routes.Inspect(nav).Show(T("Route")),
                    tooltipText: T("RouteTip")), 0f);
            });
        }
    }

    internal sealed class Report
    {
        internal readonly string Text;
        internal readonly int Focus;

        internal Report(string text, int focus = -1)
        {
            Text = text;
            Focus = focus;
        }

        internal void Show(string title)
        {
            var screen = (ConfirmDialogScreen)KScreenManager.Instance.StartScreen(
                ScreenPrefabs.Instance.ConfirmDialogScreen.gameObject, GameScreenManager.Instance.ssOverlayCanvas);
            bool locate = Grid.IsValidCell(Focus) && Grid.IsActiveWorld(Focus);
            System.Action close = () => { };
            screen.PopupConfirmDialog(Text, locate ? Locate : close, locate ? close : null,
                title_text: title, confirm_text: T(locate ? "Locate" : "Close"), cancel_text: T("Close"));
        }

        private void Locate()
        {
            if (!Grid.IsValidCell(Focus) || !Grid.IsActiveWorld(Focus)) return;
            var camera = CameraController.Instance;
            camera.ClearFollowTarget();
            camera.CameraGoTo(Grid.CellToPosCCC(Focus, Grid.SceneLayer.Building), 5f, false);
            var obj = Grid.Objects[Focus, (int)ObjectLayer.Building];
            if (obj != null && (Grid.HasTubeEntrance[Focus] || Grid.HasTube[Focus]))
                SelectTool.Instance.Select(obj.GetComponent<KSelectable>(), true);
        }
    }
}
