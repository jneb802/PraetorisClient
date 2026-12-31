#nullable disable
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SoftReferenceableAssets;
using UnityEngine;
using ValheimFortress;

namespace ValheimEncounters
{
    internal partial class EncounterStone
    {
        internal const string SkyStageKey = "VE_sky_stage";
        internal const string SkyHandleKey = "VE_sky_handle";
        internal const string SkyNetKey = "VE_sky_net";
        internal const string SkyClaimedKey = "VE_sky_claimed";
        internal const string SkyOutAtKey = "VE_sky_out";
        internal const string SkyAbandonedKey = "VE_sky_abandoned";
        internal const string SkyGroundKey = "VE_sky_ground";
        internal const string SkyClosedKey = "VE_sky_closed";

        private const string SkyAskRpc = "VE_SkyAsk";
        internal const int SkyNone = 0, SkyOpen = 1, SkyFight = 2, SkyCleared = 3, SkyEnding = 4;
        private const float SkyLeaveGraceSeconds = 3f;
        private const float SkyBoxRadius = 30f, SkyBoxHalfHeight = 60f;
        private static readonly HashSet<EncounterStone> RoomsBuilt = new HashSet<EncounterStone>();

        private static bool InAnyBuiltRoom(Vector3 p) => RoomAround(p) != null;

        internal static EncounterStone RoomAround(Vector3 p) => RoomsBuilt.FirstOrDefault(s => s != null && s.skyRoom != null && s.InSky(p));

        internal static bool RoomStandsAt(Vector3 stone) => RoomsBuilt.Any(s => s != null && s.skyRoom != null && Utils.DistanceXZ(s.transform.position, stone) < 3f);

        internal static bool RoomReadyAt(Vector3 stone)
        {
            ZDO zdo = StoneLinks.StoneAt(stone);
            GameObject go = zdo != null && ZNetScene.instance != null ? ZNetScene.instance.FindInstance(zdo.m_uid) : null;
            EncounterStone found = go != null ? go.GetComponent<EncounterStone>() : null;
            if (found != null) { found.BuildSkyEarly(); }
            return RoomStandsAt(stone);
        }

        internal CaveMark CaveMarkHere() => new CaveMark { Stone = transform.position, Height = Sky.Height, Landing = GroundLanding, Yaw = GroundDoorRot.eulerAngles.y };

        private GameObject skyRoom, skyExit, skyStone, groundDoor;
        private DungeonDB.RoomData skyRoomData;
        private readonly List<(DungeonDB.RoomData data, GameObject copy, Vector3 pos, Quaternion rot)> skyAbove = new List<(DungeonDB.RoomData, GameObject, Vector3, Quaternion)>();
        private SoftReference<GameObject> doorRef;
        private bool doorLoaded, skyBroken;

        private SkyArenaSettings Sky => Definition?.SkyArena;
        private bool HasSkyRewards => Sky != null && Sky.PaysRewards;
        private int SkyStage => Valid ? m_nview.GetZDO().GetInt(SkyStageKey, SkyNone) : SkyNone;

        private static Vector3 Flat(Vector3 v) { v.y = 0f; return v.sqrMagnitude > 0.0001f ? v.normalized : Vector3.forward; }
        private Vector3 SkyCenter => transform.position + Vector3.up * Sky.Height;
        private Quaternion SkyRot => Quaternion.Euler(0f, transform.eulerAngles.y, 0f);

        private Vector3 GroundDoorPos
        {
            get
            {
                Vector3 p = transform.position + Flat(transform.right) * Sky.DoorDistance;
                p.y = ZoneSystem.instance != null ? ZoneSystem.instance.GetGroundHeight(p) : transform.position.y;
                return p;
            }
        }
        private Quaternion GroundDoorRot => Quaternion.LookRotation(-Flat(transform.forward));

