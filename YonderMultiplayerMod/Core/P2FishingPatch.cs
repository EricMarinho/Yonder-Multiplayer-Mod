using System;
using System.Reflection;
using UnityEngine;
using HarmonyLib;

namespace YonderMultiplayerMod.Core
{
    public static class P2FishingPatch
    {
        public static PlayerController CurrentFisher = null;
        private static PlayerController _savedInstance = null;
        private static bool _patched = false;
        private static readonly object _lock = new object();
        private static FieldInfo _instanceField = null;

        public static void EnsurePatched()
        {
            try
            {
                lock (_lock)
                {
                    if (_patched) return;
                    try
                    {
                        _instanceField = typeof(PlayerController).GetField("instance", BindingFlags.Public | BindingFlags.Static);
                    }
                    catch { _instanceField = null; }
                    Harmony harmony = new Harmony("com.seuusuario.yondermultiplayer.p2fishing");
                    try
                    {
                        harmony.PatchAll();
                    }
                    catch (Exception ex)
                    {
                        try { Debug.Log(string.Format("[YonderMultiplayerMod] P2FishingPatch PatchAll failed: {0}: {1}", ex.GetType().Name, ex.Message)); } catch { }
                        try { harmony.PatchAll(typeof(P2FishingPatch).Assembly); } catch { }
                    }
                    _patched = true;
                    try { Debug.Log("[YonderMultiplayerMod] P2FishingPatch Harmony patches applied"); } catch { }
                }
            }
            catch { }
        }

        internal static bool IsP2Fisher(PlayerController pc)
        {
            try
            {
                if (ReferenceEquals(pc, null)) return false;
                if (ReferenceEquals(CurrentFisher, null)) return false;
                return ReferenceEquals(pc, CurrentFisher) && P2InputGuard.IsP2Instance(pc);
            }
            catch { return false; }
        }

        internal static void SetFisher(PlayerController pc)
        {
            try { CurrentFisher = pc; } catch { }
            try
            {
                string name = "null";
                try { if (!ReferenceEquals(pc, null) && !ReferenceEquals(pc.gameObject, null)) name = pc.gameObject.name; } catch { }
                Debug.Log(string.Format("[YonderMultiplayerMod] Fishing fisher set to {0} id={1}", name, ReferenceEquals(pc, null) ? 0 : pc.GetInstanceID()));
            }
            catch { }
        }

        internal static void ClearFisher()
        {
            try
            {
                if (!ReferenceEquals(CurrentFisher, null))
                {
                    Debug.Log(string.Format("[YonderMultiplayerMod] Fishing fisher cleared was {0}", CurrentFisher.GetInstanceID()));
                }
            }
            catch { }
            try { CurrentFisher = null; } catch { }
            try { _savedInstance = null; } catch { }
        }

        internal static bool IsFishingActive()
        {
            try
            {
                if (ReferenceEquals(GameController.instance, null)) return false;
                return GameController.instance.HasActiveEventSequence(EventSequence.EventSequenceType.PLAYER_FISHING);
            }
            catch { return false; }
        }

        internal static bool TrySwapIn()
        {
            try
            {
                if (ReferenceEquals(CurrentFisher, null)) return false;
                if (!IsFishingActive())
                {
                    ClearFisher();
                    return false;
                }
                if (ReferenceEquals(_instanceField, null))
                {
                    try { _instanceField = typeof(PlayerController).GetField("instance", BindingFlags.Public | BindingFlags.Static); } catch { _instanceField = null; }
                    if (ReferenceEquals(_instanceField, null)) return false;
                }
                PlayerController cur = null;
                try { cur = (PlayerController)_instanceField.GetValue(null); } catch { cur = null; }
                if (ReferenceEquals(cur, null))
                {
                    try { cur = PlayerRegistry.P1; } catch { cur = null; }
                }
                _savedInstance = cur;
                if (ReferenceEquals(cur, CurrentFisher)) return false;
                try { _instanceField.SetValue(null, CurrentFisher); } catch { return false; }
                return true;
            }
            catch { return false; }
        }

