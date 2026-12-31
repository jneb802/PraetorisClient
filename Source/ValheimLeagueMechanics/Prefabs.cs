#nullable disable
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Jotunn.Entities;
using Jotunn.Managers;
using UnityEngine;

namespace ValheimEncounters
{
    internal static class EncounterPrefab
    {
        internal const string Name = "VE_EncounterStone";
        private const string BaseName = "Runestone_Meadows";
        private const float Scale = 0.75f;

        internal static GameObject Prefab { get; private set; }
        internal static int Hash { get { return Name.GetStableHashCode(); } }

        internal static void Create()
        {
            PrefabManager.OnVanillaPrefabsAvailable -= Create;

            GameObject clone = PrefabManager.Instance.CreateClonedPrefab(Name, BaseName);
            if (clone == null)
            {
                Jotunn.Logger.LogWarning("Could not clone " + BaseName);
                return;
            }

            clone.transform.localScale = Vector3.one * Scale;
            Strip(clone);
            ZNetView view = clone.AddComponent<ZNetView>();
            view.m_persistent = true;
            clone.AddComponent<EncounterStone>();

            PrefabManager.Instance.AddPrefab(new CustomPrefab(clone, false));
            Prefab = clone;

            CreateFire();
            CreateRewardTree();
            CreateArenaTrees();
            SapRoots.CreatePrefabs();
            MistClearing.CreatePrefab();
            SkyRewards.CreatePrefabs();
            CreateResourceRewards();

            RewardDropsConfig.Load(EncounterDefinitions.All.SelectMany(d => d.Resources)
                .SelectMany(r => new[] { r.DamagedPrefab, r.FullPrefab }).Concat(SkyRewards.PrefabNames())
                .Concat(new[] { RewardTreeName }).Distinct());
        }

        private static void CreateResourceRewards()
        {
            foreach (ResourceReward reward in EncounterDefinitions.All.SelectMany(d => d.Resources)
                         .Where(r => r != null && !string.IsNullOrEmpty(r.BasePrefab))
                         .GroupBy(r => r.BasePrefab).Select(g => g.First()))
            {
                CreateResourceReward(reward);
            }
        }

        private static void CreateResourceReward(ResourceReward reward)
        {
            GameObject source = PrefabManager.Instance.GetPrefab(reward.BasePrefab);
            GameObject item = PrefabManager.Instance.GetPrefab(reward.Item);
            if (source == null || item == null)
            {
                Jotunn.Logger.LogWarning($"Resource reward {reward.BasePrefab}/{reward.Item} not found");
                return;
            }

            int full = reward.FullAmount > 0 ? reward.FullAmount : Mathf.Max(1, Mathf.RoundToInt(VanillaYield(source, item) * reward.SizeScale));
            int damagedMin = Mathf.Max(1, Mathf.RoundToInt(full * reward.DamagedMin));
            int damagedMax = Mathf.Max(damagedMin, Mathf.RoundToInt(full * reward.DamagedMax));

            MakeResource(reward, reward.DamagedPrefab, damaged: true, damagedMin, damagedMax, item);
            MakeResource(reward, reward.FullPrefab, damaged: false, full, full, item);
        }

        internal const float RewardNodeHealth = 100f;