        private Vector3 SkyFloorAt(Vector3 local) => SkyBuild.Floor(SkyCenter + SkyRot * new Vector3(local.x, 10f, local.z), 30f, SkyCenter.y - 4.5f);
        private static readonly Vector3 SkyDoorSpot = new Vector3(9.9f, -3.63f, -21.65f);
        private Vector3 SkyDoorPos => SkyBuild.Floor(SkyCenter + SkyRot * (SkyDoorSpot + Vector3.up * 1.5f), 4f, SkyCenter.y + SkyDoorSpot.y);
        private Quaternion SkyDoorRot => SkyRot * Quaternion.LookRotation(new Vector3(-SkyDoorSpot.x, 0f, -SkyDoorSpot.z));
        private static readonly Vector3 CampStone = new Vector3(-20.01f, -3.27f, 14.73f), BesideCampStone = new Vector3(0.74f, 0f, -0.58f);
        private const float CampStoneYaw = -56.1f, SkyStoneScale = 1.1f;
        private Vector3 SkyStonePos => SkyBuild.Floor(SkyCenter + SkyRot * (CampStone + BesideCampStone + Vector3.up * 1.5f), 4f, SkyCenter.y + CampStone.y);

        internal static Vector3 SkyPayoutSpot(Vector3 stone, Quaternion stoneRot, SkyArenaSettings sky)
        {
            Quaternion rot = Quaternion.Euler(0f, stoneRot.eulerAngles.y, 0f);
            Vector3 toRoom = rot * Quaternion.LookRotation(new Vector3(-SkyDoorSpot.x, 0f, -SkyDoorSpot.z)) * Vector3.forward;
            return stone + Vector3.up * sky.Height + rot * (CampStone + BesideCampStone) + toRoom * 1.5f + Vector3.up;
        }

        private const float LandingGap = 2f;
        private Vector3 Landing(Vector3 doorPos, Quaternion doorRot, bool sky)
        {
            Transform gateway = doorLoaded && doorRef.Asset != null ? doorRef.Asset.transform.Find("Gateway") : null;
            Vector3 gate = gateway != null ? doorPos + doorRot * (gateway.localPosition * Sky.DoorScale) : doorPos;
            Vector3 out_ = gate + (doorRot * Vector3.forward) * LandingGap;
            if (sky) { return SkyBuild.Floor(out_ + Vector3.up * 1.5f, 4f, doorPos.y) + Vector3.up * 0.3f; }
            out_.y = (ZoneSystem.instance != null ? ZoneSystem.instance.GetGroundHeight(out_) : out_.y) + 0.3f;
            return out_;
        }
        private Vector3 GroundLanding => Landing(GroundDoorPos, GroundDoorRot, false);
        private Vector3 SkyLanding => Landing(SkyDoorPos, SkyDoorRot, true);

        private List<KeyValuePair<Vector3, float>> PileKeepClear()
        {
            if (Sky == null) { return null; }
            Vector3 door = GroundDoorPos, landing = GroundLanding;
            List<KeyValuePair<Vector3, float>> zones = new List<KeyValuePair<Vector3, float>>
            {
                new KeyValuePair<Vector3, float>(door, Sky.DoorScale * 18f + 2f),
                new KeyValuePair<Vector3, float>(landing, 4f)
            };
            for (float t = 0.25f; t < 1f; t += 0.25f) { zones.Add(new KeyValuePair<Vector3, float>(Vector3.Lerp(landing, transform.position, t), 3f)); }
            return zones;
        }

        private Vector3 FlattenCenter => Sky != null ? Vector3.Lerp(transform.position, GroundDoorPos, 0.5f) : transform.position;

        private bool InSky(Vector3 p)
        {
            if (Sky == null) { return false; }
            Vector3 c = SkyCenter;
            return Mathf.Abs(p.y - c.y) < SkyBoxHalfHeight && Utils.DistanceXZ(p, c) < SkyBoxRadius;
        }

