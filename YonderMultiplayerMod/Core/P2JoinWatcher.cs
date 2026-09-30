using System;
using UnityEngine;
using BepInEx.Logging;

namespace YonderMultiplayerMod.Core
{
    /// <summary>
    /// Observa input do P2 e dispara join uma única vez quando P1 existe.
    /// Gate: apenas quando PlayerRegistry.IsP1Available (P1 != null).
    /// Nao cria spawn/camera/Harmony — apenas sinaliza via PlayerRegistry + log.
    /// Chamado via Plugin.Update -> Tick() para manter wiring simples.
    /// </summary>
    public class P2JoinWatcher
    {
        private readonly IInputSource _p2Source;
        private readonly ManualLogSource _logger;
        private float _nextVerboseTime;

        public P2JoinWatcher(IInputSource p2Source, ManualLogSource logger)
        {
            _p2Source = p2Source;
            _logger = logger;
            _nextVerboseTime = 0f;
        }

        /// <summary>
        /// Chamado a cada frame pelo Plugin. Verifica join com try/catch total.
        /// </summary>
        public void Tick()
        {
            try
            {
                if (ReferenceEquals(_p2Source, null)) return;
                try { if (PlayerRegistry.IsP2Active) return; } catch { }
                if (PlayerRegistry.P2JoinRequested) return;

                bool p1Available;
                try { p1Available = PlayerRegistry.IsP1Available; }
                catch { p1Available = false; }

                bool anyButton = false;
                try
                {
                    if (!ReferenceEquals(_p2Source, null) && _p2Source.AnyButtonDown()) anyButton = true;
                }
                catch (Exception ex)
                {
                    if (CoopConfig.VerboseInputLog && !ReferenceEquals(_logger, null))
                        _logger.LogInfo(string.Format("[YonderMultiplayerMod] P2JoinWatcher AnyButtonDown falhou: {0}: {1}", ex.GetType().Name, ex.Message));
                }

                bool f9Pressed = false;
                try
                {
                    if (Input.GetKeyDown(CoopConfig.JoinKeyAlternativo)) f9Pressed = true;
                }
                catch { }

                if (CoopConfig.VerboseInputLog && !ReferenceEquals(_logger, null))
                {
                    try
                    {
                        float now = 0f;
                        bool gotTime = false;
                        try { now = Time.realtimeSinceStartup; gotTime = true; } catch { gotTime = false; }
                        bool hasThrottle = false;
                        try
                        {
                            if (gotTime) { if (now >= _nextVerboseTime) hasThrottle = true; }
                            else { hasThrottle = true; }
                        }
                        catch { hasThrottle = true; }

                        if (hasThrottle)
                        {
                            bool joy1Pressed = false;
                            try
                            {
                                for (int i = 0; i < 20; i++)
                                {
                                    KeyCode kc = (KeyCode)((int)KeyCode.Joystick1Button0 + i);
                                    if (Input.GetKeyDown(kc)) { joy1Pressed = true; break; }
                                }
                            }
                            catch { joy1Pressed = false; }

                            bool joy2Pressed = false;
                            try
                            {
                                for (int i = 0; i < 20; i++)
                                {
                                    KeyCode kc = (KeyCode)((int)KeyCode.Joystick2Button0 + i);
                                    if (Input.GetKeyDown(kc)) { joy2Pressed = true; break; }
                                }
                            }
                            catch { joy2Pressed = false; }

                            bool rewiredJoy1Pressed = false;
                            try
                            {
                                if (!ReferenceEquals(_p2Source, null) && _p2Source is LocalInputSource)
                                {
                                    LocalInputSource lis = (LocalInputSource)_p2Source;
                                    rewiredJoy1Pressed = lis.TryGetRewiredJoystick1ButtonDown();
                                }
                            }
                            catch { rewiredJoy1Pressed = false; }

                            bool anyDetected = joy1Pressed || joy2Pressed || f9Pressed || rewiredJoy1Pressed || anyButton;

                            if (anyDetected)
                            {
                                if (!p1Available && (anyButton || f9Pressed))
                                {
                                    try
                                    {
                                        if (gotTime) _nextVerboseTime = now + CoopConfig.VerboseThrottleSec;
                                        else _nextVerboseTime += CoopConfig.VerboseThrottleSec;
                                    }
                                    catch { try { _nextVerboseTime = Time.realtimeSinceStartup + CoopConfig.VerboseThrottleSec; } catch { } }
                                    _logger.LogInfo(string.Format("[YonderMultiplayerMod] verbose input gate fechado (P1 nao disponivel) AnyButton={0} F9={1} Joy1={2} Joy2={3} RewiredJoy1={4}", anyButton, f9Pressed, joy1Pressed, joy2Pressed, rewiredJoy1Pressed));
                                }
                                else if (p1Available)
                                {
                                    bool didLog = false;
                                    if (joy1Pressed)
                                    {
                                        try
                                        {
                                            if (gotTime) _nextVerboseTime = now + CoopConfig.VerboseThrottleSec;
                                            else _nextVerboseTime += CoopConfig.VerboseThrottleSec;
                                        }
                                        catch { }
                                        _logger.LogInfo(string.Format("[YonderMultiplayerMod] verbose input Joystick1Button detectado ignorado P1 (throttle {0}s)", CoopConfig.VerboseThrottleSec));
                                        didLog = true;
                                        gotTime = false;
                                        try { now = Time.realtimeSinceStartup; gotTime = true; } catch { gotTime = false; }
                                    }
                                    if (joy2Pressed)
                                    {
                                        if (!didLog)
                                        {
                                            try
                                            {
                                                if (gotTime) _nextVerboseTime = now + CoopConfig.VerboseThrottleSec;
                                                else _nextVerboseTime += CoopConfig.VerboseThrottleSec;
                                            }
                                            catch { }
                                        }
                                        _logger.LogInfo("[YonderMultiplayerMod] verbose input Joystick2Button detectado via Unity Joy2");
                                        didLog = true;
                                    }
                                    if (f9Pressed)
                                    {
                                        if (!didLog)
                                        {
                                            try
                                            {
                                                if (gotTime) _nextVerboseTime = now + CoopConfig.VerboseThrottleSec;
                                                else _nextVerboseTime += CoopConfig.VerboseThrottleSec;
                                            }
                                            catch { }
                                        }
                                        _logger.LogInfo("[YonderMultiplayerMod] verbose input F9 detectado via F9");
                                        didLog = true;
                                    }
                                    if (rewiredJoy1Pressed)
                                    {
                                        if (!didLog)
                                        {
                                            try
                                            {
                                                if (gotTime) _nextVerboseTime = now + CoopConfig.VerboseThrottleSec;
                                                else _nextVerboseTime += CoopConfig.VerboseThrottleSec;
                                            }
                                            catch { }
                                        }
                                        _logger.LogInfo("[YonderMultiplayerMod] verbose input Rewired Joy[1] button detectado via Rewired Joy[1]");
                                        didLog = true;
                                    }
                                }
                            }
                        }
                    }
                    catch { }
                }

                if (!p1Available) return;

                // PKG-1 gate: bloqueia join fora de GAME (menu/FRONTEND/LOAD/cutscene) salvo bypass
                bool bypass = false;
                try { bypass = CoopConfig.EnableJoinInMenus; } catch { bypass = false; }
                if (!bypass)
                {
                    bool ready = false;
                    try { ready = GameplayGate.IsGameplayReady(); } catch { ready = false; }
                    if (!ready)
                    {
                        bool shouldLogGate = false;
                        try { if (anyButton || f9Pressed) shouldLogGate = true; } catch { shouldLogGate = false; }
                        if (shouldLogGate)
                        {
                            try { if (!ReferenceEquals(_logger, null)) _logger.LogInfo("[YonderMultiplayerMod] gate fechado"); } catch { }
                        }
                        return;
                    }
                }

                bool shouldJoin = false;
                if (anyButton) shouldJoin = true;
                if (!shouldJoin && f9Pressed) shouldJoin = true;

                if (!shouldJoin) return;

                // Bind pad estavel antes de RequestP2Join — quem disparou agora fica P2 (Steam shuffle-proof)
                try { if (!PadRouter.IsBound) PadRouter.BindAtJoin(); } catch { }
                try
                {
                    if (PadRouter.IsBound && !ReferenceEquals(_logger, null))
                        _logger.LogInfo(string.Format("[YonderMultiplayerMod] PadRouter pre-join {0}", PadRouter.Dump()));
                } catch { }

                bool first;
                try { first = PlayerRegistry.RequestP2Join(); }
                catch (Exception ex)
                {
                    if (!ReferenceEquals(_logger, null)) _logger.LogInfo(string.Format("[YonderMultiplayerMod] RequestP2Join falhou: {0}: {1}", ex.GetType().Name, ex.Message));
                    return;
                }

                if (first)
                {
                    try
                    {
                        if (!ReferenceEquals(_logger, null))
                            _logger.LogInfo("[YonderMultiplayerMod] P2 join request");
                        else
                            Debug.Log("[YonderMultiplayerMod] P2 join request");
                    }
                    catch { }
                }
            }
            catch (Exception ex)
            {
                try
                {
                    if (!ReferenceEquals(_logger, null))
                        _logger.LogInfo(string.Format("[YonderMultiplayerMod] P2JoinWatcher Tick falhou: {0}: {1}", ex.GetType().Name, ex.Message));
                }
                catch { }
            }
        }
    }
}
