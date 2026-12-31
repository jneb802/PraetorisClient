#nullable disable
using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using BepInEx;
using UnityEngine;
using ValheimFortress;

namespace ValheimEncounters
{
    [DataContract]
    public class ResourceReward
    {
        [DataMember(Order = 0)] public string BasePrefab { get; set; }
        [DataMember(Order = 1)] public string Item { get; set; }
        [DataMember(Order = 2)] public int FullAmount { get; set; }
        [DataMember(Order = 3)] public float DamagedMin { get; set; }
        [DataMember(Order = 4)] public float DamagedMax { get; set; }
        [DataMember(Order = 5)] public string DamagedLook { get; set; }
        [DataMember(Order = 6)] public bool Flip { get; set; }
        [DataMember(Order = 7)] public float DamagedHealth { get; set; }
        [DataMember(Order = 8)] public float Scale { get; set; }

        [DataMember(Order = 9, EmitDefaultValue = false)] public float DamagedScale { get; set; }
        [DataMember(Order = 10, EmitDefaultValue = false)] public List<string> FullBonus { get; set; }

        internal bool IsChunk { get { return string.Equals(DamagedLook, "Chunk", StringComparison.OrdinalIgnoreCase); } }
        internal float SizeScale { get { return Scale > 0f ? Scale : 1f; } }

        internal string DamagedPrefab { get { return "VE_" + BasePrefab + "_Damaged"; } }
        internal string FullPrefab { get { return "VE_" + BasePrefab + "_Full"; } }

        internal static ResourceReward FlintPile()
        {
            return new ResourceReward { BasePrefab = "flint_pile", Item = "Flint", FullAmount = 50, DamagedMin = 0.1f, DamagedMax = 0.2f, DamagedLook = "Worn", Flip = true, DamagedHealth = 20f };
        }
    }

    [DataContract]
    public class WaveCreature
    {
        [DataMember(Order = 0)] public string Creature { get; set; }
        [DataMember(Order = 1)] public int Amount { get; set; }
        [DataMember(Order = 2, EmitDefaultValue = false)] public int? Stars { get; set; }
        [DataMember(Order = 3, EmitDefaultValue = false)] public int? MinStars { get; set; }
        [DataMember(Order = 4, EmitDefaultValue = false)] public int? MaxStars { get; set; }
        [DataMember(Order = 5, EmitDefaultValue = false)] public float? HealthMultiplier { get; set; }
        [DataMember(Order = 6, EmitDefaultValue = false)] public VFModifierSet Modifiers { get; set; }
    }

    [DataContract]
    public class EncounterWave
    {
        [DataMember(Order = 0)] public float Percent { get; set; }
        [DataMember(Order = 1, EmitDefaultValue = false)] public List<List<WaveCreature>> Options { get; set; }
        [DataMember(Order = 2, EmitDefaultValue = false)] public List<WaveCreature> Always { get; set; }
    }

    [DataContract]
    public class BonusReward
    {
        [DataMember(Order = 0)] public string Item { get; set; }
        [DataMember(Order = 1)] public int Amount { get; set; } = 1;
        [DataMember(Order = 2)] public float Chance { get; set; } = 100f;
        [DataMember(Order = 3)] public bool PerPlayer { get; set; } = true;
        [DataMember(Order = 4, EmitDefaultValue = false)] public Dictionary<string, float> Rarities { get; set; }

        [OnDeserializing] private void OnDeserializing(StreamingContext context) { Amount = 1; Chance = 100f; PerPlayer = true; }

        internal string RollItem()
        {
            if (Rarities == null || Rarities.Count == 0) { return Item; }
            float total = 0f;
            foreach (float weight in Rarities.Values) { total += Mathf.Max(0f, weight); }
            if (total <= 0f) { return null; }
            float roll = UnityEngine.Random.value * total;
            string picked = null;
            foreach (KeyValuePair<string, float> rarity in Rarities)
            {
                if (rarity.Value <= 0f) { continue; }
                picked = rarity.Key;
                roll -= rarity.Value;
                if (roll < 0f) { break; }
            }
            return picked == null ? null : Item.Replace("{Rarity}", picked);
        }
    }

    [DataContract]
    public class SkyArenaSettings
    {
        [DataMember(Order = 0)] public string Room { get; set; }
        [DataMember(Order = 1)] public string DoorLocation { get; set; }
        [DataMember(Order = 2)] public float DoorScale { get; set; }
        [DataMember(Order = 3)] public float DoorDistance { get; set; }
        [DataMember(Order = 4)] public float Height { get; set; }
        [DataMember(Order = 5)] public float OutFailSeconds { get; set; }
        [DataMember(Order = 6, EmitDefaultValue = false)] public Dictionary<string, int> Rewards { get; set; }
        [DataMember(Order = 7, EmitDefaultValue = false)] public List<string> RoomsAbove { get; set; }
        [DataMember(Order = 8)] public float DoorTilt { get; set; }
        [DataMember(Order = 9)] public float Chance { get; set; }
        [DataMember(Order = 10, EmitDefaultValue = false)] public EncounterWave Wave { get; set; }
        [DataMember(Order = 98, EmitDefaultValue = false)] public bool HasRewards { get; set; }
        internal bool PaysRewards => HasRewards;

