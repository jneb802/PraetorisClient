#nullable disable
using UnityEngine;

namespace ValheimEncounters
{
    internal class ArenaPiece : MonoBehaviour
    {
        internal const string OwnerKey = "VE_owner";
        internal const string OwnerPosKey = "VE_ownerPos";

        private const float CheckInterval = 15f;
        private const float SinkDepth = 14f;
        private const float SinkSeconds = 6f;

        private const float TrustRadius = 48f;

        private ZNetView m_nview;
        private bool sinking;

        private void Awake()
        {
            m_nview = GetComponent<ZNetView>();
            if (m_nview == null || m_nview.GetZDO() == null) { return; }
            InvokeRepeating(nameof(Check), Random.Range(3f, 3f + CheckInterval), CheckInterval);
        }

        internal static void Tag(ZDO piece, ZDOID stone, Vector3 stonePosition)
        {
            if (piece == null) { return; }
            piece.Set(OwnerKey, EncounterArena.Encode(new System.Collections.Generic.List<ZDOID> { stone }));
            piece.Set(OwnerPosKey, stonePosition);
        }

        private void Check()
        {
            if (sinking || m_nview == null || !m_nview.IsValid() || !m_nview.IsOwner() || ZDOMan.instance == null) { return; }
            if (!Orphaned(m_nview.GetZDO())) { return; }

            sinking = true;
            CancelInvoke(nameof(Check));
            Jotunn.Logger.LogInfo($"Removing orphaned arena piece {name} at {transform.position}");
            EncounterArena.SinkAndRemove(m_nview.GetZDO().m_uid, transform.position, SinkDepth, SinkSeconds);
        }

        private bool Orphaned(ZDO zdo)
        {
            bool isFire = GetComponent<GroveFire>() != null;
            Vector3 stonePos = zdo.GetVec3(OwnerPosKey, Vector3.zero);
            ZDO stone = stonePos != Vector3.zero ? StoneLinks.StoneAt(stonePos)
                      : isFire ? StoneLinks.StoneNearFire(transform.position) : null;
            if (stone == null) { return StoneShouldBeKnown(zdo); }

            int state = stone.GetInt(EncounterStone.StateKey, EncounterStone.StateIdle);
            if (state == EncounterStone.StateSpent) { return true; }

            if (state == EncounterStone.StateIdle) { return !isFire; }
            return false;
        }

        private static bool StoneShouldBeKnown(ZDO zdo)
        {
            if (ZNet.instance == null) { return false; }
            if (ZNet.instance.IsServer()) { return true; }
            Vector3 stonePos = zdo.GetVec3(OwnerPosKey, Vector3.zero);
            if (stonePos == Vector3.zero) { return false; }
            return Vector3.Distance(ZNet.instance.GetReferencePosition(), stonePos) < TrustRadius;
        }
    }
}
