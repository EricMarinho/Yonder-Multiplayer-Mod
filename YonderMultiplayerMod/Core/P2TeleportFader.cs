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
    /// This helper owns one persistent ScreenSpaceCamera canvas PER traveler half
    /// (P1 top / P2 bottom), driven with vanilla timings (CurveInOut over fadeSpeed).
    /// Only statue/ferry-teleport fader calls are routed here (gated by s_teleportInFlight
    /// on either P2FastTravelStatuePatch or P2FerryRidePatch);
    /// every other game fade keeps using the vanilla global fader untouched.
    /// Teleport path NEVER falls back to vanilla global: when in-flight, vanilla is
    /// always skipped (per-traveler half only, never fullscreen). If no camera is
    /// available the trip simply runs without fade instead of flashing fullscreen.
    /// Net35 Unity 5.6 CLR2 - no ?. no interpolation no LINQ.
    /// </summary>
    public static class P2TeleportFader
    {
        private sealed class FadeSlot
        {
            public GameObject root;
            public Canvas canvas;
            public Image image;
            public Color prev = new Color(0f, 0f, 0f, 0f);
            public Color target = new Color(0f, 0f, 0f, 0f);
            public Color current = new Color(0f, 0f, 0f, 0f);
            public float timer;
            public float speed = 1f;
            public float maxDt;
            public int frames;
            public Rect expectedRect = new Rect(0f, 0.5f, 1f, 0.5f);
            public bool hasExpectedRect;
            public bool hasPending;
            public Color pendingTarget = new Color(0f, 0f, 0f, 0f);
            public float pendingSpeed = 1f;
            public float lastRealTime;
            public bool lastRealInit;
        }

        private static FadeSlot s_p1;
        private static FadeSlot s_p2;
        private static int s_lastTickFrame = -1;

        private static FadeSlot SlotFor(bool isP2)
        {
            try
            {
                if (isP2)
                {
                    if (ReferenceEquals(s_p2, null)) s_p2 = new FadeSlot();
                    return s_p2;
                }
                if (ReferenceEquals(s_p1, null)) s_p1 = new FadeSlot();
                return s_p1;
            }
            catch { return null; }
        }

        internal static void EnsureCreated()
        {
            try
            {
                FadeSlot s1 = null;
                FadeSlot s2 = null;
                try { s1 = SlotFor(false); } catch { s1 = null; }
                try { s2 = SlotFor(true); } catch { s2 = null; }
                try { if (!ReferenceEquals(s1, null)) EnsureSlot(s1, "CoopTeleportFaderP1"); } catch { }
                try { if (!ReferenceEquals(s2, null)) EnsureSlot(s2, "CoopTeleportFaderP2"); } catch { }
            }
            catch { }
        }

        private static void EnsureSlot(FadeSlot slot, string name)
        {
            try
            {
                if (ReferenceEquals(slot, null)) return;
                if (!ReferenceEquals(slot.root, null) && !ReferenceEquals(slot.canvas, null) && !ReferenceEquals(slot.image, null)) return;
                // Never destroy a healthy root between trips. Only rebuild what is missing.
                try
                {
                    if (!ReferenceEquals(slot.root, null) && (ReferenceEquals(slot.canvas, null) || ReferenceEquals(slot.image, null)))
                    {
                        try { UnityEngine.Object.Destroy(slot.root); } catch { }
                        slot.root = null;
                        slot.canvas = null;
                        slot.image = null;
                    }
                }
                catch { }

                if (ReferenceEquals(slot.root, null))
                {
                    slot.root = new GameObject(name);
                    try { UnityEngine.Object.DontDestroyOnLoad(slot.root); } catch { }
                }
                if (ReferenceEquals(slot.canvas, null))
                {
                    try { slot.canvas = slot.root.GetComponent<Canvas>(); } catch { slot.canvas = null; }
                    if (ReferenceEquals(slot.canvas, null))
                    {
                        try { slot.canvas = slot.root.AddComponent<Canvas>(); } catch { slot.canvas = null; }
                    }
                    if (!ReferenceEquals(slot.canvas, null))
                    {
                        try { slot.canvas.renderMode = RenderMode.ScreenSpaceCamera; } catch { }
                        try { slot.canvas.planeDistance = 0.3f; } catch { }
                        try { slot.canvas.sortingOrder = 100; } catch { }
                        try { slot.canvas.enabled = false; } catch { }
                    }
                }
                if (ReferenceEquals(slot.image, null))
                {
                    GameObject imgGO = null;
                    try
                    {
                        Transform old = null;
                        try { old = slot.root.transform.Find("FadeImage"); } catch { old = null; }
                        if (!ReferenceEquals(old, null) && !ReferenceEquals(old.gameObject, null)) imgGO = old.gameObject;
                    }
                    catch { imgGO = null; }
                    if (ReferenceEquals(imgGO, null))
                    {
                        imgGO = new GameObject("FadeImage");
                        try { imgGO.transform.SetParent(slot.root.transform, false); } catch { try { imgGO.transform.parent = slot.root.transform; } catch { } }
                    }
                    try { slot.image = imgGO.GetComponent<Image>(); } catch { slot.image = null; }
                    if (ReferenceEquals(slot.image, null))
                    {
                        try { slot.image = imgGO.AddComponent<Image>(); } catch { slot.image = null; }
                    }
                    // Depth-proof material, created once per slot and reused forever.
                    try
                    {
                        if (!ReferenceEquals(slot.image, null))
                        {
                            Material curMat = null;
                            try { curMat = slot.image.material; } catch { curMat = null; }
                            bool needsMat = false;
                            try { needsMat = ReferenceEquals(curMat, null); } catch { needsMat = true; }
                            if (needsMat)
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
                                        try { slot.image.material = fadeMat; } catch { }
                                    }
                                }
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
                    try { if (!ReferenceEquals(slot.image, null)) slot.image.color = slot.current; } catch { }
                }
                try
                {
                    if (!ReferenceEquals(slot.root, null) && ReferenceEquals(slot.root.GetComponent<P2TeleportFaderDriver>(), null))
                    {
                        try { slot.root.AddComponent<P2TeleportFaderDriver>(); } catch { }
                    }
                }
                catch { }
            }
            catch { }
        }

        private static bool IsP2CameraObject(Camera c)
        {
            try
            {
                if (ReferenceEquals(c, null) || ReferenceEquals(c.gameObject, null)) return false;
                try { if (c.gameObject.name == "CoopP2Camera") return true; } catch { }
                Camera p2 = null;
                try { p2 = SplitScreen.GetP2Camera(); } catch { p2 = null; }
                if (!ReferenceEquals(p2, null) && ReferenceEquals(c, p2)) return true;
            }
            catch { }
            return false;
        }

        private static Camera ResolveP1Camera(FadeSlot slot)
        {
            try
            {
                try
                {
                    CameraController cc = null;
                    try { cc = CameraController.instance; } catch { cc = null; }
                    if (cc != null)
                    {
                        try
                        {
                            Camera vc = cc.GetViewCamera();
                            if (vc != null && vc.gameObject.activeInHierarchy && vc.enabled && !IsP2CameraObject(vc)) return vc;
                        }
                        catch { }
                    }
                }
                catch { }
                try
                {
                    Camera main = Camera.main;
                    if (main != null && main.gameObject.activeInHierarchy && main.enabled && !IsP2CameraObject(main)) return main;
                }
                catch { }
                // Camera object may have been swapped/disabled mid-trip (hub streaming).
                // Fall back to whichever live camera renders the P1 viewport.
                try
                {
                    Camera[] all = Camera.allCameras;
                    if (!ReferenceEquals(all, null))
                    {
                        Rect exp = new Rect(0f, 0.5f, 1f, 0.5f);
                        try { if (!ReferenceEquals(slot, null) && slot.hasExpectedRect) exp = slot.expectedRect; } catch { }
                        for (int i = 0; i < all.Length; i++)
                        {
                            try
                            {
                                Camera c = all[i];
                                if (c == null || !c.enabled) continue;
                                if (!c.gameObject.activeInHierarchy) continue;
                                if (IsP2CameraObject(c)) continue;
                                Rect r = c.rect;
                                if (Mathf.Abs(r.x - exp.x) < 0.02f && Mathf.Abs(r.y - exp.y) < 0.02f && Mathf.Abs(r.width - exp.width) < 0.02f && Mathf.Abs(r.height - exp.height) < 0.02f)
                                {
                                    return c;
                                }
                            }
                            catch { }
                        }
                        for (int j = 0; j < all.Length; j++)
                        {
                            try
                            {
                                Camera c = all[j];
                                if (c == null || !c.enabled) continue;
                                if (!c.gameObject.activeInHierarchy) continue;
                                if (IsP2CameraObject(c)) continue;
                                return c;
                            }
                            catch { }
                        }
                    }
                }
                catch { }
            }
            catch { }
            return null;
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
                FadeSlot slot = null;
                try { slot = SlotFor(false); } catch { slot = null; }
                Camera p1 = null;
                try { p1 = ResolveP1Camera(slot); } catch { p1 = null; }
                return p1;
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
        /// Drive the traveler-viewport fade on that traveler's persistent half-slot.
        /// Always returns true when a traveler was given (vanilla stays skipped:
        /// per-traveler half only, never fullscreen). If no camera is alive yet the
        /// fade state still progresses and binds later via Tick rebind.
        /// </summary>
        internal static bool RouteFade(PlayerController traveler, Vector4 col, float speed)
        {
            try
            {
                if (ReferenceEquals(traveler, null)) return false;
                bool isP2 = false;
                try { isP2 = P2FastTravelStatuePatch.IsP2Actor(traveler as Actor); } catch { isP2 = false; }
                FadeSlot slot = null;
                try { slot = SlotFor(isP2); } catch { slot = null; }
                if (ReferenceEquals(slot, null)) return false;
                try { EnsureSlot(slot, isP2 ? "CoopTeleportFaderP2" : "CoopTeleportFaderP1"); } catch { }
                if (ReferenceEquals(slot.canvas, null) || ReferenceEquals(slot.image, null)) return true;
                Camera cam = null;
                try { cam = ResolveCamera(traveler); } catch { cam = null; }
                try
                {
                    if (cam != null)
                    {
                        try { slot.canvas.worldCamera = cam; } catch { }
                        try { slot.expectedRect = cam.rect; slot.hasExpectedRect = true; } catch { }
                    }
                }
                catch { }
                Color target = new Color(col.x, col.y, col.z, col.w);
                string who = "?";
                try { who = isP2 ? "P2" : "P1"; } catch { who = "?"; }
                if (speed <= 0f)
                {
                    try
                    {
                        slot.prev = target;
                        slot.target = target;
                        slot.current = target;
                        slot.timer = 0f;
                        slot.speed = 1f;
                        slot.hasPending = false;
                        ApplySlot(slot);
                    }
                    catch { }
                    return true;
                }
                try
                {
                    // Idempotent: same target while interpolating must not restart nor queue.
                    bool same = false;
                    try { same = slot.timer > 0f && Mathf.Abs(slot.target.r - target.r) + Mathf.Abs(slot.target.g - target.g) + Mathf.Abs(slot.target.b - target.b) + Mathf.Abs(slot.target.a - target.a) < 0.001f && Mathf.Abs(slot.speed - speed) < 0.001f; } catch { same = false; }
                    if (same) return true;
                    // Serialize: a fade-out arriving mid fade-in is queued and starts
                    // only after the running fade completes, so the fade-in is always
                    // fully visible (fixes to-hub fade-in cut off by early fade-out).
                    if (slot.timer > 0f)
                    {
                        slot.pendingTarget = target;
                        slot.pendingSpeed = speed;
                        slot.hasPending = true;
                        try { slot.canvas.enabled = true; } catch { }
                        try { if (!slot.root.activeSelf) slot.root.SetActive(true); } catch { }
                        try { Debug.Log(string.Format("[YonderMultiplayerMod] teleport fade queued on {0} col={1} speed={2:F2}", who, target, speed)); } catch { }
                        return true;
                    }
                    float now = 0f;
                    try { now = Time.realtimeSinceStartup; } catch { try { now = Time.time; } catch { now = 0f; } }
                    slot.prev = slot.current;
                    slot.target = target;
                    slot.timer = 1f;
                    slot.speed = speed;
                    slot.maxDt = 0f;
                    slot.frames = 0;
                    slot.hasPending = false;
                    slot.lastRealTime = now;
                    slot.lastRealInit = true;
                    try { slot.canvas.enabled = true; } catch { }
                    try { if (!slot.root.activeSelf) slot.root.SetActive(true); } catch { }
                    try
                    {
                        string cn = "?";
                        string ca = "?";
                        string ce = "?";
                        string cr = "?";
                        try { cn = !ReferenceEquals(cam, null) ? cam.gameObject.name : "none-yet"; } catch { cn = "?"; }
                        try { ca = !ReferenceEquals(cam, null) ? cam.gameObject.activeInHierarchy.ToString() : "?"; } catch { ca = "?"; }
                        try { ce = !ReferenceEquals(cam, null) ? cam.enabled.ToString() : "?"; } catch { ce = "?"; }
                        try { cr = !ReferenceEquals(cam, null) ? cam.rect.ToString() : slot.expectedRect.ToString(); } catch { cr = "?"; }
                        string spd = "?";
                        try { spd = speed.ToString("F2"); } catch { spd = "?"; }
                        string flt = "?";
                        try { flt = P2FastTravelStatuePatch.s_teleportInFlight.ToString(); } catch { flt = "?"; }
                        Debug.Log(string.Format("[YonderMultiplayerMod] teleport fade on {0} cam={1} active={2} enabled={3} rect={4} col={5} speed={6} inflight={7}", who, cn, ca, ce, cr, target, spd, flt));
                    }
                    catch { }
                }
                catch { }
                return true;
            }
            catch { return false; }
        }

        internal static bool IsInterpolating()
        {
            try
            {
                try { if (!ReferenceEquals(s_p1, null) && s_p1.timer > 0f) return true; } catch { }
                try { if (!ReferenceEquals(s_p2, null) && s_p2.timer > 0f) return true; } catch { }
            }
            catch { }
            return false;
        }

        internal static void Tick()
        {
            try
            {
                try
                {
                    int cf = 0;
                    try { cf = Time.frameCount; } catch { cf = -1; }
                    if (cf == s_lastTickFrame) return;
                    s_lastTickFrame = cf;
                }
                catch { }
                try { if (!ReferenceEquals(s_p1, null)) TickSlot(s_p1, false); } catch { }
                try { if (!ReferenceEquals(s_p2, null)) TickSlot(s_p2, true); } catch { }
            }
            catch { }
        }

        private static void TickSlot(FadeSlot slot, bool isP2)
        {
            try
            {
                if (ReferenceEquals(slot, null)) return;
                if (ReferenceEquals(slot.image, null) || ReferenceEquals(slot.canvas, null)) return;
                if (slot.timer <= 0f) return;
                // The game owns P1's camera object (rigs/streaming may swap it
                // mid-trip, e.g. long hub-arrival holds). Revalidate the binding
                // every frame while fading; rebind preserves alpha/state.
                try { EnsureBindingSlot(slot, isP2); } catch { }
                float now = 0f;
                try { now = Time.realtimeSinceStartup; } catch { try { now = Time.time; } catch { now = 0f; } }
                float dt = 0f;
                try
                {
                    if (!slot.lastRealInit)
                    {
                        slot.lastRealTime = now;
                        slot.lastRealInit = true;
                        try { dt = Time.deltaTime; } catch { dt = 0f; }
                    }
                    else
                    {
                        dt = now - slot.lastRealTime;
                        slot.lastRealTime = now;
                    }
                }
                catch { try { dt = Time.deltaTime; } catch { dt = 0f; } }
                // Clamp: a loading hitch must stretch the fade, never skip it.
                // Unclamped, one hitch frame (bank loads, BindResourcePoint) eats
                // the whole timer and the warp lands on a clear screen.
                // Realtime-based: progresses even if game time freezes on load.
                try { if (dt < 0f) dt = 0f; } catch { }
                try { if (dt > 0.1f) dt = 0.1f; } catch { }
                try { if (dt > slot.maxDt) slot.maxDt = dt; } catch { }
                try { slot.frames = slot.frames + 1; } catch { }
                float sp = slot.speed;
                try { if (sp <= 0f) sp = 1f; } catch { sp = 1f; }
                try { slot.timer -= dt / sp; } catch { slot.timer = 0f; }
                float num = 0f;
                try { num = Helpers.CurveInOut(Mathf.Max(0f, slot.timer)); } catch { try { num = Mathf.Max(0f, slot.timer); } catch { num = 0f; } }
                if (slot.timer <= 0f)
                {
                    num = 0f;
                    slot.timer = 0f;
                }
                try { slot.current = Color.Lerp(slot.target, slot.prev, Mathf.Clamp01(num)); } catch { try { slot.current = slot.target; } catch { } }
                try { ApplySlot(slot); } catch { }
                if (slot.timer <= 0f)
                {
                    string who = "?";
                    try { who = isP2 ? "P2" : "P1"; } catch { who = "?"; }
                    try
                    {
                        string fa = "?";
                        try { fa = slot.current.a.ToString("F2"); } catch { fa = "?"; }
                        string md = "?";
                        try { md = slot.maxDt.ToString("F3"); } catch { md = "?"; }
                        string fr = "?";
                        try { fr = slot.frames.ToString(); } catch { fr = "?"; }
                        Debug.Log(string.Format("[YonderMultiplayerMod] teleport fade done alpha={0} frames={1} maxDt={2}", fa, fr, md));
                    }
                    catch { }
                    // Start the queued fade (fade-out after fade-in) with no gap so
                    // Hold() never observes a false idle between chained fades.
                    try
                    {
                        if (slot.hasPending)
                        {
                            slot.hasPending = false;
                            float now2 = 0f;
                            try { now2 = Time.realtimeSinceStartup; } catch { try { now2 = Time.time; } catch { now2 = 0f; } }
                            slot.prev = slot.current;
                            slot.target = slot.pendingTarget;
                            slot.timer = 1f;
                            slot.speed = slot.pendingSpeed;
                            if (slot.speed <= 0f) slot.speed = 1f;
                            slot.maxDt = 0f;
                            slot.frames = 0;
                            slot.lastRealTime = now2;
                            slot.lastRealInit = true;
                            try { slot.canvas.enabled = true; } catch { }
                            try { if (!slot.root.activeSelf) slot.root.SetActive(true); } catch { }
                            try { Debug.Log(string.Format("[YonderMultiplayerMod] teleport fade chain on {0} col={1} speed={2:F2}", who, slot.target, slot.speed)); } catch { }
                        }
                    }
                    catch { }
                }
            }
            catch { }
        }

        private static void EnsureBindingSlot(FadeSlot slot, bool isP2)
        {
            try
            {
                if (ReferenceEquals(slot, null) || ReferenceEquals(slot.canvas, null)) return;
                Camera cur = null;
                try { cur = slot.canvas.worldCamera; } catch { cur = null; }
                bool ok = false;
                try
                {
                    if (isP2) ok = (cur != null && cur.gameObject.activeInHierarchy && cur.enabled);
                    else ok = (cur != null && cur.gameObject.activeInHierarchy && cur.enabled && !IsP2CameraObject(cur));
                }
                catch { ok = false; }
                if (ok) return;
                Camera fresh = null;
                try
                {
                    if (isP2)
                    {
                        try { fresh = SplitScreen.GetP2Camera(); } catch { fresh = null; }
                    }
                    else
                    {
                        try { fresh = ResolveP1Camera(slot); } catch { fresh = null; }
                    }
                    bool freshOk = false;
                    try { freshOk = (fresh != null && fresh.gameObject.activeInHierarchy && fresh.enabled); } catch { freshOk = false; }
                    if (!freshOk) fresh = null;
                    else if (!isP2 && IsP2CameraObject(fresh)) fresh = null;
                }
                catch { fresh = null; }
                if (fresh == null) return;
                try { slot.canvas.worldCamera = fresh; } catch { return; }
                try { slot.expectedRect = fresh.rect; slot.hasExpectedRect = true; } catch { }
                try
                {
                    string fn = "?";
                    try { fn = fresh.gameObject.name; } catch { fn = "?"; }
                    Debug.Log(string.Format("[YonderMultiplayerMod] teleport fade rebind cam={0}", fn));
                }
                catch { }
            }
            catch { }
        }

        private static void ApplySlot(FadeSlot slot)
        {
            try
            {
                if (ReferenceEquals(slot, null)) return;
                if (ReferenceEquals(slot.image, null) || ReferenceEquals(slot.canvas, null)) return;
                try { slot.image.color = slot.current; } catch { }
                bool visible = false;
                try { visible = (slot.current.r + slot.current.g + slot.current.b + slot.current.a) > 0.003921569f; } catch { visible = true; }
                try { slot.canvas.enabled = visible || slot.timer > 0f || slot.hasPending; } catch { }
            }
            catch { }
        }

        /// <summary>
        /// Called by PostController.SetScreenFader patches. Returns true when the caller
        /// must SKIP vanilla. Statue teleports (in-flight traveler) are always diverted
        /// to the traveler viewport and vanilla is always skipped (never fullscreen).
        /// Death/respawn fades (drowner) are routed per-player when possible.
        /// </summary>
        internal static bool TryRoute(Vector4 col, float speed)
        {
            try
            {
                bool inflight = false;
                try { inflight = P2FastTravelStatuePatch.s_teleportInFlight; } catch { inflight = false; }
                bool ferryFlight = false;
                try { ferryFlight = P2FerryRidePatch.IsInFlight(); } catch { ferryFlight = false; }
                if (inflight || ferryFlight)
                {
                    PlayerController target = null;
                    try
                    {
                        if (inflight) target = P2FastTravelStatuePatch.ResolveTripTarget();
                        else target = P2FerryRidePatch.ResolveTripTarget();
                    }
                    catch { target = null; }
                    if (ReferenceEquals(target, null))
                    {
                        // Never fullscreen: suppress vanilla even with no target yet.
                        // The trip still completes; this leg just runs without fade.
                        try { Debug.Log("[YonderMultiplayerMod] teleport fade suppressed (no trip target, vanilla skipped)"); } catch { }
                        return true;
                    }
                    try { RouteFade(target, col, speed); } catch { }
                    // Always skip vanilla on teleport path, even if no camera is
                    // alive this exact frame (Tick rebinds when it appears).
                    return true;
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
                try { if (P2FerryRidePatch.IsInFlight()) return true; } catch { }
                PlayerController d = null;
                try { if (DrownerGate(out d) && !ReferenceEquals(d, null)) return true; } catch { }
                // State, not flags: if our overlay is mid-fade, holds must wait for it
                // regardless of how flags evolved (races, bypass paths, early Clear).
                // Mirrors vanilla semantics (its fade-out tail also outlives the trip).
                // Includes queued chains so Hold never sees a false gap between fades.
                try { if (!ReferenceEquals(s_p1, null) && (s_p1.timer > 0f || s_p1.hasPending)) return true; } catch { }
                try { if (!ReferenceEquals(s_p2, null) && (s_p2.timer > 0f || s_p2.hasPending)) return true; } catch { }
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

    // Route BOTH SetScreenFader overloads used across the game. Statue-teleport
    // calls (s_teleportInFlight) are always diverted to the traveler viewport and
    // vanilla is always skipped (never fullscreen); everything else runs vanilla.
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