        private bool AnyBoundInSky()
        {
            if (Sky == null) { return false; }
            List<Participant> bound = Participants();
            return Player.GetAllPlayers().Any(p => p != null && !p.IsDead() && bound.Any(b => b.Id == p.GetPlayerID()) && InSky(p.transform.position));
        }

        private bool AnyoneInSky() => Player.GetAllPlayers().Any(p => p != null && !p.IsDead() && InSky(p.transform.position));

        private void UpdateSkyPieces(int state)
        {
            if (state != StateActive || Sky == null || skyBroken || SkyStage == SkyNone)
            {
                DespawnSky(rescue: true);
                Player me = Player.m_localPlayer;
                if (Sky != null && me != null && m_nview.GetZDO().GetBool(SkyClosedKey, false) && !me.IsDebugFlying() && InSky(me.transform.position)) { CaveReturn.Found(me, this); }
                return;
            }
            if (skyRoom == null) { BuildSkyRoom(); }
            if (skyStone != null) { skyStone.transform.position = SkyStonePos; }
            if (skyExit != null) { skyExit.transform.position = SkyDoorPos; }
            int stage = SkyStage;
            bool doorOpen = stage == SkyOpen || stage == SkyFight || stage == SkyCleared || stage == SkyEnding;
            if (doorOpen && groundDoor == null && doorLoaded)
            {
                groundDoor = SkyBuild.Door(doorRef.Asset, GroundDoorPos, GroundDoorRot * Quaternion.Euler(-Sky.DoorTilt, 0f, 0f), Sky.DoorScale, this, up: true);
            }
            if (!doorOpen && groundDoor != null) { Object.Destroy(groundDoor); groundDoor = null; }
        }

        private void BuildSkyRoom()
        {
            GameObject room = SkyBuild.LoadRoom(Sky.Room, out skyRoomData);
            GameObject door = SkyBuild.LoadLocation(Sky.DoorLocation, out doorRef);
            doorLoaded = door != null;
            if (room == null || door == null) { skyBroken = true; ReleaseSkyAssets(); return; }

            skyRoom = SkyBuild.LocalCopy(room, SkyCenter, SkyRot, 1f, "VE_SkyRoom");
            RoomsBuilt.Add(this);
            StackRoomsAbove(room);
            Physics.SyncTransforms();
            skyExit = SkyBuild.Door(door, SkyDoorPos, SkyDoorRot, Sky.DoorScale, this, up: false, bare: true);

            GameObject stone = EncounterPrefab.Prefab;
            if (stone != null)
            {
                skyStone = SkyBuild.LocalCopy(stone, SkyStonePos, SkyRot * Quaternion.Euler(0f, CampStoneYaw, 0f), SkyStoneScale, "VE_SkyStone");
                skyStone.AddComponent<SkyStone>().Stone = this;
                SkyBuild.GlowBlue(skyStone);
            }
            Jotunn.Logger.LogInfo($"[Sky] {Sky.Room} built at {SkyCenter}");
        }

        private void StackRoomsAbove(GameObject below)
        {
            if (Sky.RoomsAbove == null) { return; }
            Vector3 pos = SkyCenter;
            Quaternion rot = SkyRot;
            foreach (string name in Sky.RoomsAbove)
            {
                GameObject asset = SkyBuild.LoadRoom(name, out DungeonDB.RoomData data);
                if (asset == null) { break; }
                if (!SkyBuild.Stack(below, pos, rot, asset, out Vector3 p, out Quaternion r))
                {
                    Jotunn.Logger.LogWarning($"[Sky] '{name}' has no connection to stack on");
                    data.m_prefab.Release();
                    break;
                }
                skyAbove.Add((data, SkyBuild.LocalCopy(asset, p, r, 1f, "VE_SkyRoom_" + name), p, r));
                below = asset; pos = p; rot = r;
            }
        }

