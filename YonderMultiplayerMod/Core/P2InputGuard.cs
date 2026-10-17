using System;
using System.Collections.Generic;
using UnityEngine;
using HarmonyLib;

namespace YonderMultiplayerMod.Core
{
    public static class P2InputGuard
    {
        internal static HashSet<int> _p2Ids = new HashSet<int>();
        private static bool _patched = false;
        private static readonly object _lock = new object();
        internal static bool _coopDriveActive = false;

        // P1 camera anti-stick state (hysteresis per axis): once P2 stick alone
        // zeroes P1, stay blocked until P2 releases below 0.20. P1 intent
        // (>=0.15) always wins immediately so motion onset never sticks.
        internal static bool _camXBlocked = false;
        internal static bool _camYBlocked = false;

        // P1-priority leak filter for the vanilla aggregated Rewired player.
        // Returns true = block (P2 alone, output 0); false = run vanilla.
        // Asymmetric thresholds: P2 must be clearly deflected (>=0.35) while
        // P1 is centered (<0.15) to block; P2 drift (0.20-0.35) never gates
        // P1 fine control. Unknown P1 (NaN/unbound) never blocks.
        internal static bool ShouldBlockP2CamLeak(float p1, float p2, ref bool blocked)
        {
            try
            {
                if (float.IsNaN(p1)) { try { blocked = false; } catch { } return false; }
                if (float.IsNaN(p2)) { try { blocked = false; } catch { } return false; }
                float a1 = 0f;
                float a2 = 0f;
                try { a1 = Math.Abs(p1); } catch { a1 = 0f; }
                try { a2 = Math.Abs(p2); } catch { a2 = 0f; }
                // P1 intent always wins — clears latch instantly
                if (a1 >= 0.15f) { try { blocked = false; } catch { } return false; }
                if (blocked)
                {
                    if (a2 < 0.20f) { try { blocked = false; } catch { } return false; }
                    return true;
                }
                if (a2 >= 0.35f && a1 < 0.15f) { try { blocked = true; } catch { } return true; }
                return false;
            }
            catch { return false; }
        }

        public static void EnsurePatched()
        {
            try
            {
                lock (_lock)
                {
                    if (_patched) return;
                    try
                    {
                        Harmony harmony = new Harmony("com.seuusuario.yondermultiplayer.p2inputguard");
                        try
                        {
                            PatchCoordinator.EnsureAssemblyPatched(harmony);
                        }
                        catch (Exception ex)
                        {
                            try { Debug.Log(string.Format("[YonderMultiplayerMod] P2InputGuard patch skipped PatchAll: {0}: {1}", ex.GetType().Name, ex.Message)); } catch { }
                            try
                            {
                                PatchCoordinator.EnsureAssemblyPatched(harmony);
                            }
                            catch (Exception ex2)
                            {
                                try { Debug.Log(string.Format("[YonderMultiplayerMod] P2InputGuard patch skipped PatchAll assembly: {0}: {1}", ex2.GetType().Name, ex2.Message)); } catch { }
                            }
                        }
                        _patched = true;
                        try { Debug.Log("[YonderMultiplayerMod] P2InputGuard Harmony patches applied"); } catch { }
                    }
                    catch (Exception ex)
                    {
                        try { Debug.Log(string.Format("[YonderMultiplayerMod] P2InputGuard patch skipped EnsurePatched outer: {0}: {1}", ex.GetType().Name, ex.Message)); } catch { }
                    }
                }
            }
            catch { }
        }

        public static void RegisterP2(PlayerController p2)
        {
            try
            {
                if (ReferenceEquals(p2, null)) return;
                int id = 0;
                int hash = 0;
                try { id = p2.GetInstanceID(); } catch { id = 0; }
                try { hash = p2.GetHashCode(); } catch { hash = 0; }
                try
                {
                    lock (_lock)
                    {
                        if (id != 0) _p2Ids.Add(id);
                        if (hash != 0) _p2Ids.Add(hash);
                        try
                        {
                            GameObject go = null;
                            try { go = p2.gameObject; } catch { go = null; }
                            if (!ReferenceEquals(go, null))
                            {
                                int goId = 0;
                                try { goId = go.GetInstanceID(); } catch { goId = 0; }
                                if (goId != 0) _p2Ids.Add(goId);
                            }
                        }
                        catch { }
                    }
                }
                catch { }
            }
            catch { }
        }

        internal static void RegisterP2Internal(PlayerController c)
        {
            try { RegisterP2(c); } catch { }
        }

        public static void UnregisterP2(PlayerController p2)
        {
            try
            {
                if (ReferenceEquals(p2, null)) return;
                int id = 0;
                int hash = 0;
                int goId = 0;
                try { id = p2.GetInstanceID(); } catch { id = 0; }
                try { hash = p2.GetHashCode(); } catch { hash = 0; }
                try
                {
                    GameObject go = null;
                    try { go = p2.gameObject; } catch { go = null; }
                    if (!ReferenceEquals(go, null))
                    {
                        try { goId = go.GetInstanceID(); } catch { goId = 0; }
                    }
                }
                catch { }
                try
                {
                    lock (_lock)
                    {
                        if (id != 0) _p2Ids.Remove(id);
                        if (hash != 0) _p2Ids.Remove(hash);
                        if (goId != 0) _p2Ids.Remove(goId);
                    }
                }
                catch { }
                try { Debug.Log("[YonderMultiplayerMod] P2InputGuard unregistered"); } catch { }
            }
            catch { }
        }

