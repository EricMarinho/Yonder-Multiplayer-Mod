using System;
using UnityEngine;

namespace YonderMultiplayerMod.Core
{
    /// <summary>
    /// Implementacao local de IInputSource via UnityEngine.Input + reflexao Rewired (sem referencia estatica a Rewired).
    /// P1 (index 0): WASD/setas + Joystick1 (Horizontal/Vertical + Joystick1Button0-19)
    /// P2 (index 1): Joystick2 exclusivo — prioriza ReInput.controllers.Joysticks[1] por reflexao quando nome contem Wireless/axisCount>0,
    /// fallback Unity "Joystick 2 Axis X/Y" + Horizontal2/Vertical2 se existirem; deadzone 0.2, clamp; NUNCA eixo generico Horizontal p/ P2.
    /// Tudo com try/catch e null checks para nao quebrar se eixos/control ausentes. net35 Unity 5.6 CLR2.
    /// </summary>
    public class LocalInputSource : IInputSource
    {
        public int PlayerIndex { get; private set; }

        private readonly string _hAxis;
        private readonly string _vAxis;

        private const float Deadzone = 0.2f;

        public LocalInputSource(int playerIndex)
        {
            PlayerIndex = playerIndex < 0 ? 0 : playerIndex;
            if (PlayerIndex == 0)
            {
                _hAxis = "Horizontal";
                _vAxis = "Vertical";
            }
            else
            {
                _hAxis = "Horizontal2";
                _vAxis = "Vertical2";
            }
        }

        public bool AnyButtonDown()
        {
            try
            {
                TryPollRewiredAnyButton();

                // PadRouter bound: use stable pad mapping (Steam shuffle-proof)
                if (PadRouter.IsBound)
                {
                    if (PlayerIndex == 0)
                    {
                        for (int i = 0; i < 20; i++) { try { if (PadRouter.IsP1ButtonDown(i)) return true; } catch { } }
                        // P1 KB not counted as "any" for join; only pad
                        return false;
                    }
                    else
                    {
                        for (int i = 0; i < 20; i++) { try { if (PadRouter.IsP2ButtonDown(i)) return true; } catch { } }
                        // also axis trigger counts as any for join
                        try
                        {
                            for (int a = 0; a < 4; a++)
                            {
                                float v = PadRouter.GetP2Axis(a);
                                if (!float.IsNaN(v) && Math.Abs(v) > 0.6f) return true;
                            }
                        } catch { }
                        return false;
                    }
                }

                // Unbound pre-join: scan ALL joysticks (Rewired + Unity) so P2-first on either slot still joins
                if (PlayerIndex == 0)
                {
                    for (int i = 0; i < 20; i++)
                    {
                        try
                        {
                            KeyCode kc = (KeyCode)((int)KeyCode.Joystick1Button0 + i);
                            if (Input.GetKeyDown(kc)) return true;
                        }
                        catch { }
                    }
                    return false;
                }
                else
                {
                    // Unity any slot
                    for (int slot = 1; slot <= 4; slot++)
                    {
                        for (int i = 0; i < 20; i++)
                        {
                            try
                            {
                                int base0 = (int)KeyCode.Joystick1Button0 + (slot - 1) * 20;
                                KeyCode kc = (KeyCode)(base0 + i);
                                if (Input.GetKeyDown(kc)) return true;
                            } catch { }
                        }
                    }
                    // Rewired any joystick
                    try
                    {
                        int cnt = 0;
                        try
                        {
                            Type t = Type.GetType("Rewired.ReInput, Rewired_Core");
                            if (!ReferenceEquals(t, null))
                            {
                                var cp = t.GetProperty("controllers");
                                if (!ReferenceEquals(cp, null))
                                {
                                    object co = cp.GetValue(null, null);
                                    if (!ReferenceEquals(co, null))
                                    {
                                        var jsProp = co.GetType().GetProperty("Joysticks");
                                        object js = null;
                                        if (!ReferenceEquals(jsProp, null)) try { js = jsProp.GetValue(co, null); } catch { }
                                        if (!ReferenceEquals(js, null))
                                        {
                                            var cProp = js.GetType().GetProperty("Count");
                                            if (!ReferenceEquals(cProp, null)) { object c = cProp.GetValue(js, null); if (c is int) cnt = (int)c; }
                                        }
                                    }
                                }
                            }
                        } catch { cnt = 0; }
                        for (int ji = 0; ji < cnt; ji++)
                        {
                            for (int b = 0; b < 20; b++)
                            {
                                try { if (TryGetRewiredJoystickIndexButtonDown(ji, b)) return true; } catch { }
                            }
                            // axis trigger also counts as join
                            for (int a = 0; a < 4; a++)
                            {
                                try
                                {
                                    float v = TryGetRewiredJoystickAxis(ji, a);
                                    if (!float.IsNaN(v) && Math.Abs(v) > 0.6f) return true;
                                } catch { }
                            }
                        }
                    } catch { }
                    return false;
                }
            }
            catch (Exception)
            {
                return false;
            }
        }

        public bool TryGetRewiredJoystick1ButtonDown()
        {
            try
            {
                Type t = Type.GetType("Rewired.ReInput, Rewired_Core");
                if (ReferenceEquals(t, null)) return false;
                System.Reflection.PropertyInfo controllersProp = t.GetProperty("controllers");
                if (ReferenceEquals(controllersProp, null)) return false;
                object controllersObj = controllersProp.GetValue(null, null);
                if (ReferenceEquals(controllersObj, null)) return false;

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
                if (ReferenceEquals(joysticks, null)) return false;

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
                if (hasCount && count <= 1) return false;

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
                if (ReferenceEquals(joy2, null)) return false;

                bool valid = false;
                string joyName = "";
                try
                {
                    System.Reflection.PropertyInfo nameProp = joy2.GetType().GetProperty("name");
                    if (!ReferenceEquals(nameProp, null))
                    {
                        object n = nameProp.GetValue(joy2, null);
                        if (n is string) joyName = (string)n;
                    }
                    else
                    {
                        System.Reflection.PropertyInfo hwNameProp = joy2.GetType().GetProperty("hardwareName");
                        if (!ReferenceEquals(hwNameProp, null))
                        {
                            object n = hwNameProp.GetValue(joy2, null);
                            if (n is string) joyName = (string)n;
                        }
                    }
                }
                catch { joyName = ""; }
                try
                {
                    if (!ReferenceEquals(joyName, null) && joyName.IndexOf("Wireless") >= 0) valid = true;
                    if (!ReferenceEquals(joyName, null) && joyName.IndexOf("wireless") >= 0) valid = true;
                }
                catch { }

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
                if (axisCount > 0) valid = true;
                if (!valid)
                {
                    if (hasCount && count >= 2) valid = true;
                    else
                    {
                        if (!ReferenceEquals(joyName, null) && joyName.Length > 0) valid = true;
                    }
                }
                if (!valid) return false;

                for (int i = 0; i < 20; i++)
                {
                    bool down = false;
                    try
                    {
                        System.Reflection.MethodInfo getButtonDown = joy2.GetType().GetMethod("GetButtonDown", new Type[] { typeof(int) });
                        if (!ReferenceEquals(getButtonDown, null))
                        {
                            object r = getButtonDown.Invoke(joy2, new object[] { i });
                            if (r is bool && (bool)r) down = true;
                        }
                    }
                    catch { down = false; }
                    if (down) return true;
                    try
                    {
                        System.Reflection.MethodInfo getButton = joy2.GetType().GetMethod("GetButton", new Type[] { typeof(int) });
                        if (!ReferenceEquals(getButton, null))
                        {
                            object r = getButton.Invoke(joy2, new object[] { i });
                            if (r is bool && (bool)r) down = true;
                        }
                    }
                    catch { }
                    if (down) return true;
                }
                return false;
            }
            catch
            {
                return false;
            }
        }

        private bool TryGetRewiredJoystickIndexButtonDown(int joyIdx, int buttonIndex)
        {
            try
            {
                Type t = Type.GetType("Rewired.ReInput, Rewired_Core");
                if (ReferenceEquals(t, null)) return false;
                System.Reflection.PropertyInfo controllersProp = t.GetProperty("controllers");
                if (ReferenceEquals(controllersProp, null)) return false;
                object controllersObj = controllersProp.GetValue(null, null);
                if (ReferenceEquals(controllersObj, null)) return false;
                object joysticks = null;
                System.Reflection.PropertyInfo joysticksProp = controllersObj.GetType().GetProperty("Joysticks");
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
                if (hasCount && joyIdx >= count) return false;
                if (hasCount && count <= joyIdx) return false;
                object joy = null;
                try { var gi = joysticks.GetType().GetMethod("get_Item", new Type[] { typeof(int) }); if (!ReferenceEquals(gi, null)) joy = gi.Invoke(joysticks, new object[] { joyIdx }); } catch { joy = null; }
                if (ReferenceEquals(joy, null)) try { var gj = controllersObj.GetType().GetMethod("GetJoystick", new Type[] { typeof(int) }); if (!ReferenceEquals(gj, null)) joy = gj.Invoke(controllersObj, new object[] { joyIdx }); } catch { joy = null; }
                if (ReferenceEquals(joy, null)) return false;
                try
                {
                    var gbd = joy.GetType().GetMethod("GetButtonDown", new Type[] { typeof(int) });
                    if (!ReferenceEquals(gbd, null)) { object r = gbd.Invoke(joy, new object[] { buttonIndex }); if (r is bool && (bool)r) return true; }
                }
                catch { }
                return false;
            }
            catch { return false; }
        }