        private static void MakeResource(ResourceReward reward, string name, bool damaged, int min, int max, GameObject item)
        {
            MineRock chunkRock = reward.IsChunk ? PrefabManager.Instance.GetPrefab(reward.BasePrefab).GetComponentInChildren<MineRock>(true) : null;
            if (reward.IsChunk && (chunkRock == null || Chunks(chunkRock).Count == 0))
            {
                Jotunn.Logger.LogWarning($"{name}: {reward.BasePrefab} has no MineRock chunks");
                return;
            }
            GameObject copy = chunkRock != null ? ChunkCopy(name, Chunks(chunkRock)[0]) : PrefabManager.Instance.CreateClonedPrefab(name, reward.BasePrefab);
            if (copy == null) { return; }

            float health = 100f;
            int toolTier = 0;
            HitData.DamageModifiers damages = new HitData.DamageModifiers();
            EffectList hit = new EffectList();
            EffectList destroyed = new EffectList();

            WearNTear wear = copy.GetComponent<WearNTear>();
            MineRock rock = chunkRock != null ? chunkRock : copy.GetComponent<MineRock>();
            if (wear != null) { health = wear.m_health; damages = wear.m_damages; hit = wear.m_hitEffect; destroyed = wear.m_destroyedEffect; }
            if (rock != null)
            {
                int chunks = Chunks(rock).Count;
                health = rock.m_health * Mathf.Max(1, damaged ? chunks / 2 : chunks);
                toolTier = rock.m_minToolTier; damages = rock.m_damageModifiers; hit = rock.m_hitEffect; destroyed = rock.m_destroyedEffect;
            }

            GameObject rock5Source = FracturedSource(copy);
            MineRock5 rock5 = rock5Source != null ? rock5Source.GetComponent<MineRock5>() : null;
            if (rock5 != null)
            {
                int areas = rock5Source.GetComponentsInChildren<Collider>(true).Length;
                health = rock5.m_health * Mathf.Max(1, damaged ? areas / 2 : areas);
                toolTier = rock5.m_minToolTier; damages = rock5.m_damageModifiers; hit = rock5.m_hitEffect; destroyed = rock5.m_destroyedEffect;
            }
            Destructible vanillaDestructible = copy.GetComponent<Destructible>();
            if (wear == null && rock == null && rock5 == null && vanillaDestructible != null)
            {
                health = vanillaDestructible.m_health; toolTier = vanillaDestructible.m_minToolTier; damages = vanillaDestructible.m_damages;
                hit = vanillaDestructible.m_hitEffect; destroyed = vanillaDestructible.m_destroyedEffect;
                if (damaged) { health *= 0.5f; }
            }
            if (rock5 != null && vanillaDestructible != null) { toolTier = Mathf.Max(toolTier, vanillaDestructible.m_minToolTier); }

            health = RewardNodeHealth;

            if (string.Equals(reward.DamagedLook, "Partial", System.StringComparison.OrdinalIgnoreCase)) { PartialLook(copy, rock, damaged); }
            else { WornLook(copy, damaged, reward.Flip); }

            foreach (WearNTear w in copy.GetComponentsInChildren<WearNTear>(true)) { Object.DestroyImmediate(w); }
            foreach (Piece p in copy.GetComponentsInChildren<Piece>(true)) { Object.DestroyImmediate(p); }
            foreach (MineRock m in copy.GetComponentsInChildren<MineRock>(true)) { Object.DestroyImmediate(m); }
            foreach (MineRock5 m in copy.GetComponentsInChildren<MineRock5>(true)) { Object.DestroyImmediate(m); }
            foreach (DropOnDestroyed d in copy.GetComponentsInChildren<DropOnDestroyed>(true)) { Object.DestroyImmediate(d); }
            foreach (Destructible d in copy.GetComponentsInChildren<Destructible>(true)) { Object.DestroyImmediate(d); }
            foreach (StaticPhysics s in copy.GetComponentsInChildren<StaticPhysics>(true)) { Object.DestroyImmediate(s); }

            Destructible destructible = copy.AddComponent<Destructible>();
            destructible.m_destructibleType = DestructibleType.Default;
            destructible.m_health = health > 0f ? health : 100f;
            destructible.m_minToolTier = toolTier;
            destructible.m_minDamageTreshold = 0f;
            destructible.m_damages = damages;
            destructible.m_hitEffect = hit;
            destructible.m_destroyedEffect = destroyed;

            copy.AddComponent<DropOnDestroyed>().m_dropWhenDestroyed = ExactDrops(item, min, max);
            if (!damaged && reward.FullBonus != null && reward.FullBonus.Count > 0) { AddBonusDrop(copy, reward.FullBonus); }
            copy.transform.localScale *= reward.SizeScale * (damaged && reward.DamagedScale > 0f ? reward.DamagedScale : 1f);
            if (reward.IsChunk) { RewardPiles.NoteSize(copy); }
            PrefabManager.Instance.AddPrefab(new CustomPrefab(copy, false));
            Jotunn.Logger.LogInfo($"{name}: {destructible.m_health} hp, tool tier {toolTier}, drops {min}-{max} {item.name}");
        }

