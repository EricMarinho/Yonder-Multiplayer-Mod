using UnityEngine;

namespace YonderMultiplayerMod.Core
{
    /// <summary>
    /// Configuração estática do coop. Centraliza toggles para testes e futuro online.
    /// </summary>
    public static class CoopConfig
    {
        /// <summary>Se false, join só é permitido quando P1 existe em cena (gate mínimo WP1).</summary>
        public static bool EnableJoinInMenus = false;

        /// <summary>Tecla alternativa para testar join sem 2º controle (F9).</summary>
        public static KeyCode JoinKeyAlternativo = KeyCode.F9;

        /// <summary>Log verboso opcional para diagnóstico de input. Default false para evitar spam; habilitar manualmente para debug de P2 join.</summary>
        public static bool VerboseInputLog = false;

        /// <summary>Intervalo mínimo entre logs verbosos (segundos). Default 1.0f.</summary>
        public static float VerboseThrottleSec = 1.0f;

        /// <summary>Se false, split-screen desabilitado (single-P1).</summary>
        public static bool SplitEnabled = true;

        /// <summary>True = stacked vertical (P1 topo, P2 baixo) — padrão ultrawide 2560x1080; false reserva lado-a-lado futuro.</summary>
        public static bool SplitVertical = true;
    }
}
