#nullable disable
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using UnityEngine;

namespace ValheimFortress
{
    public static class API
    {
        private static readonly Type APIReceiver;
        private static readonly MethodInfo RunChallengeMethod;
        private static readonly MethodInfo GetSpawnableCreaturesMethod;
        private static readonly MethodInfo GetRewardItemsMethod;
        private static readonly MethodInfo GetWaveStylesMethod;
        private static readonly MethodInfo GetShrineChallengeDefinitionMethod;
        private static readonly MethodInfo GetShrineTributesMethod;
        private static readonly MethodInfo StartChallengeMethod;
        private static readonly MethodInfo GetChallengeStateMethod;
        private static readonly MethodInfo StopChallengeMethod;
        private static readonly MethodInfo GetApiSchemaVersionMethod;
        private static readonly MethodInfo ClaimChallengeMethod;

        public static bool SupportsClaim => ClaimChallengeMethod != null;

        public static bool IsAvailable => APIReceiver != null;

        public static bool SupportsHandles => StartChallengeMethod != null && GetChallengeStateMethod != null && StopChallengeMethod != null;

        public static int InstalledSchemaVersion
        {
            get
            {
                if (APIReceiver == null) { return 0; }
                if (GetApiSchemaVersionMethod != null) { return (int)GetApiSchemaVersionMethod.Invoke(null, null); }
                return SupportsHandles ? 4 : 3;
            }
        }

        static API()
        {
            APIReceiver = Type.GetType("ValheimFortress.APIReceiver, ValheimFortress");
            if (APIReceiver == null) return;
            RunChallengeMethod = APIReceiver.GetMethod("RunChallenge", BindingFlags.Public | BindingFlags.Static);
            GetSpawnableCreaturesMethod = APIReceiver.GetMethod("GetSpawnableCreatures", BindingFlags.Public | BindingFlags.Static);
            GetRewardItemsMethod = APIReceiver.GetMethod("GetRewardItems", BindingFlags.Public | BindingFlags.Static);
            GetWaveStylesMethod = APIReceiver.GetMethod("GetWaveStyles", BindingFlags.Public | BindingFlags.Static);
            GetShrineChallengeDefinitionMethod = APIReceiver.GetMethod("GetShrineChallengeDefinition", BindingFlags.Public | BindingFlags.Static);
            GetShrineTributesMethod = APIReceiver.GetMethod("GetShrineTributes", BindingFlags.Public | BindingFlags.Static);
            StartChallengeMethod = APIReceiver.GetMethod("StartChallenge", BindingFlags.Public | BindingFlags.Static);
            GetChallengeStateMethod = APIReceiver.GetMethod("GetChallengeState", BindingFlags.Public | BindingFlags.Static);
            StopChallengeMethod = APIReceiver.GetMethod("StopChallenge", BindingFlags.Public | BindingFlags.Static);
            GetApiSchemaVersionMethod = APIReceiver.GetMethod("GetApiSchemaVersion", BindingFlags.Public | BindingFlags.Static);
            ClaimChallengeMethod = APIReceiver.GetMethod("ClaimChallenge", BindingFlags.Public | BindingFlags.Static);
        }

        public static bool RunChallenge(VFChallengeDefinition definition, Vector3[] spawnPoints, Vector3 rewardLocation)
        {
            if (RunChallengeMethod == null || definition == null) { return false; }
            string json = Serialize(definition);
            if (json == null) { return false; }
            return RunChallengeMethod.Invoke(null, new object[] { json, spawnPoints, rewardLocation }) is bool ok && ok;
        }

        public static bool RunChallenge(VFChallengeDefinition definition, List<Vector3> spawnPoints, Vector3 rewardLocation)
        {
            return RunChallenge(definition, spawnPoints?.ToArray(), rewardLocation);
        }

        public static string StartChallenge(VFChallengeDefinition definition, Vector3[] spawnPoints, Vector3 rewardLocation)
        {
            if (StartChallengeMethod == null || definition == null) { return null; }
            string json = Serialize(definition);
            if (json == null) { return null; }
            return StartChallengeMethod.Invoke(null, new object[] { json, spawnPoints, rewardLocation }) as string;
        }

