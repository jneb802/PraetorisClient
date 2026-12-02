using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Jotunn.Configs;
using UnityEngine;

namespace PraetorisClient
{
    internal static class FreeBuildPlacement
    {
        private static readonly int FreePiece = "Praetoris_FreeBuildPiece".GetStableHashCode();
        private static readonly AccessTools.FieldRef<Player, GameObject> Ghost =
            AccessTools.FieldRefAccess<Player, GameObject>("m_placementGhost");
        private static readonly AccessTools.FieldRef<Piece, ZNetView> View =
            AccessTools.FieldRefAccess<Piece, ZNetView>("m_nview");
        private static readonly MethodInfo Requirements = AccessTools.Method(typeof(Player), nameof(Player.HaveRequirements),
            new[] { typeof(Piece), typeof(Player.RequirementMode) });
        private static Attempt? _attempt;

        private sealed class Attempt
        {
            internal readonly Piece Piece;
            internal bool Free;
            internal bool Marked;
            internal Attempt(Piece piece) => Piece = piece;
        }

        private static bool IsCandidate(Player player, Piece piece) =>
            FreeBuildWard.HasLoadedWards && player == Player.m_localPlayer && piece != null &&
            player.GetSelectedPiece() == piece && player.GetBuildTool().name == PieceTables.Hammer &&
            piece.FreeBuildKey() == GlobalKeys.NoBuildCost && piece.GetComponent<ZNetView>() != null;

        private static bool FreeAtGhost(Player player, Piece piece)
        {
            if (!IsCandidate(player, piece)) return false;
            GameObject ghost = Ghost(player);
            return ghost != null && ghost.activeSelf && ghost.name == piece.name && FreeBuildWard.Permits(ghost.transform.position);
        }

        // Give both vanilla and material-chest patches the selected ghost's ordinary
        // station and DLC fields, with an empty material list for this call only.
        private sealed class PreviewCost
        {
            private readonly Piece _ghost;
            private readonly Piece.Requirement[] _resources;
            private PreviewCost(Piece ghost)
            {
                _ghost = ghost;
                _resources = ghost.m_resources;
                ghost.m_resources = Array.Empty<Piece.Requirement>();
            }

            internal static PreviewCost? Apply(Player player, ref Piece piece)
            {
                if (player == null || !FreeAtGhost(player, piece)) return null;
                piece = Ghost(player).GetComponent<Piece>();
                return new PreviewCost(piece);
            }

            internal void Restore() => _ghost.m_resources = _resources;
        }

        [HarmonyPatch(typeof(Player), nameof(Player.HaveRequirements), typeof(Piece), typeof(Player.RequirementMode))]
        private static class CheckMaterials
        {
            [HarmonyPriority(Priority.First)]
            private static void Prefix(Player __instance, ref Piece piece, Player.RequirementMode mode, out PreviewCost? __state) =>
                __state = mode == Player.RequirementMode.CanBuild ? PreviewCost.Apply(__instance, ref piece) : null;
            private static void Finalizer(PreviewCost? __state) => __state?.Restore();
        }

        [HarmonyPatch(typeof(Hud), "SetupPieceInfo")]
        private static class ShowMaterials
        {
            [HarmonyPriority(Priority.First)]
            private static void Prefix(ref Piece piece, out PreviewCost? __state) =>
                __state = PreviewCost.Apply(Player.m_localPlayer, ref piece);
            private static void Finalizer(PreviewCost? __state) => __state?.Restore();
        }

        // For a hammer placement near a loaded ward, defer the cost check until
        // TryPlacePiece refreshes the final snapped position. All other checks run normally.
        private static bool CheckBeforeSnap(Player player, Piece piece, Player.RequirementMode mode) =>
            IsCandidate(player, piece) || player.HaveRequirements(piece, mode);

        private static bool TryPlace(Player player, Piece piece, out bool free)
        {
            free = false;
            if (!IsCandidate(player, piece)) return player.TryPlacePiece(piece);
            Attempt? previous = _attempt;
            Attempt attempt = new(piece);
            _attempt = attempt;
            try
            {
                bool placed = player.TryPlacePiece(piece);
                free = placed && attempt.Marked;
                return placed;
            }
            finally { _attempt = previous; }
        }

