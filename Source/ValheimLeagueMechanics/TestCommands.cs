#nullable disable
using System.Collections.Generic;
using System.Linq;
using Jotunn.Entities;
using Jotunn.Managers;
using UnityEngine;

namespace ValheimEncounters
{
    internal static class TestFlags
    {
        internal static bool PauseScanner;
        internal static bool ShowCandidates;
        internal static bool SkipGrace;
        internal static bool SkipCooldown;
        internal static void Reset() { PauseScanner = ShowCandidates = SkipGrace = SkipCooldown = false; }
    }

    internal static class TestCommands
    {
        internal static void Register()
        {
            CommandManager.Instance.AddConsoleCommand(new ForceCommand());
            CommandManager.Instance.AddConsoleCommand(new SpendCommand());
            CommandManager.Instance.AddConsoleCommand(new LocationsCommand());
            CommandManager.Instance.AddConsoleCommand(new LocInfoCommand());
            CommandManager.Instance.AddConsoleCommand(new StoneProbeCommand());
            CommandManager.Instance.AddConsoleCommand(new AreaDiagCommand());
            CommandManager.Instance.AddConsoleCommand(new QuotaCommand());
            CommandManager.Instance.AddConsoleCommand(new GatesCommand());
            CommandManager.Instance.AddConsoleCommand(new StonesCommand());
            CommandManager.Instance.AddConsoleCommand(new ClearStonesCommand());
        }

        private static void Print(string text)
        {
            foreach (string line in text.Split((char)10)) { Console.instance?.Print(line); Jotunn.Logger.LogInfo(line); }
        }

        private class ForceCommand : ConsoleCommand
        {
            public override string Name => "ve_force";
            public override string Help => "ve_force grace|cooldown|scanner [on|off] flips a test switch inside the real check";
            public override bool IsCheat => true;
            public override void Run(string[] args)
            {
                if (args.Length > 0)
                {
                    bool? to = args.Length > 1 ? args[1] == "on" : (bool?)null;
                    switch (args[0])
                    {
                        case "scanner": TestFlags.PauseScanner = !(to ?? TestFlags.PauseScanner); break;
                        case "grace": TestFlags.SkipGrace = to ?? !TestFlags.SkipGrace; break;
                        case "cooldown": TestFlags.SkipCooldown = to ?? !TestFlags.SkipCooldown; break;
                        default: Print("ve_force unknown switch " + args[0]); return;
                    }
                }
                Print($"ve_force scanner={!TestFlags.PauseScanner} grace={TestFlags.SkipGrace} cooldown={TestFlags.SkipCooldown}");
                if (TestFlags.SkipGrace) { StoneRegistry.Tick(); }
            }
        }

        private class SpendCommand : ConsoleCommand
        {
            public override string Name => "ve_spend";
            public override string Help => "ve_spend [radius|all] marks stones spent (default within 100 m)";
            public override bool IsCheat => true;
            public override void Run(string[] args)
            {
                if (!StoneRegistry.Ready || Player.m_localPlayer == null) { return; }
                bool all = args.Length > 0 && args[0] == "all";
                float radius = 100f;
                if (!all && args.Length > 0) { float.TryParse(args[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out radius); }
                Vector3 me = Player.m_localPlayer.transform.position;
                int n = 0;
                foreach (ZDOID id in StoneRegistry.All.ToList())
                {
                    ZDO zdo = ZDOMan.instance.GetZDO(id);
                    if (zdo == null || zdo.GetInt(EncounterStone.StateKey, EncounterStone.StateIdle) == EncounterStone.StateSpent) { continue; }
                    if (!all && Utils.DistanceXZ(zdo.GetPosition(), me) > radius) { continue; }
                    zdo.Set(EncounterStone.StateKey, EncounterStone.StateSpent);
                    zdo.Set(EncounterStone.SpentAtKey, StoneRegistry.NowUnix());
                    n++;
                }
                Print($"ve_spend marked {n} stone(s) spent");
                StoneRegistry.Tick();
            }
        }

