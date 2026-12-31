#nullable disable
using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Jotunn.Entities;
using Jotunn.Managers;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ValheimEncounters
{
    internal static class SapRoots
    {
        private const string CollectorPrefab = "piece_sapcollector";

        private static readonly Dictionary<string, float> secondsPerUnit = new Dictionary<string, float>();

        internal static void CreatePrefabs()
        {
            foreach (EncounterDefinition def in EncounterDefinitions.All.Where(d => d.SapRootPrefabs != null))
            {
                foreach (string name in def.SapRootPrefabs)
                {
                    string copyName = EncounterPrefab.ArenaTreePrefix + name;
                    if (PrefabManager.Instance.GetPrefab(copyName) != null) continue;
                    GameObject root = PrefabManager.Instance.CreateClonedPrefab(copyName, name);
                    if (root == null)
                    {
                        Jotunn.Logger.LogWarning("Could not clone sap root " + name);
                        continue;
                    }

                    foreach (StaticPhysics physics in root.GetComponentsInChildren<StaticPhysics>(true)) { Object.DestroyImmediate(physics); }
                    root.transform.localScale *= def.SapRootScale > 0f ? def.SapRootScale : 1f;
                    root.AddComponent<ArenaPiece>();
                    Setup(root, def.SapFillSeconds);
                    PrefabManager.Instance.AddPrefab(new CustomPrefab(root, false));
                }
            }
        }

        internal static void Setup(GameObject copy, float fillSeconds)
        {
            ResourceRoot root = copy.GetComponent<ResourceRoot>();
            if (root == null) { return; }

            GameObject collectorPrefab = PrefabManager.Instance.GetPrefab(CollectorPrefab);
            SapCollector collector = collectorPrefab != null ? collectorPrefab.GetComponent<SapCollector>() : null;
            int units = collector != null ? Mathf.Max(1, collector.m_maxLevel) : 10;
            if (collector == null) { Jotunn.Logger.LogWarning($"{CollectorPrefab} not found; assuming {units} sap per collector"); }

            root.m_maxLevel = units + 0.5f;
            root.m_highThreshold = root.m_maxLevel * 0.5f;
            root.m_emptyTreshold = 1f;
            root.m_regenPerSec = 0f;

            float fill = fillSeconds > 0f ? fillSeconds : 30f;
            secondsPerUnit[copy.name] = fill / units;
            Jotunn.Logger.LogInfo($"{copy.name}: sap root holding {units} unit(s), no regrowth; a collector fills in {fill:0} s ({fill / units:0.#} s per sap)");
        }

        private struct TickState
        {
            internal float SecPerUnit;
            internal bool Fast;
            internal float Leftover;
        }

        [HarmonyPatch(typeof(SapCollector), nameof(SapCollector.UpdateTick))]
        private static class FastCollector
        {
            [HarmonyPrefix]
            private static void Prefix(SapCollector __instance, out TickState __state)
            {
                __state = new TickState { SecPerUnit = __instance.m_secPerUnit };
                if (__instance.m_root == null || secondsPerUnit.Count == 0) { return; }
                if (!secondsPerUnit.TryGetValue(Utils.GetPrefabName(__instance.m_root.gameObject), out float fast)) { return; }

                __instance.m_secPerUnit = fast;
                __state.Fast = true;

                ZNetView view = __instance.m_nview;
                if (view == null || !view.IsValid() || !view.IsOwner() || ZNet.instance == null) { return; }
                ZDO zdo = view.GetZDO();
                long now = ZNet.instance.GetTime().Ticks;
                double elapsed = Math.Max(0.0, TimeSpan.FromTicks(now - zdo.GetLong(ZDOVars.s_lastTime, now)).TotalSeconds);
                float total = zdo.GetFloat(ZDOVars.s_product) + (float)elapsed;
                __state.Leftover = total > fast ? total - Mathf.Floor(total / fast) * fast : -1f;
            }

            [HarmonyPostfix]
            private static void Postfix(SapCollector __instance, TickState __state)
            {
                __instance.m_secPerUnit = __state.SecPerUnit;
                if (!__state.Fast || __state.Leftover < 0f) { return; }

                ZNetView view = __instance.m_nview;
                if (view == null || !view.IsValid() || !view.IsOwner()) { return; }
                if (view.GetZDO().GetFloat(ZDOVars.s_product) == 0f) { view.GetZDO().Set(ZDOVars.s_product, __state.Leftover); }
            }
        }
    }
}