        public static void UnregisterAll()
        {
            try
            {
                try
                {
                    lock (_lock) { _p2Ids.Clear(); }
                }
                catch { }
                try { _camXBlocked = false; _camYBlocked = false; } catch { }
                try { Debug.Log("[YonderMultiplayerMod] P2InputGuard unregistered"); } catch { }
            }
            catch { }
        }

        public static void BeginCoopDrive()
        {
            try { _coopDriveActive = true; } catch { }
        }

        public static void EndCoopDrive()
        {
            try { _coopDriveActive = false; } catch { }
        }

        internal static bool IsP2Instance(PlayerController pc)
        {
            try
            {
                if (ReferenceEquals(pc, null)) return false;
                try
                {
                    PlayerController p2 = null;
                    try { p2 = PlayerRegistry.P2; } catch { p2 = null; }
                    if (!ReferenceEquals(p2, null) && ReferenceEquals(pc, p2)) return true;
                }
                catch { }
                try
                {
                    if (!ReferenceEquals(_p2Ids, null))
                    {
                        int id = 0;
                        try { id = pc.GetInstanceID(); } catch { id = 0; }
                        if (id != 0)
                        {
                            bool contains = false;
                            try { contains = _p2Ids.Contains(id); } catch { contains = false; }
                            if (contains) return true;
                        }
                    }
                }
                catch { }
                try
                {
                    if (!ReferenceEquals(_p2Ids, null))
                    {
                        int h = 0;
                        try { h = pc.GetHashCode(); } catch { h = 0; }
                        if (h != 0)
                        {
                            bool contains2 = false;
                            try { contains2 = _p2Ids.Contains(h); } catch { contains2 = false; }
                            if (contains2) return true;
                        }
                    }
                }
                catch { }
            }
            catch { }
            return false;
        }
    }

    [HarmonyPatch(typeof(PlayerRegistry), "SetP2")]
    internal static class Patch_PlayerRegistry_SetP2
    {
        static void Postfix(PlayerController c)
        {
            try
            {
                if (ReferenceEquals(c, null)) return;
                try { P2InputGuard.RegisterP2(c); } catch { }
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(PlayerController), "Action_SetHorVertAxis")]
    internal static class Patch_PlayerController_Action_SetHorVertAxis
    {
        static bool Prefix(PlayerController __instance, float horIn, float vertIn)
        {
            try
            {
                try
                {
                    if (P2InputGuard._coopDriveActive) return true;
                }
                catch { }
                if (ReferenceEquals(__instance, null)) return true;
                bool isP2 = false;
                try { isP2 = P2InputGuard.IsP2Instance(__instance); } catch { isP2 = false; }
                if (isP2)
                {
                    try { Debug.Log(string.Format("[YonderMultiplayerMod] P2InputGuard drive-override id={0} hor={1:F2} vert={2:F2}", __instance.GetInstanceID(), horIn, vertIn)); } catch { try { Debug.Log("[YonderMultiplayerMod] P2InputGuard drive-override"); } catch { } }
                    return false;
                }
            }
            catch (Exception ex)
            {
                try { Debug.Log(string.Format("[YonderMultiplayerMod] P2InputGuard patch skipped Action_SetHorVertAxis: {0}: {1}", ex.GetType().Name, ex.Message)); } catch { }
            }
            return true;
        }
    }

    [HarmonyPatch(typeof(InputController), "PollInput_MoveX")]
    internal static class Patch_InputController_PollInput_MoveX
    {
        static bool Prefix(InputController __instance, ref float __result)
        {
            try
            {
                if (ReferenceEquals(__instance, null)) return true;
                bool isP2Active = false;
                try { isP2Active = PlayerRegistry.IsP2Active; } catch { isP2Active = false; }
                if (!isP2Active) return true;
                // P1-only: KB + pad bound to P1 via PadRouter. Blocks P2 stick leaking into P1 vanilla aggregate.
                float p1 = 0f;
                try { p1 = PadRouter.GetP1MoveX(); } catch { p1 = 0f; }
                __result = p1;
                return false;
            }
            catch (Exception ex)
            {
                try { Debug.Log(string.Format("[YonderMultiplayerMod] P2InputGuard patch skipped PollInput_MoveX: {0}: {1}", ex.GetType().Name, ex.Message)); } catch { }
            }
            return true;
        }
    }

    [HarmonyPatch(typeof(InputController), "PollInput_MoveY")]
    internal static class Patch_InputController_PollInput_MoveY
    {
        static bool Prefix(InputController __instance, ref float __result)
        {
            try
            {
                if (ReferenceEquals(__instance, null)) return true;
                bool isP2Active = false;
                try { isP2Active = PlayerRegistry.IsP2Active; } catch { isP2Active = false; }
                if (!isP2Active) return true;
                float p1 = 0f;
                try { p1 = PadRouter.GetP1MoveY(); } catch { p1 = 0f; }
                __result = p1;
                return false;
            }
            catch (Exception ex)
            {
                try { Debug.Log(string.Format("[YonderMultiplayerMod] P2InputGuard patch skipped PollInput_MoveY: {0}: {1}", ex.GetType().Name, ex.Message)); } catch { }
            }
            return true;
        }
    }

