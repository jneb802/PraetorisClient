#nullable disable
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using ValheimFortress;

namespace ValheimEncounters
{
    internal partial class EncounterStone : MonoBehaviour, Hoverable, Interactable
    {
        internal const string EncounterKey = "VE_encounter";
        internal const string StateKey = "VE_state";
        internal const string HandleKey = "VE_handle";
        internal const string PropsKey = "VE_props";
        internal const string ParticipantsKey = "VE_participants";
        internal const string LeftAtKey = "VE_leftAt";

        internal const string RewardsKey = "VE_rewards";
        internal const string TiersKey = "VE_tiers";
        internal const string WaveKillsKey = "VE_wave_kills";
        internal const string RollsKey = "VE_rolls";
        internal const string ExtraKey = "VE_extra";
        internal const string PaidKey = "VE_paid";
        internal const string EarnedKey = "VE_earned";
        internal const string ClosedKey = "VE_closed";
        internal const string PileKey = "VE_pile_of";
        internal const string PayersKey = "VE_payers";
        internal const string TerrainKey = "VE_terrain";
        internal const string FlattenedKey = "VE_flattened";
        internal const string PendingKey = "VE_pending";
        internal const string BiomeKey = "VE_biome";
        internal const string LocationNameKey = "VE_location";
        internal const string LocationInnerKey = "VE_loc_inner";
        internal const string LocationOuterKey = "VE_loc_outer";
        internal const string OpenLevelKey = "VE_open";
        internal const string LocationPosKey = "VE_location_pos";
        internal const string SpentAtKey = "VE_spent_at";
        internal const string SkyKey = "VE_sky";
        internal const string SkyPiecesKey = "VE_sky_pieces";

        internal const int StateIdle = 0;
        internal const int StateActive = 1;
        internal const int StateSpent = 2;
        internal const int StateSinking = 3;

        private const string AskRpc = "VE_Ask";
        private const string JoinRpc = "VE_Join";
        private const string LeaveRpc = "VE_Leave";
        private const string TellRpc = "VE_Tell";
        private const string UnboundRpc = "VE_Unbound";

        private const string LeaveWarnEffect = "fx_leviathan_reaction";
        private static readonly float[] LeaveWarnSeconds = { 3f, 7f, 8f, 9f };
        private int leaveWarnsPlayed;
        private const float TellRadius = 60f;
        private const float StateCacheSeconds = 0.5f;
        private const float WinSinkDelaySeconds = 3f;

        private ZNetView m_nview;
        private bool hidden;
        private GameObject noBuildZone;
        private int shownProgress = -1;
        private int missingRunTicks;
        private const int MissingRunTicksToFail = 3;
        private bool sinkingHere;
        private bool winPending;

        private VFChallengeState cachedState;
        private string cachedHandle;
        private float cachedAt = float.NegativeInfinity;

        private void Awake()
        {
            m_nview = GetComponent<ZNetView>();
            if (m_nview == null || m_nview.GetZDO() == null) { return; }

            m_nview.Register<long, string, bool>(AskRpc, RPC_Ask);
            m_nview.Register<long, string>(JoinRpc, RPC_Join);
            m_nview.Register<long, bool>(LeaveRpc, RPC_Leave);
            m_nview.Register<string>(TellRpc, RPC_Tell);
            m_nview.Register(UnboundRpc, RPC_Unbound);
            m_nview.Register<long>(SkyAskRpc, RPC_SkyAsk);

            if (m_nview.GetZDO().GetInt(StateKey, StateIdle) == StateSpent) { Hide(); }
            if (Pending) { Hide(); StartCoroutine(SettleWhenLoaded()); }

            StoneRegistry.Register(m_nview.GetZDO().m_uid);
            glows = GetComponentsInChildren<Light>(true);
            SetGlow(false);
            InvokeRepeating(nameof(Tick), 1f, 1f);
            Invoke(nameof(BuildSkyEarly), 0f);
        }

        private void BuildSkyEarly() { if (Valid && !Pending) { UpdateSkyPieces(State); } }

        private bool Valid { get { return m_nview != null && m_nview.IsValid(); } }

        private EncounterDefinition Definition => Valid ? EncounterDefinitions.For(m_nview.GetZDO().GetString(EncounterKey, string.Empty)) : null;

        private bool Closed => Valid && m_nview.GetZDO().GetBool(ClosedKey, false);

        internal static bool RunOver(ZDO zdo) => zdo.GetInt(StateKey, StateIdle) == StateActive
            && (zdo.GetBool(ClosedKey, false) || zdo.GetInt(SkyStageKey, SkyNone) == SkyEnding || zdo.GetInt(SkyStageKey, SkyNone) != SkyNone && CaveKeep.AnyAway(zdo));

        internal int State { get { return m_nview.GetZDO().GetInt(StateKey, StateIdle); } }

        internal struct Participant
        {
            internal long Id;
            internal string Name;
        }

        internal List<Participant> Participants()
        {
            List<Participant> list = new List<Participant>();
            if (!Valid) { return list; }

            string raw = m_nview.GetZDO().GetString(ParticipantsKey, string.Empty);
            if (raw.Length == 0) { return list; }

            foreach (string entry in raw.Split(';'))
            {
                int bar = entry.IndexOf('|');
                long id;
                if (bar <= 0 || !long.TryParse(entry.Substring(0, bar), out id)) { continue; }
                list.Add(new Participant { Id = id, Name = entry.Substring(bar + 1) });
            }
            return list;
        }

        internal bool IsParticipant(long playerId)
        {
            return Participants().Any(p => p.Id == playerId);
        }

        internal bool AcceptingParticipants { get { return Valid && (State == StateIdle || State == StateActive); } }

        internal string ParticipantLine()
        {
            List<Participant> list = Participants();
            if (list.Count == 0) { return string.Empty; }
            return "<color=#d0c0a0>Players (" + list.Count + "): " + string.Join(", ", list.Select(p => p.Name).ToArray()) + "</color>";
        }

        private int AddParticipants(IEnumerable<KeyValuePair<long, string>> players)
        {
            List<Participant> current = Participants();
            List<string> entries = current.Select(p => p.Id + "|" + p.Name).ToList();
            int added = 0;

            foreach (KeyValuePair<long, string> player in players)
            {
                if (player.Key == 0L || current.Any(p => p.Id == player.Key)) { continue; }
                string clean = string.IsNullOrEmpty(player.Value) ? "Viking" : player.Value.Replace("|", "").Replace(";", "");
                entries.Add(player.Key + "|" + clean);
                current.Add(new Participant { Id = player.Key, Name = clean });
                added++;
            }

            if (added > 0) { m_nview.GetZDO().Set(ParticipantsKey, string.Join(";", entries.ToArray())); }
            return added;
        }

        private bool AddParticipant(long playerId, string name)
        {
            return AddParticipants(new[] { new KeyValuePair<long, string>(playerId, name) }) > 0;
        }

        private List<KeyValuePair<long, string>> PlayersInArena(float radius, long triggerId, string triggerName)
        {
            List<KeyValuePair<long, string>> inside = new List<KeyValuePair<long, string>> { new KeyValuePair<long, string>(triggerId, triggerName) };
            Vector3 center = transform.position;
            foreach (Player player in Player.GetAllPlayers())
            {
                if (player == null || player.IsDead()) { continue; }
                Vector3 delta = player.transform.position - center;
                delta.y = 0f;
                if (delta.sqrMagnitude <= radius * radius) { inside.Add(new KeyValuePair<long, string>(player.GetPlayerID(), player.GetPlayerName())); }
            }
            return inside;
        }

