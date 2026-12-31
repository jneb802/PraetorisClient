#nullable disable
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;
using HarmonyLib;
using Jotunn.Entities;
using Jotunn.Managers;
using UnityEngine;

namespace ValheimEncounters
{
    [DataContract]
    public class SkyPiece
    {
        [DataMember(Order = 0)] public string Name { get; set; }
        [DataMember(Order = 1)] public float Percent { get; set; }
        [DataMember(Order = 2)] public bool RequiresBoss { get; set; }
    }

    [DataContract]
    public class SkyReward
    {
        [DataMember(Order = 0)] public string BasePrefab { get; set; }
        [DataMember(Order = 1)] public string Item { get; set; }
        [DataMember(Order = 2)] public float Height { get; set; }
        [DataMember(Order = 3)] public List<SkyPiece> Pieces { get; set; }
        [DataMember(Order = 5)] public float GhostAlpha { get; set; }
        [DataMember(Order = 6)] public string WholePrefab { get; set; }

        internal string PrefabFor(SkyPiece piece) { return "VE_" + BasePrefab + "_" + piece.Name; }

        internal static SkyReward Brain()
        {
            return new SkyReward
            {
                BasePrefab = "giant_brain_frac",
                Item = "Softtissue",
                Height = 10f,
                GhostAlpha = 0.2f,
                WholePrefab = "giant_brain",
                Pieces = new List<SkyPiece>
                {
                    new SkyPiece { Name = "Cerebellum", Percent = 20f },
                    new SkyPiece { Name = "Occipital", Percent = 40f },
                    new SkyPiece { Name = "Temporal", Percent = 60f },
                    new SkyPiece { Name = "Parietal", Percent = 80f },
                    new SkyPiece { Name = "Frontal", Percent = 95f, RequiresBoss = true }
                }
            };
        }
    }

    internal static class SkyRewards
    {
        private static readonly string[] Lobes = { "Cerebellum", "Occipital", "Temporal", "Parietal", "Frontal" };

        internal const string GroupKey = "VE_sky_group";
        internal const string FilledKey = "VE_sky_filled";
        internal const string AlphaKey = "VE_sky_alpha";

        internal const float RestHeight = 1f;

        internal static void CreatePrefabs()
        {
            foreach (SkyReward sky in EncounterDefinitions.All.Select(d => d.SkyReward)
                         .Where(s => s != null && !string.IsNullOrEmpty(s.BasePrefab) && s.Pieces != null && s.Pieces.Count > 0)
                         .GroupBy(s => s.BasePrefab).Select(g => g.First()))
            {
                Create(sky);
            }
        }

        internal static IEnumerable<string> PrefabNames()
        {
            return EncounterDefinitions.All.Select(d => d.SkyReward).Where(s => s != null && s.Pieces != null)
                .SelectMany(s => s.Pieces.Select(s.PrefabFor)).Distinct();
        }

