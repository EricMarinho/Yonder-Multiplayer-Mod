using System;
using UnityEngine;

namespace YonderMultiplayerMod.Core
{
    /// <summary>
    /// Implementação local de IInputSource via UnityEngine.Input + reflexão Rewired (sem referência estática a Rewired).
    /// P1 (index 0): WASD/setas + Joystick1 (Horizontal/Vertical + Joystick1Button0-19)
    /// P2 (index 1): Joystick2 (Horizontal2/Vertical2 fallback + Joystick2Button0-19)
    /// Tutto com try/catch e null checks para não quebrar se eixos/control ausentes.
    /// </summary>
    public class LocalInputSource : IInputSource
    {
        public int PlayerIndex { get; private set; }

        private readonly string _hAxis;
        private readonly string _vAxis;

        public LocalInputSource(int playerIndex)
        {
            PlayerIndex = playerIndex < 0 ? 0 : playerIndex;
            // Eixos Unity padrão: P1 usa "Horizontal"/"Vertical", P2 tenta "Horizontal2"/"Vertical2" com fallback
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
                // Checar Rewired via reflexão (opcional, sem quebrar JIT se DLL ausente) — apenas sondagem, não obrigatório
                TryPollRewiredAnyButton();

                if (PlayerIndex == 0)
                {
                    // P1: teclado relevante não deve contar como "any button" genérico para não conflitar?
                    // Mas para AnyButtonDown do P1 não é usado no watcher; mantemos detecção apenas de joystick1 para isolamento.
                    // Ainda assim, permitimos detecção de Joystick1 buttons isoladamente.
                    for (int i = 0; i < 20; i++)
                    {
                        try
                        {
                            KeyCode kc = (KeyCode)((int)KeyCode.Joystick1Button0 + i);
                            if (Input.GetKeyDown(kc)) return true;
                        }
                        catch { /* ignora KeyCode inválido */ }
                    }
                    // Não considerar teclado aqui para não disparar P1 AnyButtonDown com typing; P2 watcher não usa P1.
                    return false;
                }
                else
                {
                    // P2: apenas Joystick2 — garante que pressionar P2 não move P1
                    for (int i = 0; i < 20; i++)
                    {
                        try
                        {
                            KeyCode kc = (KeyCode)((int)KeyCode.Joystick2Button0 + i);
                            if (Input.GetKeyDown(kc)) return true;
                        }
                        catch { }
                    }
                    // Fallback adicional: detectar qualquer joystick button 2 via Input.GetKeyDown com string? já coberto
                    return false;
                }
            }
            catch (Exception)
            {
                return false;
            }
        }

        public float MoveX()
        {
            try
            {
                // Tentar Rewired primeiro via reflexão (se disponível), depois Unity Input
                float rewired = TryGetRewiredAxis("Move Horizontal");
                if (!float.IsNaN(rewired) && Math.Abs(rewired) > 0.001f) return rewired;

                if (PlayerIndex == 0)
                {
                    // Keyboard WASD/setas
                    float kb = 0f;
                    try
                    {
                        if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) kb -= 1f;
                        if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) kb += 1f;
                    }
                    catch { }

                    // Unity axis Horizontal (+ fallback)
                    float axis = 0f;
                    try { axis = Input.GetAxis(_hAxis); } catch { axis = 0f; }
                    // Se não há eixo configurado, GetAxis pode lançar ou retornar 0 — já protegido
                    // Prioriza maior magnitude entre teclado e eixo
                    if (Math.Abs(axis) > Math.Abs(kb)) return axis;
                    return kb;
                }
                else
                {
                    // P2: apenas joystick 2 eixos — não usar teclado
                    float axis = 0f;
                    try { axis = Input.GetAxis(_hAxis); } catch { axis = 0f; }
                    // Fallback: tentar "Horizontal" genérico apenas se "Horizontal2" não existe? Mas isso moveria P1 — evitar.
                    // Se valor é 0, tentar eixo alternativo "Horizontal_P2" ou "Horizontal 2"
                    if (Math.Abs(axis) < 0.001f)
                    {
                        try { axis = Input.GetAxis("Horizontal_P2"); } catch { }
                    }
                    return axis;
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
                float rewired = TryGetRewiredAxis("Move Vertical");
                if (!float.IsNaN(rewired) && Math.Abs(rewired) > 0.001f) return rewired;

                if (PlayerIndex == 0)
                {
                    float kb = 0f;
                    try
                    {
                        if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) kb -= 1f;
                        if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) kb += 1f;
                    }
                    catch { }