        private void DespawnSky(bool rescue)
        {
            if (skyRoom == null && skyExit == null && skyStone == null && groundDoor == null) { return; }
            RoomsBuilt.Remove(this);
            Player local = Player.m_localPlayer;
            if (rescue && local != null && Sky != null && InSky(local.transform.position) && !InAnyBuiltRoom(local.transform.position)) { CaveReturn.Found(local, this); }
            foreach (GameObject go in new[] { skyRoom, skyExit, skyStone, groundDoor }) { if (go != null) { Object.Destroy(go); } }
            foreach (var above in skyAbove) { if (above.copy != null) { Object.Destroy(above.copy); } above.data.m_prefab.Release(); }
            skyAbove.Clear();
            skyRoom = skyExit = skyStone = groundDoor = null;
            ReleaseSkyAssets();
        }

        private void ReleaseSkyAssets()
        {
            if (skyRoomData != null) { skyRoomData.m_prefab.Release(); skyRoomData = null; }
            if (doorLoaded || doorRef.IsValid) { doorRef.Release(); }
            doorRef = default;
            doorLoaded = false;
        }

        internal string SkyDoorBlocked(Player player, bool up)
        {
            if (player == null || !Valid || State != StateActive || Sky == null) { return string.Empty; }
            if (!up) { return null; }
            if (!IsParticipant(player.GetPlayerID())) { return "Only bound players may enter"; }
            int stage = SkyStage;
            if (stage == SkyFight) { return "Sealed"; }
            return stage == SkyOpen || stage == SkyCleared ? null : string.Empty;
        }

        internal bool UseSkyDoor(Player player, bool up)
        {
            string why = SkyDoorBlocked(player, up);
            if (why != null)
            {
                if (why.Length > 0) { player.Message(MessageHud.MessageType.Center, why); }
                return false;
            }
            if (!up) { return player.TeleportTo(GroundLanding, GroundDoorRot, false); }
            if (!player.TeleportTo(SkyLanding, SkyRot, false)) { return false; }
            CaveReturn.Entered(player, this);
            return true;
        }

        internal string SkyStoneHover()
        {
            if (!Valid || State != StateActive) { return string.Empty; }
            string use = "[<color=yellow><b>" + Localization.instance.Localize("$KEY_Use") + "</b></color>] ";
            Player local = Player.m_localPlayer;
            bool bound = local != null && IsParticipant(local.GetPlayerID());
            string name = "<b>" + GetHoverName() + "</b>";
            switch (SkyStage)
            {
                case SkyOpen: return bound ? name + "\n" + use + "Begin the final wave" : name;
                case SkyFight:
                    VFChallengeState run = StateFor(m_nview.GetZDO().GetString(SkyHandleKey, string.Empty));
                    if (run == null || !run.Exists || run.Starting) { return name; }
                    return name + "\n<color=#ff6060>" + run.Alive + " remaining</color>";
                case SkyEnding: return name + "\n<color=#d0c0a0>Leave through the door</color>";
                case SkyCleared:
                    if (!HasSkyRewards || m_nview.GetZDO().GetBool(SkyClaimedKey, false)) { return name + "\n<color=#d0c0a0>Leave through the door</color>"; }
                    return bound ? name + "\n" + use + "Claim reward" : name;
            }
            return name;
        }

        internal void AskSky(Player player)
        {
            if (Valid) { m_nview.InvokeRPC(SkyAskRpc, player.GetPlayerID()); }
        }

        private void RPC_SkyAsk(long sender, long playerId)
        {
            if (!m_nview.IsOwner() || State != StateActive || Sky == null || winPending) { return; }
            if (!IsParticipant(playerId)) { Tell(sender, "You were not invited"); return; }
            int stage = SkyStage;
            if (stage == SkyOpen) { StartSkyWave(); }
            else if (stage == SkyCleared && HasSkyRewards && !m_nview.GetZDO().GetBool(SkyClaimedKey, false)) { ClaimSky(inCave: true); }
        }