        internal void RequestJoin(Player player)
        {
            if (Valid) { m_nview.InvokeRPC(JoinRpc, player.GetPlayerID(), player.GetPlayerName()); }
        }

        internal void RequestLeave(Player player, bool leftArena = false)
        {
            if (Valid) { m_nview.InvokeRPC(LeaveRpc, player.GetPlayerID(), leftArena); }
        }

        private void UnbindPlayer(int state)
        {
            Player player = Player.m_localPlayer;
            EncounterDefinition def = Definition;
            if (state != StateIdle || player == null || def == null || !IsParticipant(player.GetPlayerID())) return;
            if (Utils.DistanceXZ(player.transform.position, transform.position) <= def.ArenaRadius) return;
            RequestLeave(player, leftArena: true);
        }

        private void RPC_Join(long sender, long playerId, string name)
        {
            if (!m_nview.IsOwner() || !AcceptingParticipants) { return; }
            if (!AddParticipant(playerId, name)) { return; }

            GroveFire fire = FireInstance();
            if (fire != null) { fire.PlayJoinEffect(); }
        }

        private void RPC_Leave(long sender, long playerId, bool leftArena)
        {
            if (!m_nview.IsOwner() || !AcceptingParticipants) { return; }
            if (!RemoveParticipant(playerId)) { return; }

            if (leftArena)
            {
                m_nview.InvokeRPC(sender, UnboundRpc);
                return;
            }
            GroveFire fire = FireInstance();
            if (fire != null) { fire.PlayLeaveEffect(); }
        }

        private void RPC_Unbound(long sender)
        {
            Player player = Player.m_localPlayer;
            if (player == null) return;
            Effects.PlaySound(GroveFire.LeaveSound, player.transform.position);
        }

        private bool RemoveParticipant(long playerId)
        {
            List<Participant> current = Participants();
            if (!current.Any(p => p.Id == playerId)) { return false; }
            m_nview.GetZDO().Set(ParticipantsKey, string.Join(";", current.Where(p => p.Id != playerId)
                .Select(p => p.Id + "|" + p.Name).ToArray()));
            return true;
        }

        private void EnsureFire()
        {
            ZDO zdo = m_nview.GetZDO();
            ZDOID linked = StoneLinks.FireOf(zdo);
            if (linked != ZDOID.None && ZDOMan.instance != null && ZDOMan.instance.GetZDO(linked) != null) { return; }

            ZDO near = StoneLinks.FireNear(transform.position);
            if (near != null) { StoneLinks.SetFire(zdo, near.m_uid); return; }

            EncounterDefinition def = Definition;
            if (def == null) { return; }
            ZDOID fire = EncounterArena.SpawnFire(def, transform, zdo.m_uid, sunk: false);
            if (fire != ZDOID.None) { StoneLinks.SetFire(zdo, fire); }
        }

        private VFChallengeDefinition SelectChallenge(EncounterDefinition def, int participantCount)
        {
            VFChallengeDefinition challenge = def.Challenge;
            if (challenge != null) { challenge.HoldRewardsUntilClaimed = API.SupportsClaim; }
            return challenge;
        }

        private GroveFire FireInstance()
        {
            ZDOID id = StoneLinks.FireOf(m_nview.GetZDO());
            if (id == ZDOID.None || ZNetScene.instance == null) { return null; }
            GameObject go = ZNetScene.instance.FindInstance(id);
            return go != null ? go.GetComponent<GroveFire>() : null;
        }

        public string GetHoverName()
        {
            if (!Valid || State == StateSpent) { return string.Empty; }
            EncounterDefinition def = Definition;
            return def != null ? def.Name : "Ancient Stone";
        }

        public float GetHoverOffset() { return 0f; }

        public string GetHoverText()
        {
            if (!Valid || State == StateSpent || hidden) { return string.Empty; }

            string name = GetHoverName();
            string text = name.Length > 0 ? "<b>" + name + "</b>" : string.Empty;
            text = Join(text, StatusLine(), "\n");
            return Join(text, Prompt(), "\n\n");
        }

        internal static string Join(string a, string b, string separator)
        {
            if (a.Length == 0) { return b; }
            if (b.Length == 0) { return a; }
            return a + separator + b;
        }

        private string StatusLine()
        {
            if (!API.IsAvailable || !API.SupportsHandles)
            {
                return string.Empty;
            }
            if (Definition == null) { return string.Empty; }

            switch (State)
            {
                case StateActive when Closed:
                    return string.Empty;

                case StateActive when SkyStage != SkyNone:
                    string sky = SkyStage == SkyOpen ? "The way up is open" : SkyStage == SkyFight ? "The final wave is fought above" : SkyStage == SkyEnding ? "The fight above is over" : "The sky is cleared";
                    return Join("<color=#ff6060>" + sky + "</color>", ParticipantLine(), "\n");

                case StateActive:
                    VFChallengeState state = StateFor(m_nview.GetZDO().GetString(HandleKey, string.Empty));
                    string wave = state == null || !state.Exists ? "Encounter active"
                        : state.Starting ? string.Empty
                        : "Wave " + state.Phase + "/" + state.Phases + ": " + state.Alive + " remaining";
                    string line = wave.Length > 0 ? "<color=#ff6060>" + wave + "</color>" : string.Empty;
                    if (state != null && (state.Claimable || state.Completed || state.Stopped)) { line = string.Empty; }
                    line = Join(line, ParticipantLine(), "\n");
                    double remaining = SecondsUntilAbandoned();
                    if (remaining >= 0d)
                    {
                        line = Join(line, "<color=#ff9040>Return to arena (" + Mathf.CeilToInt((float)remaining) + ")</color>", "\n");
                    }
                    return line;

                case StateSinking:
                    return string.Empty;

                default:
                    return string.Empty;
            }
        }

        private string Prompt()
        {
            if (State == StateActive && Definition != null && API.SupportsClaim) { return ActivePrompt(); }
            if (State != StateIdle || Definition == null || !API.SupportsHandles) { return string.Empty; }
            if (Participants().Count == 0) { return "<color=#d0c0a0>Stoke the flames</color>"; }
            return Join(ParticipantLine(), "[<color=yellow><b>" + Localization.instance.Localize("$KEY_Use") + "</b></color>] Begin encounter", "\n");
        }

        private string ActivePrompt()
        {
            Player local = Player.m_localPlayer;
            if (Closed || local == null || !IsParticipant(local.GetPlayerID())) { return string.Empty; }
            string use = Localization.instance.Localize("$KEY_Use");
            string abandon = ClientConfig.AbandonKeyName();
            string prompt = string.Empty;
            if (SkyStage != SkyNone)
            {
                if (abandon.Length == 0 || winPending || SkyStage == SkyEnding || AnyBoundInSky()) { return string.Empty; }
                return "[<color=yellow><b>" + abandon + " + " + use + "</b></color>] Abandon";
            }
            VFChallengeState run = StateFor(m_nview.GetZDO().GetString(HandleKey, string.Empty));
            if (CanClaim(run))
            {
                prompt = "[<color=yellow><b>" + use + "</b></color>] Claim reward\n";
            }
            if (abandon.Length == 0 || winPending || run == null || run.Claimable || run.Completed) { return prompt.TrimEnd('\n'); }
            EncounterDefinition def = Definition;
            string label = def != null && def.PaysRewards && EarnedPercent(run, def) > m_nview.GetZDO().GetInt(PaidKey, 0) ? "Abandon/Claim Partial" : "Abandon";
            return prompt + "[<color=yellow><b>" + abandon + " + " + use + "</b></color>] " + label;
        }