        internal static void TrySwapOut()
        {
            try
            {
                if (ReferenceEquals(_instanceField, null)) return;
                PlayerController cur = null;
                try { cur = (PlayerController)_instanceField.GetValue(null); } catch { cur = null; }
                if (!ReferenceEquals(cur, CurrentFisher))
                {
                    _savedInstance = null;
                    return;
                }
                PlayerController toRestore = _savedInstance;
                if (ReferenceEquals(toRestore, null))
                {
                    try { toRestore = PlayerRegistry.P1; } catch { toRestore = null; }
                }
                if (!ReferenceEquals(toRestore, null))
                {
                    try { _instanceField.SetValue(null, toRestore); } catch { }
                }
                _savedInstance = null;
                // if fishing ended, clear fisher
                try { if (!IsFishingActive()) ClearFisher(); } catch { }
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(OBJ_WaterBody), "Interact")]
    internal static class Patch_OBJWaterBody_Interact_Fishing
    {
        static bool Prefix(OBJ_WaterBody __instance, Actor targetActor, ref bool __result)
        {
            try
            {
                if (ReferenceEquals(targetActor, null)) return true;
                if (targetActor.type != Actor.ActorType.PLAYER) return true;
                PlayerController pc = targetActor as PlayerController;
                if (ReferenceEquals(pc, null)) return true;

                bool isP2 = false;
                try { isP2 = P2InputGuard.IsP2Instance(pc); } catch { isP2 = false; }

                // Fishing should work even if targetActor is null due to bGrounded hover; only require hasPole and not stasis
                // Keep loose check: if player has a target and it's not this water, still allow if close (within fishing range)
                // For now allow any water body when hasPole to ensure P2 can fish when prompt is visible
                // (original strict check caused P2 can't fish when bGrounded false)

                // For sequential, block if already fishing
                bool already = false;
                try { already = P2FishingPatch.IsFishingActive(); } catch { already = false; }
                if (already)
                {
                    try { Debug.Log(string.Format("[YonderMultiplayerMod] Fishing blocked - already fishing fisher={0} attempt by {1} isP2={2}", ReferenceEquals(P2FishingPatch.CurrentFisher, null) ? 0 : P2FishingPatch.CurrentFisher.GetInstanceID(), pc.GetInstanceID(), isP2)); } catch { }
                    __result = false;
                    return false;
                }

                // Validate tool: fisher must have fishing pole selected
                bool hasPoleSelected = false;
                try { hasPoleSelected = pc.GetSelectedToolClass() == IngredientUsageClass.FISHINGPOLE; } catch { hasPoleSelected = false; }
                if (!hasPoleSelected)
                {
                    // let vanilla handle: it will return false anyway due ToolRequirementCheck, but we prevent setting fisher
                    return true;
                }

                // Fishing is West (X) only — South (A/Jump) must never trigger fishing, even when both have prompt
                bool westDown = false;
                try
                {
                    if (isP2)
                    {
                        try { if (Input.GetKey(KeyCode.Joystick2Button2)) westDown = true; } catch { }
                        try { if (!westDown && Plugin.P2SourceStatic != null && Plugin.P2SourceStatic.InteractDown()) westDown = true; } catch { }
                        // also check Rewired Joystick2 Button2
                        try
                        {
                            Type t = Type.GetType("Rewired.ReInput, Rewired_Core");
                            if (!westDown && !ReferenceEquals(t, null))
                            {
                                System.Reflection.PropertyInfo controllersProp = t.GetProperty("controllers");
                                if (!ReferenceEquals(controllersProp, null))
                                {
                                    object controllersObj = controllersProp.GetValue(null, null);
                                    if (!ReferenceEquals(controllersObj, null))
                                    {
                                        System.Reflection.PropertyInfo joysticksProp = controllersObj.GetType().GetProperty("Joysticks");
                                        object joysticks = null;
                                        if (!ReferenceEquals(joysticksProp, null)) try { joysticks = joysticksProp.GetValue(controllersObj, null); } catch { }
                                        if (!ReferenceEquals(joysticks, null))
                                        {
                                            System.Reflection.MethodInfo getItem = joysticks.GetType().GetMethod("get_Item", new Type[] { typeof(int) });
                                            object joy2 = null;
                                            if (!ReferenceEquals(getItem, null)) try { joy2 = getItem.Invoke(joysticks, new object[] { 1 }); } catch { }
                                            if (!ReferenceEquals(joy2, null))
                                            {
                                                System.Reflection.MethodInfo getBtnDown = joy2.GetType().GetMethod("GetButtonDown", new Type[] { typeof(int) });
                                                if (!ReferenceEquals(getBtnDown, null))
                                                {
                                                    object r = getBtnDown.Invoke(joy2, new object[] { 2 });
                                                    if (r is bool && (bool)r) westDown = true;
                                                }
                                            }
                                        }
                                    }
                                }
                            }
                        }
                        catch { }
                    }
                    else
                    {
                        try { if (Input.GetKey(KeyCode.Joystick1Button2)) westDown = true; } catch { }
                        try { if (Input.GetKey(KeyCode.Joystick1Button1)) { /* East should not fish */ } } catch { }
                        // P1 West via Rewired Player0 Button2 as fallback
                        try
                        {
                            Type t = Type.GetType("Rewired.ReInput, Rewired_Core");
                            if (!westDown && !ReferenceEquals(t, null))
                            {
                                System.Reflection.PropertyInfo controllersProp = t.GetProperty("controllers");
                                if (!ReferenceEquals(controllersProp, null))
                                {
                                    object controllersObj = controllersProp.GetValue(null, null);
                                    if (!ReferenceEquals(controllersObj, null))
                                    {
                                        System.Reflection.PropertyInfo joysticksProp = controllersObj.GetType().GetProperty("Joysticks");
                                        object joysticks = null;
                                        if (!ReferenceEquals(joysticksProp, null)) try { joysticks = joysticksProp.GetValue(controllersObj, null); } catch { }
                                        if (!ReferenceEquals(joysticks, null))
                                        {
                                            System.Reflection.MethodInfo getItem = joysticks.GetType().GetMethod("get_Item", new Type[] { typeof(int) });
                                            object joy1 = null;
                                            if (!ReferenceEquals(getItem, null)) try { joy1 = getItem.Invoke(joysticks, new object[] { 0 }); } catch { }
                                            if (!ReferenceEquals(joy1, null))
                                            {
                                                System.Reflection.MethodInfo getBtnDown = joy1.GetType().GetMethod("GetButtonDown", new Type[] { typeof(int) });
                                                if (!ReferenceEquals(getBtnDown, null))
                                                {
                                                    object r = getBtnDown.Invoke(joy1, new object[] { 2 });
                                                    if (r is bool && (bool)r) westDown = true;
                                                }
                                            }
                                        }
                                    }
                                }
                            }
                        }
                        catch { }
                        // also allow keyboard E for P1
                        try { if (!westDown && Input.GetKeyDown(KeyCode.E)) westDown = true; } catch { }
                    }
                }
                catch { westDown = false; }
                if (!westDown)
                {
                    // Not West — this Interact was triggered by Jump/South or other, do not start fishing
                    __result = false;
                    return false;
                }

                // Also ensure water body not in stasis (base CanInteract = !bStasis)
                bool isStasis = false;
                try
                {
                    FieldInfo fStasis = typeof(Actor).GetField("bStasis", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    if (!ReferenceEquals(fStasis, null))
                    {
                        object v = fStasis.GetValue(__instance);
                        if (v is bool) isStasis = (bool)v;
                    }
                }
                catch { isStasis = false; }
                if (isStasis)
                {
                    return true;
                }

                // Ensure held tool visual is up to date for P2 (bobber needs attached pole)
                try { if (isP2) pc.UpdateHeldTool(); } catch { }
                try
                {
                    if (isP2)
                    {
                        // Force re-select fishing pole to ensure bobber attach point is valid
                        IngredientTypes curTool = IngredientTypes.NONE;
                        try { curTool = pc.GetSelectedToolType(); } catch { curTool = IngredientTypes.NONE; }
                        if (curTool == IngredientTypes.FISHING_POLE)
                        {
                            try { pc.SelectToolByType(IngredientTypes.FISHING_POLE); } catch { }
                            try { pc.UpdateHeldTool(); } catch { }
                        }
                    }
                }
                catch { }

                Vector3 fishingPos = Vector3.zero;
                try { fishingPos = pc.GetFishingPos(); } catch { fishingPos = pc.GetPos(); }

                // Final bobber sanity before starting — if still null for P2, try to recover and abort if not recoverable
                if (isP2)
                {
                    Transform testBob = null;
                    try { testBob = pc.GetFishingToolBobber(); } catch { testBob = null; }
                    if (ReferenceEquals(testBob, null))
                    {
                        try { Debug.Log("[YonderMultiplayerMod] P2 bobber still null before fishing, aborting to avoid NRE"); } catch { }
                        __result = false;
                        return false;
                    }
                }

                // Set fisher before calling Action_PlayerFishing
                try { P2FishingPatch.SetFisher(pc); } catch { }

                try
                {
                    if (!ReferenceEquals(GameController.instance, null))
                    {
                        GameController.instance.Action_PlayerFishing(__instance, fishingPos);
                    }
                }
                catch (Exception ex)
                {
                    try { Debug.Log(string.Format("[YonderMultiplayerMod] P2Fishing Interact Action_PlayerFishing failed: {0}: {1}", ex.GetType().Name, ex.Message)); } catch { }
                    try { P2FishingPatch.ClearFisher(); } catch { }
                }

                __result = true;
                return false;
            }
            catch (Exception ex)
            {
                try { Debug.Log(string.Format("[YonderMultiplayerMod] P2Fishing Interact prefix error: {0}: {1}", ex.GetType().Name, ex.Message)); } catch { }
                return true;
            }
        }
    }

