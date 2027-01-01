using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using static OniStart.I18n;

namespace OniStart
{
    [HarmonyPatch(typeof(ImmigrantScreen), "OnShow")]
    internal static class RejectLabel
    {
        private static string original;
        internal static void Update(KButton button)
        {
            var label = button.GetComponentInChildren<LocText>(true);
            if (label == null) return;
            if (original == null) original = label.text;
            label.SetText(Settings.Active.Pod.Refresh ? T("Reroll") : original);
        }

        private static void Postfix(bool show, KButton ___rejectButton)
        {
            if (show) Update(___rejectButton);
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
        internal static List<CarePackageInfo> Catalog()
        {
            if (Immigration.Instance == null) return null;
            return AccessTools.Field(typeof(Immigration), "carePackages").GetValue(Immigration.Instance) as List<CarePackageInfo>;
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
