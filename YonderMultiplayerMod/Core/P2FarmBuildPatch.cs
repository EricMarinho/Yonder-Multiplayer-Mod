using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace YonderMultiplayerMod.Core
{
    /// <summary>
    /// Farm Build Mode para o P2 — sessao compartilhada com qualquer-abridor (any-opener).
    /// Vanilla: Event_FarmGridEditMode + OBJ_OwnedBuilding leem so PlayerController.instance (P1):
    /// 1) SequenceStep1 segura a sessao via IsPlayerAtFarm (só P1) — P2 abrindo o livro nao entra
    ///    a menos que P1 esteja dentro; 2) o objeto flutuante ancora em P1.GetInterpPos() e o
    ///    auto-select parte de P1.transform — mesmo quando P2 escolheu o item.
    /// Fix: rastreia o builder/anchor (quem abriu / ultimo ator), presença vira OR (qualquer
    /// player dentro mantem a sessao), cursor e respawn seguem o anchor, e os polls do farm
    /// viram OR (P1 || P2) só durante GRID_EDIT_MODE / GRID_EDIT_MODE_SELECT_ITEM.
    /// Inventario é 100% compartilhado (P2 delega ao P1) — sem fork de Add/RemoveItem.
    /// Camera: P2 já reenquadra no split (verify-only, sem patch).
    /// net35 Unity 5.6 CLR2 — try/catch + ReferenceEquals em tudo, fail-open para vanilla.
    /// </summary>
    public static class P2FarmBuildPatch
    {
        public static PlayerController CurrentBuilder = null;
        public static PlayerController AnchorPlayer = null;
        public static OBJ_OwnedBuilding ActiveBuilding = null;
        internal static int LastFlipId = 0;
        internal static bool HappinessDriverAlive = false;
        internal static int HappinessWinnerId = 0;

        private static bool _patched = false;
        private static readonly object _lock = new object();

        private static FieldInfo _fBPlayerIsAtFarm = null;
        private static FieldInfo _fDistFromBounds = null;
        private static FieldInfo _fLoadedBuildings = null;
        private static FieldInfo _fCcDist = null;
        private static FieldInfo _fCcHigh = null;
        private static FieldInfo _fCcLow = null;
        private static FieldInfo _fCcSkipColl = null;
        private static FieldInfo _fCcDefDist = null;
        internal static int FarmCamState = -1;
        private static MethodInfo _mCellBoundRespawn = null;

        public static void EnsurePatched()
        {
            try
            {
                lock (_lock)
                {
                    if (_patched) return;
                    try { ValidateTargets(); } catch { }
                    Harmony harmony = new Harmony("com.seuusuario.yondermultiplayer.p2farmbuild");
                    try
                    {
                        PatchCoordinator.EnsureAssemblyPatched(harmony);
                    }
                    catch (Exception ex)
                    {
                        try { Debug.Log(string.Format("[YonderMultiplayerMod] P2FarmBuildPatch PatchAll failed: {0}: {1}", ex.GetType().Name, ex.Message)); } catch { }
                        try { PatchCoordinator.EnsureAssemblyPatched(harmony); } catch { }
                    }
                    _patched = true;
                    try { Debug.Log("[YonderMultiplayerMod] P2FarmBuildPatch Harmony patches applied"); } catch { }
                }
            }
            catch { }
        }

        // Diagnóstico: confirma que todos os alvos existem antes/depois do PatchAll.
        // Não impede nada (PatchAll é único por assembly), só loga para facilitar debug.
        internal static void ValidateTargets()
        {
            try
            {
                string[] missing = new string[0];
                List<string> miss = new List<string>();
                try { if (typeof(OBJ_FarmGridEditInteract).GetMethod("Interact", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance) == null) miss.Add("OBJ_FarmGridEditInteract.Interact"); } catch { miss.Add("OBJ_FarmGridEditInteract.Interact?"); }
                try { if (typeof(GameController).GetMethod("Action_GridEditMode", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance) == null) miss.Add("GameController.Action_GridEditMode"); } catch { miss.Add("GameController.Action_GridEditMode?"); }
                try { if (typeof(OBJ_OwnedBuilding).GetMethod("Tick", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance) == null) miss.Add("OBJ_OwnedBuilding.Tick"); } catch { miss.Add("OBJ_OwnedBuilding.Tick?"); }
                try { if (typeof(Event_FarmGridEditMode).GetMethod("UpdateActiveObject", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance) == null) miss.Add("Event_FarmGridEditMode.UpdateActiveObject"); } catch { miss.Add("Event_FarmGridEditMode.UpdateActiveObject?"); }
                try { if (typeof(Event_FarmGridEditMode).GetMethod("UpdateAutoSelect", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance) == null) miss.Add("Event_FarmGridEditMode.UpdateAutoSelect"); } catch { miss.Add("Event_FarmGridEditMode.UpdateAutoSelect?"); }
                try { if (typeof(OBJ_OwnedBuilding).GetMethod("CheckIntersection", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance) == null) miss.Add("OBJ_OwnedBuilding.CheckIntersection"); } catch { miss.Add("OBJ_OwnedBuilding.CheckIntersection?"); }
                try { if (typeof(OBJ_OwnedBuilding).GetMethod("PlayerRespawnAtClosestEdge", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance) == null) miss.Add("OBJ_OwnedBuilding.PlayerRespawnAtClosestEdge"); } catch { miss.Add("OBJ_OwnedBuilding.PlayerRespawnAtClosestEdge?"); }
                try { if (typeof(OBJ_OwnedBuilding).GetMethod("PlayerRespawnAtEdge", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance) == null) miss.Add("OBJ_OwnedBuilding.PlayerRespawnAtEdge"); } catch { miss.Add("OBJ_OwnedBuilding.PlayerRespawnAtEdge?"); }
                try { if (typeof(OBJ_OwnedBuilding).GetMethod("AssessPlayerRespawn", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance) == null) miss.Add("OBJ_OwnedBuilding.AssessPlayerRespawn"); } catch { miss.Add("OBJ_OwnedBuilding.AssessPlayerRespawn?"); }
                try { if (typeof(Event_FarmGridEditMode).GetMethod("ResetEvent", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance) == null) miss.Add("Event_FarmGridEditMode.ResetEvent"); } catch { miss.Add("Event_FarmGridEditMode.ResetEvent?"); }
                try { if (typeof(Event_FarmGridEditMode).GetMethod("SequenceStep3", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance) == null) miss.Add("Event_FarmGridEditMode.SequenceStep3"); } catch { miss.Add("Event_FarmGridEditMode.SequenceStep3?"); }
                try { if (typeof(Event_FarmGridEditMode).GetMethod("SequenceStep1", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance) == null) miss.Add("Event_FarmGridEditMode.SequenceStep1"); } catch { miss.Add("Event_FarmGridEditMode.SequenceStep1?"); }
                try { if (typeof(GameController).GetMethod("Action_RequestFarmHappinessMenu", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance) == null) miss.Add("GameController.Action_RequestFarmHappinessMenu"); } catch { miss.Add("GameController.Action_RequestFarmHappinessMenu?"); }
                try { if (typeof(MenuManager).GetMethod("TickMenus", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance) == null) miss.Add("MenuManager.TickMenus"); } catch { miss.Add("MenuManager.TickMenus?"); }
                string[] polls = new string[] { "PollInput_PickUpFarmObject", "PollInput_PlaceFarmObject", "PollInput_DeleteFarmObject", "PollInput_RotateFarmObjectLeft", "PollInput_RotateFarmObjectRight", "PollInput_MenuAffirmative", "PollInput_MenuBack" };
                for (int i = 0; i < polls.Length; i++)
                {
                    try { if (typeof(InputController).GetMethod(polls[i], BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance) == null) miss.Add("InputController." + polls[i]); } catch { miss.Add("InputController." + polls[i] + "?"); }
                }
                try { missing = miss.ToArray(); } catch { missing = new string[0]; }
                if (missing.Length == 0)
                {
                    try { Debug.Log("[YonderMultiplayerMod] P2FarmBuildPatch targets OK (21)"); } catch { }
                }
                else
                {
                    try { Debug.Log("[YonderMultiplayerMod] P2FarmBuildPatch MISSING targets: " + string.Join(",", missing)); } catch { }
                }
            }
            catch { }
        }

        internal static bool IsFarmEditActive()
        {
            try
            {
                GameController gc = null;
                try { gc = GameController.instance; } catch { gc = null; }
                if (ReferenceEquals(gc, null)) return false;
                object phase = null;
                try { phase = gc.GetGamePhase(); } catch { phase = null; }
                if (ReferenceEquals(phase, null)) return false;
                string s = "";
                try { s = phase.ToString(); } catch { s = ""; }
                return s == "GRID_EDIT_MODE" || s == "GRID_EDIT_MODE_SELECT_ITEM";
            }
            catch { return false; }
        }

        internal static bool IsValidFarmPlayer(PlayerController pc)
        {
            try
            {
                if (ReferenceEquals(pc, null)) return false;
                try { if (pc.gameObject == null) return false; } catch { return false; }
                return true;
            }
            catch { return false; }
        }

        internal static bool IsP2Player(PlayerController pc)
        {
            try
            {
                if (ReferenceEquals(pc, null)) return false;
                try { if (P2InputGuard.IsP2Instance(pc)) return true; } catch { }
                try
                {
                    PlayerController p2 = null;
                    try { p2 = PlayerRegistry.P2; } catch { p2 = null; }
                    if (!ReferenceEquals(p2, null) && ReferenceEquals(pc, p2)) return true;
                }
                catch { }
                return false;
            }
            catch { return false; }
        }

        // Retorna o anchor quando ele é o P2; caso contrário null (caller faz fail-open p/ vanilla).
        internal static PlayerController GetAnchorP2OrNull()
        {
            try
            {
                PlayerController eff = null;
                try { eff = ResolveEffectiveAnchor(); } catch { eff = null; }
                if (ReferenceEquals(eff, null)) return null;
                bool isP2 = false;
                try { isP2 = IsP2Player(eff); } catch { isP2 = false; }
                return isP2 ? eff : null;
            }
            catch { return null; }
        }

        internal static void SetBuilder(PlayerController pc, OBJ_OwnedBuilding b)
        {
            try
            {
                if (ReferenceEquals(pc, null)) return;
                if (IsP2Player(pc))
                {
                    PlayerController p2c = null;
                    try { p2c = PlayerRegistry.P2; } catch { p2c = null; }
                    CurrentBuilder = ReferenceEquals(p2c, null) ? pc : p2c;
                    AnchorPlayer = CurrentBuilder;
                }
                else
                {
                    PlayerController p1c = null;
                    try { p1c = PlayerRegistry.P1; } catch { p1c = null; }
                    CurrentBuilder = ReferenceEquals(p1c, null) ? pc : p1c;
                    AnchorPlayer = CurrentBuilder;
                }
                if (!ReferenceEquals(b, null)) ActiveBuilding = b;
                try { Debug.Log("[YonderMultiplayerMod] Farm builder set: " + (IsP2Player(CurrentBuilder) ? "P2" : "P1")); } catch { }
            }
            catch { }
        }

        internal static void ClearSession()
        {
            try { CurrentBuilder = null; } catch { }
            try { AnchorPlayer = null; } catch { }
            try { ActiveBuilding = null; } catch { }
            try { FarmCamState = -1; } catch { }
        }

        internal static void NoteP1Action()
        {
            try
            {
                bool locked = false;
                try { locked = CoopConfig.FarmAnchorLockedToOpener; } catch { locked = false; }
                if (locked) return;
                PlayerController p1 = null;
                try { p1 = PlayerRegistry.P1; } catch { p1 = null; }
                if (!IsValidFarmPlayer(p1)) return;
                AnchorPlayer = p1;
                if (!IsValidFarmPlayer(CurrentBuilder)) CurrentBuilder = p1;
            }
            catch { }
        }

        internal static void NoteP2Action()
        {
            try
            {
                bool locked = false;
                try { locked = CoopConfig.FarmAnchorLockedToOpener; } catch { locked = false; }
                if (locked) return;
                PlayerController p2 = null;
                try { p2 = PlayerRegistry.P2; } catch { p2 = null; }
                if (!IsValidFarmPlayer(p2)) return;
                AnchorPlayer = p2;
                if (!IsValidFarmPlayer(CurrentBuilder)) CurrentBuilder = p2;
            }
            catch { }
        }

        internal static void NoteFarmEdge(bool p1, bool p2)
        {
            try
            {
                if (p2 && !p1) NoteP2Action();
                else if (p1 && !p2) NoteP1Action();
            }
            catch { }
        }

        // Participation: farm edges only count while the player is inside the active farm.
        // The outsider roams (and acts on) the world instead of yanking the shared cursor.
        internal static bool IsParticipant(PlayerController pc)
        {
            try
            {
                if (!IsValidFarmPlayer(pc)) return false;
                OBJ_OwnedBuilding b = ActiveBuilding;
                if (ReferenceEquals(b, null)) return true;
                bool inside = false;
                try { inside = IsInsideFarm(b, pc); } catch { inside = false; }
                return inside;
            }
            catch { return false; }
        }

        internal static bool IsP2FarmParticipant()
        {
            try
            {
                if (!IsFarmEditActive()) return false;
                bool p2active = false;
                try { p2active = PlayerRegistry.IsP2Active; } catch { p2active = false; }
                if (!p2active) return false;
                PlayerController p2 = null;
                try { p2 = PlayerRegistry.P2; } catch { p2 = null; }
                return IsParticipant(p2);
            }
            catch { return false; }
        }

        internal static void MaskByParticipation(ref bool p1, ref bool p2)
        {
            try
            {
                if (p1)
                {
                    PlayerController p1c = null;
                    try { p1c = PlayerRegistry.P1; } catch { p1c = null; }
                    bool ok = false;
                    try { ok = IsParticipant(p1c); } catch { ok = false; }
                    if (!ok) p1 = false;
                }
                if (p2)
                {
                    PlayerController p2c = null;
                    try { p2c = PlayerRegistry.P2; } catch { p2c = null; }
                    bool ok2 = false;
                    try { ok2 = IsParticipant(p2c); } catch { ok2 = false; }
                    if (!ok2) p2 = false;
                }
            }
            catch { }
        }

        // Single rule for every farm poll postfix. Helpers report RAW edges; the mask
        // decides: insider edge fires (anchor follows), proven outsider leak through
        // the Rewired aggregate is suppressed, unattributed (mouse) falls through to
        // the reclaim path. Both-pressed-same-frame fires once (aggregate unsplittable).
        internal static void ResolveFarmPoll(ref bool result, bool rawP1, bool rawP2, bool allowMouseReclaim)
        {
            try
            {
                bool mP1 = rawP1;
                bool mP2 = rawP2;
                try { MaskByParticipation(ref mP1, ref mP2); } catch { }
                if (mP1 || mP2)
                {
                    result = true;
                    try { NoteFarmEdge(mP1, mP2); } catch { }
                    return;
                }
                if (result)
                {
                    if (rawP1 || rawP2)
                    {
                        result = false;
                        return;
                    }
                    if (allowMouseReclaim)
                    {
                        bool suppress = false;
                        try { suppress = ShouldSuppressUnattributedMouse(); } catch { suppress = false; }
                        if (suppress) result = false;
                    }
                }
            }
            catch { }
        }

        // True while a build session owns a building (regardless of who is inside).
        internal static bool IsFarmSessionLive()
        {
            try
            {
                if (!IsFarmEditActive()) return false;
                bool p2active = false;
                try { p2active = PlayerRegistry.IsP2Active; } catch { p2active = false; }
                if (!p2active) return false;
                OBJ_OwnedBuilding b = ActiveBuilding;
                if (ReferenceEquals(b, null)) return false;
                try { if (b.gameObject == null) return false; } catch { return false; }
                return true;
            }
            catch { return false; }
        }

        internal static bool IsP2FarmInsider()
        {
            try
            {
                if (!IsFarmSessionLive()) return false;
                PlayerController p2 = null;
                try { p2 = PlayerRegistry.P2; } catch { p2 = null; }
                if (!IsValidFarmPlayer(p2)) return false;
                OBJ_OwnedBuilding b = ActiveBuilding;
                bool inside = false;
                try { inside = IsInsideFarm(b, p2); } catch { inside = false; }
                return inside;
            }
            catch { return false; }
        }

        // P2 keeps the normal follow cam while roaming outside a live session.
        internal static bool UseNormalCameraForP2()
        {
            try
            {
                if (!IsFarmSessionLive()) return false;
                bool insider = false;
                try { insider = IsP2FarmInsider(); } catch { insider = false; }
                return !insider;
            }
            catch { return false; }
        }

        // Effective anchor with walk-out handoff: keep the anchor while it is inside; if the
        // anchor left the farm and the other player is inside, hand over (ghost follows insider).
        internal static PlayerController ResolveEffectiveAnchor()
        {
            try
            {
                bool p2active = false;
                try { p2active = PlayerRegistry.IsP2Active; } catch { p2active = false; }
                if (!p2active) return AnchorPlayer;
                PlayerController p1 = null;
                PlayerController p2 = null;
                try { p1 = PlayerRegistry.P1; } catch { p1 = null; }
                try { p2 = PlayerRegistry.P2; } catch { p2 = null; }
                PlayerController a = AnchorPlayer;
                if (IsValidFarmPlayer(a) && IsParticipant(a)) return a;
                if (IsValidFarmPlayer(p2) && IsParticipant(p2))
                {
                    AnchorPlayer = p2;
                    if (!IsValidFarmPlayer(CurrentBuilder)) CurrentBuilder = p2;
                    return p2;
                }
                if (IsValidFarmPlayer(p1) && IsParticipant(p1))
                {
                    AnchorPlayer = p1;
                    if (!IsValidFarmPlayer(CurrentBuilder)) CurrentBuilder = p1;
                    return p1;
                }
                return a;
            }
            catch { try { return AnchorPlayer; } catch { return null; } }
        }

        // Shared mouse (unattributable) fired the farm while its owner (P1) roams outside:
        // reclaim it so clicks act on the world instead of grabbing the session.
        internal static bool ShouldSuppressUnattributedMouse()
        {
            try
            {
                if (!IsFarmEditActive()) return false;
                bool p2active = false;
                try { p2active = PlayerRegistry.IsP2Active; } catch { p2active = false; }
                if (!p2active) return false;
                OBJ_OwnedBuilding b = ActiveBuilding;
                if (ReferenceEquals(b, null)) return false;
                PlayerController p1 = null;
                try { p1 = PlayerRegistry.P1; } catch { p1 = null; }
                if (!IsValidFarmPlayer(p1)) return false;
                bool p1in = false;
                try { p1in = IsInsideFarm(b, p1); } catch { p1in = false; }
                return !p1in;
            }
            catch { return false; }
        }

        private static float _nextP1OutInteractTime = 0f;
        private static float _nextP1OutUseTime = 0f;

        internal static bool IsP1FarmButtonHeld(int btn)
        {
            try
            {
                try { if (PadRouter.IsBound && PadRouter.IsP1ButtonHeld(btn)) return true; } catch { }
                if (PadRouter.IsBound) return false;
                try
                {
                    KeyCode kc = (KeyCode)((int)KeyCode.Joystick1Button0 + btn);
                    if (Input.GetKey(kc)) return true;
                }
                catch { }
                return false;
            }
            catch { return false; }
        }

        internal static bool P1OutInteractEdge()
        {
            try { if (Input.GetKeyDown(KeyCode.E)) return true; } catch { }
            try { if (Input.GetMouseButtonDown(0)) return true; } catch { }
            try { if (IsP1FarmButtonDown(2)) return true; } catch { }
            return false;
        }

        internal static bool P1OutAltEdge()
        {
            try { if (Input.GetKeyDown(KeyCode.Q)) return true; } catch { }
            try { if (Input.GetKeyDown(KeyCode.G)) return true; } catch { }
            try { if (Input.GetMouseButtonDown(1)) return true; } catch { }
            try { if (IsP1FarmButtonDown(3)) return true; } catch { }
            return false;
        }

        internal static bool P1OutJumpEdge()
        {
            try { if (Input.GetKeyDown(KeyCode.Space)) return true; } catch { }
            try { if (IsP1FarmButtonDown(0)) return true; } catch { }
            return false;
        }

        internal static bool P1OutUseHeld()
        {
            try { if (Input.GetKey(KeyCode.Mouse0)) return true; } catch { }
            try { if (IsP1FarmButtonHeld(2)) return true; } catch { }
            return false;
        }

        // P1 roams outside while P2 owns the session inside: forward P1's world inputs.
        // Farm-wise P1 is fully masked, so nothing double-fires into the session.
        internal static void ForwardP1Outsider(OBJ_OwnedBuilding b, PlayerController p1)
        {
            try
            {
                if (ReferenceEquals(b, null) || !IsValidFarmPlayer(p1)) return;
                float now = 0f;
                try { now = Time.realtimeSinceStartup; } catch { try { now = Time.time; } catch { now = 0f; } }
                bool iEdge = false;
                try { iEdge = P1OutInteractEdge(); } catch { iEdge = false; }
                if (iEdge && now >= _nextP1OutInteractTime)
                {
                    _nextP1OutInteractTime = now + 0.2f;
                    try { p1.AttemptInteraction(); } catch { }
                }
                else
                {
                    bool aEdge = false;
                    try { aEdge = P1OutAltEdge(); } catch { aEdge = false; }
                    if (aEdge && now >= _nextP1OutInteractTime)
                    {
                        _nextP1OutInteractTime = now + 0.2f;
                        try { p1.AttemptAlternativeInteraction(); } catch { }
                    }
                }
                bool tp = false;
                try { tp = IsP1FarmButtonDown(4); } catch { tp = false; }
                if (tp)
                {
                    try { p1.ScrollSelectTool(-1); } catch { }
                }
                bool tn = false;
                try { tn = IsP1FarmButtonDown(5); } catch { tn = false; }
                if (tn)
                {
                    try { p1.ScrollSelectTool(1); } catch { }
                }
                bool j = false;
                try { j = P1OutJumpEdge(); } catch { j = false; }
                if (j)
                {
                    try { p1.Action_Jump(); } catch { }
                }
                bool u = false;
                try { u = P1OutUseHeld(); } catch { u = false; }
                if (u && now >= _nextP1OutUseTime)
                {
                    bool resU = false;
                    try { resU = p1.UseSelecedTool(); } catch { resU = false; }
                    try { _nextP1OutUseTime = now + (resU ? 0.45f : 0.15f); } catch { }
                }
            }
            catch { }
        }

        // P1's framing follows its own role while a session is live: insider keeps the
        // vanilla grid values, outsider gets normal follow values. Change-triggered only
        // (FarmCamState), skipped when P2 inactive or paused. Occlusion-culling untouched.
        internal static void ManageFarmCameras()
        {
            try
            {
                bool p2active = false;
                try { p2active = PlayerRegistry.IsP2Active; } catch { p2active = false; }
                if (!p2active) return;
                try { if (TimeController.instance != null && TimeController.instance.IsGamePaused()) return; } catch { }
                if (!IsFarmEditActive()) return;
                OBJ_OwnedBuilding b = ActiveBuilding;
                if (ReferenceEquals(b, null)) return;
                PlayerController p1 = null;
                try { p1 = PlayerRegistry.P1; } catch { p1 = null; }
                if (!IsValidFarmPlayer(p1)) return;
                bool p1in = false;
                try { p1in = IsInsideFarm(b, p1); } catch { p1in = false; }
                int want = p1in ? 1 : 0;
                int cur = -1;
                try { cur = FarmCamState; } catch { cur = -1; }
                if (want == cur) return;
                try { FarmCamState = want; } catch { }
                object ccInst = null;
                try { ccInst = CameraController.instance; } catch { ccInst = null; }
                if (ReferenceEquals(ccInst, null)) return;
                Type ccT = null;
                try { ccT = typeof(CameraController); } catch { ccT = null; }
                if (ReferenceEquals(ccT, null)) return;
                try
                {
                    if (ReferenceEquals(_fCcDist, null)) _fCcDist = ccT.GetField("gameCameraDist", BindingFlags.NonPublic | BindingFlags.Instance);
                }
                catch { _fCcDist = null; }
                try
                {
                    if (ReferenceEquals(_fCcHigh, null)) _fCcHigh = ccT.GetField("camPosOffset_High", BindingFlags.NonPublic | BindingFlags.Instance);
                }
                catch { _fCcHigh = null; }
                try
                {
                    if (ReferenceEquals(_fCcLow, null)) _fCcLow = ccT.GetField("camPosOffset_Low", BindingFlags.NonPublic | BindingFlags.Instance);
                }
                catch { _fCcLow = null; }
                try
                {
                    if (ReferenceEquals(_fCcSkipColl, null)) _fCcSkipColl = ccT.GetField("bDisableOrbitCollision", BindingFlags.NonPublic | BindingFlags.Instance);
                }
                catch { _fCcSkipColl = null; }
                if (want == 1)
                {
                    try { if (!ReferenceEquals(_fCcDist, null)) _fCcDist.SetValue(ccInst, new Vector3(0f, 0f, -14f)); } catch { }
                    try { if (!ReferenceEquals(_fCcHigh, null)) _fCcHigh.SetValue(ccInst, 16f); } catch { }
                    try { if (!ReferenceEquals(_fCcLow, null)) _fCcLow.SetValue(ccInst, 10f); } catch { }
                    try { if (!ReferenceEquals(_fCcSkipColl, null)) _fCcSkipColl.SetValue(ccInst, true); } catch { }
                }
                else
                {
                    Vector3 def = new Vector3(0f, 0f, -3f);
                    try
                    {
                        if (ReferenceEquals(_fCcDefDist, null)) _fCcDefDist = ccT.GetField("defaultGameCameraDist", BindingFlags.NonPublic | BindingFlags.Static);
                        if (!ReferenceEquals(_fCcDefDist, null))
                        {
                            object v = _fCcDefDist.GetValue(null);
                            if (v is Vector3) def = (Vector3)v;
                        }
                    }
                    catch { }
                    try { if (!ReferenceEquals(_fCcDist, null)) _fCcDist.SetValue(ccInst, def); } catch { }
                    try { if (!ReferenceEquals(_fCcHigh, null)) _fCcHigh.SetValue(ccInst, 3f); } catch { }
                    try { if (!ReferenceEquals(_fCcLow, null)) _fCcLow.SetValue(ccInst, -0.9375f); } catch { }
                    try { if (!ReferenceEquals(_fCcSkipColl, null)) _fCcSkipColl.SetValue(ccInst, false); } catch { }
                }
                try { Debug.Log("[YonderMultiplayerMod] Farm camera P1 -> " + (want == 1 ? "grid" : "normal")); } catch { }
            }
            catch { }
        }

        internal static FieldInfo FieldBPlayerIsAtFarm()
        {
            try
            {
                if (ReferenceEquals(_fBPlayerIsAtFarm, null))
                {
                    try { _fBPlayerIsAtFarm = typeof(OBJ_OwnedBuilding).GetField("bPlayerIsAtFarm", BindingFlags.NonPublic | BindingFlags.Instance); } catch { _fBPlayerIsAtFarm = null; }
                }
                return _fBPlayerIsAtFarm;
            }
            catch { return null; }
        }

        internal static FieldInfo FieldDistFromBounds()
        {
            try
            {
                if (ReferenceEquals(_fDistFromBounds, null))
                {
                    try { _fDistFromBounds = typeof(OBJ_OwnedBuilding).GetField("distFromBounds", BindingFlags.NonPublic | BindingFlags.Instance); } catch { _fDistFromBounds = null; }
                }
                return _fDistFromBounds;
            }
            catch { return null; }
        }

        // Replica IsPlayerOutsideBounds negado para um player arbitrário.
        internal static bool IsInsideFarm(OBJ_OwnedBuilding b, PlayerController pc)
        {
            try
            {
                if (ReferenceEquals(b, null)) return false;
                if (!IsValidFarmPlayer(pc)) return false;
                Collider bounds = null;
                try { bounds = b.boundsCollider; } catch { bounds = null; }
                if (ReferenceEquals(bounds, null)) return false;
                Vector3 pos = Vector3.zero;
                try { pos = pc.GetPos(); } catch { try { pos = pc.transform.position; } catch { return false; } }
                Vector3 closest = pos;
                try { closest = bounds.ClosestPointOnBounds(pos); } catch { return false; }
                float dist = 3f;
                try
                {
                    FieldInfo f = FieldDistFromBounds();
                    if (!ReferenceEquals(f, null))
                    {
                        object v = f.GetValue(b);
                        if (v is float) dist = (float)v;
                    }
                }
                catch { dist = 3f; }
                float sq = 0f;
                try { sq = (pos - closest).sqrMagnitude; } catch { return false; }
                return sq <= dist * dist;
            }
            catch { return false; }
        }

        internal static FieldInfo FieldLoadedBuildings()
        {
            try
            {
                if (ReferenceEquals(_fLoadedBuildings, null))
                {
                    try { _fLoadedBuildings = typeof(OBJ_OwnedBuilding).GetField("sLoadedBuildings", BindingFlags.NonPublic | BindingFlags.Static); } catch { _fLoadedBuildings = null; }
                }
                return _fLoadedBuildings;
            }
            catch { return null; }
        }

        // Central happiness authority: one driver owns the single shared widget.
        // Winner: P1's farm > P2's farm > none. Writes only on change so the
        // transition animation fires once and settles (no per-frame hide+show).
        internal static void DriveFarmHappiness()
        {
            try
            {
                bool p2active = false;
                try { p2active = PlayerRegistry.IsP2Active; } catch { p2active = false; }
                if (!p2active)
                {
                    try { HappinessDriverAlive = false; } catch { }
                    try { HappinessWinnerId = 0; } catch { }
                    return;
                }
                GameController gc = null;
                try { gc = GameController.instance; } catch { gc = null; }
                if (ReferenceEquals(gc, null)) return;
                object mgr = null;
                try { mgr = gc.menuManager; } catch { mgr = null; }
                if (ReferenceEquals(mgr, null)) return;
                FieldInfo fLoad = null;
                try { fLoad = FieldLoadedBuildings(); } catch { fLoad = null; }
                if (ReferenceEquals(fLoad, null)) return;
                object raw = null;
                try { raw = fLoad.GetValue(null); } catch { return; }
                System.Collections.IList list = raw as System.Collections.IList;
                if (ReferenceEquals(list, null)) return;
                PlayerController p1 = null;
                PlayerController p2 = null;
                try { p1 = PlayerRegistry.P1; } catch { p1 = null; }
                try { p2 = PlayerRegistry.P2; } catch { p2 = null; }
                OBJ_OwnedBuilding p1Farm = null;
                OBJ_OwnedBuilding p2Farm = null;
                try
                {
                    for (int i = 0; i < list.Count; i++)
                    {
                        object entry = null;
                        try { entry = list[i]; } catch { continue; }
                        WeakReference wr = entry as WeakReference;
                        if (ReferenceEquals(wr, null)) continue;
                        object tgt = null;
                        try { tgt = wr.Target; } catch { continue; }
                        OBJ_OwnedBuilding b = tgt as OBJ_OwnedBuilding;
                        if (ReferenceEquals(b, null)) continue;
                        try { if (b.gameObject == null) continue; } catch { continue; }
                        if (ReferenceEquals(p1Farm, null))
                        {
                            bool p1in = false;
                            try { p1in = IsInsideFarm(b, p1); } catch { p1in = false; }
                            if (p1in) p1Farm = b;
                        }
                        if (ReferenceEquals(p2Farm, null))
                        {
                            bool p2in = false;
                            try { p2in = IsInsideFarm(b, p2); } catch { p2in = false; }
                            if (p2in) p2Farm = b;
                        }
                        if (!ReferenceEquals(p1Farm, null) && !ReferenceEquals(p2Farm, null)) break;
                    }
                }
                catch { return; }
                try { HappinessDriverAlive = true; } catch { }
                OBJ_OwnedBuilding winner = null;
                try { winner = ReferenceEquals(p1Farm, null) ? p2Farm : p1Farm; } catch { winner = null; }
                int wid = 0;
                try { if (!ReferenceEquals(winner, null)) wid = winner.GetInstanceID(); } catch { wid = 0; }
                int prev = 0;
                try { prev = HappinessWinnerId; } catch { prev = 0; }
                if (wid == prev) return;
                try { HappinessWinnerId = wid; } catch { }
                try
                {
                    UIMenu_FarmHappiness menu = null;
                    try { menu = gc.menuFarmHappiness; } catch { menu = null; }
                    MenuManager mm = mgr as MenuManager;
                    if (ReferenceEquals(mm, null)) return;
                    if (ReferenceEquals(winner, null))
                    {
                        try { mm.SetFarmMenu(null, null); } catch { }
                        try { Debug.Log("[YonderMultiplayerMod] Farm happiness: no player inside, hidden"); } catch { }
                    }
                    else
                    {
                        if (ReferenceEquals(menu, null)) return;
                        try { mm.SetFarmMenu(menu, winner); } catch { return; }
                        bool p1won = false;
                        try { p1won = ReferenceEquals(winner, p1Farm); } catch { p1won = false; }
                        try { Debug.Log("[YonderMultiplayerMod] Farm happiness winner: " + (p1won ? "P1" : "P2")); } catch { }
                    }
                }
                catch { }
            }
            catch { }
        }

        // Replica Event_FarmGridEditMode.ClearSelectedCells + SelectCells com os campos injetados.
        internal static void SelectCellsFor(Event_FarmGridEditMode ev, OBJ_OwnedBuilding owned, List<FarmGridCell> selected,
            int x, int y, int xMax, int yMax, FarmGridCell.GridCellState cellState,
            ref int prevX, ref int prevY, ref int prevXMax, ref int prevYMax, ref FarmGridCell.GridCellState prevCellState)
        {
            try
            {
                if (ReferenceEquals(ev, null)) return;
                if (ReferenceEquals(owned, null)) return;
                if (ReferenceEquals(selected, null)) return;
                if (prevX == x && prevY == y && prevXMax == xMax && prevYMax == yMax && prevCellState == cellState) return;
                try
                {
                    if (selected.Count > 0)
                    {
                        for (int i = 0; i < selected.Count; i++)
                        {
                            try { if (!ReferenceEquals(selected[i], null)) selected[i].SetState(FarmGridCell.GridCellState.NORMAL); } catch { }
                        }
                        try { selected.Clear(); } catch { }
                        prevX = -1;
                    }
                }
                catch { }
                try { SoundController.instance.PlayGlobalSoundEffect(SoundController.Sounds.FARM_UI_Move); } catch { }
                for (int i = y; i <= yMax; i++)
                {
                    for (int j = x; j <= xMax; j++)
                    {
                        FarmGridCell cell = null;
                        try { cell = owned.GetGridCellAt(j, i); } catch { cell = null; }
                        if (!ReferenceEquals(cell, null))
                        {
                            try { cell.SetState(cellState); } catch { }
                            try { selected.Add(cell); } catch { }
                        }
                    }
                }
                prevX = x;
                prevY = y;
                prevXMax = xMax;
                prevYMax = yMax;
                prevCellState = cellState;
            }
            catch { }
        }

        internal static Vector3[] CellBoundRespawn(OBJ_OwnedBuilding b, FarmGridCellObject obj)
        {
            try
            {
                if (ReferenceEquals(b, null) || ReferenceEquals(obj, null)) return null;
                if (ReferenceEquals(_mCellBoundRespawn, null))
                {
                    try { _mCellBoundRespawn = typeof(OBJ_OwnedBuilding).GetMethod("GetCellBoundRespawnTestPos", BindingFlags.NonPublic | BindingFlags.Instance); } catch { _mCellBoundRespawn = null; }
                }
                if (ReferenceEquals(_mCellBoundRespawn, null)) return null;
                object r = null;
                try { r = _mCellBoundRespawn.Invoke(b, new object[] { obj }); } catch { return null; }
                return r as Vector3[];
            }
            catch { return null; }
        }

        internal static bool CheckIntersectionFor(OBJ_OwnedBuilding b, PlayerController pc)
        {
            try
            {
                if (ReferenceEquals(b, null)) return false;
                if (!IsValidFarmPlayer(pc)) return false;
                CharacterController cc = null;
                try { if (!ReferenceEquals(pc.loco, null)) cc = pc.loco.cc; } catch { cc = null; }
                if (ReferenceEquals(cc, null))
                {
                    try { cc = pc.GetComponent<CharacterController>(); } catch { cc = null; }
                }
                if (ReferenceEquals(cc, null)) return false;
                Vector3 center = Vector3.zero;
                float height = 1f;
                try { center = cc.center; } catch { return false; }
                try { height = cc.height; } catch { height = 1f; }
                Vector3 pos = Vector3.zero;
                try { pos = pc.GetPos(); } catch { try { pos = pc.transform.position; } catch { return false; } }
                int mask = 0;
                try { mask = ResourceCollection.instance.layerMask_WorldCollision; } catch { return false; }
                bool hit = false;
                try { hit = Physics.OverlapSphere(pos + center, height * 0.45f, mask).Length > 0; } catch { return false; }
                return hit;
            }
            catch { return false; }
        }

        internal static int RespawnClosestEdgeFor(OBJ_OwnedBuilding b, PlayerController pc, FarmGridCellObject obj)
        {
            try
            {
                if (ReferenceEquals(b, null) || ReferenceEquals(obj, null)) return -1;
                if (!IsValidFarmPlayer(pc)) return -1;
                if (ReferenceEquals(b.transform, null)) return -1;
                Vector3 pos = Vector3.zero;
                try { pos = pc.GetPos(); } catch { try { pos = pc.transform.position; } catch { return -1; } }
                Vector3 local = Vector3.zero;
                try { local = b.transform.InverseTransformPoint(pos); } catch { return -1; }
                Vector3[] edges = null;
                try { edges = CellBoundRespawn(b, obj); } catch { edges = null; }
                if (ReferenceEquals(edges, null) || edges.Length < 4) return -1;
                int num = -1;
                float best = float.PositiveInfinity;
                for (int i = 0; i < 4; i++)
                {
                    float sq = 0f;
                    try { sq = (local - edges[i]).sqrMagnitude; } catch { continue; }
                    if (sq < best) { best = sq; num = i; }
                }
                if (num < 0) return -1;
                Vector3 world = Vector3.zero;
                try { world = b.transform.TransformPoint(edges[num]); } catch { return -1; }
                try { pc.SetPlayerPos(world); } catch { return -1; }
                try
                {
                    if (!ReferenceEquals(obj.go, null) && !ReferenceEquals(obj.go.transform, null))
                    {
                        Vector3 dir = -(world - obj.go.transform.position);
                        dir.y = 0f;
                        if (dir.sqrMagnitude > 0.0001f)
                        {
                            try { pc.SetPlayerRot(Quaternion.LookRotation(dir.normalized, Vector3.up)); } catch { }
                        }
                    }
                }
                catch { }
                return num;
            }
            catch { return -1; }
        }

        internal static void RespawnAtEdgeFor(OBJ_OwnedBuilding b, PlayerController pc, FarmGridCellObject obj, int edgeChoice)
        {
            try
            {
                if (ReferenceEquals(b, null) || ReferenceEquals(obj, null)) return;
                if (!IsValidFarmPlayer(pc)) return;
                if (ReferenceEquals(b.transform, null)) return;
                Vector3[] edges = null;
                try { edges = CellBoundRespawn(b, obj); } catch { edges = null; }
                if (ReferenceEquals(edges, null) || edges.Length < 4) return;
                if (edgeChoice < 0 || edgeChoice >= edges.Length) return;
                Vector3 world = Vector3.zero;
                try { world = b.transform.TransformPoint(edges[edgeChoice]); } catch { return; }
                try { pc.SetPlayerPos(world); } catch { return; }
                try
                {
                    if (!ReferenceEquals(obj.go, null) && !ReferenceEquals(obj.go.transform, null))
                    {
                        Vector3 dir = -(world - obj.go.transform.position);
                        dir.y = 0f;
                        if (dir.sqrMagnitude > 0.0001f)
                        {
                            try { pc.SetPlayerRot(Quaternion.LookRotation(dir.normalized, Vector3.up)); } catch { }
                        }
                    }
                }
                catch { }
            }
            catch { }
        }

        internal static void AssessFor(OBJ_OwnedBuilding b, PlayerController pc, FarmGridCellObject obj, OBJ_ResourcePointBase rp)
        {
            try
            {
                if (ReferenceEquals(b, null) || ReferenceEquals(obj, null) || ReferenceEquals(rp, null)) return;
                if (!IsValidFarmPlayer(pc)) return;
                bool force = false;
                try { force = rp.bForcePlayerRespawnToEdge; } catch { force = false; }
                bool flag = force;
                if (!force)
                {
                    try { flag |= CheckIntersectionFor(b, pc); } catch { }
                }
                if (!flag) return;
                int num = -1;
                try { num = RespawnClosestEdgeFor(b, pc, obj); } catch { num = -1; }
                if (num < 0) return;
                for (int i = 1; i < 5; i++)
                {
                    if (i == 4)
                    {
                        bool hit = false;
                        try { hit = CheckIntersectionFor(b, pc); } catch { hit = false; }
                        if (hit)
                        {
                            try { pc.RespawnDueToCCPointer(); } catch { }
                        }
                    }
                    else
                    {
                        bool hit2 = false;
                        try { hit2 = CheckIntersectionFor(b, pc); } catch { hit2 = false; }
                        if (!hit2) return;
                        try { RespawnAtEdgeFor(b, pc, obj, (num + i) % 4); } catch { }
                    }
                }
            }
            catch { }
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

        // Borda do pad 2 para um botao Rewired (2=pickup/place, 3=delete, 4/5=rotate, 0=affirm, 1=back).
        internal static bool IsP2FarmButtonDown(int btn)
        {
            try
            {
                try { if (PadRouter.IsBound && PadRouter.IsP2ButtonDown(btn)) return true; } catch { }
                IInputSource src = null;
                try { src = Plugin.P2SourceStatic; } catch { src = null; }
                if (!ReferenceEquals(src, null))
                {
                    try
                    {
                        if (btn == 2 && src.InteractDown()) return true;
                        if (btn == 3 && src.AltInteractDown()) return true;
                        if (btn == 4 && src.ToolPrevDown()) return true;
                        if (btn == 5 && src.ToolNextDown()) return true;
                        if (btn == 0 && src.JumpDown()) return true;
                        if (btn == 1 && src.MenuBackDown()) return true;
                    }
                    catch { }
                }
                if (PadRouter.IsBound) return false;
                try { if (RewiredBtnDown(1, btn)) return true; } catch { }
                try
                {
                    KeyCode kc = (KeyCode)((int)KeyCode.Joystick1Button0 + 20 + btn);
                    if (Input.GetKeyDown(kc)) return true;
                }
                catch { }
                return false;
            }
            catch { return false; }
        }

        internal static bool IsP1FarmButtonDown(int btn)
        {
            try
            {
                try { if (PadRouter.IsBound && PadRouter.IsP1ButtonDown(btn)) return true; } catch { }
                if (PadRouter.IsBound) return false;
                try { if (RewiredBtnDown(0, btn)) return true; } catch { }
                try
                {
                    KeyCode kc = (KeyCode)((int)KeyCode.Joystick1Button0 + btn);
                    if (Input.GetKeyDown(kc)) return true;
                }
                catch { }
                return false;
            }
            catch { return false; }
        }

        // Só computa bordas quando a fase é de farm E o P2 está ativo; fora disso devolve
        // false/false para o postfix preservar o vanilla intocado (mouse/agregado).
        internal static void FarmGate(out bool active)
        {
            active = false;
            try
            {
                if (!IsFarmEditActive()) return;
                bool p2active = false;
                try { p2active = PlayerRegistry.IsP2Active; } catch { p2active = false; }
                if (!p2active) return;
                active = true;
            }
            catch { active = false; }
        }

        internal static void FarmPickupPlaceEdges(out bool p1, out bool p2)
        {
            p1 = false;
            p2 = false;
            try
            {
                bool active = false;
                try { FarmGate(out active); } catch { active = false; }
                if (!active) return;
                try { if (Input.GetKeyDown(KeyCode.F)) p1 = true; } catch { }
                try { if (IsP1FarmButtonDown(2)) p1 = true; } catch { }
                try { if (IsP2FarmButtonDown(2)) p2 = true; } catch { }
                // RAW edges: participation mask is applied by ResolveFarmPoll in the postfix.
            }
            catch { p1 = false; p2 = false; }
        }

        internal static void FarmDeleteEdges(out bool p1, out bool p2)
        {
            p1 = false;
            p2 = false;
            try
            {
                bool active = false;
                try { FarmGate(out active); } catch { active = false; }
                if (!active) return;
                try { if (Input.GetKeyDown(KeyCode.Delete)) p1 = true; } catch { }
                try { if (IsP1FarmButtonDown(3)) p1 = true; } catch { }
                try { if (IsP2FarmButtonDown(3)) p2 = true; } catch { }
                // RAW edges: participation mask is applied by ResolveFarmPoll in the postfix.
            }
            catch { p1 = false; p2 = false; }
        }

        internal static void FarmRotateLeftEdges(out bool p1, out bool p2)
        {
            p1 = false;
            p2 = false;
            try
            {
                bool active = false;
                try { FarmGate(out active); } catch { active = false; }
                if (!active) return;
                try { if (Input.GetKeyDown(KeyCode.Q)) p1 = true; } catch { }
                try { if (IsP1FarmButtonDown(4)) p1 = true; } catch { }
                try { if (IsP2FarmButtonDown(4)) p2 = true; } catch { }
                // RAW edges: participation mask is applied by ResolveFarmPoll in the postfix.
            }
            catch { p1 = false; p2 = false; }
        }

        internal static void FarmRotateRightEdges(out bool p1, out bool p2)
        {
            p1 = false;
            p2 = false;
            try
            {
                bool active = false;
                try { FarmGate(out active); } catch { active = false; }
                if (!active) return;
                try { if (Input.GetKeyDown(KeyCode.E)) p1 = true; } catch { }
                try { if (IsP1FarmButtonDown(5)) p1 = true; } catch { }
                try { if (IsP2FarmButtonDown(5)) p2 = true; } catch { }
                // RAW edges: participation mask is applied by ResolveFarmPoll in the postfix.
            }
            catch { p1 = false; p2 = false; }
        }

        internal static void FarmAffirmEdges(out bool p1, out bool p2)
        {
            p1 = false;
            p2 = false;
            try
            {
                bool active = false;
                try { FarmGate(out active); } catch { active = false; }
                if (!active) return;
                try { if (Input.GetKeyDown(KeyCode.Return)) p1 = true; } catch { }
                try { if (IsP1FarmButtonDown(0)) p1 = true; } catch { }
                try { if (IsP2FarmButtonDown(0)) p2 = true; } catch { }
                // RAW edges: participation mask is applied by ResolveFarmPoll in the postfix.
            }
            catch { p1 = false; p2 = false; }
        }

        internal static void FarmBackEdges(out bool p1, out bool p2)
        {
            p1 = false;
            p2 = false;
            try
            {
                bool active = false;
                try { FarmGate(out active); } catch { active = false; }
                if (!active) return;
                try { if (Input.GetKeyDown(KeyCode.Escape)) p1 = true; } catch { }
                try { if (IsP1FarmButtonDown(1)) p1 = true; } catch { }
                try { if (IsP2FarmButtonDown(1)) p2 = true; } catch { }
                // RAW edges: participation mask is applied by ResolveFarmPoll in the postfix.
            }
            catch { p1 = false; p2 = false; }
        }
    }

    [HarmonyPatch(typeof(OBJ_FarmGridEditInteract), "Interact")]
    internal static class Patch_FarmBookInteract_Builder
    {
        static void Postfix(OBJ_FarmGridEditInteract __instance, Actor targetActor, ref bool __result)
        {
            try
            {
                if (!__result) return;
                if (ReferenceEquals(targetActor, null)) return;
                PlayerController pc = targetActor as PlayerController;
                if (ReferenceEquals(pc, null)) return;
                OBJ_OwnedBuilding b = null;
                try { b = __instance.building; } catch { b = null; }
                try { P2FarmBuildPatch.SetBuilder(pc, b); } catch { }
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(GameController), "Action_GridEditMode")]
    internal static class Patch_ActionGridEditMode_BuilderFallback
    {
        static void Prefix(OBJ_OwnedBuilding building)
        {
            try
            {
                if (!ReferenceEquals(building, null)) P2FarmBuildPatch.ActiveBuilding = building;
                if (!ReferenceEquals(P2FarmBuildPatch.CurrentBuilder, null)) return;
                OBJ_OwnedBuilding b = building;
                if (ReferenceEquals(b, null)) b = P2FarmBuildPatch.ActiveBuilding;
                if (ReferenceEquals(b, null)) return;
                bool p2active = false;
                try { p2active = PlayerRegistry.IsP2Active; } catch { p2active = false; }
                if (!p2active) return;
                PlayerController p1 = null;
                PlayerController p2 = null;
                try { p1 = PlayerRegistry.P1; } catch { p1 = null; }
                try { p2 = PlayerRegistry.P2; } catch { p2 = null; }
                bool p1in = false;
                bool p2in = false;
                try { p1in = P2FarmBuildPatch.IsInsideFarm(b, p1); } catch { p1in = false; }
                try { p2in = P2FarmBuildPatch.IsInsideFarm(b, p2); } catch { p2in = false; }
                if (p2in && !p1in && !ReferenceEquals(p2, null))
                {
                    P2FarmBuildPatch.CurrentBuilder = p2;
                    P2FarmBuildPatch.AnchorPlayer = p2;
                }
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(Event_FarmGridEditMode), "ResetEvent")]
    internal static class Patch_FarmEditReset_Clear
    {
        static void Postfix()
        {
            try { P2FarmBuildPatch.ClearSession(); } catch { }
        }
    }

    [HarmonyPatch(typeof(Event_FarmGridEditMode), "SequenceStep3")]
    internal static class Patch_FarmEditStep3_Clear
    {
        static void Postfix()
        {
            try { P2FarmBuildPatch.ClearSession(); } catch { }
        }
    }

    [HarmonyPatch(typeof(OBJ_OwnedBuilding), "Tick")]
    internal static class Patch_OwnedBuildingTick_PresenceOR
    {
        static void Postfix(OBJ_OwnedBuilding __instance)
        {
            try
            {
                bool p2active = false;
                try { p2active = PlayerRegistry.IsP2Active; } catch { p2active = false; }
                if (!p2active) return;
                if (ReferenceEquals(__instance, null)) return;
                PlayerController p2 = null;
                try { p2 = PlayerRegistry.P2; } catch { p2 = null; }
                if (ReferenceEquals(p2, null)) return;
                bool p2in = false;
                try { p2in = P2FarmBuildPatch.IsInsideFarm(__instance, p2); } catch { p2in = false; }
                if (!p2in) return;
                // Keep the presence-gate flag ORed so SequenceStep1 stays alive while
                // P2 is inside. The happiness widget itself is owned by the central
                // driver (DriveFarmHappiness), NOT re-requested here — re-requesting
                // caused a per-frame hide+show flicker (vanilla requests false, we
                // requested true, every frame).
                try
                {
                    FieldInfo f = P2FarmBuildPatch.FieldBPlayerIsAtFarm();
                    if (ReferenceEquals(f, null)) return;
                    object cur = f.GetValue(__instance);
                    bool wasTrue = false;
                    if (cur is bool) wasTrue = (bool)cur;
                    if (!wasTrue) f.SetValue(__instance, true);
                }
                catch { return; }
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(Event_FarmGridEditMode), "UpdateActiveObject")]
    internal static class Patch_FarmEditActiveObject_Anchor
    {
        static bool Prefix(Event_FarmGridEditMode __instance, ref FarmGridCellObject ___activeCellObject)
        {
            try
            {
                PlayerController anchor = null;
                try { anchor = P2FarmBuildPatch.GetAnchorP2OrNull(); } catch { anchor = null; }
                if (ReferenceEquals(anchor, null)) return true;
                if (ReferenceEquals(___activeCellObject, null)) return false;
                if (ReferenceEquals(___activeCellObject.go, null)) return false;
                OBJ_OwnedBuilding owned = null;
                try { owned = __instance.ownedBuilding; } catch { owned = null; }
                if (ReferenceEquals(owned, null)) return true;
                if (ReferenceEquals(owned.transform, null)) return true;
                Vector3 apos = Vector3.zero;
                bool gotPos = false;
                try { apos = anchor.GetInterpPos(); gotPos = true; } catch { gotPos = false; }
                if (!gotPos)
                {
                    try { apos = anchor.transform.position; gotPos = true; } catch { gotPos = false; }
                }
                if (!gotPos) return true;
                try
                {
                    Transform t = ___activeCellObject.go.transform;
                    if (ReferenceEquals(t, null)) return false;
                    Vector3 up = Vector3.up * 2.6f;
                    t.position = apos + up;
                    try { t.rotation = owned.transform.rotation * Quaternion.Euler(0f, (float)___activeCellObject.rotation * 90f, 0f); } catch { }
                }
                catch { return true; }
                return false;
            }
            catch { return true; }
        }
    }

    [HarmonyPatch(typeof(Event_FarmGridEditMode), "UpdateAutoSelect")]
    internal static class Patch_FarmEditAutoSelect_Anchor
    {
        static bool Prefix(Event_FarmGridEditMode __instance,
            ref FarmGridCellObject ___activeCellObject,
            ref FarmGridCellObject ___autoSelectCellObject,
            ref Event_FarmGridEditMode.FarmEditModeContext ___currentContext,
            ref List<FarmGridCell> ___selected,
            ref int ___prevX, ref int ___prevY, ref int ___prevXMax, ref int ___prevYMax,
            ref FarmGridCell.GridCellState ___prevCellState)
        {
            try
            {
                PlayerController anchor = null;
                try { anchor = P2FarmBuildPatch.GetAnchorP2OrNull(); } catch { anchor = null; }
                if (ReferenceEquals(anchor, null)) return true;
                OBJ_OwnedBuilding owned = null;
                try { owned = __instance.ownedBuilding; } catch { owned = null; }
                if (ReferenceEquals(owned, null)) return true;
                if (ReferenceEquals(___selected, null)) return true;
                if (!ReferenceEquals(___activeCellObject, null))
                {
                    ___autoSelectCellObject = null;
                    return false;
                }
                Transform at = null;
                try { at = anchor.transform; } catch { at = null; }
                if (ReferenceEquals(at, null)) return true;
                FarmGridCellObject sel = null;
                try { sel = owned.GetSelectableObject(at); } catch { sel = null; }
                if (!ReferenceEquals(sel, null) && !ReferenceEquals(sel.go, null) && sel.bPlaced)
                {
                    ___autoSelectCellObject = sel;
                    ___currentContext = Event_FarmGridEditMode.FarmEditModeContext.CELL_SELECT;
                    try { P2FarmBuildPatch.SelectCellsFor(__instance, owned, ___selected, sel.x, sel.y, sel.xMax, sel.yMax, FarmGridCell.GridCellState.SELECTED, ref ___prevX, ref ___prevY, ref ___prevXMax, ref ___prevYMax, ref ___prevCellState); } catch { }
                }
                else
                {
                    int gx = 0;
                    int gy = 0;
                    try { owned.GetGridCellAtWorldPos(at.position, out gx, out gy); } catch { gx = 0; gy = 0; }
                    try { P2FarmBuildPatch.SelectCellsFor(__instance, owned, ___selected, gx, gy, gx, gy, FarmGridCell.GridCellState.SELECTED, ref ___prevX, ref ___prevY, ref ___prevXMax, ref ___prevYMax, ref ___prevCellState); } catch { }
                }
                return false;
            }
            catch { return true; }
        }
    }

    [HarmonyPatch(typeof(OBJ_OwnedBuilding), "CheckIntersection")]
    internal static class Patch_OwnedBuildingCheckIntersection_Anchor
    {
        static bool Prefix(OBJ_OwnedBuilding __instance, ref bool __result)
        {
            try
            {
                PlayerController anchor = null;
                try { anchor = P2FarmBuildPatch.GetAnchorP2OrNull(); } catch { anchor = null; }
                if (ReferenceEquals(anchor, null)) return true;
                bool hit = false;
                try { hit = P2FarmBuildPatch.CheckIntersectionFor(__instance, anchor); } catch { return true; }
                __result = hit;
                return false;
            }
            catch { return true; }
        }
    }

    [HarmonyPatch(typeof(OBJ_OwnedBuilding), "PlayerRespawnAtClosestEdge")]
    internal static class Patch_OwnedBuildingRespawnClosest_Anchor
    {
        static bool Prefix(OBJ_OwnedBuilding __instance, FarmGridCellObject obj, ref int __result)
        {
            try
            {
                PlayerController anchor = null;
                try { anchor = P2FarmBuildPatch.GetAnchorP2OrNull(); } catch { anchor = null; }
                if (ReferenceEquals(anchor, null)) return true;
                int num = -1;
                try { num = P2FarmBuildPatch.RespawnClosestEdgeFor(__instance, anchor, obj); } catch { return true; }
                if (num < 0) return true;
                __result = num;
                return false;
            }
            catch { return true; }
        }
    }

    [HarmonyPatch(typeof(OBJ_OwnedBuilding), "PlayerRespawnAtEdge")]
    internal static class Patch_OwnedBuildingRespawnAtEdge_Anchor
    {
        static bool Prefix(OBJ_OwnedBuilding __instance, FarmGridCellObject obj, int edgeChoice)
        {
            try
            {
                PlayerController anchor = null;
                try { anchor = P2FarmBuildPatch.GetAnchorP2OrNull(); } catch { anchor = null; }
                if (ReferenceEquals(anchor, null)) return true;
                try { P2FarmBuildPatch.RespawnAtEdgeFor(__instance, anchor, obj, edgeChoice); } catch { return true; }
                return false;
            }
            catch { return true; }
        }
    }

    [HarmonyPatch(typeof(OBJ_OwnedBuilding), "AssessPlayerRespawn")]
    internal static class Patch_OwnedBuildingAssessRespawn_Anchor
    {
        static bool Prefix(OBJ_OwnedBuilding __instance, FarmGridCellObject obj, OBJ_ResourcePointBase rp)
        {
            try
            {
                PlayerController anchor = null;
                try { anchor = P2FarmBuildPatch.GetAnchorP2OrNull(); } catch { anchor = null; }
                if (ReferenceEquals(anchor, null)) return true;
                try { P2FarmBuildPatch.AssessFor(__instance, anchor, obj, rp); } catch { return true; }
                return false;
            }
            catch { return true; }
        }
    }

    [HarmonyPatch(typeof(InputController), "PollInput_PickUpFarmObject")]
    internal static class Patch_FarmPollPickup_OR
    {
        static void Postfix(ref bool __result)
        {
            try
            {
                bool p1 = false;
                bool p2 = false;
                try { P2FarmBuildPatch.FarmPickupPlaceEdges(out p1, out p2); } catch { return; }
                try { P2FarmBuildPatch.ResolveFarmPoll(ref __result, p1, p2, true); } catch { }
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(InputController), "PollInput_PlaceFarmObject")]
    internal static class Patch_FarmPollPlace_OR
    {
        static void Postfix(ref bool __result)
        {
            try
            {
                bool p1 = false;
                bool p2 = false;
                try { P2FarmBuildPatch.FarmPickupPlaceEdges(out p1, out p2); } catch { return; }
                try { P2FarmBuildPatch.ResolveFarmPoll(ref __result, p1, p2, true); } catch { }
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(InputController), "PollInput_DeleteFarmObject")]
    internal static class Patch_FarmPollDelete_OR
    {
        static void Postfix(ref bool __result)
        {
            try
            {
                bool p1 = false;
                bool p2 = false;
                try { P2FarmBuildPatch.FarmDeleteEdges(out p1, out p2); } catch { return; }
                try { P2FarmBuildPatch.ResolveFarmPoll(ref __result, p1, p2, true); } catch { }
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(InputController), "PollInput_RotateFarmObjectLeft")]
    internal static class Patch_FarmPollRotateLeft_OR
    {
        static void Postfix(ref bool __result)
        {
            try
            {
                bool p1 = false;
                bool p2 = false;
                try { P2FarmBuildPatch.FarmRotateLeftEdges(out p1, out p2); } catch { return; }
                try { P2FarmBuildPatch.ResolveFarmPoll(ref __result, p1, p2, false); } catch { }
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(InputController), "PollInput_RotateFarmObjectRight")]
    internal static class Patch_FarmPollRotateRight_OR
    {
        static void Postfix(ref bool __result)
        {
            try
            {
                bool p1 = false;
                bool p2 = false;
                try { P2FarmBuildPatch.FarmRotateRightEdges(out p1, out p2); } catch { return; }
                try { P2FarmBuildPatch.ResolveFarmPoll(ref __result, p1, p2, false); } catch { }
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(InputController), "PollInput_MenuAffirmative")]
    internal static class Patch_FarmPollAffirm_OR
    {
        static void Postfix(ref bool __result)
        {
            try
            {
                bool p1 = false;
                bool p2 = false;
                try { P2FarmBuildPatch.FarmAffirmEdges(out p1, out p2); } catch { return; }
                try { P2FarmBuildPatch.ResolveFarmPoll(ref __result, p1, p2, false); } catch { }
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(InputController), "PollInput_MenuBack")]
    internal static class Patch_FarmPollBack_OR
    {
        static void Postfix(ref bool __result)
        {
            try
            {
                bool p1 = false;
                bool p2 = false;
                try { P2FarmBuildPatch.FarmBackEdges(out p1, out p2); } catch { return; }
                try { P2FarmBuildPatch.ResolveFarmPoll(ref __result, p1, p2, false); } catch { }
            }
            catch { }
        }
    }

    // P1 roams outside while P2 owns the session inside: forward P1's world inputs.
    // Vanilla locks P1 to Move|Rotate for the whole session and never polls world
    // actions in GRID_EDIT_MODE, so without this P1-outside could only walk.
    [HarmonyPatch(typeof(Event_FarmGridEditMode), "SequenceStep1")]
    internal static class Patch_FarmEditStep1_P1Outsider
    {
        static void Postfix(Event_FarmGridEditMode __instance)
        {
            try
            {
                bool p2active = false;
                try { p2active = PlayerRegistry.IsP2Active; } catch { p2active = false; }
                if (!p2active) return;
                try { if (TimeController.instance != null && TimeController.instance.IsGamePaused()) return; } catch { }
                OBJ_OwnedBuilding b = P2FarmBuildPatch.ActiveBuilding;
                if (ReferenceEquals(b, null))
                {
                    try { b = __instance.ownedBuilding; } catch { b = null; }
                }
                if (ReferenceEquals(b, null)) return;
                try { P2FarmBuildPatch.ManageFarmCameras(); } catch { }
                PlayerController p1 = null;
                PlayerController p2 = null;
                try { p1 = PlayerRegistry.P1; } catch { p1 = null; }
                try { p2 = PlayerRegistry.P2; } catch { p2 = null; }
                if (!P2FarmBuildPatch.IsValidFarmPlayer(p1)) return;
                bool p1in = false;
                try { p1in = P2FarmBuildPatch.IsInsideFarm(b, p1); } catch { p1in = false; }
                if (p1in) return;
                if (!P2FarmBuildPatch.IsValidFarmPlayer(p2)) return;
                bool p2in = false;
                try { p2in = P2FarmBuildPatch.IsInsideFarm(b, p2); } catch { p2in = false; }
                if (!p2in) return;
                try { P2FarmBuildPatch.ForwardP1Outsider(b, p1); } catch { }
            }
            catch { }
        }
    }

    // Single writer: swallow per-building vanilla happiness requests once the central
    // driver is alive. Fail-safe: before the first successful drive (or on any error)
    // vanilla flows untouched, so P1-solo is byte-identical.
    [HarmonyPatch(typeof(GameController), "Action_RequestFarmHappinessMenu")]
    internal static class Patch_FarmHappinessRequest_Swallow
    {
        static bool Prefix(bool bShow, OBJ_OwnedBuilding obj)
        {
            try
            {
                bool p2active = false;
                try { p2active = PlayerRegistry.IsP2Active; } catch { p2active = false; }
                if (!p2active) return true;
                bool alive = false;
                try { alive = P2FarmBuildPatch.HappinessDriverAlive; } catch { alive = false; }
                if (!alive) return true;
                return false;
            }
            catch { return true; }
        }
    }

    // Central driver runs before vanilla's own UpdateFarmMenuVisibility inside TickMenus:
    // same frame, no lag. Fail-open: any problem lets vanilla continue.
    [HarmonyPatch(typeof(MenuManager), "TickMenus")]
    internal static class Patch_MenuManagerTickMenus_FarmDriver
    {
        static void Prefix()
        {
            try { P2FarmBuildPatch.DriveFarmHappiness(); } catch { }
        }
    }
}
