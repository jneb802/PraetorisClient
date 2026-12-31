#nullable disable
using UnityEngine;

namespace ValheimEncounters
{
    internal class RewardTree : MonoBehaviour
    {
        internal const string TierKey = "VE_tier";

        private void Awake()
        {
            ZNetView view = GetComponent<ZNetView>();
            Destructible destructible = GetComponent<Destructible>();
            if (view == null || view.GetZDO() == null || destructible == null) { return; }

            destructible.m_minToolTier = view.GetZDO().GetInt(TierKey, 0);
        }

        internal static int ToolTierFor(Heightmap.Biome biome)
        {
            Heightmap.Biome[] order =
            {
                Heightmap.Biome.Meadows, Heightmap.Biome.BlackForest, Heightmap.Biome.Swamp, Heightmap.Biome.Mountain,
                Heightmap.Biome.Plains, Heightmap.Biome.Mistlands, Heightmap.Biome.AshLands, Heightmap.Biome.DeepNorth
            };
            int index = System.Array.IndexOf(order, biome);
            return Mathf.Max(0, index - 1);
        }

        internal static ZDOID Spawn(Vector3 position, float sinkDepth)
        {
            GameObject prefab = EncounterPrefab.RewardTreePrefab;
            if (prefab == null) { return ZDOID.None; }

            Heightmap.Biome biome = WorldGenerator.instance != null ? WorldGenerator.instance.GetBiome(position) : Heightmap.Biome.Meadows;
            int tier = ToolTierFor(biome);

            float ground = ZoneSystem.instance != null ? ZoneSystem.instance.GetGroundHeight(position) : position.y;
            GameObject tree = Object.Instantiate(prefab, new Vector3(position.x, ground - sinkDepth, position.z),
                                                 Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));

            ZNetView view = tree.GetComponent<ZNetView>();
            ZDO zdo = view != null ? view.GetZDO() : null;
            if (zdo == null) { return ZDOID.None; }

            zdo.Set(TierKey, tier);
            Destructible destructible = tree.GetComponent<Destructible>();
            if (destructible != null) { destructible.m_minToolTier = tier; }

            Jotunn.Logger.LogInfo($"Reward tree spawned in {biome} with tool tier {tier}");
            return zdo.m_uid;
        }
    }
}