        private void SkyOwnerTick()
        {
            ZDO zdo = m_nview.GetZDO();
            if (skyRoom != null && skyRoomData != null && zdo.GetString(SkyNetKey, string.Empty).Length == 0)
            {
                SweepSkyWild(ownToo: true);
                List<ZDOID> ids = SkyBuild.SpawnNetworked(skyRoomData.m_prefab.Asset, SkyCenter, SkyRot, transform.position);
                foreach (var above in skyAbove) { ids.AddRange(SkyBuild.SpawnNetworked(above.data.m_prefab.Asset, above.pos, above.rot, transform.position)); }
                zdo.Set(SkyNetKey, ids.Count > 0 ? EncounterArena.Encode(ids) : "none");
                Jotunn.Logger.LogInfo($"[Sky] {ids.Count} room part(s) spawned");
            }
        }

        private bool RollSky(EncounterDefinition def) => def.SkyArena?.Wave != null && (m_nview.GetZDO().GetInt(RollsKey, 0) & RewardPayout.SkyHit) != 0;

        private void OpenSky(EncounterDefinition def)
        {
            ZDO zdo = m_nview.GetZDO();
            string handle = zdo.GetString(HandleKey, string.Empty);
            if (handle.Length > 0 && API.IsAvailable) { API.StopChallenge(handle); }
            zdo.Set(SkyStageKey, SkyOpen);
            zdo.RemoveLong(LeftAtKey.GetStableHashCode());
            UpdateSkyPieces(StateActive);
            SkyOwnerTick();
            zdo.Set(SkyGroundKey, GroundLanding);
            SpawnClaimPiles(def);
            Jotunn.Logger.LogInfo($"[Sky] {def.Location}: ground waves claimed, the door is open");
        }

        private void StartSkyWave()
        {
            ZDO zdo = m_nview.GetZDO();
            EncounterDefinition def = Definition;
            if (def?.SkyArena?.Wave == null || !API.IsAvailable) { Jotunn.Logger.LogWarning("[Sky] no sky wave to start"); return; }
            VFChallengeDefinition wave = WaveRoller.Roll(def, new List<EncounterWave> { def.SkyArena.Wave }, SelectChallenge(def, Participants().Count), out _, out string summary);
            if (wave.ExplicitPhases.Count == 0) { Jotunn.Logger.LogWarning("[Sky] the sky wave has no creatures"); return; }
            wave.HoldRewardsUntilClaimed = API.SupportsClaim;
            wave.SuppressAnnouncements = !def.ShowAnnouncements;

            int count = Mathf.Max(1, def.SpawnPoints);
            Vector3[] points = new Vector3[count];
            for (int i = 0; i < count; i++)
            {
                float a = (i + 0.5f) / count * Mathf.PI * 2f;
                points[i] = SkyFloorAt(new Vector3(Mathf.Sin(a) * 12f, 0f, 2f + Mathf.Cos(a) * 12f)) + Vector3.up * 0.5f;
            }
            SweepSkyWild(ownToo: false);
            string handle = API.StartChallenge(wave, points, SkyStonePos + Vector3.up * 0.5f);
            if (string.IsNullOrEmpty(handle)) { Jotunn.Logger.LogWarning("[Sky] Fortress did not start the sky wave"); return; }
            zdo.Set(SkyHandleKey, handle);
            zdo.Set(SkyStageKey, SkyFight);
            zdo.RemoveLong(SkyOutAtKey.GetStableHashCode());
            missingRunTicks = 0;
            Jotunn.Logger.LogInfo($"[Sky] {def.Location}: the door is sealed, the sky wave starts: {summary}");
        }