        private VFChallengeState StateFor(string handle)
        {
            if (string.IsNullOrEmpty(handle)) { return null; }
            if (handle == cachedHandle && Time.time - cachedAt < StateCacheSeconds) { return cachedState; }

            cachedHandle = handle;
            cachedAt = Time.time;
            cachedState = API.GetChallengeState(handle);
            return cachedState;
        }

        public bool Interact(Humanoid user, bool hold, bool alt)
        {
            if (hold || !Valid || State == StateSpent) { return false; }

            Player player = user as Player;
            if (player == null || player != Player.m_localPlayer) { return false; }

            player.DoInteractAnimation(gameObject);
            m_nview.InvokeRPC(AskRpc, player.GetPlayerID(), player.GetPlayerName(), ClientConfig.AbandonHeld());
            return true;
        }

        public bool UseItem(Humanoid user, ItemDrop.ItemData item) { return false; }

        private void RPC_Ask(long sender, long playerId, string playerName, bool abandon)
        {
            if (!m_nview.IsOwner()) { return; }

            switch (State)
            {
                case StateActive: AskWhileActive(sender, playerId, playerName, abandon); return;
                case StateSinking:
                case StateSpent: return;
            }

            EncounterDefinition def = Definition;
            if (def == null || !API.IsAvailable || !API.SupportsHandles)
            {
                return;
            }

            Vector3 center = transform.position;

            ZDO zdo = m_nview.GetZDO();
            if (Participants().Count == 0)
            {
                Tell(sender, "Stoke the flames");
                return;
            }

            if (def.ClearAreaOnStart)
            {
                int hits = EncounterArena.ClearArea(center, def.ArenaRadius, def.ClearAreaDamage, def.ClearAreaToolTier);
                Jotunn.Logger.LogInfo($"Cleared the arena: {hits} hit(s) within {def.ArenaRadius} m");
            }

            if (def.ClearMistRadius > 0f) { MistClearing.Clear(center, def.ClearMistRadius); }

            EnsureFire();
            List<ZDOID> ring = EncounterArena.SpawnArena(def, center, zdo.m_uid);
            List<ZDOID> props = new List<ZDOID>(ring);
            ZDOID fireId = StoneLinks.FireOf(zdo);
            if (fireId != ZDOID.None) { props.Add(fireId); }

            if (def.SkyReward != null && def.SkyReward.Pieces != null)
            {
                SettleSkyPieces(null);
                zdo.Set(SkyPiecesKey, EncounterArena.Encode(SkyRewards.SpawnGhosts(def.SkyReward, zdo.m_uid, transform.position, transform.rotation)));
                zdo.Set(SkyKey, 0);
            }

            SkyCleanup();
            RemoveSkyKeys(zdo);
            zdo.Set(RollsKey, 0);
            zdo.Set(EarnedKey, 0);

            zdo.Set(StateKey, StateActive);
            zdo.Set(HandleKey, string.Empty);
            zdo.Set(StartAtKey, ZNet.instance.GetTime().Ticks + (long)(ChallengeStartDelaySeconds * System.TimeSpan.TicksPerSecond));
            missingRunTicks = 0;
            zdo.Set(PropsKey, EncounterArena.Encode(props));
            zdo.RemoveLong(LeftAtKey.GetStableHashCode());
            winPending = false;

            if (def.ArenaSpiralSeconds > 0f && ring.Count > 1)
            {
                StartCoroutine(SpiralRise(def, ring, center));
            }
            else
            {
                EncounterArena.Lift(ring, def.SinkDepth, def.RiseSeconds, def.RewardEffect, center, def.ArenaNoCollideSeconds);
                StartCoroutine(CommitAfter(ring, def.RiseSeconds + 0.5f));
            }

        }

        private const float ChallengeStartDelaySeconds = 3f;
        private const string StartAtKey = "VE_start_at";

        private void StartPendingChallenge()
        {
            ZDO zdo = m_nview.GetZDO();
            if (ZNet.instance == null || ZNet.instance.GetTime().Ticks < zdo.GetLong(StartAtKey, 0L)) { return; }

            EncounterDefinition def = Definition;
            string handle = string.Empty;
            if (def != null && API.IsAvailable)
            {
                Vector3 center = transform.position;
                Vector3[] points = EncounterDefinitions.SpawnRing(center, def.SpawnRadius, def.SpawnPoints);
                Vector3 reward = center + transform.forward * 2f + Vector3.up * 0.5f;
                VFChallengeDefinition challenge = SelectChallenge(def, Participants().Count);
                if (def.Waves != null && def.Waves.Count > 0)
                {
                    challenge = WaveRoller.Roll(def, def.Waves, challenge, out string waveKills, out string summary);
                    zdo.Set(WaveKillsKey, waveKills);
                    Jotunn.Logger.LogInfo($"[Waves] {def.Location}: {summary}");
                }
                zdo.Set(PayersKey, Mathf.Max(1, Participants().Count));
                zdo.Set(PaidKey, 0);
                if (challenge != null) { challenge.SuppressAnnouncements = !def.ShowAnnouncements; }
                handle = API.StartChallenge(challenge, points, reward);
            }
            if (string.IsNullOrEmpty(handle))
            {
                Fail();
                return;
            }
            zdo.Set(HandleKey, handle);
            zdo.Set(StartAtKey, 0L);
            missingRunTicks = 0;
        }

        private void AskWhileActive(long sender, long playerId, string playerName, bool abandon)
        {
            if (!IsParticipant(playerId)) { Tell(sender, "You were not invited"); return; }
            if (winPending || Closed) { return; }
            bool sky = SkyStage != SkyNone;
            if (sky && (SkyStage == SkyEnding || AnyBoundInSky())) { return; }

            string handle = m_nview.GetZDO().GetString(HandleKey, string.Empty);
            VFChallengeState run = API.IsAvailable ? API.GetChallengeState(handle) : null;
            if (abandon && (sky || !(run != null && (run.Claimable || run.Completed))))
            {
                Fail(abandoned: true);
                return;
            }
            if (sky || !CanClaim(run)) { return; }

            API.ClaimChallenge(handle);
        }

        private static bool CanClaim(VFChallengeState run)
        {
            if (run == null || !run.Exists || !API.SupportsClaim || run.Completed || run.Stopped) { return false; }
            if (run.Claimable) { return true; }
            if (run.Starting || run.Expected <= 0) { return false; }
            bool bossesDone = run.Bosses == 0 || run.BossesDead;
            return bossesDone && (float)run.Killed / run.Expected >= RewardDropsConfig.EarlyClaimFraction;
        }

        private IEnumerator SpiralRise(EncounterDefinition def, List<ZDOID> ring, Vector3 center)
        {
            float gap = def.ArenaSpiralSeconds / ring.Count;
            int soundEvery = Mathf.Max(1, ring.Count / 12);
            for (int i = 0; i < ring.Count; i++)
            {
                if (!Valid || !m_nview.IsOwner() || State != StateActive) { yield break; }
                ZDO piece = ZDOMan.instance.GetZDO(ring[i]);
                Vector3 at = piece != null ? piece.GetPosition() : center;
                EncounterArena.Lift(new List<ZDOID> { ring[i] }, def.SinkDepth, def.RiseSeconds,
                    i % soundEvery == 0 ? def.RewardEffect : string.Empty, at, def.ArenaNoCollideSeconds);
                if (gap > 0f) { yield return new WaitForSeconds(gap); }
            }
            yield return new WaitForSeconds(def.RiseSeconds + 0.5f);
            if (Valid && m_nview.IsOwner()) { EncounterArena.Commit(ring); }
        }