    [HarmonyPatch(typeof(InputController), "PollInput_Jump")]
    internal static class Patch_InputController_PollInput_Jump
    {
        static bool Prefix(InputController __instance, ref bool __result)
        {
            try
            {
                if (ReferenceEquals(__instance, null)) return true;
                bool isP2Active = false;
                try { isP2Active = PlayerRegistry.IsP2Active; } catch { isP2Active = false; }
                if (!isP2Active) return true;
                // PadRouter-aware: P1 jump = Space + pad bound to P1, never P2 pad. Uses stable id lookup for Steam shuffling.
                bool p1Jump = false;
                try
                {
                    if (PadRouter.IsBound)
                    {
                        p1Jump = PadRouter.IsP1JumpDown();
                    }
                    else
                    {
                        try { if (Input.GetKeyDown(KeyCode.Space)) p1Jump = true; } catch { }
                        try { if (PadRouter.IsP1ButtonDown(0)) p1Jump = true; } catch { }
                        if (!p1Jump) try { if (Input.GetKeyDown(KeyCode.Joystick1Button0)) p1Jump = true; } catch { }
                    }
                } catch { p1Jump = false; }
                __result = p1Jump;
                return false;
            }
            catch (Exception ex)
            {
                try { Debug.Log(string.Format("[YonderMultiplayerMod] P2InputGuard patch skipped PollInput_Jump: {0}: {1}", ex.GetType().Name, ex.Message)); } catch { }
            }
            return true;
        }
    }

    [HarmonyPatch(typeof(InputController), "PollInput_Interact")]
    internal static class Patch_InputController_PollInput_Interact
    {
        static bool Prefix(InputController __instance, ref bool __result)
        {
            try
            {
                if (ReferenceEquals(__instance, null)) return true;
                bool isP2Active = false;
                try { isP2Active = PlayerRegistry.IsP2Active; } catch { isP2Active = false; }
                if (!isP2Active) return true;
                bool p1West = false;
                bool p2West = false;
                try { if (Input.GetKeyDown(KeyCode.E)) p1West = true; } catch { }
                if (PadRouter.IsBound)
                {
                    try { if (PadRouter.IsP1ButtonDown(2)) p1West = true; } catch { }
                    try { if (PadRouter.IsP2ButtonDown(2)) p2West = true; } catch { }
                    try { if (Plugin.P2SourceStatic != null && Plugin.P2SourceStatic.InteractDown()) p2West = true; } catch { }
                }
                else
                {
                    try { if (Input.GetKeyDown(KeyCode.Joystick1Button2)) p1West = true; } catch { }
                    try { if (Input.GetKeyDown(KeyCode.Joystick2Button2)) p2West = true; } catch { }
                    try { if (Plugin.P2SourceStatic != null && Plugin.P2SourceStatic.InteractDown()) p2West = true; } catch { }
                    if (!p1West && !p2West)
                    {
                        try
                        {
                            Type t = Type.GetType("Rewired.ReInput, Rewired_Core");
                            if (!ReferenceEquals(t, null))
                            {
                                System.Reflection.PropertyInfo controllersProp = t.GetProperty("controllers");
                                if (!ReferenceEquals(controllersProp, null))
                                {
                                    object controllersObj = controllersProp.GetValue(null, null);
                                    if (!ReferenceEquals(controllersObj, null))
                                    {
                                        System.Reflection.PropertyInfo joysticksProp = controllersObj.GetType().GetProperty("Joysticks");
                                        object joysticks = null;
                                        if (!ReferenceEquals(joysticksProp, null)) try { joysticks = joysticksProp.GetValue(controllersObj, null); } catch { }
                                        if (!ReferenceEquals(joysticks, null))
                                        {
                                            System.Reflection.MethodInfo getItem = joysticks.GetType().GetMethod("get_Item", new Type[] { typeof(int) });
                                            if (!ReferenceEquals(getItem, null))
                                            {
                                                try
                                                {
                                                    object joy1 = getItem.Invoke(joysticks, new object[] { 0 });
                                                    if (!ReferenceEquals(joy1, null))
                                                    {
                                                        System.Reflection.MethodInfo getBtnDown1 = joy1.GetType().GetMethod("GetButtonDown", new Type[] { typeof(int) });
                                                        if (!ReferenceEquals(getBtnDown1, null))
                                                        {
                                                            try { object r = getBtnDown1.Invoke(joy1, new object[] { 2 }); if (r is bool && (bool)r) p1West = true; } catch { }
                                                        }
                                                    }
                                                } catch { }
                                                try
                                                {
                                                    object joy2 = getItem.Invoke(joysticks, new object[] { 1 });
                                                    if (!ReferenceEquals(joy2, null))
                                                    {
                                                        System.Reflection.MethodInfo getBtnDown2 = joy2.GetType().GetMethod("GetButtonDown", new Type[] { typeof(int) });
                                                        if (!ReferenceEquals(getBtnDown2, null))
                                                        {
                                                            try { object r = getBtnDown2.Invoke(joy2, new object[] { 2 }); if (r is bool && (bool)r) p2West = true; } catch { }
                                                        }
                                                    }
                                                } catch { }
                                            }
                                        }
                                    }
                                }
                            }
                        } catch { }
                    }
                }
                __result = p1West;
                return false;
            }
            catch (Exception ex)
            {
                try { Debug.Log(string.Format("[YonderMultiplayerMod] P2InputGuard patch skipped PollInput_Interact: {0}: {1}", ex.GetType().Name, ex.Message)); } catch { }
            }
            return true;
        }
    }