        public SkyArenaSettings() { SetDefaults(); }
        [OnDeserializing] private void OnDeserializing(StreamingContext context) { SetDefaults(); }

        private void SetDefaults()
        {
            Room = "cave_dome_bottom_lake";
            DoorLocation = "MountainCave02";
            DoorScale = 0.35f;
            DoorTilt = 30f;
            DoorDistance = 7f;
            Height = 4000f;
            OutFailSeconds = 10f;
            Chance = 10f;
        }
    }

    [DataContract]
    public class EncounterDefinition
    {
        [DataMember(Order = 0)] public string Location { get; set; }
        [DataMember(Order = 1)] public string Name { get; set; }

        [DataMember(Order = 2)] public float OffsetRight { get; set; }
        [DataMember(Order = 3)] public float OffsetUp { get; set; }
        [DataMember(Order = 4)] public float OffsetForward { get; set; }

        [DataMember(Order = 5)] public float SpawnRadius { get; set; }
        [DataMember(Order = 6)] public int SpawnPoints { get; set; }

        [DataMember(Order = 14)] public float OutOfArenaFailSeconds { get; set; }
        [DataMember(Order = 7)] public float ArenaRadius { get; set; }
        [DataMember(Order = 8)] public int ArenaTreeCount { get; set; }
        [DataMember(Order = 9)] public List<string> ArenaTrees { get; set; }
        [DataMember(Order = 16)] public float TreeSpacing { get; set; }
        [DataMember(Order = 18)] public float TreeLeanDegrees { get; set; }

        [DataMember(Order = 41)] public float ArenaWaterDepth { get; set; }

        [DataMember(Order = 27)] public float ArenaTreeScale { get; set; }
        [DataMember(Order = 28)] public List<float> ArenaTreeTint { get; set; }

        [DataMember(Order = 29)] public ResourceReward ResourceReward { get; set; }
        [DataMember(Order = 30)] public List<ResourceReward> ResourceRewards { get; set; }

        [DataMember(Order = 31)] public bool RewardTree { get; set; }

        internal List<ResourceReward> Resources
        {
            get
            {
                if (ResourceRewards != null && ResourceRewards.Count > 0) { return ResourceRewards; }
                return ResourceReward != null ? new List<ResourceReward> { ResourceReward } : new List<ResourceReward>();
            }
        }

        [DataMember(Order = 10)] public float RiseSeconds { get; set; }
        [DataMember(Order = 11)] public float SinkSeconds { get; set; }
        [DataMember(Order = 12)] public float SinkDepth { get; set; }

        [DataMember(Order = 43)] public float TreeSinkDepth { get; set; }
        [DataMember(Order = 56)] public float TreeSinkSpeed { get; set; }
        [DataMember(Order = 57)] public List<float> TreeSinkRamps { get; set; }
        [DataMember(Order = 58)] public float TreeSinkFastFactor { get; set; }
        [DataMember(Order = 61)] public float TreeRemoveSeconds { get; set; }

        [DataMember(Order = 62)] public float ArenaNoCollideSeconds { get; set; }

        [DataMember(Order = 63)] public float ArenaLeaveMargin { get; set; }

        [DataMember(Order = 59)] public float FullPileChance { get; set; }

        [DataMember(Order = 60)] public bool ShowAnnouncements { get; set; }

        [DataMember(Order = 44)] public int ArenaRingCount { get; set; }
        [DataMember(Order = 45)] public float ArenaRingStep { get; set; }
        [DataMember(Order = 46)] public float ArenaSpiralSeconds { get; set; }

        [DataMember(Order = 15)] public List<string> SapRootPrefabs { get; set; }
        [DataMember(Order = 21)] public int SapRootCount { get; set; }
        [DataMember(Order = 17)] public float SapRootGapMargin { get; set; }
        [DataMember(Order = 50)] public float SapRootScale { get; set; }
        [DataMember(Order = 47)] public float SapFillSeconds { get; set; }

        [DataMember(Order = 48)] public string Biome { get; set; }

        [DataMember(Order = 49)] public float ClearMistRadius { get; set; }

        [DataMember(Order = 51)] public bool ThresholdPiles { get; set; }

        [DataMember(Order = 79, EmitDefaultValue = false)] public List<float> PilePercents { get; set; }

        [DataMember(Order = 52)] public string ClaimPickable { get; set; }
        [DataMember(Order = 53)] public int ClaimPickableMin { get; set; }
        [DataMember(Order = 54)] public int ClaimPickableMax { get; set; }

