#nullable disable
using UnityEngine;

namespace ValheimEncounters
{
    internal class SkyDoor : MonoBehaviour, Hoverable, Interactable
    {
        internal EncounterStone Stone;
        internal bool Up;
        private float lastUse;

        public string GetHoverName() => string.Empty;
        public float GetHoverOffset() => 0f;

        public string GetHoverText()
        {
            if (Stone == null) return string.Empty;
            string why = Stone.SkyDoorBlocked(Player.m_localPlayer, Up);
            if (why != null) return "<color=#a0a0a0>" + why + "</color>";
            return Localization.instance.Localize("[<color=yellow><b>$KEY_Use</b></color>] ") + (Up ? "Enter" : "Leave");
        }

        private void OnTriggerEnter(Collider collider)
        {
            Player player = collider.GetComponent<Player>();
            if (player != null && player == Player.m_localPlayer) Interact(player, false, false);
        }

        public bool Interact(Humanoid user, bool hold, bool alt)
        {
            Player player = user as Player;
            if (hold || Stone == null || player == null || player != Player.m_localPlayer) return false;
            if (Time.time - lastUse < 1f) return false;
            lastUse = Time.time;
            return Stone.UseSkyDoor(player, Up);
        }

        public bool UseItem(Humanoid user, ItemDrop.ItemData item) => false;
    }

    internal class SkyStone : MonoBehaviour, Hoverable, Interactable
    {
        internal EncounterStone Stone;

        public string GetHoverName() => Stone != null ? Stone.GetHoverName() : string.Empty;
        public float GetHoverOffset() => 0f;
        public string GetHoverText() => Stone != null ? Stone.SkyStoneHover() : string.Empty;

        public bool Interact(Humanoid user, bool hold, bool alt)
        {
            Player player = user as Player;
            if (hold || Stone == null || player == null || player != Player.m_localPlayer) return false;
            player.DoInteractAnimation(gameObject);
            Stone.AskSky(player);
            return true;
        }

        public bool UseItem(Humanoid user, ItemDrop.ItemData item) => false;
    }
}
