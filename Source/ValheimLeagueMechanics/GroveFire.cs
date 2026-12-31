#nullable disable
using HarmonyLib;
using UnityEngine;

namespace ValheimEncounters
{
    internal class GroveFire : MonoBehaviour
    {
        private const string FxRpc = "VE_FireFx";

        private ZNetView m_nview;
        private Fireplace m_fireplace;

        private void Awake()
        {
            m_nview = GetComponent<ZNetView>();
            m_fireplace = GetComponent<Fireplace>();
            if (m_nview == null || m_nview.GetZDO() == null) { return; }

            m_nview.Register<int>(FxRpc, RPC_Fx);
            InvokeRepeating(nameof(UpdateFlame), 0f, 1f);
            InvokeRepeating(nameof(RedrawOnChange), 0.25f, 0.25f);
        }

        private static readonly System.Reflection.MethodInfo updateState = AccessTools.Method(typeof(Fireplace), "UpdateState");
        private int shownState = -1;

        private void RedrawOnChange()
        {
            if (!Valid || m_fireplace == null || updateState == null) { return; }
            int state = m_nview.GetZDO().GetInt(ZDOVars.s_state, 1);
            if (state == shownState) { return; }
            shownState = state;
            updateState.Invoke(m_fireplace, null);
        }

        private void UpdateFlame()
        {
            if (!Valid || !m_nview.IsOwner() || m_fireplace == null) { return; }

            EncounterStone stone = Stone;
            bool lit = stone != null && stone.Participants().Count > 0;
            int state = lit ? 1 : 0;
            if (m_nview.GetZDO().GetInt(ZDOVars.s_state, 1) != state) { m_nview.GetZDO().Set(ZDOVars.s_state, state); }
            RedrawOnChange();
        }

        private bool Valid { get { return m_nview != null && m_nview.IsValid(); } }

        private ZDOID stoneId = ZDOID.None;

        private EncounterStone Stone
        {
            get
            {
                if (!Valid || ZNetScene.instance == null) { return null; }
                if (stoneId == ZDOID.None || ZDOMan.instance.GetZDO(stoneId) == null)
                {
                    ZDO stone = StoneLinks.StoneNearFire(transform.position);
                    stoneId = stone != null ? stone.m_uid : ZDOID.None;
                }
                GameObject go = stoneId != ZDOID.None ? ZNetScene.instance.FindInstance(stoneId) : null;
                return go != null ? go.GetComponent<EncounterStone>() : null;
            }
        }

        private const int FxJoin = 0;
        private const int FxLeave = 1;

        internal const string LeaveSound = "fx_candle_off";

        internal void PlayJoinEffect()
        {
            if (Valid) { m_nview.InvokeRPC(ZNetView.Everybody, FxRpc, FxJoin); }
        }

        internal void PlayLeaveEffect()
        {
            if (Valid) { m_nview.InvokeRPC(ZNetView.Everybody, FxRpc, FxLeave); }
        }

        private void RPC_Fx(long sender, int kind)
        {
            UpdateFlame();
            if (kind == FxLeave)
            {
                Effects.PlaySound(LeaveSound, transform.position);
                return;
            }
            if (m_fireplace != null) { m_fireplace.m_fuelAddedEffects.Create(transform.position, transform.rotation); }
        }

        internal string HoverText()
        {
            EncounterStone stone = Stone;
            if (stone == null || stone.State != EncounterStone.StateIdle) { return string.Empty; }

            string text = stone.ParticipantLine();

            Player local = Player.m_localPlayer;
            if (local == null || !stone.AcceptingParticipants) { return text; }

            string use = "[<color=yellow><b>" + Localization.instance.Localize("$KEY_Use") + "</b></color>] ";
            if (stone.IsParticipant(local.GetPlayerID()))
            {
                return EncounterStone.Join(text, "<color=#d0c0a0>You have stoked the flames</color>\n" + use + "Smother flames", "\n\n");
            }
            return EncounterStone.Join(text, use + "Stoke the flames", "\n\n");
        }

        internal bool Interact(Humanoid user, bool hold)
        {
            if (hold) { return false; }

            Player player = user as Player;
            if (player == null || player != Player.m_localPlayer) { return false; }

            EncounterStone stone = Stone;
            if (stone == null || stone.State != EncounterStone.StateIdle) { return false; }

            player.DoInteractAnimation(gameObject);
            if (stone.IsParticipant(player.GetPlayerID())) { stone.RequestLeave(player); }
            else { stone.RequestJoin(player); }
            return true;
        }

        private static GroveFire Of(Fireplace fireplace)
        {
            return fireplace != null ? fireplace.GetComponent<GroveFire>() : null;
        }

        [HarmonyPatch(typeof(Fireplace), nameof(Fireplace.GetHoverText))]
        internal static class HoverTextPatch
        {
            [HarmonyPrefix]
            private static bool Prefix(Fireplace __instance, ref string __result)
            {
                GroveFire fire = Of(__instance);
                if (fire == null) { return true; }
                __result = fire.HoverText();
                return false;
            }
        }

        [HarmonyPatch(typeof(Fireplace), nameof(Fireplace.GetHoverName))]
        internal static class HoverNamePatch
        {
            [HarmonyPrefix]
            private static bool Prefix(Fireplace __instance, ref string __result)
            {
                if (Of(__instance) == null) { return true; }
                __result = string.Empty;
                return false;
            }
        }

        [HarmonyPatch(typeof(Fireplace), nameof(Fireplace.Interact))]
        internal static class InteractPatch
        {
            [HarmonyPrefix]
            private static bool Prefix(Fireplace __instance, Humanoid __0, bool __1, ref bool __result)
            {
                GroveFire fire = Of(__instance);
                if (fire == null) { return true; }
                __result = fire.Interact(__0, __1);
                return false;
            }
        }

        [HarmonyPatch(typeof(Fireplace), nameof(Fireplace.UseItem))]
        internal static class UseItemPatch
        {
            [HarmonyPrefix]
            private static bool Prefix(Fireplace __instance, ref bool __result)
            {
                if (Of(__instance) == null) { return true; }
                __result = false;
                return false;
            }
        }
    }
}