        [DataMember(Order = 55)] public SkyReward SkyReward { get; set; }
        [DataMember(Order = 13)] public string SinkEffect { get; set; }

        [DataMember(Order = 19)] public string RewardEffect { get; set; }

        [DataMember(Order = 32)] public string RiseVisual { get; set; }
        [DataMember(Order = 33)] public string PileVisual { get; set; }
        [DataMember(Order = 34)] public string PileSound { get; set; }
        [DataMember(Order = 35)] public float EffectOpacity { get; set; }

        [DataMember(Order = 36)] public string PileBurstSound { get; set; }

        [DataMember(Order = 37)] public string PileSettleVisual { get; set; }

        [DataMember(Order = 38)] public bool ClearAreaOnStart { get; set; }
        [DataMember(Order = 39)] public float ClearAreaDamage { get; set; }
        [DataMember(Order = 40)] public int ClearAreaToolTier { get; set; }

        [DataMember(Order = 25)] public float NoBuildRadius { get; set; }

        [DataMember(Order = 20)] public VFChallengeDefinition Challenge { get; set; }

        [DataMember(Order = 64, EmitDefaultValue = false)] public List<EncounterWave> Waves { get; set; }

        [DataMember(Order = 65, EmitDefaultValue = false)] public Dictionary<string, int> Rewards { get; set; }

        [DataMember(Order = 66, EmitDefaultValue = false)] public List<BonusReward> BonusRewards { get; set; }

        [DataMember(Order = 98, EmitDefaultValue = false)] public bool HasRewards { get; set; }
        internal bool PaysRewards => HasRewards;

        [DataMember(Order = 67)] public int FlattenOnWave { get; set; }
        [DataMember(Order = 68)] public float FlattenRadius { get; set; }
        [DataMember(Order = 69)] public float FlattenBlend { get; set; }
        [DataMember(Order = 70)] public float FlattenMaxChange { get; set; }

        [DataMember(Order = 71, EmitDefaultValue = false)] public SkyArenaSettings SkyArena { get; set; }

        [DataMember(Order = 72)] public float ExtraWaveChance { get; set; }
        [DataMember(Order = 73, EmitDefaultValue = false)] public EncounterWave ExtraWave { get; set; }
        [DataMember(Order = 74, EmitDefaultValue = false)] public Dictionary<string, int> ExtraWaveRewards { get; set; }

        public EncounterDefinition() { SetDefaults(); }

        [OnDeserializing]
        private void OnDeserializing(StreamingContext context) { SetDefaults(); }

        private void SetDefaults()
        {
            Name = "";
            OffsetForward = 12f;
            SpawnRadius = 12f;
            SpawnPoints = 3;
            ArenaRadius = 16f;
            ArenaTreeCount = 16;
            SapRootPrefabs = new List<string>();
            SapRootCount = 0;
            TreeSpacing = 2.5f;
            SapRootGapMargin = 3f;
            TreeLeanDegrees = 5f;
            ArenaWaterDepth = 10f;
            ArenaTrees = new List<string> { "Birch1", "Birch2" };
            ArenaTreeScale = 2f;
            ArenaTreeTint = null;
            ArenaRingCount = 1;
            ArenaRingStep = 6f;
            ArenaSpiralSeconds = 0f;
            SapFillSeconds = 30f;
            Biome = string.Empty;
            ClearMistRadius = 0f;
            SapRootScale = 1f;
            ThresholdPiles = true;
            ClaimPickable = string.Empty;
            ClaimPickableMin = 3;
            ClaimPickableMax = 5;
            SkyReward = null;
            ResourceReward = ResourceReward.FlintPile();
            ResourceRewards = null;
            RewardTree = true;
            RiseSeconds = 4f;
            SinkSeconds = 6f;
            SinkDepth = 14f;
            TreeSinkDepth = 250f;
            TreeSinkSpeed = 2.7f;
            TreeSinkRamps = new List<float> { 6f, 10f, 14f };
            TreeSinkFastFactor = 2f;
            TreeRemoveSeconds = 20f;
            ArenaNoCollideSeconds = 0f;
            ArenaLeaveMargin = 0f;
            FullPileChance = 0.3f;
            SinkEffect = "fx_leviathan_leave";
            RewardEffect = "fx_gdking_rootspawn";
            RiseVisual = "VF_portal_destroy";
            PileVisual = "vfx_Place_stone_wall_2x1";
            PileSound = "sfx_rock_wall_crumble";
            EffectOpacity = 0.5f;
            PileBurstSound = "sfx_staff_elder_burst";
            PileSettleVisual = "VF_portal_destroy";
            NoBuildRadius = 20f;
            ClearAreaOnStart = false;
            ClearAreaDamage = 10000f;
            ClearAreaToolTier = 0;
            OutOfArenaFailSeconds = 10f;
            FlattenOnWave = 0;
            FlattenRadius = 0f;
            FlattenBlend = 4f;
            FlattenMaxChange = 8f;
            SkyArena = null;
        }
    }

