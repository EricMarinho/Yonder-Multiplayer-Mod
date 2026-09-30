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
        private static float _nextDpadLogTime = 0f;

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
                try { if (PadRouter.IsBound) { if (PadRouter.IsP2ButtonDown(7) || PadRouter.IsP2ButtonDown(9)) return true; } } catch { }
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

                if (PadRouter.IsBound) return false;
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
                try { if (PadRouter.IsBound) { if (PadRouter.IsP2ButtonDown(1)) return true; } } catch { }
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

                if (PadRouter.IsBound) return false;
                try { if (TryGetRewiredJoystick2ButtonDown(1)) return true; } catch { }
                try { if (Input.GetKeyDown(KeyCode.Joystick2Button1)) return true; } catch { }
                try { if (Input.GetKeyDown(KeyCode.Escape)) return true; } catch { }
            }
            catch { }
            return false;
        }

        internal static bool IsP2BinItemDown()
        {
            try { if (PadRouter.IsBound) { if (PadRouter.IsP2ButtonDown(2)) return true; } } catch { }
            // BinItem (detalhes) = botao X do pad (Joy2Button2), mesmo do Interact do P2.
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
                        try { if (src.InteractDown()) return true; } catch { }
                    }
                }
                catch { }

                if (PadRouter.IsBound) return false;
                try { if (TryGetRewiredJoystick2ButtonDown(2)) return true; } catch { }
                try { if (Input.GetKeyDown(KeyCode.Joystick2Button2)) return true; } catch { }
            }
            catch { }
            return false;
        }

        internal static bool IsP2TabLeftDown()
        {
            try { if (PadRouter.IsBound) { if (PadRouter.IsP2ButtonDown(4)) return true; return false; } } catch { }
            // Bumpers do pad 2 (LB = botao 4): troca de aba nos menus (borda).
            try
            {
                try { if (TryGetRewiredJoystick2ButtonDown(4)) return true; } catch { }
                try { if (Input.GetKeyDown(KeyCode.Joystick2Button4)) return true; } catch { }
            }
            catch { }
            return false;
        }

        internal static bool IsP2TabRightDown()
        {
            try { if (PadRouter.IsBound) { if (PadRouter.IsP2ButtonDown(5)) return true; return false; } } catch { }
            // Bumpers do pad 2 (RB = botao 5): troca de aba nos menus (borda).
            try
            {
                try { if (TryGetRewiredJoystick2ButtonDown(5)) return true; } catch { }
                try { if (Input.GetKeyDown(KeyCode.Joystick2Button5)) return true; } catch { }
            }
            catch { }
            return false;
        }

        internal static bool IsP2TriggerRightHeld()
        {
            // Nivel (held, nao borda) do R2 do pad 2: guarda de fechamento de menu.
            // Rewired dedicado (0..1): segurado >0.5. Unity combinado Axis 3: R2 < -0.5.
            try
            {
                float rw = float.NaN;
                try { rw = TryGetRewiredJoystick2Axis(5); } catch { rw = float.NaN; }
                if (float.IsNaN(rw)) { try { rw = TryGetRewiredJoystick2Axis(9); } catch { rw = float.NaN; } }
                if (!float.IsNaN(rw) && rw > 0.5f) return true;
                float a = 0f;
                try { a = Input.GetAxis("Joystick 2 Axis 3"); } catch { a = 0f; }
                try { if (a < -0.5f) return true; } catch { }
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
                        if (Math.Abs(v) > 0.001f) { TryLogDpad("X", v, "MoveX"); return v; }
                    }
                }
                catch { }

                float joy = float.NaN;
                try { joy = TryGetRewiredJoystick2Axis(0); } catch { joy = float.NaN; }
                if (!float.IsNaN(joy) && Math.Abs(joy) > 0.001f)
                {
                    float c = ApplyDeadzoneClamp(joy);
                    if (Math.Abs(c) > 0.001f) { TryLogDpad("X", c, "joy0"); return c; }
                }
                float a = 0f;
                try { a = Input.GetAxis("Joystick 2 Axis X"); } catch { a = 0f; }
                if (Math.Abs(a) > 0.001f)
                {
                    float c = ApplyDeadzoneClamp(a);
                    if (Math.Abs(c) > 0.001f) { TryLogDpad("X", c, "UAxisX"); return c; }
                }
                try { a = Input.GetAxis("Horizontal2"); } catch { a = 0f; }
                if (Math.Abs(a) > 0.001f)
                {
                    float c = ApplyDeadzoneClamp(a);
                    if (Math.Abs(c) > 0.001f) { TryLogDpad("X", c, "Horizontal2"); return c; }
                }
                // D-pad fallback — hat disjunto X (hat.x) + axis 6 raw (bypass axisCount) + Unity 6.
                // Polaridade: o eixo 6 cru e PADRAO (esquerda=-1), igual ao stick e aos
                // botoes. (Uma nota antiga alegava inversao com base em logs pos-flip;
                // deducao cruzada — stick corrigido + D-pad do P1 correto + DLL atual +
                // sintoma persistente — prova polaridade padrao.) Nao negar aqui: o
                // postfix de menu aplica a unica negacao para a convencao de menu.
                float dpad = float.NaN;
                try { dpad = TryGetRewiredHatX(); } catch { dpad = float.NaN; }
                if (!float.IsNaN(dpad) && Math.Abs(dpad) > 0.001f)
                {
                    float c = ApplyDeadzoneClamp(dpad);
                    if (Math.Abs(c) > 0.001f) { TryLogDpad("X", c, "hatX"); return c; }
                }
                try { dpad = TryGetRewiredJoystick2AxisRaw(6); } catch { dpad = float.NaN; }
                if (!float.IsNaN(dpad) && Math.Abs(dpad) > 0.001f)
                {
                    float c = ApplyDeadzoneClamp(dpad);
                    if (Math.Abs(c) > 0.001f) { TryLogDpad("X", c, "raw6"); return c; }
                }
                try { dpad = TryGetRewiredJoystick2Axis(6); } catch { dpad = float.NaN; }
                if (!float.IsNaN(dpad) && Math.Abs(dpad) > 0.001f)
                {
                    float c = ApplyDeadzoneClamp(dpad);
                    if (Math.Abs(c) > 0.001f) { TryLogDpad("X", c, "axis6"); return c; }
                }
                try { a = Input.GetAxis("Joystick 2 Axis 6"); } catch { a = 0f; }
                if (Math.Abs(a) > 0.001f)
                {
                    float c = ApplyDeadzoneClamp(a);
                    if (Math.Abs(c) > 0.001f) { TryLogDpad("X", c, "U6"); return c; }
                }
                // Botão disjunto X
                try
                {
                    float btn = ScanDpadButtonHeldX();
                    if (Math.Abs(btn) > 0.001f) { TryLogDpad("X", btn, "btnX"); return btn; }
                }
                catch { }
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
                    if (Math.Abs(c) > 0.001f) { TryLogDpad("Y", c, "joy1"); return c; }
                }
                float a = 0f;
                try { a = Input.GetAxis("Joystick 2 Axis Y"); } catch { a = 0f; }
                if (Math.Abs(a) > 0.001f)
                {
                    float c = ApplyDeadzoneClamp(a);
                    if (Math.Abs(c) > 0.001f) { TryLogDpad("Y", c, "UAxisY"); return c; }
                }
                try { a = Input.GetAxis("Vertical2"); } catch { a = 0f; }
                if (Math.Abs(a) > 0.001f)
                {
                    float c = ApplyDeadzoneClamp(a);
                    if (Math.Abs(c) > 0.001f) { TryLogDpad("Y", c, "Vertical2"); return c; }
                }
                // D-pad Y hat disjunto (hat.y) + axis 7 raw
                try
                {
                    float hy = TryGetRewiredHatY();
                    if (Math.Abs(hy) > 0.001f) { float c = ApplyDeadzoneClamp(hy); if (Math.Abs(c) > 0.001f) { TryLogDpad("Y", c, "hatY"); return c; } }
                }
                catch { }
                float dpad = float.NaN;
                try { dpad = TryGetRewiredJoystick2AxisRaw(7); } catch { dpad = float.NaN; }
                if (!float.IsNaN(dpad) && Math.Abs(dpad) > 0.001f)
                {
                    float c = ApplyDeadzoneClamp(dpad);
                    if (Math.Abs(c) > 0.001f) { TryLogDpad("Y", c, "raw7"); return c; }
                }
                try { dpad = TryGetRewiredJoystick2Axis(7); } catch { dpad = float.NaN; }
                if (!float.IsNaN(dpad) && Math.Abs(dpad) > 0.001f)
                {
                    float c = ApplyDeadzoneClamp(dpad);
                    if (Math.Abs(c) > 0.001f) { TryLogDpad("Y", c, "axis7"); return c; }
                }
                try { a = Input.GetAxis("Joystick 2 Axis 7"); } catch { a = 0f; }
                if (Math.Abs(a) > 0.001f)
                {
                    float c = ApplyDeadzoneClamp(a);
                    if (Math.Abs(c) > 0.001f) { TryLogDpad("Y", c, "U7"); return c; }
                }
                try
                {
                    float btn = ScanDpadButtonHeldY();
                    if (Math.Abs(btn) > 0.001f) { TryLogDpad("Y", btn, "btnY"); return btn; }
                }
                catch { }
            }
            catch { }
            return 0f;
        }

        internal static float GetP2MenuRightX()
        {
            // Stick DIREITO do pad 2, polaridade padrao crua (esquerda=-1).
            // Espelha as fontes de CameraX (Rewired eixo 2 + Unity Axis 3 +
            // Horizontal2_R). Usado como fallback nos polls de menu (dual-stick);
            // a negacao p/ convencao de menu acontece no postfix, como no esquerdo.
            // Nao entra no drive do mapa (zoom usa CameraY separado).
            try
            {
                float joy = float.NaN;
                try { joy = TryGetRewiredJoystick2Axis(2); } catch { joy = float.NaN; }
                if (!float.IsNaN(joy) && Math.Abs(joy) > 0.001f)
                {
                    float c = ApplyDeadzoneClamp(joy);
                    if (Math.Abs(c) > 0.001f) { TryLogDpad("RX", c, "joy2"); return c; }
                }
                float a = 0f;
                try { a = Input.GetAxis("Joystick 2 Axis 3"); } catch { a = 0f; }
                if (Math.Abs(a) > 0.001f)
                {
                    float c = ApplyDeadzoneClamp(a);
                    if (Math.Abs(c) > 0.001f) { TryLogDpad("RX", c, "UAxis3"); return c; }
                }
                try { a = Input.GetAxis("Horizontal2_R"); } catch { a = 0f; }
                if (Math.Abs(a) > 0.001f)
                {
                    float c = ApplyDeadzoneClamp(a);
                    if (Math.Abs(c) > 0.001f) { TryLogDpad("RX", c, "Horizontal2_R"); return c; }
                }
            }
            catch { }
            return 0f;
        }

        internal static float GetP2MenuRightY()
        {
            // Stick DIREITO Y do pad 2, polaridade padrao crua (cima=+1).
            // Espelha CameraY (Rewired eixo 3 + Unity Axis 4 + Vertical2_R).
            try
            {
                float joy = float.NaN;
                try { joy = TryGetRewiredJoystick2Axis(3); } catch { joy = float.NaN; }
                if (!float.IsNaN(joy) && Math.Abs(joy) > 0.001f)
                {
                    float c = ApplyDeadzoneClamp(joy);
                    if (Math.Abs(c) > 0.001f) { TryLogDpad("RY", c, "joy3"); return c; }
                }
                float a = 0f;
                try { a = Input.GetAxis("Joystick 2 Axis 4"); } catch { a = 0f; }
                if (Math.Abs(a) > 0.001f)
                {
                    float c = ApplyDeadzoneClamp(a);
                    if (Math.Abs(c) > 0.001f) { TryLogDpad("RY", c, "UAxis4"); return c; }
                }
                try { a = Input.GetAxis("Vertical2_R"); } catch { a = 0f; }
                if (Math.Abs(a) > 0.001f)
                {
                    float c = ApplyDeadzoneClamp(a);
                    if (Math.Abs(c) > 0.001f) { TryLogDpad("RY", c, "Vertical2_R"); return c; }
                }
            }
            catch { }
            return 0f;
        }

        internal static float GetP2MenuMoveXDual()
        {
            // Dual-stick p/ polls de menu: esquerdo tem prioridade (preserva o
            // comportamento atual); direito entra como fallback. Polaridade
            // padrao crua — negacao no postfix.
            try
            {
                float v = 0f;
                try { v = GetP2MenuMoveX(); } catch { v = 0f; }
                if (Math.Abs(v) > 0.001f) return v;
                try { v = GetP2MenuRightX(); } catch { v = 0f; }
                return v;
            }
            catch { return 0f; }
        }

        internal static float GetP2MenuMoveYDual()
        {
            try
            {
                float v = 0f;
                try { v = GetP2MenuMoveY(); } catch { v = 0f; }
                if (Math.Abs(v) > 0.001f) return v;
                try { v = GetP2MenuRightY(); } catch { v = 0f; }
                return v;
            }
            catch { return 0f; }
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

        private static void TryLogDpad(string axis, float val, string src)
        {
            try
            {
                bool verbose = false;
                try { verbose = CoopConfig.VerboseInputLog; } catch { verbose = false; }
                bool inPause = false;
                try { inPause = IsInPauseMenu(); } catch { inPause = false; }
                if (!verbose && !inPause) return;
                float now = 0f;
                try { now = Time.realtimeSinceStartup; } catch { now = 0f; }
                if (now < _nextDpadLogTime) return;
                _nextDpadLogTime = now + 0.5f;
                Vector2 hat = new Vector2(float.NaN, float.NaN);
                try { hat = TryGetRewiredHatVector(); } catch { hat = new Vector2(float.NaN, float.NaN); }
                float raw6 = float.NaN, raw7 = float.NaN, u6 = 0f, u7 = 0f;
                try { raw6 = TryGetRewiredJoystick2AxisRaw(6); } catch { raw6 = float.NaN; }
                try { raw7 = TryGetRewiredJoystick2AxisRaw(7); } catch { raw7 = float.NaN; }
                try { u6 = Input.GetAxis("Joystick 2 Axis 6"); } catch { u6 = 0f; }
                try { u7 = Input.GetAxis("Joystick 2 Axis 7"); } catch { u7 = 0f; }
                string hatStr = "";
                try { hatStr = string.Format("hat=({0:F2},{1:F2})", hat.x, hat.y); } catch { hatStr = "hat=?"; }
                string rawStr = "";
                try { rawStr = string.Format("raw6={0} raw7={1} U6={2:F2} U7={3:F2}", float.IsNaN(raw6) ? "NaN" : raw6.ToString("F2"), float.IsNaN(raw7) ? "NaN" : raw7.ToString("F2"), u6, u7); } catch { rawStr = "raw=?"; }
                try { Debug.Log(string.Format("[YonderMultiplayerMod] Dpad P2 {0}={1:F2} via {2} | {3} | {4}", axis, val, src, hatStr, rawStr)); } catch { }
            }
            catch { }
        }

        private static float ScanDpadButtonHeldX()
        {
            try
            {
                // D-pad Rewired numerado em sentido horario a partir do up (11=up,
                // 12=right, 13=down, 14=left — Y confirma 11/13). Evidencia via log
                // verbose: segurando LEFT fisico, dispara o grupo do 14 (X=+1);
                // segurando RIGHT, dispara o grupo {12,15} (X=-1). Grupos mantidos
                // como observados (o log nao separa 12 de 15; 15 segue como fallback
                // do lado direito). Retorna polaridade padrao (esquerda=-1); o postfix
                // de menu nega para a convencao de menu (esquerda=+1).
                int[] leftX = new int[] { 14 };
                int[] rightX = new int[] { 12, 15 };
                for (int i = 0; i < leftX.Length; i++)
                {
                    int b = leftX[i];
                    try { if (TryGetRewiredJoystick2ButtonHeld(b)) return -1f; } catch { }
                    try { if (Input.GetKey((KeyCode)((int)KeyCode.Joystick2Button0 + b))) return -1f; } catch { }
                }
                for (int i = 0; i < rightX.Length; i++)
                {
                    int b = rightX[i];
                    try { if (TryGetRewiredJoystick2ButtonHeld(b)) return 1f; } catch { }
                    try { if (Input.GetKey((KeyCode)((int)KeyCode.Joystick2Button0 + b))) return 1f; } catch { }
                }
            }
            catch { }
            return 0f;
        }

        private static float ScanDpadButtonHeldY()
        {
            try
            {
                // So botoes de cursor puros (D-pad U/D). NUNCA bumpers (4=LB, 5=RB):
                // sao teclas de tab nos menus — injetar aqui fazia L1/R1 moverem o
                // cursor vertical em vez de trocar de aba.
                int[] upY = new int[] { 11 };
                int[] downY = new int[] { 13 };
                for (int i = 0; i < upY.Length; i++)
                {
                    int b = upY[i];
                    try { if (TryGetRewiredJoystick2ButtonHeld(b)) return 1f; } catch { }
                    try { if (Input.GetKey((KeyCode)((int)KeyCode.Joystick2Button0 + b))) return 1f; } catch { }
                }
                for (int i = 0; i < downY.Length; i++)
                {
                    int b = downY[i];
                    try { if (TryGetRewiredJoystick2ButtonHeld(b)) return -1f; } catch { }
                    try { if (Input.GetKey((KeyCode)((int)KeyCode.Joystick2Button0 + b))) return -1f; } catch { }
                }
            }
            catch { }
            return 0f;
        }

        private static bool TryGetRewiredJoystick2ButtonHeld(int buttonIndex)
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
                    var gb = joy2.GetType().GetMethod("GetButton", new Type[] { typeof(int) });
                    if (!ReferenceEquals(gb, null)) { object r = gb.Invoke(joy2, new object[] { buttonIndex }); if (r is bool && (bool)r) return true; }
                }
                catch { }
                return false;
            }
            catch { return false; }
        }

        private static float TryGetRewiredJoystick2AxisRaw(int axisIndex)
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
                if (!ReferenceEquals(joysticksProp, null)) try { joysticks = joysticksProp.GetValue(controllersObj, null); } catch { joysticks = null; }
                if (ReferenceEquals(joysticks, null))
                {
                    var p2 = controllersObj.GetType().GetProperty("joysticks");
                    if (!ReferenceEquals(p2, null)) try { joysticks = p2.GetValue(controllersObj, null); } catch { joysticks = null; }
                }
                if (ReferenceEquals(joysticks, null)) return float.NaN;
                int count = 0; bool hasCount = false;
                try { var cp = joysticks.GetType().GetProperty("Count"); if (!ReferenceEquals(cp, null)) { object c = cp.GetValue(joysticks, null); if (c is int) { count = (int)c; hasCount = true; } } } catch { }
                if (!hasCount) try { var cp2 = joysticks.GetType().GetProperty("count"); if (!ReferenceEquals(cp2, null)) { object c = cp2.GetValue(joysticks, null); if (c is int) { count = (int)c; hasCount = true; } } } catch { }
                if (hasCount && count <= 1) return float.NaN;
                object joy2 = null;
                try { var gi = joysticks.GetType().GetMethod("get_Item", new Type[] { typeof(int) }); if (!ReferenceEquals(gi, null)) joy2 = gi.Invoke(joysticks, new object[] { 1 }); } catch { joy2 = null; }
                if (ReferenceEquals(joy2, null)) try { var gj = controllersObj.GetType().GetMethod("GetJoystick", new Type[] { typeof(int) }); if (!ReferenceEquals(gj, null)) joy2 = gj.Invoke(controllersObj, new object[] { 1 }); } catch { joy2 = null; }
                if (ReferenceEquals(joy2, null)) return float.NaN;
                float val = float.NaN;
                try
                {
                    System.Reflection.MethodInfo getAxis = joy2.GetType().GetMethod("GetAxis", new Type[] { typeof(int) });
                    if (!ReferenceEquals(getAxis, null)) { object r = getAxis.Invoke(joy2, new object[] { axisIndex }); if (r is float) val = (float)r; }
                }
                catch { val = float.NaN; }
                if (!float.IsNaN(val)) return val;
                try
                {
                    System.Reflection.MethodInfo getAxisRaw = joy2.GetType().GetMethod("GetAxisRaw", new Type[] { typeof(int) });
                    if (!ReferenceEquals(getAxisRaw, null)) { object r = getAxisRaw.Invoke(joy2, new object[] { axisIndex }); if (r is float) val = (float)r; }
                }
                catch { }
                return val;
            }
            catch { return float.NaN; }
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

        private static float TryGetRewiredHatX()
        {
            try
            {
                Vector2 hv = TryGetRewiredHatVector();
                if (!float.IsNaN(hv.x)) return hv.x;
                return 0f;
            }
            catch { return 0f; }
        }

        private static float TryGetRewiredHatY()
        {
            try
            {
                Vector2 hv = TryGetRewiredHatVector();
                if (!float.IsNaN(hv.y)) return hv.y;
                return 0f;
            }
            catch { return 0f; }
        }

        private static Vector2 TryGetRewiredHatVector()
        {
            try
            {
                Type t = Type.GetType("Rewired.ReInput, Rewired_Core");
                if (ReferenceEquals(t, null)) return new Vector2(float.NaN, float.NaN);
                System.Reflection.PropertyInfo controllersProp = t.GetProperty("controllers");
                if (ReferenceEquals(controllersProp, null)) return new Vector2(float.NaN, float.NaN);
                object controllersObj = controllersProp.GetValue(null, null);
                if (ReferenceEquals(controllersObj, null)) return new Vector2(float.NaN, float.NaN);
                object joysticks = null;
                System.Reflection.PropertyInfo joysticksProp = controllersObj.GetType().GetProperty("Joysticks");
                if (!ReferenceEquals(joysticksProp, null)) try { joysticks = joysticksProp.GetValue(controllersObj, null); } catch { joysticks = null; }
                if (ReferenceEquals(joysticks, null))
                {
                    var p2 = controllersObj.GetType().GetProperty("joysticks");
                    if (!ReferenceEquals(p2, null)) try { joysticks = p2.GetValue(controllersObj, null); } catch { joysticks = null; }
                }
                if (ReferenceEquals(joysticks, null)) return new Vector2(float.NaN, float.NaN);
                int count = 0; bool hasCount = false;
                try { var cp = joysticks.GetType().GetProperty("Count"); if (!ReferenceEquals(cp, null)) { object c = cp.GetValue(joysticks, null); if (c is int) { count = (int)c; hasCount = true; } } } catch { }
                if (!hasCount) try { var cp2 = joysticks.GetType().GetProperty("count"); if (!ReferenceEquals(cp2, null)) { object c = cp2.GetValue(joysticks, null); if (c is int) { count = (int)c; hasCount = true; } } } catch { }
                if (hasCount && count <= 1) return new Vector2(float.NaN, float.NaN);
                object joy2 = null;
                try { var gi = joysticks.GetType().GetMethod("get_Item", new Type[] { typeof(int) }); if (!ReferenceEquals(gi, null)) joy2 = gi.Invoke(joysticks, new object[] { 1 }); } catch { joy2 = null; }
                if (ReferenceEquals(joy2, null)) try { var gj = controllersObj.GetType().GetMethod("GetJoystick", new Type[] { typeof(int) }); if (!ReferenceEquals(gj, null)) joy2 = gj.Invoke(controllersObj, new object[] { 1 }); } catch { joy2 = null; }
                if (ReferenceEquals(joy2, null)) return new Vector2(float.NaN, float.NaN);
                int hatCount = 0;
                try
                {
                    System.Reflection.PropertyInfo hc = joy2.GetType().GetProperty("hatCount");
                    if (ReferenceEquals(hc, null)) hc = joy2.GetType().GetProperty("HatCount");
                    if (!ReferenceEquals(hc, null)) { object v = hc.GetValue(joy2, null); if (v is int) hatCount = (int)v; }
                }
                catch { hatCount = 0; }
                if (hatCount <= 0) return new Vector2(float.NaN, float.NaN);
                object hatVal = null;
                try
                {
                    System.Reflection.MethodInfo ghv = joy2.GetType().GetMethod("GetHatValue", new Type[] { typeof(int) });
                    if (!ReferenceEquals(ghv, null)) hatVal = ghv.Invoke(joy2, new object[] { 0 });
                }
                catch { hatVal = null; }
                if (ReferenceEquals(hatVal, null)) return new Vector2(float.NaN, float.NaN);
                if (hatVal is Vector2) return (Vector2)hatVal;
                try
                {
                    System.Reflection.PropertyInfo px = hatVal.GetType().GetProperty("x");
                    System.Reflection.PropertyInfo py = hatVal.GetType().GetProperty("y");
                    if (ReferenceEquals(px, null)) px = hatVal.GetType().GetProperty("X");
                    if (ReferenceEquals(py, null)) py = hatVal.GetType().GetProperty("Y");
                    float hx = float.NaN, hy = float.NaN;
                    if (!ReferenceEquals(px, null)) { object vx = px.GetValue(hatVal, null); if (vx is float) hx = (float)vx; else if (vx is int) hx = (int)vx; }
                    if (!ReferenceEquals(py, null)) { object vy = py.GetValue(hatVal, null); if (vy is float) hy = (float)vy; else if (vy is int) hy = (int)vy; }
                    return new Vector2(hx, hy);
                }
                catch { return new Vector2(float.NaN, float.NaN); }
            }
            catch { return new Vector2(float.NaN, float.NaN); }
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
                try { if (P2CompassPatch.BlockP2MenuInput()) return; } catch { }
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
                try
                {
                    if (P2CompassPatch.RouteMenuToP2Only())
                    {
                        bool p2b = false;
                        try { p2b = P2PausePatch.IsP2MenuBackDown(); } catch { p2b = false; }
                        __result = p2b;
                        return;
                    }
                }
                catch { }
                // Mapa tem Prefix proprio (P2MapPatch) que ja roteou/suprimiu __result;
                // nao ressuscitar o B do P2 no mapa do P1 (Block) nem brigar no mapa do P2 (Route).
                try { if (P2MapPatch.RouteMenuToP2Only()) return; } catch { }
                if (__result) return;
                try { if (P2CompassPatch.BlockP2MenuInput()) return; } catch { }
                try { if (P2MapPatch.BlockP2MenuInput()) return; } catch { }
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
            // Menus falam X invertido (esquerda=+1: teclado MOVELEFT pesa +1 e o
            // vanilla aplica bFlip nos eixos). O valor cru do P2 precisa da mesma
            // negacao — sem ela, esquerda fisica vira direita no menu.
            try
            {
                try
                {
                    if (P2CompassPatch.RouteMenuToP2Only())
                    {
                        float p2r = 0f;
                        try { p2r = P2PausePatch.GetP2MenuMoveXDual(); } catch { p2r = 0f; }
                        __result = -p2r;
                        return;
                    }
                }
                catch { }
                if (Math.Abs(__result) > 0.001f) return;
                try { if (P2CompassPatch.BlockP2MenuInput()) return; } catch { }
                float p2 = 0f;
                try { p2 = P2PausePatch.GetP2MenuMoveXDual(); } catch { p2 = 0f; }
                if (Math.Abs(p2) > 0.001f) __result = -p2;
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
                try
                {
                    if (P2CompassPatch.RouteMenuToP2Only())
                    {
                        float p2r = 0f;
                        try { p2r = P2PausePatch.GetP2MenuMoveYDual(); } catch { p2r = 0f; }
                        __result = p2r;
                        return;
                    }
                }
                catch { }
                if (Math.Abs(__result) > 0.001f) return;
                try { if (P2CompassPatch.BlockP2MenuInput()) return; } catch { }
                float p2 = 0f;
                try { p2 = P2PausePatch.GetP2MenuMoveYDual(); } catch { p2 = 0f; }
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
            // Ver MenuMoveX: X de menu e invertido (esquerda=+1) — negar o cru do P2.
            try
            {
                try
                {
                    if (P2CompassPatch.RouteMenuToP2Only())
                    {
                        float p2r = 0f;
                        try { p2r = P2PausePatch.GetP2MenuMoveX(); } catch { p2r = 0f; }
                        __result = -p2r;
                        return;
                    }
                }
                catch { }
                if (Math.Abs(__result) > 0.001f) return;
                try { if (P2CompassPatch.BlockP2MenuInput()) return; } catch { }
                float p2 = 0f;
                try { p2 = P2PausePatch.GetP2MenuMoveX(); } catch { p2 = 0f; }
                if (Math.Abs(p2) > 0.001f) __result = -p2;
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
                try
                {
                    if (P2CompassPatch.RouteMenuToP2Only())
                    {
                        float p2r = 0f;
                        try { p2r = P2PausePatch.GetP2MenuMoveY(); } catch { p2r = 0f; }
                        __result = p2r;
                        return;
                    }
                }
                catch { }
                if (Math.Abs(__result) > 0.001f) return;
                try { if (P2CompassPatch.BlockP2MenuInput()) return; } catch { }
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
            // Ver MenuMoveX: X de menu e invertido (esquerda=+1) — negar o cru do P2.
            try
            {
                try
                {
                    if (P2CompassPatch.RouteMenuToP2Only())
                    {
                        float p2r = 0f;
                        try { p2r = P2PausePatch.GetP2MenuRightX(); } catch { p2r = 0f; }
                        __result = -p2r;
                        return;
                    }
                }
                catch { }
                if (Math.Abs(__result) > 0.001f) return;
                try { if (P2CompassPatch.BlockP2MenuInput()) return; } catch { }
                float p2 = 0f;
                try { p2 = P2PausePatch.GetP2MenuRightX(); } catch { p2 = 0f; }
                if (Math.Abs(p2) > 0.001f) __result = -p2;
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
                try
                {
                    if (P2CompassPatch.RouteMenuToP2Only())
                    {
                        float p2r = 0f;
                        try { p2r = P2PausePatch.GetP2MenuRightY(); } catch { p2r = 0f; }
                        __result = p2r;
                        return;
                    }
                }
                catch { }
                if (Math.Abs(__result) > 0.001f) return;
                try { if (P2CompassPatch.BlockP2MenuInput()) return; } catch { }
                float p2 = 0f;
                try { p2 = P2PausePatch.GetP2MenuRightY(); } catch { p2 = 0f; }
                if (Math.Abs(p2) > 0.001f) __result = p2;
            }
            catch (Exception ex)
            {
                try { Debug.Log(string.Format("[YonderMultiplayerMod] P2PausePatch PollInput_MenuMoveYRight postfix fail: {0}: {1}", ex.GetType().Name, ex.Message)); } catch { }
            }
        }
    }

    // Slider / menu UI – qualquer necessidade do menu (qualquer necessidade pra UI do menu)
    [HarmonyPatch(typeof(InputController), "PollInput_Slider")]
    internal static class Patch_InputController_PollInput_Slider_P2
    {
        static void Postfix(ref float __result)
        {
            // Ver MenuMoveX: X de menu e invertido (esquerda=+1) — negar o cru do P2.
            try
            {
                try
                {
                    if (P2CompassPatch.RouteMenuToP2Only())
                    {
                        float p2r = 0f;
                        try { p2r = P2PausePatch.GetP2MenuMoveXDual(); } catch { p2r = 0f; }
                        __result = -p2r;
                        return;
                    }
                }
                catch { }
                if (Math.Abs(__result) > 0.001f) return;
                try { if (P2CompassPatch.BlockP2MenuInput()) return; } catch { }
                float p2 = 0f;
                try { p2 = P2PausePatch.GetP2MenuMoveXDual(); } catch { p2 = 0f; }
                if (Math.Abs(p2) > 0.001f) __result = -p2;
            }
            catch (Exception ex)
            {
                try { Debug.Log(string.Format("[YonderMultiplayerMod] P2PausePatch PollInput_Slider postfix fail: {0}: {1}", ex.GetType().Name, ex.Message)); } catch { }
            }
        }
    }

    [HarmonyPatch(typeof(InputController), "PollInput_SliderVertical")]
    internal static class Patch_InputController_PollInput_SliderVertical_P2
    {
        static void Postfix(ref float __result)
        {
            // SEM injecao P2: este poll so tem binding de ScrollWheel do mouse no
            // vanilla (paridade P1: gamepad nunca dirigiu daqui). O P2 navega via
            // MenuMoveYLeft (com repeat gate) e a view segue o highlight. Injetar
            // aqui duplicava o movimento (highlight + scrollbar no mesmo frame),
            // causando o "pressionou uma vez, andou varias".
            try
            {
                try
                {
                    if (P2CompassPatch.RouteMenuToP2Only())
                    {
                        float p2r = 0f;
                        try { p2r = P2PausePatch.GetP2MenuMoveY(); } catch { p2r = 0f; }
                        __result = p2r;
                        return;
                    }
                }
                catch { }
                if (Math.Abs(__result) > 0.001f) return;
                try { if (P2CompassPatch.BlockP2MenuInput()) return; } catch { }
            }
            catch (Exception ex)
            {
                try { Debug.Log(string.Format("[YonderMultiplayerMod] P2PausePatch PollInput_SliderVertical postfix fail: {0}: {1}", ex.GetType().Name, ex.Message)); } catch { }
            }
        }
    }

    [HarmonyPatch(typeof(InputController), "PollInput_SliderLeft")]
    internal static class Patch_InputController_PollInput_SliderLeft_P2
    {
        static void Postfix(ref float __result)
        {
            // Ver MenuMoveX: X de menu e invertido (esquerda=+1) — negar o cru do P2.
            try
            {
                try
                {
                    if (P2CompassPatch.RouteMenuToP2Only())
                    {
                        float p2r = 0f;
                        try { p2r = P2PausePatch.GetP2MenuMoveX(); } catch { p2r = 0f; }
                        __result = -p2r;
                        return;
                    }
                }
                catch { }
                if (Math.Abs(__result) > 0.001f) return;
                try { if (P2CompassPatch.BlockP2MenuInput()) return; } catch { }
                float p2 = 0f;
                try { p2 = P2PausePatch.GetP2MenuMoveX(); } catch { p2 = 0f; }
                if (Math.Abs(p2) > 0.001f) __result = -p2;
            }
            catch (Exception ex)
            {
                try { Debug.Log(string.Format("[YonderMultiplayerMod] P2PausePatch PollInput_SliderLeft postfix fail: {0}: {1}", ex.GetType().Name, ex.Message)); } catch { }
            }
        }
    }

    [HarmonyPatch(typeof(InputController), "PollInput_SliderRight")]
    internal static class Patch_InputController_PollInput_SliderRight_P2
    {
        static void Postfix(ref float __result)
        {
            // Ver MenuMoveX: X de menu e invertido (esquerda=+1) — negar o cru do P2.
            try
            {
                try
                {
                    if (P2CompassPatch.RouteMenuToP2Only())
                    {
                        float p2r = 0f;
                        try { p2r = P2PausePatch.GetP2MenuRightX(); } catch { p2r = 0f; }
                        __result = -p2r;
                        return;
                    }
                }
                catch { }
                if (Math.Abs(__result) > 0.001f) return;
                try { if (P2CompassPatch.BlockP2MenuInput()) return; } catch { }
                float p2 = 0f;
                try { p2 = P2PausePatch.GetP2MenuRightX(); } catch { p2 = 0f; }
                if (Math.Abs(p2) > 0.001f) __result = -p2;
            }
            catch (Exception ex)
            {
                try { Debug.Log(string.Format("[YonderMultiplayerMod] P2PausePatch PollInput_SliderRight postfix fail: {0}: {1}", ex.GetType().Name, ex.Message)); } catch { }
            }
        }
    }

    [HarmonyPatch(typeof(InputController), "PollInput_SliderLeftVertical")]
    internal static class Patch_InputController_PollInput_SliderLeftVertical_P2
    {
        static void Postfix(ref float __result)
        {
            // SEM injecao P2: mesmo caso do SliderVertical (binding vanilla so de
            // ScrollWheel; ver comentario la). Paridade P1.
            try
            {
                try
                {
                    if (P2CompassPatch.RouteMenuToP2Only())
                    {
                        float p2r = 0f;
                        try { p2r = P2PausePatch.GetP2MenuMoveY(); } catch { p2r = 0f; }
                        __result = p2r;
                        return;
                    }
                }
                catch { }
                if (Math.Abs(__result) > 0.001f) return;
                try { if (P2CompassPatch.BlockP2MenuInput()) return; } catch { }
            }
            catch (Exception ex)
            {
                try { Debug.Log(string.Format("[YonderMultiplayerMod] P2PausePatch PollInput_SliderLeftVertical postfix fail: {0}: {1}", ex.GetType().Name, ex.Message)); } catch { }
            }
        }
    }

    [HarmonyPatch(typeof(InputController), "PollInput_SliderRightVertical")]
    internal static class Patch_InputController_PollInput_SliderRightVertical_P2
    {
        static void Postfix(ref float __result)
        {
            try
            {
                try
                {
                    if (P2CompassPatch.RouteMenuToP2Only())
                    {
                        float p2r = 0f;
                        try { p2r = P2PausePatch.GetP2MenuRightY(); } catch { p2r = 0f; }
                        __result = p2r;
                        return;
                    }
                }
                catch { }
                if (Math.Abs(__result) > 0.001f) return;
                try { if (P2CompassPatch.BlockP2MenuInput()) return; } catch { }
                float p2 = 0f;
                try { p2 = P2PausePatch.GetP2MenuRightY(); } catch { p2 = 0f; }
                if (Math.Abs(p2) > 0.001f) __result = p2;
            }
            catch (Exception ex)
            {
                try { Debug.Log(string.Format("[YonderMultiplayerMod] P2PausePatch PollInput_SliderRightVertical postfix fail: {0}: {1}", ex.GetType().Name, ex.Message)); } catch { }
            }
        }
    }

    // Preview 3D (character/log/compass): stick DIREITO do P2. Sem patch o P2
    // nao gira o preview (bindings vanilla sao pad-1-only). Polaridade crua
    // padrao, igual ao P1 se o asset Rewired for padrao — se a rotacao sair
    // invertida no teste, negar aqui (one-sign fix).
    [HarmonyPatch(typeof(InputController), "PollInput_PreviewCameraRotateX")]
    internal static class Patch_InputController_PollInput_PreviewCameraRotateX_P2
    {
        static void Postfix(ref float __result)
        {
            try
            {
                try
                {
                    if (P2CompassPatch.RouteMenuToP2Only())
                    {
                        float p2r = 0f;
                        try { p2r = P2PausePatch.GetP2MenuRightX(); } catch { p2r = 0f; }
                        __result = p2r;
                        return;
                    }
                }
                catch { }
                if (Math.Abs(__result) > 0.001f) return;
                try { if (P2CompassPatch.BlockP2MenuInput()) return; } catch { }
                try { if (P2MapPatch.BlockP2MenuInput()) return; } catch { }
                float p2 = 0f;
                try { p2 = P2PausePatch.GetP2MenuRightX(); } catch { p2 = 0f; }
                if (Math.Abs(p2) > 0.001f) __result = p2;
            }
            catch (Exception ex)
            {
                try { Debug.Log(string.Format("[YonderMultiplayerMod] P2PausePatch PollInput_PreviewCameraRotateX postfix fail: {0}: {1}", ex.GetType().Name, ex.Message)); } catch { }
            }
        }
    }

    [HarmonyPatch(typeof(InputController), "PollInput_PreviewCameraRotateY")]
    internal static class Patch_InputController_PollInput_PreviewCameraRotateY_P2
    {
        static void Postfix(ref float __result)
        {
            try
            {
                try
                {
                    if (P2CompassPatch.RouteMenuToP2Only())
                    {
                        float p2r = 0f;
                        try { p2r = P2PausePatch.GetP2MenuRightY(); } catch { p2r = 0f; }
                        __result = p2r;
                        return;
                    }
                }
                catch { }
                if (Math.Abs(__result) > 0.001f) return;
                try { if (P2CompassPatch.BlockP2MenuInput()) return; } catch { }
                try { if (P2MapPatch.BlockP2MenuInput()) return; } catch { }
                float p2 = 0f;
                try { p2 = P2PausePatch.GetP2MenuRightY(); } catch { p2 = 0f; }
                if (Math.Abs(p2) > 0.001f) __result = p2;
            }
            catch (Exception ex)
            {
                try { Debug.Log(string.Format("[YonderMultiplayerMod] P2PausePatch PollInput_PreviewCameraRotateY postfix fail: {0}: {1}", ex.GetType().Name, ex.Message)); } catch { }
            }
        }
    }

    // Cobertura extra: navegação genérica e paginação/tab usadas em alguns menus
    [HarmonyPatch(typeof(InputController), "PollInput_MenuTabLeft")]
    internal static class Patch_InputController_PollInput_MenuTabLeft_P2
    {
        static void Postfix(ref bool __result)
        {
            try
            {
                try
                {
                    if (P2CompassPatch.RouteMenuToP2Only())
                    {
                        float p2r = 0f;
                        try { p2r = P2PausePatch.GetP2MenuMoveX(); } catch { p2r = 0f; }
                        __result = p2r < -0.5f;
                        return;
                    }
                }
                catch { }
                if (__result) return;
                try { if (P2CompassPatch.BlockP2MenuInput()) return; } catch { }
                float p2 = 0f;
                try { p2 = P2PausePatch.GetP2MenuMoveX(); } catch { p2 = 0f; }
                if (p2 < -0.5f) __result = true;
            }
            catch (Exception ex)
            {
                try { Debug.Log(string.Format("[YonderMultiplayerMod] P2PausePatch PollInput_MenuTabLeft postfix fail: {0}: {1}", ex.GetType().Name, ex.Message)); } catch { }
            }
        }
    }

    [HarmonyPatch(typeof(InputController), "PollInput_MenuTabRight")]
    internal static class Patch_InputController_PollInput_MenuTabRight_P2
    {
        static void Postfix(ref bool __result)
        {
            try
            {
                try
                {
                    if (P2CompassPatch.RouteMenuToP2Only())
                    {
                        float p2r = 0f;
                        try { p2r = P2PausePatch.GetP2MenuMoveX(); } catch { p2r = 0f; }
                        __result = p2r > 0.5f;
                        return;
                    }
                }
                catch { }
                if (__result) return;
                try { if (P2CompassPatch.BlockP2MenuInput()) return; } catch { }
                float p2 = 0f;
                try { p2 = P2PausePatch.GetP2MenuMoveX(); } catch { p2 = 0f; }
                if (p2 > 0.5f) __result = true;
            }
            catch (Exception ex)
            {
                try { Debug.Log(string.Format("[YonderMultiplayerMod] P2PausePatch PollInput_MenuTabRight postfix fail: {0}: {1}", ex.GetType().Name, ex.Message)); } catch { }
            }
        }
    }

    [HarmonyPatch(typeof(InputController), "PollInput_MenuPageUp")]
    internal static class Patch_InputController_PollInput_MenuPageUp_P2
    {
        static void Postfix(ref bool __result)
        {
            try
            {
                if (__result) return;
                try { if (P2CompassPatch.BlockP2MenuInput()) return; } catch { }
                float p2 = 0f;
                try { p2 = P2PausePatch.GetP2MenuMoveY(); } catch { p2 = 0f; }
                if (p2 > 0.5f) __result = true;
            }
            catch (Exception ex)
            {
                try { Debug.Log(string.Format("[YonderMultiplayerMod] P2PausePatch PollInput_MenuPageUp postfix fail: {0}: {1}", ex.GetType().Name, ex.Message)); } catch { }
            }
        }
    }

    [HarmonyPatch(typeof(InputController), "PollInput_MenuPageDown")]
    internal static class Patch_InputController_PollInput_MenuPageDown_P2
    {
        static void Postfix(ref bool __result)
        {
            try
            {
                if (__result) return;
                try { if (P2CompassPatch.BlockP2MenuInput()) return; } catch { }
                float p2 = 0f;
                try { p2 = P2PausePatch.GetP2MenuMoveY(); } catch { p2 = 0f; }
                if (p2 < -0.5f) __result = true;
            }
            catch (Exception ex)
            {
                try { Debug.Log(string.Format("[YonderMultiplayerMod] P2PausePatch PollInput_MenuPageDown postfix fail: {0}: {1}", ex.GetType().Name, ex.Message)); } catch { }
            }
        }
    }

    [HarmonyPatch(typeof(InputController), "PollInput_MenuFilterLeft")]
    internal static class Patch_InputController_PollInput_MenuFilterLeft_P2
    {
        static void Postfix(ref bool __result)
        {
            try
            {
                if (__result) return;
                try { if (P2CompassPatch.BlockP2MenuInput()) return; } catch { }
                float p2 = 0f;
                try { p2 = P2PausePatch.GetP2MenuMoveX(); } catch { p2 = 0f; }
                if (p2 < -0.5f) __result = true;
            }
            catch (Exception ex)
            {
                try { Debug.Log(string.Format("[YonderMultiplayerMod] P2PausePatch PollInput_MenuFilterLeft postfix fail: {0}: {1}", ex.GetType().Name, ex.Message)); } catch { }
            }
        }
    }

    [HarmonyPatch(typeof(InputController), "PollInput_MenuFilterRight")]
    internal static class Patch_InputController_PollInput_MenuFilterRight_P2
    {
        static void Postfix(ref bool __result)
        {
            try
            {
                if (__result) return;
                try { if (P2CompassPatch.BlockP2MenuInput()) return; } catch { }
                float p2 = 0f;
                try { p2 = P2PausePatch.GetP2MenuMoveX(); } catch { p2 = 0f; }
                if (p2 > 0.5f) __result = true;
            }
            catch (Exception ex)
            {
                try { Debug.Log(string.Format("[YonderMultiplayerMod] P2PausePatch PollInput_MenuFilterRight postfix fail: {0}: {1}", ex.GetType().Name, ex.Message)); } catch { }
            }
        }
    }

    // Triangle do P2 (botao 3) = Filter (troca categoria): o binding vanilla e
    // pad-1-only (JSButton3 via Rewired player 0 sem joy[1]), entao precisa de OR
    // proprio — mesma estrutura dos tabs. Consumidores (inventario, receitas,
    // trade) sao menu-especificos, igual ao P1 (cujo Triangle dispara Filter e
    // WearItem juntos; o menu ativo consome).
    [HarmonyPatch(typeof(InputController), "PollInput_MenuFilter")]
    internal static class Patch_InputController_PollInput_MenuFilter_P2
    {
        static void Postfix(ref bool __result)
        {
            try
            {
                try
                {
                    if (P2CompassPatch.RouteMenuToP2Only())
                    {
                        bool p2b = false;
                        try { p2b = P1OnlyPoll.P2AltDown(); } catch { p2b = false; }
                        __result = p2b;
                        return;
                    }
                }
                catch { }
                if (__result) return;
                try { if (P2CompassPatch.BlockP2MenuInput()) return; } catch { }
                try { if (P2MapPatch.BlockP2MenuInput()) return; } catch { }
                try { if (P1OnlyPoll.P2AltDown()) __result = true; } catch { }
            }
            catch (Exception ex)
            {
                try { Debug.Log(string.Format("[YonderMultiplayerMod] P2PausePatch PollInput_MenuFilter postfix fail: {0}: {1}", ex.GetType().Name, ex.Message)); } catch { }
            }
        }
    }

    // Square do P2 (botao 2) = troca tudo/nada no popup de split (JSButton2):
    // mesmo caso do Filter — binding pad-1-only, OR proprio.
    [HarmonyPatch(typeof(InputController), "PollInput_MenuItemCountAllOrNothing")]
    internal static class Patch_InputController_PollInput_MenuItemCountAllOrNothing_P2
    {
        static void Postfix(ref bool __result)
        {
            try
            {
                try
                {
                    if (P2CompassPatch.RouteMenuToP2Only())
                    {
                        bool p2b = false;
                        try { p2b = P2PausePatch.IsP2BinItemDown(); } catch { p2b = false; }
                        __result = p2b;
                        return;
                    }
                }
                catch { }
                if (__result) return;
                try { if (P2CompassPatch.BlockP2MenuInput()) return; } catch { }
                try { if (P2MapPatch.BlockP2MenuInput()) return; } catch { }
                try { if (P2PausePatch.IsP2BinItemDown()) __result = true; } catch { }
            }
            catch (Exception ex)
            {
                try { Debug.Log(string.Format("[YonderMultiplayerMod] P2PausePatch PollInput_MenuItemCountAllOrNothing postfix fail: {0}: {1}", ex.GetType().Name, ex.Message)); } catch { }
            }
        }
    }

    // Stepper de quantidade do split (D-pad/stick esq. do P2): bindings vanilla
    // pad-1-only (D-pad-X-stepped + LSTICK_X-stepped, sem AddPlayerAction).
    // Threshold sobre o X cru (esquerda=-1), igual aos tabs. Holding repete por
    // tick (comportamento util p/ pilhas grandes; gritar se rapido demais).
    // Fonte left-only de proposito (P1 right nao dirige counts).
    [HarmonyPatch(typeof(InputController), "PollInput_MenuItemCountLeft")]
    internal static class Patch_InputController_PollInput_MenuItemCountLeft_P2
    {
        static void Postfix(ref bool __result)
        {
            try
            {
                try
                {
                    if (P2CompassPatch.RouteMenuToP2Only())
                    {
                        float p2r = 0f;
                        try { p2r = P2PausePatch.GetP2MenuMoveX(); } catch { p2r = 0f; }
                        __result = p2r < -0.5f;
                        return;
                    }
                }
                catch { }
                if (__result) return;
                try { if (P2CompassPatch.BlockP2MenuInput()) return; } catch { }
                try { if (P2MapPatch.BlockP2MenuInput()) return; } catch { }
                float p2 = 0f;
                try { p2 = P2PausePatch.GetP2MenuMoveX(); } catch { p2 = 0f; }
                if (p2 < -0.5f) __result = true;
            }
            catch (Exception ex)
            {
                try { Debug.Log(string.Format("[YonderMultiplayerMod] P2PausePatch PollInput_MenuItemCountLeft postfix fail: {0}: {1}", ex.GetType().Name, ex.Message)); } catch { }
            }
        }
    }

    [HarmonyPatch(typeof(InputController), "PollInput_MenuItemCountRight")]
    internal static class Patch_InputController_PollInput_MenuItemCountRight_P2
    {
        static void Postfix(ref bool __result)
        {
            try
            {
                try
                {
                    if (P2CompassPatch.RouteMenuToP2Only())
                    {
                        float p2r = 0f;
                        try { p2r = P2PausePatch.GetP2MenuMoveX(); } catch { p2r = 0f; }
                        __result = p2r > 0.5f;
                        return;
                    }
                }
                catch { }
                if (__result) return;
                try { if (P2CompassPatch.BlockP2MenuInput()) return; } catch { }
                try { if (P2MapPatch.BlockP2MenuInput()) return; } catch { }
                float p2 = 0f;
                try { p2 = P2PausePatch.GetP2MenuMoveX(); } catch { p2 = 0f; }
                if (p2 > 0.5f) __result = true;
            }
            catch (Exception ex)
            {
                try { Debug.Log(string.Format("[YonderMultiplayerMod] P2PausePatch PollInput_MenuItemCountRight postfix fail: {0}: {1}", ex.GetType().Name, ex.Message)); } catch { }
            }
        }
    }

    // Start/Options do P2 (botoes 7/9) = Sort no inventario (SortInventory e
    // Start do P1; Rewired nao agrega o joy[1]). Reaproveita IsP2PauseDown como
    // borda de Start. Sem conflito: Sort so e lido em inventario/swap; o
    // fechar-pausa via Start vive na fase PAUSEMENU.
    [HarmonyPatch(typeof(InputController), "PollInput_MenuSort")]
    internal static class Patch_InputController_PollInput_MenuSort_P2
    {
        static void Postfix(ref bool __result)
        {
            try
            {
                try
                {
                    if (P2CompassPatch.RouteMenuToP2Only())
                    {
                        bool p2b = false;
                        try { p2b = P2PausePatch.IsP2PauseDown(); } catch { p2b = false; }
                        __result = p2b;
                        return;
                    }
                }
                catch { }
                if (__result) return;
                try { if (P2CompassPatch.BlockP2MenuInput()) return; } catch { }
                try { if (P2MapPatch.BlockP2MenuInput()) return; } catch { }
                try { if (P2PausePatch.IsP2PauseDown()) __result = true; } catch { }
            }
            catch (Exception ex)
            {
                try { Debug.Log(string.Format("[YonderMultiplayerMod] P2PausePatch PollInput_MenuSort postfix fail: {0}: {1}", ex.GetType().Name, ex.Message)); } catch { }
            }
        }
    }

    [HarmonyPatch(typeof(InputController), "PollInput_MenuBinItem")]
    internal static class Patch_InputController_PollInput_MenuBinItem_P2
    {
        static void Postfix(ref bool __result)
        {
            try
            {
                // Compass proprio do P2: roteia dono (BinItem = botao X do pad 2).
                try
                {
                    if (P2CompassPatch.RouteMenuToP2Only())
                    {
                        bool p2b = false;
                        try { p2b = P2PausePatch.IsP2BinItemDown(); } catch { p2b = false; }
                        __result = p2b;
                        return;
                    }
                }
                catch { }
                if (__result) return;
                try { if (P2CompassPatch.BlockP2MenuInput()) return; } catch { }
                try { if (P2MapPatch.BlockP2MenuInput()) return; } catch { }
                try { if (P2PausePatch.IsP2BinItemDown()) __result = true; } catch { }
            }
            catch (Exception ex)
            {
                try { Debug.Log(string.Format("[YonderMultiplayerMod] P2PausePatch PollInput_MenuBinItem postfix fail: {0}: {1}", ex.GetType().Name, ex.Message)); } catch { }
            }
        }
    }

    // Abas principais (LB/RB): a UI de tabs (UIElement_TabControl.TickMe) le os
    // prompts bumper direto (MENU_TABLEFT/TABRIGHT, pad 1), nunca os polls
    // PollInput_MenuTabLeft/Right — entao o bumper do P2 precisa de OR proprio.
    // Prefix fotografa o indice; Postfix so rola se o vanilla/P1 nao rolou no
    // tick (sem double-step quando ambos pressionam juntos). ScrollTab faz
    // wrap, som e SetSelected igual ao vanilla.
    [HarmonyPatch(typeof(UIElement_TabControl), "TickMe")]
    internal static class Patch_UIElement_TabControl_TickMe_TabsP2
    {
        private static System.Reflection.FieldInfo _selField = null;
        private static System.Reflection.FieldInfo _tabsField = null;
        private static System.Reflection.FieldInfo _leftSoundField = null;
        private static System.Reflection.FieldInfo _rightSoundField = null;
        private static System.Reflection.MethodInfo _scrollTabMethod = null;
        private static bool _triedResolve = false;
        private static int _preIndex = -2;
        // Hold-to-repeat OFF for L2/R2 sub-tabs: one physical press = one scroll until release.
        // Shared press-group latch for vanilla InControl + mod Rewired paths.
        private static bool _l2Consumed = false;
        private static bool _r2Consumed = false;
        private static float _lastScrollTime = -999f;
        private static int _lastScrollFrame = -999;

        private static void EnsureResolved()
        {
            try
            {
                if (_triedResolve) return;
                _triedResolve = true;
                Type t = typeof(UIElement_TabControl);
                if (ReferenceEquals(t, null)) return;
                try { _selField = t.GetField("mSelectedIndex", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance); } catch { _selField = null; }
                try { _tabsField = t.GetField("mTabs", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance); } catch { _tabsField = null; }
                try { _leftSoundField = t.GetField("tabLeftSound", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance); } catch { _leftSoundField = null; }
                try { _rightSoundField = t.GetField("tabRightSound", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance); } catch { _rightSoundField = null; }
                try { _scrollTabMethod = t.GetMethod("ScrollTab", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance); } catch { _scrollTabMethod = null; }
            }
            catch { }
        }

        static void Prefix(UIElement_TabControl __instance)
        {
            try
            {
                _preIndex = -2;
                if (ReferenceEquals(__instance, null)) return;
                bool active = false;
                try { active = PlayerRegistry.IsP2Active; } catch { active = false; }
                if (!active) return;
                EnsureResolved();
                if (ReferenceEquals(_selField, null)) return;
                int idx = -2;
                try { idx = (int)_selField.GetValue(__instance); } catch { idx = -2; }
                _preIndex = idx;
            }
            catch { _preIndex = -2; }
        }

        static void Postfix(UIElement_TabControl __instance)
        {
            try
            {
                if (ReferenceEquals(__instance, null)) return;
                int pre = -2;
                try { pre = _preIndex; } catch { pre = -2; }
                try { _preIndex = -2; } catch { }
                if (pre < 0) return;
                bool active = false;
                try { active = PlayerRegistry.IsP2Active; } catch { active = false; }
                if (!active) return;
                // Mesmos early-returns do vanilla: fora de cena ou com back, nao rola.
                try
                {
                    GUITransitional.TransitionStates st = __instance.transitionState;
                    if (st == GUITransitional.TransitionStates.TRANSITION_OUT || st == GUITransitional.TransitionStates.INACTIVE) return;
                }
                catch { }
                EnsureResolved();
                if (ReferenceEquals(_selField, null)) return;
                if (ReferenceEquals(_scrollTabMethod, null)) return;
                int cur = -2;
                try { cur = (int)_selField.GetValue(__instance); } catch { return; }
                // Hold-to-repeat OFF for L2/R2: release <0.3 clears press-group latch.
                // Must run every TickMe, even when vanilla already scrolled, so next press after release can fire.
                try
                {
                    LocalInputSource lisRel = Plugin.P2SourceStatic as LocalInputSource;
                    if (!ReferenceEquals(lisRel, null))
                    {
                        if (lisRel.IsSubTabLeftReleased()) _l2Consumed = false;
                        if (lisRel.IsSubTabRightReleased()) _r2Consumed = false;
                    }
                }
                catch { }
                float now = 0f;
                try { now = Time.realtimeSinceStartup; } catch { now = 0f; }
                bool debounce = false;
                try { debounce = (now - _lastScrollTime) < 0.30f && Time.frameCount != _lastScrollFrame; } catch { debounce = false; }
                if (cur != pre)
                {
                    // Vanilla (InControl) already consumed for this press group. Mark that trigger
                    // as consumed so the mod Rewired latch can't fire again next frame while still held.
                    // Use held (>0.3) not pressed (>0.7) to catch deadband case 0.6 where vanilla fired but mod was still armed.
                    try
                    {
                        LocalInputSource lis2 = Plugin.P2SourceStatic as LocalInputSource;
                        if (!ReferenceEquals(lis2, null))
                        {
                            if (lis2.IsSubTabLeftHeld()) _l2Consumed = true;
                            if (lis2.IsSubTabRightHeld()) _r2Consumed = true;
                            lis2.DisarmSubTabs();
                        }
                        else
                        {
                            try { if (Plugin.P2SourceStatic != null) Plugin.P2SourceStatic.SubTabLeftDown(); } catch { }
                            try { if (Plugin.P2SourceStatic != null) Plugin.P2SourceStatic.SubTabRightDown(); } catch { }
                        }
                    }
                    catch
                    {
                        try { if (Plugin.P2SourceStatic != null) Plugin.P2SourceStatic.SubTabLeftDown(); } catch { }
                        try { if (Plugin.P2SourceStatic != null) Plugin.P2SourceStatic.SubTabRightDown(); } catch { }
                    }
                    try { _lastScrollTime = now; _lastScrollFrame = Time.frameCount; } catch { }
                    return;
                }
                int count = 0;
                try
                {
                    if (!ReferenceEquals(_tabsField, null))
                    {
                        object tabs = _tabsField.GetValue(__instance);
                        System.Collections.IList list = tabs as System.Collections.IList;
                        if (!ReferenceEquals(list, null)) count = list.Count;
                    }
                }
                catch { return; }
                if (count <= 1) return;
                try
                {
                    if (!ReferenceEquals(InputController.instance, null) && InputController.instance.PollInput_MenuBack()) return;
                }
                catch { }
                if (debounce) return;
                // Separate LB/RB (bumpers, edge) from L2/R2 (triggers, hold latch) to apply held latch only to triggers.
                bool wantLB = false;
                bool wantRB = false;
                bool wantL2 = false;
                bool wantR2 = false;
                try { wantLB = P2PausePatch.IsP2TabLeftDown(); } catch { wantLB = false; }
                try { if (!wantLB) wantRB = P2PausePatch.IsP2TabRightDown(); } catch { wantRB = false; }
                try
                {
                    if (!wantLB && !wantRB && Plugin.P2SourceStatic != null && Plugin.P2SourceStatic.SubTabLeftDown()) wantL2 = true;
                }
                catch { }
                try
                {
                    if (!wantLB && !wantRB && !wantL2 && Plugin.P2SourceStatic != null && Plugin.P2SourceStatic.SubTabRightDown()) wantR2 = true;
                }
                catch { }
                // Gate triggers by press-group latch (hold-to-repeat OFF). Bumpers are edge, so not gated.
                if (wantL2 && _l2Consumed) wantL2 = false;
                if (wantR2 && _r2Consumed) wantR2 = false;
                if (wantL2 && debounce) wantL2 = false;
                if (wantR2 && debounce) wantR2 = false;
                bool left = wantLB || wantL2;
                bool right = wantRB || wantR2;
                if (!left && !right) return;
                // Mark this trigger press as consumed for this hold.
                try
                {
                    if (wantL2) _l2Consumed = true;
                    if (wantR2) _r2Consumed = true;
                    // Also disarm LocalInputSource latch for this trigger so next frame can't fire again while still held.
                    LocalInputSource lis3 = Plugin.P2SourceStatic as LocalInputSource;
                    if (!ReferenceEquals(lis3, null))
                    {
                        if (wantL2) lis3.DisarmSubTabLeft();
                        if (wantR2) lis3.DisarmSubTabRight();
                    }
                }
                catch { }
                int delta = left ? -1 : 1;
                int target = cur + delta;
                // Gate do vanilla (trade trava abas): mesma semantica, indice sem wrap.
                try
                {
                    System.Func<int, bool> gate = __instance.CanSelectTab;
                    if (!ReferenceEquals(gate, null) && !gate(target)) return;
                }
                catch { }
                try
                {
                    object sound = null;
                    try
                    {
                        System.Reflection.FieldInfo sf = left ? _leftSoundField : _rightSoundField;
                        if (!ReferenceEquals(sf, null)) sound = sf.GetValue(__instance);
                    }
                    catch { sound = null; }
                    if (ReferenceEquals(sound, null)) sound = SoundController.Sounds.Menu_Next;
                    _scrollTabMethod.Invoke(__instance, new object[] { target, sound });
                    try { _lastScrollTime = Time.realtimeSinceStartup; _lastScrollFrame = Time.frameCount; } catch { }
                }
                catch { }
            }
            catch (Exception ex)
            {
                try { Debug.Log(string.Format("[YonderMultiplayerMod] P2PausePatch TabControl TickMe postfix fail: {0}: {1}", ex.GetType().Name, ex.Message)); } catch { }
            }
        }
    }
}
