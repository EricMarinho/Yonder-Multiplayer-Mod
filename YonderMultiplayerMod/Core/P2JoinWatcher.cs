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

        public P2JoinWatcher(IInputSource p2Source, ManualLogSource logger)
        {
            _p2Source = p2Source;
            _logger = logger;
        }

        /// <summary>
        /// Chamado a cada frame pelo Plugin. Verifica join com try/catch total.
        /// </summary>
        public void Tick()
        {
            try
            {
                if (_p2Source == null) return;
                if (PlayerRegistry.P2JoinRequested) return;

                // Gate: só quando P1 existe (não exigir MenuManager — apenas P1 != null para não travar em menu)
                bool p1Available;
                try { p1Available = PlayerRegistry.IsP1Available; }
                catch { p1Available = false; }
                if (!p1Available) return;

                bool shouldJoin = false;

                // 1) Detecção via abstração IInputSource (Joystick2) — isolada de P1
                try
                {
                    if (_p2Source.AnyButtonDown()) shouldJoin = true;
                }
                catch (Exception ex)
                {
                    if (CoopConfig.VerboseInputLog && _logger != null)
                        _logger.LogInfo(string.Format("[YonderMultiplayerMod] P2JoinWatcher AnyButtonDown falhou: {0}: {1}", ex.GetType().Name, ex.Message));
                }

                // 2) Tecla alternativa F9 para teste sem 2º controle
                if (!shouldJoin)
                {
                    try
                    {
                        if (Input.GetKeyDown(CoopConfig.JoinKeyAlternativo)) shouldJoin = true;
                    }
                    catch { }
                }

                if (!shouldJoin) return;

                // Dispara uma única vez
                bool first;
                try { first = PlayerRegistry.RequestP2Join(); }
                catch (Exception ex)
                {
                    if (_logger != null) _logger.LogInfo(string.Format("[YonderMultiplayerMod] RequestP2Join falhou: {0}: {1}", ex.GetType().Name, ex.Message));
                    return;
                }

                if (first)
                {
                    try
                    {
                        if (_logger != null)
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
                    if (_logger != null)
                        _logger.LogInfo(string.Format("[YonderMultiplayerMod] P2JoinWatcher Tick falhou: {0}: {1}", ex.GetType().Name, ex.Message));
                }
                catch { }
            }
        }
    }
}
