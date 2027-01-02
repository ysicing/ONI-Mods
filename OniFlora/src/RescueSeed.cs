using HarmonyLib;
using KSerialization;
using UnityEngine;

namespace OniFlora
{
    [SerializationConfig(MemberSerialization.OptIn)]
    public sealed class RescueSeed : KMonoBehaviour
    {
        [Serialize] internal int Used;

        internal void Restore(GameObject plant)
        {
            if (plant != null) plant.GetComponent<ColonyPlant>().RestoreCharges(Used);
        }
    }

    [HarmonyPatch(typeof(PlantablePlot), "SpawnOccupyingObject")]
    internal static class ReplantSeed
    {
        private static void Postfix(GameObject depositedEntity, GameObject __result)
        {
            if (__result == null || depositedEntity == __result) return;
            FloraGrowth.Sow(__result);
            depositedEntity.GetComponent<RescueSeed>()?.Restore(__result);
        }
    }

    // 野生播种没有返回值。在原版实例化植株的回调中传递次数，避免按坐标猜测同帧种下的植株。
    [HarmonyPatch(typeof(PlantableSeed), nameof(PlantableSeed.TryPlant))]
    internal static class SowWildSeed
    {
        private static void Prefix(PlantableSeed __instance, out KPrefabID.PrefabFn __state)
        {
            __state = null;
            if (!__instance.PlantID.ToString().StartsWith("OniFlora", System.StringComparison.Ordinal)) return;
            __state = FloraGrowth.Sow;
            var rescue = __instance.GetComponent<RescueSeed>();
            if (rescue != null) __state += rescue.Restore;
            Assets.GetPrefab(__instance.PlantID).GetComponent<KPrefabID>().instantiateFn += __state;
        }

        private static void Finalizer(PlantableSeed __instance, KPrefabID.PrefabFn __state)
        {
            if (__state != null)
                Assets.GetPrefab(__instance.PlantID).GetComponent<KPrefabID>().instantiateFn -= __state;
        }
    }
}
