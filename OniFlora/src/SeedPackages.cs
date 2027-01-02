using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using static OniFlora.DawnBloomConfig;

namespace OniFlora
{
    // 让原版从可用物资中等概率抽选，保留存档的补给开关、其他模组的筛选和数量倍率。
    [HarmonyPatch(typeof(Immigration), "ConfigureMultiWorldCarePackages")]
    internal static class SeedPackages
    {
        internal static readonly string TwinId = IdFor(Species.SunTwin) + "Seed";

        internal static bool Eligible(Settings s, Species kind, int cycle, int roll)
        {
            return s.SeedPackages && kind != Species.MoonTwin && cycle >= s.PackageCycle
                && roll < s.Culture(kind).PackageChance;
        }

        private static void Postfix(List<CarePackageInfo> ___carePackages)
        {
            var s = Settings.Current;
            if (!s.SeedPackages) return;
            foreach (Species kind in Enum.GetValues(typeof(Species)))
            {
                var pack = s.Culture(kind);
                if (kind == Species.MoonTwin || pack.PackageChance == 0) continue;
                string id = IdFor(kind) + "Seed";
                if (___carePackages.Exists(p => p.id == id)) continue;
                ___carePackages.Add(new CarePackageInfo(id, pack.Seeds, () =>
                    GameClock.Instance != null && Eligible(s, kind, GameClock.Instance.GetCycle() + 1,
                        UnityEngine.Random.Range(0, 100))));
            }
        }
    }

    // 单张补给卡只能引用一个实体。用朝株种子作主物品，开包时按实际份数补齐暮株。
    [HarmonyPatch(typeof(CarePackage), "SpawnContents")]
    internal static class DeliverTwins
    {
        private static void Postfix(CarePackage __instance, CarePackageInfo ___info)
        {
            if (___info?.id != SeedPackages.TwinId) return;
            var seed = Assets.GetPrefab(IdFor(Species.MoonTwin) + "Seed");
            var position = __instance.transform.position + Vector3.up * .5f;
            for (int i = 0; i < ___info.quantity; i++)
                Util.KInstantiate(seed, position).SetActive(true);
        }
    }

    [HarmonyPatch(typeof(CarePackageContainer), "GetSpawnableName")]
    internal static class TwinPackageName
    {
        private static void Postfix(CarePackageInfo ___info, ref string __result)
        {
            if (___info?.id == SeedPackages.TwinId) __result = I18n.T("TwinPack");
        }
    }
}