    [HarmonyPatch(typeof(GameController), "Action_PlayerFishing")]
    internal static class Patch_GameController_Action_PlayerFishing_SeqGuard
    {
        static bool Prefix(Actor engagedActor, Vector3 pos)
        {
            try
            {
                bool already = false;
                try { already = P2FishingPatch.IsFishingActive(); } catch { already = false; }
                if (already)
                {
                    try { Debug.Log("[YonderMultiplayerMod] Fishing blocked in Action_PlayerFishing - already active"); } catch { }
                    return false;
                }
                // If fisher not set (P1 vanilla path that bypassed OBJ_WaterBody patch), set to P1
                if (ReferenceEquals(P2FishingPatch.CurrentFisher, null))
                {
                    try
                    {
                        PlayerController p1 = PlayerRegistry.P1;
                        if (!ReferenceEquals(p1, null))
                        {
                            P2FishingPatch.SetFisher(p1);
                        }
                    }
                    catch { }
                }
            }
            catch { }
            return true;
        }
    }

    [HarmonyPatch(typeof(EventSequence), "TickSequence")]
    internal static class Patch_EventSequence_TickSequence_FishingSwap
    {
        static void Prefix(EventSequence __instance)
        {
            try
            {
                if (ReferenceEquals(__instance, null)) return;
                if (__instance.type != EventSequence.EventSequenceType.PLAYER_FISHING) return;
                if (ReferenceEquals(P2FishingPatch.CurrentFisher, null)) return;
                P2FishingPatch.TrySwapIn();
            }
            catch { }
        }
        static void Postfix(EventSequence __instance)
        {
            try
            {
                if (ReferenceEquals(__instance, null)) return;
                if (__instance.type != EventSequence.EventSequenceType.PLAYER_FISHING) return;
                P2FishingPatch.TrySwapOut();
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(EventSequence), "EndEvent")]
    internal static class Patch_EventSequence_EndEvent_FishingClear
    {
        static void Postfix(EventSequence __instance)
        {
            try
            {
                if (ReferenceEquals(__instance, null)) return;
                if (__instance.type != EventSequence.EventSequenceType.PLAYER_FISHING) return;
                P2FishingPatch.ClearFisher();
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(OBJ_WaterBody), "AttemptHarvest")]
    internal static class Patch_OBJWaterBody_AttemptHarvest_FisherInv
    {
        static bool Prefix(OBJ_WaterBody __instance, IngredientTypes fishType)
        {
            try
            {
                if (ReferenceEquals(P2FishingPatch.CurrentFisher, null)) return true;
                PlayerController fisher = P2FishingPatch.CurrentFisher;
                if (ReferenceEquals(fisher, null)) return true;
                // only redirect if fisher is P2 (P1 can go vanilla)
                bool isP2 = false;
                try { isP2 = P2InputGuard.IsP2Instance(fisher); } catch { isP2 = false; }
                if (!isP2) return true;
                try { fisher.AddItem(fishType, true); } catch { }
                try { SoundController.instance.Play_RandomPickupSound(); } catch { }
                // replicate consumed logic from original without giving to P1
                try
                {
                    FieldInfo fUses = typeof(OBJ_WaterBody).GetField("currentNumberOfUses", BindingFlags.NonPublic | BindingFlags.Instance);
                    FieldInfo fConsumed = typeof(OBJ_WaterBody).GetField("bConsumed", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    FieldInfo fConsumedTime = typeof(OBJ_WaterBody).GetField("consumedTime", BindingFlags.NonPublic | BindingFlags.Instance);
                    if (!ReferenceEquals(fUses, null))
                    {
                        int uses = 0;
                        try { uses = (int)fUses.GetValue(__instance); } catch { uses = 0; }
                        uses--;
                        try { fUses.SetValue(__instance, uses); } catch { }
                        if (uses <= 0)
                        {
                            try { if (!ReferenceEquals(fConsumed, null)) fConsumed.SetValue(__instance, true); } catch { }
                            try { if (!ReferenceEquals(fConsumedTime, null)) fConsumedTime.SetValue(__instance, TimeController.instance.GetGameTime()); } catch { }
                        }
                    }
                }
                catch { }
                return false;
            }
            catch { return true; }
        }
    }

