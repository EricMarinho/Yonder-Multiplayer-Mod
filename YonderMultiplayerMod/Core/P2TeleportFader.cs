using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace YonderMultiplayerMod.Core
{
    /// <summary>
    /// Per-player teleport fade. Vanilla PostController fader is a single fullscreen
    /// overlay (UIElement_ScreenFade over Helpers.screenRect) shared by menus, pause,
    /// dialogue and teleports, so it always covers BOTH split-screen halves.
    /// This helper owns one ScreenSpaceCamera canvas re-targeted to the traveler's
    /// camera per trip, driven with vanilla timings (CurveInOut over fadeSpeed).
    /// Only statue-teleport fader calls are routed here (gated by s_teleportInFlight);
    /// every other game fade keeps using the vanilla global fader untouched.
    /// Net35 Unity 5.6 CLR2 - no ?. no interpolation no LINQ.
    /// </summary>
    public static class P2TeleportFader
    {
        private static GameObject s_root;
        private static Canvas s_canvas;
        private static Image s_image;
        private static Color s_prev = new Color(0f, 0f, 0f, 0f);
        private static Color s_target = new Color(0f, 0f, 0f, 0f);
        private static Color s_current = new Color(0f, 0f, 0f, 0f);
        private static float s_timer;
        private static float s_speed = 1f;
        private static float s_maxDt;
        private static int s_frames;

        internal static void EnsureCreated()
        {
            try
            {
                if (!ReferenceEquals(s_root, null) && !ReferenceEquals(s_canvas, null) && !ReferenceEquals(s_image, null)) return;
                try
                {
                    if (!ReferenceEquals(s_root, null)) UnityEngine.Object.Destroy(s_root);
                }
                catch { }
                s_root = null;
                s_canvas = null;
                s_image = null;

                s_root = new GameObject("CoopTeleportFader");
                try { UnityEngine.Object.DontDestroyOnLoad(s_root); } catch { }
                s_canvas = s_root.AddComponent<Canvas>();
                try { s_canvas.renderMode = RenderMode.ScreenSpaceCamera; } catch { }
                try { s_canvas.planeDistance = 0.3f; } catch { }
                try { s_canvas.sortingOrder = 100; } catch { }
                try { s_canvas.enabled = false; } catch { }
                GameObject imgGO = new GameObject("FadeImage");
                try { imgGO.transform.SetParent(s_root.transform, false); } catch { try { imgGO.transform.parent = s_root.transform; } catch { } }
                s_image = imgGO.AddComponent<Image>();
                // Depth-proof: world geometry closer than planeDistance (player body,
                // near walls, foliage, particles) must not cover the fade. Disable
                // depth testing and draw late (overlay queue), like the vanilla
                // fader's late draw queue. Silent fallback to default UI material.
                try
                {
                    Shader uiShader = null;
                    try { uiShader = Shader.Find("UI/Default"); } catch { uiShader = null; }
                    if (!ReferenceEquals(uiShader, null))
                    {
                        Material fadeMat = null;
                        try { fadeMat = new Material(uiShader); } catch { fadeMat = null; }
                        if (!ReferenceEquals(fadeMat, null))
                        {
                            try { fadeMat.SetInt("unity_GUIZTestMode", (int)UnityEngine.Rendering.CompareFunction.Always); } catch { }
                            try { fadeMat.renderQueue = 4000; } catch { }
                            try { s_image.material = fadeMat; } catch { }
                        }
                    }
                }
                catch { }
                try
                {
                    RectTransform rt = imgGO.GetComponent<RectTransform>();
                    if (!ReferenceEquals(rt, null))
                    {
                        rt.anchorMin = Vector2.zero;
                        rt.anchorMax = Vector2.one;
                        rt.offsetMin = Vector2.zero;
                        rt.offsetMax = Vector2.zero;
                    }
                }
                catch { }
                try { s_image.color = new Color(0f, 0f, 0f, 0f); } catch { }
                try { s_root.AddComponent<P2TeleportFaderDriver>(); } catch { }
            }
            catch { }
        }

        internal static Camera ResolveCamera(PlayerController traveler)
        {
            try
            {
                bool isP2 = false;
                try { isP2 = P2FastTravelStatuePatch.IsP2Actor(traveler as Actor); } catch { isP2 = false; }
                if (isP2)
                {
                    try
                    {
                        // NOTE: Unity ==null (not ReferenceEquals) to catch destroyed cameras.
                        Camera p2cam = SplitScreen.GetP2Camera();
                        if (p2cam != null && p2cam.gameObject.activeInHierarchy && p2cam.enabled) return p2cam;
                    }
                    catch { }
                    return null;
                }
                try
                {
                    CameraController cc = null;
                    try { cc = CameraController.instance; } catch { cc = null; }
                    if (cc != null)
                    {
                        try
                        {
                            Camera vc = cc.GetViewCamera();
                            if (vc != null && vc.gameObject.activeInHierarchy && vc.enabled) return vc;
                        }
                        catch { }
                    }
                }
                catch { }
                try
                {
                    Camera main = Camera.main;
                    if (main != null && main.gameObject.activeInHierarchy && main.enabled) return main;
                }
                catch { }
            }
            catch { }
            return null;
        }

        private static FieldInfo s_fVanillaFadeInterp;

        internal static bool VanillaInterpolating()
        {
            try
            {
                if (ReferenceEquals(s_fVanillaFadeInterp, null))
                {
                    try { s_fVanillaFadeInterp = typeof(PostController).GetField("bFadeInterpolating", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance); } catch { s_fVanillaFadeInterp = null; }
                }
                if (ReferenceEquals(s_fVanillaFadeInterp, null)) return false;
                PostController post = null;
                try { post = PostController.instance; } catch { post = null; }
                if (ReferenceEquals(post, null)) return false;
                object v = null;
                try { v = s_fVanillaFadeInterp.GetValue(post); } catch { v = null; }
                if (v is bool) return (bool)v;
            }
            catch { }
            return false;
        }

        internal static bool DrownerGate(out PlayerController drowner)
        {
            drowner = null;
            try
            {
                PlayerController d = null;
                float t = -999f;
                try { d = s_lastDrowner; } catch { d = null; }
                try { t = s_lastDrownTime; } catch { t = -999f; }
                if (ReferenceEquals(d, null)) return false;
                float now = 0f;
                try { now = Time.realtimeSinceStartup; } catch { try { now = Time.time; } catch { now = 0f; } }
                if (now - t > 5f) return false;
                drowner = d;
                return true;
            }
            catch { drowner = null; return false; }
        }

        internal static PlayerController s_lastDrowner;
        internal static float s_lastDrownTime = -999f;

        internal static void RememberDrowner(PlayerController pc)
        {
            try
            {
                if (ReferenceEquals(pc, null)) return;
                if (ReferenceEquals(pc.gameObject, null)) return;
                s_lastDrowner = pc;
                try { s_lastDrownTime = Time.realtimeSinceStartup; } catch { try { s_lastDrownTime = Time.time; } catch { s_lastDrownTime = 0f; } }
            }
            catch { }
        }

        /// <summary>
        /// Drive the traveler-viewport fade. Returns false when routing is impossible
        /// (no camera) so the caller falls back to the vanilla global fader.
        /// </summary>
        internal static bool RouteFade(PlayerController traveler, Vector4 col, float speed)
        {
            try
            {
                if (ReferenceEquals(traveler, null)) return false;
                // Fresh overlay per trip start: kills every stale-rendering class at
                // once (dead material instance, corrupted batch, disabled canvas,
                // stale binding). Only when idle - never mid-fade.
                bool wasIdle = false;
                try { wasIdle = s_timer <= 0f; } catch { wasIdle = true; }
                if (wasIdle)
                {
                    try
                    {
                        if (!ReferenceEquals(s_image, null))
                        {
                            try
                            {
                                Material oldMat = null;
                                try { oldMat = s_image.material; } catch { oldMat = null; }
                                if (!ReferenceEquals(oldMat, null)) try { UnityEngine.Object.Destroy(oldMat); } catch { }
                            }
                            catch { }
                        }
                    }
                    catch { }
                    try { if (!ReferenceEquals(s_root, null)) UnityEngine.Object.Destroy(s_root); } catch { }
                    try { s_root = null; } catch { }
                    try { s_canvas = null; } catch { }
                    try { s_image = null; } catch { }
                }
                EnsureCreated();
                if (ReferenceEquals(s_canvas, null) || ReferenceEquals(s_image, null)) return false;
                Camera cam = null;
                try { cam = ResolveCamera(traveler); } catch { cam = null; }
                if (cam == null) return false;
                try { s_canvas.worldCamera = cam; } catch { return false; }
                Color target = new Color(col.x, col.y, col.z, col.w);
                if (speed <= 0f)
                {
                    try
                    {
                        s_prev = target;
                        s_target = target;
                        s_current = target;
                        s_timer = 0f;
                        s_speed = 1f;
                        Apply();
                    }
                    catch { return false; }
                    return true;
                }
                try
                {
                    // Idempotent: same target while interpolating must not restart.
                    bool same = false;
                    try { same = s_timer > 0f && Mathf.Abs(s_target.r - target.r) + Mathf.Abs(s_target.g - target.g) + Mathf.Abs(s_target.b - target.b) + Mathf.Abs(s_target.a - target.a) < 0.001f && Mathf.Abs(s_speed - speed) < 0.001f; } catch { same = false; }
                    if (!same)
                    {
                        s_prev = s_current;
                        s_target = target;
                        s_timer = 1f;
                        s_speed = speed;
                        try { s_maxDt = 0f; } catch { }
                        try { s_frames = 0; } catch { }
                    }
                    try { s_canvas.enabled = true; } catch { }
                    try { if (!s_root.activeSelf) s_root.SetActive(true); } catch { }
                    // Always log fade starts (2 lines per trip): silent restarts were
                    // hiding evidence. Restart of an identical in-flight fade stays quiet.
                    try
                    {
                        if (wasIdle || !same)
                        {
                            string who = "?";
                            try { who = P2FastTravelStatuePatch.IsP2Actor(traveler as Actor) ? "P2" : "P1"; } catch { who = "?"; }
                            string cn = "?";
                            string ca = "?";
                            string ce = "?";
                            string cr = "?";
                            try { cn = cam.gameObject.name; } catch { cn = "?"; }
                            try { ca = cam.gameObject.activeInHierarchy.ToString(); } catch { ca = "?"; }
                            try { ce = cam.enabled.ToString(); } catch { ce = "?"; }
                            try { cr = cam.rect.ToString(); } catch { cr = "?"; }
                            string spd = "?";
                            try { spd = speed.ToString("F2"); } catch { spd = "?"; }
                            string flt = "?";
                            try { flt = P2FastTravelStatuePatch.s_teleportInFlight.ToString(); } catch { flt = "?"; }
                            Debug.Log(string.Format("[YonderMultiplayerMod] teleport fade on {0} cam={1} active={2} enabled={3} rect={4} col={5} speed={6} inflight={7}", who, cn, ca, ce, cr, target, spd, flt));
                        }
                    }
                    catch { }
                }
                catch { return false; }
                return true;
            }
            catch { return false; }
        }

        internal static bool IsInterpolating()
        {
            try { return s_timer > 0f; } catch { return false; }
        }

        internal static void Tick()
        {
            try
            {
                if (ReferenceEquals(s_image, null) || ReferenceEquals(s_canvas, null)) return;
                if (s_timer > 0f)
                {
                    float dt = 0f;
                    try
                    {
                        TimeController tc = null;
                        try { tc = TimeController.instance; } catch { tc = null; }
                        if (!ReferenceEquals(tc, null)) dt = tc.GetAppTimeDelta();
                        else dt = Time.deltaTime;
                    }
                    catch { try { dt = Time.deltaTime; } catch { dt = 0f; } }
                    // Clamp: a loading hitch must stretch the fade, never skip it.
                    // Unclamped, one hitch frame (bank loads, BindResourcePoint) eats
                    // the whole timer and the warp lands on a clear screen.
                    try { if (dt < 0f) dt = 0f; } catch { }
                    try { if (dt > 0.1f) dt = 0.1f; } catch { }
                    try { if (dt > s_maxDt) s_maxDt = dt; } catch { }
                    try { s_frames = s_frames + 1; } catch { }
                    float sp = s_speed;
                    try { if (sp <= 0f) sp = 1f; } catch { sp = 1f; }
                    try { s_timer -= dt / sp; } catch { s_timer = 0f; }
                    float num = 0f;
                    try { num = Helpers.CurveInOut(Mathf.Max(0f, s_timer)); } catch { try { num = Mathf.Max(0f, s_timer); } catch { num = 0f; } }
                    if (s_timer <= 0f)
                    {
                        num = 0f;
                        s_timer = 0f;
                    }
                    try { s_current = Color.Lerp(s_target, s_prev, Mathf.Clamp01(num)); } catch { try { s_current = s_target; } catch { } }
                    try { Apply(); } catch { }
                    if (s_timer <= 0f)
                    {
                        try
                        {
                            string fa = "?";
                            try { fa = s_current.a.ToString("F2"); } catch { fa = "?"; }
                            string md = "?";
                            try { md = s_maxDt.ToString("F3"); } catch { md = "?"; }
                            string fr = "?";
                            try { fr = s_frames.ToString(); } catch { fr = "?"; }
                            Debug.Log(string.Format("[YonderMultiplayerMod] teleport fade done alpha={0} frames={1} maxDt={2}", fa, fr, md));
                        }
                        catch { }
                    }
                }
            }
            catch { }
        }

        private static void Apply()
        {
            try
            {
                if (ReferenceEquals(s_image, null) || ReferenceEquals(s_canvas, null)) return;
                try { s_image.color = s_current; } catch { }
                bool visible = false;
                try { visible = (s_current.r + s_current.g + s_current.b + s_current.a) > 0.003921569f; } catch { visible = true; }
                try { s_canvas.enabled = visible || s_timer > 0f; } catch { }
            }
            catch { }
        }

        /// <summary>
        /// Called by PostController.SetScreenFader patches. Returns true when the caller
        /// must SKIP vanilla (routed to traveler viewport), false to run vanilla global.
        /// Routes statue teleports (in-flight traveler) and death/respawn fades (drowner).
        /// </summary>
        internal static bool TryRoute(Vector4 col, float speed)
        {
            try
            {
                bool inflight = false;
                try { inflight = P2FastTravelStatuePatch.s_teleportInFlight; } catch { inflight = false; }
                if (inflight)
                {
                    PlayerController target = null;
                    try { target = P2FastTravelStatuePatch.ResolveTripTarget(); } catch { target = null; }
                    if (ReferenceEquals(target, null)) return false;
                    bool ok = false;
                    try { ok = RouteFade(target, col, speed); } catch { ok = false; }
                    if (!ok)
                    {
                        try
                        {
                            string who2 = "?";
                            try { who2 = P2FastTravelStatuePatch.IsP2Actor(target as Actor) ? "P2" : "P1"; } catch { who2 = "?"; }
                            Debug.Log(string.Format("[YonderMultiplayerMod] teleport fade FALLBACK to global for {0} col={1}", who2, col));
                        }
                        catch { }
                    }
                    return ok;
                }
                PlayerController drowner = null;
                bool hasDrowner = false;
                try { hasDrowner = DrownerGate(out drowner); } catch { hasDrowner = false; }
                if (hasDrowner && !ReferenceEquals(drowner, null))
                {
                    bool ok2 = false;
                    try { ok2 = RouteFade(drowner, col, speed); } catch { ok2 = false; }
                    return ok2;
                }
                return false;
            }
            catch { return false; }
        }

        internal static bool FadeGateActive()
        {
            try
            {
                bool inflight = false;
                try { inflight = P2FastTravelStatuePatch.s_teleportInFlight; } catch { inflight = false; }
                if (inflight) return true;
                PlayerController d = null;
                try { if (DrownerGate(out d) && !ReferenceEquals(d, null)) return true; } catch { }
                // State, not flags: if our overlay is mid-fade, holds must wait for it
                // regardless of how flags evolved (races, bypass paths, early Clear).
                // Mirrors vanilla semantics (its fade-out tail also outlives the trip).
                try { if (s_timer > 0f) return true; } catch { }
            }
            catch { }
            return false;
        }
    }

    internal sealed class P2TeleportFaderDriver : MonoBehaviour
    {
        private void Update()
        {
            try { P2TeleportFader.Tick(); } catch { }
        }
    }

    // Route BOTH SetScreenFader overloads used across the game. Only statue-teleport
    // calls (s_teleportInFlight) are diverted; everything else runs vanilla global.
    [HarmonyPatch(typeof(PostController), "SetScreenFader", new Type[] { typeof(Vector4), typeof(float), typeof(global::Sprite.DrawQueue) })]
    internal static class Patch_PostController_SetScreenFader3
    {
        static bool Prefix(Vector4 targetCol, float speed)
        {
            try { if (P2TeleportFader.TryRoute(targetCol, speed)) return false; } catch { }
            return true;
        }
    }

    [HarmonyPatch(typeof(PostController), "SetScreenFader", new Type[] { typeof(Vector4), typeof(float), typeof(float), typeof(global::Sprite.DrawQueue) })]
    internal static class Patch_PostController_SetScreenFader4
    {
        static bool Prefix(Vector4 targetCol, float speed)
        {
            try { if (P2TeleportFader.TryRoute(targetCol, speed)) return false; } catch { }
            return true;
        }
    }

    // While a routed fade is active (statue teleport or death/respawn), Hold()
    // gates must wait for whichever fade is actually running: ours OR vanilla's.
    // Outside those flows, vanilla untouched.
    [HarmonyPatch(typeof(PostController), "IsFadeInterpolating")]
    internal static class Patch_PostController_IsFadeInterpolating
    {
        static bool Prefix(ref bool __result)
        {
            try
            {
                bool gated = false;
                try { gated = P2TeleportFader.FadeGateActive(); } catch { gated = false; }
                if (gated)
                {
                    bool ours = false;
                    bool vanilla = false;
                    try { ours = P2TeleportFader.IsInterpolating(); } catch { ours = false; }
                    try { vanilla = P2TeleportFader.VanillaInterpolating(); } catch { vanilla = false; }
                    __result = ours || vanilla;
                    return false;
                }
            }
            catch { }
            return true;
        }
    }

    // Death/respawn fade (drowning state machine) belongs to whoever is drowning.
    // Records only non-SAFE states so idle players never capture the gate.
    [HarmonyPatch(typeof(PlayerController), "TickDrowning")]
    internal static class Patch_PlayerController_TickDrowning
    {
        static void Prefix(PlayerController __instance)
        {
            try
            {
                if (ReferenceEquals(__instance, null)) return;
                if (ReferenceEquals(__instance.gameObject, null)) return;
                FieldInfo fState = null;
                try { fState = typeof(PlayerController).GetField("drownState", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance); } catch { fState = null; }
                if (ReferenceEquals(fState, null)) return;
                object st = null;
                try { st = fState.GetValue(__instance); } catch { st = null; }
                if (ReferenceEquals(st, null)) return;
                string s = "";
                try { s = st.ToString(); } catch { s = ""; }
                if (s == "SAFE" || s.Length == 0) return;
                try { P2TeleportFader.RememberDrowner(__instance); } catch { }
            }
            catch { }
        }
    }
}
