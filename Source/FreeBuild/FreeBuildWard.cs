using System;
using System.Collections.Generic;
using HarmonyLib;
using Jotunn.Configs;
using Jotunn.Entities;
using Jotunn.Managers;
using PraetorisClient.CreatureOwnership;
using Splatform;
using UnityEngine;

namespace PraetorisClient
{
    public sealed class FreeBuildWard : MonoBehaviour, Hoverable, Interactable, TextReceiver
    {
        internal const string PrefabName = "PraetorisFreeBuildWard";
        private const string EditRpc = "Praetoris_FreeBuildWardEdit";
        private const string ReplyRpc = "Praetoris_FreeBuildWardReply";
        private static readonly int Builders = "Praetoris_FreeBuildAccounts".GetStableHashCode();
        private static readonly List<FreeBuildWard> Loaded = new();
        [SerializeField] private CircleProjector _marker = null!;
        [SerializeField] private GameObject _effect = null!;
        private ZNetView _view = null!;
        private string _list = "";
        private string[] _accounts = Array.Empty<string>();
        private string _editingList = "";

        internal static bool HasLoadedWards => Loaded.Count > 0;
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
            Loaded.Add(this);
            InvokeRepeating(nameof(UpdateMarker), 0f, 0.5f);
        }

        private void OnDestroy() => Loaded.Remove(this);

        private void UpdateMarker()
        {
            bool active = _view.IsValid() && _view.GetZDO().GetBool(ZDOVars.s_enabled);
            _marker.m_radius = Radius;
            _marker.gameObject.SetActive(active);
            _effect.SetActive(active);
        }

        internal static bool Permits(Vector3 point)
        {
            foreach (FreeBuildWard ward in Loaded)
            {
                if (!ward._view.IsValid() || Utils.DistanceXZ(ward.transform.position, point) >= Radius) continue;
                ZDO data = ward._view.GetZDO();
                if (!data.GetBool(ZDOVars.s_enabled)) continue;
                string list = data.GetString(Builders);
                if (ward._list != list)
                {
                    ward._list = list;
                    ward._accounts = list.Split(',');
                }
                PlatformUserID account = PlatformManager.DistributionPlatform.LocalUser.PlatformUserID;
                if (account != PlatformUserID.None && Array.IndexOf(ward._accounts, account.ToString()) >= 0) return true;
            }
            return false;
        }

        public string GetHoverName() => "Free Build Ward";
        public float GetHoverOffset() => 0f;
        public string GetHoverText()
        {
            if (_view == null || !_view.IsValid()) return "";
            ZDO data = _view.GetZDO();
            string status = data.GetBool(ZDOVars.s_enabled) ? "active" : "inactive";
            string text = $"Free Build Ward ({status}, {Radius:0.#} m)";
            if (LocalAdmin)
                text += "\nBuilders: " + data.GetString(Builders) +
                    "\n[$KEY_Use] Activate / deactivate\n[$KEY_AltPlace + $KEY_Use] Edit permitted builders";
            return Localization.instance.Localize(text);
        }

        public bool Interact(Humanoid human, bool hold, bool alt)
        {
            if (hold || !LocalAdmin || !_view.IsValid()) return false;
            if (alt)
            {
                _editingList = _view.GetZDO().GetString(Builders);
                TextInput.instance.RequestText(this, "Builders: online names or listed IDs, separated by commas", 2048);
            }
            else RequestEdit(_view.GetZDO().GetBool(ZDOVars.s_enabled) ? "off" : "on", "");
            return true;
        }

        public bool UseItem(Humanoid user, ItemDrop.ItemData item) => false;
        public string GetText() => _editingList;
        public void SetText(string text) => RequestEdit("builders", text);

        private void RequestEdit(string action, string text)
        {
            if (!_view.IsValid() || !LocalAdmin) return;
            ZDOID id = _view.GetZDO().m_uid;
            string expected = action == "builders" ? _editingList : "";
            if (ZNet.instance.IsServer()) Notice(Edit(id, action, text, expected));
            else ZNet.instance.GetServerRPC()?.Invoke(EditRpc, id, action, text, expected);
        }

        [HarmonyPatch(typeof(ZNet), "OnNewConnection")]
        private static class RegisterEdit
        {
            private static void Postfix(ZNetPeer peer)
            {
                if (ZNet.instance.IsServer())
                    peer.m_rpc.Register<ZDOID, string, string, string>(EditRpc, (rpc, id, action, text, expected) =>
                    {
                        if (peer.IsReady() && ZNet.instance.IsAdmin(PlayerResolver.SafeHostName(peer)))
                            rpc.Invoke(ReplyRpc, Edit(id, action, text, expected));
                    });
                else peer.m_rpc.Register<string>(ReplyRpc, (rpc, message) => Notice(message));
            }
        }

        private static void Notice(string message) => Player.m_localPlayer?.Message(MessageHud.MessageType.Center, message);

        private static string Edit(ZDOID id, string action, string text, string expected)
        {
            ZDO data = ZDOMan.instance.GetZDO(id);
            if (data == null || data.GetPrefab() != PrefabName.GetStableHashCode()) return "Ward unavailable.";
            if (action == "builders")
            {
                if (text.Length > 2048) return "Builder list is too long.";
                if (data.GetString(Builders) != expected) return "Builder list changed. Open it again.";
                HashSet<string> existing = new(expected.Split(','));
                SortedSet<string> accounts = new(StringComparer.Ordinal);
                foreach (string entry in text.Split(','))
                {
                    string query = entry.Trim();
                    if (query.Length == 0) continue;
                    if (existing.Contains(query)) { accounts.Add(query); continue; }
                    string? match = null;
                    foreach (ZNet.PlayerInfo player in ZNet.instance.GetPlayerList())
                    {
                        PlatformUserID account = player.m_userInfo.m_id;
                        if (account == PlatformUserID.None || (!string.Equals(player.m_name, query, StringComparison.OrdinalIgnoreCase)
                            && account.ToString() != query)) continue;
                        if (match != null && match != account.ToString()) return "Ambiguous name. Enter the platform ID.";
                        match = account.ToString();
                    }
                    if (match == null) return "Unknown builder: " + query;
                    accounts.Add(match);
                }
                string list = string.Join(",", accounts);
                if (list.Length > 2048) return "Builder list is too long.";
                data.SetOwner(ZDOMan.GetSessionID());
                data.Set(Builders, list);
            }
            else if (action == "on" || action == "off")
            {
                data.SetOwner(ZDOMan.GetSessionID());
                data.Set(ZDOVars.s_enabled, action == "on");
            }
            else return "Unknown ward setting.";
            ZDOMan.instance.ForceSendZDO(id);
            return "Free Build Ward updated.";
        }
    }
}