    [HarmonyPatch(typeof(InputController), "PollInput_FishingMoveX")]
    internal static class Patch_InputController_FishingMoveX_Fisher
    {
        static bool Prefix(ref float __result)
        {
            try
            {
                if (ReferenceEquals(P2FishingPatch.CurrentFisher, null)) return true;
                bool isP2 = false;
                try { isP2 = P2InputGuard.IsP2Instance(P2FishingPatch.CurrentFisher); } catch { isP2 = false; }
                if (!isP2) return true;
                float mx = 0f;
                try
                {
                    if (!ReferenceEquals(Plugin.P2SourceStatic, null))
                    {
                        mx = Plugin.P2SourceStatic.MoveX();
                    }
                    else
                    {
                        IInputSource s = null;
                        try { s = P2FishingPatch.CurrentFisher.GetComponent<YonderMultiplayerMod.Core.CoopPlayer>() as IInputSource; } catch { }
                    }
                }
                catch { mx = 0f; }
                // also add Rewired direct if source zero? Source already handles Rewired.
                // Clamp
                try { mx = Mathf.Clamp(mx, -1f, 1f); } catch { }
                __result = mx;
                return false;
            }
            catch { return true; }
        }
    }

    [HarmonyPatch(typeof(InputController), "PollInput_FishingMoveY")]
    internal static class Patch_InputController_FishingMoveY_Fisher
    {
        static bool Prefix(ref float __result)
        {
            try
            {
                if (ReferenceEquals(P2FishingPatch.CurrentFisher, null)) return true;
                bool isP2 = false;
                try { isP2 = P2InputGuard.IsP2Instance(P2FishingPatch.CurrentFisher); } catch { isP2 = false; }
                if (!isP2) return true;
                float my = 0f;
                try
                {
                    if (!ReferenceEquals(Plugin.P2SourceStatic, null))
                    {
                        my = Plugin.P2SourceStatic.MoveY();
                    }
                }
                catch { my = 0f; }
                try { my = Mathf.Clamp(my, -1f, 1f); } catch { }
                __result = my;
                return false;
            }
            catch { return true; }
        }
    }