    [DataContract]
    public class EncounterFile
    {
        [DataMember] public List<EncounterDefinition> Encounters { get; set; } = new List<EncounterDefinition>();
    }

    internal static class EncounterDefinitions
    {
        private const string FolderName = "ValheimEncounters";
        private const string FileName = "Encounters.json";

        private static readonly Dictionary<int, EncounterDefinition> byLocation = new Dictionary<int, EncounterDefinition>();
        private static readonly List<EncounterDefinition> all = new List<EncounterDefinition>();

        internal static IList<EncounterDefinition> All { get { return all; } }

        internal static EncounterDefinition For(string location)
        {
            EncounterDefinition found;
            return !string.IsNullOrEmpty(location) && byLocation.TryGetValue(location.GetStableHashCode(), out found)
                ? found
                : null;
        }

        private static EncounterFile Defaults()
        {
            var file = new EncounterFile { Encounters = new List<EncounterDefinition> { Meadows(), BlackForest(), Swamp(), Mountains(), Plains(), Mistlands(), Ashlands() } };
            foreach (EncounterDefinition def in file.Encounters) { AddUnidentified(def); }
            return file;
        }

        private const float UnidentifiedWeaponChance = 20f, UnidentifiedArmorChance = 20f;

        private static void AddUnidentified(EncounterDefinition def)
        {
            if (string.IsNullOrEmpty(def.Biome)) { return; }
            string biome = def.Biome == "Mountains" ? "Mountain" : def.Biome == "Ashlands" ? "AshLands" : def.Biome;
            if (def.BonusRewards == null) { def.BonusRewards = new List<BonusReward>(); }
            foreach (float chance in new[] { UnidentifiedWeaponChance, UnidentifiedArmorChance })
            {
                def.BonusRewards.Add(new BonusReward { Item = biome + "_{Rarity}_Unidentified", Chance = chance, Rarities = RarityOdds() });
            }
        }

        private static Dictionary<string, float> RarityOdds() => new Dictionary<string, float>
        {
            ["Magic"] = 15f, ["Rare"] = 68f, ["Epic"] = 4f, ["Legendary"] = 2f, ["Mythic"] = 0.75f, ["Ancient"] = 0.25f
        };

        internal static readonly (string Name, Heightmap.Biome Biome)[] BiomeNames =
        {
            ("Meadows", Heightmap.Biome.Meadows),
            ("BlackForest", Heightmap.Biome.BlackForest),
            ("Swamp", Heightmap.Biome.Swamp),
            ("Mountains", Heightmap.Biome.Mountain),
            ("Plains", Heightmap.Biome.Plains),
            ("Mistlands", Heightmap.Biome.Mistlands),
            ("Ashlands", Heightmap.Biome.AshLands)
        };

        internal static EncounterDefinition ForBiome(Heightmap.Biome biome)
        {
            foreach ((string biomeName, Heightmap.Biome b) in BiomeNames)
            {
                if (b == biome) { return ForBiome(biomeName, out _); }
            }
            return null;
        }

        internal static EncounterDefinition ForBiome(string name, out bool knownBiome)
        {
            knownBiome = false;
            foreach ((string biomeName, Heightmap.Biome biome) in BiomeNames)
            {
                if (!string.Equals(biomeName, name, StringComparison.OrdinalIgnoreCase)) { continue; }
                knownBiome = true;
                EncounterDefinition named = all.Find(e => string.Equals(e.Biome, biomeName, StringComparison.OrdinalIgnoreCase));
                return named ?? all.Find(e => string.IsNullOrEmpty(e.Biome) && e.Challenge != null && e.Challenge.Biome == biome);
            }
            return null;
        }

        private static WaveCreature C(string creature, int amount, int? stars = null, int? minStars = null) =>
            new WaveCreature { Creature = creature, Amount = amount, Stars = stars, MinStars = minStars };

        private static EncounterWave Wave(float percent, WaveCreature[][] options, params WaveCreature[] always) => new EncounterWave
        {
            Percent = percent,
            Options = options != null ? options.Select(o => o.ToList()).ToList() : null,
            Always = always != null && always.Length > 0 ? always.ToList() : null
        };

        private static Dictionary<string, int> Tier(string tier, int amount) =>
            new Dictionary<string, int> { ["Dust" + tier] = amount, ["Reagent" + tier] = amount, ["Essence" + tier] = amount };

        private static VFChallengeDefinition WaveChallenge(Heightmap.Biome biome) =>
            new VFChallengeDefinition { Biome = biome, SpawnPortalVisuals = true, DrawMapOverlay = true };

