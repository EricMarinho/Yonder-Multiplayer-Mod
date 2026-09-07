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

        bool JumpDown();

        bool InteractDown();
    }

    /// <summary>
    /// Snapshot opcional para futuro netcode (serializável).
    /// </summary>
    public struct InputSnapshot
    {
        public float moveX;
        public float moveY;
        public bool jumpDown;
        public bool interactDown;
        public bool anyButtonDown;

        public InputSnapshot(float mx, float my, bool jump, bool interact, bool any)
        {
            moveX = mx;
            moveY = my;
            jumpDown = jump;
            interactDown = interact;
            anyButtonDown = any;
        }
    }
}