        private static void Create(SkyReward sky)
        {
            GameObject source = PrefabManager.Instance.GetPrefab(sky.BasePrefab);
            GameObject item = PrefabManager.Instance.GetPrefab(sky.Item);
            MineRock5 rock = source != null ? source.GetComponent<MineRock5>() : null;
            if (source == null || item == null || rock == null)
            {
                Jotunn.Logger.LogWarning($"Sky reward {sky.BasePrefab}/{sky.Item} not found (needs a MineRock5 prefab)");
                return;
            }

            List<Collider> chunks = source.GetComponentsInChildren<Collider>(true).ToList();
            List<int>[] groups = Split(source.transform, chunks, sky.Pieces);
            float perChunk = DropsPerChunk(rock.m_dropItems, item);

            for (int p = 0; p < sky.Pieces.Count; p++)
            {
                SkyPiece piece = sky.Pieces[p];
                string name = sky.PrefabFor(piece);
                if (groups[p].Count == 0) { Jotunn.Logger.LogWarning($"{name}: no chunks fell in this piece"); continue; }

                GameObject copy = PrefabManager.Instance.CreateClonedPrefab(name, source);
                if (copy == null) { continue; }

                List<Collider> copyChunks = copy.GetComponentsInChildren<Collider>(true).ToList();
                HashSet<int> keep = new HashSet<int>(groups[p]);
                for (int i = 0; i < copyChunks.Count; i++)
                {
                    if (keep.Contains(i)) { continue; }
                    if (copyChunks[i].transform == copy.transform) { Object.DestroyImmediate(copyChunks[i]); }
                    else { Object.DestroyImmediate(copyChunks[i].gameObject); }
                }

                foreach (MineRock5 m in copy.GetComponentsInChildren<MineRock5>(true)) { Object.DestroyImmediate(m); }
                foreach (StaticPhysics s in copy.GetComponentsInChildren<StaticPhysics>(true)) { Object.DestroyImmediate(s); }
                foreach (DropOnDestroyed d in copy.GetComponentsInChildren<DropOnDestroyed>(true)) { Object.DestroyImmediate(d); }
                foreach (Destructible d in copy.GetComponentsInChildren<Destructible>(true)) { Object.DestroyImmediate(d); }
                foreach (MeshRenderer r in copy.GetComponentsInChildren<MeshRenderer>(true)) { r.enabled = true; }

                int count = groups[p].Count;
                Destructible destructible = copy.AddComponent<Destructible>();
                destructible.m_destructibleType = DestructibleType.Default;
                destructible.m_health = 1f;
                destructible.m_minToolTier = rock.m_minToolTier;
                destructible.m_minDamageTreshold = 0f;
                destructible.m_damages = rock.m_damageModifiers;
                destructible.m_hitEffect = rock.m_hitEffect;
                destructible.m_destroyedEffect = rock.m_destroyedEffect;

                int amount = Mathf.Max(1, Mathf.RoundToInt(perChunk * count));
                copy.AddComponent<DropOnDestroyed>().m_dropWhenDestroyed = EncounterPrefab.ExactDrops(item, amount, amount);
                copy.AddComponent<SkyPieceView>();
                PrefabManager.Instance.AddPrefab(new CustomPrefab(copy, false));
                Jotunn.Logger.LogInfo($"{name}: {count}/{chunks.Count} chunk(s), breaks in one hit, tool tier {rock.m_minToolTier}, drops {amount} {item.name}");
            }
        }

        private static float DropsPerChunk(DropTable table, GameObject item)
        {
            if (table == null || table.m_drops == null || table.m_drops.Count == 0) { return 1f; }
            float totalWeight = table.m_drops.Sum(d => d.m_weight);
            float picks = table.m_oneOfEach ? 1f : (table.m_dropMin + table.m_dropMax) * 0.5f;
            float sum = 0f;
            foreach (DropTable.DropData drop in table.m_drops)
            {
                if (drop.m_item == null || drop.m_item.name != item.name) { continue; }
                float share = table.m_oneOfEach ? 1f : (totalWeight > 0f ? drop.m_weight / totalWeight : 0f);
                sum += picks * share * (drop.m_stackMin + drop.m_stackMax) * 0.5f;
            }
            return Mathf.Max(0.1f, sum * table.m_dropChance);
        }

        private static List<int>[] Split(Transform root, List<Collider> chunks, List<SkyPiece> pieces)
        {
            List<int>[] groups = pieces.Select(_ => new List<int>()).ToArray();
            if (chunks.Count == 0) { return groups; }

            List<Vector3> centers = chunks.Select(c =>
            {
                MeshFilter mf = c.GetComponent<MeshFilter>();
                Vector3 local = mf != null && mf.sharedMesh != null ? mf.sharedMesh.bounds.center : Vector3.zero;
                return root.InverseTransformPoint(c.transform.TransformPoint(local));
            }).ToList();

            float minX = centers.Min(v => v.x), maxX = centers.Max(v => v.x);
            float minZ = centers.Min(v => v.z), maxZ = centers.Max(v => v.z);
            bool alongX = maxX - minX >= maxZ - minZ;
            float minF = alongX ? minX : minZ, maxF = alongX ? maxX : maxZ;
            float minY = centers.Min(v => v.y), maxY = centers.Max(v => v.y);
            float F(Vector3 v) { return ((alongX ? v.x : v.z) - minF) / Mathf.Max(0.001f, maxF - minF) * 2f - 1f; }
            float U(Vector3 v) { return (v.y - minY) / Mathf.Max(0.001f, maxY - minY); }

            float lowNeg = centers.Where(v => F(v) < 0f).Select(U).DefaultIfEmpty(1f).Min();
            float lowPos = centers.Where(v => F(v) > 0f).Select(U).DefaultIfEmpty(1f).Min();
            float sign = lowNeg <= lowPos ? 1f : -1f;

            bool lobes = pieces.All(p => Lobes.Contains(p.Name));
            for (int i = 0; i < centers.Count; i++)
            {
                float f = F(centers[i]) * sign, u = U(centers[i]);
                string lobe;
                if (f < -0.1f && u < 0.35f) { lobe = "Cerebellum"; }
                else if (f < -0.45f) { lobe = "Occipital"; }
                else if (f > 0.3f) { lobe = "Frontal"; }
                else if (u < 0.5f) { lobe = "Temporal"; }
                else { lobe = "Parietal"; }

                int index = lobes
                    ? pieces.FindIndex(p => p.Name == lobe)
                    : Mathf.Clamp(Mathf.FloorToInt((f + 1f) * 0.5f * pieces.Count), 0, pieces.Count - 1);
                if (index >= 0) { groups[index].Add(i); }
            }

            Jotunn.Logger.LogInfo($"Split {root.name} ({chunks.Count} chunks, front-back along {(alongX ? "x" : "z")}{(sign > 0 ? "+" : "-")}): " +
                                  string.Join(", ", pieces.Select((p, k) => $"{p.Name} {groups[k].Count}").ToArray()));
            return groups;
        }

