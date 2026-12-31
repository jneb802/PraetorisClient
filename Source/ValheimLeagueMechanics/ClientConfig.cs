#nullable disable
using BepInEx.Configuration;
using UnityEngine;

namespace ValheimEncounters
{
    internal static class ClientConfig
    {
        private const string SectionStone = "EncounterStone";

        internal static ConfigEntry<KeyCode> AbandonKey;

        internal static void Bind(ConfigFile config)
        {
            AbandonKey = config.Bind(SectionStone, "AbandonKey", KeyCode.LeftAlt,
                "Key held together with Use (E) at an active encounter stone to abandon the encounter. None disables it.");
        }

        internal static bool AbandonHeld()
        {
            KeyCode key = AbandonKey != null ? AbandonKey.Value : KeyCode.None;
            return key != KeyCode.None && Input.GetKey(key);
        }

        internal static string AbandonKeyName()
        {
            KeyCode key = AbandonKey != null ? AbandonKey.Value : KeyCode.None;
            return key == KeyCode.None ? string.Empty : key.ToString();
        }
    }
}