        public static VFChallengeState GetChallengeState(string handle)
        {
            if (GetChallengeStateMethod == null || string.IsNullOrEmpty(handle)) { return null; }
            if (!(GetChallengeStateMethod.Invoke(null, new object[] { handle }) is Dictionary<string, int> values)) { return null; }
            return VFChallengeState.From(values);
        }

        public static bool StopChallenge(string handle)
        {
            if (StopChallengeMethod == null || string.IsNullOrEmpty(handle)) { return false; }
            return StopChallengeMethod.Invoke(null, new object[] { handle }) is bool ok && ok;
        }

        public static bool ClaimChallenge(string handle)
        {
            if (ClaimChallengeMethod == null || string.IsNullOrEmpty(handle)) { return false; }
            return ClaimChallengeMethod.Invoke(null, new object[] { handle }) is bool ok && ok;
        }

        public static List<string> GetSpawnableCreatures()
        {
            if (GetSpawnableCreaturesMethod == null) { return new List<string>(); }
            return (List<string>)GetSpawnableCreaturesMethod.Invoke(null, null);
        }

        public static List<string> GetRewardItems()
        {
            if (GetRewardItemsMethod == null) { return new List<string>(); }
            return (List<string>)GetRewardItemsMethod.Invoke(null, null);
        }

        public static List<string> GetWaveStyles()
        {
            if (GetWaveStylesMethod == null) { return new List<string>(); }
            return (List<string>)GetWaveStylesMethod.Invoke(null, null);
        }

        public static VFChallengeDefinition GetShrineChallengeDefinition(string shrineName, string tributePrefab)
        {
            if (GetShrineChallengeDefinitionMethod == null || string.IsNullOrEmpty(shrineName) || string.IsNullOrEmpty(tributePrefab)) { return null; }
            string json = GetShrineChallengeDefinitionMethod.Invoke(null, new object[] { shrineName, tributePrefab }) as string;
            return Deserialize(json);
        }

        public static Dictionary<string, List<string>> GetShrineTributes()
        {
            if (GetShrineTributesMethod == null) { return new Dictionary<string, List<string>>(); }
            return (Dictionary<string, List<string>>)GetShrineTributesMethod.Invoke(null, null);
        }

        private static readonly DataContractJsonSerializerSettings SerializerSettings =
            new DataContractJsonSerializerSettings { UseSimpleDictionaryFormat = true };

        private static string Serialize(VFChallengeDefinition definition)
        {
            try
            {
                using (MemoryStream ms = new MemoryStream())
                {
                    DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(VFChallengeDefinition), SerializerSettings);
                    serializer.WriteObject(ms, definition);
                    return Encoding.UTF8.GetString(ms.ToArray());
                }
            }
            catch
            {
                return null;
            }
        }