        private IEnumerator CommitAfter(List<ZDOID> ids, float seconds)
        {
            yield return new WaitForSeconds(seconds);
            if (Valid && m_nview.IsOwner()) { EncounterArena.Commit(ids); }
        }

        private void Tell(long peer, string text)
        {
            m_nview.InvokeRPC(peer, TellRpc, text ?? string.Empty);
        }

        private void RPC_Tell(long sender, string text)
        {
            Player player = Player.m_localPlayer;
            if (player == null || text.Length == 0) { return; }
            if (Vector3.Distance(player.transform.position, transform.position) > TellRadius && !InSky(player.transform.position)) { return; }

            player.Message(MessageHud.MessageType.Center, text);
        }

        internal ZDOID StoneId { get { return Valid ? m_nview.GetZDO().m_uid : ZDOID.None; } }

        internal bool IsArenaDebrisSpot(Vector3 position, float margin)
        {
            EncounterDefinition def = Definition;
            if (def == null) { return false; }
            Vector3 flat = position - transform.position;
            flat.y = 0f;
            float r = def.ArenaRadius + margin;
            return flat.sqrMagnitude <= r * r;
        }

        private Light[] glows = new Light[0];
        private bool glowOn = true;

        private void SetGlow(bool on)
        {
            if (on == glowOn) { return; }
            glowOn = on;
            foreach (Light light in glows)
            {
                if (light == null) { continue; }
                if (light.gameObject == gameObject) { light.enabled = on; }
                else { light.gameObject.SetActive(on); }
            }
        }

        private void Tick()
        {
            if (!Valid || Pending) { return; }

            int state = State;
            ArenaLogs.SetActive(this, state == StateActive || state == StateSinking);
            SetGlow(Participants().Count > 0);
            if (state == StateSpent && !hidden) { Hide(); }
            UpdateNoBuildZone(state);
            ShowProgress(state);
            UnbindPlayer(state);
            UpdateSkyPieces(state);
            if (!m_nview.IsOwner()) { return; }

            if (state == StateSinking && !sinkingHere)
            {
                FinishSink(alreadyMoved: false);
                return;
            }

            if (state == StateActive && Closed) { AbandonClosed(); return; }
            if (state == StateIdle && Definition != null) { EnsureFire(); }
            if (state == StateActive) { AskRolls(); }

            if (state != StateActive && m_nview.GetZDO().GetByteArray(TerrainKey) != null) { RestoreTerrain(); }

            if (state != StateActive || winPending) { return; }
            if (Sky != null) { SkyOwnerTick(); }
            if (Sky != null && SkyStage != SkyNone) { SkyTick(); return; }
            LeashWaveCreatures();

            if (m_nview.GetZDO().GetString(HandleKey, string.Empty).Length == 0)
            {
                StartPendingChallenge();
                return;
            }

            VFChallengeState run = API.IsAvailable ? API.GetChallengeState(m_nview.GetZDO().GetString(HandleKey, string.Empty)) : null;

            EncounterDefinition def = Definition;
            if (run != null && run.Exists && def != null) { CheckThresholds(run, def); FlattenOnWave(run, def); NoteEarned(run, def); }

            if (run != null && run.Completed)
            {
                Complete();
                return;
            }

            if (run != null && run.Stopped)
            {
                Fail();
                return;
            }
            if (run == null || !run.Exists)
            {
                if (++missingRunTicks >= MissingRunTicksToFail) { Fail(); }
                return;
            }
            missingRunTicks = 0;

            if (run.Claimable)
            {
                if (m_nview.GetZDO().GetLong(LeftAtKey.GetStableHashCode(), 0L) != 0L) { m_nview.GetZDO().RemoveLong(LeftAtKey.GetStableHashCode()); }
                return;
            }

            CheckArena();
        }

        private void CheckArena()
        {
            EncounterDefinition def = Definition;
            if (def == null) { return; }

            List<Participant> participants = Participants();
            List<Player> present = Player.GetAllPlayers()
                .Where(player => player != null && participants.Any(p => p.Id == player.GetPlayerID()))
                .ToList();

            if (participants.Count > 0 && present.Count == participants.Count && present.All(p => p.IsDead()))
            {
                Fail();
                return;
            }

            Vector3 center = transform.position;
            float leaveRadius = def.ArenaRadius + Mathf.Max(0f, def.ArenaLeaveMargin);
            float radiusSqr = leaveRadius * leaveRadius;
            bool anyoneInside = present.Any(p =>
            {
                if (p.IsDead()) { return false; }
                if (InSky(p.transform.position)) { return true; }
                Vector3 delta = p.transform.position - center;
                delta.y = 0f;
                return delta.sqrMagnitude <= radiusSqr;
            });

            ZDO zdo = m_nview.GetZDO();
            int leftAtHash = LeftAtKey.GetStableHashCode();
            long leftAt = zdo.GetLong(leftAtHash, 0L);

            if (anyoneInside)
            {
                if (leftAt != 0L) { zdo.RemoveLong(leftAtHash); }
                leaveWarnsPlayed = 0;
                return;
            }

            long now = NowTicks();
            if (leftAt == 0L)
            {
                zdo.Set(leftAtHash, now);
                leaveWarnsPlayed = 0;
                return;
            }

            if (now - leftAt >= (long)(def.OutOfArenaFailSeconds * System.TimeSpan.TicksPerSecond))
            {
                Fail();
                return;
            }

            double outFor = (now - leftAt) / (double)System.TimeSpan.TicksPerSecond;
            bool warn = false;
            while (leaveWarnsPlayed < LeaveWarnSeconds.Length && outFor >= LeaveWarnSeconds[leaveWarnsPlayed])
            {
                leaveWarnsPlayed++;
                warn = true;
            }
            if (warn) { Effects.SoundForPlayers(LeaveWarnEffect, Participants().Select(p => p.Id).ToList()); }
        }

        private double SecondsUntilAbandoned()
        {
            EncounterDefinition def = Definition;
            long leftAt = m_nview.GetZDO().GetLong(LeftAtKey.GetStableHashCode(), 0L);
            if (def == null || leftAt == 0L) { return -1d; }

            double elapsed = (NowTicks() - leftAt) / (double)System.TimeSpan.TicksPerSecond;
            return System.Math.Max(0d, def.OutOfArenaFailSeconds - elapsed);
        }

        private static long NowTicks()
        {
            return ZNet.instance != null ? ZNet.instance.GetTime().Ticks : System.DateTime.UtcNow.Ticks;
        }

        private int closedTicks;
        private void AbandonClosed()
        {
            bool ready = ZNetScene.instance != null && ZNetScene.instance.IsAreaReady(transform.position)
                         && (Player.m_localPlayer != null || ZNet.instance != null && ZNet.instance.IsDedicated());
            if (!ready && ++closedTicks < 30) { return; }
            Jotunn.Logger.LogInfo($"Encounter '{m_nview.GetZDO().GetString(EncounterKey, string.Empty)}' was cut off by the world closing: abandoned");
            Fail(abandoned: true);
        }

        private void NoteEarned(VFChallengeState run, EncounterDefinition def)
        {
            if (!def.PaysRewards) { return; }
            int earned = EarnedPercent(run, def);
            if (earned > m_nview.GetZDO().GetInt(EarnedKey, 0)) { m_nview.GetZDO().Set(EarnedKey, earned); }
        }