        private class LocationsCommand : ConsoleCommand
        {
            public override string Name => "ve_locations";
            public override string Help => "ve_locations lists every location with quantity, unique and map-icon flags";
            public override bool IsCheat => true;
            public override void Run(string[] args)
            {
                if (ZoneSystem.instance == null) { return; }
                Dictionary<string, int> placed = new Dictionary<string, int>();
                foreach (ZoneSystem.LocationInstance inst in ZoneSystem.instance.m_locationInstances.Values)
                {
                    string n = EncounterPlacement.NameOf(inst.m_location) ?? "?";
                    placed[n] = placed.TryGetValue(n, out int c) ? c + 1 : 1;
                }
                foreach (ZoneSystem.ZoneLocation loc in ZoneSystem.instance.m_locations)
                {
                    if (loc == null || !loc.m_enable) { continue; }
                    string n = EncounterPlacement.NameOf(loc) ?? loc.m_prefabName;
                    placed.TryGetValue(n, out int count);
                    Print($"ve_loc {n}|{loc.m_biome}|qty={loc.m_quantity}|inWorld={count}|allowed={LocationRules.Allowed(loc, n)}|iconAlways={loc.m_iconAlways}|iconPlaced={loc.m_iconPlaced}|unique={loc.m_unique}|group={loc.m_group}|inner={loc.m_interiorRadius:0.#}|outer={loc.m_exteriorRadius:0.#}");
                }
            }
        }

        private class LocInfoCommand : ConsoleCommand
        {
            public override string Name => "ve_locinfo";
            public override string Help => "ve_locinfo <LocationName> prints its flags and the component types in its prefab";
            public override bool IsCheat => true;
            public override void Run(string[] args)
            {
                if (args.Length < 1 || ZoneSystem.instance == null) { return; }
                ZoneSystem.ZoneLocation zl = ZoneSystem.instance.GetLocation(args[0]);
                if (zl == null) { Print("ve_locinfo unknown " + args[0]); return; }
                Print($"ve_locinfo {args[0]} biome={zl.m_biome} qty={zl.m_quantity} unique={zl.m_unique} iconAlways={zl.m_iconAlways} iconPlaced={zl.m_iconPlaced} prioritized={zl.m_prioritized} centerFirst={zl.m_centerFirst} group={zl.m_group} groupMax={zl.m_groupMax} snapToWater={zl.m_snapToWater} inner={zl.m_interiorRadius} outer={zl.m_exteriorRadius} minDistSimilar={zl.m_minDistanceFromSimilar}");
                zl.m_prefab.Load();
                GameObject asset = zl.m_prefab.Asset;
                if (asset == null) { Print("ve_locinfo prefab not loaded"); return; }
                Location loc = asset.GetComponent<Location>();
                if (loc != null) { Print($"ve_locinfo Location noBuild={loc.m_noBuild} hasInterior={loc.m_hasInterior} applyRandomDamage={loc.m_applyRandomDamage} clearArea={loc.m_clearArea}"); }
                Dictionary<string, int> types = new Dictionary<string, int>();
                List<string> named = new List<string>();
                foreach (Component c in asset.GetComponentsInChildren<Component>(true))
                {
                    if (c == null || c is Transform || c is Renderer || c is MeshFilter || c is Collider || c is LODGroup) { continue; }
                    string t = c.GetType().Name;
                    types[t] = types.TryGetValue(t, out int n) ? n + 1 : 1;
                    if (c is Trader || c is OfferingBowl || c is Vegvisir || c is RuneStone || c is Teleport || c is ItemStand || c is Character) { named.Add(t + ":" + c.gameObject.name); }
                }
                foreach (KeyValuePair<string, int> kv in types.OrderByDescending(k => k.Value)) { Print($"ve_locinfo  {kv.Key} x{kv.Value}"); }
                foreach (string n in named.Distinct().Take(30)) { Print("ve_locinfo  notable " + n); }
            }
        }