        [HarmonyPatch(typeof(Player), "UpdatePlacement")]
        private static class HammerCost
        {
            private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
            {
                LocalBuilder free = generator.DeclareLocal(typeof(bool));
                CodeMatcher code = new(instructions);
                code.MatchStartForward(new CodeMatch(i => i.Calls(Requirements)))
                    .ThrowIfInvalid("Hammer material check missing")
                    .SetInstructionAndAdvance(CodeInstruction.Call(typeof(FreeBuildPlacement), nameof(CheckBeforeSnap)));
                code.MatchStartForward(new CodeMatch(i => i.Calls(AccessTools.Method(typeof(Player), nameof(Player.TryPlacePiece)))))
                    .ThrowIfInvalid("Hammer placement missing")
                    .InsertAndAdvance(new CodeInstruction(OpCodes.Ldloca, free))
                    .SetInstructionAndAdvance(CodeInstruction.Call(typeof(FreeBuildPlacement), nameof(TryPlace)));
                // The existing free-build world key branches around ConsumeResources.
                // Branch around the whole call so CraftyBoxes cannot debit a chest.
                MethodInfo freeBuildKey = AccessTools.Method(typeof(Piece), nameof(Piece.FreeBuildKey));
                MethodInfo getKey = AccessTools.Method(typeof(ZoneSystem), nameof(ZoneSystem.GetGlobalKey), new[] { typeof(GlobalKeys) });
                code.MatchEndForward(new CodeMatch(i => i.Calls(freeBuildKey)), new CodeMatch(i => i.Calls(getKey)))
                    .ThrowIfInvalid("Hammer free-build key missing")
                    .Advance(1).Insert(new CodeInstruction(OpCodes.Ldloc, free), new CodeInstruction(OpCodes.Or));
                return code.InstructionEnumeration();
            }
        }

        private static bool CheckFinalPoint(Player player, Piece piece)
        {
            Attempt? attempt = _attempt;
            if (attempt == null || attempt.Piece != piece) return true;
            attempt.Free = FreeAtGhost(player, piece);
            if (player.PlacementCostDisabled || player.HaveRequirements(piece, Player.RequirementMode.CanBuild)) return true;
            player.Message(MessageHud.MessageType.Center, "$msg_missingrequirement");
            return false;
        }

        [HarmonyPatch(typeof(Player), nameof(Player.TryPlacePiece))]
        private static class FinalPlacement
        {
            private static bool Prefix(Player __instance, Piece piece)
            {
                if (piece.name != FreeBuildWard.PrefabName || FreeBuildWard.LocalAdmin) return true;
                __instance.Message(MessageHud.MessageType.Center, "Only admins can place a Free Build Ward.");
                return false;
            }

            private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
            {
                Label allowed = generator.DefineLabel();
                CodeMatcher code = new(instructions);
                code.MatchEndForward(new CodeMatch(i => i.Calls(AccessTools.Method(typeof(Player), "UpdatePlacementGhost"))))
                    .ThrowIfInvalid("Final placement ghost update missing")
                    .Advance(1).AddLabels(new[] { allowed }).Insert(
                        new CodeInstruction(OpCodes.Ldarg_0), new CodeInstruction(OpCodes.Ldarg_1),
                        CodeInstruction.Call(typeof(FreeBuildPlacement), nameof(CheckFinalPoint)),
                        new CodeInstruction(OpCodes.Brtrue, allowed), new CodeInstruction(OpCodes.Ldc_I4_0),
                        new CodeInstruction(OpCodes.Ret));
                return code.InstructionEnumeration();
            }
        }

        [HarmonyPatch(typeof(Piece), nameof(Piece.SetCreator))]
        private static class MarkPlacedPiece
        {
            private static void Postfix(Piece __instance, long uid)
            {
                Attempt? attempt = _attempt;
                if (attempt == null || !attempt.Free || attempt.Marked || Player.m_localPlayer.GetPlayerID() != uid) return;
                ZDO data = View(__instance).GetZDO();
                if (data == null || data.GetPrefab() != attempt.Piece.name.GetStableHashCode() ||
                    __instance.transform.position != Ghost(Player.m_localPlayer).transform.position) return;
                data.Set(FreePiece, true);
                attempt.Marked = true;
            }
        }

        [HarmonyPatch(typeof(Piece), nameof(Piece.DropResources))]
        private static class ConstructionRefund
        {
            private static bool Prefix(Piece __instance)
            {
                ZNetView view = View(__instance);
                return view == null || !view.IsValid() || !view.GetZDO().GetBool(FreePiece);
            }
        }
    }
}