        private void SkyTick()
        {
            ZDO zdo = m_nview.GetZDO();
            switch (SkyStage)
            {
                case SkyOpen:
                    if (zdo.GetBool(SkyAbandonedKey, false)) { Fail(abandoned: true); return; }
                    CheckArena();
                    return;

                case SkyFight:
                    VFChallengeState run = API.IsAvailable ? API.GetChallengeState(zdo.GetString(SkyHandleKey, string.Empty)) : null;
                    if (run != null && (run.Claimable || run.Completed))
                    {
                        zdo.Set(SkyStageKey, SkyCleared);
                        zdo.RemoveLong(SkyOutAtKey.GetStableHashCode());
                        Jotunn.Logger.LogInfo("[Sky] the sky wave is cleared, the door is open again");
                        return;
                    }
                    if (zdo.GetBool(SkyAbandonedKey, false)) { Fail(abandoned: true); return; }
                    if (run != null && run.Stopped) { SkyFail("the sky run was stopped"); return; }
                    if (run == null || !run.Exists)
                    {
                        if (++missingRunTicks >= MissingRunTicksToFail) { SkyFail("the sky run is gone"); }
                        return;
                    }
                    missingRunTicks = 0;
                    if (SkyOut(Sky.OutFailSeconds, failIfAllDead: true)) { SkyFail("no bound player in the room"); }
                    return;

                case SkyCleared:
                    if (SkyOut(SkyLeaveGraceSeconds, failIfAllDead: false, anyone: true)) { SkyWin(); }
                    return;

                case SkyEnding:
                    if (SkyOut(SkyLeaveGraceSeconds, failIfAllDead: false, anyone: true)) { Fail(zdo.GetBool(SkyAbandonedKey, false)); }
                    return;
            }
        }

        private bool SkyOut(float seconds, bool failIfAllDead, bool anyone = false)
        {
            ZDO zdo = m_nview.GetZDO();
            List<Participant> bound = Participants();
            List<Player> present = Player.GetAllPlayers().Where(p => p != null && bound.Any(b => b.Id == p.GetPlayerID())).ToList();
            if (failIfAllDead && bound.Count > 0 && present.Count == bound.Count && present.All(p => p.IsDead())) { return true; }

            int key = SkyOutAtKey.GetStableHashCode();
            if (anyone ? AnyoneInSky() || CaveKeep.AnyAway(zdo) : present.Any(p => !p.IsDead() && InSky(p.transform.position))) { zdo.RemoveLong(key); return false; }
            long now = NowTicks(), outAt = zdo.GetLong(key, 0L);
            if (outAt == 0L) { zdo.Set(key, now); return false; }
            return now - outAt >= (long)(seconds * System.TimeSpan.TicksPerSecond);
        }

        private void ClaimSky(bool inCave)
        {
            ZDO zdo = m_nview.GetZDO();
            EncounterDefinition def = Definition;
            if (def == null || zdo.GetBool(SkyClaimedKey, false)) { return; }
            zdo.Set(SkyClaimedKey, true);
            string handle = zdo.GetString(SkyHandleKey, string.Empty);
            if (handle.Length > 0 && API.IsAvailable) { API.ClaimChallenge(handle); }

            if (def.SkyArena.PaysRewards) { RewardPayout.Request(zdo.m_uid, RewardPayout.Sky, inCave: inCave); }
            Jotunn.Logger.LogInfo($"[Sky] {def.Location}: claimed in the sky");
        }

        private void SkyWin()
        {
            if (!m_nview.GetZDO().GetBool(SkyClaimedKey, false)) { ClaimSky(inCave: false); }
            SkyCleanup();
            winPending = true;
            SettleOnEnd();
            StartCoroutine(WinThenSink());
        }

        private void SkyFail(string why)
        {
            Jotunn.Logger.LogInfo($"[Sky] failed: {why}");
            Fail();
        }