        private void Fail(bool abandoned = false)
        {
            if (State != StateActive) { return; }
            if (SkyStage != SkyNone && SkyStage != SkyEnding && (AnyoneInSky() || CaveKeep.AnyAway(m_nview.GetZDO()))) { EndSkyWaves(abandoned); return; }
            ZDO zdo = m_nview.GetZDO();
            RestoreTerrain();
            SkyCleanup();

            string handle = zdo.GetString(HandleKey, string.Empty);
            EncounterDefinition earnedDef = Definition;
            if (abandoned && earnedDef != null && Closed) { PayRewards(earnedDef, zdo.GetInt(EarnedKey, 0)); }
            else if (abandoned && earnedDef != null && handle.Length > 0 && API.IsAvailable) { PayRewards(earnedDef, EarnedPercent(API.GetChallengeState(handle), earnedDef)); }
            if (handle.Length > 0 && API.IsAvailable) { API.StopChallenge(handle); }
            zdo.Set(HandleKey, string.Empty);

            SettleOnEnd();
            BeginSink(won: false, felled: abandoned);

            Tell(ZNetView.Everybody, "The grove reclaims the stone");
        }

        private void Complete()
        {
            if (State != StateActive || winPending) { return; }
            EncounterDefinition wonDef = Definition;
            EnsureRolls();
            bool extraDone = m_nview.GetZDO().GetBool(ExtraKey, false);
            if (wonDef != null && !extraDone && RollExtra(wonDef))
            {
                PayRewards(wonDef, 100);
                if (StartExtraWave(wonDef)) { return; }
            }
            if (wonDef != null && RollSky(wonDef))
            {
                PayRewards(wonDef, 100);
                OpenSky(wonDef);
                return;
            }
            winPending = true;
            RestoreTerrain();
            if (wonDef != null) { PayRewards(wonDef, 100); }
            if (wonDef != null && extraDone) { PayExtraRewards(); }
            SettleOnEnd();
            StartCoroutine(WinThenSink());
        }

        private bool RollExtra(EncounterDefinition def) => def.ExtraWave != null && (m_nview.GetZDO().GetInt(RollsKey, 0) & RewardPayout.ExtraHit) != 0;

        private float nextRollAsk;
        private void AskRolls()
        {
            ZDO zdo = m_nview.GetZDO();
            if (zdo.GetInt(RollsKey, 0) != 0 || Time.time < nextRollAsk) { return; }
            nextRollAsk = Time.time + 5f;
            RewardPayout.RequestRolls(zdo.m_uid);
        }

        private void EnsureRolls()
        {
            ZDO zdo = m_nview.GetZDO();
            if (zdo.GetInt(RollsKey, 0) != 0) { return; }
            RewardPayout.RequestRolls(zdo.m_uid);
            if (zdo.GetInt(RollsKey, 0) != 0) { return; }
            zdo.Set(RollsKey, RewardPayout.Rolled);
            Jotunn.Logger.LogWarning($"[Rolls] {zdo.GetString(EncounterKey, string.Empty)}: no answer from the server, so no bonus wave or sky room");
        }

        internal void SetRolls(int rolls)
        {
            if (Valid && m_nview.IsOwner() && State == StateActive && m_nview.GetZDO().GetInt(RollsKey, 0) == 0) { m_nview.GetZDO().Set(RollsKey, rolls); }
        }

        private bool StartExtraWave(EncounterDefinition def)
        {
            if (!API.IsAvailable) { return false; }
            ZDO zdo = m_nview.GetZDO();
            VFChallengeDefinition wave = WaveRoller.Roll(def, new List<EncounterWave> { def.ExtraWave }, SelectChallenge(def, Participants().Count), out string kills, out string summary);
            if (wave == null || wave.ExplicitPhases.Count == 0) { Jotunn.Logger.LogWarning("[Extra] the bonus wave has no creatures"); return false; }
            wave.SuppressAnnouncements = !def.ShowAnnouncements;

            string old = zdo.GetString(HandleKey, string.Empty);
            if (old.Length > 0) { API.StopChallenge(old); }
            Vector3 center = transform.position;
            Vector3[] points = EncounterDefinitions.SpawnRing(center, def.SpawnRadius, def.SpawnPoints);
            string handle = API.StartChallenge(wave, points, center + transform.forward * 2f + Vector3.up * 0.5f);
            if (string.IsNullOrEmpty(handle)) { Jotunn.Logger.LogWarning("[Extra] Fortress did not start the bonus wave"); return false; }

            zdo.Set(HandleKey, handle);
            zdo.Set(ExtraKey, true);
            zdo.Set(WaveKillsKey, kills);
            zdo.RemoveLong(LeftAtKey.GetStableHashCode());
            missingRunTicks = 0;
            Jotunn.Logger.LogInfo($"[Extra] {def.Location}: bonus wave starts: {summary}");
            Tell(ZNetView.Everybody, "The stone stirs again");
            return true;
        }

        private void PayExtraRewards()
        {
            if (!m_nview.IsOwner()) { return; }
            RewardPayout.Request(m_nview.GetZDO().m_uid, RewardPayout.Extra);
        }

        private IEnumerator WinThenSink()
        {
            yield return new WaitForSeconds(WinSinkDelaySeconds);
            if (!Valid || !m_nview.IsOwner() || State != StateActive) { yield break; }

            BeginSink(won: true);
            Jotunn.Logger.LogInfo($"Encounter '{m_nview.GetZDO().GetString(EncounterKey, string.Empty)}' won");
            Tell(ZNetView.Everybody, "The grove falls silent");
        }

        private void BeginSink(bool won, bool felled = false)
        {
            EncounterDefinition def = Definition;
            ZDO zdo = m_nview.GetZDO();
            zdo.Set(StateKey, StateSinking);

            List<ZDOID> ids = EncounterArena.Decode(zdo.GetString(PropsKey, string.Empty));
            ids.Add(zdo.m_uid);

            if (won && def != null)
            {
                if (def.RewardTree)
                {
                    ZDOID reward = RewardTree.Spawn(transform.position, def.SinkDepth);
                    GameObject tree = reward != ZDOID.None && ZNetScene.instance != null ? ZNetScene.instance.FindInstance(reward) : null;
                    if (tree != null)
                    {
                        List<ZDOID> rising = new List<ZDOID> { reward };
                        EncounterArena.Lift(rising, def.SinkDepth, def.SinkSeconds, def.RewardEffect, transform.position);
                        Effects.VisualAt(def.RiseVisual, def.EffectOpacity, new List<Vector3> { new Vector3(transform.position.x, ZoneSystem.instance.GetGroundHeight(transform.position), transform.position.z) });
                        StartCoroutine(CommitAfter(rising, def.SinkSeconds + 0.5f));
                    }
                }

                if (def.SkyReward != null) { SpawnSkyPieces(def, 1f, true); }
            }
            SettleSkyPieces(def);
            if (won && def != null && SkyStage == SkyNone) { SpawnClaimPiles(def); }

            float depth = def != null ? def.SinkDepth : 10f;
            float seconds = def != null ? def.SinkSeconds : 6f;
            string effect = !won && def != null ? def.SinkEffect : string.Empty;

            List<ZDOID> trees = ids.Where(EncounterArena.IsArenaTree).ToList();
            List<ZDOID> rest = ids.Where(id => !trees.Contains(id)).ToList();
            float treeDepth = def != null ? def.TreeSinkDepth : depth;


            sinkingHere = true;
            EncounterArena.Lift(rest, -depth, seconds, effect, transform.position);
            float treeSeconds = trees.Count > 0 && def != null
                ? EncounterArena.SinkSteady(trees, treeDepth, def.TreeSinkSpeed, def.TreeSinkRamps, def.TreeSinkFastFactor, transform.position, felled)
                : 0f;
            if (def != null && def.TreeRemoveSeconds > 0f) { treeSeconds = Mathf.Min(treeSeconds, def.TreeRemoveSeconds - 0.5f); }
            StartCoroutine(FinishAfter(Mathf.Max(seconds, treeSeconds) + 0.5f));

        }

