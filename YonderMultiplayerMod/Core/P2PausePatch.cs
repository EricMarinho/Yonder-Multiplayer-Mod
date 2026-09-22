using System;
using UnityEngine;
using HarmonyLib;

namespace YonderMultiplayerMod.Core
{
    public static class P2PausePatch
    {
        private static bool _patched = false;
        private static readonly object _lock = new object();
        private static IInputSource _injectedP2Source = null;

        public static void SetP2Source(IInputSource src)
        {
            try { _injectedP2Source = src; } catch { }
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
                        Harmony harmony = new Harmony("com.seuusuario.yondermultiplayer.p2pause");
                        try
                        {
                            PatchCoordinator.EnsureAssemblyPatched(harmony);
                        }
                        catch (Exception ex)
                        {
                            try { Debug.Log(string.Format("[YonderMultiplayerMod] P2PausePatch patch skipped PatchAll: {0}: {1}", ex.GetType().Name, ex.Message)); } catch { }
                            try { PatchCoordinator.EnsureAssemblyPatched(harmony); } catch (Exception ex2)
                            {
                                try { Debug.Log(string.Format("[YonderMultiplayerMod] P2PausePatch patch skipped PatchAll assembly: {0}: {1}", ex2.GetType().Name, ex2.Message)); } catch { }
                            }
                        }
                        _patched = true;
                        try { Debug.Log("[YonderMultiplayerMod] P2PausePatch Harmony patches applied"); } catch { }
                    }
                    catch (Exception ex)
                    {
                        try { Debug.Log(string.Format("[YonderMultiplayerMod] P2PausePatch patch skipped EnsurePatched outer: {0}: {1}", ex.GetType().Name, ex.Message)); } catch { }
                    }
                }
            }
            catch { }
        }

        internal static bool IsP2PauseDown()
        {
            try
            {
                try
                {
                    IInputSource src = _injectedP2Source;
                    if (ReferenceEquals(src, null))
                    {
                        try
                        {
                            Type pluginType = Type.GetType("Plugin, YonderMultiplayerMod");
                            if (!ReferenceEquals(pluginType, null))
                            {
                                var prop = pluginType.GetProperty("P2SourceStatic");
                                if (!ReferenceEquals(prop, null))
                                {
                                    object val = prop.GetValue(null, null);
                                    if (val is IInputSource) src = (IInputSource)val;
                                }
                                else
                                {
                                    var field = pluginType.GetField("P2SourceStatic", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                                    if (!ReferenceEquals(field, null))
                                    {
                                        object val = field.GetValue(null);
                                        if (val is IInputSource) src = (IInputSource)val;
                                    }
                                }
                            }
                        }
                        catch { }
                    }
                    if (!ReferenceEquals(src, null))
                    {
                        try { if (src.PauseDown()) return true; } catch { }
                    }
                }
                catch { }

                try { if (TryGetRewiredJoystick2ButtonDown(7)) return true; } catch { }
                try { if (TryGetRewiredJoystick2ButtonDown(9)) return true; } catch { }
                try { if (Input.GetKeyDown(KeyCode.Joystick2Button7)) return true; } catch { }
                try { if (Input.GetKeyDown(KeyCode.Joystick2Button9)) return true; } catch { }
            }
            catch { }
            return false;
        }

        internal static bool IsP2MenuBackDown()
        {
            try
            {
                try
                {
                    IInputSource src = _injectedP2Source;
                    if (ReferenceEquals(src, null))
                    {
                        try
                        {
                            Type pluginType = Type.GetType("Plugin, YonderMultiplayerMod");
                            if (!ReferenceEquals(pluginType, null))
                            {
                                var prop = pluginType.GetProperty("P2SourceStatic");
                                if (!ReferenceEquals(prop, null))
                                {
                                    object val = prop.GetValue(null, null);
                                    if (val is IInputSource) src = (IInputSource)val;
                                }
                                else
                                {
                                    var field = pluginType.GetField("P2SourceStatic", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                                    if (!ReferenceEquals(field, null))
                                    {
                                        object val = field.GetValue(null);
                                        if (val is IInputSource) src = (IInputSource)val;
                                    }
                                }
                            }
                        }
                        catch { }
                    }
                    if (!ReferenceEquals(src, null))
                    {
                        try { if (src.MenuBackDown()) return true; } catch { }
                    }
                }
                catch { }

                try { if (TryGetRewiredJoystick2ButtonDown(1)) return true; } catch { }
                try { if (Input.GetKeyDown(KeyCode.Joystick2Button1)) return true; } catch { }
                try { if (Input.GetKeyDown(KeyCode.Escape)) return true; } catch { }
            }
            catch { }
            return false;
        }

        internal static bool IsInPauseMenu()
        {
            try
            {
                Type gcType = Type.GetType("GameController, Assembly-CSharp");
                if (ReferenceEquals(gcType, null)) return false;
                System.Reflection.PropertyInfo instProp = gcType.GetProperty("instance", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                System.Reflection.FieldInfo instField = null;
                if (ReferenceEquals(instProp, null)) instField = gcType.GetField("instance", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                object gcInst = null;
                try
                {
                    if (!ReferenceEquals(instProp, null)) gcInst = instProp.GetValue(null, null);
                    else if (!ReferenceEquals(instField, null)) gcInst = instField.GetValue(null);
                }
                catch { gcInst = null; }
                if (ReferenceEquals(gcInst, null)) return false;
                System.Reflection.MethodInfo m = gcType.GetMethod("IsGamePhase_PauseMenu", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
                if (ReferenceEquals(m, null)) return false;
                object r = m.Invoke(gcInst, null);
                if (r is bool) return (bool)r;
                return false;
            }
            catch { return false; }
        }

        internal static float GetP2MenuMoveX()
        {
            try
            {
                try
                {
                    IInputSource src = _injectedP2Source;
                    if (ReferenceEquals(src, null))
                    {
                        try
                        {
                            Type pluginType = Type.GetType("Plugin, YonderMultiplayerMod");
                            if (!ReferenceEquals(pluginType, null))
                            {
                                var prop = pluginType.GetProperty("P2SourceStatic");
                                if (!ReferenceEquals(prop, null))
                                {
                                    object val = prop.GetValue(null, null);
                                    if (val is IInputSource) src = (IInputSource)val;
                                }
                            }
                        }
                        catch { }
                    }
                    if (!ReferenceEquals(src, null))
                    {
                        float v = 0f;
                        try { v = src.MoveX(); } catch { v = 0f; }
                        if (Math.Abs(v) > 0.001f) return v;
                    }
                }
                catch { }

                float joy = float.NaN;
                try { joy = TryGetRewiredJoystick2Axis(0); } catch { joy = float.NaN; }
                if (!float.IsNaN(joy) && Math.Abs(joy) > 0.001f)
                {
                    float c = ApplyDeadzoneClamp(joy);
                    if (Math.Abs(c) > 0.001f) return c;
                    return 0f;
                }
                float a = 0f;
                try { a = Input.GetAxis("Joystick 2 Axis X"); } catch { a = 0f; }
                if (Math.Abs(a) > 0.001f)
                {
                    float c = ApplyDeadzoneClamp(a);
                    if (Math.Abs(c) > 0.001f) return c;
                }
                try { a = Input.GetAxis("Horizontal2"); } catch { a = 0f; }
                if (Math.Abs(a) > 0.001f)
                {
                    float c = ApplyDeadzoneClamp(a);
                    if (Math.Abs(c) > 0.001f) return c;
                }
            }
            catch { }
            return 0f;
        }

        internal static float GetP2MenuMoveY()
        {
            try
            {
                try
                {
                    IInputSource src = _injectedP2Source;
                    if (ReferenceEquals(src, null))
                    {
                        try
                        {
                            Type pluginType = Type.GetType("Plugin, YonderMultiplayerMod");
                            if (!ReferenceEquals(pluginType, null))
                            {
                                var prop = pluginType.GetProperty("P2SourceStatic");
                                if (!ReferenceEquals(prop, null))
                                {
                                    object val = prop.GetValue(null, null);
                                    if (val is IInputSource) src = (IInputSource)val;
                                }
                            }
                        }
                        catch { }
                    }
                    if (!ReferenceEquals(src, null))
                    {
                        float v = 0f;
                        try { v = src.MoveY(); } catch { v = 0f; }
                        if (Math.Abs(v) > 0.001f) return v;
                    }
                }
                catch { }

                float joy = float.NaN;
                try { joy = TryGetRewiredJoystick2Axis(1); } catch { joy = float.NaN; }
                if (!float.IsNaN(joy) && Math.Abs(joy) > 0.001f)
                {
                    float c = ApplyDeadzoneClamp(joy);
                    if (Math.Abs(c) > 0.001f) return c;
                    return 0f;
                }
                float a = 0f;
                try { a = Input.GetAxis("Joystick 2 Axis Y"); } catch { a = 0f; }
                if (Math.Abs(a) > 0.001f)
                {
                    float c = ApplyDeadzoneClamp(a);
                    if (Math.Abs(c) > 0.001f) return c;
                }
                try { a = Input.GetAxis("Vertical2"); } catch { a = 0f; }
                if (Math.Abs(a) > 0.001f)
                {
                    float c = ApplyDeadzoneClamp(a);
                    if (Math.Abs(c) > 0.001f) return c;
                }
            }
            catch { }
            return 0f;
        }

        private static float ApplyDeadzoneClamp(float v)
        {
            try
            {
                if (Math.Abs(v) < 0.2f) return 0f;
                float clamped = Mathf.Clamp(v, -1f, 1f);
                return clamped;
            }
            catch { return 0f; }
        }

        private static bool TryGetRewiredJoystick2ButtonDown(int buttonIndex)
        {
            try
            {
                Type t = Type.GetType("Rewired.ReInput, Rewired_Core");
                if (ReferenceEquals(t, null)) return false;
                var controllersProp = t.GetProperty("controllers");
                if (ReferenceEquals(controllersProp, null)) return false;
                object controllersObj = controllersProp.GetValue(null, null);
                if (ReferenceEquals(controllersObj, null)) return false;
                object joysticks = null;
                var joysticksProp = controllersObj.GetType().GetProperty("Joysticks");
                if (!ReferenceEquals(joysticksProp, null)) try { joysticks = joysticksProp.GetValue(controllersObj, null); } catch { joysticks = null; }
                if (ReferenceEquals(joysticks, null))
                {
                    var p2 = controllersObj.GetType().GetProperty("joysticks");
                    if (!ReferenceEquals(p2, null)) try { joysticks = p2.GetValue(controllersObj, null); } catch { joysticks = null; }
                }
                if (ReferenceEquals(joysticks, null)) return false;
                int count = 0; bool hasCount = false;
                try { var cp = joysticks.GetType().GetProperty("Count"); if (!ReferenceEquals(cp, null)) { object c = cp.GetValue(joysticks, null); if (c is int) { count = (int)c; hasCount = true; } } } catch { }
                if (!hasCount) try { var cp2 = joysticks.GetType().GetProperty("count"); if (!ReferenceEquals(cp2, null)) { object c = cp2.GetValue(joysticks, null); if (c is int) { count = (int)c; hasCount = true; } } } catch { }
                if (hasCount && count <= 1) return false;
                object joy2 = null;
                try { var gi = joysticks.GetType().GetMethod("get_Item", new Type[] { typeof(int) }); if (!ReferenceEquals(gi, null)) joy2 = gi.Invoke(joysticks, new object[] { 1 }); } catch { joy2 = null; }
                if (ReferenceEquals(joy2, null)) try { var gj = controllersObj.GetType().GetMethod("GetJoystick", new Type[] { typeof(int) }); if (!ReferenceEquals(gj, null)) joy2 = gj.Invoke(controllersObj, new object[] { 1 }); } catch { joy2 = null; }
                if (ReferenceEquals(joy2, null)) return false;
                try
                {
                    var gbd = joy2.GetType().GetMethod("GetButtonDown", new Type[] { typeof(int) });
                    if (!ReferenceEquals(gbd, null)) { object r = gbd.Invoke(joy2, new object[] { buttonIndex }); if (r is bool && (bool)r) return true; }
                }
                catch { }
                return false;
            }
            catch { return false; }
        }

        private static float TryGetRewiredJoystick2Axis(int axisIndex)
        {
            try
            {
                Type t = Type.GetType("Rewired.ReInput, Rewired_Core");
                if (ReferenceEquals(t, null)) return float.NaN;
                System.Reflection.PropertyInfo controllersProp = t.GetProperty("controllers");
                if (ReferenceEquals(controllersProp, null)) return float.NaN;
                object controllersObj = controllersProp.GetValue(null, null);
                if (ReferenceEquals(controllersObj, null)) return float.NaN;
                object joysticks = null;
                System.Reflection.PropertyInfo joysticksProp = controllersObj.GetType().GetProperty("Joysticks");
                if (!ReferenceEquals(joysticksProp, null))
                {
                    try { joysticks = joysticksProp.GetValue(controllersObj, null); } catch { joysticks = null; }
                }
                if (ReferenceEquals(joysticks, null))
                {
                    System.Reflection.PropertyInfo joysticksProp2 = controllersObj.GetType().GetProperty("joysticks");
                    if (!ReferenceEquals(joysticksProp2, null))
                    {
                        try { joysticks = joysticksProp2.GetValue(controllersObj, null); } catch { joysticks = null; }
                    }
                }
                if (ReferenceEquals(joysticks, null)) return float.NaN;
                int count = 0;
                bool hasCount = false;
                try
                {
                    System.Reflection.PropertyInfo countProp = joysticks.GetType().GetProperty("Count");
                    if (!ReferenceEquals(countProp, null))
                    {
                        object c = countProp.GetValue(joysticks, null);
                        if (c is int) { count = (int)c; hasCount = true; }
                    }
                }
                catch { }
                if (!hasCount)
                {
                    try
                    {
                        System.Reflection.PropertyInfo countProp2 = joysticks.GetType().GetProperty("count");
                        if (!ReferenceEquals(countProp2, null))
                        {
                            object c = countProp2.GetValue(joysticks, null);
                            if (c is int) { count = (int)c; hasCount = true; }
                        }
                    }
                    catch { }
                }
                if (hasCount && count <= 1) return float.NaN;
                object joy2 = null;
                try
                {
                    System.Reflection.MethodInfo getItem = joysticks.GetType().GetMethod("get_Item", new Type[] { typeof(int) });
                    if (!ReferenceEquals(getItem, null))
                    {
                        joy2 = getItem.Invoke(joysticks, new object[] { 1 });
                    }
                }
                catch { joy2 = null; }
                if (ReferenceEquals(joy2, null))
                {
                    try
                    {
                        System.Reflection.MethodInfo getJoystick = controllersObj.GetType().GetMethod("GetJoystick", new Type[] { typeof(int) });
                        if (!ReferenceEquals(getJoystick, null))
                        {
                            joy2 = getJoystick.Invoke(controllersObj, new object[] { 1 });
                        }
                    }
                    catch { joy2 = null; }
                }
                if (ReferenceEquals(joy2, null)) return float.NaN;
                int axisCount = -1;
                try
                {
                    System.Reflection.PropertyInfo acProp = joy2.GetType().GetProperty("axisCount");
                    if (!ReferenceEquals(acProp, null))
                    {
                        object ac = acProp.GetValue(joy2, null);
                        if (ac is int) axisCount = (int)ac;
                    }
                    else
                    {
                        System.Reflection.PropertyInfo acProp2 = joy2.GetType().GetProperty("AxisCount");
                        if (!ReferenceEquals(acProp2, null))
                        {
                            object ac = acProp2.GetValue(joy2, null);
                            if (ac is int) axisCount = (int)ac;
                        }
                    }
                }
                catch { axisCount = -1; }
                if (axisCount != -1 && axisIndex >= axisCount) return float.NaN;
                float val = float.NaN;
                try
                {
                    System.Reflection.MethodInfo getAxis = joy2.GetType().GetMethod("GetAxis", new Type[] { typeof(int) });
                    if (!ReferenceEquals(getAxis, null))
                    {
                        object r = getAxis.Invoke(joy2, new object[] { axisIndex });
                        if (r is float) val = (float)r;
                    }
                }
                catch { val = float.NaN; }
                if (!float.IsNaN(val)) return val;
                try
                {
                    System.Reflection.MethodInfo getAxisRaw = joy2.GetType().GetMethod("GetAxisRaw", new Type[] { typeof(int) });
                    if (!ReferenceEquals(getAxisRaw, null))
                    {
                        object r = getAxisRaw.Invoke(joy2, new object[] { axisIndex });
                        if (r is float) val = (float)r;
                    }
                }
                catch { }
                return val;
            }
            catch { return float.NaN; }
        }
    }

    [HarmonyPatch(typeof(InputController), "PollInput_MainMenu")]
    internal static class Patch_InputController_PollInput_MainMenu_P2
    {
        static void Postfix(ref bool __result)
        {
            try
            {
                if (__result) return;
                try { if (P2PausePatch.IsP2PauseDown()) __result = true; } catch { }
            }
            catch (Exception ex)
            {
                try { Debug.Log(string.Format("[YonderMultiplayerMod] P2PausePatch PollInput_MainMenu postfix fail: {0}: {1}", ex.GetType().Name, ex.Message)); } catch { }
            }
        }
    }

    [HarmonyPatch(typeof(InputController), "PollInput_MenuBack")]
    internal static class Patch_InputController_PollInput_MenuBack_P2
    {
        static void Postfix(ref bool __result)
        {
            try
            {
                if (__result) return;
                try { if (P2PausePatch.IsP2MenuBackDown()) { __result = true; return; } } catch { }
                try { if (P2PausePatch.IsInPauseMenu() && P2PausePatch.IsP2PauseDown()) __result = true; } catch { }
            }
            catch (Exception ex)
            {
                try { Debug.Log(string.Format("[YonderMultiplayerMod] P2PausePatch PollInput_MenuBack postfix fail: {0}: {1}", ex.GetType().Name, ex.Message)); } catch { }
            }
        }
    }

    [HarmonyPatch(typeof(InputController), "PollInput_MenuMoveX")]
    internal static class Patch_InputController_PollInput_MenuMoveX_P2
    {
        static void Postfix(ref float __result)
        {
            try
            {
                if (Math.Abs(__result) > 0.001f) return;
                float p2 = 0f;
                try { p2 = P2PausePatch.GetP2MenuMoveX(); } catch { p2 = 0f; }
                if (Math.Abs(p2) > 0.001f) __result = p2;
            }
            catch (Exception ex)
            {
                try { Debug.Log(string.Format("[YonderMultiplayerMod] P2PausePatch PollInput_MenuMoveX postfix fail: {0}: {1}", ex.GetType().Name, ex.Message)); } catch { }
            }
        }
    }

    [HarmonyPatch(typeof(InputController), "PollInput_MenuMoveY")]
    internal static class Patch_InputController_PollInput_MenuMoveY_P2
    {
        static void Postfix(ref float __result)
        {
            try
            {
                if (Math.Abs(__result) > 0.001f) return;
                float p2 = 0f;
                try { p2 = P2PausePatch.GetP2MenuMoveY(); } catch { p2 = 0f; }
                if (Math.Abs(p2) > 0.001f) __result = p2;
            }
            catch (Exception ex)
            {
                try { Debug.Log(string.Format("[YonderMultiplayerMod] P2PausePatch PollInput_MenuMoveY postfix fail: {0}: {1}", ex.GetType().Name, ex.Message)); } catch { }
            }
        }
    }

    [HarmonyPatch(typeof(InputController), "PollInput_MenuMoveXLeft")]
    internal static class Patch_InputController_PollInput_MenuMoveXLeft_P2
    {
        static void Postfix(ref float __result)
        {
            try
            {
                if (Math.Abs(__result) > 0.001f) return;
                float p2 = 0f;
                try { p2 = P2PausePatch.GetP2MenuMoveX(); } catch { p2 = 0f; }
                if (Math.Abs(p2) > 0.001f) __result = p2;
            }
            catch (Exception ex)
            {
                try { Debug.Log(string.Format("[YonderMultiplayerMod] P2PausePatch PollInput_MenuMoveXLeft postfix fail: {0}: {1}", ex.GetType().Name, ex.Message)); } catch { }
            }
        }
    }

    [HarmonyPatch(typeof(InputController), "PollInput_MenuMoveYLeft")]
    internal static class Patch_InputController_PollInput_MenuMoveYLeft_P2
    {
        static void Postfix(ref float __result)
        {
            try
            {
                if (Math.Abs(__result) > 0.001f) return;
                float p2 = 0f;
                try { p2 = P2PausePatch.GetP2MenuMoveY(); } catch { p2 = 0f; }
                if (Math.Abs(p2) > 0.001f) __result = p2;
            }
            catch (Exception ex)
            {
                try { Debug.Log(string.Format("[YonderMultiplayerMod] P2PausePatch PollInput_MenuMoveYLeft postfix fail: {0}: {1}", ex.GetType().Name, ex.Message)); } catch { }
            }
        }
    }

    [HarmonyPatch(typeof(InputController), "PollInput_MenuMoveXRight")]
    internal static class Patch_InputController_PollInput_MenuMoveXRight_P2
    {
        static void Postfix(ref float __result)
        {
            try
            {
                if (Math.Abs(__result) > 0.001f) return;
                float p2 = 0f;
                try { p2 = P2PausePatch.GetP2MenuMoveX(); } catch { p2 = 0f; }
                if (Math.Abs(p2) > 0.001f) __result = p2;
            }
            catch (Exception ex)
            {
                try { Debug.Log(string.Format("[YonderMultiplayerMod] P2PausePatch PollInput_MenuMoveXRight postfix fail: {0}: {1}", ex.GetType().Name, ex.Message)); } catch { }
            }
        }
    }

    [HarmonyPatch(typeof(InputController), "PollInput_MenuMoveYRight")]
    internal static class Patch_InputController_PollInput_MenuMoveYRight_P2
    {
        static void Postfix(ref float __result)
        {
            try
            {
                if (Math.Abs(__result) > 0.001f) return;
                float p2 = 0f;
                try { p2 = P2PausePatch.GetP2MenuMoveY(); } catch { p2 = 0f; }
                if (Math.Abs(p2) > 0.001f) __result = p2;
            }
            catch (Exception ex)
            {
                try { Debug.Log(string.Format("[YonderMultiplayerMod] P2PausePatch PollInput_MenuMoveYRight postfix fail: {0}: {1}", ex.GetType().Name, ex.Message)); } catch { }
            }
        }
    }
}
