using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace YonderMultiplayerMod.Core
{
    /// <summary>
    /// Inventario do P2 (sessao exclusiva compartilhada, um dono por vez) via Triangle/Y (botao 3 do pad 2).
    /// Vanilla: PlayerInput_InGame NORMAL le PollInput_PlayerMenu (PLAYER_INVENTORYMENU) e chama
    /// GameController.Action_InGameInventory (pausa o tempo, trava inputs, fase INVENTORY, singleton
    /// UIMenu_MainCategories -> UIMenu_PlayerInventory, tudo lendo PlayerController.instance).
    /// Rewired usa so GetPlayer(0) (agrega os 2 pads, playerCount=1): sem o guard abaixo, o Triangle
    /// do P2 vazava no poll vanilla e abria inventario sem dono P2 marcado.
    /// Design SEM swap: o inventario e 100% compartilhado (GetItemInventory do P2 delega ao P1),
    /// sem estado por-dono (ao contrario de mapa/bussola). Abrir sob a identidade do clone P2
    /// deixava o menu meio-inicializado e travava o jogo — entao a abertura roda sempre como P1
    /// (instance intocado) e o P2 dirige via inputs agregados/OR ja existentes. A unica escrita
    /// permitida no singleton e cura one-way para P1 se estiver preso no P2.
    /// PollP2Trigger (Update) tem prioridade P1: alt-interact do P2 primeiro, senao inventario.
    /// Inventario pausa o mundo como vanilla.
    /// net35 Unity 5.6 CLR2 — try/catch + ReferenceEquals em tudo.
    /// </summary>
    public static class P2InventoryPatch
    {
        public static PlayerController CurrentInventoryUser = null;

        private static bool _patched = false;
        private static readonly object _lock = new object();
        private static FieldInfo _instanceField = null;

        // Latch de borda do trigger (InventoryDown e borda; o latch mora aqui, que e
        // single-caller do trigger, para exigir release entre aberturas).
        private static bool _prevTrigLevel = true;

        public static void EnsurePatched()
        {
            try
            {
                lock (_lock)
                {
                    if (_patched) return;
                    try { _instanceField = typeof(PlayerController).GetField("instance", BindingFlags.Static | BindingFlags.Public); } catch { _instanceField = null; }
                    Harmony harmony = new Harmony("com.seuusuario.yondermultiplayer.p2inventory");
                    try { PatchCoordinator.EnsureAssemblyPatched(harmony); }
                    catch (Exception ex)
                    {
                        try { Debug.Log("[YonderMultiplayerMod] P2InventoryPatch PatchAll failed: " + ex.GetType().Name + ": " + ex.Message); } catch { }
                        try { PatchCoordinator.EnsureAssemblyPatched(harmony); } catch { }
                    }
                    _patched = true;
                    try { Debug.Log("[YonderMultiplayerMod] P2InventoryPatch Harmony patches applied"); } catch { }
                }
            }
            catch { }
        }

        internal static bool IsInventoryActive()
        {
            try
            {
                if (GameController.instance == null) return false;
                object phase = null;
                try { phase = GameController.instance.GetGamePhase(); } catch { phase = null; }
                if (ReferenceEquals(phase, null)) return false;
                string s = "";
                try { s = phase.ToString(); } catch { s = ""; }
                return s == "INVENTORY";
            }
            catch { return false; }
        }

        internal static bool IsOwnerP2()
        {
            try
            {
                if ((object)CurrentInventoryUser == null) return false;
                return P2InputGuard.IsP2Instance(CurrentInventoryUser);
            }
            catch { return false; }
        }

        internal static void SetInventoryUser(PlayerController pc)
        {
            try { CurrentInventoryUser = pc; } catch { }
            try { _prevTrigLevel = true; } catch { }
            try
            {
                string arg = "null";
                try { if ((object)pc != null && (object)pc.gameObject != null) arg = pc.gameObject.name; } catch { }
                Debug.Log(string.Format("[YonderMultiplayerMod] Inventory user set to {0} id={1}", arg, ((object)pc != null) ? pc.GetInstanceID() : 0));
            }
            catch { }
        }

        internal static void ClearInventoryUser()
        {
            try
            {
                if ((object)CurrentInventoryUser != null) Debug.Log(string.Format("[YonderMultiplayerMod] Inventory user cleared was {0}", CurrentInventoryUser.GetInstanceID()));
            }
            catch { }
            try { CurrentInventoryUser = null; } catch { }
            // Self-heal: singleton preso no P2 volta ao P1 (one-way, sem save/restore).
            try { EnsureP1Instance(); } catch { }
            // Guarda de fechamento: se o R2 ainda esta segurado ao sair, consome o
            // latch do teleporte para nao teleportar no primeiro frame do mundo.
            // (O latch de menu e independente; o do teleporte ficou intacto porque
            // o drive pausa em GAME_PAUSED.) So toca se segurado — senao o
            // comportamento do R2 no mundo fica byte-identico.
            try { DisarmTeleportIfTriggerHeld(); } catch { }
        }

        internal static void DisarmTeleportIfTriggerHeld()
        {
            try
            {
                bool held = false;
                try { held = P2PausePatch.IsP2TriggerRightHeld(); } catch { held = false; }
                if (!held) return;
                try { if (Plugin.P2SourceStatic != null) Plugin.P2SourceStatic.TeleportDown(); } catch { }
            }
            catch { }
        }

        internal static PlayerController ResolveP1()
        {
            try
            {
                PlayerController p2 = null;
                try { p2 = PlayerRegistry.P2; } catch { p2 = null; }
                PlayerController inst = null;
                try { inst = PlayerRegistry.P1; } catch { inst = null; }
                if ((object)inst != null)
                {
                    bool isP2 = false;
                    try
                    {
                        if (!ReferenceEquals(p2, null) && ReferenceEquals(inst, p2)) isP2 = true;
                        else isP2 = P2InputGuard.IsP2Instance(inst);
                    }
                    catch { isP2 = false; }
                    if (!isP2) return inst;
                }
                try
                {
                    UnityEngine.Object[] all = UnityEngine.Object.FindObjectsOfType(typeof(PlayerController));
                    if (!ReferenceEquals(all, null))
                    {
                        for (int i = 0; i < all.Length; i++)
                        {
                            PlayerController pc = null;
                            try { pc = all[i] as PlayerController; } catch { pc = null; }
                            if ((object)pc == null) continue;
                            bool isP2b = false;
                            try
                            {
                                if (!ReferenceEquals(p2, null) && ReferenceEquals(pc, p2)) isP2b = true;
                                else isP2b = P2InputGuard.IsP2Instance(pc);
                            }
                            catch { isP2b = false; }
                            if (!isP2b) return pc;
                        }
                    }
                }
                catch { }
            }
            catch { }
            return null;
        }

        /// <summary>
        /// Unica escrita permitida no singleton: se estiver preso no P2, volta ao P1.
        /// Nunca salva/restaura, nunca aponta ao P2. Chamado na abertura (antes do
        /// Action_InGameInventory vanilla, que espera o P1) e na limpeza.
        /// </summary>
        internal static void EnsureP1Instance()
        {
            try
            {
                if (_instanceField == null)
                {
                    try { _instanceField = typeof(PlayerController).GetField("instance", BindingFlags.Static | BindingFlags.Public); } catch { _instanceField = null; }
                    if (_instanceField == null) return;
                }
                PlayerController cur = null;
                try { cur = (PlayerController)_instanceField.GetValue(null); } catch { cur = null; }
                if ((object)cur == null) return;
                bool curIsP2 = false;
                try { curIsP2 = P2InputGuard.IsP2Instance(cur); } catch { curIsP2 = false; }
                if (!curIsP2) return;
                PlayerController p1 = null;
                try { p1 = ResolveP1(); } catch { p1 = null; }
                if ((object)p1 == null || ReferenceEquals(p1, cur)) return;
                try { _instanceField.SetValue(null, p1); } catch { return; }
                try { Debug.Log("[YonderMultiplayerMod] Inventory healed stuck P2 instance back to P1"); } catch { }
            }
            catch { }
        }

        private static bool IsGameNormalPhase()
        {
            try
            {
                if (GameController.instance == null) return false;
                object phase = null;
                try { phase = GameController.instance.GetGamePhase(); } catch { phase = null; }
                if (ReferenceEquals(phase, null)) return false;
                string s = "";
                try { s = phase.ToString(); } catch { s = ""; }
                if (s != "NORMAL") return false;
                object state = null;
                try { state = GameController.instance.GetGameState(); } catch { state = null; }
                if (ReferenceEquals(state, null)) return false;
                string gs = "";
                try { gs = state.ToString(); } catch { gs = ""; }
                return gs == "GAME";
            }
            catch { return false; }
        }

        private static bool P2InventoryEdge(out bool level)
        {
            level = false;
            try
            {
                try { if (Plugin.P2SourceStatic != null) level = Plugin.P2SourceStatic.InventoryDown(); } catch { level = false; }
                // When PadRouter is bound it already resolves stable pad identity
                // (Steam shuffle-proof). Raw joystick fallbacks below alias P1's pad
                // when slots are swapped, so skip them and trust PadRouter only.
                bool bound = false;
                try { bound = PadRouter.IsBound; } catch { bound = false; }
                if (!bound && !level)
                {
                    try { if (RewiredBtnDown(1, 3)) level = true; } catch { }
                    try { if (!level && Input.GetKeyDown(KeyCode.Joystick2Button3)) level = true; } catch { }
                }
                bool edge = false;
                try { edge = level && !_prevTrigLevel; } catch { edge = false; }
                try { _prevTrigLevel = level; } catch { }
                return edge;
            }
            catch { return false; }
        }

        /// <summary>
        /// Strict P2 Y level (no aggregate aliasing): PadRouter identity when bound,
        /// P2-only raw pads when unbound. Used to reject P1 presses misread as P2.
        /// </summary>
        private static bool IsStrictP2YDown()
        {
            try
            {
                bool bound = false;
                try { bound = PadRouter.IsBound; } catch { bound = false; }
                if (bound)
                {
                    try { return PadRouter.IsP2ButtonDown(3); } catch { return false; }
                }
                bool p2 = false;
                bool p1 = false;
                try { p2 = RewiredBtnDown(1, 3) || Input.GetKeyDown(KeyCode.Joystick2Button3); } catch { p2 = false; }
                try { p1 = RewiredBtnDown(0, 3) || Input.GetKeyDown(KeyCode.Joystick1Button3); } catch { p1 = false; }
                try { if (Plugin.P2SourceStatic != null && Plugin.P2SourceStatic.InventoryDown()) p2 = true; } catch { }
                return p2 && !p1;
            }
            catch { return false; }
        }

        internal static bool RewiredBtnDown(int joyIdx, int btn)
        {
            try
            {
                Type t = Type.GetType("Rewired.ReInput, Rewired_Core");
                if (ReferenceEquals(t, null)) return false;
                System.Reflection.PropertyInfo cp = t.GetProperty("controllers");
                if (ReferenceEquals(cp, null)) return false;
                object co = cp.GetValue(null, null);
                if (ReferenceEquals(co, null)) return false;
                object sticks = null;
                try
                {
                    System.Reflection.PropertyInfo jp = co.GetType().GetProperty("Joysticks");
                    if (!ReferenceEquals(jp, null)) sticks = jp.GetValue(co, null);
                }
                catch { sticks = null; }
                if (ReferenceEquals(sticks, null)) return false;
                int count = 0;
                bool hasCount = false;
                try
                {
                    System.Reflection.PropertyInfo pCount = sticks.GetType().GetProperty("Count");
                    if (!ReferenceEquals(pCount, null))
                    {
                        object c = pCount.GetValue(sticks, null);
                        if (c is int) { count = (int)c; hasCount = true; }
                    }
                }
                catch { }
                if (hasCount && joyIdx >= count) return false;
                object joy = null;
                try
                {
                    System.Reflection.MethodInfo gi = sticks.GetType().GetMethod("get_Item", new Type[] { typeof(int) });
                    if (!ReferenceEquals(gi, null)) joy = gi.Invoke(sticks, new object[] { joyIdx });
                }
                catch { joy = null; }
                if (ReferenceEquals(joy, null)) return false;
                try
                {
                    System.Reflection.MethodInfo gbd = joy.GetType().GetMethod("GetButtonDown", new Type[] { typeof(int) });
                    if (!ReferenceEquals(gbd, null))
                    {
                        object r = gbd.Invoke(joy, new object[] { btn });
                        if (r is bool && (bool)r) return true;
                    }
                }
                catch { }
                return false;
            }
            catch { return false; }
        }

        /// <summary>Chamado de Plugin.Update: Triangle do Joy2 abre o inventario como P2 (uma sessao por vez).</summary>
        public static void PollP2Trigger()
        {
            try
            {
                bool p2active = false;
                try { p2active = PlayerRegistry.IsP2Active; } catch { p2active = false; }
                if (!p2active) return;
                // Auto-limpeza: dono orfao de sessao ja fechada (fecha via Action_InGame/MenuBack).
                if ((object)CurrentInventoryUser != null && !IsInventoryActive())
                {
                    try { ClearInventoryUser(); } catch { }
                }
                if (IsInventoryActive()) return;
                bool level = false;
                bool edge = false;
                try { edge = P2InventoryEdge(out level); } catch { edge = false; }
                if (!edge) return;
                // P1 priority: a P1 Y press misread as P2 (Steam slot shuffle / Rewired
                // aggregate) must not open a P2 inventory session on the same frame
                // vanilla P1 handles pickup-vs-inventory. Only proceed when the strict
                // P2 pad really went down. Both-pressed-same-frame still proceeds so
                // each player gets their own pickup.
                try
                {
                    bool strictP2 = false;
                    try { strictP2 = IsStrictP2YDown(); } catch { strictP2 = false; }
                    // Edge latch above is level-based; GetButtonDown edges are gone by
                    // now, so recompute strict from held state as a fallback: if the
                    // P2 pad is not held at all, this edge came from P1 aliasing.
                    if (!strictP2)
                    {
                        bool p2Held = false;
                        try
                        {
                            if (PadRouter.IsBound) p2Held = PadRouter.IsP2ButtonHeld(3);
                            else p2Held = Input.GetKey(KeyCode.Joystick2Button3);
                        }
                        catch { p2Held = false; }
                        if (!p2Held) return;
                    }
                }
                catch { }
                if (!IsGameNormalPhase()) return;
                try
                {
                    if (TimeController.instance != null && TimeController.instance.IsGamePaused()) return;
                }
                catch { }
                try
                {
                    if (InputController.instance != null && InputController.instance.AreControlsLocked()) return;
                }
                catch { }
                try
                {
                    if ((object)GameController.instance != null && GameController.instance.HasMenuOpen()) return;
                }
                catch { }
                try
                {
                    if (GlobalFlagsController.instance != null && !GlobalFlagsController.instance.IsFlagTrue(StringLibrary.IntroWorldRevealed)) return;
                }
                catch { }
                PlayerController p2 = null;
                try { p2 = PlayerRegistry.P2; } catch { p2 = null; }
                if ((object)p2 == null) return;
                try { SetInventoryUser(p2); } catch { }
                // SEM swap: a abertura roda sempre como P1 (instance intocado), caminho
                // identico ao vanilla. So garante que o singleton nao esta preso no P2.
                try { EnsureP1Instance(); } catch { }
                // Prioridade P1: alt-interact do P2 primeiro (usa o proprio targetActor
                // do P2, sem precisar do singleton); so abre inventario se falhar.
                bool altDone = false;
                try { altDone = p2.AttemptAlternativeInteraction(); } catch { altDone = false; }
                if (altDone)
                {
                    try { ClearInventoryUser(); } catch { }
                    return;
                }
                try
                {
                    if ((object)GameController.instance != null) GameController.instance.Action_InGameInventory(0, MenuTemplate.TransitionDirection.UP);
                }
                catch { }
                // Se recusou (gates do vanilla), so limpa o dono (instance nunca foi tocado).
                try
                {
                    if (!IsInventoryActive())
                    {
                        ClearInventoryUser();
                    }
                    else { try { Debug.Log("[YonderMultiplayerMod] P2 opened inventory"); } catch { } }
                }
                catch { }
            }
            catch { }
        }

        // ---------- Leitura de input P1 (supressao de leak) ----------

        internal static bool IsP1InventoryDown()
        {
            try
            {
                if (PadRouter.IsBound)
                {
                    try { if (Input.GetKeyDown(KeyCode.Tab)) return true; } catch { }
                    try { if (PadRouter.IsP1ButtonDown(3)) return true; } catch { }
                    return false;
                }
            } catch { }
            // Teclado Tab + Triangle do pad 1 (Joy1Button3 / Rewired joy 0 btn 3).
            try { if (Input.GetKeyDown(KeyCode.Tab)) return true; } catch { }
            try { if (Input.GetKeyDown(KeyCode.Joystick1Button3)) return true; } catch { }
            try { if (RewiredBtnDown(0, 3)) return true; } catch { }
            return false;
        }

        internal static bool IsP2InventoryDown()
        {
            try
            {
                if (PadRouter.IsBound)
                {
                    try { if (PadRouter.IsP2ButtonDown(3)) return true; } catch { }
                    try { if (Plugin.P2SourceStatic != null && Plugin.P2SourceStatic.InventoryDown()) return true; } catch { }
                    return false;
                }
            } catch { }
            try { if (Plugin.P2SourceStatic != null && Plugin.P2SourceStatic.InventoryDown()) return true; } catch { }
            try { if (RewiredBtnDown(1, 3)) return true; } catch { }
            try { if (Input.GetKeyDown(KeyCode.Joystick2Button3)) return true; } catch { }
            return false;
        }
    }

    // Marca o dono P1 quando o vanilla abre (trigger do P2 pre-marca o P2 antes).
    [HarmonyPatch(typeof(GameController), "Action_InGameInventory")]
    internal static class Patch_GameController_Action_InGameInventory_Owner
    {
        static void Postfix()
        {
            try
            {
                if ((object)P2InventoryPatch.CurrentInventoryUser != null) return;
                bool invPhase = false;
                try
                {
                    if ((object)GameController.instance != null)
                    {
                        object ph = GameController.instance.GetGamePhase();
                        if (!ReferenceEquals(ph, null)) invPhase = ph.ToString() == "INVENTORY";
                    }
                }
                catch { invPhase = false; }
                if (!invPhase) return;
                PlayerController p1 = null;
                try { p1 = PlayerRegistry.P1; } catch { p1 = null; }
                if ((object)p1 == null) return;
                P2InventoryPatch.SetInventoryUser(p1);
            }
            catch { }
        }
    }

    // Sem swap nos ticks do menu: a sessao abre e opera sempre como P1
    // (instance intocado), entao nao ha nada para trocar/restaurar aqui.
    // A unica escrita no singleton e a cura one-way em EnsureP1Instance,
    // chamada na abertura e na limpeza.

    // Limpeza do dono ao fechar. Inventario fecha via Action_InGame direto
    // (UIMenu_PlayerInventory MenuBack); OnCancelAction e rede de seguranca.
    [HarmonyPatch(typeof(GameController), "Action_InGame")]
    internal static class Patch_GameController_Action_InGame_InventoryClear
    {
        static void Postfix()
        {
            try
            {
                if ((object)P2InventoryPatch.CurrentInventoryUser == null) return;
                bool stillInv = false;
                try { stillInv = P2InventoryPatch.IsInventoryActive(); } catch { stillInv = true; }
                if (!stillInv) P2InventoryPatch.ClearInventoryUser();
            }
            catch { }
        }
    }

    // Rede de seguranca: qualquer cancel que tire da fase INVENTORY limpa dono orfao.
    [HarmonyPatch(typeof(GameController), "Action_OnCancelAction")]
    internal static class Patch_GameController_Action_OnCancelAction_InventoryClear
    {
        static void Postfix()
        {
            try
            {
                if ((object)P2InventoryPatch.CurrentInventoryUser == null) return;
                bool stillInv = false;
                try { stillInv = P2InventoryPatch.IsInventoryActive(); } catch { stillInv = true; }
                if (!stillInv) P2InventoryPatch.ClearInventoryUser();
            }
            catch { }
        }
    }

    // Abertura: bloqueia o leak do Triangle do P2 no poll agregado vanilla
    // (Rewired player 0 agrega os dois pads). P2 abre via PollP2Trigger (Update).
    // (InteractAlternative ja tem guarda P1-only em P2InputGuard; o P2 consome o
    // proprio Triangle via PollP2Trigger com prioridade alt-primeiro.)
    [HarmonyPatch(typeof(InputController), "PollInput_PlayerMenu")]
    internal static class Patch_InputController_PollInput_PlayerMenu_P1Only
    {
        static bool Prefix(InputController __instance, ref bool __result)
        {
            try
            {
                if (ReferenceEquals(__instance, null)) return true;
                bool active = false;
                try { active = PlayerRegistry.IsP2Active; } catch { active = false; }
                if (!active) return true;
                bool p1 = false;
                bool p2 = false;
                try { p1 = P2InventoryPatch.IsP1InventoryDown(); } catch { p1 = false; }
                try { p2 = P2InventoryPatch.IsP2InventoryDown(); } catch { p2 = false; }
                if (p2 && !p1)
                {
                    __result = false;
                    return false;
                }
                return true;
            }
            catch { return true; }
        }
    }
}
