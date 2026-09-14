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

        internal static void Remember(Actor a)
        {
            try
            {
                if (ReferenceEquals(a, null)) return;
                if (ReferenceEquals(a.gameObject, null)) return;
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
                P2FastTravelStatuePatch.Remember(targetActor);
            }
            catch { }
        }
    }

    // Also capture hub container's potential teleport trigger? FastTravelHubContainer uses PlayerController.instance but hub itself is entered via Event_GenericPlayerTeleport.
    // We already capture statue Interact; for robustness also capture any BehaviourActionTeleportPlayer caller via patching ExecuteAction to remember if P2 is nearer.
    [HarmonyPatch(typeof(BehaviourActionTeleportPlayer), "ExecuteAction")]
    internal static class Patch_BehaviourActionTeleportPlayer_ExecuteAction
    {
        static void Prefix(BehaviourActionTeleportPlayer __instance)
        {
            try
            {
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
                    if (now - lastT < 5f) return;
                }
                catch { }
                // otherwise infer nearest player to any statue? fallback to nearest player to hub? just keep P1.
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
                PlayerController target = P2FastTravelStatuePatch.ResolveTarget();
                bool isP2 = false;
                try { isP2 = P2FastTravelStatuePatch.IsP2Actor(target); } catch { isP2 = false; }
                if (!isP2) return true; // P1 -> vanilla

                // P2 path - replicate vanilla with target instead of PlayerController.instance
                try
                {
                    FieldInfo fStep = typeof(Event_GenericPlayerTeleport).GetField("sequenceStep", BindingFlags.NonPublic | BindingFlags.Instance);
                    object stepObj = null;
                    if (!ReferenceEquals(fStep, null)) stepObj = fStep.GetValue(__instance);
                    bool isFirst = false;
                    try
                    {
                        MethodInfo mIsFirst = stepObj.GetType().GetMethod("IsFirstTick", BindingFlags.Public | BindingFlags.Instance);
                        if (!ReferenceEquals(mIsFirst, null))
                        {
                            object r = mIsFirst.Invoke(stepObj, null);
                            if (r is bool) isFirst = (bool)r;
                        }
                    }
                    catch { isFirst = false; }

                    if (isFirst)
                    {
                        try { GameController.instance.Action_InGameNoMenu(); } catch { }
                        try { target.RemoveAllMovement(); } catch { }
                        try { InputController.instance.LockGameControls(InputController.InputLockedFlags.All); } catch { }
                        try { target.HideInteractionPromptIcons(true); } catch { }

                        FieldInfo fBody = typeof(Event_GenericPlayerTeleport).GetField("genericTeleportBody", BindingFlags.NonPublic | BindingFlags.Instance);
                        object bodyObj = null;
                        if (!ReferenceEquals(fBody, null)) bodyObj = fBody.GetValue(__instance);
                        Event_GenericPlayerTeleport.GenericTeleportBody body = bodyObj as Event_GenericPlayerTeleport.GenericTeleportBody;

                        if (!ReferenceEquals(body, null))
                        {
                            try
                            {
                                // PostController.instance.SetScreenFader
                                MethodInfo mFader = null;
                                try
                                {
                                    Type pt = typeof(PostController);
                                    object postInst = null;
                                    try { postInst = typeof(PostController).GetProperty("instance", BindingFlags.Public | BindingFlags.Static).GetValue(null, null); } catch { }
                                    if (!ReferenceEquals(postInst, null))
                                    {
                                        mFader = pt.GetMethod("SetScreenFader", BindingFlags.Public | BindingFlags.Instance);
                                        if (!ReferenceEquals(mFader, null))
                                        {
                                            Vector4 fadeCol = body.fadeCol;
                                            float fadeIn = body.fadeSpeedIn;
                                            // use Sprite.DrawQueue.DPG0_PRE = 0? need enum
                                            object drawQueue = 0;
                                            try { drawQueue = Enum.Parse(Type.GetType("Sprite+DrawQueue, Assembly-CSharp") ?? typeof(object), "DPG0_PRE"); } catch { }
                                            // fallback: use int 0
                                            try { mFader.Invoke(postInst, new object[] { fadeCol, fadeIn, drawQueue }); } catch { try { mFader.Invoke(postInst, new object[] { fadeCol, fadeIn, 0 }); } catch { } }
                                        }
                                    }
                                }
                                catch { }
                            }
                            catch { }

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
                                            FastTravelHubContainer.hubContainer.gameObject.SetActive(true);
                                        else flag2 = true;
                                    }
                                    catch { flag2 = true; }
                                }
                                else flag2 = cond;
                            }
                            catch { flag2 = true; }
                        }
                        hold = flag2;
                    }
                    else
                    {
                        try { hold = PostController.instance.IsFadeInterpolating(); } catch { hold = false; }
                    }
                    // sequenceStep.Hold
                    try
                    {
                        if (!ReferenceEquals(stepObj, null))
                        {
                            MethodInfo mHold = stepObj.GetType().GetMethod("Hold", BindingFlags.Public | BindingFlags.Instance);
                            if (!ReferenceEquals(mHold, null)) mHold.Invoke(stepObj, new object[] { hold });
                        }
                    }
                    catch { }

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
                PlayerController target = P2FastTravelStatuePatch.ResolveTarget();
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
                        try { target.SetPlayerPos(destPos); } catch { }
                        try { target.SetPlayerRot(destRot); } catch { }
                        try { target.SetPlayerPosWithRaycast(destPos); } catch { }
                        try { CameraController.instance.GameCamera_SetOrbitRotation(destRot); } catch { }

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
                                }
                            }
                            catch { }
                        }
                        bool isFromHub = false;
                        try { isFromHub = body.IsTravelFromHub(); } catch { isFromHub = false; }
                        if (isFromHub && !ReferenceEquals(FastTravelHubContainer.hubContainer, null))
                        {
                            try { FastTravelHubContainer.hubContainer.ExitHub(); } catch { }
                        }
                        bool isDreamOut = false;
                        try { isDreamOut = body.IsDreamSequenceOut(); } catch { isDreamOut = false; }
                        if (isDreamOut)
                        {
                            try { FastTravelHubContainer.SetDreamActive(false); } catch { }
                        }
                    }

                    FieldInfo fStep = typeof(Event_GenericPlayerTeleport).GetField("sequenceStep", BindingFlags.NonPublic | BindingFlags.Instance);
                    object stepObj = null;
                    if (!ReferenceEquals(fStep, null)) stepObj = fStep.GetValue(__instance);
                    try
                    {
                        if (!ReferenceEquals(stepObj, null))
                        {
                            MethodInfo mHold = stepObj.GetType().GetMethod("Hold", BindingFlags.Public | BindingFlags.Instance);
                            if (!ReferenceEquals(mHold, null)) mHold.Invoke(stepObj, new object[] { flag });
                        }
                    }
                    catch { }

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

    [HarmonyPatch(typeof(Event_GenericPlayerTeleport), "SequenceStep3")]
    internal static class Patch_Event_GenericPlayerTeleport_SequenceStep3
    {
        static void Postfix(Event_GenericPlayerTeleport __instance)
        {
            try
            {
                // clear remembered interactor after teleport completes
                // SequenceStep3 is last step before unlock; safe to clear
                P2FastTravelStatuePatch.Clear();
            }
            catch { }
        }
    }
}