    // Helpers P1-only: bloqueia o leak do pad 2 no poll vanilla agregado
    // (Rewired player 0 agrega os dois joysticks, playerCount=1). Estrategia:
    // se P2 pressionou e P1 nao, retorna false; senao roda o vanilla (true),
    // preservando debounce/slider/comportamento original do P1. net35 safe.
    internal static class P1OnlyPoll
    {
        internal static bool RewiredBtnDown(int joyIdx, int btn)
        {
            try
            {
                Type t = Type.GetType("Rewired.ReInput, Rewired_Core");
                if (ReferenceEquals(t, null)) return false;
                System.Reflection.PropertyInfo cp = t.GetProperty("controllers");
                if (ReferenceEquals(cp, null)) return false;
                object co = cp.GetValue(null, null);
                if (ReferenceEquals(co, null)) return false;
                object sticks = null;
                try
                {
                    System.Reflection.PropertyInfo jp = co.GetType().GetProperty("Joysticks");
                    if (!ReferenceEquals(jp, null)) sticks = jp.GetValue(co, null);
                }
                catch { sticks = null; }
                if (ReferenceEquals(sticks, null)) return false;
                int count = 0;
                bool hasCount = false;
                try
                {
                    System.Reflection.PropertyInfo pCount = sticks.GetType().GetProperty("Count");
                    if (!ReferenceEquals(pCount, null))
                    {
                        object c = pCount.GetValue(sticks, null);
                        if (c is int) { count = (int)c; hasCount = true; }
                    }
                }
                catch { }
                if (hasCount && joyIdx >= count) return false;
                object joy = null;
                try
                {
                    System.Reflection.MethodInfo gi = sticks.GetType().GetMethod("get_Item", new Type[] { typeof(int) });
                    if (!ReferenceEquals(gi, null)) joy = gi.Invoke(sticks, new object[] { joyIdx });
                }
                catch { joy = null; }
                if (ReferenceEquals(joy, null)) return false;
                try
                {
                    System.Reflection.MethodInfo gbd = joy.GetType().GetMethod("GetButtonDown", new Type[] { typeof(int) });
                    if (!ReferenceEquals(gbd, null))
                    {
                        object r = gbd.Invoke(joy, new object[] { btn });
                        if (r is bool && (bool)r) return true;
                    }
                }
                catch { }
                return false;
            }
            catch { return false; }
        }

        internal static bool RewiredBtnHeld(int joyIdx, int btn)
        {
            try
            {
                Type t = Type.GetType("Rewired.ReInput, Rewired_Core");
                if (ReferenceEquals(t, null)) return false;
                System.Reflection.PropertyInfo cp = t.GetProperty("controllers");
                if (ReferenceEquals(cp, null)) return false;
                object co = cp.GetValue(null, null);
                if (ReferenceEquals(co, null)) return false;
                object sticks = null;
                try
                {
                    System.Reflection.PropertyInfo jp = co.GetType().GetProperty("Joysticks");
                    if (!ReferenceEquals(jp, null)) sticks = jp.GetValue(co, null);
                }
                catch { sticks = null; }
                if (ReferenceEquals(sticks, null)) return false;
                int count = 0;
                bool hasCount = false;
                try
                {
                    System.Reflection.PropertyInfo pCount = sticks.GetType().GetProperty("Count");
                    if (!ReferenceEquals(pCount, null))
                    {
                        object c = pCount.GetValue(sticks, null);
                        if (c is int) { count = (int)c; hasCount = true; }
                    }
                }
                catch { }
                if (hasCount && joyIdx >= count) return false;
                object joy = null;
                try
                {
                    System.Reflection.MethodInfo gi = sticks.GetType().GetMethod("get_Item", new Type[] { typeof(int) });
                    if (!ReferenceEquals(gi, null)) joy = gi.Invoke(sticks, new object[] { joyIdx });
                }
                catch { joy = null; }
                if (ReferenceEquals(joy, null)) return false;
                try
                {
                    System.Reflection.MethodInfo gb = joy.GetType().GetMethod("GetButton", new Type[] { typeof(int) });
                    if (!ReferenceEquals(gb, null))
                    {
                        object r = gb.Invoke(joy, new object[] { btn });
                        if (r is bool && (bool)r) return true;
                    }
                }
                catch { }
                return false;
            }
            catch { return false; }
        }