    [HarmonyPatch(typeof(InputController), "PollInput_MenuBack")]
    internal static class Patch_InputController_MenuBack_AnyFisherCancel
    {
        static void Postfix(ref bool __result)
        {
            try
            {
                if (__result) return;
                if (!P2FishingPatch.IsFishingActive()) return;
                if (ReferenceEquals(P2FishingPatch.CurrentFisher, null)) return;
                // Any fisher can cancel: check P2 input (Joystick2Button1) and P1 (Joystick1Button1/Esc) via Plugin sources
                bool p2Cancel = false;
                bool p1Cancel = false;
                try
                {
                    if (!ReferenceEquals(Plugin.P2SourceStatic, null))
                    {
                        // InteractDown maps to Joystick2Button1 for P2, which is Cancel in fishing
                        // Also check direct key
                        if (Plugin.P2SourceStatic.InteractDown()) p2Cancel = true;
                        // direct fallback for robustness
                        try { if (Input.GetKeyDown(KeyCode.Joystick2Button1)) p2Cancel = true; } catch { }
                        try { if (Input.GetKeyDown(KeyCode.Joystick2Button0)) p2Cancel = true; } catch { }
                    }
                }
                catch { }
                try
                {
                    if (!ReferenceEquals(Plugin.P1SourceStatic, null))
                    {
                        try { if (Input.GetKeyDown(KeyCode.Joystick1Button1)) p1Cancel = true; } catch { }
                        try { if (Input.GetKeyDown(KeyCode.Escape)) p1Cancel = true; } catch { }
                        try { if (Input.GetKeyDown(KeyCode.Joystick1Button0)) p1Cancel = true; } catch { }
                    }
                }
                catch { }
                if (p2Cancel || p1Cancel)
                {
                    __result = true;
                    try { Debug.Log(string.Format("[YonderMultiplayerMod] Fishing cancel by {0}", p2Cancel ? "P2" : "P1")); } catch { }
                }
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(PlayerController), "IsAllowedToInteract")]
    internal static class Patch_PlayerController_IsAllowedToInteract_Fishing
    {
        static bool Prefix(PlayerController __instance, ref bool __result)
        {
            try
            {
                if (ReferenceEquals(__instance, null)) return true;
                bool isP2 = false;
                try { isP2 = P2InputGuard.IsP2Instance(__instance); } catch { isP2 = false; }
                if (!isP2) return true;
                bool hasPole = false;
                try { hasPole = __instance.GetSelectedToolClass() == IngredientUsageClass.FISHINGPOLE; } catch { hasPole = false; }
                if (!hasPole) return true;
                // Allow fishing even if not grounded, so UpdateFishingChecks can run
                __result = true;
                return false;
            }
            catch { return true; }
        }
    }

