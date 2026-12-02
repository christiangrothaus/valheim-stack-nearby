using System.Collections.Generic;
using HarmonyLib;

namespace StackNearby
{
    /// <summary>Tracks every live Container so we don't need physics queries to find chests.</summary>
    internal static class ContainerRegistry
    {
        internal static readonly HashSet<Container> All = new HashSet<Container>();

        // Unity's overloaded == treats destroyed objects as null.
        internal static void Prune() => All.RemoveWhere(c => c == null);

        [HarmonyPatch(typeof(Container), nameof(Container.Awake))]
        private static class AwakePatch
        {
            private static void Postfix(Container __instance)
            {
                if (__instance.m_nview != null && __instance.m_nview.GetZDO() != null)
                    All.Add(__instance);
            }
        }
    }
}
