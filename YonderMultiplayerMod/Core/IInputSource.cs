using UnityEngine;

namespace YonderMultiplayerMod.Core
{
    /// <summary>
    /// Abstração de input modular para suportar local (UnityEngine.Input/Rewired) e futuro online.
    /// Sem referência direta a PlayerController fora de comentários — vide PlayerRegistry para acesso ao P1.
    /// </summary>
    public interface IInputSource
    {
        int PlayerIndex { get; }

        /// <summary>Detecta qualquer botão pressionado neste índice sem afetar outro player.</summary>
        bool AnyButtonDown();

        /// <summary>Eixo horizontal (-1..1).</summary>
        float MoveX();

        /// <summary>Eixo vertical (-1..1).</summary>
        float MoveY();

        /// <summary>Eixo camera X (-1..1) — right stick Joy2.</summary>
        float CameraX();

        /// <summary>Eixo camera Y (-1..1) — right stick Joy2.</summary>
        float CameraY();

        bool JumpDown();

        bool InteractDown();

        bool AltInteractDown();

        bool ToolPrevDown();

        bool ToolNextDown();

        bool UseToolDown();

        /// <summary>R2 / Right Trigger — teleporte para o outro jogador (borda, com debounce no caller).</summary>
        bool TeleportDown();

        /// <summary>Start / Options — pausa (Button7 / Button9).</summary>
        bool PauseDown();

        /// <summary>Back / Circle / B — voltar/cancelar menu.</summary>
        bool MenuBackDown();

        /// <summary>DPad-Up da bussola. P1: via vanilla. P2: botoes 11/4 + hat Y do pad 2 (sem Rewired player 1).</summary>
        bool CompassDown();

        /// <summary>DPad-Down do mapa (nivel, nao borda). P1: sempre false (via vanilla). P2: botao 13 + hat Y-down do pad 2.</summary>
        bool MapDown();

        /// <summary>Triangle / Y — abre inventario (borda). P1: sempre false (via vanilla). P2: botao 3 do pad 2.</summary>
        bool InventoryDown();

        /// <summary>L2 / Left Trigger — sub-aba esquerda nos menus (borda). P1: sempre false (via vanilla). P2: gatilho do pad 2.</summary>
        bool SubTabLeftDown();

        /// <summary>R2 / Right Trigger — sub-aba direita nos menus (borda). P1: sempre false (via vanilla). P2: gatilho do pad 2. Latch proprio (separado do TeleportDown, que carrega historico do mundo).</summary>
        bool SubTabRightDown();
    }

    /// <summary>
    /// Snapshot opcional para futuro netcode (serializável).
    /// </summary>
    public struct InputSnapshot
    {
        public float moveX;
        public float moveY;
        public float camX;
        public float camY;
        public bool jumpDown;
        public bool interactDown;
        public bool anyButtonDown;

        public InputSnapshot(float mx, float my, bool jump, bool interact, bool any)
        {
            moveX = mx;
            moveY = my;
            camX = 0f;
            camY = 0f;
            jumpDown = jump;
            interactDown = interact;
            anyButtonDown = any;
        }

        public InputSnapshot(float mx, float my, float cx, float cy, bool jump, bool interact, bool any)
        {
            moveX = mx;
            moveY = my;
            camX = cx;
            camY = cy;
            jumpDown = jump;
            interactDown = interact;
            anyButtonDown = any;
        }
    }
}