                    float axis = 0f;
                    try { axis = Input.GetAxis(_vAxis); } catch { axis = 0f; }
                    if (Math.Abs(axis) > Math.Abs(kb)) return axis;
                    return kb;
                }
                else
                {
                    float axis = 0f;
                    try { axis = Input.GetAxis(_vAxis); } catch { axis = 0f; }
                    if (Math.Abs(axis) < 0.001f)
                    {
                        try { axis = Input.GetAxis("Vertical_P2"); } catch { }
                    }
                    return axis;
                }
            }
            catch
            {
                return 0f;
            }
        }

        public bool JumpDown()
        {
            try
            {
                if (PlayerIndex == 0)
                {
                    try { if (Input.GetKeyDown(KeyCode.Space)) return true; } catch { }
                    try { if (Input.GetKeyDown(KeyCode.Joystick1Button0)) return true; } catch { }
                    // Rewired jump fallback via reflexão já sondado em AnyButton — não necessário
                    return false;
                }
                else
                {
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
                if (PlayerIndex == 0)
                {
                    try { if (Input.GetKeyDown(KeyCode.E)) return true; } catch { }
                    try { if (Input.GetKeyDown(KeyCode.Joystick1Button1)) return true; } catch { }
                    return false;
                }
                else
                {
                    try { if (Input.GetKeyDown(KeyCode.Joystick2Button1)) return true; } catch { }
                    return false;
                }
            }
            catch { return false; }
        }

        // ---- Rewired reflection helpers (sem referência estática) ----

        private void TryPollRewiredAnyButton()
        {
            // Sondagem leve: apenas verifica se ReInput existe e está ready; não altera comportamento.
            // Se falhar ou DLL ausente, silencia.
            try
            {
                var t = Type.GetType("Rewired.ReInput, Rewired_Core");
                if (ReferenceEquals(t, null)) return;
                var isReadyProp = t.GetProperty("isReady");
                if (ReferenceEquals(isReadyProp, null)) return;
                var isReady = isReadyProp.GetValue(null, null);
                if (ReferenceEquals(isReady, null) || !(isReady is bool) || !(bool)isReady) return;
                // Não consumir input Rewired aqui — apenas garantir que tipo carrega sem JIT error.
            }
            catch { }
        }

        private float TryGetRewiredAxis(string actionName)
        {
            try
            {
                var t = Type.GetType("Rewired.ReInput, Rewired_Core");
                if (ReferenceEquals(t, null)) return float.NaN;
                var playersProp = t.GetProperty("players");
                if (ReferenceEquals(playersProp, null)) return float.NaN;
                var playersObj = playersProp.GetValue(null, null);
                if (ReferenceEquals(playersObj, null)) return float.NaN;
                // players.GetPlayer(PlayerIndex)
                var getPlayer = playersObj.GetType().GetMethod("GetPlayer", new Type[] { typeof(int) });
                if (ReferenceEquals(getPlayer, null)) return float.NaN;
                var playerObj = getPlayer.Invoke(playersObj, new object[] { PlayerIndex });
                if (ReferenceEquals(playerObj, null)) return float.NaN;
                var getAxis = playerObj.GetType().GetMethod("GetAxis", new Type[] { typeof(string) });
                if (ReferenceEquals(getAxis, null)) return float.NaN;
                var val = getAxis.Invoke(playerObj, new object[] { actionName });
                if (val is float) { float f = (float)val; return f; }
                return float.NaN;
            }
            catch
            {
                return float.NaN;
            }
        }
    }
}