        internal static bool P1InteractDown()
        {
            try { if (Input.GetKeyDown(KeyCode.E)) return true; } catch { }
            try { if (PadRouter.IsBound) { if (PadRouter.IsP1ButtonDown(2)) return true; } else { if (Input.GetKeyDown(KeyCode.Joystick1Button2)) return true; if (RewiredBtnDown(0, 2)) return true; } } catch { }
            return false;
        }

        internal static bool P2InteractDown()
        {
            try { if (PadRouter.IsBound) { if (PadRouter.IsP2ButtonDown(2)) return true; } else { if (Input.GetKeyDown(KeyCode.Joystick2Button2)) return true; if (RewiredBtnDown(1, 2)) return true; } } catch { }
            try { if (Plugin.P2SourceStatic != null && Plugin.P2SourceStatic.InteractDown()) return true; } catch { }
            return false;
        }

        internal static bool P1InteractHeld()
        {
            try { if (Input.GetKey(KeyCode.E)) return true; } catch { }
            try { if (PadRouter.IsBound) { if (PadRouter.IsP1ButtonHeld(2)) return true; } else { if (Input.GetKey(KeyCode.Joystick1Button2)) return true; if (RewiredBtnHeld(0, 2)) return true; } } catch { }
            return false;
        }

        internal static bool P2InteractHeld()
        {
            try { if (PadRouter.IsBound) { if (PadRouter.IsP2ButtonHeld(2)) return true; } else { if (Input.GetKey(KeyCode.Joystick2Button2)) return true; if (RewiredBtnHeld(1, 2)) return true; } } catch { }
            return false;
        }

        internal static bool P1AltDown()
        {
            try { if (Input.GetKeyDown(KeyCode.Q)) return true; } catch { }
            try { if (Input.GetKeyDown(KeyCode.G)) return true; } catch { }
            try { if (PadRouter.IsBound) { if (PadRouter.IsP1ButtonDown(3)) return true; } else { if (Input.GetKeyDown(KeyCode.Joystick1Button3)) return true; if (RewiredBtnDown(0, 3)) return true; } } catch { }
            return false;
        }

        internal static bool P2AltDown()
        {
            try { if (PadRouter.IsBound) { if (PadRouter.IsP2ButtonDown(3)) return true; } else { if (Input.GetKeyDown(KeyCode.Joystick2Button3)) return true; if (RewiredBtnDown(1, 3)) return true; } } catch { }
            try { if (Plugin.P2SourceStatic != null && Plugin.P2SourceStatic.AltInteractDown()) return true; } catch { }
            return false;
        }

        internal static bool P1ToolLeftDown()
        {
            try { if (Input.GetKeyDown(KeyCode.Q)) return true; } catch { }
            try { if (PadRouter.IsBound) { if (PadRouter.IsP1ButtonDown(4)) return true; } else { if (Input.GetKeyDown(KeyCode.Joystick1Button4)) return true; if (RewiredBtnDown(0, 4)) return true; } } catch { }
            return false;
        }

        internal static bool P2ToolLeftDown()
        {
            try { if (PadRouter.IsBound) { if (PadRouter.IsP2ButtonDown(4)) return true; } else { if (Input.GetKeyDown(KeyCode.Joystick2Button4)) return true; if (RewiredBtnDown(1, 4)) return true; } } catch { }
            try { if (Plugin.P2SourceStatic != null && Plugin.P2SourceStatic.ToolPrevDown()) return true; } catch { }
            return false;
        }

        internal static bool P1ToolRightDown()
        {
            try { if (Input.GetKeyDown(KeyCode.E)) return true; } catch { }
            try { if (PadRouter.IsBound) { if (PadRouter.IsP1ButtonDown(5)) return true; } else { if (Input.GetKeyDown(KeyCode.Joystick1Button5)) return true; if (RewiredBtnDown(0, 5)) return true; } } catch { }
            return false;
        }

        internal static bool P2ToolRightDown()
        {
            try { if (PadRouter.IsBound) { if (PadRouter.IsP2ButtonDown(5)) return true; } else { if (Input.GetKeyDown(KeyCode.Joystick2Button5)) return true; if (RewiredBtnDown(1, 5)) return true; } } catch { }
            try { if (Plugin.P2SourceStatic != null && Plugin.P2SourceStatic.ToolNextDown()) return true; } catch { }
            return false;
        }

        // true = bloquear (so P2 pressionou); false = rodar vanilla
        internal static bool ShouldBlock(bool p1, bool p2)
        {
            try { if (p2 && !p1) return true; } catch { }
            return false;
        }
    }

    [HarmonyPatch(typeof(InputController), "PollInput_InteractAlternative")]
    internal static class Patch_InputController_PollInput_InteractAlternative_P1Only
    {
        static bool Prefix(InputController __instance, ref bool __result)
        {
            try
            {
                if (ReferenceEquals(__instance, null)) return true;
                bool active = false;
                try { active = PlayerRegistry.IsP2Active; } catch { active = false; }
                if (!active) return true;
                bool p1 = false;
                bool p2 = false;
                try { p1 = P1OnlyPoll.P1AltDown(); } catch { p1 = false; }
                try { p2 = P1OnlyPoll.P2AltDown(); } catch { p2 = false; }
                if (P1OnlyPoll.ShouldBlock(p1, p2)) { __result = false; return false; }
                return true;
            }
            catch { return true; }
        }
    }

