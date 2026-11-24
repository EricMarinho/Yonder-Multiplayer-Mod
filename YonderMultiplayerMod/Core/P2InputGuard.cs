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

        // Isolamento total P1-only da camera (fix vazamento P2->P1 quando ambos mexem).
        // Vanilla: PollInput_CameraRotateX = (PollWeight(CAMERA_ROTATEX) + mouse) * Flip * Speed,
        // onde PollWeight = clamp(KB[0,1] + padInControl[2] + RewiredPlayer0-agregado). Tanto o
        // InControl[2] (ActiveDevice) quanto o Rewired player0 agregam os dois pads, por isso o
        // filtro anterior (so zerar quando P2 sozinho) vazava no simultaneo. Aqui recomputamos
        // sem nunca rodar o vanilla: KB ([0],[1] preserva rebinds, pula [2]=pad) + stick P1
        // isolado via PadRouter + mesmo termo de mouse do vanilla. net35 safe.
        internal static float P1StickX()
        {
            try
            {
                float v = float.NaN;
                try { v = PadRouter.GetP1Axis(2); } catch { v = float.NaN; }
                if (float.IsNaN(v)) return 0f;
                return v;
            }
            catch { return 0f; }
        }

        internal static float P1StickY()
        {
            try
            {
                float v = float.NaN;
                try { v = PadRouter.GetP1Axis(3); } catch { v = float.NaN; }
                if (float.IsNaN(v)) return 0f;
                return v;
            }
            catch { return 0f; }
        }

        internal static float P1KeyboardCamX(InputController ic)
        {
            try
            {
                if (ReferenceEquals(ic, null)) return 0f;
                object paObj = null;
                try { paObj = ic.playerActions; } catch { paObj = null; }
                InControlPlayerActions pa = paObj as InControlPlayerActions;
                if (ReferenceEquals(pa, null)) return 0f;
                float sum = 0f;
                try
                {
                    // [0],[1] = teclado (J/L); pula [2] = RightStick (ActiveDevice agrega P2).
                    if (!ReferenceEquals(pa.CameraLeft, null))
                    {
                        if (pa.CameraLeft.Length > 0 && !ReferenceEquals(pa.CameraLeft[0], null)) { try { sum += pa.CameraLeft[0].PollWeight(); } catch { } }
                        if (pa.CameraLeft.Length > 1 && !ReferenceEquals(pa.CameraLeft[1], null)) { try { sum += pa.CameraLeft[1].PollWeight(); } catch { } }
                    }
                }
                catch { }
                try
                {
                    if (!ReferenceEquals(pa.CameraRight, null))
                    {
                        if (pa.CameraRight.Length > 0 && !ReferenceEquals(pa.CameraRight[0], null)) { try { sum += pa.CameraRight[0].PollWeight(); } catch { } }
                        if (pa.CameraRight.Length > 1 && !ReferenceEquals(pa.CameraRight[1], null)) { try { sum += pa.CameraRight[1].PollWeight(); } catch { } }
                    }
                }
                catch { }
                return sum;
            }
            catch { return 0f; }
        }

        internal static float P1KeyboardCamY(InputController ic)
        {
            try
            {
                if (ReferenceEquals(ic, null)) return 0f;
                object paObj = null;
                try { paObj = ic.playerActions; } catch { paObj = null; }
                InControlPlayerActions pa = paObj as InControlPlayerActions;
                if (ReferenceEquals(pa, null)) return 0f;
                float sum = 0f;
                try
                {
                    if (!ReferenceEquals(pa.CameraUp, null))
                    {
                        if (pa.CameraUp.Length > 0 && !ReferenceEquals(pa.CameraUp[0], null)) { try { sum += pa.CameraUp[0].PollWeight(); } catch { } }
                        if (pa.CameraUp.Length > 1 && !ReferenceEquals(pa.CameraUp[1], null)) { try { sum += pa.CameraUp[1].PollWeight(); } catch { } }
                    }
                }
                catch { }
                try
                {
                    if (!ReferenceEquals(pa.CameraDown, null))
                    {
                        if (pa.CameraDown.Length > 0 && !ReferenceEquals(pa.CameraDown[0], null)) { try { sum += pa.CameraDown[0].PollWeight(); } catch { } }
                        if (pa.CameraDown.Length > 1 && !ReferenceEquals(pa.CameraDown[1], null)) { try { sum += pa.CameraDown[1].PollWeight(); } catch { } }
                    }
                }
                catch { }
                return sum;
            }
            catch { return 0f; }
        }

        private static System.Reflection.FieldInfo _fMouseCamXMod = null;
        private static System.Reflection.FieldInfo _fMouseCamYMod = null;
        private static System.Reflection.FieldInfo _fMouseCamClamp = null;
        private static bool _mouseFieldsResolved = false;

        internal static float P1OnlyCameraRotateX(InputController ic)
        {
            try
            {
                if (ReferenceEquals(ic, null)) return 0f;
                float kb = 0f;
                try { kb = P1KeyboardCamX(ic); } catch { kb = 0f; }
                float stick = 0f;
                try { stick = P1StickX(); } catch { stick = 0f; }
                float weight = 0f;
                try { weight = Mathf.Clamp(kb + stick, -1f, 1f); } catch { weight = 0f; }
                float mouse = 0f;
                try
                {
                    Vector2 mw = ic.GetMouseWeight();
                    float mod = 0.125f;
                    float clampR = 4f;
                    try
                    {
                        if (!_mouseFieldsResolved)
                        {
                            try { _fMouseCamXMod = typeof(InputController).GetField("mouseCameraX_Mod", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance); } catch { _fMouseCamXMod = null; }
                            try { _fMouseCamClamp = typeof(InputController).GetField("mouseCamera_ClampRange", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance); } catch { _fMouseCamClamp = null; }
                            _mouseFieldsResolved = true;
                        }
                        if (!ReferenceEquals(_fMouseCamXMod, null)) { object o = _fMouseCamXMod.GetValue(ic); if (o is float) mod = (float)o; }
                        if (!ReferenceEquals(_fMouseCamClamp, null)) { object o = _fMouseCamClamp.GetValue(ic); if (o is float) clampR = (float)o; }
                    }
                    catch { }
                    try { mouse = Mathf.Clamp(mw.x * mod, -clampR, clampR); } catch { mouse = 0f; }
                }
                catch { mouse = 0f; }
                float flip = 1f;
                try { flip = ic.GetFlipXAxisWeight(); } catch { flip = 1f; }
                float speed = 1.5f;
                try { speed = ic.GetCameraSpeed(); } catch { speed = 1.5f; }
                return (weight + mouse) * flip * speed;
            }
            catch { return 0f; }
        }

        internal static float P1OnlyCameraRotateY(InputController ic)
        {
            try
            {
                if (ReferenceEquals(ic, null)) return 0f;
                float kb = 0f;
                try { kb = P1KeyboardCamY(ic); } catch { kb = 0f; }
                float stick = 0f;
                try { stick = P1StickY(); } catch { stick = 0f; }
                float weight = 0f;
                try { weight = Mathf.Clamp(kb + stick, -1f, 1f); } catch { weight = 0f; }
                float mouse = 0f;
                try
                {
                    Vector2 mw = ic.GetMouseWeight();
                    float mod = 0.25f;
                    float clampR = 4f;
                    try
                    {
                        if (!_mouseFieldsResolved)
                        {
                            try { _fMouseCamXMod = typeof(InputController).GetField("mouseCameraX_Mod", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance); } catch { _fMouseCamXMod = null; }
                            try { _fMouseCamClamp = typeof(InputController).GetField("mouseCamera_ClampRange", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance); } catch { _fMouseCamClamp = null; }
                            _mouseFieldsResolved = true;
                        }
                        try { if (ReferenceEquals(_fMouseCamYMod, null)) _fMouseCamYMod = typeof(InputController).GetField("mouseCameraY_Mod", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance); } catch { _fMouseCamYMod = null; }
                        if (!ReferenceEquals(_fMouseCamYMod, null)) { object o = _fMouseCamYMod.GetValue(ic); if (o is float) mod = (float)o; }
                        if (!ReferenceEquals(_fMouseCamClamp, null)) { object o = _fMouseCamClamp.GetValue(ic); if (o is float) clampR = (float)o; }
                    }
                    catch { }
                    try { mouse = Mathf.Clamp(mw.y * mod, -clampR, clampR); } catch { mouse = 0f; }
                }
                catch { mouse = 0f; }
                float flip = 1f;
                try { flip = ic.GetFlipYAxisWeight(); } catch { flip = 1f; }
                float speed = 1.5f;
                try { speed = ic.GetCameraSpeed(); } catch { speed = 1.5f; }
                return (weight + mouse) * flip * speed;
            }
            catch { return 0f; }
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
                if (!active) return true;
                // Isolamento total: nunca roda o vanilla agregado (Rewired player0 +
                // InControl ActiveDevice somam P1+P2). Recomputa P1-only sempre,
                // inclusive unbound (PadRouter usa fallback idx0) e single-pad
                // (P1Idx=-1 => stick 0, sobra KB/mouse). Igual MoveX/Y.
                float v = 0f;
                try { v = P2InputGuard.P1OnlyCameraRotateX(__instance); } catch { v = 0f; }
                __result = v;
                return false;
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
                if (!active) return true;
                float v = 0f;
                try { v = P2InputGuard.P1OnlyCameraRotateY(__instance); } catch { v = 0f; }
                __result = v;
                return false;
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