        internal static List<ZDOID> SpawnGhosts(SkyReward sky, ZDOID stone, Vector3 stonePos, Quaternion rotation)
        {
            List<ZDOID> ids = new List<ZDOID>();
            foreach (SkyPiece piece in sky.Pieces)
            {
                GameObject prefab = ZNetScene.instance != null ? ZNetScene.instance.GetPrefab(sky.PrefabFor(piece)) : null;
                if (prefab == null) { ids.Add(ZDOID.None); continue; }
                GameObject go = Object.Instantiate(prefab, stonePos + Vector3.up * sky.Height, rotation);
                ZNetView view = go.GetComponent<ZNetView>();
                ZDO zdo = view != null ? view.GetZDO() : null;
                if (zdo == null) { ids.Add(ZDOID.None); continue; }
                zdo.Set(GroupKey, stone);
                zdo.Set(FilledKey, false);
                zdo.Set(AlphaKey, Mathf.Clamp01(sky.GhostAlpha > 0f ? sky.GhostAlpha : 0.2f));
                ids.Add(zdo.m_uid);
            }
            return ids;
        }

        internal static ZDOID SpawnWhole(SkyReward sky, Vector3 stonePos, Quaternion rotation)
        {
            GameObject prefab = !string.IsNullOrEmpty(sky.WholePrefab) && ZNetScene.instance != null ? ZNetScene.instance.GetPrefab(sky.WholePrefab) : null;
            if (prefab == null) { return ZDOID.None; }
            GameObject go = Object.Instantiate(prefab, stonePos + Vector3.up * sky.Height, rotation);
            ZNetView view = go.GetComponent<ZNetView>();
            return view != null && view.GetZDO() != null ? view.GetZDO().m_uid : ZDOID.None;
        }

        internal static void Fill(ZDOID id)
        {
            ZDO zdo = TakeOwnership(id);
            if (zdo != null) { zdo.Set(FilledKey, true); }
        }

        internal static bool IsFilled(ZDOID id)
        {
            ZDO zdo = id != ZDOID.None && ZDOMan.instance != null ? ZDOMan.instance.GetZDO(id) : null;
            return zdo != null && zdo.GetBool(FilledKey, false);
        }

        private static ZDO TakeOwnership(ZDOID id)
        {
            if (id == ZDOID.None || ZNetScene.instance == null || ZDOMan.instance == null) { return null; }
            GameObject go = ZNetScene.instance.FindInstance(id);
            ZNetView view = go != null ? go.GetComponent<ZNetView>() : null;
            if (view != null && view.IsValid())
            {
                if (!view.IsOwner()) { view.ClaimOwnership(); }
                return view.GetZDO();
            }
            ZDO zdo = ZDOMan.instance.GetZDO(id);
            if (zdo != null) { zdo.SetOwner(ZDOMan.GetSessionID()); }
            return zdo;
        }

        internal static void Remove(ZDOID id)
        {
            if (id == ZDOID.None || ZNetScene.instance == null || ZDOMan.instance == null) { return; }
            GameObject go = ZNetScene.instance.FindInstance(id);
            if (go != null)
            {
                ZNetView view = go.GetComponent<ZNetView>();
                if (view != null && view.IsValid() && !view.IsOwner()) { view.ClaimOwnership(); }
                ZNetScene.instance.Destroy(go);
                return;
            }
            ZDO zdo = ZDOMan.instance.GetZDO(id);
            if (zdo != null)
            {
                zdo.SetOwner(ZDOMan.GetSessionID());
                ZDOMan.instance.DestroyZDO(zdo);
            }
        }
    }

    internal class SkyPieceView : MonoBehaviour
    {
        private const float FadeSeconds = 1.5f;
        private const float CheckSeconds = 0.25f;

