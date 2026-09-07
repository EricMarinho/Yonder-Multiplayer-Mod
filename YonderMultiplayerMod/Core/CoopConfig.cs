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

        /// <summary>Log verboso opcional para diagnóstico de input.</summary>
        public static bool VerboseInputLog = false;
    }
}