        private static GameObject ChunkCopy(string name, Collider chunk)
        {
            GameObject copy = PrefabManager.Instance.CreateClonedPrefab(name, chunk.gameObject);
            if (copy == null) { return null; }
            copy.transform.localPosition = Vector3.zero;
            copy.transform.localScale = chunk.transform.lossyScale;
            ZNetView view = copy.AddComponent<ZNetView>();
            view.m_persistent = true;
            view.m_type = ZDO.ObjectType.Solid;
            return copy;
        }

        private static void AddBonusDrop(GameObject copy, List<string> items)
        {
            DropTable table = new DropTable { m_dropChance = 1f, m_dropMin = 1, m_dropMax = 1 };
            foreach (string name in items)
            {
                GameObject item = PrefabManager.Instance.GetPrefab(name);
                if (item == null) { Jotunn.Logger.LogWarning($"{copy.name}: unknown bonus item {name}"); continue; }
                table.m_drops.Add(new DropTable.DropData { m_item = item, m_stackMin = 1, m_stackMax = 1, m_weight = 1f, m_dontScale = true });
            }
            copy.AddComponent<DropOnDestroyed>().m_dropWhenDestroyed = table;
        }

        private static List<Collider> Chunks(MineRock rock)
        {
            GameObject root = rock.m_areaRoot != null ? rock.m_areaRoot : rock.gameObject;
            return root.GetComponentsInChildren<Collider>(true).ToList();
        }

        private static float VanillaYield(GameObject source, GameObject item)
        {
            MineRock rock = source.GetComponent<MineRock>();
            if (rock != null)
            {
                return ExpectedAmount(rock.m_dropItems, item) * Mathf.Max(1, Chunks(rock).Count);
            }
            GameObject rock5Source = FracturedSource(source);
            MineRock5 rock5 = rock5Source != null ? rock5Source.GetComponent<MineRock5>() : null;
            if (rock5 != null)
            {
                return ExpectedAmount(rock5.m_dropItems, item) * Mathf.Max(1, rock5Source.GetComponentsInChildren<Collider>(true).Length);
            }
            Piece piece = source.GetComponent<Piece>();
            if (piece != null && piece.m_resources != null)
            {
                return piece.m_resources.Where(r => r.m_resItem != null && r.m_resItem.gameObject.name == item.name).Sum(r => r.m_amount);
            }
            DropOnDestroyed drops = source.GetComponent<DropOnDestroyed>();
            return drops != null ? ExpectedAmount(drops.m_dropWhenDestroyed, item) : 1f;
        }

        private static GameObject FracturedSource(GameObject go)
        {
            if (go.GetComponent<MineRock5>() != null) { return go; }
            Destructible destructible = go.GetComponent<Destructible>();
            GameObject spawned = destructible != null ? destructible.m_spawnWhenDestroyed : null;
            return spawned != null && spawned.GetComponent<MineRock5>() != null ? spawned : null;
        }

        private static float ExpectedAmount(DropTable table, GameObject item)
        {
            if (table == null || table.m_drops == null || table.m_drops.Count == 0) { return 0f; }
            float totalWeight = table.m_drops.Sum(d => d.m_weight);
            float picks = table.m_oneOfEach ? 1f : (table.m_dropMin + table.m_dropMax) * 0.5f;
            float sum = 0f;
            foreach (DropTable.DropData drop in table.m_drops)
            {
                if (drop.m_item == null || drop.m_item.name != item.name) { continue; }
                float share = table.m_oneOfEach ? 1f : (totalWeight > 0f ? drop.m_weight / totalWeight : 0f);
                sum += picks * share * (drop.m_stackMin + drop.m_stackMax) * 0.5f;
            }
            return sum * table.m_dropChance;
        }

