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
            try { CurrentCompassUser = null; } catch { }
            try { _savedInstance = null; } catch { }
        }

        internal static bool TrySwapIn()
        {
            try
            {
                if ((object)CurrentCompassUser == null) return false;
                if (!IsCompassActive()) { ClearCompassUser(); return false; }
                if (_instanceField == null)
                {
                    try { _instanceField = typeof(PlayerController).GetField("instance", BindingFlags.Static | BindingFlags.Public); } catch { _instanceField = null; }
                    if (_instanceField == null) return false;
                }
                PlayerController cur = null;
                try { cur = (PlayerController)_instanceField.GetValue(null); } catch { cur = null; }
                if ((object)cur == null) { try { cur = PlayerRegistry.P1; } catch { cur = null; } }
                if ((object)cur == CurrentCompassUser) return false;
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
                if ((object)restore == null) { try { restore = PlayerRegistry.P1; } catch { restore = null; } }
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
                            _savedInstance = cur as PlayerController;
                            if ((object)_savedInstance == null) { try { _savedInstance = PlayerRegistry.P1; } catch { } }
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
                                if ((object)restore == null) restore = PlayerRegistry.P1;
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
                try { p1 = PlayerRegistry.P1; } catch { p1 = null; }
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
    }

    [HarmonyPatch(typeof(EventSequence), "TickSequence")]
    internal static class Patch_EventSequence_TickSequence_CompassSwap
    {
        static void Prefix(EventSequence __instance)
        {
            try
            {
                if ((object)__instance == null) return;
                if (__instance.type != EventSequence.EventSequenceType.PLAYER_COMPASS) return;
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
                P2CompassPatch.ClearCompassUser();
            }
            catch { }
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
