#nullable disable
using System;
using UnityEngine;

namespace ValheimEncounters
{
    internal static class EncounterPlacement
    {
        internal static string NameOf(ZoneSystem.ZoneLocation location)
        {
            if (location == null) { return null; }
            if (!string.IsNullOrEmpty(location.m_prefabName)) { return location.m_prefabName; }
            try { return location.m_prefab.name; }
            catch (Exception) { return null; }
        }

        internal static Vector3 SpotFor(EncounterDefinition def, Vector3 origin, Quaternion rot)
        {
            return origin + rot * new Vector3(def.OffsetRight, def.OffsetUp, def.OffsetForward);
        }

        internal static Quaternion FacingCenter(Vector3 spot, Vector3 center, Quaternion fallback)
        {
            Vector3 look = center - spot;
            look.y = 0f;
            return look.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(look.normalized) : fallback;
        }

        internal static void Stamp(GameObject stone, EncounterDefinition def)
        {
            ZNetView view = stone != null ? stone.GetComponent<ZNetView>() : null;
            ZDO zdo = view != null ? view.GetZDO() : null;
            if (zdo != null) { zdo.Set(EncounterStone.EncounterKey, def.Location); }
        }
    }
}