        internal static DropTable ExactDrops(GameObject item, int min, int max)
        {
            int stack = item != null ? Mathf.Max(1, item.GetComponent<ItemDrop>().m_itemData.m_shared.m_maxStackSize) : max;
            List<DropTable.DropData> entries = new List<DropTable.DropData>();

            int fullStacks = Mathf.Max(0, (min - 1) / stack);
            for (int i = 0; i < fullStacks; i++)
            {
                entries.Add(new DropTable.DropData { m_item = item, m_stackMin = stack, m_stackMax = stack, m_weight = 1f, m_dontScale = true });
            }
            int restMin = min - fullStacks * stack;
            int restMax = Mathf.Min(stack, max - fullStacks * stack);
            if (restMax > restMin) { restMax++; }
            entries.Add(new DropTable.DropData { m_item = item, m_stackMin = restMin, m_stackMax = restMax, m_weight = 1f, m_dontScale = true });
            if (max - fullStacks * stack > stack)
            {
                Jotunn.Logger.LogWarning($"ExactDrops: {min}..{max} of {item?.name} spans more than one extra stack; capped at {fullStacks * stack + stack}");
            }

            return new DropTable
            {
                m_dropChance = 1f,
                m_oneOfEach = true,
                m_dropMin = entries.Count,
                m_dropMax = entries.Count,
                m_drops = entries
            };
        }

        internal const string ArenaTreePrefix = "VE_Arena_";

        private const float ArenaTreeWoodShare = 0.5f;

        private static void CreateArenaTrees()
        {
            foreach (EncounterDefinition def in EncounterDefinitions.All.Where(d => d.ArenaTrees != null))
            {
                foreach (string name in def.ArenaTrees)
                {
                    if (PrefabManager.Instance.GetPrefab(ArenaTreePrefix + name) != null) { continue; }

                    GameObject tree = PrefabManager.Instance.CreateClonedPrefab(ArenaTreePrefix + name, name);
                    if (tree == null)
                    {
                        Jotunn.Logger.LogWarning("Could not clone arena tree " + name);
                        continue;
                    }

                    foreach (StaticPhysics physics in tree.GetComponentsInChildren<StaticPhysics>(true)) { Object.DestroyImmediate(physics); }
                    HalfWood(tree);

                    tree.transform.localScale *= def.ArenaTreeScale > 0f ? def.ArenaTreeScale : 1f;
                    if (def.ArenaTreeTint != null && def.ArenaTreeTint.Count >= 3)
                    {
                        Recolor(tree, new Color(def.ArenaTreeTint[0], def.ArenaTreeTint[1], def.ArenaTreeTint[2], 1f), null);
                    }
                    tree.AddComponent<ArenaPiece>();
                    SapRoots.Setup(tree, def.SapFillSeconds);
                    Effects.RegisterFellEffects(tree);

                    PrefabManager.Instance.AddPrefab(new CustomPrefab(tree, false));
                }
            }
        }

        private static void HalfWood(GameObject tree)
        {
            TreeBase treeBase = tree.GetComponent<TreeBase>();
            TreeLog log = treeBase != null && treeBase.m_logPrefab != null ? treeBase.m_logPrefab.GetComponent<TreeLog>() : null;
            if (log == null) { return; }

            Dictionary<GameObject, float> expected = new Dictionary<GameObject, float>();
            AddLogYield(log, 1f, expected, 0);

            List<DropTable.DropData> entries = new List<DropTable.DropData>();
            List<string> summary = new List<string>();
            foreach (KeyValuePair<GameObject, float> item in expected)
            {
                float share = item.Value * ArenaTreeWoodShare;
                int min = Mathf.Max(1, Mathf.RoundToInt(share * 0.8f));
                int max = Mathf.Max(min, Mathf.RoundToInt(share * 1.2f));
                entries.AddRange(ExactDrops(item.Key, min, max).m_drops);
                summary.Add($"{min}-{max} {item.Key.name}");
            }
            treeBase.m_dropWhenDestroyed = new DropTable
            {
                m_dropChance = 1f, m_oneOfEach = true, m_dropMin = entries.Count, m_dropMax = entries.Count, m_drops = entries
            };
            Jotunn.Logger.LogInfo($"{tree.name}: no log, drops {string.Join(", ", summary)}");
        }

