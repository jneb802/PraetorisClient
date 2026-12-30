using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using HarmonyLib;
using Jotunn.Managers;
using UnityEngine;

namespace PraetorisClient.Pyre
{
    // Burns every burnable building piece inside a circle, from the top down by default, for a server event.
    // Fire runs on the client that owns each fire object, so an admin client runs the burn, not the
    // dedicated server. The burn starts house fires itself and does not need the world modifier
    // "fire hazard" (global key Fire). With that key off, the fires throw no cinders, so nothing
    // outside the circle can catch fire: not the grass, not the stage, not player bases.
    internal static class PyreBurn
    {
        private const string FirePrefab = "HouseFire";
        // A HouseFire lives 30 s (TimedDestruction). Do not light a second fire on a piece before then.
        private const float FireLifetime = 30f;
        private const float BurnThroughFireDamage = 100000f;

        private static Settings? _settings;
        private static Coroutine? _run;
        private static string _outcome = "";
        private static readonly Dictionary<ZDOID, PieceState> States = new();
        private static float _startTime;
        private static int _firesLit;
        private static int _burnedThrough;
        private static int _startPieces;
        private static int _lastWet;

        private sealed class Settings
        {
            internal readonly long World = ZNet.instance.GetWorldUID();
            internal Vector3 Center;
            internal float Radius = 25f;
            internal float WaveSeconds = 5f;
            internal int FiresPerWave = 30;
            internal int FiresPerPiece = 3;
            internal int Spread;
            internal float MaxMinutes = 30f;
            internal bool FromTop = true;
        }

        private sealed class PieceState
        {
            internal int Fires;
            internal float LastFire = float.NegativeInfinity;
        }

        internal static void Register()
        {
            _ = new Terminal.ConsoleCommand(
                "pyre_burn",
                "Burn the building pieces in a circle from the top down (admin). Usage: pyre_burn start [radius=25] [wave=5] [fires=30] [tries=3] [spread=0] [minutes=30] [from=top|bottom] [x=<x> z=<z>] | stop | status",
                Run);
        }

        private static void Run(Terminal.ConsoleEventArgs args)
        {
            if (ZNet.instance == null || ZNet.World == null || Player.m_localPlayer == null)
            {
                args.Context.AddString("pyre_burn: join a world first.");
                return;
            }

            if (!ZNet.instance.IsServer() && !SynchronizationManager.Instance.PlayerIsAdmin)
            {
                args.Context.AddString("pyre_burn: only an admin can use this command.");
                return;
            }

            string action = args.Length >= 2 ? args[1].ToLowerInvariant() : "status";
            switch (action)
            {
                case "start":
                    args.Context.AddString(Start(args));
                    break;
                case "stop":
                    args.Context.AddString(Stop("stopped by command"));
                    break;
                case "status":
                    args.Context.AddString(Status());
                    break;
                default:
                    args.Context.AddString("Usage: pyre_burn start [radius=25] [wave=5] [fires=30] [tries=3] [spread=0] [minutes=30] [from=top|bottom] [x=<x> z=<z>] | stop | status");
                    break;
            }
        }