    [HarmonyPatch(typeof(PlayerController), "UpdateInteractionTarget")]
    internal static class Patch_PlayerController_UpdateInteractionTarget_FishingContext
    {
        static void Prefix(PlayerController __instance) { try { P2WorldIconManager.SetCurrentInteractionPlayer(__instance); } catch { } }
        static void Postfix() { try { P2WorldIconManager.SetCurrentInteractionPlayer(null); } catch { } }
    }

    [HarmonyPatch(typeof(PlayerController), "HasActiveQuestType")]
    internal static class Patch_PlayerController_HasActiveQuestType_Guard
    {
        static bool Prefix(PlayerController __instance, QuestType questType, ref bool __result)
        {
            try
            {
                if (ReferenceEquals(__instance, null)) { __result = false; return false; }
                FieldInfo fQuests = typeof(PlayerController).GetField("quests", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                if (!ReferenceEquals(fQuests, null))
                {
                    object arrObj = null;
                    try { arrObj = fQuests.GetValue(__instance); } catch { arrObj = null; }
                    if (ReferenceEquals(arrObj, null)) { __result = false; return false; }
                    Array arr = arrObj as Array;
                    if (ReferenceEquals(arr, null)) { __result = false; return false; }
                    int idx = (int)questType;
                    if (idx < 0 || idx >= arr.Length) { __result = false; return false; }
                }
            }
            catch { }
            return true;
        }
    }

