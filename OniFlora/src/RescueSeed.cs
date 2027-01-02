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
    internal static class ReplantRescue
    {
        private static void Postfix(GameObject depositedEntity, GameObject __result)
        {
            depositedEntity.GetComponent<RescueSeed>()?.Restore(__result);
        }
    }

    // 野生播种没有返回值。在原版实例化植株的回调中传递次数，避免按坐标猜测同帧种下的植株。
    [HarmonyPatch(typeof(PlantableSeed), nameof(PlantableSeed.TryPlant))]
    internal static class SowRescue
    {
        private static void Prefix(PlantableSeed __instance, out RescueSeed __state)
        {
            __state = __instance.GetComponent<RescueSeed>();
            if (__state != null)
                Assets.GetPrefab(__instance.PlantID).GetComponent<KPrefabID>().instantiateFn += __state.Restore;
        }

        private static void Finalizer(PlantableSeed __instance, RescueSeed __state)
        {
            if (!ReferenceEquals(__state, null))
                Assets.GetPrefab(__instance.PlantID).GetComponent<KPrefabID>().instantiateFn -= __state.Restore;
        }
    }
}