        private class AreaDiagCommand : ConsoleCommand
        {
            public override string Name => "ve_areadiag";
            public override string Help => "ve_areadiag <x> <z> lists objects without an instance round a point";
            public override bool IsCheat => true;
            public override void Run(string[] args)
            {
                if (args.Length < 2 || !float.TryParse(args[0], out float x) || !float.TryParse(args[1], out float z)) { Print("ve_areadiag usage: ve_areadiag <x> <z>"); return; }
                Vector3 point = new Vector3(x, 0f, z);
                Vector2s zone = ZoneSystem.GetZone(point);
                Print($"ve_areadiag zone {zone.x},{zone.y} areaReady={ZNetScene.instance.IsAreaReady(point)}");
                Dictionary<string, int> missing = new Dictionary<string, int>();
                for (int dx = -1; dx <= 1; dx++)
                {
                    for (int dz = -1; dz <= 1; dz++)
                    {
                        Vector2s z2 = new Vector2s(zone.x + dx, zone.y + dz);
                        Print($"ve_areadiag  zone {z2.x},{z2.y} loaded={ZoneSystem.instance.IsZoneLoaded(z2)} prio={ZoneSystem.instance.IsZoneReadyForType(z2, ZDO.ObjectType.Prioritized)} default={ZoneSystem.instance.IsZoneReadyForType(z2, ZDO.ObjectType.Default)} solid={ZoneSystem.instance.IsZoneReadyForType(z2, ZDO.ObjectType.Solid)} terrain={ZoneSystem.instance.IsZoneReadyForType(z2, ZDO.ObjectType.Terrain)}");
                        List<ZDO> found = new List<ZDO>();
                        int index = 0;
                        ZDOMan.instance.FindObjects(z2, found, new HashSet<ZoneSystem.SectorIndex>());
                        foreach (ZDO zdo in found)
                        {
                            if (ZNetScene.instance.FindInstance(zdo) != null) { continue; }
                            GameObject prefab = ZNetScene.instance.GetPrefab(zdo.GetPrefab());
                            string key = (prefab != null ? prefab.name : "hash " + zdo.GetPrefab()) + " type=" + zdo.Type + " at " + zdo.GetPosition().ToString("0");
                            missing[key] = missing.TryGetValue(key, out int n) ? n + 1 : 1;
                            index++;
                        }
                    }
                }
                Print($"ve_areadiag {missing.Count} object kind(s) without an instance");
                foreach (KeyValuePair<string, int> kv in missing.Take(40)) { Print($"ve_areadiag  {kv.Key} x{kv.Value}"); }
            }
        }

        private class StoneProbeCommand : ConsoleCommand
        {
            public override string Name => "ve_stoneprobe";
            public override string Help => "ve_stoneprobe measures the nearest stone's model against the ground";
            public override bool IsCheat => true;
            public override void Run(string[] args)
            {
                if (Player.m_localPlayer == null) { return; }
                EncounterStone best = null;
                float bestDist = 200f;
                foreach (EncounterStone s in Object.FindObjectsOfType<EncounterStone>())
                {
                    float d = Vector3.Distance(s.transform.position, Player.m_localPlayer.transform.position);
                    if (d < bestDist) { bestDist = d; best = s; }
                }
                if (best == null) { Print("ve_stoneprobe no stone within 200 m"); return; }
                Vector3 p = best.transform.position;
                Renderer[] rs = best.GetComponentsInChildren<Renderer>();
                Bounds b = rs.Length > 0 ? rs[0].bounds : new Bounds(p, Vector3.zero);
                foreach (Renderer r in rs) { b.Encapsulate(r.bounds); }
                float ground = ZoneSystem.instance.GetGroundHeight(p);
                ZoneSystem.instance.GetSolidHeight(p, out float solid);
                Heightmap.Biome biome = WorldGenerator.instance.GetBiome(p.x, p.z);
                Print($"ve_stoneprobe at {p} biome={biome} ground={ground:0.00} solid={solid:0.00} modelBottom={b.min.y:0.00} modelTop={b.max.y:0.00} height={b.size.y:0.00} buried={ground - b.min.y:0.00} renderers={rs.Length} hidden={!rs.Any(r => r.enabled)}");
                foreach (Renderer r in rs) { Print($"ve_stoneprobe  {r.name} enabled={r.enabled} min={r.bounds.min.y:0.00} max={r.bounds.max.y:0.00}"); }
            }
        }

