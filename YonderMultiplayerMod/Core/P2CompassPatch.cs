using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace YonderMultiplayerMod.Core
{
    /// <summary>
    /// Bussola do P2 (uma sessao por vez) + dono livre para o outro andar.
    /// Vanilla: Event_Compass usa PlayerController.instance (P1), trava InputController(All),
    /// poe gamePhase=COMPASS (Tick pula LocomoteUpdate p/ TODO MUNDO) e EnableCompassCamera
    /// dispara SplitScreen.IsCinematicNow -> CoopPlayer.ShouldPauseDrive pausa o P2.
    /// Este patch segue o padrao P2FishingPatch: CurrentCompassUser + swap de instance
    /// nos ticks do evento + isencao do nao-dono (drive + Tick + lock).
    /// Camera: nao tocada (split ja e per-player).
    /// net35 Unity 5.6 CLR2 — try/catch + ReferenceEquals em tudo.
    /// </summary>
    public static class P2CompassPatch
    {
        public static PlayerController CurrentCompassUser = null;

        private static PlayerController _savedInstance = null;
        private static bool _patched = false;
        private static readonly object _lock = new object();
        private static FieldInfo _instanceField = null;
        private static MethodInfo _animUpdateMethod = null;
        private static bool _animUpdateTried = false;
        // Livre-passagem do FixedTick do nao-dono: setado no Prefix, lido no
        // IsGamePhase_Normal, limpo no Postfix. Mesma thread, sequencial.
        internal static bool _fixedTickFreePass = false;

        public static void EnsurePatched()
        {
            try
            {
                lock (_lock)
                {
                    if (_patched) return;
                    try { _instanceField = typeof(PlayerController).GetField("instance", BindingFlags.Static | BindingFlags.Public); } catch { _instanceField = null; }
                    Harmony harmony = new Harmony("com.seuusuario.yondermultiplayer.p2compass");
                    try { PatchCoordinator.EnsureAssemblyPatched(harmony); }
                    catch (Exception ex)
                    {
                        try { Debug.Log("[YonderMultiplayerMod] P2CompassPatch PatchAll failed: " + ex.GetType().Name + ": " + ex.Message); } catch { }
                        try { PatchCoordinator.EnsureAssemblyPatched(harmony); } catch { }
                    }
                    _patched = true;
                    try { Debug.Log("[YonderMultiplayerMod] P2CompassPatch Harmony patches applied"); } catch { }
                }
            }
            catch { }
        }

        internal static bool IsCompassActive()
        {
            try
            {
                if (GameController.instance == null) return false;
                return GameController.instance.HasActiveEventSequence(EventSequence.EventSequenceType.PLAYER_COMPASS);
            }
            catch { return false; }
        }

        internal static bool IsOwnerP2()
        {
            try
            {
                if ((object)CurrentCompassUser == null) return false;
                return P2InputGuard.IsP2Instance(CurrentCompassUser);
            }
            catch { return false; }
        }

        internal static void SetCompassUser(PlayerController pc)
        {
            try { CurrentCompassUser = pc; } catch { }
            try
            {
                string arg = "null";
                try { if ((object)pc != null && (object)pc.gameObject != null) arg = pc.gameObject.name; } catch { }
                Debug.Log(string.Format("[YonderMultiplayerMod] Compass user set to {0} id={1}", arg, ((object)pc != null) ? pc.GetInstanceID() : 0));
            }
            catch { }
        }

        internal static void ClearCompassUser()
        {
            try
            {
                if ((object)CurrentCompassUser != null) Debug.Log(string.Format("[YonderMultiplayerMod] Compass user cleared was {0}", CurrentCompassUser.GetInstanceID()));
            }
            catch { }
            try
            {
                // Devolve selecao do P2 ao log compartilhado (menu escreve no P1
                // na maior parte dos ticks; isto cobre escritas do lado do evento).
                if ((object)CurrentCompassUser != null && P2InputGuard.IsP2Instance(CurrentCompassUser))
                {
                    PlayerController p1 = null;
                    try { p1 = ResolveP1(); } catch { p1 = null; }
                    if ((object)p1 != null && !ReferenceEquals(p1, CurrentCompassUser))
                    {
                        try { p1.selectedQuest = CurrentCompassUser.selectedQuest; } catch { }
                    }
                }
            }
            catch { }
            try { CurrentCompassUser = null; } catch { }
            try { _savedInstance = null; } catch { }
            try { _step3Fails = 0; } catch { }
        }

        internal static int _step3Fails = 0;

        /// <summary>
        /// True quando o P2 NAO deve dirigir polls de menu compartilhados:
        /// sessao de bussola ativa com dono conhecido que nao e o P2.
        /// P2 dono => false (opera o proprio menu). Sem sessao/cine => false.
        /// </summary>
        internal static bool BlockP2MenuInput()
        {
            try
            {
                if (!IsCompassActive()) return false;
                if ((object)CurrentCompassUser == null) return false;
                bool ownerP2 = false;
                try { ownerP2 = IsOwnerP2(); } catch { ownerP2 = false; }
                return !ownerP2;
            }
            catch { return false; }
        }

        /// <summary>
        /// True quando os polls de menu devem carregar SOMENTE o input do P2,
        /// descartando o do P1/vanilla: sessao de bussola com dono P2.
        /// (BlockP2MenuInput cobre a direcao oposta; gate nao basta aqui porque
        /// o P1 chega pelos polls vanilla, nao pelos ORs do mod.)
        /// </summary>
        internal static bool RouteMenuToP2Only()
        {
            try
            {
                if (!IsCompassActive()) return false;
                if ((object)CurrentCompassUser == null) return false;
                bool ownerP2 = false;
                try { ownerP2 = IsOwnerP2(); } catch { ownerP2 = false; }
                return ownerP2;
            }
            catch { return false; }
        }

        internal static void ShareQuestLog(PlayerController p2)
        {
            // O clone nao herda o array quests de forma confiavel (Step3 NRE);
            // compartilha a referencia do P1 (design de log compartilhado).
            try
            {
                if ((object)p2 == null) return;
                PlayerController p1 = null;
                try { p1 = ResolveP1(); } catch { p1 = null; }
                if ((object)p1 == null || ReferenceEquals(p1, p2)) return;
                int n = -1;
                try
                {
                    if (!ReferenceEquals(p1.quests, null)) { p2.quests = p1.quests; n = p1.quests.Length; }
                }
                catch { n = -1; }
                try { p2.selectedQuest = p1.selectedQuest; } catch { }
                try { Debug.Log(string.Format("[YonderMultiplayerMod] Compass quest log shared to P2 quests={0}", n)); } catch { }
            }
            catch { }
        }

        internal static PlayerController ResolveP1()
        {
            // PlayerRegistry.P1 == PlayerController.instance, que durante o swap
            // aponta para o P2. Aqui resolve o P1 real: o que NAO e P2.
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

        internal static bool TrySwapIn()
        {
            try
            {
                if ((object)CurrentCompassUser == null) return false;
                if (!IsCompassActive()) { ClearCompassUser(); return false; }
                // Menu escreve selectedQuest no P1; evento le no dono (P2).
                // Espelha a cada tick para a trilha acompanhar a selecao.
                try
                {
                    if (P2InputGuard.IsP2Instance(CurrentCompassUser))
                    {
                        PlayerController p1 = null;
                        try { p1 = ResolveP1(); } catch { p1 = null; }
                        if ((object)p1 != null) { try { CurrentCompassUser.selectedQuest = p1.selectedQuest; } catch { } }
                    }
                }
                catch { }
                if (_instanceField == null)
                {
                    try { _instanceField = typeof(PlayerController).GetField("instance", BindingFlags.Static | BindingFlags.Public); } catch { _instanceField = null; }
                    if (_instanceField == null) return false;
                }
                PlayerController cur = null;
                try { cur = (PlayerController)_instanceField.GetValue(null); } catch { cur = null; }
                if ((object)cur == null) { try { cur = ResolveP1(); } catch { cur = null; } }
                // Auto-cura: instance presa no P2 de sessao anterior.
                try
                {
                    bool curIsP2 = false;
                    try { curIsP2 = (object)cur != null && P2InputGuard.IsP2Instance(cur); } catch { curIsP2 = false; }
                    if (curIsP2)
                    {
                        PlayerController healed = null;
                        try { healed = ResolveP1(); } catch { healed = null; }
                        if ((object)healed != null)
                        {
                            try { _instanceField.SetValue(null, healed); } catch { }
                            try { Debug.Log("[YonderMultiplayerMod] Compass healed stuck P2 instance back to P1"); } catch { }
                            cur = healed;
                        }
                    }
                }
                catch { }
                if ((object)cur == CurrentCompassUser) return false;
                try
                {
                    bool curIsP2b = false;
                    try { curIsP2b = (object)cur != null && P2InputGuard.IsP2Instance(cur); } catch { curIsP2b = false; }
                    if (curIsP2b) return false;
                }
                catch { }
                _savedInstance = cur;
                try { _instanceField.SetValue(null, CurrentCompassUser); } catch { return false; }
                return true;
            }
            catch { return false; }
        }

        internal static void TrySwapOut()
        {
            try
            {
                if (_instanceField == null) return;
                PlayerController cur = null;
                try { cur = (PlayerController)_instanceField.GetValue(null); } catch { cur = null; }
                bool isOwner = false;
                try { isOwner = (object)cur != null && (object)cur == CurrentCompassUser; } catch { isOwner = false; }
                bool isStuckP2 = false;
                try { isStuckP2 = (object)cur != null && P2InputGuard.IsP2Instance(cur) && !IsCompassActive(); } catch { isStuckP2 = false; }
                if (!isOwner && !isStuckP2) { _savedInstance = null; return; }
                PlayerController restore = _savedInstance;
                try
                {
                    bool badRestore = false;
                    try { badRestore = (object)restore == null || P2InputGuard.IsP2Instance(restore); } catch { badRestore = false; }
                    if (badRestore) restore = ResolveP1();
                }
                catch { }
                if ((object)restore != null) { try { _instanceField.SetValue(null, restore); } catch { } }
                _savedInstance = null;
                try { if (!IsCompassActive()) ClearCompassUser(); } catch { }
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

        /// <summary>Chamado de Plugin.Update: Joy2 DPad-Up abre a bussola como P2 (uma sessao por vez).</summary>
        public static void PollP2Trigger()
        {
            try
            {
                bool p2active = false;
                try { p2active = PlayerRegistry.IsP2Active; } catch { p2active = false; }
                if (!p2active) return;
                if (IsCompassActive()) return;
                if (!IsGameNormalPhase()) return;
                try
                {
                    Type tcType = Type.GetType("TimeController, Assembly-CSharp");
                    if (!ReferenceEquals(tcType, null))
                    {
                        System.Reflection.PropertyInfo tcProp = tcType.GetProperty("instance", BindingFlags.Public | BindingFlags.Static);
                        if (!ReferenceEquals(tcProp, null))
                        {
                            object tcInst = tcProp.GetValue(null, null);
                            if (!ReferenceEquals(tcInst, null))
                            {
                                System.Reflection.MethodInfo isPaused = tcType.GetMethod("IsGamePaused", BindingFlags.Public | BindingFlags.Instance);
                                if (!ReferenceEquals(isPaused, null))
                                {
                                    object r = isPaused.Invoke(tcInst, null);
                                    if (r is bool && (bool)r) return;
                                }
                            }
                        }
                    }
                }
                catch { }
                bool pressed = false;
                try { if (Plugin.P2SourceStatic != null && Plugin.P2SourceStatic.CompassDown()) pressed = true; } catch { }
                if (!pressed) return;
                PlayerController p2 = null;
                try { p2 = PlayerRegistry.P2; } catch { p2 = null; }
                if ((object)p2 == null) return;
                bool canUse = false;
                bool canOpen = false;
                try { canUse = p2.CanUseCompass(); } catch { canUse = false; }
                try { canOpen = p2.CanOpenCompass(); } catch { canOpen = false; }
                if (!canUse || !canOpen) return;
                try { SetCompassUser(p2); } catch { }
                try { ShareQuestLog(p2); } catch { }
                try { _step3Fails = 0; } catch { }
                bool swapped = false;
                try
                {
                    if (_instanceField == null) _instanceField = typeof(PlayerController).GetField("instance", BindingFlags.Static | BindingFlags.Public);
                    if (_instanceField != null)
                    {
                        object cur = null;
                        try { cur = _instanceField.GetValue(null); } catch { cur = null; }
                        if ((object)cur != (object)p2)
                        {
                            // Self-heal: se a instance ficou presa no P2, resolve o P1 real.
                            bool curIsP2 = false;
                            try { curIsP2 = (object)cur != null && P2InputGuard.IsP2Instance(cur as PlayerController); } catch { curIsP2 = false; }
                            if (curIsP2)
                            {
                                try
                                {
                                    PlayerController healed = ResolveP1();
                                    if ((object)healed != null)
                                    {
                                        _instanceField.SetValue(null, healed);
                                        cur = healed;
                                        try { Debug.Log("[YonderMultiplayerMod] Compass healed stuck P2 instance before P2 open"); } catch { }
                                    }
                                }
                                catch { }
                            }
                            _savedInstance = cur as PlayerController;
                            try
                            {
                                bool badBase = false;
                                try { badBase = (object)_savedInstance == null || P2InputGuard.IsP2Instance(_savedInstance); } catch { badBase = false; }
                                if (badBase) _savedInstance = ResolveP1();
                            }
                            catch { }
                            _instanceField.SetValue(null, p2);
                            swapped = true;
                        }
                    }
                }
                catch { swapped = false; }
                try
                {
                    if ((object)GameController.instance != null) GameController.instance.Action_PlayerCompass();
                }
                catch { }
                // Se recusou (gates), desfaz swap + dono.
                try
                {
                    if (!IsCompassActive())
                    {
                        if (swapped && _instanceField != null)
                        {
                            try
                            {
                                PlayerController restore = _savedInstance;
                                try
                                {
                                    bool badR = false;
                                    try { badR = (object)restore == null || P2InputGuard.IsP2Instance(restore); } catch { badR = false; }
                                    if (badR) restore = ResolveP1();
                                }
                                catch { }
                                if ((object)restore != null) _instanceField.SetValue(null, restore);
                            }
                            catch { }
                        }
                        ClearCompassUser();
                    }
                    else { try { Debug.Log("[YonderMultiplayerMod] P2 opened compass"); } catch { } }
                }
                catch { }
            }
            catch { }
        }

        /// <summary>Chamado de Plugin.Update: P1 anda livre enquanto o P2 usa a bussola.</summary>
        public static void TickP1Drive()
        {
            try
            {
                if (!IsCompassActive()) return;
                if ((object)CurrentCompassUser == null) return;
                if (!IsOwnerP2()) return;
                PlayerController p1 = null;
                try { p1 = ResolveP1(); } catch { p1 = null; }
                if ((object)p1 == null) return;
                if (ReferenceEquals(p1, CurrentCompassUser)) return;
                float mx = 0f;
                float my = 0f;
                try { if (Plugin.P1SourceStatic != null) mx = Plugin.P1SourceStatic.MoveX(); } catch { mx = 0f; }
                try { if (Plugin.P1SourceStatic != null) my = Plugin.P1SourceStatic.MoveY(); } catch { my = 0f; }
                try { mx = Mathf.Clamp(mx, -1f, 1f); my = Mathf.Clamp(my, -1f, 1f); } catch { }
                try { p1.Action_SetHorVertAxis(mx, my); } catch { }
                bool jump = false;
                try { if (Plugin.P1SourceStatic != null) jump = Plugin.P1SourceStatic.JumpDown(); } catch { jump = false; }
                if (jump) { try { if (!ReferenceEquals(p1.loco, null)) p1.loco.QueueJump(); } catch { } }
            }
            catch { }
        }

        internal static void RunAnimUpdate(PlayerController pc)
        {
            try
            {
                if (!_animUpdateTried)
                {
                    _animUpdateTried = true;
                    try { _animUpdateMethod = typeof(PlayerController).GetMethod("AnimUpdate", BindingFlags.NonPublic | BindingFlags.Instance); } catch { _animUpdateMethod = null; }
                }
                if (ReferenceEquals(_animUpdateMethod, null)) return;
                try { _animUpdateMethod.Invoke(pc, null); } catch { }
            }
            catch { }
        }

        internal static bool TryGetP1ForP2(PlayerController inst, out PlayerController p1)
        {
            p1 = null;
            try
            {
                if ((object)inst == null) return false;
                bool isP2 = false;
                try { isP2 = P2InputGuard.IsP2Instance(inst); } catch { isP2 = false; }
                if (!isP2) return false;
                try { p1 = ResolveP1(); } catch { p1 = null; }
                if ((object)p1 == null) return false;
                if (ReferenceEquals(p1, inst)) return false;
                return true;
            }
            catch { p1 = null; return false; }
        }
    }

    [HarmonyPatch(typeof(EventSequence), "TickSequence")]
    internal static class Patch_EventSequence_TickSequence_CompassSwap
    {
        private static int _lastLogStep = -999;
        private static float _nextTickLogTime = 0f;

        static void LogTickProbe(EventSequence ev)
        {
            // Diagnostico temporario: passo/instancia por tick da bussola.
            try
            {
                int step = -1;
                bool first = false;
                try
                {
                    FieldInfo f = typeof(EventSequence).GetField("sequenceStep", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    if (!ReferenceEquals(f, null))
                    {
                        object ss = null;
                        try { ss = f.GetValue(ev); } catch { ss = null; }
                        if (!ReferenceEquals(ss, null))
                        {
                            MethodInfo gm = ss.GetType().GetMethod("GetCurrentStepNum", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                            if (!ReferenceEquals(gm, null))
                            {
                                object sv = null;
                                try { sv = gm.Invoke(ss, null); } catch { sv = null; }
                                if (sv is int) step = (int)sv;
                            }
                            MethodInfo fm = ss.GetType().GetMethod("IsFirstTick", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                            if (!ReferenceEquals(fm, null))
                            {
                                object fv = null;
                                try { fv = fm.Invoke(ss, null); } catch { fv = null; }
                                if (fv is bool) first = (bool)fv;
                            }
                        }
                    }
                }
                catch { }
                string instName = "?";
                try
                {
                    PlayerController inst = PlayerController.instance;
                    if (!ReferenceEquals(inst, null) && !ReferenceEquals(inst.gameObject, null)) instName = inst.gameObject.name;
                }
                catch { instName = "err"; }
                float now = 0f;
                try { now = Time.realtimeSinceStartup; } catch { now = 0f; }
                bool changed = false;
                try { changed = step != _lastLogStep; } catch { changed = true; }
                if (changed || now >= _nextTickLogTime)
                {
                    try { _lastLogStep = step; } catch { }
                    try { _nextTickLogTime = now + 2f; } catch { }
                    try { Debug.Log(string.Format("[YonderMultiplayerMod] Compass tick step={0} first={1} inst={2}", step, first, instName)); } catch { }
                }
            }
            catch { }
        }

        static void Prefix(EventSequence __instance)
        {
            try
            {
                if ((object)__instance == null) return;
                if (__instance.type != EventSequence.EventSequenceType.PLAYER_COMPASS) return;
                try { LogTickProbe(__instance); } catch { }
                P2CompassPatch.TrySwapIn();
            }
            catch { }
        }
        static void Postfix(EventSequence __instance)
        {
            try
            {
                if ((object)__instance == null) return;
                if (__instance.type != EventSequence.EventSequenceType.PLAYER_COMPASS) return;
                P2CompassPatch.TrySwapOut();
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(EventSequence), "EndEvent")]
    internal static class Patch_EventSequence_EndEvent_CompassClear
    {
        static void Postfix(EventSequence __instance)
        {
            try
            {
                if ((object)__instance == null) return;
                if (__instance.type != EventSequence.EventSequenceType.PLAYER_COMPASS) return;
                // Restaura ANTES de limpar: Clear zera _savedInstance e o fallback
                // PlayerRegistry.P1 aponta para o P2 durante o swap.
                try { P2CompassPatch.TrySwapOut(); } catch { }
                P2CompassPatch.ClearCompassUser();
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(Event_Compass), "SequenceStep3")]
    internal static class Patch_EventCompass_Step3_Guard
    {
        static Exception Finalizer(Exception __exception, Event_Compass __instance)
        {
            try
            {
                if (ReferenceEquals(__exception, null))
                {
                    try { P2CompassPatch._step3Fails = 0; } catch { }
                    return null;
                }
                bool ours = false;
                try { ours = P2CompassPatch.IsCompassActive() && (object)P2CompassPatch.CurrentCompassUser != null && P2CompassPatch.IsOwnerP2(); } catch { ours = false; }
                if (!ours) return __exception;
                int n = 0;
                try { n = ++P2CompassPatch._step3Fails; } catch { n = 99; }
                try { Debug.Log(string.Format("[YonderMultiplayerMod] Compass Step3 fault x{0} (P2 owner): {1}: {2}", n, __exception.GetType().Name, __exception.Message)); } catch { }
                if (n >= 3)
                {
                    try { Debug.Log("[YonderMultiplayerMod] Compass Step3 closing event after repeated faults"); } catch { }
                    try { if (!ReferenceEquals(__instance, null)) __instance.EndEvent(); } catch { }
                    try { P2CompassPatch.ClearCompassUser(); } catch { }
                }
                return null;
            }
            catch { return __exception; }
        }
    }

    // Leituras de inventario/quest delegadas ao P1 quando o receptor e o P2.
    // O clone nao herda inventarios validos; qualquer leitor global via
    // singleton (ticks de quest, HUD, menu) NRE quando instance == P2.
    // Mesmo padrao dos guards de quest do P2FishingPatch. So leitura.
    [HarmonyPatch(typeof(PlayerController), "HasItem", new Type[] { typeof(IngredientTypes) })]
    internal static class Patch_PlayerController_HasItem_P2Delegate
    {
        static bool Prefix(PlayerController __instance, IngredientTypes item, ref bool __result)
        {
            try
            {
                PlayerController p1 = null;
                if (P2CompassPatch.TryGetP1ForP2(__instance, out p1))
                {
                    try { __result = p1.HasItem(item); return false; } catch { __result = false; return false; }
                }
            }
            catch { }
            return true;
        }
    }

    [HarmonyPatch(typeof(PlayerController), "HasItem", new Type[] { typeof(IngredientTypes), typeof(int) })]
    internal static class Patch_PlayerController_HasItemMin_P2Delegate
    {
        static bool Prefix(PlayerController __instance, IngredientTypes item, int minNum, ref bool __result)
        {
            try
            {
                PlayerController p1 = null;
                if (P2CompassPatch.TryGetP1ForP2(__instance, out p1))
                {
                    try { __result = p1.HasItem(item, minNum); return false; } catch { __result = false; return false; }
                }
            }
            catch { }
            return true;
        }
    }

    [HarmonyPatch(typeof(PlayerController), "ItemCount", new Type[] { typeof(IngredientTypes) })]
    internal static class Patch_PlayerController_ItemCount_P2Delegate
    {
        static bool Prefix(PlayerController __instance, IngredientTypes item, ref int __result)
        {
            try
            {
                PlayerController p1 = null;
                if (P2CompassPatch.TryGetP1ForP2(__instance, out p1))
                {
                    try { __result = p1.ItemCount(item); return false; } catch { __result = 0; return false; }
                }
            }
            catch { }
            return true;
        }
    }

    [HarmonyPatch(typeof(PlayerController), "HasToolType", new Type[] { typeof(IngredientUsageClass) })]
    internal static class Patch_PlayerController_HasToolType_P2Delegate
    {
        static bool Prefix(PlayerController __instance, IngredientUsageClass classType, ref bool __result)
        {
            try
            {
                PlayerController p1 = null;
                if (P2CompassPatch.TryGetP1ForP2(__instance, out p1))
                {
                    try { __result = p1.HasToolType(classType); return false; } catch { __result = false; return false; }
                }
            }
            catch { }
            return true;
        }
    }

    [HarmonyPatch(typeof(PlayerController), "GetInventoryForType", new Type[] { typeof(IngredientTypes) })]
    internal static class Patch_PlayerController_GetInventoryForType_P2Delegate
    {
        static bool Prefix(PlayerController __instance, IngredientTypes type, ref Inventory __result)
        {
            try
            {
                PlayerController p1 = null;
                if (P2CompassPatch.TryGetP1ForP2(__instance, out p1))
                {
                    try { __result = p1.GetInventoryForType(type); return false; } catch { return true; }
                }
            }
            catch { }
            return true;
        }
    }

    [HarmonyPatch(typeof(PlayerController), "GetItemInventory", new Type[] { })]
    internal static class Patch_PlayerController_GetItemInventory_P2Delegate
    {
        static bool Prefix(PlayerController __instance, ref Inventory __result)
        {
            try
            {
                PlayerController p1 = null;
                if (P2CompassPatch.TryGetP1ForP2(__instance, out p1))
                {
                    try { __result = p1.GetItemInventory(); return false; } catch { return true; }
                }
            }
            catch { }
            return true;
        }
    }

    [HarmonyPatch(typeof(PlayerController), "GetKeyItemInventory", new Type[] { })]
    internal static class Patch_PlayerController_GetKeyItemInventory_P2Delegate
    {
        static bool Prefix(PlayerController __instance, ref Inventory __result)
        {
            try
            {
                PlayerController p1 = null;
                if (P2CompassPatch.TryGetP1ForP2(__instance, out p1))
                {
                    try { __result = p1.GetKeyItemInventory(); return false; } catch { return true; }
                }
            }
            catch { }
            return true;
        }
    }

    [HarmonyPatch(typeof(GameController), "Action_PlayerCompass")]
    internal static class Patch_GameController_Action_PlayerCompass_Owner
    {
        static void Postfix()
        {
            try
            {
                if ((object)P2CompassPatch.CurrentCompassUser != null) return;
                bool compassPhase = false;
                try
                {
                    if ((object)GameController.instance != null)
                    {
                        object ph = GameController.instance.GetGamePhase();
                        if (!ReferenceEquals(ph, null)) compassPhase = ph.ToString() == "COMPASS";
                    }
                }
                catch { compassPhase = false; }
                if (!compassPhase) return;
                PlayerController p1 = null;
                try { p1 = PlayerRegistry.P1; } catch { p1 = null; }
                if ((object)p1 == null) return;
                P2CompassPatch.SetCompassUser(p1);
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(CoopPlayer), "ShouldPauseDrive")]
    internal static class Patch_CoopPlayer_ShouldPauseDrive_CompassFree
    {
        static bool Prefix(ref bool __result)
        {
            try
            {
                bool active = false;
                try { active = P2CompassPatch.IsCompassActive(); } catch { active = false; }
                if (!active) return true;
                if ((object)P2CompassPatch.CurrentCompassUser == null) return true;
                // Bussola ativa com dono conhecido: pausa o drive so se o dono for o P2.
                // P1 dono => P2 (nao-dono) continua andando.
                bool ownerP2 = false;
                try { ownerP2 = P2CompassPatch.IsOwnerP2(); } catch { ownerP2 = false; }
                __result = ownerP2;
                return false;
            }
            catch { return true; }
        }
    }

    [HarmonyPatch(typeof(PlayerController), "Tick")]
    internal static class Patch_PlayerController_Tick_CompassFreeNonOwner
    {        static void Postfix(PlayerController __instance)
        {
            try
            {
                if (ReferenceEquals(__instance, null)) return;
                bool active = false;
                try { active = P2CompassPatch.IsCompassActive(); } catch { active = false; }
                if (!active) return;
                if ((object)P2CompassPatch.CurrentCompassUser == null) return;
                if (ReferenceEquals(__instance, P2CompassPatch.CurrentCompassUser)) return;
                // So compensa se o Tick vanilla pulou a locomocao (fase != NORMAL).
                bool normal = false;
                try { if ((object)GameController.instance != null) normal = GameController.instance.IsGamePhase_Normal(); } catch { normal = false; }
                if (normal) return;
                bool paused = false;
                try { if ((object)TimeController.instance != null) paused = TimeController.instance.IsGamePaused(); } catch { paused = false; }
                if (paused) return;
                float dt = 0f;
                try { dt = TimeController.instance.GetGameTimeDelta(); } catch { dt = 0f; }
                if (dt <= 0f) return;
                try { if (!ReferenceEquals(__instance.loco, null)) __instance.loco.LocomoteUpdate(dt); } catch { }
                try { P2CompassPatch.RunAnimUpdate(__instance); } catch { }
                try { __instance.UpdateInteractionTarget(); } catch { }
            }
            catch { }
        }
    }

    // O movimento real acontece no FixedTick (EvaluatePlayerInput + loco.Locomote),
    // que o vanilla pula quando phase != NORMAL. O livre-passo abaixo deixa o
    // nao-dono rodar o loop vanilla exato sem duplicar codigo de movimento.
    [HarmonyPatch(typeof(PlayerController), "FixedTick")]
    internal static class Patch_PlayerController_FixedTick_CompassFreeNonOwner
    {
        static void Prefix(PlayerController __instance)
        {
            try
            {
                P2CompassPatch._fixedTickFreePass = false;
                if (ReferenceEquals(__instance, null)) return;
                bool active = false;
                try { active = P2CompassPatch.IsCompassActive(); } catch { active = false; }
                if (!active) return;
                if ((object)P2CompassPatch.CurrentCompassUser == null) return;
                bool isOwner = false;
                try { isOwner = ReferenceEquals(__instance, P2CompassPatch.CurrentCompassUser); } catch { isOwner = false; }
                if (isOwner) return;
                P2CompassPatch._fixedTickFreePass = true;
            }
            catch { try { P2CompassPatch._fixedTickFreePass = false; } catch { } }
        }

        static void Postfix()
        {
            try { P2CompassPatch._fixedTickFreePass = false; } catch { }
        }
    }

    [HarmonyPatch(typeof(GameController), "IsGamePhase_Normal")]
    internal static class Patch_GameController_IsGamePhase_Normal_CompassFreePass
    {
        static void Postfix(ref bool __result)
        {
            try
            {
                if (__result) return;
                bool pass = false;
                try { pass = P2CompassPatch._fixedTickFreePass; } catch { pass = false; }
                if (pass) __result = true;
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(PlayerController), "EvaluatePlayerInput")]
    internal static class Patch_PlayerController_EvaluatePlayerInput_CompassFreeNonOwner
    {
        private static FieldInfo _lockFlagsField = null;
        private static bool _lockFlagsTried = false;
        private static object _savedFlags = null;
        private static bool _cleared = false;

        static void Prefix(PlayerController __instance)
        {
            try
            {
                _cleared = false;
                _savedFlags = null;
                if (ReferenceEquals(__instance, null)) return;
                bool active = false;
                try { active = P2CompassPatch.IsCompassActive(); } catch { active = false; }
                if (!active) return;
                if ((object)P2CompassPatch.CurrentCompassUser == null) return;
                bool isOwner = false;
                try { isOwner = ReferenceEquals(__instance, P2CompassPatch.CurrentCompassUser); } catch { isOwner = false; }
                if (isOwner) return;
                InputController ic = null;
                try { ic = InputController.instance; } catch { ic = null; }
                if (ReferenceEquals(ic, null)) return;
                if (!_lockFlagsTried)
                {
                    _lockFlagsTried = true;
                    try { _lockFlagsField = typeof(InputController).GetField("inputLockedFlags", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public); } catch { _lockFlagsField = null; }
                }
                if (ReferenceEquals(_lockFlagsField, null)) return;
                bool locked = false;
                try { locked = ic.AreControlsLocked(); } catch { locked = false; }
                if (!locked) return;
                try
                {
                    _savedFlags = _lockFlagsField.GetValue(ic);
                    _lockFlagsField.SetValue(ic, InputController.InputLockedFlags.None);
                    _cleared = true;
                }
                catch { _cleared = false; _savedFlags = null; }
            }
            catch { }
        }

        static void Postfix()
        {
            try
            {
                if (!_cleared) return;
                _cleared = false;
                InputController ic = null;
                try { ic = InputController.instance; } catch { ic = null; }
                if (ReferenceEquals(ic, null)) return;
                if (ReferenceEquals(_lockFlagsField, null)) return;
                if (ReferenceEquals(_savedFlags, null)) return;
                try { _lockFlagsField.SetValue(ic, _savedFlags); } catch { }
                _savedFlags = null;
            }
            catch { }
        }
    }
}