        private void EndSkyWaves(bool abandoned)
        {
            ZDO zdo = m_nview.GetZDO();
            string handle = zdo.GetString(SkyHandleKey, string.Empty);
            if (handle.Length > 0 && API.IsAvailable) { API.StopChallenge(handle); }
            SweepSkyWild(ownToo: false);
            zdo.Set(SkyAbandonedKey, abandoned);
            zdo.RemoveLong(SkyOutAtKey.GetStableHashCode());
            zdo.Set(SkyStageKey, SkyEnding);
            Jotunn.Logger.LogInfo("[Sky] the waves are over; the room stays until it is empty");
            Tell(ZNetView.Everybody, AnyoneInSky() ? "The grove falls silent. Leave through the door" : "The grove falls silent");
        }

        private void SkyCleanup()
        {
            if (Sky == null || !Valid || !m_nview.IsOwner()) { return; }
            ZDO zdo = m_nview.GetZDO();
            List<ZDOID> parts = EncounterArena.Decode(zdo.GetString(SkyNetKey, string.Empty));
            if (parts.Count == 0 && SkyStage == SkyNone) { return; }
            parts = parts.Union(SkyZdos().Where(z => IsThisCave(z) && !IsCreature(z)).Select(z => z.m_uid)).ToList();
            SweepSkyWild(ownToo: true);
            MoveSkyLeftovers(new HashSet<ZDOID>(parts));
            EncounterArena.Destroy(parts);
            if (parts.Count > 0) { zdo.Set(SkyNetKey, "none"); }
            string handle = zdo.GetString(SkyHandleKey, string.Empty);
            if (handle.Length > 0 && API.IsAvailable) { API.StopChallenge(handle); }
        }

        private static readonly int FortressMark = "VFDrops".GetStableHashCode();
        private static readonly int FortressRecords = "spawned_creature_records".GetStableHashCode();
        private static readonly int FortressPlacing = "phase_spawn_in_flight".GetStableHashCode();

        private List<ZDO> SkyZdos()
        {
            List<ZDO> found = new List<ZDO>();
            if (ZDOMan.instance == null) { return found; }
            HashSet<ZoneSystem.SectorIndex> visited = new HashSet<ZoneSystem.SectorIndex>();
            Vector2s zone = ZoneSystem.GetZone(transform.position);
            for (int x = -2; x <= 2; x++)
            {
                for (int y = -2; y <= 2; y++) { ZDOMan.instance.FindObjects(new Vector2s(zone.x + x, zone.y + y), found, visited); }
            }
            return found.Where(z => z != null && z.IsValid()).ToList();
        }

        private bool IsThisCave(ZDO zdo)
        {
            Vector3 cave = SkyBuild.CaveOf(zdo);
            return cave != Vector3.zero && Utils.DistanceXZ(cave, transform.position) < 3f;
        }

        private static GameObject PrefabOf(ZDO zdo) => ZNetScene.instance != null ? ZNetScene.instance.GetPrefab(zdo.GetPrefab()) : null;

        private static bool IsCreature(ZDO zdo)
        {
            GameObject prefab = PrefabOf(zdo);
            return prefab != null && prefab.GetComponent<Character>() != null;
        }

        private void SweepSkyWild(bool ownToo)
        {
            List<ZDO> near = SkyZdos();
            List<ZDOID> gone = new List<ZDOID>();
            HashSet<ZDOID> tracked = null;
            bool placing = false;
            foreach (ZDO zdo in near)
            {
                if (!InSky(zdo.GetPosition())) { continue; }
                GameObject prefab = PrefabOf(zdo);
                if (prefab == null) { continue; }
                Character creature = prefab.GetComponent<Character>();
                if (creature == null)
                {
                    bool spawner = prefab.GetComponent<CreatureSpawner>() != null || prefab.GetComponent<SpawnArea>() != null;
                    if (spawner && (IsThisCave(zdo) || !InStandingCave(zdo))) { gone.Add(zdo.m_uid); }
                    continue;
                }
                if (creature is Player || zdo.GetBool(ZDOVars.s_tamed, creature.m_tamed) || creature.m_faction == Character.Faction.PlayerSpawned) { continue; }
                if (IsThisCave(zdo) ? !ownToo : InStandingCave(zdo)) { continue; }
                GameObject go = ZNetScene.instance.FindInstance(zdo.m_uid);
                Character live = go != null ? go.GetComponent<Character>() : null;
                if ((live != null ? live : creature).m_faction == Character.Faction.Boss) { continue; }
                if (tracked == null) { tracked = FortressTracked(near, out placing); }
                if (tracked.Contains(zdo.m_uid) || placing && zdo.GetInt(FortressMark, -1) != -1) { continue; }
                gone.Add(zdo.m_uid);
            }
            EncounterArena.Destroy(gone);
            if (gone.Count > 0) { Jotunn.Logger.LogInfo($"[Sky] removed {gone.Count} creature(s)/spawner(s) from the cave"); }
        }

