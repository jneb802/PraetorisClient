#nullable disable
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ValheimEncounters
{
    internal static class Effects
    {
        internal const string SoundRpc = "VE_Sound";
        internal const string VisualRpc = "VE_Visual";

        internal static void SoundAt(string sound, List<Vector3> positions)
        {
            if (ZRoutedRpc.instance == null || positions.Count == 0 || string.IsNullOrEmpty(sound)) { return; }
            ZPackage pkg = new ZPackage();
            pkg.Write(sound);
            pkg.Write(positions.Count);
            foreach (Vector3 p in positions) { pkg.Write(p); }
            ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, SoundRpc, pkg);
        }

        internal static void RPC_Sound(long sender, ZPackage pkg)
        {
            string sound = pkg.ReadString();
            int count = pkg.ReadInt();
            for (int i = 0; i < count; i++) { PlaySound(sound, pkg.ReadVector3()); }
        }

        private static readonly Dictionary<string, GameObject> visualTemplates = new Dictionary<string, GameObject>();

        private static GameObject VisualTemplate(string name, float opacity = 1f)
        {
            string key = name + "@" + opacity.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
            GameObject template;
            if (visualTemplates.TryGetValue(key, out template)) { return template; }
            visualTemplates[key] = null;

            GameObject prefab = ZNetScene.instance != null ? ZNetScene.instance.GetPrefab(name) : null;
            if (prefab == null) { prefab = Jotunn.Managers.PrefabManager.Instance.GetPrefab(name); }
            if (prefab == null)
            {
                Jotunn.Logger.LogWarning("Effect prefab not found: " + name);
                return null;
            }

            template = Object.Instantiate(prefab, SoundHolder().transform);
            template.name = "VE_visual_" + key;
            foreach (Aoe aoe in template.GetComponentsInChildren<Aoe>(true)) { Object.DestroyImmediate(aoe); }
            foreach (ZNetView view in template.GetComponentsInChildren<ZNetView>(true)) { Object.DestroyImmediate(view); }
            if (template.GetComponent<TimedDestruction>() == null) { template.AddComponent<TimedDestruction>().m_timeout = 10f; }
            if (opacity < 1f) { Fade(template, Mathf.Clamp01(opacity)); }

            visualTemplates[key] = template;
            return template;
        }

        private static void Fade(GameObject template, float opacity)
        {
            foreach (ParticleSystem ps in template.GetComponentsInChildren<ParticleSystem>(true))
            {
                ParticleSystem.MainModule main = ps.main;
                ParticleSystem.MinMaxGradient color = main.startColor;
                switch (color.mode)
                {
                    case ParticleSystemGradientMode.Color:
                        Color c = color.color; c.a *= opacity; main.startColor = c;
                        break;
                    case ParticleSystemGradientMode.TwoColors:
                        Color a = color.colorMin, b = color.colorMax; a.a *= opacity; b.a *= opacity;
                        main.startColor = new ParticleSystem.MinMaxGradient(a, b);
                        break;
                }
            }
        }

        private static readonly HashSet<string> warnedMissing = new HashSet<string>();
        internal static string ResolveVisual(string preferred, string fallback)
        {
            if (string.IsNullOrEmpty(preferred)) { return fallback; }
            bool found = (ZNetScene.instance != null && ZNetScene.instance.GetPrefab(preferred) != null)
                         || Jotunn.Managers.PrefabManager.Instance.GetPrefab(preferred) != null;
            if (found) { return preferred; }
            if (warnedMissing.Add(preferred)) { Jotunn.Logger.LogWarning($"Effect prefab {preferred} not found; using {fallback}"); }
            return fallback;
        }

        internal static void VisualAt(string visual, float opacity, List<Vector3> positions)
        {
            if (ZRoutedRpc.instance == null || positions.Count == 0 || string.IsNullOrEmpty(visual)) { return; }
            ZPackage pkg = new ZPackage();
            pkg.Write(visual);
            pkg.Write(opacity);
            pkg.Write(positions.Count);
            foreach (Vector3 p in positions) { pkg.Write(p); }
            ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, VisualRpc, pkg);
        }

        internal static void RPC_Visual(long sender, ZPackage pkg)
        {
            string visual = pkg.ReadString();
            float opacity = pkg.ReadSingle();
            int count = pkg.ReadInt();
            GameObject template = VisualTemplate(visual, opacity);
            for (int i = 0; i < count; i++)
            {
                Vector3 p = pkg.ReadVector3();
                if (template != null) { Object.Instantiate(template, p, Quaternion.identity); }
            }
        }

        private static GameObject SoundHolder()
        {
            if (soundHolder == null)
            {
                soundHolder = new GameObject("VE_SoundTemplates");
                soundHolder.SetActive(false);
                Object.DontDestroyOnLoad(soundHolder);
            }
            return soundHolder;
        }

        private static readonly Dictionary<string, GameObject> soundTemplates = new Dictionary<string, GameObject>();
        private static GameObject soundHolder;

        internal const string PlayerSoundRpc = "VE_PlayerSound";

        internal static void SoundForPlayers(string name, List<long> playerIds)
        {
            if (ZRoutedRpc.instance == null || playerIds == null || playerIds.Count == 0) { return; }
            ZPackage pkg = new ZPackage();
            pkg.Write(name ?? string.Empty);
            pkg.Write(playerIds.Count);
            foreach (long id in playerIds) { pkg.Write(id); }
            ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, PlayerSoundRpc, pkg);
        }

        internal static void RPC_PlayerSound(long sender, ZPackage pkg)
        {
            string name = pkg.ReadString();
            int count = pkg.ReadInt();
            Player local = Player.m_localPlayer;
            if (local == null || name.Length == 0) { return; }
            long me = local.GetPlayerID();
            for (int i = 0; i < count; i++)
            {
                if (pkg.ReadLong() == me)
                {
                    PlaySound(name, local.transform.position);
                    return;
                }
            }
        }

        internal static void PlaySound(string name, Vector3 pos)
        {
            GameObject template = SoundTemplate(name);
            if (template != null) { Object.Instantiate(template, pos, Quaternion.identity); }
        }

        private static GameObject SoundTemplate(string name)
        {
            GameObject template;
            if (soundTemplates.TryGetValue(name, out template)) { return template; }
            soundTemplates[name] = null;

            GameObject prefab = ZNetScene.instance != null ? ZNetScene.instance.GetPrefab(name) : null;
            if (prefab == null)
            {
                Jotunn.Logger.LogWarning("Sound effect prefab not found: " + name);
                return null;
            }

            template = Object.Instantiate(prefab, SoundHolder().transform);
            template.name = "VE_sound_" + name;

            int sources = 0;
            IEnumerable<Component> strip = template.GetComponentsInChildren<Component>(true)
                .Where(c => c != null && !(c is Transform) && !(c is ZSFX) && !(c is TimedDestruction) && !(c is AudioSource))
                .OrderBy(c => c is Renderer ? 0 : c is ZNetView ? 2 : c is MonoBehaviour ? 1 : 3)
                .ToList();
            foreach (Component component in strip)
            {
                if (component != null) { Object.DestroyImmediate(component); }
            }
            sources = template.GetComponentsInChildren<AudioSource>(true).Length;

            if (sources == 0)
            {
                Jotunn.Logger.LogWarning($"Sound effect '{name}' has no audio; nothing will play");
                Object.Destroy(template);
                return null;
            }

            if (template.GetComponent<TimedDestruction>() == null)
            {
                TimedDestruction timed = template.AddComponent<TimedDestruction>();
                timed.m_timeout = 10f;
            }

            Jotunn.Logger.LogInfo($"Sound effect '{name}': kept {sources} audio source(s), stripped everything else");
            soundTemplates[name] = template;
            return template;
        }

        private const float HearingMargin = 40f;

        private class Fell
        {
            internal EffectList Sfx;
            internal EffectList Vfx;
        }

        private static readonly Dictionary<string, Fell> byTree = new Dictionary<string, Fell>();

        internal static void RegisterFellEffects(GameObject tree)
        {
            TreeBase treeBase = tree != null ? tree.GetComponent<TreeBase>() : null;
            EffectList.EffectData[] all = treeBase?.m_destroyedEffect?.m_effectPrefabs;
            if (all == null || all.Length == 0)
            {
                Jotunn.Logger.LogInfo($"Fell effects for {tree?.name}: none");
                return;
            }
            EffectList.EffectData[] sfx = all.Where(e => e?.m_prefab != null && IsSound(e.m_prefab)).ToArray();
            EffectList.EffectData[] vfx = all.Where(e => e?.m_prefab != null && !IsSound(e.m_prefab)).ToArray();
            byTree[tree.name] = new Fell
            {
                Sfx = new EffectList { m_effectPrefabs = sfx },
                Vfx = new EffectList { m_effectPrefabs = vfx },
            };
            Jotunn.Logger.LogInfo($"Fell effects for {tree.name}: sfx [{string.Join(", ", sfx.Select(e => e.m_prefab.name))}], " +
                                  $"vfx [{string.Join(", ", vfx.Select(e => e.m_prefab.name))}]");
        }

        private static bool IsSound(GameObject prefab)
        {
            return prefab.name.StartsWith("sfx_", System.StringComparison.OrdinalIgnoreCase) ||
                   (prefab.GetComponent<ZSFX>() != null && prefab.GetComponentInChildren<ParticleSystem>() == null);
        }

        internal static void PlayFellEffects(List<GameObject> trees, Vector3 center, float radius)
        {
            Fell soundOf = null;
            float midHeight = 0f;
            foreach (GameObject tree in trees)
            {
                if (tree == null || !byTree.TryGetValue(Utils.GetPrefabName(tree), out Fell fell)) { continue; }
                fell.Vfx.Create(tree.transform.position, tree.transform.rotation, tree.transform, tree.transform.localScale.x);
                if (soundOf == null && fell.Sfx.m_effectPrefabs.Length > 0)
                {
                    soundOf = fell;
                    midHeight = MidHeight(tree);
                }
            }
            if (soundOf == null) { return; }

            Vector3[] compass = { Vector3.forward, Vector3.back, Vector3.right, Vector3.left };
            foreach (Vector3 dir in compass)
            {
                Vector3 at = center + dir * radius;
                at.y = (ZoneSystem.instance != null ? ZoneSystem.instance.GetGroundHeight(at) : center.y) + midHeight;
                soundOf.Sfx.Create(at, Quaternion.identity);
            }

            Player player = Player.m_localPlayer;
            if (player != null)
            {
                Vector3 flat = player.transform.position - center;
                flat.y = 0f;
                if (flat.magnitude <= radius + HearingMargin) { soundOf.Sfx.Create(player.transform.position, Quaternion.identity); }
            }
        }

        private static float MidHeight(GameObject tree)
        {
            Renderer[] renderers = tree.GetComponentsInChildren<Renderer>().Where(r => !(r is ParticleSystemRenderer)).ToArray();
            if (renderers.Length == 0) { return 0f; }
            Bounds b = renderers[0].bounds;
            foreach (Renderer r in renderers) { b.Encapsulate(r.bounds); }
            return Mathf.Max(0f, b.center.y - tree.transform.position.y);
        }
    }
}
