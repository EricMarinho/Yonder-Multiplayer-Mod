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
                return true;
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
                return true;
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
                bool p1Jump = false;
                bool p2Jump = false;
                try { if (Input.GetKeyDown(KeyCode.Joystick1Button0)) p1Jump = true; } catch { }
                try { if (Input.GetKeyDown(KeyCode.Space)) p1Jump = true; } catch { }
                try { if (Input.GetKeyDown(KeyCode.Joystick2Button0)) p2Jump = true; } catch { }
                try { if (Plugin.P2SourceStatic != null && Plugin.P2SourceStatic.JumpDown()) p2Jump = true; } catch { }
                if (!p1Jump && !p2Jump)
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
                                                        try { object r = getBtnDown1.Invoke(joy1, new object[] { 0 }); if (r is bool && (bool)r) p1Jump = true; } catch { }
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
                                                        try { object r = getBtnDown2.Invoke(joy2, new object[] { 0 }); if (r is bool && (bool)r) p2Jump = true; } catch { }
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
                try { if (Input.GetKeyDown(KeyCode.Joystick1Button2)) p1West = true; } catch { }
                try { if (Input.GetKeyDown(KeyCode.E)) p1West = true; } catch { }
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
