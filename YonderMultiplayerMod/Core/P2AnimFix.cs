using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using HarmonyLib;

namespace YonderMultiplayerMod.Core
{
    internal static class P2AnimFix
    {
        private static FieldInfo _fPeAction;
        private static FieldInfo _fInteractionAnim;
        private static FieldInfo _fBInteraction;
        private static FieldInfo _fInteractionActors;
        private static FieldInfo _fInteractionStartTime;
        private static FieldInfo _fAnim;
        private static Dictionary<int, float> _stuckStart = new Dictionary<int, float>();
        private static Dictionary<int, float> _lastNorm = new Dictionary<int, float>();

        private static void EnsureFields()
        {
            try
            {
                if (!ReferenceEquals(_fPeAction, null)) return;
                Type t = typeof(PlayerController);
                _fPeAction = t.GetField("pe_Action", BindingFlags.NonPublic | BindingFlags.Instance);
                _fInteractionAnim = t.GetField("interactionAnim", BindingFlags.NonPublic | BindingFlags.Instance);
                _fBInteraction = t.GetField("bInteraction", BindingFlags.NonPublic | BindingFlags.Instance);
                _fInteractionActors = t.GetField("interactionActors", BindingFlags.NonPublic | BindingFlags.Instance);
                _fInteractionStartTime = t.GetField("interactionStartAnimTime", BindingFlags.NonPublic | BindingFlags.Instance);
                _fAnim = t.GetField("anim", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                if (ReferenceEquals(_fAnim, null))
                {
                    // try hierarchy
                    Type bt = t.BaseType;
                    while (!ReferenceEquals(bt, null) && ReferenceEquals(_fAnim, null))
                    {
                        _fAnim = bt.GetField("anim", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                        bt = bt.BaseType;
                    }
                }
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(PlayerController), "Action_Interaction")]
    internal static class Patch_PlayerController_ActionInteraction_AnimFix
    {
        static void Postfix(PlayerController __instance, string animName, Actor.InteractionType interactionType, bool bUseTargetActor, ref bool __result)
        {
            try
            {
                if (!__result) return;
                if (ReferenceEquals(__instance, null)) return;
                bool isP2 = false;
                try { isP2 = !ReferenceEquals(PlayerRegistry.P2, null) && ReferenceEquals(__instance, PlayerRegistry.P2); } catch { isP2 = false; }
                if (!isP2) return;
                // T2: ensure animation will tick
                try
                {
                    Animation anim = null;
                    try { anim = __instance.GetComponentInChildren<Animation>(); } catch { anim = null; }
                    if (ReferenceEquals(anim, null))
                    {
                        try
                        {
                            FieldInfo fAnim = typeof(PlayerController).GetField("anim", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                            if (!ReferenceEquals(fAnim, null)) anim = fAnim.GetValue(__instance) as Animation;
                        }
                        catch { }
                        if (ReferenceEquals(anim, null))
                        {
                            try { anim = __instance.transform.GetComponentInChildren<Animation>(); } catch { }
                        }
                    }
                    if (!ReferenceEquals(anim, null))
                    {
                        try { anim.enabled = true; } catch { }
                        try { anim.cullingType = AnimationCullingType.AlwaysAnimate; } catch { }
                        // ensure skeletonRoot anim as well
                        try
                        {
                            FieldInfo fSkel = typeof(PlayerController).GetField("skeletonRoot", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                            if (!ReferenceEquals(fSkel, null))
                            {
                                GameObject skel = fSkel.GetValue(__instance) as GameObject;
                                if (!ReferenceEquals(skel, null))
                                {
                                    Animation skelAnim = skel.GetComponent<Animation>();
                                    if (!ReferenceEquals(skelAnim, null))
                                    {
                                        try { skelAnim.enabled = true; } catch { }
                                        try { skelAnim.cullingType = AnimationCullingType.AlwaysAnimate; } catch { }
                                    }
                                }
                            }
                        }
                        catch { }
                        // ensure interactionAnim state is valid
                        try
                        {
                            FieldInfo fInter = typeof(PlayerController).GetField("interactionAnim", BindingFlags.NonPublic | BindingFlags.Instance);
                            AnimationState st = null;
                            if (!ReferenceEquals(fInter, null)) st = fInter.GetValue(__instance) as AnimationState;
                            if (!ReferenceEquals(st, null))
                            {
                                try { st.enabled = true; } catch { }
                                try { if (st.speed == 0f) st.speed = 1f; } catch { }
                                try { if (st.weight == 0f) st.weight = 1f; } catch { }
                                // force sample once to kick off
                                try { st.normalizedTime = 0f; } catch { }
                            }
                            else
                            {
                                // fallback: try to play directly if CrossFadeQueued returned null
                                try { anim.Play(animName); } catch { }
                                try { anim.Sample(); } catch { }
                            }
                        }
                        catch { }
                        try { anim.Sample(); } catch { }
                    }
                }
                catch { }
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(PlayerController), "AnimUpdate")]
    internal static class Patch_PlayerController_AnimUpdate_Fix
    {
        static FieldInfo _fPeAction;
        static FieldInfo _fInteractionAnim;
        static FieldInfo _fBInteraction;
        static FieldInfo _fInteractionActors;
        static Dictionary<int, float> _stuckStart = new Dictionary<int, float>();
        static Dictionary<int, float> _lastTime = new Dictionary<int, float>();

        static void Ensure()
        {
            try
            {
                if (!ReferenceEquals(_fPeAction, null)) return;
                Type t = typeof(PlayerController);
                _fPeAction = t.GetField("pe_Action", BindingFlags.NonPublic | BindingFlags.Instance);
                _fInteractionAnim = t.GetField("interactionAnim", BindingFlags.NonPublic | BindingFlags.Instance);
                _fBInteraction = t.GetField("bInteraction", BindingFlags.NonPublic | BindingFlags.Instance);
                _fInteractionActors = t.GetField("interactionActors", BindingFlags.NonPublic | BindingFlags.Instance);
            }
            catch { }
        }

        static void Prefix(PlayerController __instance)
        {
            try
            {
                Ensure();
                if (ReferenceEquals(__instance, null)) return;
                bool isP2 = false;
                try { isP2 = !ReferenceEquals(PlayerRegistry.P2, null) && ReferenceEquals(__instance, PlayerRegistry.P2); } catch { isP2 = false; }
                if (!isP2) return;
                // T4: set context for Interact inside AnimUpdate
                try { P2WorldIconManager.SetCurrentInteractionPlayer(__instance); } catch { }
                // T3: detect stuck
                try
                {
                    if (ReferenceEquals(_fPeAction, null) || ReferenceEquals(_fInteractionAnim, null)) return;
                    object peActObj = _fPeAction.GetValue(__instance);
                    int peAct = -1;
                    try { peAct = (int)peActObj; } catch { try { peAct = (int)(PlayerController.PE_ActionState)peActObj; } catch { peAct = -1; } }
                    // PE_ActionState.INTERACTION = 2
                    if (peAct != 2) { _stuckStart.Remove(__instance.GetInstanceID()); _lastTime.Remove(__instance.GetInstanceID()); return; }
                    AnimationState st = _fInteractionAnim.GetValue(__instance) as AnimationState;
                    if (ReferenceEquals(st, null))
                    {
                        _stuckStart.Remove(__instance.GetInstanceID());
                        return;
                    }
                    float norm = 0f;
                    try { norm = st.normalizedTime; } catch { norm = 0f; }
                    if (float.IsNaN(norm) || float.IsInfinity(norm)) norm = 0f;
                    int id = __instance.GetInstanceID();
                    float now = 0f;
                    try { now = Time.realtimeSinceStartup; } catch { now = Time.time; }
                    // if advancing, reset stuck timer
                    float last = 0f;
                    bool hasLast = _lastTime.TryGetValue(id, out last);
                    if (!hasLast || Math.Abs(norm - last) > 0.001f)
                    {
                        _lastTime[id] = norm;
                        _stuckStart.Remove(id);
                        return;
                    }
                    // not advancing
                    if (norm < 0.02f)
                    {
                        float start = 0f;
                        bool hasStart = _stuckStart.TryGetValue(id, out start);
                        if (!hasStart)
                        {
                            _stuckStart[id] = now;
                            return;
                        }
                        if (now - start > 0.8f)
                        {
                            // force completion
                            try
                            {
                                // call Interact once if not yet
                                bool bInter = false;
                                try { bInter = (bool)_fBInteraction.GetValue(__instance); } catch { bInter = false; }
                                if (!bInter)
                                {
                                    var actors = _fInteractionActors.GetValue(__instance) as List<Actor>;
                                    if (!ReferenceEquals(actors, null))
                                    {
                                        for (int i = 0; i < actors.Count; i++)
                                        {
                                            try { if (!ReferenceEquals(actors[i], null)) actors[i].Interact(__instance); } catch { }
                                        }
                                    }
                                    try { _fBInteraction.SetValue(__instance, true); } catch { }
                                }
                            }
                            catch { }
                            // force anim to 1 to trigger flag3 in original AnimUpdate
                            try { st.normalizedTime = 1f; } catch { }
                            try { st.enabled = true; } catch { }
                            if (now - _stuckStart[id] > 1.5f)
                            {
                                // hard reset if still stuck
                                try { _fPeAction.SetValue(__instance, (int)PlayerController.PE_ActionState.IDLE); } catch { }
                                try { _fBInteraction.SetValue(__instance, false); } catch { }
                                try { _fInteractionAnim.SetValue(__instance, null); } catch { }
                                var actors2 = _fInteractionActors.GetValue(__instance) as List<Actor>;
                                try { if (!ReferenceEquals(actors2, null)) actors2.Clear(); } catch { }
                                _stuckStart.Remove(id);
                                _lastTime.Remove(id);
                            }
                        }
                    }
                }
                catch { }
            }
            catch { }
        }

        static void Postfix(PlayerController __instance)
        {
            try { P2WorldIconManager.SetCurrentInteractionPlayer(null); } catch { }
            // also ensure anim always animate for P2
            try
            {
                if (ReferenceEquals(__instance, null)) return;
                bool isP2 = false;
                try { isP2 = !ReferenceEquals(PlayerRegistry.P2, null) && ReferenceEquals(__instance, PlayerRegistry.P2); } catch { isP2 = false; }
                if (!isP2) return;
                Animation anim = null;
                try { anim = __instance.GetComponentInChildren<Animation>(); } catch { anim = null; }
                if (!ReferenceEquals(anim, null))
                {
                    try { if (anim.cullingType != AnimationCullingType.AlwaysAnimate) anim.cullingType = AnimationCullingType.AlwaysAnimate; } catch { }
                }
            }
            catch { }
        }
    }
}