    [HarmonyPatch(typeof(InputController), "PollInput_InteractHeld")]
    internal static class Patch_InputController_PollInput_InteractHeld_P1Only
    {
        static bool Prefix(InputController __instance, ref bool __result)
        {
            try
            {
                if (ReferenceEquals(__instance, null)) return true;
                bool active = false;
                try { active = PlayerRegistry.IsP2Active; } catch { active = false; }
                if (!active) return true;
                bool p1 = false;
                bool p2 = false;
                try { p1 = P1OnlyPoll.P1InteractHeld(); } catch { p1 = false; }
                try { p2 = P1OnlyPoll.P2InteractHeld(); } catch { p2 = false; }
                if (P1OnlyPoll.ShouldBlock(p1, p2)) { __result = false; return false; }
                return true;
            }
            catch { return true; }
        }
    }

    [HarmonyPatch(typeof(InputController), "PollInput_InteractRaw")]
    internal static class Patch_InputController_PollInput_InteractRaw_P1Only
    {
        static bool Prefix(InputController __instance, ref bool __result)
        {
            try
            {
                if (ReferenceEquals(__instance, null)) return true;
                bool active = false;
                try { active = PlayerRegistry.IsP2Active; } catch { active = false; }
                if (!active) return true;
                bool p1 = false;
                bool p2 = false;
                try { p1 = P1OnlyPoll.P1InteractDown(); } catch { p1 = false; }
                try { p2 = P1OnlyPoll.P2InteractDown(); } catch { p2 = false; }
                if (P1OnlyPoll.ShouldBlock(p1, p2)) { __result = false; return false; }
                return true;
            }
            catch { return true; }
        }
    }

    [HarmonyPatch(typeof(InputController), "PollInput_ToolSelectLeft")]
    internal static class Patch_InputController_PollInput_ToolSelectLeft_P1Only
    {
        static bool Prefix(InputController __instance, ref bool __result)
        {
            try
            {
                if (ReferenceEquals(__instance, null)) return true;
                bool active = false;
                try { active = PlayerRegistry.IsP2Active; } catch { active = false; }
                if (!active) return true;
                bool p1 = false;
                bool p2 = false;
                try { p1 = P1OnlyPoll.P1ToolLeftDown(); } catch { p1 = false; }
                try { p2 = P1OnlyPoll.P2ToolLeftDown(); } catch { p2 = false; }
                if (P1OnlyPoll.ShouldBlock(p1, p2)) { __result = false; return false; }
                return true;
            }
            catch { return true; }
        }
    }

    [HarmonyPatch(typeof(InputController), "PollInput_ToolSelectRight")]
    internal static class Patch_InputController_PollInput_ToolSelectRight_P1Only
    {
        static bool Prefix(InputController __instance, ref bool __result)
        {
            try
            {
                if (ReferenceEquals(__instance, null)) return true;
                bool active = false;
                try { active = PlayerRegistry.IsP2Active; } catch { active = false; }
                if (!active) return true;
                bool p1 = false;
                bool p2 = false;
                try { p1 = P1OnlyPoll.P1ToolRightDown(); } catch { p1 = false; }
                try { p2 = P1OnlyPoll.P2ToolRightDown(); } catch { p2 = false; }
                if (P1OnlyPoll.ShouldBlock(p1, p2)) { __result = false; return false; }
                return true;
            }
            catch { return true; }
        }
    }

    [HarmonyPatch(typeof(InputController), "PollInput_Compass")]
    internal static class Patch_InputController_PollInput_Compass_P1Only
    {
        static bool Prefix(InputController __instance, ref bool __result)
        {
            try
            {
                if (ReferenceEquals(__instance, null)) return true;
                bool active = false;
                try { active = PlayerRegistry.IsP2Active; } catch { active = false; }
                if (!active) return true;
                // P2 DPad-Up handled via P2CompassPatch, block vanilla P1 path when only P2 pad pressed
                bool p2 = false;
                try
                {
                    if (PadRouter.IsBound) p2 = PadRouter.IsP2ButtonDown(11);
                    else p2 = P1OnlyPoll.RewiredBtnDown(1, 11) || Input.GetKeyDown(KeyCode.Joystick2Button11);
                    // also hat Y up triggers compass via pad2, but vanilla PollInput_Compass is button-based; block if P2 held
                    if (!p2)
                    {
                        float hat = float.NaN;
                        try { hat = PadRouter.GetP2Axis(1); } catch { hat = float.NaN; }
                        // hat already covered elsewhere, keep simple
                    }
                } catch { p2 = false; }
                if (p2)
                {
                    bool p1 = false;
                    try { p1 = PadRouter.IsBound ? PadRouter.IsP1ButtonDown(11) : (Input.GetKeyDown(KeyCode.Joystick1Button11) || P1OnlyPoll.RewiredBtnDown(0, 11)); } catch { p1 = false; }
                    if (P1OnlyPoll.ShouldBlock(p1, p2)) { __result = false; return false; }
                }
                return true;
            } catch { return true; }
        }
    }

