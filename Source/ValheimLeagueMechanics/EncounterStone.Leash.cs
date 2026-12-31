#nullable disable
using System.Collections.Generic;
using UnityEngine;

namespace ValheimEncounters
{
    internal partial class EncounterStone
    {
        private const float LeashSearchExtra = 40f;
        private readonly HashSet<string> leashKinds = new HashSet<string>();

        private void LeashWaveCreatures()
        {
            EncounterDefinition def = Definition;
            if (def == null) return;
            Vector3 center = transform.position;
            float arena = def.ArenaRadius + def.ArenaLeaveMargin;
            foreach (Character c in Character.GetAllCharacters())
            {
                if (c == null || c.IsPlayer() || c.IsTamed() || c.GetComponent<BaseAI>() == null) continue;
                ZNetView view = c.GetComponent<ZNetView>();
                ZDO zdo = view != null && view.IsValid() ? view.GetZDO() : null;
                if (zdo == null || zdo.GetBool(ZDOVars.s_patrol)) continue;
                float dist = Utils.DistanceXZ(c.transform.position, center);
                string kind = Utils.GetPrefabName(c.gameObject);
                bool fortress = c.GetFaction() == Character.Faction.Boss && dist <= arena + LeashSearchExtra;
                bool sameKindInside = dist <= arena && leashKinds.Contains(kind);
                if (!fortress && !sameKindInside) continue;
                if (fortress) leashKinds.Add(kind);
                zdo.Set(ZDOVars.s_patrolPoint, center);
                zdo.Set(ZDOVars.s_patrol, true);
            }
        }
    }
}