        private static EncounterDefinition TreeRing(string location, string name, string biome, string tree, float scale)
        {
            return new EncounterDefinition
            {
                Location = location,
                Name = name,
                Biome = biome,
                OffsetForward = 12f,
                ArenaTrees = new List<string> { tree },
                ArenaTreeScale = scale,
                TreeLeanDegrees = 5f,
                TreeSpacing = 1.8f,
                RewardTree = false
            };
        }

        private static EncounterDefinition Mountains()
        {
            EncounterDefinition def = TreeRing("MountainCave02", "Stone of the Mountain", "Mountains", "FirTree", 2.5f);
            def.ResourceReward = new ResourceReward { BasePrefab = "rock3_silver", Item = "SilverOre", FullAmount = 100, DamagedMin = 0.1f, DamagedMax = 0.15f, DamagedLook = "None", Scale = 0.2f };
            def.FullPileChance = 0f;
            def.Challenge = WaveChallenge(Heightmap.Biome.Mountain);
            def.Waves = new List<EncounterWave>
            {
                Wave(30, new[] { new[] { C("IceDrake", 6) }, new[] { C("Wolf", 6) } }, C("StoneGolem", 2)),
                Wave(30, new[] { new[] { C("Cultist", 4, 3), C("IceDrake", 4, 2) }, new[] { C("Fenring", 6, 3), C("Wolf", 4, 4) } }, C("StoneGolem", 2, 4)),
                Wave(40, new[]
                {
                    new[] { C("IceDrake", 12, 4), C("Fenring", 2, 5) },
                    new[] { C("IceDrake", 12, 4), C("StoneGolem", 2, 5) },
                    new[] { C("Bat", 15, 4), C("Fenring", 2, 5) },
                    new[] { C("Bat", 15, 4), C("StoneGolem", 2, 5) }
                })
            };
            def.Rewards = Tier("Epic", 10);
            def.SkyArena = new SkyArenaSettings { Chance = 0f, Wave = Wave(100, null, C("Geirrhafa", 1, 6), C("Fenring", 2, 5), C("Cultist", 2, 5)) };
            def.ArenaRadius = 20f;
            def.ArenaLeaveMargin = 6f;
            def.FlattenOnWave = 1;
            def.FlattenRadius = 7f;
            def.FlattenBlend = 3f;
            return def;
        }

        private static EncounterDefinition Plains()
        {
            return new EncounterDefinition
            {
                Location = "GoblinCamp2",
                Name = "Stone of the Plains",
                Biome = "Plains",
                OffsetForward = 12f,
                ArenaTrees = new List<string> { "Birch1", "Birch2" },
                ResourceReward = null,
                ResourceRewards = null,
                ThresholdPiles = false,
                ClaimPickable = "Pickable_TarBig",
                ClaimPickableMin = 3,
                ClaimPickableMax = 5,
                RewardTree = false,
                ArenaRadius = 20f,
                ArenaLeaveMargin = 4f,
                Rewards = Tier("Legendary", 5),
                Challenge = PlainsChallenge(),
                Waves = new List<EncounterWave>
                {
                    Wave(30, new[]
                    {
                        new[] { C("Fuling", 8, 3), C("FulingBerserker", 2, 3) },
                        new[] { C("Fuling", 8, 3), C("Lox", 1, 3) },
                        new[] { C("Deathsquito", 8, 3), C("FulingBerserker", 2, 3) },
                        new[] { C("Deathsquito", 8, 3), C("Lox", 1, 3) }
                    }, C("FulingShaman", 2, 3)),
                    Wave(30, new[] { new[] { C("Fuling", 10, 4) }, new[] { C("Deathsquito", 10, 4) } }, C("Growth", 6, 2)),
                    Wave(40, null, new WaveCreature { Creature = "GoblinBrute_Hildir", Amount = 2, Stars = 4, Modifiers = new VFModifierSet { Major = new List<string> { "Splitter" } } })
                }
            };
        }

        private static VFChallengeDefinition PlainsChallenge()
        {
            VFChallengeDefinition challenge = WaveChallenge(Heightmap.Biome.Plains);
            challenge.EnableCreatureDrops = true;
            return challenge;
        }