    [HarmonyPatch(typeof(InputController), "PollInput_Map")]
    internal static class Patch_InputController_PollInput_Map_P1Only
    {
        static bool Prefix(InputController __instance, ref bool __result)
        {
            try
            {
                if (ReferenceEquals(__instance, null)) return true;
                bool active = false;
                try { active = PlayerRegistry.IsP2Active; } catch { active = false; }
                if (!active) return true;
                bool p1 = false; bool p2 = false;
                try { if (PadRouter.IsBound) p2 = PadRouter.IsP2ButtonDown(13); else p2 = P1OnlyPoll.RewiredBtnDown(1, 13) || Input.GetKey(KeyCode.Joystick2Button13); } catch { p2 = false; }
                if (p2)
                {
                    try { if (PadRouter.IsBound) p1 = PadRouter.IsP1ButtonDown(13); else p1 = Input.GetKey(KeyCode.Joystick1Button13) || P1OnlyPoll.RewiredBtnDown(0, 13); } catch { p1 = false; }
                    if (P1OnlyPoll.ShouldBlock(p1, p2)) { __result = false; return false; }
                }
                return true;
            } catch { return true; }
        }
    }

    [HarmonyPatch(typeof(InputController), "PollInput_PlayerMenu")]
    internal static class Patch_InputController_PollInput_PlayerMenu_Guard
    {
        static bool Prefix(InputController __instance, ref bool __result)
        {
            try
            {
                if (ReferenceEquals(__instance, null)) return true;
                bool active = false;
                try { active = PlayerRegistry.IsP2Active; } catch { active = false; }
                if (!active) return true;
                // Let P2InventoryPatch's own guard handle this when PadRouter not bound; when bound, use PadRouter for precise pad identity
                if (PadRouter.IsBound)
                {
                    bool p1 = false; bool p2 = false;
                    try { p2 = PadRouter.IsP2ButtonDown(3); } catch { p2 = false; }
                    if (p2)
                    {
                        try { p1 = PadRouter.IsP1ButtonDown(3); } catch { p1 = false; }
                        if (P1OnlyPoll.ShouldBlock(p1, p2)) { __result = false; return false; }
                    }
                    return true;
                }
                return true;
            } catch { return true; }
        }
    }

    [HarmonyPatch(typeof(InputController), "PollInput_MainMenu")]
    internal static class Patch_InputController_PollInput_MainMenu_P1Only
    {
        static bool Prefix(InputController __instance, ref bool __result)
        {
            try
            {
                if (ReferenceEquals(__instance, null)) return true;
                bool active = false;
                try { active = PlayerRegistry.IsP2Active; } catch { active = false; }
                if (!active) return true;
                // Share nunca abre menu: qualquer Share sem Start -> bloqueia
                bool anyShare = false;
                bool anyStart = false;
                try
                {
                    if (PadRouter.IsBound)
                    {
                        anyShare = PadRouter.IsP1ButtonDown(6) || PadRouter.IsP2ButtonDown(6);
                        anyStart = PadRouter.IsP1ButtonDown(7) || PadRouter.IsP1ButtonDown(9) || PadRouter.IsP2ButtonDown(7) || PadRouter.IsP2ButtonDown(9) || Input.GetKeyDown(KeyCode.Escape);
                    }
                    else
                    {
                        anyShare = Input.GetKeyDown(KeyCode.Joystick1Button6) || Input.GetKeyDown(KeyCode.Joystick2Button6) || P1OnlyPoll.RewiredBtnDown(0, 6) || P1OnlyPoll.RewiredBtnDown(1, 6) || P1OnlyPoll.RewiredBtnDown(0, 8) || P1OnlyPoll.RewiredBtnDown(1, 8);
                        anyStart = Input.GetKeyDown(KeyCode.Joystick1Button7) || Input.GetKeyDown(KeyCode.Joystick1Button9) || Input.GetKeyDown(KeyCode.Joystick2Button7) || Input.GetKeyDown(KeyCode.Joystick2Button9) || Input.GetKeyDown(KeyCode.Escape) || P1OnlyPoll.RewiredBtnDown(0, 7) || P1OnlyPoll.RewiredBtnDown(0, 9) || P1OnlyPoll.RewiredBtnDown(1, 7) || P1OnlyPoll.RewiredBtnDown(1, 9);
                    }
                } catch { }
                if (anyShare && !anyStart) { __result = false; return false; }
                // swap context: ambos Shares held + Start edge -> só swap, sem menu
                bool bothHeld = false;
                bool startEdge = false;
                try
                {
                    if (PadRouter.IsBound) { bothHeld = PadRouter.IsP1ButtonHeld(6) && PadRouter.IsP2ButtonHeld(6); startEdge = PadRouter.IsP1ButtonDown(7) || PadRouter.IsP2ButtonDown(7); }
                    else { bothHeld = Input.GetKey(KeyCode.Joystick1Button6) && Input.GetKey(KeyCode.Joystick2Button6); startEdge = Input.GetKeyDown(KeyCode.Joystick1Button7) || Input.GetKeyDown(KeyCode.Joystick2Button7); }
                } catch { }
                if (bothHeld && startEdge) { __result = false; return false; }

                bool p1 = false; bool p2 = false;
                try { if (PadRouter.IsBound) p2 = PadRouter.IsP2ButtonDown(6) || PadRouter.IsP2ButtonDown(7) || PadRouter.IsP2ButtonDown(9); else p2 = Input.GetKeyDown(KeyCode.Joystick1Button6) || Input.GetKeyDown(KeyCode.Joystick2Button6) || Input.GetKeyDown(KeyCode.Joystick2Button7) || Input.GetKeyDown(KeyCode.Joystick2Button9) || P1OnlyPoll.RewiredBtnDown(1, 6) || P1OnlyPoll.RewiredBtnDown(1, 7) || P1OnlyPoll.RewiredBtnDown(1, 9); } catch { p2 = false; }
                if (p2)
                {
                    try { if (PadRouter.IsBound) p1 = PadRouter.IsP1ButtonDown(6) || PadRouter.IsP1ButtonDown(7) || PadRouter.IsP1ButtonDown(9); else p1 = Input.GetKeyDown(KeyCode.Joystick1Button7) || Input.GetKeyDown(KeyCode.Joystick1Button9) || P1OnlyPoll.RewiredBtnDown(0, 7) || P1OnlyPoll.RewiredBtnDown(0, 9); } catch { p1 = false; }
                    if (P1OnlyPoll.ShouldBlock(p1, p2)) { __result = false; return false; }
                }
                return true;
            } catch { return true; }
        }
    }