        private class QuotaCommand : ConsoleCommand
        {
            public override string Name => "ve_quota";
            public override string Help => "ve_quota <biome> <n> sets how many usable stones a biome may hold (session only)";
            public override bool IsCheat => true;
            public override void Run(string[] args)
            {
                if (args.Length < 2 || !System.Enum.TryParse(args[0], true, out Heightmap.Biome biome) || !int.TryParse(args[1], out int n)) { Print("usage: ve_quota Meadows 1"); return; }
                PlacementScanner.quota[biome] = n;
                Print($"ve_quota {biome} = {n} (usable now {StoneRegistry.UsableIn(biome)})");
            }
        }

        private class GatesCommand : ConsoleCommand
        {
            public override string Name => "ve_gates";
            public override string Help => "ve_gates shows the placement gates for the zones around you";
            public override bool IsCheat => true;
            public override void Run(string[] args)
            {
                if (Player.m_localPlayer == null) { return; }
                Print("ve_gates " + PlacementScanner.Report(Player.m_localPlayer.transform.position).Replace("\n", "\nve_gates "));
            }
        }

        private class StonesCommand : ConsoleCommand
        {
            public override string Name => "ve_stones";
            public override string Help => "ve_stones lists the server's encounter stones";
            public override bool IsCheat => true;
            public override void Run(string[] args)
            {
                if (!StoneRegistry.Ready) { Print("ve_stones list not built yet"); return; }
                int n = 0;
                Dictionary<string, int> counts = new Dictionary<string, int>();
                foreach (ZDOID id in StoneRegistry.All.ToList())
                {
                    ZDO zdo = ZDOMan.instance.GetZDO(id);
                    if (zdo == null) { continue; }
                    n++;
                    string key = StoneRegistry.BiomeOf(zdo) + (zdo.GetInt(EncounterStone.StateKey, EncounterStone.StateIdle) == EncounterStone.StateSpent ? " spent" : (zdo.GetBool(EncounterStone.PendingKey, false) ? " pending" : " usable"));
                    counts[key] = counts.TryGetValue(key, out int c) ? c + 1 : 1;
                    Vector3 p = zdo.GetPosition();
                    int state = zdo.GetInt(EncounterStone.StateKey, EncounterStone.StateIdle);
                    long spentAt = zdo.GetLong(EncounterStone.SpentAtKey, 0L);
                    string spent = state == EncounterStone.StateSpent ? $" spent {StoneRegistry.NowUnix() - spentAt}s ago" : string.Empty;
                    Print($"ve_stones {p.x:0},{p.y:0},{p.z:0} {WorldGenerator.instance.GetBiome(p.x, p.z)} state={state} pending={zdo.GetBool(EncounterStone.PendingKey, false)}{spent}");
                }
                foreach (KeyValuePair<string, int> kv in counts) { Print($"ve_stones count {kv.Key}: {kv.Value}"); }
                Print($"ve_stones total {n}");
            }
        }

        private class ClearStonesCommand : ConsoleCommand
        {
            public override string Name => "ve_clearstones";
            public override string Help => "ve_clearstones removes every encounter stone and clears zone cooldowns";
            public override bool IsCheat => true;
            public override void Run(string[] args)
            {
                int n = StoneRegistry.DestroyAll();
                ZoneCooldowns.ClearAll();
                Print($"ve_clearstones removed {n} stone(s), cooldowns cleared");
            }
        }
    }
}
