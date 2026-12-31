#nullable disable
using Jotunn.Entities;
using Jotunn.Managers;
using UnityEngine;

namespace ValheimEncounters
{
    internal static class MistClearing
    {
        internal const string PrefabName = "VE_Demister";
        private const string SourcePrefab = "demister_ball";
        internal const string RadiusKey = "VE_demist_radius";

        internal static void CreatePrefab()
        {
            GameObject copy = PrefabManager.Instance.CreateClonedPrefab(PrefabName, SourcePrefab);
            if (copy == null) return;

            for (int pass = 0; pass < 3; ++pass)
            {
                foreach (Component c in copy.GetComponentsInChildren<Component>(true))
                {
                    if (c == null || c is Transform || c is ZNetView || c is Demister || c is ParticleSystemForceField) continue;
                    if (pass == 0 && !(c is MonoBehaviour)) continue;
                    if (pass == 1 && !(c is Renderer)) continue;
                    Object.DestroyImmediate(c);
                }
            }
            Demister demister = copy.GetComponentInChildren<Demister>(true);
            if (demister == null || copy.GetComponentInChildren<ParticleSystemForceField>(true) == null)
            {
                Object.DestroyImmediate(copy);
                return;
            }
            demister.m_disableForcefieldDelay = 0f;

            ZNetView view = copy.GetComponent<ZNetView>();
            view.m_persistent = true;
            view.m_syncInitialScale = false;
            copy.AddComponent<SizedDemister>();

            PrefabManager.Instance.AddPrefab(new CustomPrefab(copy, false));
        }

        internal static void Clear(Vector3 center, float radius)
        {
            if (radius <= 0f || ZNetScene.instance == null) return;
            GameObject prefab = ZNetScene.instance.GetPrefab(PrefabName);
            if (prefab == null) return;

            foreach (SizedDemister existing in Object.FindObjectsByType<SizedDemister>(FindObjectsSortMode.None))
            {
                if (existing == null || Vector3.Distance(existing.transform.position, center) > 4f) { continue; }
                existing.Grow(radius);
                return;
            }

            GameObject demister = Object.Instantiate(prefab, center, Quaternion.identity);
            ZNetView view = demister.GetComponent<ZNetView>();
            if (view != null && view.GetZDO() != null)
            {
                view.GetZDO().Set(RadiusKey, radius);
                demister.GetComponent<SizedDemister>().Apply();
            }
            Jotunn.Logger.LogInfo($"Cleared the mist within {radius:0} m of {center} for good");
        }
    }

    internal class SizedDemister : MonoBehaviour
    {
        private ZNetView m_nview;

        private void Awake()
        {
            m_nview = GetComponent<ZNetView>();
            Apply();
        }

        internal void Apply()
        {
            if (m_nview == null || !m_nview.IsValid()) return;
            float radius = m_nview.GetZDO().GetFloat(MistClearing.RadiusKey, 0f);
            ParticleSystemForceField field = GetComponentInChildren<ParticleSystemForceField>(true);
            if (field != null && radius > 0f) { field.endRange = radius; }
        }

        internal void Grow(float radius)
        {
            if (m_nview == null || !m_nview.IsValid()) return;
            if (radius <= m_nview.GetZDO().GetFloat(MistClearing.RadiusKey, 0f)) return;
            if (!m_nview.IsOwner()) { m_nview.ClaimOwnership(); }
            m_nview.GetZDO().Set(MistClearing.RadiusKey, radius);
            Apply();
        }
    }
}