    [HarmonyPatch(typeof(PlayerController), "HasCompletedQuest", new Type[] { typeof(QuestType) })]
    internal static class Patch_PlayerController_HasCompletedQuest_Guard
    {
        static bool Prefix(PlayerController __instance, QuestType questType, ref bool __result)
        {
            try
            {
                if (ReferenceEquals(__instance, null)) { __result = false; return false; }
                // If this is P2 and quests null, delegate to P1 (host progress)
                bool isP2 = false;
                try { isP2 = P2InputGuard.IsP2Instance(__instance); } catch { isP2 = false; }
                if (isP2)
                {
                    FieldInfo fQuests = typeof(PlayerController).GetField("quests", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    if (!ReferenceEquals(fQuests, null))
                    {
                        object arrObj = null;
                        try { arrObj = fQuests.GetValue(__instance); } catch { arrObj = null; }
                        if (ReferenceEquals(arrObj, null))
                        {
                            PlayerController p1 = null;
                            try { p1 = PlayerRegistry.P1; } catch { p1 = null; }
                            if (!ReferenceEquals(p1, null))
                            {
                                __result = p1.HasCompletedQuest(questType);
                                return false;
                            }
                            __result = false;
                            return false;
                        }
                        Array arr = arrObj as Array;
                        if (ReferenceEquals(arr, null)) { __result = false; return false; }
                        int idx = (int)questType;
                        if (idx < 0 || idx >= arr.Length) { __result = false; return false; }
                        // also check element null
                        object elem = arr.GetValue(idx);
                        if (ReferenceEquals(elem, null)) { __result = false; return false; }
                    }
                }
                else
                {
                    FieldInfo fQuests = typeof(PlayerController).GetField("quests", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    if (!ReferenceEquals(fQuests, null))
                    {
                        object arrObj = null;
                        try { arrObj = fQuests.GetValue(__instance); } catch { arrObj = null; }
                        if (ReferenceEquals(arrObj, null)) { __result = false; return false; }
                        Array arr = arrObj as Array;
                        if (ReferenceEquals(arr, null)) { __result = false; return false; }
                        int idx = (int)questType;
                        if (idx < 0 || idx >= arr.Length) { __result = false; return false; }
                    }
                }
            }
            catch { }
            return true;
        }
    }

    [HarmonyPatch(typeof(Event_PlayerFishing), "SequenceStep1")]
    internal static class Patch_Event_PlayerFishing_Step1_Guard
    {
        static bool Prefix(Event_PlayerFishing __instance)
        {
            try
            {
                if (ReferenceEquals(P2FishingPatch.CurrentFisher, null)) return true;
                // Guard against null bobber due to missing pole — try to recover first
                Transform bob = null;
                Transform attach = null;
                try { bob = P2FishingPatch.CurrentFisher.GetFishingToolBobber(); } catch { bob = null; }
                try { attach = P2FishingPatch.CurrentFisher.GetFishingBobberAttachPoint(); } catch { attach = null; }
                if (ReferenceEquals(bob, null) || ReferenceEquals(attach, null))
                {
                    try { P2FishingPatch.CurrentFisher.UpdateHeldTool(); } catch { }
                    try { bob = P2FishingPatch.CurrentFisher.GetFishingToolBobber(); } catch { bob = null; }
                    try { attach = P2FishingPatch.CurrentFisher.GetFishingBobberAttachPoint(); } catch { attach = null; }
                    if (ReferenceEquals(bob, null) || ReferenceEquals(attach, null))
                    {
                        try { Debug.Log("[YonderMultiplayerMod] Fishing Step1 guard: bobber null for fisher, stopping"); } catch { }
                        try { __instance.Stop(); } catch { }
                        try { __instance.sequenceStep.Hold(true); } catch { }
                        return false;
                    }
                }
            }
            catch { }
            return true;
        }
    }

    [HarmonyPatch(typeof(Event_PlayerFishing), "SequenceStep2")]
    internal static class Patch_Event_PlayerFishing_Step2_Guard
    {
        static bool Prefix(Event_PlayerFishing __instance)
        {
            try
            {
                if (ReferenceEquals(P2FishingPatch.CurrentFisher, null)) return true;
                // Ensure bobber exists before Step2 tries to move it
                FieldInfo fBobber = typeof(Event_PlayerFishing).GetField("bobberTransform", BindingFlags.NonPublic | BindingFlags.Instance);
                Transform bob = null;
                if (!ReferenceEquals(fBobber, null))
                {
                    try { bob = fBobber.GetValue(__instance) as Transform; } catch { bob = null; }
                }
                if (ReferenceEquals(bob, null))
                {
                    try { bob = P2FishingPatch.CurrentFisher.GetFishingToolBobber(); } catch { bob = null; }
                }
                if (ReferenceEquals(bob, null))
                {
                    try { Debug.Log("[YonderMultiplayerMod] Fishing Step2 guard: bobber null, stopping"); } catch { }
                    try { __instance.Stop(); } catch { }
                    try { __instance.sequenceStep.Hold(false); } catch { }
                    return false;
                }
            }
            catch { }
            return true;
        }
    }
}
