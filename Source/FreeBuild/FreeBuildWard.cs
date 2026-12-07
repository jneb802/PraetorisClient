using System.Collections.Generic;
using HarmonyLib;
using Jotunn.Configs;
using Jotunn.Entities;
using Jotunn.Managers;
using PraetorisClient.CreatureOwnership;
using UnityEngine;

namespace PraetorisClient
{
    public sealed class FreeBuildWard : MonoBehaviour, Hoverable, Interactable
    {
        internal const string PrefabName = "PraetorisFreeBuildWard";
        private const string ActiveRpc = "Praetoris_FreeBuildWardActive";
        private const string ReplyRpc = "Praetoris_FreeBuildWardReply";
        // Wards are indexed by zone, so a check reads only the wards in the zones that its radius can reach.
        private static readonly Dictionary<Vector2s, List<FreeBuildWard>> Loaded = new();
        [SerializeField] private CircleProjector _marker = null!;
        [SerializeField] private GameObject _effect = null!;
        private ZNetView _view = null!;
        private Vector2s _zone;

        // Only a listed player runs ward checks. The server sets the permission (FreeBuildBuilders).
        internal static bool Active => FreeBuildBuilders.LocalPermitted && Loaded.Count > 0;
        internal static bool LocalAdmin => ZNet.instance != null &&
            (ZNet.instance.IsServer() || SynchronizationManager.Instance.PlayerIsAdmin);
        private static float Radius => Mathf.Max(1f, PraetorisClientPlugin.CreatureOwnerWardRadius.Value);

        internal static void Register()
        {
            CustomPiece piece = new(PrefabName, "guard_stone", new PieceConfig
            {
                Name = "Free Build Ward",
                Enabled = false,
                Description = "Allows listed event builders to build without materials inside the marked area.",
                PieceTable = PieceTables.Hammer,
                Category = PieceCategories.Misc,
                Requirements = new[] { new RequirementConfig("RoundLog", 10) }
            });
            GameObject prefab = piece.PiecePrefab;
            PrivateArea area = prefab.GetComponent<PrivateArea>();
            // Unity copies public or serialized fields to each placed ward.
            FreeBuildWard ward = prefab.AddComponent<FreeBuildWard>();
            ward._marker = area.m_areaMarker;
            ward._effect = area.m_enabledEffect;
            ward._marker.gameObject.SetActive(false);
            ward._effect.SetActive(false);
            DestroyImmediate(area);
            CreatureOwnerWardPiece.RemoveInheritedPlacementColliders(prefab);
            PieceManager.Instance.AddPiece(piece);
            PrefabManager.OnVanillaPrefabsAvailable -= Register;
        }

        private void Start()
        {
            _view = GetComponent<ZNetView>();
            if (!_view.IsValid()) return;
            _zone = ZoneSystem.GetZone(transform.position);
            if (!Loaded.TryGetValue(_zone, out List<FreeBuildWard> wards)) Loaded[_zone] = wards = new List<FreeBuildWard>();
            wards.Add(this);
            InvokeRepeating(nameof(UpdateMarker), 0f, 0.5f);
        }

        private void OnDestroy()
        {
            if (!Loaded.TryGetValue(_zone, out List<FreeBuildWard> wards) || !wards.Remove(this)) return;
            if (wards.Count == 0) Loaded.Remove(_zone);
        }

        private void UpdateMarker()
        {
            bool active = _view.IsValid() && _view.GetZDO().GetBool(ZDOVars.s_enabled);
            _marker.m_radius = Radius;
            _marker.gameObject.SetActive(active);
            _effect.SetActive(active);
        }

        internal static bool Permits(Vector3 point)
        {
            if (!Active) return false;
            Vector2s zone = ZoneSystem.GetZone(point);
            int reach = Mathf.CeilToInt(Radius / ZoneSystem.c_ZoneSize);
            for (int x = zone.x - reach; x <= zone.x + reach; x++)
                for (int y = zone.y - reach; y <= zone.y + reach; y++)
                {
                    if (!Loaded.TryGetValue(new Vector2s(x, y), out List<FreeBuildWard> wards)) continue;
                    foreach (FreeBuildWard ward in wards)
                        if (ward.Covers(point)) return true;
                }
            return false;
        }

        private bool Covers(Vector3 point) => _view.IsValid() &&
            Utils.DistanceXZ(transform.position, point) < Radius && _view.GetZDO().GetBool(ZDOVars.s_enabled);

        public string GetHoverName() => "Free Build Ward";
        public float GetHoverOffset() => 0f;
        public string GetHoverText()
        {
            if (_view == null || !_view.IsValid()) return "";
            string status = _view.GetZDO().GetBool(ZDOVars.s_enabled) ? "active" : "inactive";
            string text = $"Free Build Ward ({status}, {Radius:0.#} m)";
            if (LocalAdmin)
                text += "\nBuilders: server list " + FreeBuildBuilders.FileName + "\n[$KEY_Use] Activate / deactivate";
            return Localization.instance.Localize(text);
        }

        public bool Interact(Humanoid human, bool hold, bool alt)
        {
            if (hold || alt || !LocalAdmin || !_view.IsValid()) return false;
            ZDOID id = _view.GetZDO().m_uid;
            bool active = !_view.GetZDO().GetBool(ZDOVars.s_enabled);
            if (ZNet.instance.IsServer()) Notice(SetActive(id, active));
            else ZNet.instance.GetServerRPC()?.Invoke(ActiveRpc, id, active);
            return true;
        }

        public bool UseItem(Humanoid user, ItemDrop.ItemData item) => false;

        [HarmonyPatch(typeof(ZNet), "OnNewConnection")]
        private static class RegisterActive
        {
            private static void Postfix(ZNetPeer peer)
            {
                if (ZNet.instance.IsServer())
                    peer.m_rpc.Register<ZDOID, bool>(ActiveRpc, (rpc, id, active) =>
                    {
                        if (peer.IsReady() && ZNet.instance.IsAdmin(PlayerResolver.SafeHostName(peer)))
                            rpc.Invoke(ReplyRpc, SetActive(id, active));
                    });
                else peer.m_rpc.Register<string>(ReplyRpc, (rpc, message) => Notice(message));
            }
        }

        private static void Notice(string message) => Player.m_localPlayer?.Message(MessageHud.MessageType.Center, message);

        private static string SetActive(ZDOID id, bool active)
        {
            ZDO data = ZDOMan.instance.GetZDO(id);
            if (data == null || data.GetPrefab() != PrefabName.GetStableHashCode()) return "Ward unavailable.";
            data.SetOwner(ZDOMan.GetSessionID());
            data.Set(ZDOVars.s_enabled, active);
            ZDOMan.instance.ForceSendZDO(id);
            return active ? "Free Build Ward activated." : "Free Build Ward deactivated.";
        }
    }
}