        private static EncounterDefinition Mistlands()
        {
            return new EncounterDefinition
            {
                Location = "Mistlands_DvergrTownEntrance1",
                Name = "Stone of the Mistlands",
                Biome = "Mistlands",
                OffsetForward = 12f,
                ArenaTrees = new List<string> { "YggaShoot1", "YggaShoot2", "YggaShoot3" },
                SapRootPrefabs = new List<string> { "YggdrasilRoot" },
                SapRootCount = 4,
                SapRootScale = 1f,
                SapRootGapMargin = 5f,
                ArenaTreeScale = 2f,
                TreeLeanDegrees = 3f,
                TreeSpacing = 3.5f,
                ArenaSpiralSeconds = 6f,
                RiseSeconds = 2f,
                ArenaNoCollideSeconds = 4f,
                ArenaLeaveMargin = 8f,
                ClearMistRadius = 40f,
                ResourceReward = null,
                ResourceRewards = null,
                ThresholdPiles = false,
                SkyReward = SkyReward.Brain(),
                SapFillSeconds = 30f,
                NoBuildRadius = 0f,
                RewardTree = false,
                Rewards = Tier("Legendary", 10),
                Challenge = WaveChallenge(Heightmap.Biome.Mistlands),
                Waves = new List<EncounterWave>
                {
                    Wave(30, new[] { new[] { C("SeekerBrood", 8, 3) }, new[] { C("Tick", 8, 3) } }, C("Seeker", 6, 4)),
                    Wave(30, new[] {
                        new[] { C("Tick", 6, 3), C("SeekerSoldier", 2, 4) },
                        new[] { C("SeekerBrood", 6, 3), C("Seeker", 2, 4) } }, C("Seeker", 6, 5)),
                    Wave(40, new[] {
                        new[] { C("Tick", 4, 3), C("SeekerSoldier", 2, 5), C("SeekerSoldier", 2, 4) },
                        new[] { C("SeekerBrood", 4, 3), C("Seeker", 2, 5), C("Seeker", 2, 4) } }, C("Seeker", 6, 6))
                },
                ExtraWaveChance = 20f,
                ExtraWave = Wave(100, new[] {
                    new[] { C("Tick", 2, 3), C("SeekerSoldier", 2, 6), C("SeekerSoldier", 2, 5), C("SeekerSoldier", 2, 4) },
                    new[] { C("SeekerBrood", 2, 3), C("Seeker", 2, 6), C("Seeker", 2, 5), C("Seeker", 2, 4) } }, C("Seeker", 6, 7)),
                ExtraWaveRewards = Tier("Legendary", 4)
            };
        }

        private static EncounterDefinition Ashlands()
        {
            EncounterDefinition def = TreeRing("MorgenHole1", "Stone of the Ashlands", "Ashlands", "AshlandsTree1", 2.5f);
            def.Challenge = WaveChallenge(Heightmap.Biome.AshLands);
            def.Waves = new List<EncounterWave>
            {
                Wave(30, null, C("Charred_Archer", 8, 5), C("Charred_Melee", 8, 5)),
                Wave(30, null, C("Charred_Archer", 8, 6), C("Charred_Melee", 8, 6), C("Charred_Mage", 4, 6)),
                Wave(40, null, C("Charred_Archer", 8, 7), C("Charred_Mage", 4, 7), C("Morgen", 4, 7))
            };
            def.Rewards = Tier("Mythic", 5);
            def.ResourceReward = new ResourceReward
            {
                BasePrefab = "LeviathanLava", Item = "FlametalOreNew", FullAmount = 30, DamagedMin = 1f / 3f, DamagedMax = 0.5f,
                DamagedLook = "Chunk", DamagedScale = 0.7f,
                FullBonus = new List<string> { "GemstoneRed", "GemstoneGreen", "GemstoneBlue" }
            };
            def.PilePercents = new List<float> { 20f, 40f, 60f };
            def.FullPileChance = 1f;
            return def;
        }

        private static EncounterDefinition Swamp()
        {
            return new EncounterDefinition
            {
                Location = "SunkenCrypt4",
                Name = "Stone of the Swamp",
                Biome = "Swamp",
                OffsetForward = 12f,
                ArenaTrees = new List<string> { "SwampTree1" },
                ArenaTreeScale = 1.2f,
                ArenaTreeTint = null,
                TreeLeanDegrees = 4f,
                TreeSpacing = 3f,
                ResourceReward = new ResourceReward { BasePrefab = "mudpile", Item = "IronScrap", FullAmount = 0, DamagedMin = 0.1f, DamagedMax = 0.2f, DamagedLook = "None", Flip = false },
                ResourceRewards = null,
                RewardTree = false,
                Challenge = WaveChallenge(Heightmap.Biome.Swamp),
                Waves = new List<EncounterWave>
                {
                    Wave(30, new[] { new[] { C("DraugrArcher", 6) }, new[] { C("Draugr", 6) } }, C("BlobElite", 2)),
                    Wave(30, new[] { new[] { C("DraugrArcher", 6, 2) }, new[] { C("DraugrElite", 4, 2) } }, C("Abomination", 3, 4)),
                    Wave(40, null, C("Wraith", 4, 4))
                },
                Rewards = Tier("Epic", 5)
            };
        }