        private static bool InStandingCave(ZDO zdo)
        {
            Vector3 cave = SkyBuild.CaveOf(zdo);
            ZDO stone = cave != Vector3.zero ? StoneLinks.StoneAt(cave) : null;
            return stone != null && stone.GetInt(StateKey, StateIdle) == StateActive && stone.GetInt(SkyStageKey, SkyNone) != SkyNone;
        }

        private static HashSet<ZDOID> FortressTracked(List<ZDO> near, out bool placing)
        {
            HashSet<ZDOID> ids = new HashSet<ZDOID>();
            placing = false;
            foreach (ZDO run in near)
            {
                placing |= run.GetBool(FortressPlacing);
                byte[] records = run.GetByteArray(FortressRecords);
                if (records == null || records.Length == 0) { continue; }
                try
                {
                    using (BinaryReader reader = new BinaryReader(new MemoryStream(records)))
                    {
                        for (int left = reader.ReadInt32(); left > 0; left--)
                        {
                            ids.Add(new ZDOID(reader.ReadInt64(), reader.ReadUInt32()));
                            reader.ReadString();
                        }
                    }
                }
                catch (System.Exception) { placing = true; }
            }
            return ids;
        }

        private void MoveSkyLeftovers(HashSet<ZDOID> roomParts)
        {
            Vector3 target = GroundLanding;
            int moved = 0;
            List<GameObject> loose = FindObjectsOfType<TombStone>().Select(t => t.gameObject)
                .Concat(FindObjectsOfType<ItemDrop>().Select(i => i.gameObject)).ToList();
            foreach (GameObject go in loose)
            {
                if (go == null || !InSky(go.transform.position)) { continue; }
                ZNetView view = go.GetComponent<ZNetView>();
                if (view == null || !view.IsValid() || roomParts.Contains(view.GetZDO().m_uid)) { continue; }
                Vector2 jitter = Random.insideUnitCircle * 1.5f;
                Vector3 p = target + new Vector3(jitter.x, 0.5f, jitter.y);
                view.ClaimOwnership();
                go.transform.position = p;
                Rigidbody body = go.GetComponent<Rigidbody>();
                if (body != null) { body.position = p; body.velocity = Vector3.zero; }
                view.GetZDO().SetPosition(p);
                if (go.GetComponent<TombStone>() != null) { view.GetZDO().Set(ZDOVars.s_spawnPoint, p); }
                moved++;
            }
            if (moved > 0) { Jotunn.Logger.LogInfo($"[Sky] moved {moved} tombstone(s)/item(s) to the ground door"); }
        }

        internal static void RemoveSkyKeys(ZDO zdo)
        {
            foreach (string key in new[] { SkyHandleKey, SkyNetKey, CaveKeep.AwayKey, CaveKeep.SavedKey }) { zdo.RemoveString(key.GetStableHashCode()); }
            zdo.RemoveInt(SkyStageKey.GetStableHashCode());
            zdo.RemoveLong(SkyOutAtKey.GetStableHashCode());
            zdo.Set(SkyClaimedKey, false);
            zdo.Set(SkyAbandonedKey, false);
        }
    }
}