        private static void AddLogYield(TreeLog log, float count, Dictionary<GameObject, float> expected, int depth)
        {
            if (log == null || depth > 4) { return; }
            DropTable table = log.m_dropWhenDestroyed;
            if (table != null && table.m_drops != null && table.m_drops.Count > 0)
            {
                float totalWeight = table.m_drops.Sum(d => d.m_weight);
                float rolls = (table.m_dropMin + table.m_dropMax) / 2f;
                foreach (DropTable.DropData drop in table.m_drops)
                {
                    if (drop.m_item == null) { continue; }
                    float times = table.m_oneOfEach ? 1f : (totalWeight > 0f ? rolls * drop.m_weight / totalWeight : 0f);
                    float amount = count * table.m_dropChance * times * (drop.m_stackMin + drop.m_stackMax) / 2f;
                    float sofar;
                    expected.TryGetValue(drop.m_item, out sofar);
                    expected[drop.m_item] = sofar + amount;
                }
            }
            TreeLog sub = log.m_subLogPrefab != null ? log.m_subLogPrefab.GetComponent<TreeLog>() : null;
            int points = log.m_subLogPoints != null ? log.m_subLogPoints.Length : 0;
            if (sub != null && points > 0) { AddLogYield(sub, count * points, expected, depth + 1); }
        }

        internal static GameObject ArenaTree(string name)
        {
            if (ZNetScene.instance == null) { return null; }
            GameObject copy = ZNetScene.instance.GetPrefab(ArenaTreePrefix + name);
            return copy != null ? copy : ZNetScene.instance.GetPrefab(name);
        }

        internal const string RewardTreeName = "VE_DesiccatedBirch";
        private const string RewardTreeBase = "Birch1";
        private static readonly Color Withered = new Color(0.55f, 0.48f, 0.40f, 1f);
        private const float RewardTreeScale = 0.5f;

        internal static GameObject RewardTreePrefab { get; private set; }
        internal static int RewardTreeHash { get { return RewardTreeName.GetStableHashCode(); } }

        private static readonly (string Item, int Min, int Max)[] RewardDrops =
        {
            ("FineWood", 20, 30)
        };

        private static void CreateRewardTree()
        {
            GameObject tree = PrefabManager.Instance.CreateClonedPrefab(RewardTreeName, RewardTreeBase);
            if (tree == null)
            {
                Jotunn.Logger.LogWarning("Could not clone " + RewardTreeBase);
                return;
            }

            TreeBase treeBase = tree.GetComponent<TreeBase>();
            EffectList hitEffect = treeBase != null ? treeBase.m_hitEffect : new EffectList();
            EffectList destroyedEffect = treeBase != null ? treeBase.m_destroyedEffect : new EffectList();
            if (treeBase != null) { Object.DestroyImmediate(treeBase); }

            Destructible destructible = tree.AddComponent<Destructible>();
            destructible.m_destructibleType = DestructibleType.Tree;
            destructible.m_health = 100f;
            destructible.m_minToolTier = 0;
            destructible.m_hitEffect = hitEffect;
            destructible.m_destroyedEffect = destroyedEffect;
            destructible.m_damages.m_chop = HitData.DamageModifier.Normal;
            destructible.m_damages.m_pickaxe = HitData.DamageModifier.Normal;

            DropOnDestroyed drops = tree.AddComponent<DropOnDestroyed>();
            drops.m_dropWhenDestroyed = new DropTable
            {
                m_dropChance = 1f,
                m_oneOfEach = true,
                m_dropMin = RewardDrops.Length,
                m_dropMax = RewardDrops.Length,
                m_drops = new List<DropTable.DropData>()
            };
            foreach ((string item, int min, int max) in RewardDrops)
            {
                GameObject prefab = PrefabManager.Instance.GetPrefab(item);
                if (prefab == null) { Jotunn.Logger.LogWarning($"{RewardTreeName}: drop item {item} not found"); continue; }
                drops.m_dropWhenDestroyed.m_drops.Add(new DropTable.DropData { m_item = prefab, m_stackMin = min, m_stackMax = max, m_weight = 1f });
            }

            Wither(tree);
            tree.transform.localScale *= RewardTreeScale;
            tree.AddComponent<RewardTree>();

            PrefabManager.Instance.AddPrefab(new CustomPrefab(tree, false));
            RewardTreePrefab = tree;
        }