        private static EncounterDefinition Meadows()
        {
            return new EncounterDefinition
            {
                Location = "Eikthyrnir",
                Name = "Stone of the Meadows",
                Biome = "Meadows",
                OffsetForward = 12f,
                ArenaTrees = new List<string> { "Beech1" },
                Challenge = WaveChallenge(Heightmap.Biome.Meadows),
                Waves = new List<EncounterWave>
                {
                    Wave(30, new[] { new[] { C("Boar", 6) }, new[] { C("Neck", 6) } }),
                    Wave(30, new[] { new[] { C("Boar", 6, 2) }, new[] { C("Neck", 6, 2) } }),
                    Wave(40, new[] { new[] { C("Boar", 4, 4) }, new[] { C("Neck", 4, 4) } }, C("Eikthyr", 1, minStars: 2))
                },
                Rewards = Tier("Magic", 5)
            };
        }

        private static EncounterDefinition BlackForest()
        {
            return new EncounterDefinition
            {
                Location = "Crypt2",
                Name = "Stone of the Black Forest",
                Biome = "BlackForest",
                OffsetForward = 12f,
                ArenaTrees = new List<string> { "Pinetree_01" },
                ArenaTreeScale = 2.5f,
                ArenaTreeTint = null,
                TreeLeanDegrees = 5f,
                TreeSpacing = 1.8f,
                ResourceReward = null,
                ResourceRewards = new List<ResourceReward>
                {
                    new ResourceReward { BasePrefab = "MineRock_Copper", Item = "CopperOre", FullAmount = 0, DamagedMin = 0.1f, DamagedMax = 0.2f, DamagedLook = "Partial", Flip = false },
                    new ResourceReward { BasePrefab = "MineRock_Tin", Item = "TinOre", FullAmount = 0, DamagedMin = 0.1f, DamagedMax = 0.2f, DamagedLook = "Partial", Flip = false }
                },
                RewardTree = false,
                Challenge = WaveChallenge(Heightmap.Biome.BlackForest),
                Waves = new List<EncounterWave>
                {
                    Wave(30, new[] { new[] { C("GreyDwarf", 10) }, new[] { C("Skeleton", 10) } }, C("GreyDwarfShaman", 2)),
                    Wave(30, new[] { new[] { C("GreyDwarfBrute", 4, 2) }, new[] { C("Bjorn", 2, 2) } }, C("GreyDwarfShaman", 2, 2)),
                    Wave(40, null, C("Troll", 3, 3))
                },
                Rewards = Tier("Rare", 5)
            };
        }

        private static EncounterFile loaded;
        private static bool fileHasRewards;

        private static bool HasRewardFields(EncounterDefinition def) =>
            def != null && (def.Rewards != null || def.BonusRewards != null || def.ExtraWaveRewards != null || def.SkyArena?.Rewards != null);

        private static void RemoveRewardFields(EncounterDefinition def)
        {
            def.Rewards = null;
            def.BonusRewards = null;
            def.ExtraWaveRewards = null;
            if (def.SkyArena != null) { def.SkyArena.Rewards = null; }
        }

        internal static void Load()
        {
            string path = Path.Combine(Path.Combine(Paths.ConfigPath, FolderName), FileName);
            EncounterFile file = null;

            if (File.Exists(path))
            {
                try { file = Read(File.ReadAllText(path)); }
                catch (Exception ex)
                {
                    Jotunn.Logger.LogError($"Could not read {path}, using defaults: {ex.Message}");
                    try { File.Copy(path, path + ".broken", true); } catch (Exception) { }
                }
            }

            bool write = false;
            fileHasRewards = file?.Encounters != null && file.Encounters.Exists(HasRewardFields);
            if (file == null)
            {
                file = Defaults();
                file.Encounters.ForEach(RemoveRewardFields);
                write = true;
            }
            else
            {
                if (file.Encounters == null) { file.Encounters = new List<EncounterDefinition>(); }
                foreach (EncounterDefinition builtIn in Defaults().Encounters)
                {
                    if (file.Encounters.Exists(e => e != null && e.Location == builtIn.Location)) { continue; }
                    if (!fileHasRewards) { RemoveRewardFields(builtIn); }
                    file.Encounters.Add(builtIn);
                    write = true;
                    Jotunn.Logger.LogInfo($"Added the built-in '{builtIn.Location}' encounter to {path}");
                }
            }

            if (write)
            {
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    File.WriteAllText(path, Write(file));
                }
                catch (Exception ex) { Jotunn.Logger.LogWarning($"Could not write {path}: {ex.Message}"); }
            }

            loaded = file;
            Use(file);
            Jotunn.Logger.LogInfo($"Loaded {all.Count} encounter(s) from {path}");
        }

        private static void Use(EncounterFile file)
        {
            all.Clear();
            byLocation.Clear();
            foreach (EncounterDefinition entry in file?.Encounters ?? new List<EncounterDefinition>())
            {
                if (entry == null || string.IsNullOrEmpty(entry.Location) || entry.Challenge == null) { continue; }
                all.Add(entry);
                byLocation[entry.Location.GetStableHashCode()] = entry;
            }
        }

