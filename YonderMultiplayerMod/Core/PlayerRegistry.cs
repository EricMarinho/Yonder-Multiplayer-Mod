using System;
using UnityEngine;

namespace YonderMultiplayerMod.Core
{
    /// <summary>
    /// Registry central de players. Único lugar (além do diagnóstico legado em Plugin.cs)
    /// que pode acessar PlayerController.instance. Todos os outros Core/* devem usar IsP1Available/P1 via este registry.
    /// </summary>
    public static class PlayerRegistry
    {
        private static bool _p2JoinRequested;
        private static PlayerController _p2;
        private static readonly object _lock = new object();

        /// <summary>Indica se P2 já solicitou join (disparo único).</summary>
        public static bool P2JoinRequested
        {
            get { lock (_lock) { return _p2JoinRequested; } }
            private set { lock (_lock) { _p2JoinRequested = value; } }
        }

        public delegate void P2JoinRequestHandler();
        /// <summary>Evento disparado uma única vez quando P2 solicita join.</summary>
        public static event P2JoinRequestHandler OnP2JoinRequest;

        /// <summary>
        /// Acesso ao PlayerController.instance — único ponto autorizado.
        /// Retorna null se ainda não carregado ou em caso de exception.
        /// </summary>
        public static PlayerController P1
        {
            get
            {
                try
                {
                    return PlayerController.instance;
                }
                catch
                {
                    return null;
                }
            }
        }

        /// <summary>True quando P1 existe em cena.</summary>
        public static bool IsP1Available
        {
            get
            {
                try
                {
                    var p1 = P1;
                    return p1 != null;
                }
                catch
                {
                    return false;
                }
            }
        }

        /// <summary>
        /// Solicita join do P2. Dispara evento uma única vez.
        /// Chamado por P2JoinWatcher quando gate e input satisfeitos.
        /// </summary>
        /// <returns>true se foi a primeira solicitação; false se já havia sido solicitado.</returns>
        public static bool RequestP2Join()
        {
            try
            {
                if (IsP2Active) return false;
            }
            catch { }
            lock (_lock)
            {
                try
                {
                    if (IsP2Active) return false;
                }
                catch { }
                if (_p2JoinRequested) return false;
                _p2JoinRequested = true;
            }
            try
            {
                P2JoinRequestHandler h = OnP2JoinRequest;
                if (!ReferenceEquals(h, null)) h();
            }
            catch (Exception)
            {
                // Não propagar exception de handlers; join já foi registrado.
            }
            return true;
        }

        /// <summary>P2 instanciado via clone sanitizado.</summary>
        public static PlayerController P2
        {
            get
            {
                try
                {
                    lock (_lock) { return _p2; }
                }
                catch
                {
                    return null;
                }
            }
            private set
            {
                try
                {
                    lock (_lock) { _p2 = value; }
                }
                catch { }
            }
        }

        /// <summary>True quando P2 existe e ainda está em cena.</summary>
        public static bool IsP2Active
        {
            get
            {
                try
                {
                    var p2 = P2;
                    if (ReferenceEquals(p2, null)) return false;
                    // GameObject pode ter sido destruído
                    try { if (ReferenceEquals(p2.gameObject, null)) return false; } catch { return false; }
                    return true;
                }
                catch
                {
                    return false;
                }
            }
        }

        public static void SetP2(PlayerController c)
        {
            try
            {
                lock (_lock) { _p2 = c; }
            }
            catch { }
        }

        public static void ClearP2()
        {
            try
            {
                lock (_lock) { _p2 = null; _p2JoinRequested = false; }
                try { Debug.Log("[YonderMultiplayerMod] join reset"); } catch { }
                try { P2InputGuard.UnregisterAll(); } catch { }
                try { PadRouter.Reset(); } catch { }
            }
            catch { }
        }

        public static void ResetJoin()
        {
            try
            {
                lock (_lock) { _p2JoinRequested = false; }
                try { Debug.Log("[YonderMultiplayerMod] join reset"); } catch { }
                try { if (!IsP2Active) PadRouter.Reset(); } catch { try { PadRouter.Reset(); } catch { } }
            }
            catch { }
        }

        /// <summary>Reset para testes — não usado em jogo normal.</summary>
        public static void ResetForTesting()
        {
            lock (_lock) { _p2JoinRequested = false; _p2 = null; }
            try { PadRouter.Reset(); } catch { }
        }
    }
}