        internal const string FireName = "VE_GroveFire";
        private const string FireBaseName = "fire_pit";

        internal static GameObject FirePrefab { get; private set; }
        internal static int FireHash { get { return FireName.GetStableHashCode(); } }

        private static void CreateFire()
        {
            GameObject fire = PrefabManager.Instance.CreateClonedPrefab(FireName, FireBaseName);
            if (fire == null)
            {
                Jotunn.Logger.LogWarning("Could not clone " + FireBaseName);
                return;
            }

            Fireplace fireplace = fire.GetComponent<Fireplace>();
            if (fireplace != null)
            {
                fireplace.m_infiniteFuel = true;
                fireplace.m_canTurnOff = false;
                fireplace.m_canRefill = false;
                fireplace.m_disableCoverCheck = true;
                fireplace.m_checkWaterLevel = false;
                fireplace.m_startFuel = fireplace.m_maxFuel;
            }

            foreach (WearNTear wear in fire.GetComponentsInChildren<WearNTear>(true)) { Object.DestroyImmediate(wear); }
            Piece piece = fire.GetComponent<Piece>();
            if (piece != null) { piece.m_canBeRemoved = false; }

            fire.AddComponent<GroveFire>();
            fire.AddComponent<ArenaPiece>();

            PrefabManager.Instance.AddPrefab(new CustomPrefab(fire, false));
            FirePrefab = fire;
        }

        private static void WornLook(GameObject copy, bool damaged, bool flip)
        {
            foreach (Transform child in copy.transform.Cast<Transform>().ToList())
            {
                Transform worn = copy.transform.Find(child.name + "_worn");
                if (worn == null) { continue; }
                child.gameObject.SetActive(!damaged);
                worn.gameObject.SetActive(damaged);
                if (flip) { Flip(damaged ? worn : child); }
            }
        }

        private static void PartialLook(GameObject copy, MineRock rock, bool damaged)
        {
            if (rock == null) { return; }
            if (rock.m_baseModel != null) { rock.m_baseModel.SetActive(!damaged); }
            if (rock.m_areaRoot != null) { rock.m_areaRoot.SetActive(damaged || rock.m_baseModel == null); }
            if (!damaged) { return; }

            int i = 0;
            foreach (Collider chunk in Chunks(rock))
            {
                if (i++ % 2 == 1) { chunk.gameObject.SetActive(false); }
            }
        }

        private static void Flip(Transform model)
        {
            if (model == null) { return; }
            MeshFilter mesh = model.GetComponent<MeshFilter>();
            float lift = 0f;
            if (mesh != null && mesh.sharedMesh != null)
            {
                Bounds b = mesh.sharedMesh.bounds;
                lift = (b.min.y + b.max.y) * model.localScale.y;
            }
            model.localRotation = Quaternion.Euler(180f, 0f, 0f) * model.localRotation;
            model.localPosition += Vector3.up * lift;
        }

        private static void Wither(GameObject go)
        {
            Recolor(go, Withered, new Color(0.55f, 0.40f, 0.22f, 1f));
        }

        private static readonly string[] ColorProperties = { "_Color", "_BaseColor", "_TintColor" };

        private static void Recolor(GameObject go, Color? barkTint, Color? leafTint)
        {
            foreach (Renderer renderer in go.GetComponentsInChildren<Renderer>(true))
            {
                Material[] shared = renderer.sharedMaterials;
                Material[] tinted = new Material[shared.Length];
                for (int i = 0; i < shared.Length; i++)
                {
                    tinted[i] = shared[i];
                    if (shared[i] == null) { continue; }

                    bool leaf = shared[i].name.ToLowerInvariant().Contains("leaf");
                    Color? tint = leaf ? leafTint : barkTint;
                    string property = ColorProperties.FirstOrDefault(p => shared[i].HasProperty(p));
                    Jotunn.Logger.LogInfo($"{go.name}: '{renderer.name}' slot {i} '{shared[i].name}' shader '{shared[i].shader?.name}' " +
                                          $"{(leaf ? "leaf" : "bark")} color={property ?? "none"}{(tint.HasValue && property != null ? " tinted" : "")}");
                    if (!tint.HasValue || property == null) { continue; }

                    tinted[i] = new Material(shared[i]);
                    tinted[i].SetColor(property, shared[i].GetColor(property) * tint.Value);
                }
                renderer.sharedMaterials = tinted;
            }
        }

