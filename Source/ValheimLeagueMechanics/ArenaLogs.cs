#nullable disable
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace ValheimEncounters
{
    internal static class ArenaLogs
    {
        private const float Margin = 6f;

        private static readonly List<EncounterStone> active = new List<EncounterStone>();

        internal static void SetActive(EncounterStone stone, bool isActive)
        {
            if (isActive) { if (!active.Contains(stone)) { active.Add(stone); } }
            else { active.Remove(stone); }
        }

        private static void TagIfInArena(Component component)
        {
            if (active.Count == 0 || component == null) { return; }
            ZNetView view = component.GetComponent<ZNetView>();
            if (view == null || !view.IsValid() || !view.IsOwner()) { return; }
            ZDO zdo = view.GetZDO();
            if (zdo.GetString(ArenaPiece.OwnerKey, string.Empty).Length > 0) { return; }

            Vector3 position = component.transform.position;
            foreach (EncounterStone stone in active)
            {
                if (stone == null || !stone.IsArenaDebrisSpot(position, Margin)) { continue; }
                ArenaPiece.Tag(zdo, stone.StoneId, stone.transform.position);
                return;
            }
        }

        [HarmonyPatch(typeof(TreeBase), nameof(TreeBase.SpawnLog))]
        private static class NoLogFromArenaTrees
        {
            [HarmonyPrefix]
            private static bool Prefix(TreeBase __instance)
            {
                return !Utils.GetPrefabName(__instance.gameObject).StartsWith(EncounterPrefab.ArenaTreePrefix, System.StringComparison.Ordinal);
            }
        }

        [HarmonyPatch(typeof(TreeLog), nameof(TreeLog.Awake))]
        private static class TagLogs
        {
            [HarmonyPostfix]
            private static void Postfix(TreeLog __instance) { TagIfInArena(__instance); }
        }

        [HarmonyPatch(typeof(Destructible), nameof(Destructible.Awake))]
        private static class TagStumps
        {
            [HarmonyPostfix]
            private static void Postfix(Destructible __instance)
            {
                if (active.Count == 0) { return; }
                if (__instance.gameObject.name.IndexOf("stub", System.StringComparison.OrdinalIgnoreCase) < 0) { return; }
                TagIfInArena(__instance);
            }
        }
    }
}
