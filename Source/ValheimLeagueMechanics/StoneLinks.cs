#nullable disable
using System.Collections.Generic;
using UnityEngine;

namespace ValheimEncounters
{
    internal static class StoneLinks
    {
        private const float StoneMatchRadius = 3f;
        private const float FireAdoptRadius = 8f;

        private static readonly List<ZDO> buffer = new List<ZDO>();
        private static readonly HashSet<ZoneSystem.SectorIndex> visited = new HashSet<ZoneSystem.SectorIndex>();

        internal static ZDOID FireOf(ZDO stone)
        {
            return stone != null ? stone.GetConnectionZDOID(ZDOExtraData.ConnectionType.Spawned) : ZDOID.None;
        }

        internal static void SetFire(ZDO stone, ZDOID fire)
        {
            if (stone != null) { stone.SetConnection(ZDOExtraData.ConnectionType.Spawned, fire); }
        }

        internal static ZDO StoneAt(Vector3 stonePosition)
        {
            return Nearest(stonePosition, EncounterPrefab.Hash, StoneMatchRadius);
        }

        internal static ZDO StoneNearFire(Vector3 firePosition)
        {
            return Nearest(firePosition, EncounterPrefab.Hash, FireAdoptRadius);
        }

        internal static ZDO StoneWithin(Vector3 pos, float radius)
        {
            return Nearest(pos, EncounterPrefab.Hash, radius);
        }

        internal static ZDO FireNear(Vector3 stonePosition)
        {
            return Nearest(stonePosition, EncounterPrefab.FireHash, FireAdoptRadius);
        }

        private static ZDO Nearest(Vector3 pos, int prefab, float radius)
        {
            if (ZDOMan.instance == null || prefab == 0) { return null; }
            ZDO best = null;
            float bestSqr = radius * radius;
            Vector2s zone = ZoneSystem.GetZone(pos);
            buffer.Clear();
            visited.Clear();
            for (int x = -1; x <= 1; x++)
            {
                for (int y = -1; y <= 1; y++)
                {
                    ZDOMan.instance.FindObjects(new Vector2s(zone.x + x, zone.y + y), buffer, visited);
                }
            }
            foreach (ZDO zdo in buffer)
            {
                if (zdo == null || !zdo.IsValid() || zdo.GetPrefab() != prefab) { continue; }
                Vector3 d = zdo.GetPosition() - pos;
                d.y = 0f;
                if (d.sqrMagnitude <= bestSqr) { bestSqr = d.sqrMagnitude; best = zdo; }
            }
            buffer.Clear();
            return best;
        }
    }
}