        private static string Start(Terminal.ConsoleEventArgs args)
        {
            if (_run != null)
            {
                return "pyre_burn: a burn is already running. " + Status();
            }

            Settings settings = new() { Center = Player.m_localPlayer.transform.position };
            bool haveX = false;
            bool haveZ = false;
            for (int index = 2; index < args.Length; index++)
            {
                string[] pair = args[index].Split('=');
                if (pair.Length == 2 && pair[0].ToLowerInvariant() == "from")
                {
                    string from = pair[1].ToLowerInvariant();
                    if (from != "top" && from != "bottom")
                    {
                        return "pyre_burn: from must be top or bottom.";
                    }

                    settings.FromTop = from == "top";
                    continue;
                }

                if (pair.Length != 2 || !float.TryParse(pair[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float value)
                    || float.IsNaN(value) || float.IsInfinity(value))
                {
                    return "pyre_burn: cannot read '" + args[index] + "'. Write each option as name=value.";
                }

                switch (pair[0].ToLowerInvariant())
                {
                    case "radius": settings.Radius = Mathf.Clamp(value, 1f, 100f); break;
                    case "wave": settings.WaveSeconds = Mathf.Clamp(value, 1f, 60f); break;
                    case "fires": settings.FiresPerWave = Mathf.Clamp((int)value, 1, 200); break;
                    case "tries": settings.FiresPerPiece = Mathf.Clamp((int)value, 1, 20); break;
                    case "spread": settings.Spread = Mathf.Clamp((int)value, 0, 4); break;
                    case "minutes": settings.MaxMinutes = Mathf.Clamp(value, 1f, 120f); break;
                    case "x": settings.Center.x = value; haveX = true; break;
                    case "z": settings.Center.z = value; haveZ = true; break;
                    default: return "pyre_burn: unknown option '" + pair[0] + "'.";
                }
            }

            if (haveX != haveZ)
            {
                return "pyre_burn: give both x= and z=, or neither.";
            }

            if (!AreaLoaded(settings, true))
            {
                return "pyre_burn: area not loaded. Move closer and wait for the entire circle to load.";
            }

            if (ZNetScene.instance.GetPrefab(FirePrefab) == null)
            {
                return "pyre_burn: prefab " + FirePrefab + " is missing.";
            }

            List<WearNTear> pieces = BurnablePieces(settings);
            if (pieces.Count == 0)
            {
                return "pyre_burn: no burnable piece within " + settings.Radius.ToString("0", CultureInfo.InvariantCulture) + " m.";
            }

            _settings = settings;
            States.Clear();
            _firesLit = 0;
            _burnedThrough = 0;
            _lastWet = 0;
            _startPieces = pieces.Count;
            _startTime = Time.time;
            _run = PraetorisClientPlugin.Instance!.StartCoroutine(Burn());
            string message = string.Format(CultureInfo.InvariantCulture,
                "pyre_burn: started at {0:0.0} {1:0.0} radius {2:0} m: {3} burnable pieces, {4} fires every {5:0.#} s, burn through after {6} fires, spread {7}, stop after {8:0} min, from the {9}.",
                settings.Center.x, settings.Center.z, settings.Radius, pieces.Count, settings.FiresPerWave,
                settings.WaveSeconds, settings.FiresPerPiece, settings.Spread, settings.MaxMinutes,
                settings.FromTop ? "top" : "bottom");
            PraetorisClientPlugin.Log.LogInfo(message);
            return message;
        }

        private static string Stop(string reason)
        {
            if (_run == null)
            {
                return "pyre_burn: no burn is running.";
            }

            PraetorisClientPlugin.Instance!.StopCoroutine(_run);
            return End(reason, announce: false);
        }

        [HarmonyPatch(typeof(Game), "Shutdown")]
        private static class Shutdown
        {
            private static void Prefix() => Stop("interrupted by shutdown");
        }

        private static bool AreaLoaded(Settings settings, bool checkObjects = false)
        {
            if (Game.instance == null || Game.instance.IsShuttingDown() || Player.m_localPlayer == null ||
                Player.m_localPlayer.IsTeleporting() || ZNet.instance == null || ZNet.World == null ||
                ZNet.GetConnectionStatus() != ZNet.ConnectionStatus.Connected || ZNet.instance.GetWorldUID() != settings.World ||
                ZoneSystem.instance == null || ZNetScene.instance == null || ZDOMan.instance == null ||
                ZNetScene.instance.OutsideActiveArea(settings.Center))
            {
                return false;
            }

            // A loaded center can still have an unloaded edge. Check every zone touched by the circle.
            Vector3 extent = new Vector3(settings.Radius, 0f, settings.Radius);
            Vector2s min = ZoneSystem.GetZone(settings.Center - extent);
            Vector2s max = ZoneSystem.GetZone(settings.Center + extent);
            for (int x = min.x; x <= max.x; x++)
            for (int z = min.y; z <= max.y; z++)
            {
                Vector2s zone = new Vector2s(x, z);
                Vector3 point = ZoneSystem.GetZonePos(zone);
                float dx = Mathf.Max(0, Mathf.Abs(point.x - settings.Center.x) - ZoneSystem.c_ZoneSizeHalf);
                float dz = Mathf.Max(0, Mathf.Abs(point.z - settings.Center.z) - ZoneSystem.c_ZoneSizeHalf);
                if (dx * dx + dz * dz > settings.Radius * settings.Radius) continue;
                if (ZNetScene.instance.OutsideActiveArea(point) || !ZoneSystem.instance.IsZoneLoaded(zone) ||
                    (checkObjects && !ZNetScene.instance.IsAreaReady(point))) return false;
            }
            return true;
        }

        private static string Status()
        {
            if (_run != null) return "pyre_burn: running. " + Summary();
            const string idle = "pyre_burn: no run on this client. ";
            if (_settings == null) return idle;
            string count = AreaLoaded(_settings, true)
                ? BurnablePieces(_settings).Count + " burnable pieces still stand in the last circle."
                : "area not loaded.";
            return idle + "Last run " + _outcome + ". " + count;
        }

        private static string Summary()
        {
            int left = _settings == null ? 0 : BurnablePieces(_settings).Count;
            return string.Format(CultureInfo.InvariantCulture,
                "{0:0} s since start, {1} of {2} burnable pieces left, {3} fires lit, {4} pieces burned through, {5} wet pieces skipped in the last wave. Now: {6} fires, {7} smoke, {8} item drops, {9} objects.",
                Time.time - _startTime, left, _startPieces, _firesLit, _burnedThrough, _lastWet,
                Fire.s_fires.Count, Smoke.GetTotalSmoke(), ItemDrop.s_instances.Count, ZDOMan.instance.NrOfObjects());
        }

        private static IEnumerator Burn()
        {
            Settings settings = _settings!;
            float nextWave = Time.time;
            while (true)
            {
                if (!AreaLoaded(settings))
                {
                    End("interrupted because the area unloaded", announce: false);
                    yield break;
                }
                if (Time.time < nextWave)
                {
                    yield return null;
                    continue;
                }
                if (Time.time - _startTime > settings.MaxMinutes * 60f)
                {
                    End("stopped at the time limit");
                    yield break;
                }

                List<WearNTear> pieces = BurnablePieces(settings);
                if (pieces.Count == 0)
                {
                    if (AreaLoaded(settings, true)) End("finished", announce: true);
                    else End("interrupted because the area was not ready", announce: false);
                    yield break;
                }

                Wave(settings, pieces);
                PraetorisClientPlugin.Log.LogInfo("pyre_burn: " + Summary());
                nextWave = Time.time + settings.WaveSeconds;
                yield return null;
            }
        }

        private static string End(string reason, bool announce = true)
        {
            _run = null;
            _outcome = reason;
            string message = "pyre_burn: " + reason + "." + (announce ? " " + Summary() : "");
            PraetorisClientPlugin.Log.LogInfo(message);
            if (announce && Chat.instance != null)
            {
                Chat.instance.AddString(message);
            }
            return message;
        }

        // From the top (default), the highest pieces burn first and the fire moves down the build.
        // From the bottom the fire climbs, but the upper part does not fall when the lower part is
        // gone: in the odin#515 test the body floated for 10 minutes. A piece that has had its share
        // of fires and still stands burns through: the iron-reinforced frame has 2000 health and a
        // house fire does not destroy it before the fire goes out.
        private static void Wave(Settings settings, List<WearNTear> pieces)
        {
            pieces.Sort((left, right) => settings.FromTop
                ? right.transform.position.y.CompareTo(left.transform.position.y)
                : left.transform.position.y.CompareTo(right.transform.position.y));
            GameObject prefab = ZNetScene.instance.GetPrefab(FirePrefab);
            float now = Time.time;
            int budget = settings.FiresPerWave;
            int wet = 0;
            foreach (WearNTear piece in pieces)
            {
                if (budget <= 0)
                {
                    break;
                }

                ZDOID id = piece.m_nview.GetZDO().m_uid;
                if (!States.TryGetValue(id, out PieceState state))
                {
                    States[id] = state = new PieceState();
                }

                if (now - state.LastFire < FireLifetime)
                {
                    continue;
                }

                if (piece.IsWet())
                {
                    wet++;
                    continue;
                }

                budget--;
                state.LastFire = now;
                if (state.Fires >= settings.FiresPerPiece)
                {
                    BurnThrough(piece);
                    continue;
                }

                state.Fires++;
                Ignite(piece, prefab, settings.Spread);
            }

            _lastWet = wet;
        }

        private static void Ignite(WearNTear piece, GameObject prefab, int spread)
        {
            Collider? collider = piece.GetComponentInChildren<Collider>();
            Vector3 point = collider != null ? collider.bounds.center : piece.transform.position;
            GameObject fire = Object.Instantiate(prefab, point, Quaternion.identity);
            // Spread 0 stops cinders even when the Fire key is on. The fire goes out when its piece is gone.
            fire.GetComponent<CinderSpawner>()?.Setup(spread, piece.gameObject);
            _firesLit++;
        }

        private static void BurnThrough(WearNTear piece)
        {
            HitData hit = new();
            hit.m_damage.m_fire = BurnThroughFireDamage;
            hit.m_point = piece.transform.position;
            hit.m_hitType = HitData.HitType.CinderFire;
            hit.m_dodgeable = false;
            hit.m_blockable = false;
            piece.Damage(hit);
            _burnedThrough++;
        }

        private static List<WearNTear> BurnablePieces(Settings settings)
        {
            List<WearNTear> result = new();
            float radiusSquared = settings.Radius * settings.Radius;
            foreach (WearNTear piece in WearNTear.GetAllInstances())
            {
                if (piece == null || !piece.m_burnable || piece.m_nview == null || !piece.m_nview.IsValid())
                {
                    continue;
                }

                Vector3 offset = piece.transform.position - settings.Center;
                offset.y = 0f;
                if (offset.sqrMagnitude > radiusSquared)
                {
                    continue;
                }

                if (piece.m_nview.GetZDO().GetFloat(ZDOVars.s_health, piece.m_health) <= 0f)
                {
                    continue;
                }

                result.Add(piece);
            }

            return result;
        }
    }
}
