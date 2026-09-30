using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace YonderMultiplayerMod.Core
{
    /// <summary>
    /// Statue fast-travel: proximity opens for EITHER P1 or P2 (min distance), and teleport warps only the interactor.
    /// Patches OBJ_FastTravelStatue.UpdateState (either), Interact (remember), Event_GenericPlayerTeleport SequenceSteps (per-actor warp).
    /// Net35 Unity 5.6 CLR2 - no ?. no interpolation no LINQ.
    /// </summary>
    public static class P2FastTravelStatuePatch
    {
        private static Actor s_lastInteractor = null;
        private static float s_lastTime = -999f;
        private static Vector3 s_lastStatuePos = Vector3.zero;
        private static bool s_hasStatuePos = false;
        // Set when the hub destination could not be resolved (Find failed even after
        // pre-activation). Step0/Step1 then skip warping instead of dropping the
        // traveler at (0,0,0) - staying at the statue with a fade flash beats the void.
        internal static bool s_skipWarp = false;

        internal static bool HasRecentInteractor(float windowSec)
        {
            try
            {
                if (ReferenceEquals(s_lastInteractor, null)) return false;
                if (ReferenceEquals(s_lastInteractor.gameObject, null)) return false;
                float now = 0f;
                try { now = Time.realtimeSinceStartup; } catch { try { now = Time.time; } catch { now = 0f; } }
                return (now - s_lastTime) < windowSec;
            }
            catch { return false; }
        }

        internal static void RememberFromTrigger(Actor targetActor, Vector3 statuePos)
        {
            try
            {
                Remember(targetActor);
                try { s_lastStatuePos = statuePos; s_hasStatuePos = true; } catch { }
            }
            catch { }
        }

        internal static void Remember(Actor a)
        {
            try
            {
                if (ReferenceEquals(a, null)) return;
                if (ReferenceEquals(a.gameObject, null)) return;
                // Frozen mid-trip: the trip stamp (s_tripTraveler) owns attribution until
                // Step3 Clear(). Otherwise a player parked on any trigger keeps stealing
                // ResolveTarget every frame and the fade/occupancy jumps screens/players.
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
                try { Debug.Log(string.Format("[YonderMultiplayerMod] statue Interact {0}", who)); } catch { }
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
                        // validate still alive and is P1 or P2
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
                        // still a PlayerController, return it (covers edge where Registry desynced but we have valid actor)
                        return pc;
                    }
                }
            }
            catch { }
            // Fallback: nearest player to last statue pos (covers hub-interior statues
            // and trigger path where Remember raced). Prevents always defaulting to P1
            // when P2 actually entered the statue light.
            try
            {
                if (s_hasStatuePos)
                {
                    PlayerController p1f = null;
                    PlayerController p2f = null;
                    try { p1f = PlayerRegistry.P1; } catch { p1f = null; }
                    try { if (PlayerRegistry.IsP2Active) p2f = PlayerRegistry.P2; } catch { p2f = null; }
                    float p1d = float.MaxValue;
                    float p2d = float.MaxValue;
                    try { if (!ReferenceEquals(p1f, null) && !ReferenceEquals(p1f.gameObject, null)) p1d = (p1f.transform.position - s_lastStatuePos).sqrMagnitude; } catch { }
                    try { if (!ReferenceEquals(p2f, null) && !ReferenceEquals(p2f.gameObject, null)) p2d = (p2f.transform.position - s_lastStatuePos).sqrMagnitude; } catch { }
                    if (p2d < p1d && !ReferenceEquals(p2f, null)) return p2f;
                    if (!ReferenceEquals(p1f, null)) return p1f;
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

        internal static void Clear()
        {
            try { s_lastInteractor = null; } catch { }
            try { s_hasStatuePos = false; } catch { }
            try { s_skipWarp = false; } catch { }
            try { s_firstTickPending = false; } catch { }
            try { s_teleportInFlight = false; } catch { }
            try { s_step1Started = false; } catch { }
            try { s_tripTraveler = null; } catch { }
        }

        internal static bool IsP2Actor(Actor a)
        {
            try
            {
                if (ReferenceEquals(a, null)) return false;
                PlayerController p2 = null;
                try { p2 = PlayerRegistry.P2; } catch { p2 = null; }
                if (!ReferenceEquals(p2, null) && ReferenceEquals(a, p2)) return true;
                // also check via P2InputGuard hashset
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

        // Set by ExecuteAction Prefix (same call stack as the trigger, always runs
        // before SequenceStep0). Consumed once by the Step0 P2 path as an OR with
        // reflection IsFirstTick - insurance if reflection ever regresses.
        internal static bool s_firstTickPending = false;

        // A statue teleport is in flight from ExecuteAction until Step3 Clear().
        // Re-fires while in flight (P2 standing in the trigger, CollideWith_Stay spam)
        // are dropped: each restart would re-run first-tick SetTeleportPos and refresh
        // StreamingController.lastLoadFrameCount, making IsWorldReady() false forever.
        internal static bool s_teleportInFlight = false;
        internal static float s_teleportStartTime = -999f;
        internal static bool s_step1Started = false;
        internal static float s_step1StartTime = -999f;

        // Trip attribution, frozen at trigger time (ExecuteAction passthrough).
        // Like the death fade's direct instance: never re-resolved mid-trip, so a
        // player parked on any trigger cannot steal ResolveTarget mid-flight and
        // jump the fade/occupancy to the wrong screen/player.
        internal static PlayerController s_tripTraveler;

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

        /// <summary>
        /// DIAG-proven: "sequenceStep" is declared on base EventSequence, NOT on
        /// Event_GenericPlayerTeleport, so typeof(Derived).GetField() returns null.
        /// Walk the hierarchy instead. Returns null only if truly absent.
        /// </summary>
        internal static object GetSequenceStep(Event_GenericPlayerTeleport ev)
        {
            try
            {
                if (ReferenceEquals(ev, null)) return null;
                Type t = typeof(Event_GenericPlayerTeleport);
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

        /// <summary>
        /// Shared-hub occupancy: hub GameObject is single and starts inactive.
        /// Keep active while ANY player inside; deactivate only on last exit.
        /// </summary>
        internal static class HubOccupancy
        {
            private static bool s_p1InHub = false;
            private static bool s_p2InHub = false;

            internal static void MarkEntered(PlayerController target)
            {
                try
                {
                    bool isP2 = P2FastTravelStatuePatch.IsP2Actor(target as Actor);
                    if (isP2) s_p2InHub = true;
                    else s_p1InHub = true;
                }
                catch { }
            }

            internal static void MarkExited(PlayerController target)
            {
                try
                {
                    bool isP2 = P2FastTravelStatuePatch.IsP2Actor(target as Actor);
                    if (isP2) s_p2InHub = false;
                    else s_p1InHub = false;
                }
                catch { }
            }

            internal static bool AnyoneInside()
            {
                try { return s_p1InHub || s_p2InHub; } catch { return false; }
            }

            internal static void EnsureActive()
            {
                try
                {
                    if (!ReferenceEquals(FastTravelHubContainer.hubContainer, null) && !ReferenceEquals(FastTravelHubContainer.hubContainer.gameObject, null))
                    {
                        if (!FastTravelHubContainer.hubContainer.gameObject.activeInHierarchy)
                            FastTravelHubContainer.hubContainer.gameObject.SetActive(true);
                    }
                }
                catch { }
            }

            internal static void DeactivateIfEmpty()
            {
                try
                {
                    if (AnyoneInside()) return;
                    if (!ReferenceEquals(FastTravelHubContainer.hubContainer, null) && !ReferenceEquals(FastTravelHubContainer.hubContainer.gameObject, null))
                        FastTravelHubContainer.hubContainer.gameObject.SetActive(false);
                }
                catch { }
            }
        }

        internal static Vector3 GetCachedWorldPos(OBJ_FastTravelStatue st)
        {
            try
            {
                FieldInfo f = typeof(OBJ_FastTravelStatue).GetField("cachedWorldPos", BindingFlags.NonPublic | BindingFlags.Instance);
                if (!ReferenceEquals(f, null))
                {
                    object v = f.GetValue(st);
                    if (v is Vector3) return (Vector3)v;
                }
            }
            catch { }
            try { return st.transform.position; } catch { return Vector3.zero; }
        }
    }

    [HarmonyPatch(typeof(OBJ_FastTravelStatue), "UpdateState")]
    internal static class Patch_OBJ_FastTravelStatue_UpdateState
    {
        static bool Prefix(OBJ_FastTravelStatue __instance, ref int ___openState, ref float ___interp, ref bool ___bInParticleRange)
        {
            try
            {
                if (ReferenceEquals(__instance, null)) return true;

                // replicate vanilla openState==-1 init
                try
                {
                    if (___openState == -1)
                    {
                        ___interp = 0f;
                        try { __instance.SetInterp(___interp); } catch { }
                        try { __instance.lightBehaviour.SetFadeImmediate(0f); } catch { }
                    }
                }
                catch { }

                Vector3 cachedWorldPos = P2FastTravelStatuePatch.GetCachedWorldPos(__instance);

                // compute P1 sqr
                float p1Sqr = float.MaxValue;
                bool hasP1 = false;
                try
                {
                    PlayerController p1 = null;
                    try { p1 = PlayerRegistry.P1; } catch { p1 = null; }
                    if (ReferenceEquals(p1, null)) try { p1 = PlayerController.instance; } catch { p1 = null; }
                    if (!ReferenceEquals(p1, null) && !ReferenceEquals(p1.gameObject, null))
                    {
                        Vector3 p1pos = Vector3.zero;
                        bool got = false;
                        try { p1pos = p1.GetPos(); got = true; } catch { got = false; }
                        if (!got) try { p1pos = p1.transform.position; got = true; } catch { got = false; }
                        if (got)
                        {
                            p1Sqr = (p1pos - cachedWorldPos).sqrMagnitude;
                            hasP1 = true;
                        }
                    }
                }
                catch { }

                // compute P2 sqr if active
                float p2Sqr = float.MaxValue;
                bool hasP2 = false;
                try
                {
                    if (PlayerRegistry.IsP2Active)
                    {
                        PlayerController p2 = null;
                        try { p2 = PlayerRegistry.P2; } catch { p2 = null; }
                        if (!ReferenceEquals(p2, null) && !ReferenceEquals(p2.gameObject, null))
                        {
                            Vector3 p2pos = Vector3.zero;
                            bool got2 = false;
                            try { p2pos = p2.GetPos(); got2 = true; } catch { got2 = false; }
                            if (!got2) try { p2pos = p2.transform.position; got2 = true; } catch { got2 = false; }
                            if (got2)
                            {
                                p2Sqr = (p2pos - cachedWorldPos).sqrMagnitude;
                                hasP2 = true;
                            }
                        }
                    }
                }
                catch { }

                float effectiveSqr = p1Sqr;
                try
                {
                    if (hasP2 && hasP1) effectiveSqr = Mathf.Min(p1Sqr, p2Sqr);
                    else if (hasP2) effectiveSqr = p2Sqr;
                    else if (hasP1) effectiveSqr = p1Sqr;
                    else effectiveSqr = (PlayerController.instance.GetPos() - cachedWorldPos).sqrMagnitude; // fallback vanilla
                }
                catch { }

                // IsHubStatue
                bool isHub = false;
                try { isHub = (bool)__instance.GetType().GetMethod("IsHubStatue", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(__instance, null); } catch { try { isHub = __instance.questInterface.questGive.Count == 0; } catch { isHub = false; } }

                bool flagTrue = false;
                try { flagTrue = GlobalFlagsController.instance.IsFlagTrue(__instance.flagCondition); } catch { flagTrue = false; }

                if (isHub)
                {
                    ___openState = flagTrue ? 1 : 0;
                }
                else
                {
                    ___openState = (flagTrue && effectiveSqr < 3025f) ? 1 : 0;
                }

                // interp / light / SFX - copy vanilla lines 119-138
                try
                {
                    if ((___openState == 0 && ___interp > 0.0001f) || (___openState == 1 && ___interp < 0.9999f))
                    {
                        float num = ___interp;
                        float delta = 0f;
                        try { delta = TimeController.instance.GetGameTimeDelta(); } catch { delta = Time.deltaTime; }
                        float speed = 0.125f;
                        try
                        {
                            FieldInfo fSpeed = typeof(OBJ_FastTravelStatue).GetField("speed", BindingFlags.NonPublic | BindingFlags.Static);
                            if (!ReferenceEquals(fSpeed, null))
                            {
                                object v = fSpeed.GetValue(null);
                                if (v is float) speed = (float)v;
                            }
                        }
                        catch { }
                        ___interp += ((___openState != 0) ? 1f : -1f) * delta * speed;
                        if (___openState == 1 && num < 0.01f && ___interp >= 0.01f)
                        {
                            try { __instance.lightBehaviour.SetFadeInterp(1f, 6f); } catch { }
                            try
                            {
                                MethodInfo stopMouth = typeof(OBJ_FastTravelStatue).GetMethod("StopMouthOpeningSound", BindingFlags.NonPublic | BindingFlags.Instance);
                                if (!ReferenceEquals(stopMouth, null)) stopMouth.Invoke(__instance, null);
                            }
                            catch { }
                            try
                            {
                                MethodInfo playMouth = typeof(OBJ_FastTravelStatue).GetMethod("PlayMouthOpeningSound", BindingFlags.NonPublic | BindingFlags.Instance);
                                if (!ReferenceEquals(playMouth, null)) playMouth.Invoke(__instance, null);
                            }
                            catch { }
                            try
                            {
                                MethodInfo playAmb = typeof(OBJ_FastTravelStatue).GetMethod("PlayAmbientSFX", BindingFlags.NonPublic | BindingFlags.Instance);
                                if (!ReferenceEquals(playAmb, null)) playAmb.Invoke(__instance, null);
                            }
                            catch { }
                        }
                        else if (___openState == 0 && num > 0.99f && ___interp <= 0.99f)
                        {
                            try { __instance.lightBehaviour.SetFadeInterp(0f, 6f); } catch { }
                            try
                            {
                                MethodInfo stopMouth2 = typeof(OBJ_FastTravelStatue).GetMethod("StopMouthOpeningSound", BindingFlags.NonPublic | BindingFlags.Instance);
                                if (!ReferenceEquals(stopMouth2, null)) stopMouth2.Invoke(__instance, null);
                            }
                            catch { }
                            try
                            {
                                MethodInfo playMouth2 = typeof(OBJ_FastTravelStatue).GetMethod("PlayMouthOpeningSound", BindingFlags.NonPublic | BindingFlags.Instance);
                                if (!ReferenceEquals(playMouth2, null)) playMouth2.Invoke(__instance, null);
                            }
                            catch { }
                            try
                            {
                                MethodInfo stopAmb = typeof(OBJ_FastTravelStatue).GetMethod("StopAmbientSFX", BindingFlags.NonPublic | BindingFlags.Instance);
                                if (!ReferenceEquals(stopAmb, null)) stopAmb.Invoke(__instance, null);
                            }
                            catch { }
                        }
                        ___interp = Mathf.Clamp01(___interp);
                        try { __instance.SetInterp(___interp); } catch { }
                    }
                }
                catch { }

                bool prev = ___bInParticleRange;
                bool nowIn = isHub || effectiveSqr < 400f;
                ___bInParticleRange = nowIn;
                if (prev != ___bInParticleRange)
                {
                    if (___bInParticleRange)
                    {
                        try
                        {
                            MethodInfo en = typeof(OBJ_FastTravelStatue).GetMethod("EnablePFX", BindingFlags.NonPublic | BindingFlags.Instance);
                            if (!ReferenceEquals(en, null)) en.Invoke(__instance, null);
                        }
                        catch { }
                    }
                    else
                    {
                        try
                        {
                            MethodInfo dis = typeof(OBJ_FastTravelStatue).GetMethod("DisablePFX", BindingFlags.NonPublic | BindingFlags.Instance);
                            if (!ReferenceEquals(dis, null)) dis.Invoke(__instance, null);
                        }
                        catch { }
                    }
                }
                return false;
            }
            catch
            {
                return true;
            }
        }
    }

    [HarmonyPatch(typeof(OBJ_FastTravelStatue), "Interact")]
    internal static class Patch_OBJ_FastTravelStatue_Interact
    {
        static void Prefix(OBJ_FastTravelStatue __instance, Actor targetActor)
        {
            try
            {
                if (ReferenceEquals(targetActor, null)) return;
                // only care about Player actors
                try
                {
                    if (targetActor.type != Actor.ActorType.PLAYER) return;
                }
                catch { }
                Vector3 stPos = Vector3.zero;
                try { stPos = P2FastTravelStatuePatch.GetCachedWorldPos(__instance); } catch { try { stPos = __instance.transform.position; } catch { } }
                P2FastTravelStatuePatch.RememberFromTrigger(targetActor, stPos);
            }
            catch { }
        }
    }

    // Statue-light collision path: Actor_CollisionTrigger.TestActions ignores targetActor,
    // so P2 entering the light fires BehaviourActionTeleportPlayer for P1. Record who touched.
    [HarmonyPatch(typeof(Actor_CollisionTrigger), "CollideWith_Enter")]
    internal static class Patch_Actor_CollisionTrigger_Enter
    {
        static void Prefix(Actor_CollisionTrigger __instance, Actor targetActor)
        {
            try
            {
                if (ReferenceEquals(targetActor, null)) return;
                if (ReferenceEquals(targetActor.gameObject, null)) return;
                try { if (targetActor.type != Actor.ActorType.PLAYER) return; } catch { }
                Vector3 trigPos = Vector3.zero;
                try { trigPos = __instance.transform.position; } catch { }
                P2FastTravelStatuePatch.RememberFromTrigger(targetActor, trigPos);
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(Actor_CollisionTrigger), "CollideWith_Stay")]
    internal static class Patch_Actor_CollisionTrigger_Stay
    {
        static void Prefix(Actor_CollisionTrigger __instance, Actor targetActor)
        {
            try
            {
                if (ReferenceEquals(targetActor, null)) return;
                if (ReferenceEquals(targetActor.gameObject, null)) return;
                try { if (targetActor.type != Actor.ActorType.PLAYER) return; } catch { }
                // Stay fires every frame; only fill in when we have no recent interactor
                // so Enter (exact) is never overwritten by the other player standing nearby.
                try { if (P2FastTravelStatuePatch.HasRecentInteractor(5f)) return; } catch { return; }
                Vector3 trigPos = Vector3.zero;
                try { trigPos = __instance.transform.position; } catch { }
                P2FastTravelStatuePatch.RememberFromTrigger(targetActor, trigPos);
            }
            catch { }
        }
    }

    // Single choke point for ALL statue/light teleports (vanilla P1 + modded P2).
    // Pre-activates the hub for hub travel BEFORE Event_GenericPlayerTeleport runs:
    // Step0/Step1 resolve "HubEntryLocation" and "*_TO_HUB" markers via GameObject.Find,
    // which only sees ACTIVE objects. The hub starts inactive, so without this the Find
    // returns null -> hubInitialPos=(0,0,0) -> traveler lands in the void under the world.
    [HarmonyPatch(typeof(BehaviourActionTeleportPlayer), "ExecuteAction")]
    internal static class Patch_BehaviourActionTeleportPlayer_ExecuteAction
    {
        static bool Prefix(BehaviourActionTeleportPlayer __instance)
        {
            try
            {
                float now0 = 0f;
                try { now0 = Time.realtimeSinceStartup; } catch { try { now0 = Time.time; } catch { now0 = 0f; } }
                // Debounce: the shared event instance runs ONE teleport at a time. A re-fire
                // while one is in flight (trigger spam under a standing player) would restart
                // the sequence and refresh SetTeleportPos, starving IsWorldReady forever.
                try
                {
                    if (P2FastTravelStatuePatch.s_teleportInFlight)
                    {
                        if (now0 - P2FastTravelStatuePatch.s_teleportStartTime < 30f)
                        {
                            try { Debug.Log("[YonderMultiplayerMod] statue teleport dropped, another in flight"); } catch { }
                            return false;
                        }
                        try { P2FastTravelStatuePatch.s_teleportInFlight = false; } catch { }
                    }
                }
                catch { }
                // Arm first-tick insurance: Step0 consumes this once (OR with reflection).
                try { P2FastTravelStatuePatch.s_firstTickPending = true; } catch { }
                try { P2FastTravelStatuePatch.s_teleportInFlight = true; } catch { }
                try { P2FastTravelStatuePatch.s_teleportStartTime = now0; } catch { }
                try { P2FastTravelStatuePatch.s_step1Started = false; } catch { }
                // Freeze trip attribution now: the trigger just recorded the true
                // interactor (Collide/Interact ran in this same call stack).
                try { P2FastTravelStatuePatch.s_tripTraveler = P2FastTravelStatuePatch.ResolveTarget(); } catch { }
                try
                {
                    if (!ReferenceEquals(__instance, null) && !ReferenceEquals(__instance.teleportBody, null))
                    {
                        bool hubTravel = false;
                        try { hubTravel = __instance.teleportBody.IsTravelToHub(); } catch { hubTravel = false; }
                        bool fromHub = false;
                        try { fromHub = __instance.teleportBody.IsTravelFromHub(); } catch { fromHub = false; }
                        if (hubTravel || fromHub)
                        {
                            try { P2FastTravelStatuePatch.HubOccupancy.EnsureActive(); } catch { }
                            try { Debug.Log("[YonderMultiplayerMod] hub pre-activated for statue teleport"); } catch { }
                        }
                    }
                }
                catch { }
                // If we already have recent interactor (<5s) keep it
                try
                {
                    float now = 0f;
                    try { now = Time.realtimeSinceStartup; } catch { try { now = Time.time; } catch { now = 0f; } }
                    FieldInfo fLast = typeof(P2FastTravelStatuePatch).GetField("s_lastTime", BindingFlags.NonPublic | BindingFlags.Static);
                    float lastT = -999f;
                    if (!ReferenceEquals(fLast, null))
                    {
                        object v = fLast.GetValue(null);
                        if (v is float) lastT = (float)v;
                    }
                    if (now - lastT < 5f) return true;
                }
                catch { }
                // otherwise infer nearest player to any statue? fallback to nearest player to hub? just keep P1.
            }
            catch { }
            return true;
        }
    }

    // Vanilla InitEvent binds eob.goRef/uia.goRef to PlayerController.instance (P1).
    // When the traveler is P2, rebind to P2 so EnterHub/exit overrides attach to
    // the right player object (enviro, lantern, save-disable, weather, UI override).
    [HarmonyPatch(typeof(Event_GenericPlayerTeleport), "InitEvent")]
    internal static class Patch_Event_GenericPlayerTeleport_InitEvent
    {
        static void Postfix(Event_GenericPlayerTeleport __instance)
        {
            try
            {
                if (ReferenceEquals(__instance, null)) return;
                PlayerController target = P2FastTravelStatuePatch.ResolveTripTarget();
                bool isP2 = false;
                try { isP2 = P2FastTravelStatuePatch.IsP2Actor(target); } catch { isP2 = false; }
                if (!isP2) return;
                if (ReferenceEquals(target, null) || ReferenceEquals(target.gameObject, null)) return;
                try
                {
                    FieldInfo fEob = typeof(Event_GenericPlayerTeleport).GetField("eob", BindingFlags.NonPublic | BindingFlags.Instance);
                    if (!ReferenceEquals(fEob, null))
                    {
                        object eob = fEob.GetValue(__instance);
                        if (!ReferenceEquals(eob, null))
                        {
                            try
                            {
                                FieldInfo fGo = eob.GetType().GetField("goRef");
                                if (ReferenceEquals(fGo, null)) fGo = eob.GetType().GetField("goRef", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                                if (!ReferenceEquals(fGo, null)) fGo.SetValue(eob, target.gameObject);
                            }
                            catch { }
                        }
                    }
                }
                catch { }
                try
                {
                    FieldInfo fUia = typeof(Event_GenericPlayerTeleport).GetField("uia", BindingFlags.NonPublic | BindingFlags.Instance);
                    if (!ReferenceEquals(fUia, null))
                    {
                        object uia = fUia.GetValue(__instance);
                        if (!ReferenceEquals(uia, null))
                        {
                            try
                            {
                                FieldInfo fGo2 = uia.GetType().GetField("goRef");
                                if (ReferenceEquals(fGo2, null)) fGo2 = uia.GetType().GetField("goRef", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                                if (!ReferenceEquals(fGo2, null)) fGo2.SetValue(uia, target.gameObject);
                            }
                            catch { }
                        }
                    }
                }
                catch { }
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(Event_GenericPlayerTeleport), "SequenceStep0")]
    internal static class Patch_Event_GenericPlayerTeleport_SequenceStep0
    {
        static bool Prefix(Event_GenericPlayerTeleport __instance)
        {
            try
            {
                PlayerController target = P2FastTravelStatuePatch.ResolveTripTarget();
                bool isP2 = false;
                try { isP2 = P2FastTravelStatuePatch.IsP2Actor(target); } catch { isP2 = false; }
                if (!isP2) return true; // P1 -> vanilla

                // P2 path - replicate vanilla with target instead of PlayerController.instance
                try
                {
                    // Fixed: sequenceStep lives on base EventSequence (DIAG-proven), so the
                    // old typeof(Derived).GetField() returned null -> first-tick never ran.
                    object stepObj = null;
                    try { stepObj = P2FastTravelStatuePatch.GetSequenceStep(__instance); } catch { stepObj = null; }
                    bool isFirst = false;
                    try { isFirst = P2FastTravelStatuePatch.InvokeIsFirstTick(stepObj); } catch { isFirst = false; }
                    // Insurance: ExecuteAction Prefix arms this before Step0 runs.
                    try
                    {
                        if (!isFirst && P2FastTravelStatuePatch.s_firstTickPending)
                        {
                            isFirst = true;
                            try { Debug.Log("[YonderMultiplayerMod][DIAG] Step0 P2 first-tick via pending flag"); } catch { }
                        }
                        if (isFirst) P2FastTravelStatuePatch.s_firstTickPending = false;
                    }
                    catch { }

                    if (isFirst)
                    {
                        try { GameController.instance.Action_InGameNoMenu(); } catch { }
                        try { target.RemoveAllMovement(); } catch { }
                        // Per-player: do NOT global-lock controls for a P2 teleport.
                        // Vanilla LockGameControls(All) would freeze P1 as well.
                        // Traveler is already held by RemoveAllMovement + fade Hold.
                        try { target.HideInteractionPromptIcons(true); } catch { }

                        FieldInfo fBody = typeof(Event_GenericPlayerTeleport).GetField("genericTeleportBody", BindingFlags.NonPublic | BindingFlags.Instance);
                        object bodyObj = null;
                        if (!ReferenceEquals(fBody, null)) bodyObj = fBody.GetValue(__instance);
                        Event_GenericPlayerTeleport.GenericTeleportBody body = bodyObj as Event_GenericPlayerTeleport.GenericTeleportBody;

                        if (!ReferenceEquals(body, null))
                        {
                            // Direct call (not reflection): PostController.instance is a
                            // public static FIELD, so the old GetProperty("instance")
                            // lookup returned null and this fade-in never ran for P2.
                            // Routed by our Prefix to the traveler viewport.
                            try { PostController.instance.SetScreenFader(body.fadeCol, body.fadeSpeedIn, global::Sprite.DrawQueue.DPG0_PRE); } catch { }

                            bool isToHub = false;
                            try { isToHub = body.IsTravelToHub(); } catch { isToHub = false; }
                            bool isFromHub = false;
                            try { isFromHub = body.IsTravelFromHub(); } catch { isFromHub = false; }
                            bool isDreamIn = false;
                            try { isDreamIn = body.IsDreamSequenceIn(); } catch { isDreamIn = false; }

                            if (isDreamIn)
                            {
                                try { FastTravelHubContainer.SetDreamActive(true); } catch { }
                            }
                            if (!isToHub)
                            {
                                try
                                {
                                    Vector3 dest = body.GetDestinationPos();
                                    StreamingController.instance.SetTeleportPos(dest);
                                }
                                catch { }
                            }
                            else
                            {
                                try
                                {
                                    GameObject hubGO = GameObject.Find("HubEntryLocation");
                                    Vector3 hubPos = Vector3.zero;
                                    if (!ReferenceEquals(hubGO, null)) hubPos = hubGO.transform.position;
                                    if (hubPos.sqrMagnitude < 0.01f)
                                    {
                                        // Pre-activation should have made it Findable; fallback to the
                                        // container root so we never teleport to (0,0,0).
                                        try
                                        {
                                            if (!ReferenceEquals(FastTravelHubContainer.hubContainer, null) && !ReferenceEquals(FastTravelHubContainer.hubContainer.transform, null))
                                                hubPos = FastTravelHubContainer.hubContainer.transform.position;
                                        }
                                        catch { }
                                    }
                                    if (hubPos.sqrMagnitude < 0.01f)
                                    {
                                        try { Debug.LogError("[YonderMultiplayerMod] statue teleport: hub destination unresolvable, warp skipped (traveler stays)"); } catch { }
                                        try { P2FastTravelStatuePatch.s_skipWarp = true; } catch { }
                                    }
                                    else
                                    {
                                        try { P2FastTravelStatuePatch.s_skipWarp = false; } catch { }
                                    }
                                    FieldInfo fHubPos = typeof(Event_GenericPlayerTeleport).GetField("hubInitialPos", BindingFlags.NonPublic | BindingFlags.Instance);
                                    if (!ReferenceEquals(fHubPos, null)) fHubPos.SetValue(__instance, hubPos);
                                    StreamingController.instance.SetTeleportPos(hubPos);
                                    try { SceneController.instance.mapFoW.SetLock(true); } catch { }
                                }
                                catch { }
                            }
                            if (isToHub || isFromHub)
                            {
                                try { SoundController.instance.PlayGlobalSoundEffect(SoundController.Sounds.Sage_Teleport); } catch { }
                            }
                            else
                            {
                                try
                                {
                                    if (body.optionalSoundOnTeleport != SoundController.Sounds.NONE)
                                        SoundController.instance.PlayGlobalSoundEffect(body.optionalSoundOnTeleport);
                                }
                                catch { }
                            }
                        }
                    }

                    // hold logic - vanilla second part
                    FieldInfo fBody2 = typeof(Event_GenericPlayerTeleport).GetField("genericTeleportBody", BindingFlags.NonPublic | BindingFlags.Instance);
                    object body2Obj = null;
                    if (!ReferenceEquals(fBody2, null)) body2Obj = fBody2.GetValue(__instance);
                    Event_GenericPlayerTeleport.GenericTeleportBody b2 = body2Obj as Event_GenericPlayerTeleport.GenericTeleportBody;
                    bool hold = false;
                    if (!ReferenceEquals(b2, null) && b2.IsTravelToHub())
                    {
                        bool fadeInterp = false;
                        try { fadeInterp = PostController.instance.IsFadeInterpolating(); } catch { fadeInterp = false; }
                        bool flag2 = fadeInterp;
                        if (!fadeInterp)
                        {
                            try
                            {
                                FieldInfo fHubPos2 = typeof(Event_GenericPlayerTeleport).GetField("hubInitialPos", BindingFlags.NonPublic | BindingFlags.Instance);
                                Vector3 hubPos2 = Vector3.zero;
                                if (!ReferenceEquals(fHubPos2, null)) hubPos2 = (Vector3)fHubPos2.GetValue(__instance);
                                try { Debug.Log("hubInitialPos = " + hubPos2.ToString()); } catch { }
                                bool skipHoldWarp = false;
                                try { skipHoldWarp = P2FastTravelStatuePatch.s_skipWarp || hubPos2.sqrMagnitude < 0.01f; } catch { skipHoldWarp = false; }
                                if (skipHoldWarp)
                                {
                                    // Unresolvable hub destination: do NOT warp to (0,0,0).
                                    // Release the hold so the event finishes; traveler stays put.
                                    try { Debug.LogError("[YonderMultiplayerMod] statue teleport P2: bad hubInitialPos, staying at statue"); } catch { }
                                    hold = false;
                                }
                                else
                                {
                                target.SetPlayerPos(hubPos2);
                                bool cond = false;
                                try
                                {
                                    var node = StreamingController.instance.GetEnclosedMapNode(hubPos2);
                                    if (!ReferenceEquals(node, null))
                                    {
                                        bool isNear = false;
                                        try { isNear = node.IsActiveNear(); } catch { isNear = false; }
                                        cond = !isNear || !StreamingController.instance.IsWorldReady();
                                    }
                                    else cond = true;
                                }
                                catch { cond = true; }
                                if (!cond)
                                {
                                    try
                                    {
                                        if (!ReferenceEquals(FastTravelHubContainer.hubContainer, null))
                                        {
                                            P2FastTravelStatuePatch.HubOccupancy.MarkEntered(target);
                                            P2FastTravelStatuePatch.HubOccupancy.EnsureActive();
                                        }
                                        else flag2 = true;
                                    }
                                    catch { flag2 = true; }
                                }
                                else flag2 = cond;
                                } // end else (valid hubInitialPos)
                            }
                            catch { flag2 = true; }
                        }
                        hold = flag2;
                    }
                    else
                    {
                        try { hold = PostController.instance.IsFadeInterpolating(); } catch { hold = false; }
                    }
                    // sequenceStep.Hold (helper walks hierarchy + tolerates protected)
                    try { P2FastTravelStatuePatch.InvokeHold(stepObj, hold); } catch { }

                    try { Debug.Log(string.Format("[YonderMultiplayerMod] statue teleport P2 SequenceStep0 done hold={0}", hold)); } catch { }
                    return false;
                }
                catch (Exception ex)
                {
                    try { Debug.Log(string.Format("[YonderMultiplayerMod] statue P2 Step0 fallback {0}:{1}", ex.GetType().Name, ex.Message)); } catch { }
                    return true;
                }
            }
            catch { return true; }
        }
    }

    [HarmonyPatch(typeof(Event_GenericPlayerTeleport), "SequenceStep1")]
    internal static class Patch_Event_GenericPlayerTeleport_SequenceStep1
    {
        static bool Prefix(Event_GenericPlayerTeleport __instance)
        {
            try
            {
                PlayerController target = P2FastTravelStatuePatch.ResolveTripTarget();
                bool isP2 = false;
                try { isP2 = P2FastTravelStatuePatch.IsP2Actor(target); } catch { isP2 = false; }
                if (!isP2) return true;

                try
                {
                    FieldInfo fBody = typeof(Event_GenericPlayerTeleport).GetField("genericTeleportBody", BindingFlags.NonPublic | BindingFlags.Instance);
                    object bodyObj = null;
                    if (!ReferenceEquals(fBody, null)) bodyObj = fBody.GetValue(__instance);
                    Event_GenericPlayerTeleport.GenericTeleportBody body = bodyObj as Event_GenericPlayerTeleport.GenericTeleportBody;
                    if (ReferenceEquals(body, null)) return true;

                    // Timeout escape: if Step1 stays held too long (dest never ready),
                    // finish the event with the traveler in place instead of locking
                    // the fade forever. Normal trips complete in seconds.
                    try
                    {
                        float now1 = 0f;
                        try { now1 = Time.realtimeSinceStartup; } catch { try { now1 = Time.time; } catch { now1 = 0f; } }
                        bool started = false;
                        try { started = P2FastTravelStatuePatch.s_step1Started; } catch { started = false; }
                        if (!started)
                        {
                            try { P2FastTravelStatuePatch.s_step1Started = true; } catch { }
                            try { P2FastTravelStatuePatch.s_step1StartTime = now1; } catch { }
                        }
                        else
                        {
                            float t0 = 0f;
                            try { t0 = P2FastTravelStatuePatch.s_step1StartTime; } catch { t0 = now1; }
                            if (now1 - t0 > 20f)
                            {
                                try { Debug.LogError("[YonderMultiplayerMod] statue teleport P2: Step1 timeout, staying in place"); } catch { }
                                try
                                {
                                    object so = P2FastTravelStatuePatch.GetSequenceStep(__instance);
                                    P2FastTravelStatuePatch.InvokeHold(so, false);
                                }
                                catch { }
                                try { P2FastTravelStatuePatch.Clear(); } catch { }
                                return false;
                            }
                        }
                    }
                    catch { }

                    bool isToHub = false;
                    try { isToHub = body.IsTravelToHub(); } catch { isToHub = false; }
                    bool flag = false;
                    if (!isToHub)
                    {
                        try
                        {
                            Vector3 dest = body.GetDestinationPos();
                            var node = StreamingController.instance.GetEnclosedMapNode(dest);
                            bool isNear = false;
                            try { isNear = node.IsActiveNear(); } catch { isNear = false; }
                            flag = !isNear || !StreamingController.instance.IsWorldReady();
                        }
                        catch { flag = false; }
                    }
                    if (!flag)
                    {
                        Vector3 destPos = Vector3.zero;
                        Quaternion destRot = Quaternion.identity;
                        try { destPos = body.GetDestinationPos(); } catch { destPos = Vector3.zero; }
                        try { destRot = body.GetDestinationRot(); } catch { destRot = Quaternion.identity; }
                        bool skipStep1Warp = false;
                        try { skipStep1Warp = P2FastTravelStatuePatch.s_skipWarp; } catch { skipStep1Warp = false; }
                        if (!skipStep1Warp && destPos.sqrMagnitude < 0.01f)
                        {
                            // Unresolvable marker: to-hub falls back to the Step0 hub pos,
                            // anything else skips the warp (never apply (0,0,0)).
                            if (isToHub)
                            {
                                try
                                {
                                    FieldInfo fHub = typeof(Event_GenericPlayerTeleport).GetField("hubInitialPos", BindingFlags.NonPublic | BindingFlags.Instance);
                                    if (!ReferenceEquals(fHub, null))
                                    {
                                        Vector3 hp = (Vector3)fHub.GetValue(__instance);
                                        if (hp.sqrMagnitude >= 0.01f) destPos = hp;
                                        else skipStep1Warp = true;
                                    }
                                    else skipStep1Warp = true;
                                }
                                catch { skipStep1Warp = true; }
                            }
                            else skipStep1Warp = true;
                            try { if (skipStep1Warp) Debug.LogError("[YonderMultiplayerMod] statue teleport P2: bad Step1 dest, warp skipped"); } catch { }
                        }
                        if (!skipStep1Warp)
                        {
                        try { target.SetPlayerPos(destPos); } catch { }
                        try { target.SetPlayerRot(destRot); } catch { }
                        try { target.SetPlayerPosWithRaycast(destPos); } catch { }
                        } // end if (!skipStep1Warp)
                        // Seal the traveler's safe-respawn slots with the arrival point.
                        // P2 is a clone carrying P1's stale/zero slots; any fall+respawn
                        // must return here, never to (0,0,0) or an old P1 position.
                        // Skipped when the warp itself was skipped (traveler never moved).
                        if (!skipStep1Warp)
                        {
                            try
                            {
                                Vector3 sealPos = Vector3.zero;
                                try { sealPos = target.GetPos(); } catch { sealPos = destPos; }
                                if (sealPos.sqrMagnitude < 0.01f) sealPos = destPos;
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
                        // P1 camera only: P2 has its own SplitScreen camera. Moving the
                        // vanilla orbit camera on a P2 teleport would yank P1's view.
                        try { if (!isP2) CameraController.instance.GameCamera_SetOrbitRotation(destRot); } catch { }
                        // P2 only: vanilla snap like P1 but on P2 SplitScreen orbit (statue scope)
                        try { if (isP2 && !skipStep1Warp) SplitScreen.NotifyP2Warp(destRot); } catch { }

                        FieldInfo fEob = typeof(Event_GenericPlayerTeleport).GetField("eob", BindingFlags.NonPublic | BindingFlags.Instance);
                        FieldInfo fUia = typeof(Event_GenericPlayerTeleport).GetField("uia", BindingFlags.NonPublic | BindingFlags.Instance);
                        object eob = null;
                        object uia = null;
                        try { if (!ReferenceEquals(fEob, null)) eob = fEob.GetValue(__instance); } catch { eob = null; }
                        try { if (!ReferenceEquals(fUia, null)) uia = fUia.GetValue(__instance); } catch { uia = null; }

                        if (isToHub && !ReferenceEquals(FastTravelHubContainer.hubContainer, null))
                        {
                            try
                            {
                                // FastTravelHubContainer.EnterHub expects EnviroOverrideBody + UIAndActionBody; we invoke via reflection to avoid compile deps on nested types
                                Type hubT = typeof(FastTravelHubContainer);
                                MethodInfo mEnter = hubT.GetMethod("EnterHub", BindingFlags.Public | BindingFlags.Instance);
                                if (!ReferenceEquals(mEnter, null) && !ReferenceEquals(eob, null) && !ReferenceEquals(uia, null))
                                {
                                    // need to convert eob/uia to correct types - they are already correct instances
                                    // if types mismatch due to boxing, try via MethodInfo with object
                                    try { mEnter.Invoke(FastTravelHubContainer.hubContainer, new object[] { eob, uia }); } catch { }
                                    try { P2FastTravelStatuePatch.HubOccupancy.MarkEntered(target); } catch { }
                                    try { P2FastTravelStatuePatch.HubOccupancy.EnsureActive(); } catch { }
                                }
                            }
                            catch { }
                        }
                        bool isFromHub = false;
                        try { isFromHub = body.IsTravelFromHub(); } catch { isFromHub = false; }
                        if (isFromHub && !ReferenceEquals(FastTravelHubContainer.hubContainer, null))
                        {
                            try { FastTravelHubContainer.hubContainer.ExitHub(); } catch { }
                            // Deactivation itself happens in SequenceStep3; record exit now
                            // so the hub stays alive if the other player is still inside.
                            try { P2FastTravelStatuePatch.HubOccupancy.MarkExited(target); } catch { }
                        }
                        bool isDreamOut = false;
                        try { isDreamOut = body.IsDreamSequenceOut(); } catch { isDreamOut = false; }
                        if (isDreamOut)
                        {
                            try { FastTravelHubContainer.SetDreamActive(false); } catch { }
                        }
                    }

                    object stepObj1 = null;
                    try { stepObj1 = P2FastTravelStatuePatch.GetSequenceStep(__instance); } catch { stepObj1 = null; }
                    try { P2FastTravelStatuePatch.InvokeHold(stepObj1, flag); } catch { }

                    try { Debug.Log(string.Format("[YonderMultiplayerMod] statue teleport P2 SequenceStep1 done flag={0} pos={1}", flag, target.transform.position)); } catch { }
                    return false;
                }
                catch (Exception ex)
                {
                    try { Debug.Log(string.Format("[YonderMultiplayerMod] statue P2 Step1 fallback {0}:{1}", ex.GetType().Name, ex.Message)); } catch { }
                    return true;
                }
            }
            catch { return true; }
        }
    }

    // Tracks hub occupancy for the vanilla P1 path (our Step0/Step1 Prefixes return
    // true for P1, so vanilla runs; we just record enter/exit + guard deactivation).
    [HarmonyPatch(typeof(Event_GenericPlayerTeleport), "SequenceStep0")]
    internal static class Patch_Event_GenericPlayerTeleport_SequenceStep0Track
    {
        static void Postfix(Event_GenericPlayerTeleport __instance)
        {
            try
            {
                if (ReferenceEquals(__instance, null)) return;
                FieldInfo fBody = typeof(Event_GenericPlayerTeleport).GetField("genericTeleportBody", BindingFlags.NonPublic | BindingFlags.Instance);
                if (ReferenceEquals(fBody, null)) return;
                Event_GenericPlayerTeleport.GenericTeleportBody body = fBody.GetValue(__instance) as Event_GenericPlayerTeleport.GenericTeleportBody;
                if (ReferenceEquals(body, null)) return;
                bool toHub = false;
                try { toHub = body.IsTravelToHub(); } catch { toHub = false; }
                if (!toHub) return;
                try
                {
                    PlayerController target = P2FastTravelStatuePatch.ResolveTripTarget();
                    if (ReferenceEquals(target, null)) return;
                    P2FastTravelStatuePatch.HubOccupancy.MarkEntered(target);
                    P2FastTravelStatuePatch.HubOccupancy.EnsureActive();
                }
                catch { }
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(Event_GenericPlayerTeleport), "SequenceStep1")]
    internal static class Patch_Event_GenericPlayerTeleport_SequenceStep1Track
    {
        static void Postfix(Event_GenericPlayerTeleport __instance)
        {
            try
            {
                if (ReferenceEquals(__instance, null)) return;
                FieldInfo fBody = typeof(Event_GenericPlayerTeleport).GetField("genericTeleportBody", BindingFlags.NonPublic | BindingFlags.Instance);
                if (ReferenceEquals(fBody, null)) return;
                Event_GenericPlayerTeleport.GenericTeleportBody body = fBody.GetValue(__instance) as Event_GenericPlayerTeleport.GenericTeleportBody;
                if (ReferenceEquals(body, null)) return;
                bool toHub = false;
                bool fromHub = false;
                try { toHub = body.IsTravelToHub(); } catch { toHub = false; }
                try { fromHub = body.IsTravelFromHub(); } catch { fromHub = false; }
                if (!toHub && !fromHub) return;
                try
                {
                    PlayerController target = P2FastTravelStatuePatch.ResolveTripTarget();
                    if (ReferenceEquals(target, null)) return;
                    if (toHub)
                    {
                        P2FastTravelStatuePatch.HubOccupancy.MarkEntered(target);
                        P2FastTravelStatuePatch.HubOccupancy.EnsureActive();
                    }
                    else
                    {
                        P2FastTravelStatuePatch.HubOccupancy.MarkExited(target);
                    }
                }
                catch { }
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(Event_GenericPlayerTeleport), "SequenceStep3")]
    internal static class Patch_Event_GenericPlayerTeleport_SequenceStep3
    {
        static void Postfix(Event_GenericPlayerTeleport __instance)
        {
            try
            {
                // Hub deactivation guard: vanilla disables the shared hubContainer when
                // the traveler leaves. Re-activate if the other player is still inside;
                // otherwise let the last exit turn it off.
                try
                {
                    if (!ReferenceEquals(__instance, null))
                    {
                        FieldInfo fBody = typeof(Event_GenericPlayerTeleport).GetField("genericTeleportBody", BindingFlags.NonPublic | BindingFlags.Instance);
                        if (!ReferenceEquals(fBody, null))
                        {
                            Event_GenericPlayerTeleport.GenericTeleportBody body = fBody.GetValue(__instance) as Event_GenericPlayerTeleport.GenericTeleportBody;
                            bool fromHub = false;
                            try { fromHub = !ReferenceEquals(body, null) && body.IsTravelFromHub(); } catch { fromHub = false; }
                            if (fromHub)
                            {
                                try
                                {
                                    PlayerController target = P2FastTravelStatuePatch.ResolveTripTarget();
                                    if (!ReferenceEquals(target, null)) P2FastTravelStatuePatch.HubOccupancy.MarkExited(target);
                                }
                                catch { }
                                try
                                {
                                    if (P2FastTravelStatuePatch.HubOccupancy.AnyoneInside())
                                        P2FastTravelStatuePatch.HubOccupancy.EnsureActive();
                                    else
                                        P2FastTravelStatuePatch.HubOccupancy.DeactivateIfEmpty();
                                }
                                catch { }
                            }
                        }
                    }
                }
                catch { }
                // clear remembered interactor after teleport completes
                // SequenceStep3 is last step before unlock; safe to clear
                // Vanilla unhides P1's prompt icons; unhide the actual traveler's too
                // (Step0 hid them on target, vanilla Step3 only restores P1).
                // P2 only statue warp final snap (covers non-P2 Step1 path + hub->world exit)
                try
                {
                    PlayerController target = P2FastTravelStatuePatch.ResolveTripTarget();
                    bool isP2 = false;
                    try { isP2 = P2FastTravelStatuePatch.IsP2Actor(target); } catch { isP2 = false; }
                    if (isP2)
                    {
                        Quaternion r = Quaternion.identity;
                        try
                        {
                            FieldInfo fb = typeof(Event_GenericPlayerTeleport).GetField("genericTeleportBody", BindingFlags.NonPublic | BindingFlags.Instance);
                            if (!ReferenceEquals(fb, null))
                            {
                                object b = fb.GetValue(__instance);
                                if (!ReferenceEquals(b, null))
                                {
                                    MethodInfo mR = b.GetType().GetMethod("GetDestinationRot", BindingFlags.Public | BindingFlags.Instance);
                                    if (!ReferenceEquals(mR, null)) { object rv = mR.Invoke(b, null); if (rv is Quaternion) r = (Quaternion)rv; }
                                }
                            }
                        }
                        catch { }
                        try { SplitScreen.NotifyP2Warp(r); } catch { }
                    }
                }
                catch { }
                try
                {
                    PlayerController target = P2FastTravelStatuePatch.ResolveTripTarget();
                    if (!ReferenceEquals(target, null))
                    {
                        try { target.HideInteractionPromptIcons(false); } catch { }
                    }
                }
                catch { }
                P2FastTravelStatuePatch.Clear();
            }
            catch { }
        }
    }

    // Vanilla FastTravelHubContainer.ExitHub() dereferences enviroOverride.goRef and
    // UIAndActionBody.goRef, which are only set by EnterHub and nulled by ExitHub itself.
    // Any second ExitHub without an EnterHub in between (unbalanced Enter/Exit across
    // P1/P2 trips, or Step1 re-running while flag stays true) throws NRE BEFORE Hold(),
    // softlocking the sequence in Step1 forever: fade stuck + per-frame error spam.
    // This Prefix replicates ExitHub null-safely and skips the original for BOTH paths.
    [HarmonyPatch(typeof(FastTravelHubContainer), "ExitHub")]
    internal static class Patch_FastTravelHubContainer_ExitHub
    {
        static bool Prefix(FastTravelHubContainer __instance)
        {
            try
            {
                if (ReferenceEquals(__instance, null)) return false;
                object eob = null;
                object uia = null;
                try
                {
                    FieldInfo fEob = typeof(FastTravelHubContainer).GetField("enviroOverride", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    if (!ReferenceEquals(fEob, null)) eob = fEob.GetValue(__instance);
                }
                catch { eob = null; }
                try
                {
                    FieldInfo fUia = typeof(FastTravelHubContainer).GetField("UIAndActionBody", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    if (!ReferenceEquals(fUia, null)) uia = fUia.GetValue(__instance);
                }
                catch { uia = null; }
                bool unbalanced = ReferenceEquals(eob, null) || ReferenceEquals(uia, null);
                try
                {
                    if (unbalanced) Debug.Log("[YonderMultiplayerMod] ExitHub unbalanced (no matching EnterHub), safe cleanup applied");
                }
                catch { }

                try { FastTravelHubContainer.SetPhysicallyInHub(false); } catch { }
                try { MusicMan.instance.RemoveMusicState(MusicMan.MusicState.WhiteVoid); } catch { }
                try { WeatherController.instance.ResetAllWeather(true); } catch { }
                try { DetailMeshController.instance.EnableDetailCritters(true); } catch { }
                try { WeatherController.instance.EnableAmbientEmission(true); } catch { }
                try { SceneController.instance.mapFoW.SetLock(false); } catch { }
                try
                {
                    if (!ReferenceEquals(eob, null))
                    {
                        GameObject goRef = null;
                        try
                        {
                            FieldInfo fGo = eob.GetType().GetField("goRef", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                            if (!ReferenceEquals(fGo, null)) goRef = fGo.GetValue(eob) as GameObject;
                        }
                        catch { goRef = null; }
                        if (!ReferenceEquals(goRef, null))
                        {
                            try { WorldFXController.instance.RemoveEnviroOverride(goRef); } catch { }
                        }
                    }
                }
                catch { }
                try
                {
                    PlayerController p1 = null;
                    try { p1 = PlayerRegistry.P1; } catch { p1 = null; }
                    if (ReferenceEquals(p1, null)) try { p1 = PlayerController.instance; } catch { p1 = null; }
                    if (!ReferenceEquals(p1, null) && !ReferenceEquals(p1.gameObject, null))
                    {
                        try { p1.SetLanternRequest(p1.gameObject, LanternRequestType.REMOVE_REQUEST); } catch { }
                        try { GameController.instance.RemoveSaveDisable(p1.gameObject); } catch { }
                        try { WeatherController.instance.SetWeatherRequest(p1.gameObject, WeatherRequestType.REMOVE_REQUEST, WeatherEventType.NORMAL_AMBIENT); } catch { }
                    }
                }
                catch { }
                try
                {
                    if (!ReferenceEquals(uia, null))
                    {
                        GameObject goRef2 = null;
                        try
                        {
                            FieldInfo fGo2 = uia.GetType().GetField("goRef", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                            if (!ReferenceEquals(fGo2, null)) goRef2 = fGo2.GetValue(uia) as GameObject;
                        }
                        catch { goRef2 = null; }
                        if (!ReferenceEquals(goRef2, null))
                        {
                            try { GameController.instance.RemoveUIAndActionsOverride(goRef2); } catch { }
                        }
                    }
                }
                catch { }
                try
                {
                    FieldInfo fEob2 = typeof(FastTravelHubContainer).GetField("enviroOverride", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    if (!ReferenceEquals(fEob2, null)) fEob2.SetValue(__instance, null);
                }
                catch { }
                try
                {
                    FieldInfo fUia2 = typeof(FastTravelHubContainer).GetField("UIAndActionBody", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    if (!ReferenceEquals(fUia2, null)) fUia2.SetValue(__instance, null);
                }
                catch { }
                return false;
            }
            catch
            {
                return false;
            }
        }
    }
}