        internal static Dictionary<string, PayoutEntry> BuiltInPayouts() => Defaults().Encounters.ToDictionary(e => e.Location, PayoutEntry.From);

        private static void LoadPayouts()
        {
            Dictionary<string, PayoutEntry> defaults = BuiltInPayouts(), seeds = new Dictionary<string, PayoutEntry>();
            Dictionary<string, string> names = new Dictionary<string, string>();
            foreach (EncounterDefinition def in all)
            {
                seeds[def.Location] = !fileHasRewards && defaults.TryGetValue(def.Location, out PayoutEntry known) ? known : PayoutEntry.From(def);
                names[def.Location] = def.Name;
            }
            PayoutConfig.Load(seeds, defaults, names);
            foreach (EncounterDefinition def in all)
            {
                PayoutEntry payout = PayoutConfig.For(def.Location);
                RemoveRewardFields(def);
                def.HasRewards = payout != null && payout.PaysGround;
                if (def.SkyArena != null) { def.SkyArena.HasRewards = payout != null && payout.Sky.Count > 0; }
            }
        }

        internal static void Clear() { loaded = null; Use(null); }

        internal static void LoadForPrefabs()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) { Load(); return; }
            loaded = Defaults();
            Use(loaded);
        }

        internal static Jotunn.Entities.CustomRPC Rpc;

        internal static ZPackage ClientPackage()
        {
            EncounterFile copy = Read(Write(loaded ?? new EncounterFile()));
            foreach (EncounterDefinition def in copy.Encounters ?? new List<EncounterDefinition>())
            {
                if (def == null) { continue; }
                RemoveRewardFields(def);
                def.ExtraWaveChance = 0f;
                if (def.SkyArena != null)
                {
                    def.SkyArena.Chance = 0f;
                }
            }
            ZPackage pkg = new ZPackage();
            pkg.Write(Write(copy));
            return pkg;
        }

        internal static System.Collections.IEnumerator OnServerReceive(long sender, ZPackage pkg) { yield break; }

        internal static System.Collections.IEnumerator OnClientReceive(long sender, ZPackage pkg)
        {
            if (ZNet.instance != null && ZNet.instance.IsServer()) { yield break; }
            try
            {
                Use(Read(pkg.ReadString()));
                Jotunn.Logger.LogInfo($"Received {all.Count} encounter(s) from the server");
            }
            catch (Exception ex) { Jotunn.Logger.LogError("Could not read the server's encounters: " + ex.Message); }
            yield break;
        }

        [HarmonyLib.HarmonyPatch(typeof(ZNet), "Awake")]
        private static class LoadOnServer
        {
            [HarmonyLib.HarmonyPostfix]
            private static void Postfix(ZNet __instance)
            {
                RewardPayout.Reset();
                if (__instance.IsServer()) { Load(); LoadPayouts(); } else { Clear(); PayoutConfig.Clear(); }
            }
        }

        private static readonly DataContractJsonSerializerSettings Settings =
            new DataContractJsonSerializerSettings { UseSimpleDictionaryFormat = true };

        private static EncounterFile Read(string json)
        {
            using (MemoryStream ms = new MemoryStream(Encoding.UTF8.GetBytes(json)))
            {
                return new DataContractJsonSerializer(typeof(EncounterFile), Settings).ReadObject(ms) as EncounterFile;
            }
        }

        private static string Write(EncounterFile file)
        {
            using (MemoryStream ms = new MemoryStream())
            {
                using (XmlDictionaryWriterHolder writer = new XmlDictionaryWriterHolder(ms))
                {
                    new DataContractJsonSerializer(typeof(EncounterFile), Settings).WriteObject(writer.Writer, file);
                }
                return Encoding.UTF8.GetString(ms.ToArray());
            }
        }

        private sealed class XmlDictionaryWriterHolder : IDisposable
        {
            internal readonly System.Xml.XmlDictionaryWriter Writer;
            internal XmlDictionaryWriterHolder(Stream stream)
            {
                Writer = JsonReaderWriterFactory.CreateJsonWriter(stream, Encoding.UTF8, false, true, "  ");
            }
            public void Dispose() { Writer.Flush(); Writer.Close(); }
        }

        internal static Vector3[] SpawnRing(Vector3 center, float radius, int count)
        {
            count = Mathf.Max(1, count);
            Vector3[] points = new Vector3[count];
            float start = UnityEngine.Random.Range(0f, 360f);

            for (int i = 0; i < count; i++)
            {
                Vector3 dir = Quaternion.Euler(0f, start + 360f / count * i, 0f) * Vector3.forward;
                Vector3 p = center + dir * radius;

                float height;
                p.y = ZoneSystem.instance != null && ZoneSystem.instance.GetGroundHeight(p, out height)
                    ? height + 0.5f
                    : center.y;
                points[i] = p;
            }
            return points;
        }
    }
}