        private static void Strip(GameObject go)
        {
            foreach (Component c in go.GetComponentsInChildren<Component>(true))
            {
                if (c is Transform || c is MeshFilter || c is MeshRenderer || c is Collider || c is LODGroup || c is Light) { continue; }
                Object.DestroyImmediate(c);
            }
        }
    }

    internal static class TrunkMeshes
    {
        private const float SliceLow = 0.08f;
        private const float SliceHigh = 0.18f;
        private const float RadiusPercentile = 0.25f;
        private const float RadiusPadding = 1.6f;
        private const float MaxRadiusOfHeight = 0.05f;

        private static readonly Dictionary<Mesh, Mesh> cache = new Dictionary<Mesh, Mesh>();

        internal class Stats
        {
            internal bool Readable;
            internal int Kept;
            internal int Total;
            internal float Radius;
            internal float Height;
        }

        internal static Mesh Get(Mesh mesh)
        {
            if (mesh == null) { return null; }
            if (cache.TryGetValue(mesh, out Mesh cached)) { return cached; }
            Mesh trunk = Build(mesh, out Stats s);
            cache[mesh] = trunk;
            Jotunn.Logger.LogInfo(s.Readable
                ? $"Trunk mesh for '{mesh.name}': kept {s.Kept}/{s.Total} triangles, trunk radius {s.Radius:0.00} of height {s.Height:0.00}"
                : $"Trunk mesh for '{mesh.name}': mesh is not readable, its foliage cannot be hidden");
            return trunk;
        }

        private static Mesh Build(Mesh mesh, out Stats s)
        {
            s = new Stats { Readable = mesh.isReadable };
            if (!mesh.isReadable) { return null; }

            Vector3[] v = mesh.vertices;
            if (v.Length == 0) { return null; }
            float minY = v.Min(p => p.y);
            float maxY = v.Max(p => p.y);
            float height = maxY - minY;
            s.Height = height;
            if (height <= 0.01f) { return null; }

            float low = minY + height * SliceLow;
            float high = minY + height * SliceHigh;
            List<Vector3> slice = v.Where(p => p.y >= low && p.y <= high).ToList();
            if (slice.Count < 3) { slice = v.Where(p => p.y <= high).ToList(); }
            if (slice.Count < 3) { return null; }

            float cx = Median(slice.Select(p => p.x));
            float cz = Median(slice.Select(p => p.z));
            List<float> dist = slice.Select(p => Flat(p, cx, cz)).OrderBy(d => d).ToList();
            float radius = dist[Mathf.Clamp((int)(dist.Count * RadiusPercentile), 0, dist.Count - 1)] * RadiusPadding;
            radius = Mathf.Min(radius, height * MaxRadiusOfHeight);
            s.Radius = radius;
            if (radius <= 0f) { return null; }

            bool[] inside = v.Select(p => Flat(p, cx, cz) <= radius).ToArray();

            Mesh copy = Object.Instantiate(mesh);
            copy.name = mesh.name + "_VE_trunk";
            for (int sub = 0; sub < mesh.subMeshCount; sub++)
            {
                int[] tris = mesh.GetTriangles(sub);
                List<int> kept = new List<int>(tris.Length);
                for (int i = 0; i + 2 < tris.Length; i += 3)
                {
                    s.Total++;
                    if (inside[tris[i]] && inside[tris[i + 1]] && inside[tris[i + 2]])
                    {
                        kept.Add(tris[i]); kept.Add(tris[i + 1]); kept.Add(tris[i + 2]);
                        s.Kept++;
                    }
                }
                copy.SetTriangles(kept, sub, false);
            }
            copy.bounds = mesh.bounds;
            return copy;
        }