        private void SpawnClaimPiles(EncounterDefinition def)
        {
            if (!string.IsNullOrEmpty(def.ClaimPickable))
            {
                int count = Random.Range(def.ClaimPickableMin, Mathf.Max(def.ClaimPickableMin, def.ClaimPickableMax) + 1);
                AddResources(def, RewardPiles.SpawnInArena(def.ClaimPickable, count, transform.position, def.ArenaRadius, FirePosition(), PileKeepClear()));
            }

            if (def.Resources.Count == 0) { return; }
            if (def.FullPileChance >= 1f || Random.value < def.FullPileChance)
            {
                AddResources(def, new List<ZDOID> { RewardPiles.SpawnNextTo(RandomResource(def).FullPrefab, transform.position, transform.forward, FirePosition()) });
            }
            else
            {
                AddResources(def, SpawnDamaged(def, 2));
            }
        }

        private List<ZDOID> SpawnDamaged(EncounterDefinition def, int count)
        {
            List<ZDOID> spawned = new List<ZDOID>();
            List<ResourceReward> resources = def.Resources;
            if (resources.Count == 0) { return spawned; }

            int already = EncounterArena.Decode(m_nview.GetZDO().GetString(RewardsKey, string.Empty)).Count;
            for (int i = 0; i < count; i++)
            {
                string prefab = resources[(already + i) % resources.Count].DamagedPrefab;
                spawned.AddRange(RewardPiles.SpawnInArena(prefab, 1, transform.position, def.ArenaRadius, FirePosition(), PileKeepClear()));
            }
            return spawned;
        }

        private static ResourceReward RandomResource(EncounterDefinition def)
        {
            List<ResourceReward> resources = def.Resources;
            return resources.Count > 0 ? resources[Random.Range(0, resources.Count)] : ResourceReward.FlintPile();
        }

        private IEnumerator FinishAfter(float seconds)
        {
            yield return new WaitForSeconds(seconds);
            if (Valid && m_nview.IsOwner()) { FinishSink(alreadyMoved: true); }
            sinkingHere = false;
        }

        private void FinishSink(bool alreadyMoved)
        {
            ZDO zdo = m_nview.GetZDO();

            RestoreTerrain();
            SkyCleanup();
            string handle = zdo.GetString(HandleKey, string.Empty);
            if (handle.Length > 0 && API.IsAvailable) { API.StopChallenge(handle); }

            EncounterArena.Destroy(EncounterArena.Decode(zdo.GetString(PropsKey, string.Empty)));
            int stray = EncounterArena.SweepTagged(zdo.m_uid, transform.position);
            if (stray > 0) { Jotunn.Logger.LogInfo($"Removed {stray} stray arena piece(s) tagged to this stone"); }

            if (!alreadyMoved)
            {
                EncounterDefinition def = Definition;
                transform.position += Vector3.down * (def != null ? def.SinkDepth : 10f);
            }
            zdo.SetPosition(transform.position);
            zdo.Set(StateKey, StateSpent);
            zdo.Set(SpentAtKey, StoneRegistry.NowUnix());

            zdo.RemoveString(HandleKey.GetStableHashCode());
            zdo.RemoveString(PropsKey.GetStableHashCode());
            StoneLinks.SetFire(zdo, ZDOID.None);
            zdo.RemoveString(ParticipantsKey.GetStableHashCode());
            zdo.RemoveLong(LeftAtKey.GetStableHashCode());
            zdo.RemoveInt(TiersKey.GetStableHashCode());
            zdo.RemoveString(WaveKillsKey.GetStableHashCode());
            zdo.RemoveInt(PaidKey.GetStableHashCode());
            zdo.RemoveInt(PayersKey.GetStableHashCode());
            zdo.RemoveInt(EarnedKey.GetStableHashCode());
            zdo.RemoveInt(ClosedKey.GetStableHashCode());
            zdo.Set(ExtraKey, false);
            zdo.Set(RollsKey, 0);
            zdo.Set(FlattenedKey, false);
            RemoveSkyKeys(zdo);
            zdo.RemoveInt(SkyKey.GetStableHashCode());
            SettleSkyPieces(null);

            zdo.RemoveString(RewardsKey.GetStableHashCode());

            cachedHandle = null;
            Hide();
        }

        private void AddResources(EncounterDefinition def, List<ZDOID> ids, bool threshold = false)
        {
            ids = ids.Where(id => id != ZDOID.None).ToList();
            AddRewards(ids);
            if (ids.Count == 0 || ZDOMan.instance == null) { return; }

            foreach (var group in ids.Where(id => ZDOMan.instance.GetZDO(id) != null).GroupBy(id => RewardPiles.DepthOf(ZDOMan.instance.GetZDO(id).GetPrefab())))
            {
                EncounterArena.Lift(group.ToList(), group.Key, RewardPiles.RiseSeconds, null, transform.position);
            }
            StartCoroutine(CommitAfter(ids, RewardPiles.RiseSeconds + 0.5f));
            if (def == null) { return; }

            List<Vector3> spots = ids.Select(id => ZDOMan.instance.GetZDO(id)).Where(z => z != null)
                .Select(z => z.GetPosition() + Vector3.up * RewardPiles.DepthOf(z.GetPrefab())).ToList();
            Effects.VisualAt(def.PileVisual, def.EffectOpacity, spots);
            Effects.SoundAt(def.PileSound, spots);
            Effects.SoundAt(def.PileBurstSound, spots);
            if (threshold) { StartCoroutine(SettleAfter(def, spots, RewardPiles.RiseSeconds)); }
            Effects.SoundAt(def.RewardEffect, spots);
        }

        private IEnumerator SettleAfter(EncounterDefinition def, List<Vector3> spots, float seconds)
        {
            yield return new WaitForSeconds(seconds);
            if (Valid && m_nview.IsOwner())
            {
                Effects.VisualAt(Effects.ResolveVisual(def.PileSettleVisual, FallbackSettleVisual), def.EffectOpacity, spots);
            }
        }

        private void SettleOnEnd()
        {
            EncounterDefinition def = Definition;
            if (def == null || string.IsNullOrEmpty(def.PileSettleVisual) || ZDOMan.instance == null) { return; }
            List<Vector3> spots = EncounterArena.Decode(m_nview.GetZDO().GetString(RewardsKey, string.Empty))
                .Select(id => ZDOMan.instance.GetZDO(id)).Where(z => z != null).Select(z => z.GetPosition()).ToList();
            if (spots.Count > 0) { StartCoroutine(SettleAfter(def, spots, EndSettleSeconds)); }
        }

        private const string FallbackSettleVisual = "vfx_bush2_e_hit";

        private const float EndSettleSeconds = 10f;

