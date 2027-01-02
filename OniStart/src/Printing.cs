using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;
using static OniStart.I18n;

namespace OniStart
{
    [HarmonyPatch(typeof(ImmigrantScreen), "OnShow")]
    internal static class RejectLabel
    {
        private static void Postfix(bool show, KButton ___rejectButton)
        {
            if (!show || !Settings.Active.Pod.Refresh) return;
            ___rejectButton.GetComponentInChildren<LocText>(true)?.SetText(T("Reroll"));
            ___rejectButton.GetComponent<ToolTip>()?.SetSimpleTooltip(T("RerollHint"));
        }
    }

    internal sealed partial class Panel
    {
        private void SetupPodPages(ImmigrantScreen screen)
        {
            var reject = (KButton)AccessTools.Field(typeof(ImmigrantScreen), "rejectButton").GetValue(screen);
            var parent = reject.transform.parent;
            var prev = parent.Find("OniStart.Prev");
            var next = parent.Find("OniStart.Next");
            bool multiple = currentCards.Count > PodPageSize;
            if (prev == null && multiple)
            {
                prev = PageButton(reject, "Prev", -1);
                next = PageButton(reject, "Next", 1);
            }
            if (prev == null) return;
            // 末页只有一张卡时，仍给打印按钮两侧的翻页操作留出位置。
            var bottom = parent.GetComponent<LayoutElement>() ?? parent.gameObject.AddComponent<LayoutElement>();
            bottom.minWidth = multiple ? 580 : -1;
            prev.gameObject.SetActive(multiple);
            next.gameObject.SetActive(multiple);
            ShowPodPage(0);
        }

        private Transform PageButton(KButton reject, string key, int direction)
        {
            var button = CopyButton(reject, "OniStart." + key, T(key));
            button.GetComponent<LayoutElement>().ignoreLayout = true;
            var rect = (RectTransform)button.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(.5f, 1);
            rect.pivot = new Vector2(.5f, .5f);
            rect.anchoredPosition = new Vector2(210 * direction, -28);
            rect.sizeDelta = new Vector2(130, 38);
            button.onClick += () =>
            {
                if (!(controller is ImmigrantScreen) || currentCards == null || currentCards.Count <= PodPageSize) return;
                int pages = (currentCards.Count + PodPageSize - 1) / PodPageSize;
                ShowPodPage((page + direction + pages) % pages);
            };
            return rect;
        }
    }

    [HarmonyPatch(typeof(ImmigrantScreen), "OnRejectAll")]
    internal static class Reroll
    {
        private static bool Prefix(ImmigrantScreen __instance)
        {
            if (!Settings.Active.Pod.Refresh) return true;
            // Instant 只重建卡片，不调用 EndImmigration，保留本次打印机会。
            __instance.DebugShuffleOptionsInstant();
            return false;
        }
    }

    [HarmonyPatch(typeof(Immigration), "RandomCarePackage")]
    internal static class Packages
    {
        private static string[] catalog;

        internal static string[] Catalog()
        {
            if (catalog != null) return catalog;
            // 主菜单没有存档和打印舱。保持对象未激活，只构建目录，不注册单例或求值解锁条件。
            var obj = new GameObject("OniStart.Catalog");
            obj.SetActive(false);
            try
            {
                var immigration = obj.AddComponent<Immigration>();
                var data = Traverse.Create(immigration);
                data.Method("ConfigureMultiWorldCarePackages").GetValue();
                data.Method("SetupDLCCarePackages").GetValue();
                var packages = data.Field<List<CarePackageInfo>>("carePackages").Value;
                var dlcs = data.Field<Dictionary<string, List<CarePackageInfo>>>("carePackagesByDlc").Value;
                foreach (var pair in dlcs)
                    if (DlcManager.IsContentSubscribed(pair.Key)) packages.AddRange(pair.Value);
                catalog = packages.Select(p => p.id).Distinct().ToArray();
                return catalog;
            }
            finally { Object.Destroy(obj); }
        }

        private static void Postfix(List<CarePackageInfo> ___carePackages, ref CarePackageInfo __result)
        {
            var pod = Settings.Active.Pod;
            if (pod.Items.Count > 0)
            {
                var choices = ___carePackages.Where(p => pod.Items.Contains(p.id) &&
                    (p.requirement == null || p.requirement())).ToList();
                if (choices.Count > 0) __result = choices[Random.Range(0, choices.Count)];
            }
            if (pod.Quantity != 1)
                __result = new CarePackageInfo(__result.id, __result.quantity * pod.Quantity, __result.requirement, __result.facadeID);
        }
    }

    [HarmonyPatch(typeof(Immigration), "EndImmigration")]
    internal static class Interval
    {
        internal static void Postfix(Immigration __instance)
        {
            if (Settings.Active.Pod.Cycles > 0) __instance.timeBeforeSpawn = Settings.Active.Pod.Cycles * 600f;
        }
    }

    [HarmonyPatch(typeof(Immigration), "OnPrefabInit")]
    internal static class FirstInterval
    {
        private static void Postfix(Immigration __instance) { Interval.Postfix(__instance); }
    }

    [HarmonyPatch(typeof(Immigration), nameof(Immigration.GetTotalWaitTime))]
    internal static class WaitTime
    {
        private static void Postfix(ref float __result)
        {
            if (Settings.Active.Pod.Cycles > 0) __result = Settings.Active.Pod.Cycles * 600f;
        }
    }

    [HarmonyPatch(typeof(MinionResume), nameof(MinionResume.AddExperience))]
    internal static class Experience
    {
        private static void Prefix(ref float amount)
        {
            if (amount > 0) amount *= Settings.Active.Pod.Experience;
        }
    }

    [HarmonyPatch(typeof(MinionStartingStats), nameof(MinionStartingStats.Apply))]
    internal static class InitialPoints
    {
        private static void Postfix(MinionStartingStats __instance, GameObject go)
        {
            int points = Settings.Active.Pod.Points;
            if (points > 0 && CardPatch.Printed(__instance))
                go.GetComponent<MinionResume>()?.ForceSetSkillPoints(points);
        }
    }
}
