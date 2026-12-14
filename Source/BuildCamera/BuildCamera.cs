using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace PraetorisClient.BuildCameraFeature
{
    /// <summary>
    /// A detached camera for building. The body stays in place and stays vulnerable.
    /// It works only inside the radius of a Sight-Engine that has fuel.
    /// </summary>
    internal static partial class BuildCamera
    {
        private static SightEngine? _engine;
        private static bool _active;
        private static Vector3 _position;
        private static Vector3 _bodyPosition;
        private static Quaternion _rotation;
        private static string _lastEnd = "none";
        private static float _burnTimer;
        private static GUIStyle? _statusStyle;
        private static int CollisionMask => LayerMask.GetMask("Default", "static_solid", "Default_small", "piece", "terrain", "vehicle");
        internal static bool Active => _active;
        internal static bool Uses(SightEngine engine) => _active && _engine == engine;

        internal static string Status()
        {
            string text = $"Build camera: active={_active}, tool={(Player.m_localPlayer && HoldsBuildTool(Player.m_localPlayer))}, camera={_position}, body={(Player.m_localPlayer ? Player.m_localPlayer.transform.position.ToString() : "none")}, lastEnd={_lastEnd}";
            foreach (SightEngine engine in SightEngine.Instances)
                text += $" | Sight-Engine at {engine.transform.position}: fuel={engine.Fuel:0.00}/{MaxFuel.Value}, cores={engine.Cores}/{SightEngine.CoreSlots}, radius={engine.Radius:0.#}, inUse={Uses(engine)}";
            return text;
        }

        internal static void DrawStatus()
        {
            if (!_active || !_engine || Hud.IsUserHidden()) return;
            // Sizes are for a 1080-pixel-high screen and scale with the screen height.
            float scale = Screen.height / 1080f;
            _statusStyle ??= new GUIStyle(GUI.skin.box) { alignment = TextAnchor.MiddleCenter };
            _statusStyle.fontSize = Mathf.RoundToInt(16f * scale);
            GUI.Box(new Rect(Screen.width / 2f - 330f * scale, 45f * scale, 660f * scale, 58f * scale),
                $"BUILD CAMERA  |  fuel {Mathf.CeilToInt(_engine!.Fuel)}  |  radius {_engine.Radius:0.#} m  |  your body stays here\n"
                + $"{Key("Forward")} {Key("Left")} {Key("Backward")} {Key("Right")}: move camera  |  {Key("Jump")} / {Key("Crouch")}: up / down  |  {ToggleKey.Value}: exit", _statusStyle);
        }

        // The player's own binding for a game button, as the game shows it in its key hints.
        private static string Key(string button) => ZInput.instance != null ? ZInput.instance.GetBoundKeyString(button, emptyStringOnMissing: true) : button;

        // The camera moves with the same bound buttons and gamepad sticks that move the body.
        private static bool Held(string key, string joy) => ZInput.GetButton(key) || ZInput.GetButton(joy);

        private static bool UiOpen => Console.IsVisible() || Menu.IsVisible() || InventoryGui.IsVisible() || StoreGui.IsVisible()
            || Minimap.IsOpen() || (Chat.instance && Chat.instance.HasFocus()) || Hud.IsPieceSelectionVisible() || Hud.InRadial();

        private static bool HoldsBuildTool(Player player)
        {
            ItemDrop.ItemData tool = player.RightItem;
            return tool != null && tool.m_shared.m_buildPieces && player.InPlaceMode();
        }

        internal static void Update()
        {
            Player player = Player.m_localPlayer;
            if (!player || !GameCamera.instance) { Stop(null); return; }
            if (_active)
            {
                string? reason = EndReason(player);
                if (reason != null) { Stop(reason); return; }
            }
            if (ToggleKey.Value.IsDown() && !UiOpen)
            {
                if (_active) { Stop("Build camera ended."); return; }
                Start(player);
            }
            if (!_active) return;
            // The machine burns fuel only while a player uses the camera.
            _burnTimer += Time.deltaTime;
            if (_burnTimer >= 1f)
            {
                _engine!.Burn(_burnTimer);
                _burnTimer = 0f;
            }
        }

        private static string? EndReason(Player player)
        {
            if (!_engine || !_engine!.Placed) return "Build camera ended: the Sight-Engine is gone.";
            if (!_engine.Powered) return "Build camera ended: the Sight-Engine is out of Greydwarf eyes.";
            if (!HoldsBuildTool(player)) return "Build camera ended: no build tool in hand.";
            if (player.IsDead() || player.IsTeleporting() || player.InCutscene() || player.IsAttached()) return "Build camera ended.";
            if (!PrivateArea.CheckAccess(_engine.transform.position, flash: false)) return "Build camera ended: no access to the Sight-Engine.";
            if (Vector3.Distance(player.transform.position, _bodyPosition) > 0.5f) return "Build camera ended: your body moved.";
            if (!WithinLimits(_position)) return "Build camera ended: outside the radius of the Sight-Engine.";
            return null;
        }

        private static void Start(Player player)
        {
            if (player.IsEncumbered())
            {
                player.Message(MessageHud.MessageType.Center, "Cannot enter build camera while encumbered.");
                return;
            }
            if (!HoldsBuildTool(player) || player.IsDead() || player.IsTeleporting() || player.IsAttached() || player.InCutscene() || GameCamera.InFreeFly())
            {
                player.Message(MessageHud.MessageType.Center, "Hold a build tool to use the build camera.");
                return;
            }
            SightEngine? nearest = null;
            bool unlitInRange = false;
            float nearestDistance = float.MaxValue;
            foreach (SightEngine engine in SightEngine.Instances)
            {
                if (!engine.Covers(player.transform.position) || !PrivateArea.CheckAccess(engine.transform.position, flash: false)) continue;
                if (!engine.Powered) { unlitInRange = true; continue; }
                float distance = Vector3.Distance(engine.transform.position, player.transform.position);
                if (distance < nearestDistance) { nearest = engine; nearestDistance = distance; }
            }
            if (nearest == null)
            {
                player.Message(MessageHud.MessageType.Center, unlitInRange
                    ? "The Sight-Engine needs Greydwarf eyes."
                    : "No Sight-Engine in reach.");
                return;
            }
            _engine = nearest;
            _position = GameCamera.instance.transform.position;
            _rotation = GameCamera.instance.transform.rotation;
            _bodyPosition = player.transform.position;
            _burnTimer = 0f;
            if (!WithinLimits(_position) || Physics.CheckSphere(_position, 0.2f, CollisionMask, QueryTriggerInteraction.Ignore))
            {
                _engine = null;
                player.Message(MessageHud.MessageType.Center, "Move the camera into clear space inside the radius of the Sight-Engine.");
                return;
            }
            player.m_autoRun = false;
            player.SetMoveDir(Vector3.zero);
            _active = true;
            player.Message(MessageHud.MessageType.Center, "Build camera active. Your body remains vulnerable.");
        }

        internal static void Stop(string? reason)
        {
            bool wasRunning = _active;
            _active = false;
            _engine = null;
            if (wasRunning) _lastEnd = reason ?? "none";
            if (wasRunning && reason != null && Player.m_localPlayer) Player.m_localPlayer.Message(MessageHud.MessageType.Center, reason);
        }

        private static string MoveTo(Vector3 point)
        {
            if (!_active) return "Build camera is not active.";
            if (!WithinLimits(point)) return "Refused: the point is outside the radius of the Sight-Engine.";
            if (Physics.CheckSphere(point, 0.18f, CollisionMask, QueryTriggerInteraction.Ignore)) return "Refused: the point is blocked.";
            _position = point;
            return "Build camera moved to " + point;
        }

        private static string LookAt(Vector3 point)
        {
            if (!_active) return "Build camera is not active.";
            if ((point - _position).sqrMagnitude < 0.01f) return "Refused: the point is at the camera.";
            _rotation = Quaternion.LookRotation(point - _position);
            return "Build camera looks at " + point;
        }

        private static bool WithinLimits(Vector3 point) => _engine && _engine!.Covers(point);

        private static void MoveCamera(GameCamera camera, float dt)
        {
            if (Physics.CheckSphere(_position, 0.18f, CollisionMask, QueryTriggerInteraction.Ignore)) { Stop("Build camera ended: camera space is blocked."); return; }
            if (!UiOpen)
            {
                Vector2 look = ZInput.GetMouseDelta() * 1.5f
                    + new Vector2(ZInput.GetJoyRightStickX(), -ZInput.GetJoyRightStickY()) * 110f * Mathf.Min(dt, 0.1f);
                Vector3 angles = _rotation.eulerAngles;
                float pitch = angles.x > 180f ? angles.x - 360f : angles.x;
                _rotation = Quaternion.Euler(Mathf.Clamp(pitch - look.y, -85f, 85f), angles.y + look.x, 0f);
                Vector2 stick = ZInput.GetJoyLeftStick();
                Vector3 input = new Vector3((ZInput.GetButton("Right") ? 1 : 0) - (ZInput.GetButton("Left") ? 1 : 0) + stick.x,
                    (Held("Jump", "JoyJump") ? 1 : 0) - (Held("Crouch", "JoyCrouch") ? 1 : 0),
                    (ZInput.GetButton("Forward") ? 1 : 0) - (ZInput.GetButton("Backward") ? 1 : 0) + stick.y);
                Vector3 delta = Vector3.ClampMagnitude(_rotation * new Vector3(input.x, 0f, input.z) + Vector3.up * input.y, 1f)
                    * (Held("Run", "JoyRun") ? 10f : 5f) * Mathf.Min(dt, 0.1f);
                if (delta.sqrMagnitude > 0f)
                {
                    if (Physics.SphereCast(_position, 0.2f, delta.normalized, out RaycastHit hit, delta.magnitude + 0.02f, CollisionMask, QueryTriggerInteraction.Ignore))
                        delta = delta.normalized * Mathf.Max(0f, hit.distance - 0.02f);
                    Vector3 candidate = _position + delta;
                    if (WithinLimits(candidate) && !Physics.CheckSphere(candidate, 0.18f, CollisionMask, QueryTriggerInteraction.Ignore)) _position = candidate;
                }
            }
            camera.transform.SetPositionAndRotation(_position, _rotation);
        }

        // Change only the distance checks used by building. Normal placement, cost, station,
        // protected-area, repair and removal checks still run on the real player.
        private static float BuildDistance(Vector3 eye, Vector3 target)
        {
            if (!_active) return Vector3.Distance(eye, target);
            Player player = Player.m_localPlayer;
            if (!player || !HoldsBuildTool(player)) return float.MaxValue;
            return WithinLimits(target) ? Vector3.Distance(_position, target) : float.MaxValue;
        }

        // RemovePiece passes the ray hit first; placement and hover pass the eye first.
        private static float RemoveDistance(Vector3 target, Vector3 eye) => BuildDistance(eye, target);

        [HarmonyPatch(typeof(GameCamera), "UpdateCamera")]
        private static class CameraUpdate
        {
            private static bool Prefix(GameCamera __instance, float dt)
            {
                if (!_active) return true;
                MoveCamera(__instance, dt);
                return !_active;
            }

            // Postfixes run even when the prefix skips the game method. Camera mods such as
            // FirstPersonMode set the camera transform in a postfix, so set it again last.
            [HarmonyPriority(Priority.Last)]
            private static void Postfix(GameCamera __instance)
            {
                if (_active) __instance.transform.SetPositionAndRotation(_position, _rotation);
            }
        }

        [HarmonyPatch(typeof(Player), nameof(Player.SetControls))]
        private static class BodyControls
        {
            private static void Prefix(Player __instance, ref Vector3 movedir, ref bool attack, ref bool attackHold,
                ref bool secondaryAttack, ref bool secondaryAttackHold, ref bool block, ref bool blockHold,
                ref bool jump, ref bool crouch, ref bool run, ref bool autoRun, ref bool dodge)
            {
                if (!_active || __instance != Player.m_localPlayer) return;
                movedir = Vector3.zero;
                attack = attackHold = secondaryAttack = secondaryAttackHold = block = blockHold = jump = crouch = run = autoRun = dodge = false;
                __instance.m_autoRun = false;
                __instance.SetMoveDir(Vector3.zero);
            }
        }

        [HarmonyPatch]
        private static class BuildReach
        {
            private static IEnumerable<MethodBase> TargetMethods()
            {
                yield return AccessTools.Method(typeof(Player), "PieceRayTest");
                yield return AccessTools.Method(typeof(Player), "RemovePiece");
                yield return AccessTools.Method(typeof(Player), "UpdateWearNTearHover");
            }
            private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
            {
                MethodInfo distance = AccessTools.Method(typeof(Vector3), nameof(Vector3.Distance));
                List<CodeInstruction> codes = new List<CodeInstruction>(instructions);
                // These game methods each contain exactly one distance call: eye-to-ray-hit
                // build reach. Reject changed IL rather than patching unrelated distance checks.
                int reachIndex = -1;
                for (int index = 0; index < codes.Count; index++)
                {
                    if (!codes[index].Calls(distance)) continue;
                    if (reachIndex >= 0)
                        throw new InvalidOperationException($"Build camera: ambiguous build reach in {__originalMethod.Name}.");
                    reachIndex = index;
                }
                if (reachIndex < 0)
                    throw new InvalidOperationException($"Build camera: missing build reach in {__originalMethod.Name}.");
                string helper = __originalMethod.Name == "RemovePiece" ? nameof(RemoveDistance) : nameof(BuildDistance);
                codes[reachIndex].operand = AccessTools.Method(typeof(BuildCamera), helper);
                return codes;
            }
        }

        // Only a real hit ends the camera. Food decay also lowers health at full health,
        // because the game clamps health down to the falling max health; that is not damage.
        [HarmonyPatch(typeof(Character), nameof(Character.ApplyDamage))]
        private static class EndOnDamage
        {
            private static void Prefix(Character __instance, out float __state) => __state = __instance.GetHealth();

            private static void Postfix(Character __instance, float __state)
            {
                if (_active && __instance == Player.m_localPlayer && __instance.GetHealth() < __state) Stop("Build camera ended: you took damage.");
            }
        }

        [HarmonyPatch(typeof(Player), "Interact")]
        private static class BlockInteraction { private static bool Prefix(Player __instance) => !_active || __instance != Player.m_localPlayer; }

        [HarmonyPatch(typeof(Player), "AutoPickup")]
        private static class BlockPickup { private static bool Prefix(Player __instance) => !_active || __instance != Player.m_localPlayer; }

        [HarmonyPatch(typeof(Humanoid), nameof(Humanoid.UseItem))]
        private static class EndBeforeItemUse
        {
            private static void Prefix(Humanoid __instance)
            {
                if (_active && __instance == Player.m_localPlayer) Stop("Build camera ended: using an item.");
            }
        }

        [HarmonyPatch(typeof(Humanoid), nameof(Humanoid.StartAttack))]
        private static class BlockCombat
        {
            private static bool Prefix(Humanoid __instance, ref bool __result)
            {
                if (!_active || __instance != Player.m_localPlayer) return true;
                __result = false;
                return false;
            }
        }
    }
}