        private void SettleSkyPieces(EncounterDefinition def)
        {
            ZDO zdo = m_nview.GetZDO();
            List<ZDOID> pieces = EncounterArena.Decode(zdo.GetString(SkyPiecesKey, string.Empty));
            if (pieces.Count == 0) { return; }
            List<ZDOID> filled = new List<ZDOID>();
            foreach (ZDOID id in pieces.Where(id => id != ZDOID.None))
            {
                if (SkyRewards.IsFilled(id)) { filled.Add(id); }
                else { SkyRewards.Remove(id); }
            }
            zdo.RemoveString(SkyPiecesKey.GetStableHashCode());

            if (def == null || def.SkyReward == null || filled.Count == 0) { return; }

            if (def.SkyReward.Pieces != null && filled.Count == def.SkyReward.Pieces.Count)
            {
                ZDOID whole = SkyRewards.SpawnWhole(def.SkyReward, transform.position, transform.rotation);
                if (whole != ZDOID.None)
                {
                    foreach (ZDOID id in filled) { SkyRewards.Remove(id); }
                    filled = new List<ZDOID> { whole };
                }
            }

            float drop = Mathf.Max(0f, def.SkyReward.Height - SkyRewards.RestHeight);
            if (drop <= 0f) { return; }
            EncounterArena.Lift(filled, -drop, def.SinkSeconds, null, transform.position);
            StartCoroutine(CommitAfter(filled, def.SinkSeconds + 0.5f));
        }

        private void AddRewards(IEnumerable<ZDOID> ids)
        {
            List<ZDOID> all = EncounterArena.Decode(m_nview.GetZDO().GetString(RewardsKey, string.Empty));
            foreach (ZDOID id in ids.Where(id => id != ZDOID.None))
            {
                all.Add(id);
                ZDOMan.instance?.GetZDO(id)?.Set(PileKey, transform.position);
            }
            m_nview.GetZDO().Set(RewardsKey, EncounterArena.Encode(all));
        }

        private Vector3? FirePosition()
        {
            GroveFire fire = FireInstance();
            return fire != null ? fire.transform.position : (Vector3?)null;
        }

        private void FlattenOnWave(VFChallengeState run, EncounterDefinition def)
        {
            if (def.FlattenOnWave <= 0 || run.Phase < def.FlattenOnWave) { return; }
            ZDO zdo = m_nview.GetZDO();
            if (zdo.GetBool(FlattenedKey, false)) { return; }
            float radius = def.FlattenRadius > 0f ? def.FlattenRadius : Mathf.Max(2f, def.ArenaRadius - 1.5f);
            byte[] copy = ArenaTerrain.Flatten(FlattenCenter, radius, def.FlattenBlend, def.FlattenMaxChange, LooseThings(radius));
            if (copy == null) { return; }
            zdo.Set(TerrainKey, copy);
            zdo.Set(FlattenedKey, true);
            Jotunn.Logger.LogInfo($"[Terrain] {def.Location}: flattened {radius:0.#} m on wave {run.Phase} ({copy.Length} bytes kept)");
        }

        private void RestoreTerrain()
        {
            if (!Valid || !m_nview.IsOwner()) { return; }
            ZDO zdo = m_nview.GetZDO();
            byte[] copy = zdo.GetByteArray(TerrainKey);
            if (copy == null) { return; }
            EncounterDefinition def = Definition;
            float radius = def != null ? (def.FlattenRadius > 0f ? def.FlattenRadius : Mathf.Max(2f, def.ArenaRadius - 1.5f)) : 16f;
            if (!ArenaTerrain.Restore(copy, transform.position, radius, LooseThings(radius))) { return; }
            zdo.RemoveByteArray(TerrainKey.GetStableHashCode());
            Jotunn.Logger.LogInfo($"[Terrain] {zdo.GetString(EncounterKey, string.Empty)}: ground restored");
        }

        private List<GameObject> LooseThings(float radius)
        {
            var result = new List<GameObject>();
            ZDO zdo = m_nview.GetZDO();
            var ids = EncounterArena.Decode(zdo.GetString(RewardsKey, string.Empty));
            ids.Add(StoneLinks.FireOf(zdo));
            foreach (ZDOID id in ids)
            {
                GameObject go = id.IsNone() || ZNetScene.instance == null ? null : ZNetScene.instance.FindInstance(id);
                if (go != null) { result.Add(go); }
            }
            foreach (ItemDrop item in FindObjectsOfType<ItemDrop>())
            {
                if (Utils.DistanceXZ(item.transform.position, transform.position) <= radius) { result.Add(item.gameObject); }
            }
            return result;
        }

        private int EarnedPercent(VFChallengeState run, EncounterDefinition def)
        {
            if (SkyStage != SkyNone) { return 100; }
            if (run == null || !run.Exists) { return 0; }
            bool hasWaves = def.Waves != null && def.Waves.Count > 0;
            if (run.Completed && !hasWaves) { return 100; }
            float percent = 0f;
            if (hasWaves)
            {
                int[] kills = WaveRoller.ParseKills(m_nview.GetZDO().GetString(WaveKillsKey, string.Empty));
                for (int i = 0; i < kills.Length; i++)
                {
                    bool done = run.Completed || run.Claimable || run.Phase > i + 1 || run.Killed >= kills[i];
                    if (!done) { break; }
                    percent += WaveRoller.Share(def, i);
                }
            }
            else if (run.Expected > 0) { percent = 100f * run.Killed / run.Expected; }
            return Mathf.Clamp(Mathf.FloorToInt(percent / 20f + 0.001f) * 20, 0, 100);
        }

        private void PayRewards(EncounterDefinition def, int earned)
        {
            if (!def.PaysRewards || !m_nview.IsOwner()) { return; }
            ZDO zdo = m_nview.GetZDO();
            int paid = zdo.GetInt(PaidKey, 0);
            if (earned <= paid) { return; }
            RewardPayout.Request(zdo.m_uid, RewardPayout.Ground, paid, earned);
            zdo.Set(PaidKey, earned);
        }

        private void CheckThresholds(VFChallengeState run, EncounterDefinition def)
        {
            float progress = Progress(run);
            ZDO zdo = m_nview.GetZDO();
            int tiers = zdo.GetInt(TiersKey, 0);
            int reached = tiers;

            if (def.SkyReward != null) { SpawnSkyPieces(def, progress, CanClaim(run) || run.Claimable); }
            if (!def.ThresholdPiles) { return; }

            if (def.PilePercents != null && def.PilePercents.Count > 0)
            {
                for (int i = 0; i < def.PilePercents.Count && i < 31; i++)
                {
                    if ((tiers & (1 << i)) != 0 || progress * 100f < def.PilePercents[i]) { continue; }
                    AddResources(def, SpawnDamaged(def, 1), threshold: true);
                    reached |= 1 << i;
                }
                if (reached != tiers) { zdo.Set(TiersKey, reached); }
                return;
            }

            if (progress >= RewardPiles.Threshold20 && (tiers & RewardPiles.Tier20) == 0)
            {
                AddResources(def, SpawnDamaged(def, 1), threshold: true);
                reached |= RewardPiles.Tier20;
            }
            if (progress >= RewardPiles.Threshold50 && (tiers & RewardPiles.Tier50) == 0)
            {
                AddResources(def, SpawnDamaged(def, 2), threshold: true);
                reached |= RewardPiles.Tier50;
            }
            if (reached != tiers) { zdo.Set(TiersKey, reached); }
        }