        private static readonly List<SkyPieceView> active = new List<SkyPieceView>();

        private ZNetView view;
        private readonly Dictionary<Renderer, Material[]> own = new Dictionary<Renderer, Material[]>();
        private readonly List<Collider> colliders = new List<Collider>();
        private Material ghost;
        private bool shownFilled;
        private bool fading;

        private void Awake()
        {
            view = GetComponent<ZNetView>();
            foreach (Renderer r in GetComponentsInChildren<Renderer>(true))
            {
                if (r is ParticleSystemRenderer) { continue; }
                own[r] = r.sharedMaterials;
            }
            colliders.AddRange(GetComponentsInChildren<Collider>(true));
            active.Add(this);
        }

        private void Start()
        {
            if (view == null || !view.IsValid()) { return; }
            if (Filled) { ShowSolid(); }
            else { ShowGhost(Alpha); }
            InvokeRepeating(nameof(Check), CheckSeconds, CheckSeconds);
        }

        private void OnDestroy()
        {
            active.Remove(this);
            if (ghost != null) { Destroy(ghost); }
        }

        private bool Filled { get { return view != null && view.IsValid() && view.GetZDO().GetBool(SkyRewards.FilledKey, true); } }

        private float Alpha { get { return view != null && view.IsValid() ? view.GetZDO().GetFloat(SkyRewards.AlphaKey, 0.2f) : 0.2f; } }

        internal ZDOID Group { get { return view != null && view.IsValid() ? view.GetZDO().GetZDOID(SkyRewards.GroupKey) : ZDOID.None; } }

        private void Check()
        {
            if (!shownFilled && !fading && Filled) { StartCoroutine(FadeIn()); }
        }

        private Material Ghost(float alpha)
        {
            if (ghost == null)
            {
                Shader shader = Shader.Find("Sprites/Default");
                if (shader == null) { return null; }
                ghost = new Material(shader) { name = "VE_sky_ghost", mainTexture = null };
            }
            ghost.color = new Color(0.3f, 0.5f, 0.9f, alpha);
            return ghost;
        }

        private void ShowGhost(float alpha)
        {
            Material m = Ghost(alpha);
            if (m == null) { return; }
            foreach (KeyValuePair<Renderer, Material[]> kvp in own)
            {
                if (kvp.Key == null) { continue; }
                kvp.Key.sharedMaterials = Enumerable.Repeat(m, Mathf.Max(1, kvp.Value.Length)).ToArray();
                kvp.Key.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            foreach (Collider c in colliders) { if (c != null) { c.enabled = false; } }
            shownFilled = false;
        }

        private void ShowSolid()
        {
            foreach (KeyValuePair<Renderer, Material[]> kvp in own)
            {
                if (kvp.Key == null) { continue; }
                kvp.Key.sharedMaterials = kvp.Value;
                kvp.Key.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            }
            foreach (Collider c in colliders) { if (c != null) { c.enabled = true; } }
            shownFilled = true;
        }

        private IEnumerator FadeIn()
        {
            fading = true;
            float from = Alpha;
            for (float t = 0f; t < FadeSeconds; t += Time.deltaTime)
            {
                ShowGhost(Mathf.Lerp(from, 1f, t / FadeSeconds));
                yield return null;
            }
            ShowSolid();
            fading = false;
        }

        [HarmonyPatch(typeof(Destructible), "RPC_Damage")]
        internal static class BreakTogether
        {
            [HarmonyPrefix]
            private static void Prefix(Destructible __instance, out ZDOID __state)
            {
                SkyPieceView piece = __instance != null ? __instance.GetComponent<SkyPieceView>() : null;
                __state = piece != null ? piece.Group : ZDOID.None;
            }

            [HarmonyPostfix]
            private static void Postfix(Destructible __instance, HitData hit, ZDOID __state)
            {
                ZDOID group = __state;
                if (__instance == null || hit == null || hit.m_attacker == ZDOID.None || group == ZDOID.None) { return; }
                SkyPieceView piece = __instance.GetComponent<SkyPieceView>();
                if (piece == null || !piece.shownFilled) { return; }

                foreach (SkyPieceView other in active.ToList())
                {
                    if (other == null || other == piece || !other.shownFilled || other.Group != group) { continue; }
                    Destructible d = other.GetComponent<Destructible>();
                    if (d == null) { continue; }
                    HitData shared = hit.Clone();
                    shared.m_attacker = ZDOID.None;
                    shared.m_point = other.transform.position;
                    d.Damage(shared);
                }
            }
        }
    }
}