        public float MoveX()
        {
            try
            {
                if (PadRouter.IsBound)
                {
                    if (PlayerIndex == 0) return PadRouter.GetP1MoveX();
                    else return PadRouter.GetP2MoveX();
                }
                if (PlayerIndex == 0)
                {
                    // Pad-1 exclusivo: joystick[0] bruto + teclado.
                    // NUNCA a action de player ("MoveX") — ela agrega os dois pads
                    // (playerCount=1) — e NUNCA o eixo Unity generico ("Horizontal",
                    // joyNum 0 = todos os joysticks), que tambem misturava o P2 no P1.
                    float rw0 = TryGetRewiredJoystickAxis(0, 0);
                    if (!float.IsNaN(rw0) && Math.Abs(rw0) > 0.001f) return ApplyDeadzoneClamp(rw0);

                    float kb = 0f;
                    try
                    {
                        if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) kb -= 1f;
                        if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) kb += 1f;
                    }
                    catch { }
                    return ApplyDeadzoneClamp(kb);
                }
                else
                {
                    float joy = TryGetRewiredJoystick2Axis(0);
                    if (!float.IsNaN(joy) && Math.Abs(joy) > 0.001f)
                    {
                        float c = ApplyDeadzoneClamp(joy);
                        if (Math.Abs(c) > 0.001f) return c;
                        // se deadzone zerou, continua para fallback mas ja consumiu joystick
                        // retorna 0 se joystick presente mas dentro deadzone — nao cair para fallback que poderia pegar P1
                        // Contudo se Joystick2 existe, devemos respeitar seu zero, entao retorna 0
                        // Checa se joystick foi considerado valido (nome Wireless ou axisCount>0) — TryGetRewiredJoystick2Axis so retorna valor se valido
                        return 0f;
                    }

                    float a = 0f;
                    // Fallback 1: "Joystick 2 Axis X" (Unity naming com espaco)
                    try { a = Input.GetAxis("Joystick 2 Axis X"); } catch { a = 0f; }
                    if (Math.Abs(a) > 0.001f)
                    {
                        float c = ApplyDeadzoneClamp(a);
                        if (Math.Abs(c) > 0.001f) return c;
                        if (IsAxisConfigured("Joystick 2 Axis X")) return 0f;
                    }
                    // Fallback 2: Horizontal2
                    try { a = Input.GetAxis(_hAxis); } catch { a = 0f; }
                    if (Math.Abs(a) > 0.001f)
                    {
                        float c = ApplyDeadzoneClamp(a);
                        if (Math.Abs(c) > 0.001f) return c;
                        if (IsAxisConfigured(_hAxis)) return 0f;
                    }
                    // Fallback 3: Horizontal_P2
                    try { a = Input.GetAxis("Horizontal_P2"); } catch { a = 0f; }
                    if (Math.Abs(a) > 0.001f)
                    {
                        float c = ApplyDeadzoneClamp(a);
                        if (Math.Abs(c) > 0.001f) return c;
                        if (IsAxisConfigured("Horizontal_P2")) return 0f;
                    }
                    // Fallback 4: "Joystick 2 Axis X" alternativo sem espaco extra ou via KeyCode axis
                    try { a = Input.GetAxis("Joystick2 Axis X"); } catch { a = 0f; }
                    if (Math.Abs(a) > 0.001f) return ApplyDeadzoneClamp(a);

                    return 0f;
                }
            }
            catch
            {
                return 0f;
            }
        }

        public float MoveY()
        {
            try
            {
                if (PadRouter.IsBound)
                {
                    if (PlayerIndex == 0) return PadRouter.GetP1MoveY();
                    else return PadRouter.GetP2MoveY();
                }
                if (PlayerIndex == 0)
                {
                    // Pad-1 exclusivo (ver MoveX): sem action agregada, sem eixo Unity generico.
                    float rw0 = TryGetRewiredJoystickAxis(0, 1);
                    if (!float.IsNaN(rw0) && Math.Abs(rw0) > 0.001f) return ApplyDeadzoneClamp(rw0);

                    float kb = 0f;
                    try
                    {
                        if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) kb -= 1f;
                        if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) kb += 1f;
                    }
                    catch { }
                    return ApplyDeadzoneClamp(kb);
                }
                else
                {
                    float joy = TryGetRewiredJoystick2Axis(1);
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
                        if (IsAxisConfigured("Joystick 2 Axis Y")) return 0f;
                    }
                    try { a = Input.GetAxis(_vAxis); } catch { a = 0f; }
                    if (Math.Abs(a) > 0.001f)
                    {
                        float c = ApplyDeadzoneClamp(a);
                        if (Math.Abs(c) > 0.001f) return c;
                        if (IsAxisConfigured(_vAxis)) return 0f;
                    }
                    try { a = Input.GetAxis("Vertical_P2"); } catch { a = 0f; }
                    if (Math.Abs(a) > 0.001f)
                    {
                        float c = ApplyDeadzoneClamp(a);
                        if (Math.Abs(c) > 0.001f) return c;
                        if (IsAxisConfigured("Vertical_P2")) return 0f;
                    }
                    try { a = Input.GetAxis("Joystick2 Axis Y"); } catch { a = 0f; }
                    if (Math.Abs(a) > 0.001f) return ApplyDeadzoneClamp(a);

                    return 0f;
                }
            }
            catch
            {
                return 0f;
            }
        }

        public float CameraX()
        {
            try
            {
                if (PlayerIndex == 0) return 0f;
                if (PadRouter.IsBound)
                {
                    float v = PadRouter.GetP2Axis(2);
                    if (!float.IsNaN(v) && Math.Abs(v) > 0.001f) { float c = ApplyDeadzoneClamp(v); if (Math.Abs(c) > 0.001f) return c; return 0f; }
                    return 0f;
                }
                float joy = TryGetRewiredJoystick2Axis(2);
                if (!float.IsNaN(joy) && Math.Abs(joy) > 0.001f)
                {
                    float c = ApplyDeadzoneClamp(joy);
                    if (Math.Abs(c) > 0.001f) return c;
                    return 0f;
                }
                float a = 0f;
                try { a = Input.GetAxis("Joystick 2 Axis 3"); } catch { a = 0f; }
                if (Math.Abs(a) > 0.001f)
                {
                    float c = ApplyDeadzoneClamp(a);
                    if (Math.Abs(c) > 0.001f) return c;
                    if (IsAxisConfigured("Joystick 2 Axis 3")) return 0f;
                }
                try { a = Input.GetAxis("Horizontal2_R"); } catch { a = 0f; }
                if (Math.Abs(a) > 0.001f)
                {
                    float c = ApplyDeadzoneClamp(a);
                    if (Math.Abs(c) > 0.001f) return c;
                    if (IsAxisConfigured("Horizontal2_R")) return 0f;
                }
                return 0f;
            }
            catch
            {
                return 0f;
            }
        }

        public float CameraY()
        {
            try
            {
                if (PlayerIndex == 0) return 0f;
                if (PadRouter.IsBound)
                {
                    float v = PadRouter.GetP2Axis(3);
                    if (!float.IsNaN(v) && Math.Abs(v) > 0.001f) { float c = ApplyDeadzoneClamp(v); if (Math.Abs(c) > 0.001f) return c; return 0f; }
                    return 0f;
                }
                float joy = TryGetRewiredJoystick2Axis(3);
                if (!float.IsNaN(joy) && Math.Abs(joy) > 0.001f)
                {
                    float c = ApplyDeadzoneClamp(joy);
                    if (Math.Abs(c) > 0.001f) return c;
                    return 0f;
                }
                float a = 0f;
                try { a = Input.GetAxis("Joystick 2 Axis 4"); } catch { a = 0f; }
                if (Math.Abs(a) > 0.001f)
                {
                    float c = ApplyDeadzoneClamp(a);
                    if (Math.Abs(c) > 0.001f) return c;
                    if (IsAxisConfigured("Joystick 2 Axis 4")) return 0f;
                }
                try { a = Input.GetAxis("Vertical2_R"); } catch { a = 0f; }
                if (Math.Abs(a) > 0.001f)
                {
                    float c = ApplyDeadzoneClamp(a);
                    if (Math.Abs(c) > 0.001f) return c;
                    if (IsAxisConfigured("Vertical2_R")) return 0f;
                }
                return 0f;
            }
            catch
            {
                return 0f;
            }
        }

        private bool TryGetRewiredJoystick2ButtonDown(int buttonIndex)
        {
            try
            {
                Type t = Type.GetType("Rewired.ReInput, Rewired_Core");
                if (ReferenceEquals(t, null)) return false;
                System.Reflection.PropertyInfo controllersProp = t.GetProperty("controllers");
                if (ReferenceEquals(controllersProp, null)) return false;
                object controllersObj = controllersProp.GetValue(null, null);
                if (ReferenceEquals(controllersObj, null)) return false;
                object joysticks = null;
                System.Reflection.PropertyInfo joysticksProp = controllersObj.GetType().GetProperty("Joysticks");
                if (!ReferenceEquals(joysticksProp, null))
                {
                    try { joysticks = joysticksProp.GetValue(controllersObj, null); } catch { joysticks = null; }
                }
                if (ReferenceEquals(joysticks, null))
                {
                    System.Reflection.PropertyInfo p2 = controllersObj.GetType().GetProperty("joysticks");
                    if (!ReferenceEquals(p2, null)) try { joysticks = p2.GetValue(controllersObj, null); } catch { joysticks = null; }
                }
                if (ReferenceEquals(joysticks, null)) return false;
                int count = 0; bool hasCount = false;
                try
                {
                    var cp = joysticks.GetType().GetProperty("Count");
                    if (!ReferenceEquals(cp, null)) { object c = cp.GetValue(joysticks, null); if (c is int) { count = (int)c; hasCount = true; } }
                }
                catch { }
                if (!hasCount)
                {
                    try
                    {
                        var cp2 = joysticks.GetType().GetProperty("count");
                        if (!ReferenceEquals(cp2, null)) { object c = cp2.GetValue(joysticks, null); if (c is int) { count = (int)c; hasCount = true; } }
                    }
                    catch { }
                }
                if (hasCount && count <= 1) return false;
                object joy2 = null;
                try
                {
                    var gi = joysticks.GetType().GetMethod("get_Item", new Type[] { typeof(int) });
                    if (!ReferenceEquals(gi, null)) joy2 = gi.Invoke(joysticks, new object[] { 1 });
                }
                catch { joy2 = null; }
                if (ReferenceEquals(joy2, null))
                {
                    try
                    {
                        var gj = controllersObj.GetType().GetMethod("GetJoystick", new Type[] { typeof(int) });
                        if (!ReferenceEquals(gj, null)) joy2 = gj.Invoke(controllersObj, new object[] { 1 });
                    }
                    catch { joy2 = null; }
                }
                if (ReferenceEquals(joy2, null)) return false;
                bool valid = false; string joyName = "";
                try
                {
                    var np = joy2.GetType().GetProperty("name");
                    if (!ReferenceEquals(np, null)) { object n = np.GetValue(joy2, null); if (n is string) joyName = (string)n; }
                    else { var hp = joy2.GetType().GetProperty("hardwareName"); if (!ReferenceEquals(hp, null)) { object n = hp.GetValue(joy2, null); if (n is string) joyName = (string)n; } }
                }
                catch { joyName = ""; }
                try { if (!ReferenceEquals(joyName, null) && (joyName.IndexOf("Wireless") >= 0 || joyName.IndexOf("wireless") >= 0)) valid = true; } catch { }
                int axisCount = -1;
                try
                {
                    var ac = joy2.GetType().GetProperty("axisCount");
                    if (!ReferenceEquals(ac, null)) { object v = ac.GetValue(joy2, null); if (v is int) axisCount = (int)v; }
                    else { var ac2 = joy2.GetType().GetProperty("AxisCount"); if (!ReferenceEquals(ac2, null)) { object v = ac2.GetValue(joy2, null); if (v is int) axisCount = (int)v; } }
                }
                catch { axisCount = -1; }
                if (axisCount > 0) valid = true;
                if (!valid) { if (hasCount && count >= 2) valid = true; else if (!ReferenceEquals(joyName, null) && joyName.Length > 0) valid = true; }
                if (!valid) return false;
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

        public bool JumpDown()
        {
            try
            {
                if (PadRouter.IsBound)
                {
                    if (PlayerIndex == 0) return PadRouter.IsP1JumpDown();
                    else return PadRouter.IsP2JumpDown();
                }
                if (PlayerIndex == 0)
                {
                    try { if (Input.GetKeyDown(KeyCode.Space)) return true; } catch { }
                    try { if (Input.GetKeyDown(KeyCode.Joystick1Button0)) return true; } catch { }
                    // P0 nunca le o pad 2 (era vazamento: botao A do P2 levantava o P1).
                    return false;
                }
                else
                {
                    // Rewired pad 2 button 0 (Jump) first - best practice when UseRewired true Input.GetKeyDown may not fire
                    try { if (TryGetRewiredJoystick2ButtonDown(0)) return true; } catch { }
                    try { if (Input.GetKeyDown(KeyCode.Joystick2Button0)) return true; } catch { }
                    return false;
                }
            }
            catch { return false; }
        }

        public bool InteractDown()
        {
            try
            {
                if (PadRouter.IsBound)
                {
                    if (PlayerIndex == 0) { if (Input.GetKeyDown(KeyCode.E)) return true; return PadRouter.IsP1ButtonDown(2); }
                    else return PadRouter.IsP2ButtonDown(2);
                }
                if (PlayerIndex == 0)
                {
                    try { if (Input.GetKeyDown(KeyCode.E)) return true; } catch { }
                    try { if (Input.GetKeyDown(KeyCode.Joystick1Button2)) return true; } catch { }
                    return false;
                }
                else
                {
                    try { if (TryGetRewiredJoystick2ButtonDown(2)) return true; } catch { }
                    try { if (Input.GetKeyDown(KeyCode.Joystick2Button2)) return true; } catch { }
                    return false;
                }
            }
            catch { return false; }
        }

        public bool AltInteractDown()
        {
            try
            {
                if (PadRouter.IsBound)
                {
                    if (PlayerIndex == 0) { if (Input.GetKeyDown(KeyCode.Q)) return true; return PadRouter.IsP1ButtonDown(3); }
                    else return PadRouter.IsP2ButtonDown(3);
                }
                if (PlayerIndex == 0)
                {
                    try { if (Input.GetKeyDown(KeyCode.Q)) return true; } catch { }
                    try { if (Input.GetKeyDown(KeyCode.Joystick1Button3)) return true; } catch { }
                    return false;
                }
                else
                {
                    try { if (TryGetRewiredJoystick2ButtonDown(3)) return true; } catch { }
                    try { if (Input.GetKeyDown(KeyCode.Joystick2Button3)) return true; } catch { }
                    return false;
                }
            }
            catch { return false; }
        }

        public bool ToolPrevDown()
        {
            try
            {
                if (PadRouter.IsBound)
                {
                    if (PlayerIndex == 0) return PadRouter.IsP1ButtonDown(4);
                    else return PadRouter.IsP2ButtonDown(4);
                }
                if (PlayerIndex == 0)
                {
                    try { if (Input.GetKeyDown(KeyCode.Joystick1Button4)) return true; } catch { }
                    return false;
                }
                else
                {
                    try { if (TryGetRewiredJoystick2ButtonDown(4)) return true; } catch { }
                    try { if (Input.GetKeyDown(KeyCode.Joystick2Button4)) return true; } catch { }
                    return false;
                }
            }
            catch { return false; }
        }

        public bool InventoryDown()
        {
            try
            {
                // Triangle/Y do pad 2 (botao 3). P1: sempre false (via vanilla).
                // Borda (Down), nao held. Mesma tecla fisica do AltInteract do P2;
                // a prioridade (alt primeiro, senao inventario) mora no chamador
                // (P2InventoryPatch), que e single-caller do trigger.
                if (PadRouter.IsBound) { if (PlayerIndex == 0) return false; return PadRouter.IsP2ButtonDown(3); }
                if (PlayerIndex == 0) return false;
                try { if (TryGetRewiredJoystick2ButtonDown(3)) return true; } catch { }
                try { if (Input.GetKeyDown(KeyCode.Joystick2Button3)) return true; } catch { }
                return false;
            }
            catch { return false; }
        }

        public bool ToolNextDown()
        {
            try
            {
                if (PadRouter.IsBound)
                {
                    if (PlayerIndex == 0) return PadRouter.IsP1ButtonDown(5);
                    else return PadRouter.IsP2ButtonDown(5);
                }
                if (PlayerIndex == 0)
                {
                    try { if (Input.GetKeyDown(KeyCode.Joystick1Button5)) return true; } catch { }
                    return false;
                }
                else
                {
                    try { if (TryGetRewiredJoystick2ButtonDown(5)) return true; } catch { }
                    try { if (Input.GetKeyDown(KeyCode.Joystick2Button5)) return true; } catch { }
                    return false;
                }
            }
            catch { return false; }
        }

        private bool TryGetRewiredJoystick2ButtonHeld(int buttonIndex)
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
                    var gbd = joy2.GetType().GetMethod("GetButton", new Type[] { typeof(int) });
                    if (!ReferenceEquals(gbd, null)) { object r = gbd.Invoke(joy2, new object[] { buttonIndex }); if (r is bool && (bool)r) return true; }
                }
                catch { }
                return false;
            }
            catch { return false; }
        }

        public bool UseToolDown()
        {
            try
            {
                if (PadRouter.IsBound)
                {
                    if (PlayerIndex == 0)
                    {
                        try { if (Input.GetKey(KeyCode.Mouse0)) return true; } catch { }
                        try { if (PadRouter.IsP1ButtonHeld(2)) return true; } catch { }
                        try { if (PadRouter.IsP1ButtonHeld(7)) return true; } catch { }
                        return false;
                    }
                    else
                    {
                        // Y/Triangle (button 3) never places: pickup/inventory only (vanilla parity).
                        // Placement is X-path (AttemptInteraction fallback -> UseSelecedTool).
                        try { if (PadRouter.IsP2ButtonHeld(2)) return true; } catch { }
                        try { if (PadRouter.IsP2ButtonHeld(7)) return true; } catch { }
                        return false;
                    }
                }
                if (PlayerIndex == 0)
                {
                    try { if (Input.GetKey(KeyCode.Mouse0)) return true; } catch { }
                    try { if (Input.GetKey(KeyCode.Joystick1Button2)) return true; } catch { }
                    try { if (Input.GetKey(KeyCode.Joystick1Button7)) return true; } catch { }
                    return false;
                }
                else
                {
                    // Y/Triangle (button 3) never places: pickup/inventory only (vanilla parity).
                    try { if (TryGetRewiredJoystick2ButtonHeld(2)) return true; } catch { }
                    try { if (TryGetRewiredJoystick2ButtonHeld(7)) return true; } catch { }
                    try { if (Input.GetKey(KeyCode.Joystick2Button2)) return true; } catch { }
                    try { if (Input.GetKey(KeyCode.Joystick2Button7)) return true; } catch { }
                    return false;
                }
            }
            catch { return false; }
        }

        private float _prevTeleportAxis = 0f;
        private bool _teleportArmed = true;
        private float _nextTeleportVerboseTime = 0f;
        private float _prevSubTabLAxis = 0f;
        private bool _subTabLArmed = true;
        private float _nextSubTabLVerboseTime = 0f;
        private float _prevSubTabRAxis = 0f;
        private bool _subTabRArmed = true;
        private float _nextSubTabRVerboseTime = 0f;

        public void DisarmSubTabLeft() { try { _subTabLArmed = false; _prevSubTabLAxis = 1f; } catch { } }
        public void DisarmSubTabRight() { try { _subTabRArmed = false; _prevSubTabRAxis = 1f; } catch { } }
        public void DisarmSubTabs() { try { _subTabLArmed = false; _subTabRArmed = false; _prevSubTabLAxis = 1f; _prevSubTabRAxis = 1f; } catch { } }
        public bool IsSubTabLeftHeld() { try { if (PlayerIndex == 0) return false; float cur = float.NaN; bool has = false; bool rew = false; if (PadRouter.IsBound) { cur = PadRouter.GetP2Axis(4); if (!float.IsNaN(cur)) has = true; rew = true; if (!has) { cur = PadRouter.GetP2Axis(8); if (!float.IsNaN(cur)) has = true; rew = true; } if (!has) { int s = PadRouter.P2RewiredIdx + 1; try { cur = Input.GetAxis(string.Format("Joystick {0} Axis 3", s)); has = true; rew = false; } catch { } } } else { cur = TryGetRewiredJoystick2Axis(4); if (!float.IsNaN(cur)) { has = true; rew = true; } else { cur = TryGetRewiredJoystick2Axis(8); if (!float.IsNaN(cur)) { has = true; rew = true; } } if (!has) { try { cur = Input.GetAxis("Joystick 2 Axis 3"); has = true; rew = false; } catch { } } } if (!has || float.IsNaN(cur)) return false; if (rew) return cur > 0.3f; return cur > 0.3f; } catch { return false; } }
        public bool IsSubTabRightHeld() { try { if (PlayerIndex == 0) return false; float cur = float.NaN; bool has = false; bool rew = false; if (PadRouter.IsBound) { cur = PadRouter.GetP2Axis(5); if (!float.IsNaN(cur)) has = true; rew = true; if (!has) { cur = PadRouter.GetP2Axis(9); if (!float.IsNaN(cur)) has = true; rew = true; } if (!has) { int s = PadRouter.P2RewiredIdx + 1; try { cur = Input.GetAxis(string.Format("Joystick {0} Axis 3", s)); has = true; rew = false; } catch { } } } else { cur = TryGetRewiredJoystick2Axis(5); if (!float.IsNaN(cur)) { has = true; rew = true; } else { cur = TryGetRewiredJoystick2Axis(9); if (!float.IsNaN(cur)) { has = true; rew = true; } } if (!has) { try { cur = Input.GetAxis("Joystick 2 Axis 3"); has = true; rew = false; } catch { } } } if (!has || float.IsNaN(cur)) return false; if (rew) return cur > 0.3f; return cur < -0.3f; } catch { return false; } }
        public bool IsSubTabLeftReleased() { try { return !IsSubTabLeftHeld(); } catch { return true; } }
        public bool IsSubTabRightReleased() { try { return !IsSubTabRightHeld(); } catch { return true; } }

        public bool SubTabLeftDown()
        {
            try
            {
                // L2 puro — sem fallback de botao/teclado. Histerese 0.7 press / 0.3 release.
                // Rewired dedicado (0..1, repouso 0): press >0.7. Unity combinado Axis 3
                // (0 repouso, L2 positivo): press > +0.7. P1: sempre false (via vanilla).
                // (Lado R2 reaproveita TeleportDown(), que ja e borda com histerese —
                // latch unico evita teleporte ao fechar o menu segurando R2.)
                if (PlayerIndex == 0) return false;
                float cur = float.NaN;
                bool hasAxis = false;
                bool isRewired = false;
                try
                {
                    if (PadRouter.IsBound)
                    {
                        float rw2 = PadRouter.GetP2Axis(4);
                        if (!float.IsNaN(rw2)) { cur = rw2; hasAxis = true; isRewired = true; }
                        else { rw2 = PadRouter.GetP2Axis(8); if (!float.IsNaN(rw2)) { cur = rw2; hasAxis = true; isRewired = true; } }
                        if (!hasAxis) { try { int slot = PadRouter.P2RewiredIdx + 1; cur = Input.GetAxis(string.Format("Joystick {0} Axis 3", slot)); hasAxis = true; isRewired = false; } catch { } if (float.IsNaN(cur)) hasAxis = false; }
                    }
                    else
                    {
                        float rw2 = TryGetRewiredJoystick2Axis(4);
                        if (!float.IsNaN(rw2)) { cur = rw2; hasAxis = true; isRewired = true; }
                        else
                        {
                            rw2 = TryGetRewiredJoystick2Axis(8);
                            if (!float.IsNaN(rw2)) { cur = rw2; hasAxis = true; isRewired = true; }
                        }
                        if (!hasAxis)
                        {
                            float a2 = float.NaN;
                            try { a2 = Input.GetAxis("Joystick 2 Axis 3"); hasAxis = true; cur = a2; isRewired = false; } catch { }
                            if (float.IsNaN(cur)) hasAxis = false;
                        }
                    }
                }
                catch { hasAxis = false; cur = float.NaN; isRewired = false; }

                if (!hasAxis || float.IsNaN(cur)) return false;

                try
                {
                    bool verbose = false;
                    try { verbose = CoopConfig.VerboseInputLog; } catch { verbose = false; }
                    if (verbose)
                    {
                        float nowV = 0f;
                        try { nowV = Time.realtimeSinceStartup; } catch { nowV = 0f; }
                        if (nowV >= _nextSubTabLVerboseTime)
                        {
                            _nextSubTabLVerboseTime = nowV + 0.5f;
                            try { Debug.Log(string.Format("[YonderMultiplayerMod] SubTabLeftDown P{0} raw={1:F2} src={2} armed={3}", PlayerIndex, cur, isRewired ? "Rewired" : "Unity", _subTabLArmed)); } catch { }
                        }
                    }
                }
                catch { }

                // Histerese diferenciada: Rewired dedicado (0..1 repouso 0) -> press >0.7 / release <0.3
                // Unity combinado Axis 3 (0 repouso, L2 = +1): press > +0.7 / release < +0.3
                bool isPressed = false;
                bool isReleased = false;
                try
                {
                    if (isRewired) { isPressed = cur > 0.7f; isReleased = cur < 0.3f; }
                    else { isPressed = cur > 0.7f; isReleased = cur < 0.3f; }
                }
                catch { isPressed = false; isReleased = false; }

                if (isReleased)
                {
                    _subTabLArmed = true;
                    _prevSubTabLAxis = cur;
                    return false;
                }
                if (isPressed && _subTabLArmed)
                {
                    _subTabLArmed = false;
                    _prevSubTabLAxis = cur;
                    return true;
                }
                _prevSubTabLAxis = cur;
                return false;
            }
            catch { return false; }
        }

        public bool SubTabRightDown()
        {
            try
            {
                // R2 puro — sem fallback de botao/teclado. Histerese 0.7 press / 0.3 release.
                // Rewired dedicado (0..1, repouso 0): press >0.7. Unity combinado Axis 3
                // (0 repouso, R2 negativo): press < -0.7. P1: sempre false (via vanilla).
                // Latch PROPRIO, separado do TeleportDown(): o latch do teleporte e
                // consumido a cada frame no mundo pelo CoopPlayer e pode ficar preso
                // em false (press sem release antes de pausa/menu) — o que quebrava o
                // R2 no menu. Este latch so e lido nos ticks de menu.
                if (PlayerIndex == 0) return false;
                float cur = float.NaN;
                bool hasAxis = false;
                bool isRewired = false;
                try
                {
                    if (PadRouter.IsBound)
                    {
                        float rw2 = PadRouter.GetP2Axis(5);
                        if (!float.IsNaN(rw2)) { cur = rw2; hasAxis = true; isRewired = true; }
                        else { rw2 = PadRouter.GetP2Axis(9); if (!float.IsNaN(rw2)) { cur = rw2; hasAxis = true; isRewired = true; } }
                        if (!hasAxis) { try { int slot = PadRouter.P2RewiredIdx + 1; cur = Input.GetAxis(string.Format("Joystick {0} Axis 3", slot)); hasAxis = true; isRewired = false; } catch { } if (float.IsNaN(cur)) hasAxis = false; }
                    }
                    else
                    {
                        float rw2 = TryGetRewiredJoystick2Axis(5);
                        if (!float.IsNaN(rw2)) { cur = rw2; hasAxis = true; isRewired = true; }
                        else
                        {
                            rw2 = TryGetRewiredJoystick2Axis(9);
                            if (!float.IsNaN(rw2)) { cur = rw2; hasAxis = true; isRewired = true; }
                        }
                        if (!hasAxis)
                        {
                            float a2 = float.NaN;
                            try { a2 = Input.GetAxis("Joystick 2 Axis 3"); hasAxis = true; cur = a2; isRewired = false; } catch { }
                            if (float.IsNaN(cur)) hasAxis = false;
                        }
                    }
                }
                catch { hasAxis = false; cur = float.NaN; isRewired = false; }

                if (!hasAxis || float.IsNaN(cur)) return false;

                try
                {
                    bool verbose = false;
                    try { verbose = CoopConfig.VerboseInputLog; } catch { verbose = false; }
                    if (verbose)
                    {
                        float nowV = 0f;
                        try { nowV = Time.realtimeSinceStartup; } catch { nowV = 0f; }
                        if (nowV >= _nextSubTabRVerboseTime)
                        {
                            _nextSubTabRVerboseTime = nowV + 0.5f;
                            try { Debug.Log(string.Format("[YonderMultiplayerMod] SubTabRightDown P{0} raw={1:F2} src={2} armed={3}", PlayerIndex, cur, isRewired ? "Rewired" : "Unity", _subTabRArmed)); } catch { }
                        }
                    }
                }
                catch { }

                // Histerese diferenciada: Rewired dedicado (0..1 repouso 0) -> press >0.7 / release <0.3
                // Unity combinado Axis 3 (0 repouso, R2 = -1): press < -0.7 / release > -0.3
                bool isPressed = false;
                bool isReleased = false;
                try
                {
                    if (isRewired) { isPressed = cur > 0.7f; isReleased = cur < 0.3f; }
                    else { isPressed = cur < -0.7f; isReleased = cur > -0.3f; }
                }
                catch { isPressed = false; isReleased = false; }

                if (isReleased)
                {
                    _subTabRArmed = true;
                    _prevSubTabRAxis = cur;
                    return false;
                }
                if (isPressed && _subTabRArmed)
                {
                    _subTabRArmed = false;
                    _prevSubTabRAxis = cur;
                    return true;
                }
                _prevSubTabRAxis = cur;
                return false;
            }
            catch { return false; }
        }

        public void LogTriggerDump()
        {
            try
            {
                string dump = "";
                try
                {
                    // Rewired joystick raw axes 0..9
                    for (int ax = 0; ax < 10; ax++)
                    {
                        float v = float.NaN;
                        try
                        {
                            if (PlayerIndex == 0) v = TryGetRewiredJoystick1Axis(ax);
                            else v = TryGetRewiredJoystick2Axis(ax);
                        }
                        catch { v = float.NaN; }
                        string vs = "";
                        try { vs = float.IsNaN(v) ? "NaN" : v.ToString("F2"); } catch { vs = "err"; }
                        try { dump = dump + string.Format(" J{0}A{1}={2}", PlayerIndex, ax, vs); } catch { }
                    }
                }
                catch { }
                try
                {
                    // Unity Input axes 1..10 for this joystick
                    for (int ua = 1; ua <= 10; ua++)
                    {
                        float uv = 0f;
                        bool got = false;
                        try
                        {
                            string an = string.Format("Joystick {0} Axis {1}", PlayerIndex + 1, ua);
                            uv = Input.GetAxis(an);
                            got = true;
                        }
                        catch { got = false; }
                        if (got)
                        {
                            string vs2 = "";
                            try { vs2 = uv.ToString("F2"); } catch { vs2 = "err"; }
                            try { dump = dump + string.Format(" U{0}={1}", ua, vs2); } catch { }
                        }
                    }
                }
                catch { }
                try
                {
                    // Rewired Player actions for triggers
                    string[] names = new string[] { "Right Trigger", "Left Trigger", "Trigger Right", "Trigger Left", "RightTrigger", "R2", "RT" };
                    for (int ni = 0; ni < names.Length; ni++)
                    {
                        float av = float.NaN;
                        try { av = TryGetRewiredAxis(names[ni]); } catch { av = float.NaN; }
                        if (!float.IsNaN(av))
                        {
                            string vs3 = "";
                            try { vs3 = av.ToString("F2"); } catch { vs3 = "err"; }
                            try { dump = dump + string.Format(" PA_{0}={1}", names[ni], vs3); } catch { }
                        }
                    }
                }
                catch { }
                try { Debug.Log(string.Format("[YonderMultiplayerMod] TriggerDump P{0}:{1}", PlayerIndex, dump)); } catch { }
            }
            catch { }
        }

        public void LogButtonDump()
        {
            // Sonda: quais botoes estao SEGURADOS agora (held, nao edge).
            // Uso: segurar DPad-Up do pad 2 + F8 -> log mostra o indice real.
            try
            {
                string dump = "";
                try
                {
                    string heldR = "";
                    for (int b = 0; b < 20; b++)
                    {
                        bool h = false;
                        try { h = RewiredJoystickButton(PlayerIndex, b, true); } catch { h = false; }
                        if (h) { try { heldR = heldR + b.ToString() + ","; } catch { } }
                    }
                    try { dump = dump + " RWheld=[" + heldR + "]"; } catch { }
                }
                catch { }
                try
                {
                    string heldU = "";
                    for (int b = 0; b < 20; b++)
                    {
                        bool h = false;
                        try
                        {
                            KeyCode kc = (KeyCode)((int)(PlayerIndex == 0 ? KeyCode.Joystick1Button0 : KeyCode.Joystick2Button0) + b);
                            h = Input.GetKey(kc);
                        }
                        catch { h = false; }
                        if (h) { try { heldU = heldU + b.ToString() + ","; } catch { } }
                    }
                    try { dump = dump + " Uheld=[" + heldU + "]"; } catch { }
                }
                catch { }
                try
                {
                    for (int ua = 1; ua <= 10; ua++)
                    {
                        float uv = 0f;
                        bool got = false;
                        try
                        {
                            string an = string.Format("Joystick {0} Axis {1}", PlayerIndex + 1, ua);
                            uv = Input.GetAxis(an);
                            got = true;
                        }
                        catch { got = false; }
                        if (got && Math.Abs(uv) > 0.05f)
                        {
                            string vs = "";
                            try { vs = uv.ToString("F2"); } catch { vs = "err"; }
                            try { dump = dump + string.Format(" U{0}={1}", ua, vs); } catch { }
                        }
                    }
                }
                catch { }
                try { Debug.Log(string.Format("[YonderMultiplayerMod] ButtonDump P{0}:{1}", PlayerIndex, dump)); } catch { }
            }
            catch { }
        }

        private bool RewiredJoystickButton(int joyIdx, int buttonIndex, bool held)
        {
            try
            {
                Type t = Type.GetType("Rewired.ReInput, Rewired_Core");
                if (ReferenceEquals(t, null)) return false;
                System.Reflection.PropertyInfo controllersProp = t.GetProperty("controllers");
                if (ReferenceEquals(controllersProp, null)) return false;
                object controllersObj = controllersProp.GetValue(null, null);
                if (ReferenceEquals(controllersObj, null)) return false;
                object joysticks = null;
                System.Reflection.PropertyInfo joysticksProp = controllersObj.GetType().GetProperty("Joysticks");
                if (!ReferenceEquals(joysticksProp, null))
                {
                    try { joysticks = joysticksProp.GetValue(controllersObj, null); } catch { joysticks = null; }
                }
                if (ReferenceEquals(joysticks, null)) return false;
                int count = 0;
                bool hasCount = false;
                try
                {
                    var cp = joysticks.GetType().GetProperty("Count");
                    if (!ReferenceEquals(cp, null)) { object c = cp.GetValue(joysticks, null); if (c is int) { count = (int)c; hasCount = true; } }
                }
                catch { }
                if (hasCount && joyIdx >= count) return false;
                object joy = null;
                try
                {
                    var gi = joysticks.GetType().GetMethod("get_Item", new Type[] { typeof(int) });
                    if (!ReferenceEquals(gi, null)) joy = gi.Invoke(joysticks, new object[] { joyIdx });
                }
                catch { joy = null; }
                if (ReferenceEquals(joy, null)) return false;
                try
                {
                    var gm = joy.GetType().GetMethod(held ? "GetButton" : "GetButtonDown", new Type[] { typeof(int) });
                    if (!ReferenceEquals(gm, null)) { object r = gm.Invoke(joy, new object[] { buttonIndex }); if (r is bool && (bool)r) return true; }
                }
                catch { }
                return false;
            }
            catch { return false; }
        }

        public bool PauseDown()
        {
            try
            {
                if (PadRouter.IsBound)
                {
                    if (PlayerIndex == 0)
                    {
                        try { if (Input.GetKeyDown(KeyCode.Escape)) return true; } catch { }
                        try { if (PadRouter.IsP1ButtonDown(7)) return true; } catch { }
                        try { if (PadRouter.IsP1ButtonDown(9)) return true; } catch { }
                        return false;
                    }
                    else
                    {
                        try { if (PadRouter.IsP2ButtonDown(7)) return true; } catch { }
                        try { if (PadRouter.IsP2ButtonDown(9)) return true; } catch { }
                        return false;
                    }
                }
                if (PlayerIndex == 0)
                {
                    try { if (Input.GetKeyDown(KeyCode.Escape)) return true; } catch { }
                    try { if (TryGetRewiredJoystickIndexButtonDown(0, 7)) return true; } catch { }
                    try { if (TryGetRewiredJoystickIndexButtonDown(0, 9)) return true; } catch { }
                    try { if (Input.GetKeyDown(KeyCode.Joystick1Button7)) return true; } catch { }
                    try { if (Input.GetKeyDown(KeyCode.Joystick1Button9)) return true; } catch { }
                    return false;
                }
                else
                {
                    try { if (TryGetRewiredJoystick2ButtonDown(7)) return true; } catch { }
                    try { if (TryGetRewiredJoystick2ButtonDown(9)) return true; } catch { }
                    try { if (Input.GetKeyDown(KeyCode.Joystick2Button7)) return true; } catch { }
                    try { if (Input.GetKeyDown(KeyCode.Joystick2Button9)) return true; } catch { }
                    return false;
                }
            }
            catch { return false; }
        }

        public bool MenuBackDown()
        {
            try
            {
                if (PadRouter.IsBound)
                {
                    if (PlayerIndex == 0)
                    {
                        try { if (Input.GetKeyDown(KeyCode.Escape)) return true; } catch { }
                        try { if (PadRouter.IsP1ButtonDown(1)) return true; } catch { }
                        return false;
                    }
                    else
                    {
                        try { if (PadRouter.IsP2ButtonDown(1)) return true; } catch { }
                        return false;
                    }
                }
                if (PlayerIndex == 0)
                {
                    try { if (Input.GetKeyDown(KeyCode.Escape)) return true; } catch { }
                    try { if (TryGetRewiredJoystickIndexButtonDown(0, 1)) return true; } catch { }
                    try { if (Input.GetKeyDown(KeyCode.Joystick1Button1)) return true; } catch { }
                    return false;
                }
                else
                {
                    try { if (TryGetRewiredJoystick2ButtonDown(1)) return true; } catch { }
                    try { if (Input.GetKeyDown(KeyCode.Joystick2Button1)) return true; } catch { }
                    return false;
                }
            }
            catch { return false; }
        }

        private bool _prevCompassHatUp = false;

        public bool CompassDown()
        {
            try
            {
                // DPad-Up do pad 2: botao 11 + hat Y (edge, nao held).
                // Botao 4 (L1/LB) reservado para ToolPrev — nao pode abrir bussola,
                // senao todo L1 do P2 em mundo aberto abre bussola em vez de trocar ferramenta.
                // Rewired player action nao existe p/ P2 (playerCount=1), entao
                // eh o unico caminho. Edge (Down), nao held.
                if (PadRouter.IsBound)
                {
                    if (PlayerIndex == 0) { try { if (TryGetRewiredPlayerActionDown(0, "Compass")) return true; } catch { } return false; }
                    try { if (PadRouter.IsP2ButtonDown(11)) return true; } catch { }
                    try { if (GetRewiredJoystick2HatY() > 0.5f) { bool hatUp = true; bool edge = hatUp && !_prevCompassHatUp; try { _prevCompassHatUp = hatUp; } catch { } if (edge) return true; } else { try { _prevCompassHatUp = false; } catch { } } } catch { }
                    return false;
                }
                if (PlayerIndex == 0)
                {
                    try { if (TryGetRewiredPlayerActionDown(0, "Compass")) return true; } catch { }
                    return false;
                }
                try { if (TryGetRewiredJoystick2ButtonDown(11)) return true; } catch { }
                try { if (Input.GetKeyDown(KeyCode.Joystick2Button11)) return true; } catch { }
                try
                {
                    bool hatUp = false;
                    try { hatUp = GetRewiredJoystick2HatY() > 0.5f; } catch { hatUp = false; }
                    bool edge = hatUp && !_prevCompassHatUp;
                    try { _prevCompassHatUp = hatUp; } catch { }
                    if (edge) return true;
                }
                catch { }
                return false;
            }
            catch { return false; }
        }

        public bool MapDown()
        {
            try
            {
                // DPad-Down do pad 2 em NIVEL (held), nao borda: a borda e feita
                // pelo chamador (P2MapPatch), que e single-caller do trigger, e os
                // prefixos de poll usam nivel p/ supressao de leak sem consumir estado.
                if (PadRouter.IsBound) { if (PlayerIndex == 0) return false; try { if (PadRouter.IsP2ButtonHeld(13)) return true; } catch { } try { float hy = GetRewiredJoystick2HatY(); if (!float.IsNaN(hy) && hy < -0.5f) return true; } catch { } return false; }
                if (PlayerIndex == 0) return false;
                try { if (TryGetRewiredJoystick2ButtonHeld(13)) return true; } catch { }
                try { if (Input.GetKey(KeyCode.Joystick2Button13)) return true; } catch { }
                try
                {
                    float hy = GetRewiredJoystick2HatY();
                    if (!float.IsNaN(hy) && hy < -0.5f) return true;
                }
                catch { }
                return false;
            }
            catch { return false; }
        }

        private float GetRewiredJoystick2HatY()
        {
            try
            {
                // PadRouter bound: use live P2 idx (Steam reorder-proof)
                int targetIdx = 1;
                try
                {
                    if (PadRouter.IsBound)
                    {
                        // resolve via PadRouter to handle swap/invert case
                        // Use reflection to get live idx without exposing internal: query PadRouter Dump? Instead reuse logic by checking P2 idx
                        int stored = PadRouter.P2RewiredIdx;
                        // Re-resolve via internal method by calling PadRouter GetP2Axis dummy? Simpler: try stored idx with fallback scanning for hat
                        // We'll attempt to find joystick with most hats or use P2's live idx via reflection helper
                        // Direct: if PadRouter bound, brute force search for joystick that has hatCount>0 and matches P2 name/id
                        // For now try P2 idx directly with fallback scan
                        if (stored >= 0) targetIdx = stored;
                        // validate stored still exists and has hat, else scan all for hat
                        Type tTmp = Type.GetType("Rewired.ReInput, Rewired_Core");
                        if (!ReferenceEquals(tTmp, null))
                        {
                            var cpTmp = tTmp.GetProperty("controllers");
                            if (!ReferenceEquals(cpTmp, null))
                            {
                                object coTmp = cpTmp.GetValue(null, null);
                                if (!ReferenceEquals(coTmp, null))
                                {
                                    var jsPropTmp = coTmp.GetType().GetProperty("Joysticks");
                                    object jsTmp = null;
                                    if (!ReferenceEquals(jsPropTmp, null)) try { jsTmp = jsPropTmp.GetValue(coTmp, null); } catch { }
                                    if (!ReferenceEquals(jsTmp, null))
                                    {
                                        int cntTmp = 0;
                                        try { var cProp = jsTmp.GetType().GetProperty("Count"); if (!ReferenceEquals(cProp, null)) { object c = cProp.GetValue(jsTmp, null); if (c is int) cntTmp = (int)c; } } catch { }
                                        // if targetIdx out of range or no hat, scan for any with hatCount>0
                                        bool needScan = false;
                                        if (targetIdx < 0 || targetIdx >= cntTmp) needScan = true;
                                        else
                                        {
                                            try
                                            {
                                                var giTmp = jsTmp.GetType().GetMethod("get_Item", new Type[] { typeof(int) });
                                                object jTmp = null;
                                                if (!ReferenceEquals(giTmp, null)) jTmp = giTmp.Invoke(jsTmp, new object[] { targetIdx });
                                                int hc = 0;
                                                if (!ReferenceEquals(jTmp, null))
                                                {
                                                    var hcProp = jTmp.GetType().GetProperty("hatCount");
                                                    if (ReferenceEquals(hcProp, null)) hcProp = jTmp.GetType().GetProperty("HatCount");
                                                    if (!ReferenceEquals(hcProp, null)) { object v = hcProp.GetValue(jTmp, null); if (v is int) hc = (int)v; }
                                                }
                                                if (hc <= 0) needScan = true;
                                            } catch { needScan = true; }
                                        }
                                        if (needScan)
                                        {
                                            for (int hi = 0; hi < cntTmp; hi++)
                                            {
                                                try
                                                {
                                                    var gi2 = jsTmp.GetType().GetMethod("get_Item", new Type[] { typeof(int) });
                                                    object j2 = null;
                                                    if (!ReferenceEquals(gi2, null)) j2 = gi2.Invoke(jsTmp, new object[] { hi });
                                                    if (ReferenceEquals(j2, null)) continue;
                                                    var hc2 = j2.GetType().GetProperty("hatCount");
                                                    if (ReferenceEquals(hc2, null)) hc2 = j2.GetType().GetProperty("HatCount");
                                                    if (ReferenceEquals(hc2, null)) continue;
                                                    object v2 = hc2.GetValue(j2, null);
                                                    int hcVal = 0;
                                                    if (v2 is int) hcVal = (int)v2;
                                                    if (hcVal > 0) { targetIdx = hi; break; }
                                                } catch { }
                                            }
                                        }
                                    }
                                }
                            }
                        }
                    }
                } catch { targetIdx = 1; }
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
                if (ReferenceEquals(joysticks, null)) return float.NaN;
                int count = 0;
                bool hasCount = false;
                try
                {
                    var cp = joysticks.GetType().GetProperty("Count");
                    if (!ReferenceEquals(cp, null)) { object c = cp.GetValue(joysticks, null); if (c is int) { count = (int)c; hasCount = true; } }
                }
                catch { }
                if (hasCount && targetIdx >= count) return float.NaN;
                if (hasCount && count <= targetIdx) return float.NaN;
                object joy2 = null;
                try
                {
                    var gi = joysticks.GetType().GetMethod("get_Item", new Type[] { typeof(int) });
                    if (!ReferenceEquals(gi, null)) joy2 = gi.Invoke(joysticks, new object[] { targetIdx });
                }
                catch { joy2 = null; }
                if (ReferenceEquals(joy2, null)) return float.NaN;
                int hatCount = 0;
                try
                {
                    var hc = joy2.GetType().GetProperty("hatCount");
                    if (ReferenceEquals(hc, null)) hc = joy2.GetType().GetProperty("HatCount");
                    if (!ReferenceEquals(hc, null)) { object v = hc.GetValue(joy2, null); if (v is int) hatCount = (int)v; }
                }
                catch { hatCount = 0; }
                if (hatCount <= 0) return float.NaN;
                object hatVal = null;
                try
                {
                    var ghv = joy2.GetType().GetMethod("GetHatValue", new Type[] { typeof(int) });
                    if (!ReferenceEquals(ghv, null)) hatVal = ghv.Invoke(joy2, new object[] { 0 });
                }
                catch { hatVal = null; }
                if (ReferenceEquals(hatVal, null)) return float.NaN;
                if (hatVal is Vector2) return ((Vector2)hatVal).y;
                try
                {
                    var py = hatVal.GetType().GetProperty("y");
                    if (ReferenceEquals(py, null)) py = hatVal.GetType().GetProperty("Y");
                    if (!ReferenceEquals(py, null))
                    {
                        object vy = py.GetValue(hatVal, null);
                        if (vy is float) return (float)vy;
                        if (vy is int) return (float)(int)vy;
                    }
                }
                catch { }
                return float.NaN;
            }
            catch { return float.NaN; }
        }

        private bool TryGetRewiredPlayerActionDown(int playerId, string actionName)
        {
            try
            {
                if (!RewiredHasPlayer(playerId)) return false;
                Type t = Type.GetType("Rewired.ReInput, Rewired_Core");
                if (ReferenceEquals(t, null)) return false;
                System.Reflection.PropertyInfo playersProp = t.GetProperty("players");
                if (ReferenceEquals(playersProp, null)) return false;
                object playersObj = playersProp.GetValue(null, null);
                if (ReferenceEquals(playersObj, null)) return false;
                object player = null;
                try
                {
                    System.Reflection.MethodInfo getPlayer = playersObj.GetType().GetMethod("GetPlayer", new Type[] { typeof(int) });
                    if (ReferenceEquals(getPlayer, null)) return false;
                    player = getPlayer.Invoke(playersObj, new object[] { playerId });
                }
                catch { return false; }
                if (ReferenceEquals(player, null)) return false;
                try
                {
                    System.Reflection.MethodInfo getBtnDown = player.GetType().GetMethod("GetButtonDown", new Type[] { typeof(string) });
                    if (!ReferenceEquals(getBtnDown, null))
                    {
                        object r = getBtnDown.Invoke(player, new object[] { actionName });
                        if (r is bool && (bool)r) return true;
                    }
                }
                catch { }
                return false;
            }
            catch { return false; }
        }

        public bool TeleportDown()
        {
            try
            {
                // R2 puro — sem fallback T/Button. Histerese 0.7 press / 0.3 release.
                // Rewired dedicado (0..1, repouso 0): press >0.7. Unity combinado Axis 3 (0 repouso, R2 negativo): press < -0.7.
                float cur = float.NaN;
                bool hasAxis = false;
                bool isRewired = false;
                try
                {
                    if (PadRouter.IsBound)
                    {
                        float rw = float.NaN;
                        if (PlayerIndex == 0) { rw = PadRouter.GetP1Axis(5); if (float.IsNaN(rw)) rw = PadRouter.GetP1Axis(9); }
                        else { rw = PadRouter.GetP2Axis(5); if (float.IsNaN(rw)) rw = PadRouter.GetP2Axis(9); }
                        if (!float.IsNaN(rw)) { cur = rw; hasAxis = true; isRewired = true; }
                        else
                        {
                            // fallback Unity slot correlated to bound index
                            int slot = 0;
                            try { slot = (PlayerIndex == 0 ? PadRouter.P1RewiredIdx : PadRouter.P2RewiredIdx) + 1; } catch { slot = PlayerIndex + 1; }
                            try { float a = Input.GetAxis(string.Format("Joystick {0} Axis 3", slot)); cur = a; hasAxis = true; isRewired = false; } catch { }
                            if (float.IsNaN(cur)) hasAxis = false;
                        }
                    }
                    else if (PlayerIndex == 0)
                    {
                        float rw = TryGetRewiredJoystick1Axis(5);
                        if (!float.IsNaN(rw)) { cur = rw; hasAxis = true; isRewired = true; }
                        else
                        {
                            rw = TryGetRewiredJoystick1Axis(9);
                            if (!float.IsNaN(rw)) { cur = rw; hasAxis = true; isRewired = true; }
                        }
                        if (!hasAxis)
                        {
                            float a = float.NaN;
                            try { a = Input.GetAxis("Joystick 1 Axis 3"); hasAxis = true; cur = a; isRewired = false; } catch { }
                            if (!hasAxis || float.IsNaN(cur))
                            {
                                try { a = Input.GetAxis("Joystick 1 Axis 9"); hasAxis = true; cur = a; isRewired = false; } catch { }
                            }
                            if (float.IsNaN(cur)) hasAxis = false;
                        }
                    }
                    else
                    {
                        float rw2 = TryGetRewiredJoystick2Axis(5);
                        if (!float.IsNaN(rw2)) { cur = rw2; hasAxis = true; isRewired = true; }
                        else
                        {
                            rw2 = TryGetRewiredJoystick2Axis(9);
                            if (!float.IsNaN(rw2)) { cur = rw2; hasAxis = true; isRewired = true; }
                        }
                        if (!hasAxis)
                        {
                            float a2 = float.NaN;
                            try { a2 = Input.GetAxis("Joystick 2 Axis 3"); hasAxis = true; cur = a2; isRewired = false; } catch { }
                            if (!hasAxis || float.IsNaN(cur))
                            {
                                try { a2 = Input.GetAxis("Joystick 2 Axis 9"); hasAxis = true; cur = a2; isRewired = false; } catch { }
                            }
                            if (float.IsNaN(cur)) hasAxis = false;
                        }
                    }
                }
                catch { hasAxis = false; cur = float.NaN; isRewired = false; }

                if (!hasAxis || float.IsNaN(cur))
                {
                    // sem eixo detectado — não há fallback de botão/T por pedido do usuário
                    return false;
                }

                // Verbose opcional para calibrar repouso -1 vs 0
                try
                {
                    bool verbose = false;
                    try { verbose = CoopConfig.VerboseInputLog; } catch { verbose = false; }
                    if (verbose)
                    {
                        float nowV = 0f;
                        try { nowV = Time.realtimeSinceStartup; } catch { nowV = 0f; }
                        if (nowV >= _nextTeleportVerboseTime)
                        {
                            _nextTeleportVerboseTime = nowV + 0.5f;
                            try { Debug.Log(string.Format("[YonderMultiplayerMod] TeleportDown P{0} raw={1:F2} src={2} armed={3}", PlayerIndex, cur, isRewired ? "Rewired" : "Unity", _teleportArmed)); } catch { }
                        }
                    }
                }
                catch { }

                // Histerese diferenciada: Rewired dedicado (0..1 repouso 0) -> press >0.7 / release <0.3
                // Unity combinado Axis 3 (0 repouso, R2 = -1): press < -0.7 / release > -0.3
                bool isPressed = false;
                bool isReleased = false;
                try
                {
                    if (isRewired) { isPressed = cur > 0.7f; isReleased = cur < 0.3f; }
                    else { isPressed = cur < -0.7f; isReleased = cur > -0.3f; }
                }
                catch { isPressed = false; isReleased = false; }

                if (isReleased)
                {
                    _teleportArmed = true;
                    _prevTeleportAxis = cur;
                    return false;
                }
                if (isPressed && _teleportArmed)
                {
                    _teleportArmed = false;
                    _prevTeleportAxis = cur;
                    return true;
                }
                _prevTeleportAxis = cur;
                return false;
            }
            catch { return false; }
        }

        private float TryGetRewiredJoystick1Axis(int axisIndex)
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
                if (hasCount && count <= 0) return float.NaN;
                object joy1 = null;
                try
                {
                    System.Reflection.MethodInfo getItem = joysticks.GetType().GetMethod("get_Item", new Type[] { typeof(int) });
                    if (!ReferenceEquals(getItem, null))
                    {
                        joy1 = getItem.Invoke(joysticks, new object[] { 0 });
                    }
                }
                catch { joy1 = null; }
                if (ReferenceEquals(joy1, null))
                {
                    try
                    {
                        System.Reflection.MethodInfo getJoystick = controllersObj.GetType().GetMethod("GetJoystick", new Type[] { typeof(int) });
                        if (!ReferenceEquals(getJoystick, null))
                        {
                            joy1 = getJoystick.Invoke(controllersObj, new object[] { 0 });
                        }
                    }
                    catch { joy1 = null; }
                }
                if (ReferenceEquals(joy1, null)) return float.NaN;
                int axisCount = -1;
                try
                {
                    System.Reflection.PropertyInfo acProp = joy1.GetType().GetProperty("axisCount");
                    if (!ReferenceEquals(acProp, null))
                    {
                        object ac = acProp.GetValue(joy1, null);
                        if (ac is int) axisCount = (int)ac;
                    }
                    else
                    {
                        System.Reflection.PropertyInfo acProp2 = joy1.GetType().GetProperty("AxisCount");
                        if (!ReferenceEquals(acProp2, null))
                        {
                            object ac = acProp2.GetValue(joy1, null);
                            if (ac is int) axisCount = (int)ac;
                        }
                    }
                }
                catch { axisCount = -1; }
                if (axisCount != -1 && axisIndex >= axisCount) return float.NaN;
                float val = float.NaN;
                try
                {
                    System.Reflection.MethodInfo getAxis = joy1.GetType().GetMethod("GetAxis", new Type[] { typeof(int) });
                    if (!ReferenceEquals(getAxis, null))
                    {
                        object r = getAxis.Invoke(joy1, new object[] { axisIndex });
                        if (r is float) val = (float)r;
                    }
                }
                catch { val = float.NaN; }
                if (!float.IsNaN(val)) return val;
                try
                {
                    System.Reflection.MethodInfo getAxisRaw = joy1.GetType().GetMethod("GetAxisRaw", new Type[] { typeof(int) });
                    if (!ReferenceEquals(getAxisRaw, null))
                    {
                        object r = getAxisRaw.Invoke(joy1, new object[] { axisIndex });
                        if (r is float) val = (float)r;
                    }
                }
                catch { }
                return val;
            }
            catch { return float.NaN; }
        }

        private float ApplyDeadzoneClamp(float v)
        {
            try
            {
                if (Math.Abs(v) < Deadzone) return 0f;
                float clamped = Mathf.Clamp(v, -1f, 1f);
                return clamped;
            }
            catch
            {
                return 0f;
            }
        }

        private bool IsAxisConfigured(string axisName)
        {
            // Heuristica: tenta GetAxis e ve se nao lanca; se existe configurado retorna true mesmo que valor 0
            // Nao ha API para checar existencia, entao tentamos e se nao lanca consideramos configurado.
            // Se axis nao existe, Unity pode logar warning mas nao lanca; entao assumimos configurado se chamada sucedeu.
            // Para evitar falso positivo, apenas retornamos true se try nao lancou.
            try
            {
                float dummy = Input.GetAxis(axisName);
                // se chegou aqui sem excecao, considera configurado
                dummy = dummy + 0f;
                return true;
            }
            catch
            {
                return false;
            }
        }

        private void TryPollRewiredAnyButton()
        {
            try
            {
                Type t = Type.GetType("Rewired.ReInput, Rewired_Core");
                if (ReferenceEquals(t, null)) return;
                System.Reflection.PropertyInfo isReadyProp = t.GetProperty("isReady");
                if (ReferenceEquals(isReadyProp, null)) return;
                object isReady = isReadyProp.GetValue(null, null);
                if (ReferenceEquals(isReady, null) || !(isReady is bool) || !(bool)isReady) return;
            }
            catch { }
        }

        private static bool RewiredHasPlayer(int playerId)
        {
            // GetPlayer(id inexistente) faz o Rewired despejar o system info no log.
            // Com playerCount=1 (caso real), nunca chama GetPlayer(1).
            try
            {
                Type t = Type.GetType("Rewired.ReInput, Rewired_Core");
                if (ReferenceEquals(t, null)) return false;
                System.Reflection.PropertyInfo playersProp = t.GetProperty("players");
                if (ReferenceEquals(playersProp, null)) return false;
                object playersObj = playersProp.GetValue(null, null);
                if (ReferenceEquals(playersObj, null)) return false;
                System.Reflection.PropertyInfo countProp = playersObj.GetType().GetProperty("playerCount");
                if (ReferenceEquals(countProp, null)) return true;
                object c = countProp.GetValue(playersObj, null);
                if (c is int) return playerId < (int)c;
                return true;
            }
            catch { return false; }
        }

        private float TryGetRewiredAxis(string actionName)
        {
            try
            {
                if (!RewiredHasPlayer(PlayerIndex)) return float.NaN;
                Type t = Type.GetType("Rewired.ReInput, Rewired_Core");
                if (ReferenceEquals(t, null)) return float.NaN;
                System.Reflection.PropertyInfo playersProp = t.GetProperty("players");
                if (ReferenceEquals(playersProp, null)) return float.NaN;
                object playersObj = playersProp.GetValue(null, null);
                if (ReferenceEquals(playersObj, null)) return float.NaN;
                System.Reflection.MethodInfo getPlayer = playersObj.GetType().GetMethod("GetPlayer", new Type[] { typeof(int) });
                if (ReferenceEquals(getPlayer, null)) return float.NaN;
                object playerObj = getPlayer.Invoke(playersObj, new object[] { PlayerIndex });
                if (ReferenceEquals(playerObj, null)) return float.NaN;
                System.Reflection.MethodInfo getAxis = playerObj.GetType().GetMethod("GetAxis", new Type[] { typeof(string) });
                if (ReferenceEquals(getAxis, null)) return float.NaN;
                object val = getAxis.Invoke(playerObj, new object[] { actionName });
                if (val is float) { float f = (float)val; return f; }
                return float.NaN;
            }
            catch
            {
                return float.NaN;
            }
        }

        private float TryGetRewiredJoystick2Axis(int axisIndex)
        {
            try
            {
                Type t = Type.GetType("Rewired.ReInput, Rewired_Core");
                if (ReferenceEquals(t, null)) return float.NaN;
                System.Reflection.PropertyInfo controllersProp = t.GetProperty("controllers");
                if (ReferenceEquals(controllersProp, null)) return float.NaN;
                object controllersObj = controllersProp.GetValue(null, null);
                if (ReferenceEquals(controllersObj, null)) return float.NaN;

                // Tentar obter Joysticks colecao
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

                // Count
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

                // Obter Joystick[1]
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

                // Validar nome contem Wireless ou axisCount>0
                bool valid = false;
                string joyName = "";
                try
                {
                    System.Reflection.PropertyInfo nameProp = joy2.GetType().GetProperty("name");
                    if (!ReferenceEquals(nameProp, null))
                    {
                        object n = nameProp.GetValue(joy2, null);
                        if (n is string) joyName = (string)n;
                    }
                    else
                    {
                        System.Reflection.PropertyInfo hwNameProp = joy2.GetType().GetProperty("hardwareName");
                        if (!ReferenceEquals(hwNameProp, null))
                        {
                            object n = hwNameProp.GetValue(joy2, null);
                            if (n is string) joyName = (string)n;
                        }
                    }
                }
                catch { joyName = ""; }
                try
                {
                    if (!ReferenceEquals(joyName, null) && joyName.IndexOf("Wireless") >= 0) valid = true;
                    if (!ReferenceEquals(joyName, null) && joyName.IndexOf("wireless") >= 0) valid = true;
                }
                catch { }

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
                if (axisCount > 0) valid = true;
                // Se nao conseguiu validar mas joystick existe, ainda considera valido com fallback para nao retornar NaN quando 2 joysticks conectados
                if (!valid)
                {
                    // Se count >=2, assume valido mesmo sem nome/axisCount
                    if (hasCount && count >= 2) valid = true;
                    else
                    {
                        // Tenta checar se name nao vazio
                        if (!ReferenceEquals(joyName, null) && joyName.Length > 0) valid = true;
                    }
                }
                if (!valid) return float.NaN;
                if (axisCount != -1 && axisIndex >= axisCount) return float.NaN;

                // Ler eixo: tentar GetAxis(int), GetAxisRaw(int), polled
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
                if (!float.IsNaN(val)) return val;

                // Tentar via polling: GetAxis2D? fallback via indexer axes
                try
                {
                    System.Reflection.PropertyInfo axesProp = joy2.GetType().GetProperty("axes");
                    if (!ReferenceEquals(axesProp, null))
                    {
                        object axes = axesProp.GetValue(joy2, null);
                        if (!ReferenceEquals(axes, null))
                        {
                            System.Reflection.MethodInfo axesGetItem = axes.GetType().GetMethod("get_Item", new Type[] { typeof(int) });
                            if (!ReferenceEquals(axesGetItem, null))
                            {
                                object axisObj = axesGetItem.Invoke(axes, new object[] { axisIndex });
                                if (!ReferenceEquals(axisObj, null))
                                {
                                    System.Reflection.PropertyInfo valueProp = axisObj.GetType().GetProperty("value");
                                    if (!ReferenceEquals(valueProp, null))
                                    {
                                        object v = valueProp.GetValue(axisObj, null);
                                        if (v is float) val = (float)v;
                                    }
                                }
                            }
                        }
                    }
                }
                catch { }
                return val;
            }
            catch
            {
                return float.NaN;
            }
        }

        private float TryGetRewiredJoystickAxis(int joyIdx, int axisIndex)
        {
            // Versao indexada e enxuta: le eixo bruto de UM joystick especifico.
            // Usada pelo P1 (joyIdx 0) para nao misturar os dois pads — a action
            // de player ("MoveX") agrega todos os joysticks do player 0.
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
                if (ReferenceEquals(joysticks, null)) return float.NaN;
                int count = 0;
                bool hasCount = false;
                try
                {
                    var cp = joysticks.GetType().GetProperty("Count");
                    if (!ReferenceEquals(cp, null)) { object c = cp.GetValue(joysticks, null); if (c is int) { count = (int)c; hasCount = true; } }
                }
                catch { }
                if (hasCount && joyIdx >= count) return float.NaN;
                object joy = null;
                try
                {
                    var gi = joysticks.GetType().GetMethod("get_Item", new Type[] { typeof(int) });
                    if (!ReferenceEquals(gi, null)) joy = gi.Invoke(joysticks, new object[] { joyIdx });
                }
                catch { joy = null; }
                if (ReferenceEquals(joy, null)) return float.NaN;
                float val = float.NaN;
                try
                {
                    var getAxis = joy.GetType().GetMethod("GetAxis", new Type[] { typeof(int) });
                    if (!ReferenceEquals(getAxis, null))
                    {
                        object r = getAxis.Invoke(joy, new object[] { axisIndex });
                        if (r is float) val = (float)r;
                    }
                }
                catch { val = float.NaN; }
                return val;
            }
            catch { return float.NaN; }
        }
    }
}
