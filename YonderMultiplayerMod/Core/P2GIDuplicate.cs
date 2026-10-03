using System;
using UnityEngine;

namespace YonderMultiplayerMod.Core
{
    /// <summary>
    /// Buffer GI proprio para o P2 — DESATIVADO por inviabilidade tecnica (1a abandonada, 1b em vigor).
    /// Motivo: GIProxy_Deferred nao pode ser clonado via AddComponent. O Awake() vanilla roda
    /// durante o AddComponent e faz new Material(m_GIContribBlitShader) com shader null
    /// (campo serializado do inspector) -> NullReferenceException todo frame; pior: o Awake
    /// executa GIProxy_Deferred.instance = this ANTES de explodir, sequestrando o singleton do P1.
    /// Evidencia adicional: UpdateCommandBufferStack() so faz Clear — nada nunca desenha no
    /// m_LightBuffer, ele vive eternamente clear. Logo o fog do P1 ja amostra GI zerado, e dar
    /// ao P2 "sem-GI" (fallback 1b no postfix do fog P2 em P2PostMirror) e paridade exata, nao perda.
    /// Este tipo e mantido como stub para nao quebrar chamadores: EnsureForP2 sempre retorna
    /// false (forca fallback 1b), GetP2LightBuffer sempre null, DestroyClone no-op.
    /// Flags: CoopConfig.P2LightIsolationEnabled (master) + P2GIDuplicateBuffer (mantida, sem efeito).
    /// net35 Unity 5.6 CLR2 — sem ?. , sem interpolacao, sem LINQ.
    /// </summary>
    public static class P2GIDuplicate
    {
        private static bool _logged = false;

        internal static bool IsEnabled()
        {
            try
            {
                if (!CoopConfig.P2LightIsolationEnabled) return false;
                return CoopConfig.P2GIDuplicateBuffer;
            }
            catch { return false; }
        }

        internal static Texture GetP2LightBuffer()
        {
            return null;
        }

        // Sempre false: sem buffer proprio, fog P2 usa fallback sem-GI (1b).
        internal static bool EnsureForP2(Camera p2cam)
        {
            try
            {
                if (!_logged)
                {
                    _logged = true;
                    try { Debug.Log("[YonderMultiplayerMod] P2GIDuplicate desativado (clone inviavel: Awake NRE + sequestro de singleton) -> P2 sem-GI (paridade com P1, buffer sempre clear)"); } catch { }
                }
            }
            catch { }
            return false;
        }

        public static void DestroyClone()
        {
            // no-op: nenhum clone e criado; mantido para compatibilidade com Plugin.OnDestroy.
            try { }
            catch { }
        }
    }
}