        private static VFChallengeDefinition Deserialize(string json)
        {
            if (string.IsNullOrEmpty(json)) { return null; }
            try
            {
                using (MemoryStream ms = new MemoryStream(Encoding.UTF8.GetBytes(json)))
                {
                    DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(VFChallengeDefinition), SerializerSettings);
                    return serializer.ReadObject(ms) as VFChallengeDefinition;
                }
            }
            catch
            {
                return null;
            }
        }
    }

    [DataContract]
    public class VFChallengeDefinition
    {
        public const int CurrentSchemaVersion = 5;

        [DataMember]
        public int SchemaVersion { get; set; } = CurrentSchemaVersion;

        [DataMember(EmitDefaultValue = false, IsRequired = false)]
        public Heightmap.Biome Biome { get; set; } = Heightmap.Biome.Meadows;

        [DataMember(EmitDefaultValue = false, IsRequired = false)]
        public short Difficulty { get; set; } = 1;

        [DataMember(EmitDefaultValue = false, IsRequired = false)]
        public string WaveStyle { get; set; } = "Normal";

        [DataMember(EmitDefaultValue = false, IsRequired = false)]
        public short NumPhases { get; set; } = 4;

        [DataMember(EmitDefaultValue = false, IsRequired = false)]
        public short MaxCreaturesPerPhase { get; set; } = 0;

        [DataMember(EmitDefaultValue = false, IsRequired = false)]
        public List<string> OnlySelectMonsters { get; set; }

        [DataMember(EmitDefaultValue = false, IsRequired = false)]
        public List<string> ExcludeSelectMonsters { get; set; }

        [DataMember(EmitDefaultValue = false, IsRequired = false)]
        public VFSpawnModifiers CommonSpawnModifiers { get; set; }

        [DataMember(EmitDefaultValue = false, IsRequired = false)]
        public VFSpawnModifiers RareSpawnModifiers { get; set; }

        [DataMember(EmitDefaultValue = false, IsRequired = false)]
        public VFSpawnModifiers EliteSpawnModifiers { get; set; }

        [DataMember(EmitDefaultValue = false, IsRequired = false)]
        public bool HardMode { get; set; } = false;

        [DataMember(EmitDefaultValue = false, IsRequired = false)]
        public bool BossMode { get; set; } = false;

        [DataMember(EmitDefaultValue = false, IsRequired = false)]
        public bool SiegeMode { get; set; } = false;

        [DataMember(EmitDefaultValue = false, IsRequired = false)]
        public bool EnableCreatureDrops { get; set; } = false;

        [DataMember(EmitDefaultValue = false, IsRequired = false)]
        public Dictionary<string, bool> CreatureDropOverrides { get; set; }

        [DataMember(EmitDefaultValue = false, IsRequired = false)]
        public List<VFCreatureRule> CreatureRules { get; set; }

        [DataMember(EmitDefaultValue = false, IsRequired = false)]
        public List<List<VFHoardEntry>> ExplicitPhases { get; set; }

        [DataMember(EmitDefaultValue = false, IsRequired = false)]
        public List<VFHoardEntry> FinalPhase { get; set; }

        [DataMember(EmitDefaultValue = false, IsRequired = false)]
        public List<VFHoardEntry> FirstPhase { get; set; }

        [DataMember(EmitDefaultValue = false, IsRequired = false)]
        public int PhaseIntervalSeconds { get; set; }

        [DataMember(EmitDefaultValue = false, IsRequired = false)]
        public int MaxAliveCreatures { get; set; }

        [DataMember(EmitDefaultValue = false, IsRequired = false)]
        public bool LoopPhases { get; set; }

        [DataMember(EmitDefaultValue = false, IsRequired = false)]
        public List<string> CompleteWhenDead { get; set; }

        [DataMember(EmitDefaultValue = false, IsRequired = false)]
        public Dictionary<string, short> ScaledRewards { get; set; }

        [DataMember(EmitDefaultValue = false, IsRequired = false)]
        public Dictionary<string, short> FixedRewards { get; set; }

        [DataMember(EmitDefaultValue = false, IsRequired = false)]
        public string WaveStartMessage { get; set; }

        [DataMember(EmitDefaultValue = false, IsRequired = false)]
        public string WaveEndMessage { get; set; }

        [DataMember(EmitDefaultValue = false, IsRequired = false)]
        public List<string> BetweenWavePhrases { get; set; }

        [DataMember(EmitDefaultValue = false, IsRequired = false)]
        public bool OrderedPhrases { get; set; } = false;

        [DataMember(EmitDefaultValue = false, IsRequired = false)]
        public bool SuppressAnnouncements { get; set; } = false;

        [DataMember(EmitDefaultValue = false, IsRequired = false)]
        public bool DrawMapOverlay { get; set; } = false;

        [DataMember(EmitDefaultValue = false, IsRequired = false)]
        public bool SpawnPortalVisuals { get; set; } = false;

        [DataMember(EmitDefaultValue = false, IsRequired = false)]
        public bool HoldRewardsUntilClaimed { get; set; } = false;
    }

    public class VFChallengeState
    {
        public bool Exists { get; set; }

        public bool Starting { get; set; }

        public bool Active { get; set; }

        public int Phase { get; set; }

        public int Phases { get; set; }

        public int Alive { get; set; }

        public bool Completed { get; set; }

        public bool Stopped { get; set; }

        public int Expected { get; set; }

        public int Spawned { get; set; }

        public int Killed => System.Math.Max(0, Spawned - Alive);

        public bool Claimable { get; set; }

        public int Bosses { get; set; }
        public int BossesSpawned { get; set; }
        public int BossesAlive { get; set; }

        public bool BossesDead => Bosses > 0 && BossesSpawned >= Bosses && BossesAlive == 0;

        internal static VFChallengeState From(Dictionary<string, int> values)
        {
            int Value(string key) { return values.TryGetValue(key, out int value) ? value : 0; }
            return new VFChallengeState
            {
                Exists = Value("exists") != 0,
                Starting = Value("starting") != 0,
                Active = Value("active") != 0,
                Phase = Value("phase"),
                Phases = Value("phases"),
                Alive = Value("alive"),
                Completed = Value("completed") != 0,
                Stopped = Value("stopped") != 0,
                Expected = Value("expected"),
                Spawned = Value("spawned"),
                Claimable = Value("claimable") != 0,
                Bosses = Value("bosses"),
                BossesSpawned = Value("bosses_spawned"),
                BossesAlive = Value("bosses_alive")
            };
        }
    }

    [DataContract]
    public class VFHoardEntry
    {
        [DataMember(EmitDefaultValue = false, IsRequired = false)]
        public string Creature { get; set; }

        [DataMember(EmitDefaultValue = false, IsRequired = false)]
        public short Amount { get; set; }

        [DataMember(EmitDefaultValue = false, IsRequired = false)]
        public short Stars { get; set; }

        [DataMember(EmitDefaultValue = false, IsRequired = false)]
        public VFModifierSet Modifiers { get; set; }

        [DataMember(EmitDefaultValue = false, IsRequired = false)]
        public float? HealthMultiplier { get; set; }
    }

    [DataContract]
    public class VFCreatureRule
    {
        [DataMember(EmitDefaultValue = false, IsRequired = false)]
        public List<int> Waves { get; set; }

        [DataMember(EmitDefaultValue = false, IsRequired = false)]
        public List<string> Creatures { get; set; }

        [DataMember(EmitDefaultValue = false, IsRequired = false)]
        public List<string> SpawnTypes { get; set; }

        [DataMember(EmitDefaultValue = false, IsRequired = false)]
        public int? MinStars { get; set; }

        [DataMember(EmitDefaultValue = false, IsRequired = false)]
        public int? MaxStars { get; set; }

        [DataMember(EmitDefaultValue = false, IsRequired = false)]
        public VFModifierSet Modifiers { get; set; }

        [DataMember(EmitDefaultValue = false, IsRequired = false)]
        public float? HealthMultiplier { get; set; }
    }

    [DataContract]
    public class VFModifierSet
    {
        [DataMember(EmitDefaultValue = false, IsRequired = false)]
        public List<string> Major { get; set; }

        [DataMember(EmitDefaultValue = false, IsRequired = false)]
        public List<string> Minor { get; set; }

        [DataMember(EmitDefaultValue = false, IsRequired = false)]
        public List<string> Boss { get; set; }

        public VFModifierSet Overlay(VFModifierSet other)
        {
            return new VFModifierSet
            {
                Major = Copy(other?.Major ?? Major),
                Minor = Copy(other?.Minor ?? Minor),
                Boss = Copy(other?.Boss ?? Boss)
            };
        }

        public bool IsEmpty()
        {
            return (Major == null || Major.Count == 0) && (Minor == null || Minor.Count == 0) && (Boss == null || Boss.Count == 0);
        }

        private static List<string> Copy(List<string> names)
        {
            return names == null ? null : new List<string>(names);
        }
    }

    [DataContract]
    public class VFSpawnModifiers
    {
        [DataMember(EmitDefaultValue = false, IsRequired = false)]
        public bool LinearDecreaseRandomWaveAdjustment { get; set; }

        [DataMember(EmitDefaultValue = false, IsRequired = false)]
        public bool LinearIncreaseRandomWaveAdjustment { get; set; }

        [DataMember(EmitDefaultValue = false, IsRequired = false)]
        public bool PartialRandomWaveAdjustment { get; set; }

        [DataMember(EmitDefaultValue = false, IsRequired = false)]
        public bool OnlyGenerateInSecondHalf { get; set; }
    }
}
