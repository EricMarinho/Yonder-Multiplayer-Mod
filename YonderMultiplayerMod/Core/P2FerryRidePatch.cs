using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace YonderMultiplayerMod.Core
{
    /// <summary>
    /// Ferry ride: per-interactor teleport, no auto-follow.
    /// Vanilla Event_032_FerryRide always acts on PlayerController.instance (P1).
    /// This patch remembers who used OBJ_RideFerry and warps only that traveler
    /// (waypoint walk + fade + destination), following the P2FastTravelStatuePatch
    /// pattern. The other player stays behind. P2StoryFollow ferry mirror removed.
    /// Net35 Unity 5.6 CLR2 - no ?. no interpolation no LINQ.
    /// </summary>
    public static class P2FerryRidePatch
    {
        private static Actor s_lastInteractor = null;
        private static float s_lastTime = -999f;
        internal static bool s_teleportInFlight = false;
        internal static float s_teleportStartTime = -999f;
        internal static PlayerController s_tripTraveler = null;
        internal static bool s_firstTickPending = false;
        internal static bool s_step1Started = false;
        internal static float s_step1StartTime = -999f;

        internal static void Remember(Actor a)
        {
            try
            {
                if (ReferenceEquals(a, null)) return;
                if (ReferenceEquals(a.gameObject, null)) return;
                try { if (s_teleportInFlight) return; } catch { }
                s_lastInteractor = a;
                try { s_lastTime = Time.realtimeSinceStartup; } catch { try { s_lastTime = Time.time; } catch { s_lastTime = 0f; } }
                string who = "unknown";
                try
                {
                    PlayerController p2 = null;
                    try { p2 = PlayerRegistry.P2; } catch { p2 = null; }
                    if (!ReferenceEquals(p2, null) && ReferenceEquals(a, p2)) who = "P2";
                    else
                    {
                        PlayerController p1 = null;
                        try { p1 = PlayerRegistry.P1; } catch { p1 = null; }
                        if (!ReferenceEquals(p1, null) && ReferenceEquals(a, p1)) who = "P1";
                        else who = a.gameObject.name;
                    }
                }
                catch { who = "err"; }
                try { Debug.Log(string.Format("[YonderMultiplayerMod] ferry Interact {0}", who)); } catch { }
            }
            catch { }
        }

        internal static PlayerController ResolveTarget()
        {
            try
            {
                Actor last = s_lastInteractor;
                if (!ReferenceEquals(last, null) && !ReferenceEquals(last.gameObject, null))
                {
                    PlayerController pc = last as PlayerController;
                    if (!ReferenceEquals(pc, null))
                    {
                        try
                        {
                            PlayerController p2 = null;
                            try { p2 = PlayerRegistry.P2; } catch { p2 = null; }
                            if (!ReferenceEquals(p2, null) && ReferenceEquals(pc, p2)) return pc;
                        }
                        catch { }
                        try
                        {
                            PlayerController p1 = null;
                            try { p1 = PlayerRegistry.P1; } catch { p1 = null; }
                            if (!ReferenceEquals(p1, null) && ReferenceEquals(pc, p1)) return pc;
                        }
                        catch { }
                        return pc;
                    }
                }
            }
            catch { }
            try
            {
                PlayerController p1b = null;
                try { p1b = PlayerRegistry.P1; } catch { p1b = null; }
                if (!ReferenceEquals(p1b, null)) return p1b;
            }
            catch { }
            try { return PlayerController.instance; } catch { return null; }
        }

        internal static PlayerController ResolveTripTarget()
        {
            try
            {
                if (s_teleportInFlight && !ReferenceEquals(s_tripTraveler, null))
                {
                    try
                    {
                        if (!ReferenceEquals(s_tripTraveler.gameObject, null)) return s_tripTraveler;
                    }
                    catch { }
                }
            }
            catch { }
            try { return ResolveTarget(); } catch { return null; }
        }

        internal static bool IsP2Actor(Actor a)
        {
            try
            {
                if (ReferenceEquals(a, null)) return false;
                PlayerController p2 = null;
                try { p2 = PlayerRegistry.P2; } catch { p2 = null; }
                if (!ReferenceEquals(p2, null) && ReferenceEquals(a, p2)) return true;
                try
                {
                    PlayerController pc = a as PlayerController;
                    if (!ReferenceEquals(pc, null) && P2InputGuard.IsP2Instance(pc)) return true;
                }
                catch { }
            }
            catch { }
            return false;
        }

        internal static bool IsInFlight()
        {
            try { return s_teleportInFlight; } catch { return false; }
        }

        internal static void Clear()
        {
            try { s_lastInteractor = null; } catch { }
            try { s_teleportInFlight = false; } catch { }
            try { s_tripTraveler = null; } catch { }
            try { s_firstTickPending = false; } catch { }
            try { s_step1Started = false; } catch { }
        }

        internal static string DescribeActor(Actor a)
        {
            try
            {
                if (ReferenceEquals(a, null)) return "null";
                PlayerController p2 = null;
                try { p2 = PlayerRegistry.P2; } catch { p2 = null; }
                if (!ReferenceEquals(p2, null) && ReferenceEquals(a, p2)) return "P2";
                PlayerController p1 = null;
                try { p1 = PlayerRegistry.P1; } catch { p1 = null; }
                if (!ReferenceEquals(p1, null) && ReferenceEquals(a, p1)) return "P1";
                try { return a.gameObject.name; } catch { return "actor"; }
            }
            catch { return "?"; }
        }

        // Single choke-point armer for ferry rides started anywhere
        // (Rex dialogue post-action, direct ferry object, quests).
        internal static void ArmForFerryride(string source)
        {
            try
            {
                float now0 = 0f;
                try { now0 = Time.realtimeSinceStartup; } catch { try { now0 = Time.time; } catch { now0 = 0f; } }
                try
                {
                    if (s_teleportInFlight)
                    {
                        if (now0 - s_teleportStartTime < 30f)
                        {
                            try { Debug.Log(string.Format("[YonderMultiplayerMod] ferry arm dropped ({0}), another ride in flight traveler={1}", source, DescribeActor(s_tripTraveler))); } catch { }
                            return;
                        }
                        try { s_teleportInFlight = false; } catch { }
                    }
                }
                catch { }
                try { s_firstTickPending = true; } catch { }
                try { s_teleportInFlight = true; } catch { }
                try { s_teleportStartTime = now0; } catch { }
                try { s_step1Started = false; } catch { }
                try { s_tripTraveler = ResolveTarget(); } catch { }
                try { Debug.Log(string.Format("[YonderMultiplayerMod] ferry arm ({0}) traveler={1}", source, DescribeActor(s_tripTraveler))); } catch { }
            }
            catch { }
        }

        internal static object GetSequenceStep(Event_032_FerryRide ev)
        {
            try
            {
                if (ReferenceEquals(ev, null)) return null;
                Type t = typeof(Event_032_FerryRide);
                while (!ReferenceEquals(t, null))
                {
                    try
                    {
                        FieldInfo f = t.GetField("sequenceStep", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly);
                        if (!ReferenceEquals(f, null))
                        {
                            try { return f.GetValue(ev); } catch { return null; }
                        }
                    }
                    catch { }
                    try { t = t.BaseType; } catch { t = null; }
                }
            }
            catch { }
            return null;
        }

        internal static bool InvokeIsFirstTick(object stepObj)
        {
            try
            {
                if (ReferenceEquals(stepObj, null)) return false;
                MethodInfo m = stepObj.GetType().GetMethod("IsFirstTick", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                if (ReferenceEquals(m, null)) return false;
                object r = null;
                try { r = m.Invoke(stepObj, null); } catch { r = null; }
                if (r is bool) return (bool)r;
            }
            catch { }
            return false;
        }

        internal static void InvokeHold(object stepObj, bool hold)
        {
            try
            {
                if (ReferenceEquals(stepObj, null)) return;
                MethodInfo m = stepObj.GetType().GetMethod("Hold", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                if (ReferenceEquals(m, null)) return;
                try { m.Invoke(stepObj, new object[] { hold }); } catch { }
            }
            catch { }
        }

        public static void EnsurePatched()
        {
            try
            {
                Harmony harmony = new Harmony("com.seuusuario.yondermultiplayer.p2ferryride");
                try { PatchCoordinator.EnsureAssemblyPatched(harmony); } catch { }
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(OBJ_RideFerry), "Interact")]
    internal static class Patch_OBJ_RideFerry_Interact
    {
        static void Prefix(OBJ_RideFerry __instance, Actor targetActor)
        {
            try
            {
                if (ReferenceEquals(targetActor, null)) return;
                try { if (targetActor.type != Actor.ActorType.PLAYER) return; } catch { }
                float now0 = 0f;
                try { now0 = Time.realtimeSinceStartup; } catch { try { now0 = Time.time; } catch { now0 = 0f; } }
                try
                {
                    if (P2FerryRidePatch.s_teleportInFlight)
                    {
                        if (now0 - P2FerryRidePatch.s_teleportStartTime < 30f)
                        {
                            try { Debug.Log("[YonderMultiplayerMod] ferry interact dropped, another ride in flight"); } catch { }
                            return;
                        }
                        try { P2FerryRidePatch.s_teleportInFlight = false; } catch { }
                    }
                }
                catch { }
                P2FerryRidePatch.Remember(targetActor);
                try { P2FerryRidePatch.s_firstTickPending = true; } catch { }
                try { P2FerryRidePatch.s_teleportInFlight = true; } catch { }
                try { P2FerryRidePatch.s_teleportStartTime = now0; } catch { }
                try { P2FerryRidePatch.s_step1Started = false; } catch { }
                try { P2FerryRidePatch.s_tripTraveler = P2FerryRidePatch.ResolveTarget(); } catch { }
            }
            catch { }
        }
    }

    // Rex path: talking to the ferryman NPC opens dialogue (shown on both
    // screens as a shared cinematic) and the ferry event fires later from the
    // dialogue post-action with no player reference. Remember the talker here
    // so the PlayEventSequence backstop below can freeze the right traveler.
    [HarmonyPatch(typeof(NPCController), "Interact")]
    internal static class Patch_NPCController_Interact_FerryRemember
    {
        static void Prefix(NPCController __instance, Actor targetActor)
        {
            try
            {
                if (ReferenceEquals(targetActor, null)) return;
                try { if (targetActor.type != Actor.ActorType.PLAYER) return; } catch { }
                P2FerryRidePatch.Remember(targetActor);
                try
                {
                    string npc = "?";
                    try { npc = __instance.gameObject.name; } catch { npc = "?"; }
                    Debug.Log(string.Format("[YonderMultiplayerMod] ferry NPC talk {0} -> {1}", npc, P2FerryRidePatch.DescribeActor(targetActor)));
                }
                catch { }
            }
            catch { }
        }
    }

    // Backstop: ferry rides can start from Rex's dialogue post-action
    // (BehaviourActionPlayEventSequence), the ferry object, or quests.
    // Freeze the remembered talker here; never blocks vanilla.
    [HarmonyPatch(typeof(GameController), "PlayEventSequence")]
    internal static class Patch_GameController_PlayEventSequence_FerryArm
    {
        static void Prefix(EventSequence.EventSequenceType type)
        {
            try
            {
                if (type != EventSequence.EventSequenceType.MAINPATH_032_FERRYRIDE1 && type != EventSequence.EventSequenceType.MAINPATH_032_FERRYRIDE2) return;
                P2FerryRidePatch.ArmForFerryride(type.ToString());
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(Event_032_FerryRide), "SequenceStep0")]
    internal static class Patch_Event_FerryRide_SequenceStep0
    {
        static bool Prefix(Event_032_FerryRide __instance)
        {
            try
            {
                PlayerController target = P2FerryRidePatch.ResolveTripTarget();
                bool isP2 = false;
                try { isP2 = P2FerryRidePatch.IsP2Actor(target); } catch { isP2 = false; }
                try { Debug.Log(string.Format("[YonderMultiplayerMod] ferry Step0 target={0} isP2={1}", P2FerryRidePatch.DescribeActor(target), isP2)); } catch { }
                if (!isP2) return true;

                try
                {
                    object stepObj = null;
                    try { stepObj = P2FerryRidePatch.GetSequenceStep(__instance); } catch { stepObj = null; }
                    bool isFirst = false;
                    try { isFirst = P2FerryRidePatch.InvokeIsFirstTick(stepObj); } catch { isFirst = false; }
                    try
                    {
                        if (!isFirst && P2FerryRidePatch.s_firstTickPending)
                        {
                            isFirst = true;
                            try { Debug.Log("[YonderMultiplayerMod][DIAG] Ferry Step0 P2 first-tick via pending flag"); } catch { }
                        }
                        if (isFirst) P2FerryRidePatch.s_firstTickPending = false;
                    }
                    catch { }

                    if (isFirst)
                    {
                        try { GameController.instance.Action_InGameNoMenu(); } catch { }
                        try
                        {
                            Waypoints wp = null;
                            try { wp = __instance.playerWaypoints; } catch { wp = null; }
                            target.FollowWaypoints(wp);
                        }
                        catch { }
                        try { __instance.gameObject.SetActive(false); } catch { }
                        try { target.RemoveAllMovement(); } catch { }
                        // Per-player: do NOT global-lock controls for a P2 ride.
                        // Vanilla LockGameControls(All) would freeze P1 as well.
                        try { target.HideInteractionPromptIcons(true); } catch { }
                        try
                        {
                            if (!ReferenceEquals(PostController.instance, null))
                            {
                                // Intercepted by P2TeleportFader -> traveler half only.
                                PostController.instance.SetScreenFader(new Vector4(0f, 0f, 0f, 1f), 2f, global::Sprite.DrawQueue.DPG0_PRE);
                            }
                        }
                        catch { }
                        try
                        {
                            Transform dest = null;
                            try { dest = __instance.playerDestination; } catch { dest = null; }
                            if (!ReferenceEquals(dest, null))
                            {
                                StreamingController.instance.SetTeleportPos(dest.position);
                            }
                        }
                        catch { }
                    }
                    bool hold = false;
                    try { hold = PostController.instance.IsFadeInterpolating(); } catch { hold = false; }
                    try { P2FerryRidePatch.InvokeHold(stepObj, hold); } catch { }
                    try { Debug.Log(string.Format("[YonderMultiplayerMod] ferry P2 SequenceStep0 done hold={0}", hold)); } catch { }
                    return false;
                }
                catch (Exception ex)
                {
                    try { Debug.Log(string.Format("[YonderMultiplayerMod] ferry P2 Step0 fallback {0}:{1}", ex.GetType().Name, ex.Message)); } catch { }
                    return true;
                }
            }
            catch { return true; }
        }
    }

    [HarmonyPatch(typeof(Event_032_FerryRide), "SequenceStep1")]
    internal static class Patch_Event_FerryRide_SequenceStep1
    {
        static bool Prefix(Event_032_FerryRide __instance)
        {
            try
            {
                PlayerController target = P2FerryRidePatch.ResolveTripTarget();
                bool isP2 = false;
                try { isP2 = P2FerryRidePatch.IsP2Actor(target); } catch { isP2 = false; }
                if (!isP2) return true;

                try
                {
                    try
                    {
                        float now1 = 0f;
                        try { now1 = Time.realtimeSinceStartup; } catch { try { now1 = Time.time; } catch { now1 = 0f; } }
                        bool started = false;
                        try { started = P2FerryRidePatch.s_step1Started; } catch { started = false; }
                        if (!started)
                        {
                            try { P2FerryRidePatch.s_step1Started = true; } catch { }
                            try { P2FerryRidePatch.s_step1StartTime = now1; } catch { }
                        }
                        else
                        {
                            float t0 = 0f;
                            try { t0 = P2FerryRidePatch.s_step1StartTime; } catch { t0 = now1; }
                            if (now1 - t0 > 20f)
                            {
                                try { Debug.LogError("[YonderMultiplayerMod] ferry P2: Step1 timeout, staying in place"); } catch { }
                                try
                                {
                                    object so = P2FerryRidePatch.GetSequenceStep(__instance);
                                    P2FerryRidePatch.InvokeHold(so, false);
                                }
                                catch { }
                                try { P2FerryRidePatch.Clear(); } catch { }
                                return false;
                            }
                        }
                    }
                    catch { }

                    Transform dest = null;
                    try { dest = __instance.playerDestination; } catch { dest = null; }
                    bool flag = true;
                    if (!ReferenceEquals(dest, null))
                    {
                        try
                        {
                            var node = StreamingController.instance.GetEnclosedMapNode(dest.position);
                            bool isNear = false;
                            try { isNear = node.IsActiveNear(); } catch { isNear = false; }
                            flag = !isNear || !StreamingController.instance.IsWorldReady();
                        }
                        catch { flag = true; }
                    }
                    if (!flag && !ReferenceEquals(dest, null))
                    {
                        try { target.FollowWaypoints(null); } catch { }
                        try { __instance.gameObject.SetActive(true); } catch { }
                        try { target.SetPlayerPos(dest.position); } catch { }
                        try { target.SetPlayerRot(dest.rotation); } catch { }
                        try { target.SetPlayerPosWithRaycast(dest.position); } catch { }
                        try
                        {
                            Vector3 sealPos = Vector3.zero;
                            try { sealPos = target.GetPos(); } catch { sealPos = dest.position; }
                            if (sealPos.sqrMagnitude < 0.01f) sealPos = dest.position;
                            if (sealPos.sqrMagnitude >= 0.01f)
                            {
                                FieldInfo fSafe = typeof(PlayerController).GetField("safeRespawnPos", BindingFlags.NonPublic | BindingFlags.Instance);
                                if (!ReferenceEquals(fSafe, null))
                                {
                                    Vector3[] arr = fSafe.GetValue(target) as Vector3[];
                                    if (!ReferenceEquals(arr, null))
                                    {
                                        for (int si = 0; si < arr.Length; si++) arr[si] = sealPos;
                                    }
                                }
                                FieldInfo fCand = typeof(PlayerController).GetField("safeRespawnPosCandidate", BindingFlags.NonPublic | BindingFlags.Instance);
                                if (!ReferenceEquals(fCand, null)) fCand.SetValue(target, sealPos);
                            }
                        }
                        catch { }
                    }
                    object stepObj1 = null;
                    try { stepObj1 = P2FerryRidePatch.GetSequenceStep(__instance); } catch { stepObj1 = null; }
                    try { P2FerryRidePatch.InvokeHold(stepObj1, flag); } catch { }
                    try { Debug.Log(string.Format("[YonderMultiplayerMod] ferry P2 SequenceStep1 done flag={0} pos={1}", flag, target.transform.position)); } catch { }
                    return false;
                }
                catch (Exception ex)
                {
                    try { Debug.Log(string.Format("[YonderMultiplayerMod] ferry P2 Step1 fallback {0}:{1}", ex.GetType().Name, ex.Message)); } catch { }
                    return true;
                }
            }
            catch { return true; }
        }
    }

    [HarmonyPatch(typeof(Event_032_FerryRide), "SequenceStep3")]
    internal static class Patch_Event_FerryRide_SequenceStep3
    {
        static void Postfix(Event_032_FerryRide __instance)
        {
            try
            {
                try
                {
                    PlayerController target = P2FerryRidePatch.ResolveTripTarget();
                    if (!ReferenceEquals(target, null))
                    {
                        try { target.HideInteractionPromptIcons(false); } catch { }
                    }
                }
                catch { }
                P2FerryRidePatch.Clear();
            }
            catch { }
        }
    }
}