        private static float Flat(Vector3 p, float cx, float cz)
        {
            float dx = p.x - cx, dz = p.z - cz;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        private static float Median(IEnumerable<float> values)
        {
            List<float> sorted = values.OrderBy(x => x).ToList();
            return sorted[sorted.Count / 2];
        }
    }

    internal static class TreeSeeThrough
    {
        private const float SeeThroughCameraMargin = 4f;

        private static readonly string[] FoliageWords = { "leaf", "leaves", "branch", "needle", "foliage" };
        private static readonly string[] KeepWholeTrees = { "FirTree" };
        private static Material clearMaterial;

        private static bool IsFoliage(Material m)
        {
            if (m == null) { return false; }
            string n = m.name.ToLowerInvariant();
            foreach (string w in FoliageWords) { if (n.Contains(w)) { return true; } }
            return false;
        }

        internal static bool KeepWhole(GameObject tree)
        {
            string name = Utils.GetPrefabName(tree);
            foreach (string keep in KeepWholeTrees) { if (name.EndsWith(keep, System.StringComparison.OrdinalIgnoreCase)) { return true; } }
            return false;
        }

        private static Material ClearMaterial()
        {
            if (clearMaterial == null)
            {
                Shader shader = Shader.Find("Sprites/Default");
                if (shader != null) { clearMaterial = new Material(shader) { name = "VE_ClearFoliage", color = new Color(1f, 1f, 1f, 0f) }; }
            }
            return clearMaterial;
        }

        internal static IEnumerator SeeThroughWhileInside(List<Renderer> renderers, HashSet<Renderer> keepWhole, Vector3 center, float radius)
        {
            Material clear = ClearMaterial();
            Dictionary<Renderer, Material[]> original = new Dictionary<Renderer, Material[]>();
            Dictionary<Renderer, Material[]> see = new Dictionary<Renderer, Material[]>();
            List<Renderer> particles = new List<Renderer>();
            Dictionary<MeshFilter, Mesh> ownMesh = new Dictionary<MeshFilter, Mesh>();
            Dictionary<MeshFilter, Mesh> trunkMesh = new Dictionary<MeshFilter, Mesh>();
            foreach (Renderer r in renderers)
            {
                if (r == null || keepWhole.Contains(r)) { continue; }
                if (r is ParticleSystemRenderer) { particles.Add(r); continue; }
                if (clear == null) { continue; }
                Material[] mats = r.sharedMaterials;
                if (!mats.Any(IsFoliage))
                {
                    MeshFilter mf = r is MeshRenderer ? r.GetComponent<MeshFilter>() : null;
                    Mesh trunk = mf != null ? TrunkMeshes.Get(mf.sharedMesh) : null;
                    if (trunk != null) { ownMesh[mf] = mf.sharedMesh; trunkMesh[mf] = trunk; }
                    continue;
                }
                original[r] = mats;
                see[r] = mats.Select(m => IsFoliage(m) ? clear : m).ToArray();
            }
            if (original.Count == 0 && particles.Count == 0 && ownMesh.Count == 0) { yield break; }

            bool hidden = false;
            while (renderers.Exists(r => r != null))
            {
                bool inside = false;
                Transform cam = GameCamera.instance != null ? GameCamera.instance.transform : null;
                if (cam != null && Flat(cam.position - center).magnitude <= radius + SeeThroughCameraMargin) { inside = true; }
                Player player = Player.m_localPlayer;
                if (player != null && Flat(player.transform.position - center).magnitude <= radius) { inside = true; }

                if (inside != hidden)
                {
                    hidden = inside;
                    foreach (KeyValuePair<Renderer, Material[]> kvp in original)
                    {
                        if (kvp.Key != null) { kvp.Key.sharedMaterials = hidden ? see[kvp.Key] : kvp.Value; }
                    }
                    foreach (Renderer r in particles) { if (r != null) { r.enabled = !hidden; } }
                    foreach (KeyValuePair<MeshFilter, Mesh> kvp in ownMesh)
                    {
                        if (kvp.Key != null) { kvp.Key.sharedMesh = hidden ? trunkMesh[kvp.Key] : kvp.Value; }
                    }
                }
                yield return null;
            }
        }

        private static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }
    }
}