        private void SpawnSkyPieces(EncounterDefinition def, float progress, bool bossDone)
        {
            SkyReward sky = def.SkyReward;
            if (sky == null || sky.Pieces == null) { return; }
            ZDO zdo = m_nview.GetZDO();
            int done = zdo.GetInt(SkyKey, 0);
            int now = done;
            List<ZDOID> pieces = EncounterArena.Decode(zdo.GetString(SkyPiecesKey, string.Empty));
            for (int i = 0; i < sky.Pieces.Count && i < 31; i++)
            {
                SkyPiece piece = sky.Pieces[i];
                if ((done & (1 << i)) != 0 || progress * 100f < piece.Percent || (piece.RequiresBoss && !bossDone)) { continue; }
                now |= 1 << i;

                ZDOID id = i < pieces.Count ? pieces[i] : ZDOID.None;
                if (id == ZDOID.None) { continue; }
                SkyRewards.Fill(id);
                ZDO pieceZdo = ZDOMan.instance.GetZDO(id);
                List<Vector3> spots = new List<Vector3> { pieceZdo != null ? pieceZdo.GetPosition() : transform.position };
                Effects.VisualAt(Effects.ResolveVisual(def.PileSettleVisual, FallbackSettleVisual), def.EffectOpacity, spots);
                Effects.SoundAt(def.PileBurstSound, spots);
                Effects.SoundAt(def.RewardEffect, spots);
            }
            if (now != done) { zdo.Set(SkyKey, now); }
        }

        private static float Progress(VFChallengeState run)
        {
            if (run == null) { return 0f; }
            if (run.Completed) { return 1f; }
            return run.Expected > 0 ? Mathf.Clamp01((float)run.Killed / run.Expected) : 0f;
        }

        private void UpdateNoBuildZone(int state)
        {
            if (state != StateActive)
            {
                if (noBuildZone != null) { Object.Destroy(noBuildZone); noBuildZone = null; }
                return;
            }
            if (noBuildZone != null) { return; }

            EncounterDefinition def = Definition;
            if (def == null || def.NoBuildRadius <= 0f) { return; }

            noBuildZone = new GameObject("VE_NoBuildZone");
            noBuildZone.SetActive(false);
            noBuildZone.transform.position = transform.position;
            Location location = noBuildZone.AddComponent<Location>();
            location.m_noBuild = true;
            location.m_exteriorRadius = def.NoBuildRadius;
            location.m_noBuildRadiusOverride = def.NoBuildRadius;
            noBuildZone.SetActive(true);
        }

        private void ShowProgress(int state)
        {
            Player local = Player.m_localPlayer;
            if (state != StateActive || local == null || !IsParticipant(local.GetPlayerID()))
            {
                shownProgress = -1;
                return;
            }

            VFChallengeState run = StateFor(m_nview.GetZDO().GetString(HandleKey, string.Empty));
            if (run == null || run.Expected <= 0) { return; }

            int percent = Mathf.FloorToInt(Progress(run) * 100f);
            int bucket = percent / 5;
            if (bucket == shownProgress) { return; }
            shownProgress = bucket;
            local.Message(MessageHud.MessageType.TopLeft, $"Grove: {percent}%  ({run.Killed}/{run.Expected})");
        }

        private void OnDestroy()
        {
            ArenaLogs.SetActive(this, false);
            if (noBuildZone != null) { Object.Destroy(noBuildZone); }
            DespawnSky(rescue: false);
        }

        private bool Pending { get { return Valid && m_nview.GetZDO().GetBool(PendingKey, false); } }

        private IEnumerator SettleWhenLoaded()
        {
            yield return null;
            while (Valid && Pending)
            {
                Vector3 center = m_nview.GetZDO().GetVec3(LocationPosKey, transform.position);
                if (m_nview.IsOwner() && ZNetScene.instance != null && ZNetScene.instance.IsAreaReady(center))
                {
                    yield return new WaitForSeconds(1f);
                    if (Valid && Pending && m_nview.IsOwner() && ZNetScene.instance.IsAreaReady(center)) { Settle(); yield break; }
                }
                yield return new WaitForSeconds(1f);
            }
        }

        private void Settle()
        {
            ZDO zdo = m_nview.GetZDO();
            EncounterDefinition baseDef = EncounterDefinitions.For(zdo.GetString(EncounterKey, string.Empty));
            StoneSettle.Input input = new StoneSettle.Input
            {
                Center = zdo.GetVec3(LocationPosKey, transform.position),
                Inner = zdo.GetFloat(LocationInnerKey, 0f),
                Outer = zdo.GetFloat(LocationOuterKey, 0f),
                Location = zdo.GetString(LocationNameKey, string.Empty),
                BaseArena = baseDef != null ? baseDef.ArenaRadius : 16f,
                Fallback = transform.rotation,
            };
            StoneSettle.Result result = StoneSettle.Choose(input);
            if (result.Best == null)
            {
                Jotunn.Logger.LogInfo($"[Settle] {input.Location}: no usable spot among {result.All.Count} candidates, stone removed (center {input.Center})");
                ZDOMan.instance.DestroyZDO(zdo);
                return;
            }
            if (TestFlags.ShowCandidates) { SettleMarkers.Show(input, result); }

            int cleared = EncounterArena.ClearArea(result.Spot, StoneSettle.ClearRadius, 100000f, 10, includeOurRewards: true);

            int canopy = 0;
            foreach (TreeBase tree in StoneSettle.CanopyTrees(result.Spot, EncounterArena.FireSpot(result.Spot, result.Rot)))
            {
                Collider col = tree.GetComponentInChildren<Collider>();
                Vector3 away = tree.transform.position - result.Spot;
                away.y = 0f;
                away = away.sqrMagnitude > 0.01f ? away.normalized : Vector3.forward;
                EncounterArena.Hit(tree, col, tree.transform.position + Vector3.up, away, 100000f, 10);
                canopy++;
            }

            transform.SetPositionAndRotation(result.Spot, result.Rot);
            zdo.SetPosition(result.Spot);
            zdo.SetRotation(result.Rot);
            zdo.Set(OpenLevelKey, result.OpenLevel);
            zdo.Set(PendingKey, false);
            Show();

            StoneSettle.Candidate b = result.Best;
            int rejected = result.All.FindAll(x => x.Rejected).Count;
            Jotunn.Logger.LogInfo($"[Settle] {input.Location} inner={input.Inner:0.#} outer={input.Outer:0.#} rings={string.Join("/", result.Rings.ConvertAll(r => r.ToString("0")).ToArray())} " +
                                  $"candidates={result.All.Count} rejected={rejected} at {result.Spot} " +
                                  $"score={b.Score:0.0} blocked={b.Blocked} front={b.Front} overhead={b.Overhead} slope={b.Slope:0} fireStep={b.FireStep:0.0} rise={b.Rise:0.0} ring={b.Ring} {b.Why} " +
                                  $"arena={input.BaseArena:0} open={result.OpenLevel} cleared={cleared} canopy={canopy} center={input.Center}");
        }

        private void Show()
        {
            hidden = false;
            foreach (Renderer r in GetComponentsInChildren<Renderer>(true)) { r.enabled = true; }
            foreach (Collider c in GetComponentsInChildren<Collider>(true)) { c.enabled = true; }
            foreach (Light l in GetComponentsInChildren<Light>(true)) { l.enabled = true; }
            glowOn = !glowOn; SetGlow(!glowOn);
        }

        private void Hide()
        {
            hidden = true;
            foreach (Renderer r in GetComponentsInChildren<Renderer>(true)) { r.enabled = false; }
            foreach (Collider c in GetComponentsInChildren<Collider>(true)) { c.enabled = false; }
            foreach (Light l in GetComponentsInChildren<Light>(true)) { l.enabled = false; }
            foreach (ParticleSystem ps in GetComponentsInChildren<ParticleSystem>(true)) { ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear); }
        }
    }
}