    [HarmonyPatch(typeof(InputController), "PollInput_CameraRotateX")]
    internal static class Patch_InputController_PollInput_CameraRotateX_P1Only
    {
        static bool Prefix(InputController __instance, ref float __result)
        {
            try
            {
                if (ReferenceEquals(__instance, null)) return true;
                bool active = false;
                try { active = PlayerRegistry.IsP2Active; } catch { active = false; }
                if (!active) { try { P2InputGuard._camXBlocked = false; } catch { } return true; }
                // Unbound: mapping unknown — never gate P1 (previous hardcoded
                // idx fallback could zero P1 on P2 drift).
                bool bound = false;
                try { bound = PadRouter.IsBound; } catch { bound = false; }
                if (!bound) { try { P2InputGuard._camXBlocked = false; } catch { } return true; }
                // block P2 right stick from rotating P1 camera: if PadRouter bound, recompute P1-only stick X
                float p1x = float.NaN;
                float p2x = float.NaN;
                try { p1x = PadRouter.GetP1Axis(2); } catch { p1x = float.NaN; }
                try { p2x = PadRouter.GetP2Axis(2); } catch { p2x = float.NaN; }
                bool block = false;
                try { block = P2InputGuard.ShouldBlockP2CamLeak(p1x, p2x, ref P2InputGuard._camXBlocked); } catch { block = false; }
                if (block)
                {
                    __result = 0f;
                    return false;
                }
                return true;
            } catch { return true; }
        }
    }

    [HarmonyPatch(typeof(InputController), "PollInput_CameraRotateY")]
    internal static class Patch_InputController_PollInput_CameraRotateY_P1Only
    {
        static bool Prefix(InputController __instance, ref float __result)
        {
            try
            {
                if (ReferenceEquals(__instance, null)) return true;
                bool active = false;
                try { active = PlayerRegistry.IsP2Active; } catch { active = false; }
                if (!active) { try { P2InputGuard._camYBlocked = false; } catch { } return true; }
                bool bound = false;
                try { bound = PadRouter.IsBound; } catch { bound = false; }
                if (!bound) { try { P2InputGuard._camYBlocked = false; } catch { } return true; }
                float p1y = float.NaN; float p2y = float.NaN;
                try { p1y = PadRouter.GetP1Axis(3); } catch { p1y = float.NaN; }
                try { p2y = PadRouter.GetP2Axis(3); } catch { p2y = float.NaN; }
                bool block = false;
                try { block = P2InputGuard.ShouldBlockP2CamLeak(p1y, p2y, ref P2InputGuard._camYBlocked); } catch { block = false; }
                if (block)
                {
                    __result = 0f;
                    return false;
                }
                return true;
            } catch { return true; }
        }
    }

    [HarmonyPatch(typeof(PlayerController), "EvaluatePlayerInput")]
    internal static class Patch_PlayerController_EvaluatePlayerInput
    {
        static bool Prefix(PlayerController __instance, Transform root, ref Transform camera, ref float speed, ref float horAngle, ref Vector3 targetDir)
        {
            try
            {
                if (ReferenceEquals(__instance, null)) return true;
                bool isP2 = false;
                try { isP2 = P2InputGuard.IsP2Instance(__instance); } catch { isP2 = false; }
                if (!isP2) return true;
                try
                {
                    Transform p2cam = SplitScreen.GetP2CameraTransform();
                    if (!ReferenceEquals(p2cam, null)) camera = p2cam;
                }
                catch { }
            }
            catch (Exception ex)
            {
                try { Debug.Log(string.Format("[YonderMultiplayerMod] P2InputGuard patch skipped EvaluatePlayerInput: {0}: {1}", ex.GetType().Name, ex.Message)); } catch { }
            }
            return true;
        }
    }

}
