using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Bootstrap;
using HarmonyLib;
using UnityEngine;

namespace PraetorisClient
{
    // Rune Magic adds its accumulator to every RuneStone from a ZoneSystem.Start postfix. Its special case for
    // RuneStone_DragonQueen assumes the vanilla location hierarchy and throws on other copies. The exception
    // stops every later ZoneSystem.Start postfix, which includes the Protective Wards RPC registration, so wards
    // stop answering. This guard keeps one bad runestone from ending the loop.
    internal static class RuneMagicRuneStoneGuard
    {
        internal const string RuneMagicGuid = "hyleanlegend.RuneMagic";
        private const string RuneStonePatchTypeName = "ValheimMod.Patches.RuneStonePatch";
        private static readonly HashSet<string> Reported = new(StringComparer.Ordinal);

        internal static void TryApply(Harmony harmony)
        {
            if (!Chainloader.PluginInfos.ContainsKey(RuneMagicGuid)) return;

            try
            {
                Type patchType = AccessTools.TypeByName(RuneStonePatchTypeName)
                    ?? throw new TypeLoadException("Could not find " + RuneStonePatchTypeName + ".");
                MethodInfo target = AccessTools.DeclaredMethod(patchType, "addRunicEnergyAccumulator", new[] { typeof(GameObject) })
                    ?? throw new MissingMethodException(RuneStonePatchTypeName, "addRunicEnergyAccumulator");
                harmony.Patch(target, finalizer: new HarmonyMethod(typeof(RuneMagicRuneStoneGuard), nameof(SkipFailedRuneStone)));
                PraetorisClientPlugin.Log.LogInfo("Rune Magic runestone setup is guarded against runestones outside their vanilla location.");
            }
            catch (Exception exception)
            {
                PraetorisClientPlugin.Log.LogWarning("Could not guard Rune Magic runestone setup: " + exception.Message);
            }
        }

        private static Exception? SkipFailedRuneStone(Exception? __exception, GameObject __0)
        {
            if (__exception == null) return null;
            string path = Describe(__0);
            if (Reported.Add(path))
                PraetorisClientPlugin.Log.LogWarning($"Rune Magic could not set up runestone {path} " +
                    $"({__exception.GetType().Name}); it was skipped so the other ZoneSystem.Start patches still run.");
            return null;
        }

        private static string Describe(GameObject? runestone)
        {
            if (runestone == null) return "<null>";
            string path = runestone.name;
            for (Transform parent = runestone.transform.parent; parent != null; parent = parent.parent)
                path = parent.name + "/" + path;
            return runestone.scene.IsValid() ? path : path + " (prefab)";
        }
    }
}
