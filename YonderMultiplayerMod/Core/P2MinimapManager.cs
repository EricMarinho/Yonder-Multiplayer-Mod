using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace YonderMultiplayerMod.Core
{
    /// <summary>
    /// Per-player minimaps (P1 + P2 separated). Vanilla has 1 miniMapCamera + 1 RTT
    /// centered on PlayerController.instance (P1), and MapLocation culls icons >150u
    /// from instance — so a far P2 dot freezes/leaves the map.
    /// This manager clones a P2 minimap camera + RTT + standalone HUD texture
    /// (same pattern as P2ToolHUDManager clones), centers it on PlayerRegistry.P2,
    /// and keeps map icons ticking near either player via instance-swap cull fix.
    /// Vanilla P1 element is re-anchored to the P1 viewport while split; everything
    /// is restored when P2 leaves.
    /// Per-camera anchor swap (MinimapRenderSwap, below): vanilla UpdateMapPos bakes
    /// ONE shared state per tick (miniMapNorthT, quest pointer/mark/line, gMapPos
    /// shader anchor — always from P1), which both RTTs would inherit, making P2's
    /// map background scroll with P1. The swap re-applies those objects per camera
    /// in OnPreCull from each camera's owner and restores the P1 baseline in
    /// OnPostRender, so main view / full map never see P2 values. Pre-cull (not
    /// pre-render) is required: culling snapshots LineRenderer geometry, so a
    /// position write in OnPreRender is too late to be visible. The quest
    /// mark spin is intentionally NOT replicated (vanilla tick owns the animation;
    /// replicating it per camera would multiply its speed).
    /// net35 Unity 5.6 CLR2 — try/catch + ReferenceEquals em tudo.
    /// </summary>
    public class P2MinimapManager : MonoBehaviour
    {
        private static P2MinimapManager _instance;
        public static P2MinimapManager Instance { get { return _instance; } }

        private static bool _patched = false;
        private static readonly object _lock = new object();
        private static FieldInfo _instanceField = null;

        private Camera _p2MiniCam = null;
        private GameObject _p2MiniCamGO = null;
        private RenderTexture _p2RTT = null;
        private UIElement_Texture _p2MapCtrl = null;
        private Rect _p2TargetRect = new Rect(0f, 0f, 64f, 64f);
        private bool _p2RectInit = false;
        private bool _vanillaReanchored = false;

        private static PlayerController _cullSaved = null;
        private static bool _cullSwapped = false;
        private const float CullDist = 150f;

        private static FieldInfo _trailField = null;
        private static TrailRenderer _cachedTrailP1 = null;
        private static TrailRenderer _cachedTrailP2 = null;
        private static float _nextTrailResolve = 0f;

        public static void EnsureCreated()
        {
            try
            {
                if (!ReferenceEquals(_instance, null)) return;
                GameObject go = new GameObject("P2MinimapManager");
                try { GameObject.DontDestroyOnLoad(go); } catch { }
                _instance = go.AddComponent<P2MinimapManager>();
            }
            catch { }
        }

        public static void EnsurePatched()
        {
            try
            {
                lock (_lock)
                {
                    if (_patched) return;
                    try { _instanceField = typeof(PlayerController).GetField("instance", BindingFlags.Static | BindingFlags.Public); } catch { _instanceField = null; }
                    Harmony harmony = new Harmony("com.seuusuario.yondermultiplayer.p2minimap");
                    try { PatchCoordinator.EnsureAssemblyPatched(harmony); }
                    catch (Exception ex)
                    {
                        try { Debug.Log("[YonderMultiplayerMod] P2MinimapPatch PatchAll failed: " + ex.GetType().Name + ": " + ex.Message); } catch { }
                        try { PatchCoordinator.EnsureAssemblyPatched(harmony); } catch { }
                    }
                    _patched = true;
                    try { Debug.Log("[YonderMultiplayerMod] P2MinimapManager Harmony patches applied"); } catch { }
                }
            }
            catch { }
        }

        internal static bool IsDualEnabled()
        {
            try { return CoopConfig.DualMinimap; } catch { return true; }
        }

        internal static bool IsSplitMinimap()
        {
            try
            {
                if (!IsDualEnabled()) return false;
                if (!PlayerRegistry.IsP2Active) return false;
                if (SplitScreen.IsCinematicNow()) return false;
                return true;
            }
            catch { return false; }
        }

        private void Update()
        {
            try
            {
                if (!IsSplitMinimap())
                {
                    try { TeardownP2(); } catch { }
                    return;
                }
                if (ReferenceEquals(SceneController.instance, null)) return;
                if (ReferenceEquals(SceneController.instance.miniMapCamera, null)) return;
                try { EnsureP2Camera(); } catch { }
                try { EnsureP2RTT(); } catch { }
                try { UpdateP2CameraPos(); } catch { }
                try { EnsureP2HUD(); } catch { }
                try { ReanchorVanillaForP1(); } catch { }
                try { EnsureP1Swap(); } catch { }
                try { TickP2HUD(); } catch { }
                try { SyncP2SelectedQuest(); } catch { }
            }
            catch { }
        }

        private static void SyncP2SelectedQuest()
        {
            // Shared quest log, shared selection: P2.selectedQuest is only a
            // snapshot from join time (ShareQuestLog). Whenever P1 (re)tracks
            // through its own journal while P2 is around, P2's copy goes stale
            // and the P2 badge diverges (pointer shown while P1 hides it).
            // Opening the map re-syncs, which is why it "fixes itself".
            // Steady-state sync P1->P2 here; never during a P2 menu/compass
            // session (menu writes on the owner mid-session, flushed to P1 at
            // close by the existing write-back).
            try
            {
                if (!PlayerRegistry.IsP2Active) return;
                try { if (P2MapPatch.IsMapSessionAlive()) return; } catch { }
                try { if (P2CompassPatch.IsCompassActive()) return; } catch { }
                PlayerController p1 = null;
                PlayerController p2 = null;
                try { p1 = PlayerRegistry.P1; } catch { p1 = null; }
                try { p2 = PlayerRegistry.P2; } catch { p2 = null; }
                if (ReferenceEquals(p1, null) || ReferenceEquals(p2, null)) return;
                if (ReferenceEquals(p1, p2)) return;
                Quest want = null;
                Quest cur = null;
                try { want = p1.selectedQuest; } catch { return; }
                try { cur = p2.selectedQuest; } catch { return; }
                if (ReferenceEquals(want, cur)) return;
                try { p2.selectedQuest = want; } catch { return; }
                try { Debug.Log("[YonderMultiplayerMod] P2 selectedQuest synced to P1"); } catch { }
            }
            catch { }
        }

        private void EnsureP2Camera()
        {
            try
            {
                if (!ReferenceEquals(_p2MiniCam, null) && !ReferenceEquals(_p2MiniCamGO, null)) return;
                Camera src = null;
                try { src = SceneController.instance.miniMapCamera; } catch { src = null; }
                if (ReferenceEquals(src, null)) return;
                try
                {
                    if (!ReferenceEquals(_p2MiniCamGO, null)) { try { UnityEngine.Object.Destroy(_p2MiniCamGO); } catch { } }
                }
                catch { }
                _p2MiniCam = null;
                _p2MiniCamGO = null;
                GameObject go = new GameObject("P2MiniMapCamera");
                try { GameObject.DontDestroyOnLoad(go); } catch { }
                Camera cam = null;
                try { cam = go.AddComponent<Camera>(); } catch { cam = null; }
                if (ReferenceEquals(cam, null)) { try { UnityEngine.Object.Destroy(go); } catch { } return; }
                try { cam.cullingMask = src.cullingMask; } catch { }
                try { cam.clearFlags = src.clearFlags; } catch { }
                try { cam.backgroundColor = src.backgroundColor; } catch { }
                try { cam.nearClipPlane = src.nearClipPlane; } catch { }
                try { cam.farClipPlane = src.farClipPlane; } catch { }
                try { cam.orthographic = src.orthographic; } catch { }
                try { if (src.orthographic) cam.orthographicSize = src.orthographicSize; } catch { }
                try { cam.fieldOfView = src.fieldOfView; } catch { }
                try { cam.depth = src.depth; } catch { }
                try { cam.renderingPath = src.renderingPath; } catch { }
                try { cam.useOcclusionCulling = src.useOcclusionCulling; } catch { }
                try { cam.allowHDR = src.allowHDR; } catch { }
                try { cam.rect = new Rect(0f, 0f, 1f, 1f); } catch { }
                try { cam.enabled = src.enabled; } catch { cam.enabled = true; }
                try { go.transform.position = src.transform.position; } catch { }
                try { go.transform.rotation = src.transform.rotation; } catch { }
                _p2MiniCamGO = go;
                _p2MiniCam = cam;
                try
                {
                    MinimapRenderSwap swap = go.GetComponent<MinimapRenderSwap>();
                    if (ReferenceEquals(swap, null)) swap = go.AddComponent<MinimapRenderSwap>();
                    if (!ReferenceEquals(swap, null)) swap.isP2 = true;
                    try { Debug.Log("[YonderMultiplayerMod] MinimapRenderSwap attached to P2 minimap camera"); } catch { }
                }
                catch { }
                try { Debug.Log("[YonderMultiplayerMod] P2 minimap camera created"); } catch { }
            }
            catch { }
        }

        private void EnsureP2RTT()
        {
            try
            {
                if (ReferenceEquals(_p2MiniCam, null)) return;
                int want = 0;
                try { want = Mathf.FloorToInt(UIMenu_InGameHUD.GetMiniMapPixelSize()); } catch { want = 0; }
                if (want <= 0) want = 190;
                bool rebuild = false;
                try
                {
                    if (ReferenceEquals(_p2RTT, null)) rebuild = true;
                    else if (_p2RTT.width != want) rebuild = true;
                    else if (ReferenceEquals(_p2MiniCam.targetTexture, null)) rebuild = true;
                    else if (!ReferenceEquals(_p2MiniCam.targetTexture, _p2RTT)) rebuild = true;
                }
                catch { rebuild = true; }
                if (!rebuild) return;
                try
                {
                    if (!ReferenceEquals(_p2RTT, null))
                    {
                        try { _p2MiniCam.targetTexture = null; } catch { }
                        try { _p2RTT.Release(); } catch { }
                        try { UnityEngine.Object.Destroy(_p2RTT); } catch { }
                        _p2RTT = null;
                    }
                }
                catch { _p2RTT = null; }
                RenderTexture rt = null;
                try { rt = new RenderTexture(want, want, 16, RenderTextureFormat.ARGB32); } catch { rt = null; }
                if (ReferenceEquals(rt, null)) return;
                try { rt.Create(); } catch { }
                try { _p2MiniCam.targetTexture = rt; } catch { }
                _p2RTT = rt;
                try
                {
                    if (!ReferenceEquals(_p2MapCtrl, null)) _p2MapCtrl.SetTexture(_p2RTT);
                }
                catch { }
                try { Debug.Log("[YonderMultiplayerMod] P2 minimap RTT created size=" + want); } catch { }
            }
            catch { }
        }

        private void UpdateP2CameraPos()
        {
            try
            {
                if (ReferenceEquals(_p2MiniCam, null)) return;
                PlayerController p2 = null;
                try { p2 = PlayerRegistry.P2; } catch { p2 = null; }
                if (ReferenceEquals(p2, null)) return;
                Vector3 p2pos;
                try { p2pos = p2.transform.position; } catch { return; }
                p2pos.y = 0f;
                Vector3 fwd = Vector3.zero;
                bool hasFwd = false;
                try
                {
                    Camera p2view = SplitScreen.GetP2Camera();
                    if (!ReferenceEquals(p2view, null) && !ReferenceEquals(p2view.transform, null))
                    {
                        fwd = p2view.transform.forward;
                        hasFwd = true;
                    }
                }
                catch { hasFwd = false; }
                if (!hasFwd)
                {
                    try
                    {
                        if (!ReferenceEquals(SceneController.instance.gameCamera, null))
                        {
                            fwd = SceneController.instance.gameCamera.transform.forward;
                            hasFwd = true;
                        }
                    }
                    catch { hasFwd = false; }
                }
                if (!hasFwd) fwd = new Vector3(0f, 0f, 1f);
                fwd.y = 0f;
                try
                {
                    if (fwd.sqrMagnitude < 1e-4f) fwd = new Vector3(0f, 0f, 1f);
                    else fwd.Normalize();
                }
                catch { fwd = new Vector3(0f, 0f, 1f); }
                Vector3 campos;
                try { campos = p2pos + new Vector3(0f, 300f, 0f) - fwd * 200f; } catch { return; }
                try { _p2MiniCam.transform.position = campos; } catch { }
                try { _p2MiniCam.transform.LookAt(p2pos, fwd); } catch { }
                // Mirror vanilla render flag (TransitionInMap/DestroyMenu toggle it).
                try
                {
                    bool want = false;
                    try { want = SceneController.instance.miniMapCamera.enabled; } catch { want = true; }
                    if (_p2MiniCam.enabled != want) _p2MiniCam.enabled = want;
                }
                catch { }
            }
            catch { }
        }

        private static float SafeScaler()
        {
            try
            {
                float s = Helpers.aspectRatioScaler;
                if (float.IsNaN(s) || float.IsInfinity(s) || s < 0.1f) s = 1f;
                return s;
            }
            catch { return 1f; }
        }

        private static float ReadTimeHeight()
        {
            try
            {
                UIMenu_InGameHUD hud = null;
                try { hud = GameController.instance.menuInGameHUD; } catch { hud = null; }
                if (!ReferenceEquals(hud, null))
                {
                    FieldInfo f = typeof(UIMenu_InGameHUD).GetField("timeHeight", BindingFlags.NonPublic | BindingFlags.Instance);
                    if (!ReferenceEquals(f, null))
                    {
                        object v = f.GetValue(hud);
                        if (v is float) return (float)v;
                    }
                }
            }
            catch { }
            return 40f;
        }

        internal static Rect ComputeBaseRect()
        {
            try
            {
                float s = SafeScaler();
                int baseDim = 190;
                try { baseDim = UIMenu_InGameHUD.GetMiniMapBaseDim(); } catch { baseDim = 190; }
                float size = (float)baseDim * s;
                float pad = 8f * s;
                float extra = 15f * s;
                float timeH = ReadTimeHeight() * s;
                float x = 0f;
                float yMax = 720f;
                try { x = Helpers.safeScreenRect.x; } catch { x = 0f; }
                try { yMax = Helpers.safeScreenRect.yMax; } catch { yMax = 720f; }
                if (float.IsNaN(x) || float.IsInfinity(x)) x = 0f;
                if (float.IsNaN(yMax) || float.IsInfinity(yMax)) yMax = 720f;
                return new Rect(x + pad + extra, yMax - pad * 2f - size - timeH, size, size);
            }
            catch { return new Rect(20f, 400f, 190f, 190f); }
        }

        internal static Rect ComputeP1Rect(Rect baseRect)
        {
            try
            {
                bool vertical = true;
                try { vertical = CoopConfig.SplitVertical; } catch { vertical = true; }
                if (!vertical) return baseRect;
                float halfH = 0f;
                try { halfH = Helpers.screenRect.height * 0.5f; } catch { halfH = 0f; }
                if (float.IsNaN(halfH) || float.IsInfinity(halfH)) return baseRect;
                Rect r = baseRect;
                r.y -= halfH;
                return r;
            }
            catch { return baseRect; }
        }

        internal static Rect ComputeP2Rect(Rect baseRect)
        {
            try
            {
                bool vertical = true;
                try { vertical = CoopConfig.SplitVertical; } catch { vertical = true; }
                if (vertical) return baseRect;
                float halfW = 0f;
                try { halfW = Helpers.screenRect.width * 0.5f; } catch { halfW = 0f; }
                if (float.IsNaN(halfW) || float.IsInfinity(halfW)) return baseRect;
                Rect r = baseRect;
                r.x += halfW;
                try
                {
                    float maxX = Helpers.screenRect.xMax - r.width;
                    if (!float.IsNaN(maxX) && !float.IsInfinity(maxX) && r.x > maxX) r.x = maxX;
                }
                catch { }
                return r;
            }
            catch { return baseRect; }
        }

        private void EnsureP2HUD()
        {
            try
            {
                Rect baseRect;
                try { baseRect = ComputeBaseRect(); } catch { baseRect = new Rect(20f, 400f, 190f, 190f); }
                Rect want;
                try { want = ComputeP2Rect(baseRect); } catch { want = baseRect; }
                // Scene reload destroys the element GO (ours is not DontDestroyOnLoad): recreate.
                try
                {
                    if (!ReferenceEquals(_p2MapCtrl, null) && ReferenceEquals(_p2MapCtrl.go, null))
                    {
                        _p2MapCtrl = null;
                        _p2RectInit = false;
                    }
                }
                catch { try { _p2MapCtrl = null; _p2RectInit = false; } catch { } }
                if (ReferenceEquals(_p2MapCtrl, null))
                {
                    try { UIElement_Texture.Create(ref _p2MapCtrl, null, null, true); } catch { _p2MapCtrl = null; }
                    if (ReferenceEquals(_p2MapCtrl, null)) return;
                    Rect start = want;
                    try
                    {
                        start.center = want.center;
                        start.y += want.height * 2f;
                    }
                    catch { start = want; }
                    try { _p2MapCtrl.InitMe(start, want, 0f); } catch { }
                    try { _p2MapCtrl.SetSorting(Sprite.DrawQueue.DPG1_CONTENT1); } catch { }
                    try { _p2MapCtrl.SetHidden(false); } catch { }
                    try { _p2MapCtrl.SetTexture(_p2RTT); } catch { }
                    try { _p2TargetRect = want; } catch { }
                    try { _p2RectInit = true; } catch { }
                    try
                    {
                        if (!ReferenceEquals(MapController.instance, null)) MapController.instance.ForceMapLocationTick();
                    }
                    catch { }
                    return;
                }
                if (!_p2RectInit)
                {
                    try { _p2TargetRect = want; _p2RectInit = true; } catch { }
                }
                else
                {
                    bool moved = false;
                    try { moved = Math.Abs(_p2TargetRect.x - want.x) > 1f || Math.Abs(_p2TargetRect.y - want.y) > 1f || Math.Abs(_p2TargetRect.width - want.width) > 1f; } catch { moved = false; }
                    if (moved)
                    {
                        // Preserve the slide-in offset (want.y + height*2, see creation
                        // above). Setting startRect == want kills the show/hide slide
                        // and leaves the map snapped on-screen across split toggles.
                        Rect newStart = want;
                        try { newStart.center = want.center; newStart.y += want.height * 2f; } catch { newStart = want; }
                        try { _p2MapCtrl.UpdateRectBasis(want); } catch { }
                        try { _p2MapCtrl.startRect = newStart; } catch { }
                        try { _p2MapCtrl.targetRect = want; } catch { }
                        try { _p2TargetRect = want; } catch { }
                    }
                }
                try
                {
                    Texture cur = null;
                    try { cur = _p2MapCtrl.GetTexture(); } catch { cur = null; }
                    if (!ReferenceEquals(_p2RTT, null) && !ReferenceEquals(cur, _p2RTT)) _p2MapCtrl.SetTexture(_p2RTT);
                }
                catch { }
            }
            catch { }
        }

        private static UIElement_Texture GetVanillaMapCtrl()
        {
            try
            {
                UIMenu_InGameHUD hud = null;
                try { hud = GameController.instance.menuInGameHUD; } catch { hud = null; }
                if (ReferenceEquals(hud, null)) return null;
                FieldInfo f = null;
                try { f = typeof(UIMenu_InGameHUD).GetField("mMapTextureCtrl", BindingFlags.NonPublic | BindingFlags.Instance); } catch { f = null; }
                if (ReferenceEquals(f, null)) return null;
                object v = null;
                try { v = f.GetValue(hud); } catch { v = null; }
                return v as UIElement_Texture;
            }
            catch { return null; }
        }

        private void ReanchorVanillaForP1()
        {
            try
            {
                UIElement_Texture ctrl = null;
                try { ctrl = GetVanillaMapCtrl(); } catch { ctrl = null; }
                if (ReferenceEquals(ctrl, null)) return;
                Rect baseRect;
                try { baseRect = ComputeBaseRect(); } catch { return; }
                Rect want;
                try { want = ComputeP1Rect(baseRect); } catch { want = baseRect; }
                bool same = false;
                try
                {
                    Rect cur = ctrl.targetRect;
                    same = Math.Abs(cur.x - want.x) <= 1f && Math.Abs(cur.y - want.y) <= 1f && Math.Abs(cur.width - want.width) <= 1f;
                }
                catch { same = false; }
                if (!same)
                {
                    // Preserve vanilla off-screen delta so pause/map hide keeps
                    // working after a split toggle (start == want would pin it
                    // on-screen).
                    Rect oldTarget = want;
                    Rect oldStart = want;
                    try { oldTarget = ctrl.targetRect; } catch { }
                    try { oldStart = ctrl.startRect; } catch { }
                    Vector2 delta = Vector2.zero;
                    bool valid = false;
                    try
                    {
                        delta = oldStart.center - oldTarget.center;
                        if (delta.sqrMagnitude >= 1f) valid = true;
                    }
                    catch { valid = false; }
                    Rect newStart = want;
                    if (valid)
                    {
                        try { newStart.center = want.center + delta; } catch { }
                    }
                    try { ctrl.UpdateRectBasis(want); } catch { }
                    try { ctrl.startRect = newStart; } catch { }
                    try { ctrl.targetRect = want; } catch { }
                }
                try { _vanillaReanchored = true; } catch { }
            }
            catch { }
        }

        private void EnsureP1Swap()
        {
            // Guarantees the P1 camera also bakes P1-anchored state even if the
            // vanilla tick was skipped this frame. Vanilla-identical math.
            try
            {
                if (ReferenceEquals(SceneController.instance, null)) return;
                Camera p1cam = null;
                try { p1cam = SceneController.instance.miniMapCamera; } catch { p1cam = null; }
                if (ReferenceEquals(p1cam, null)) return;
                if (ReferenceEquals(p1cam.gameObject, _p2MiniCamGO)) return;
                MinimapRenderSwap swap = null;
                try { swap = p1cam.gameObject.GetComponent<MinimapRenderSwap>(); } catch { swap = null; }
                if (ReferenceEquals(swap, null))
                {
                    try { swap = p1cam.gameObject.AddComponent<MinimapRenderSwap>(); } catch { swap = null; }
                    if (!ReferenceEquals(swap, null))
                    {
                        try { Debug.Log("[YonderMultiplayerMod] MinimapRenderSwap attached to P1 minimap camera"); } catch { }
                    }
                }
                if (!ReferenceEquals(swap, null))
                {
                    try { swap.isP2 = false; } catch { }
                }
            }
            catch { }
        }

        private static void RemoveP1Swap()
        {
            try
            {
                if (ReferenceEquals(SceneController.instance, null)) return;
                Camera p1cam = null;
                try { p1cam = SceneController.instance.miniMapCamera; } catch { p1cam = null; }
                if (ReferenceEquals(p1cam, null)) return;
                MinimapRenderSwap swap = null;
                try { swap = p1cam.gameObject.GetComponent<MinimapRenderSwap>(); } catch { swap = null; }
                if (!ReferenceEquals(swap, null)) { try { UnityEngine.Object.Destroy(swap); } catch { } }
            }
            catch { }
        }

        private void TickP2HUD()
        {
            try
            {
                if (ReferenceEquals(_p2MapCtrl, null)) return;
                bool show = false;
                try
                {
                    UIMenu_InGameHUD hud = GameController.instance.menuInGameHUD;
                    if (!ReferenceEquals(hud, null) && hud.IsMenuActive() && hud.IsMapHudActive()) show = true;
                }
                catch { show = false; }
                try
                {
                    bool vis = false;
                    try { vis = _p2MapCtrl.IsVisible(); } catch { vis = false; }
                    if (show && !vis)
                    {
                        try { _p2MapCtrl.TransitionIn(); } catch { }
                        try { _p2MapCtrl.SetHidden(false); } catch { }
                        try
                        {
                            if (!ReferenceEquals(MapController.instance, null)) MapController.instance.ForceMapLocationTick();
                        }
                        catch { }
                    }
                    else if (!show && vis)
                    {
                        int st = -1;
                        try { st = (int)_p2MapCtrl.transitionState; } catch { st = -1; }
                        if (st != 1) { try { _p2MapCtrl.TransitionOut(); } catch { } }
                    }
                }
                catch { }
                try { _p2MapCtrl.TickMe(); } catch { }
            }
            catch { }
        }

        private void TeardownP2()
        {
            try
            {
                bool any = false;
                try { any = !ReferenceEquals(_p2MiniCam, null) || !ReferenceEquals(_p2MiniCamGO, null) || !ReferenceEquals(_p2RTT, null) || !ReferenceEquals(_p2MapCtrl, null) || _vanillaReanchored; } catch { any = false; }
                if (!any) return;
                try
                {
                    if (!ReferenceEquals(_p2MapCtrl, null))
                    {
                        bool vis = false;
                        try { vis = _p2MapCtrl.IsVisible(); } catch { vis = false; }
                        if (vis)
                        {
                            try { _p2MapCtrl.TransitionOut(); } catch { }
                            try { _p2MapCtrl.TickMe(); } catch { }
                        }
                    }
                }
                catch { }
                bool hideOnly = false;
                try { hideOnly = PlayerRegistry.IsP2Active; } catch { hideOnly = false; }
                // Cinematic / menu: keep objects, just hide cam + P2 HUD. Real despawn: full release.
                if (hideOnly)
                {
                    try
                    {
                        if (!ReferenceEquals(_p2MiniCam, null) && !ReferenceEquals(SceneController.instance, null) && !ReferenceEquals(SceneController.instance.miniMapCamera, null))
                        {
                            try { _p2MiniCam.enabled = false; } catch { }
                        }
                    }
                    catch { }
                    try
                    {
                        if (!ReferenceEquals(_p2MapCtrl, null))
                        {
                            bool vis = false;
                            try { vis = _p2MapCtrl.IsVisible(); } catch { vis = false; }
                            if (vis) { try { _p2MapCtrl.TransitionOut(); } catch { } }
                            try { _p2MapCtrl.TickMe(); } catch { }
                        }
                    }
                    catch { }
                    return;
                }
                try
                {
                    if (!ReferenceEquals(_p2MiniCam, null)) { try { _p2MiniCam.targetTexture = null; } catch { } try { _p2MiniCam.enabled = false; } catch { } }
                }
                catch { }
                try
                {
                    if (!ReferenceEquals(_p2RTT, null))
                    {
                        try { _p2RTT.Release(); } catch { }
                        try { UnityEngine.Object.Destroy(_p2RTT); } catch { }
                    }
                }
                catch { }
                try { _p2RTT = null; } catch { }
                try
                {
                    if (!ReferenceEquals(_p2MiniCamGO, null)) { try { UnityEngine.Object.Destroy(_p2MiniCamGO); } catch { } }
                }
                catch { }
                try { _p2MiniCamGO = null; _p2MiniCam = null; } catch { }
                try
                {
                    if (!ReferenceEquals(_p2MapCtrl, null)) { try { _p2MapCtrl.RemoveMe(); } catch { } }
                }
                catch { }
                try { _p2MapCtrl = null; _p2RectInit = false; } catch { }
                try { RemoveP1Swap(); } catch { }
                try
                {
                    if (_vanillaReanchored)
                    {
                        UIElement_Texture ctrl = null;
                        try { ctrl = GetVanillaMapCtrl(); } catch { ctrl = null; }
                        if (!ReferenceEquals(ctrl, null))
                        {
                            Rect b;
                            try { b = ComputeBaseRect(); } catch { b = new Rect(); }
                            try { ctrl.UpdateRectBasis(b); } catch { }
                            try { ctrl.startRect = b; } catch { }
                            try { ctrl.targetRect = b; } catch { }
                        }
                        _vanillaReanchored = false;
                    }
                }
                catch { try { _vanillaReanchored = false; } catch { } }
            }
            catch { }
        }

        // ---------- owner-only movement trails (one ribbon per minimap) ----------

        internal static void GetOwnerTrails(out TrailRenderer t1, out TrailRenderer t2)
        {
            t1 = null;
            t2 = null;
            try
            {
                float now = 0f;
                try { now = Time.realtimeSinceStartup; } catch { try { now = Time.time; } catch { now = 0f; } }
                bool need = false;
                try
                {
                    if (ReferenceEquals(_cachedTrailP1, null) && ReferenceEquals(_cachedTrailP2, null)) need = true;
                    else if (now >= _nextTrailResolve) need = true;
                    else
                    {
                        try { if (!ReferenceEquals(_cachedTrailP1, null) && ReferenceEquals(_cachedTrailP1.gameObject, null)) need = true; } catch { need = true; }
                        try { if (!need && !ReferenceEquals(_cachedTrailP2, null) && ReferenceEquals(_cachedTrailP2.gameObject, null)) need = true; } catch { need = true; }
                    }
                }
                catch { need = true; }
                if (need)
                {
                    try { ResolveOwnerTrails(); } catch { }
                    try { _nextTrailResolve = now + 2f; } catch { }
                }
                try { t1 = _cachedTrailP1; } catch { t1 = null; }
                try { t2 = _cachedTrailP2; } catch { t2 = null; }
            }
            catch { }
        }

        private static void ResolveOwnerTrails()
        {
            try
            {
                try { _cachedTrailP1 = null; _cachedTrailP2 = null; } catch { }
                if (!PlayerRegistry.IsP2Active) return;
                PlayerController p1 = null;
                PlayerController p2 = null;
                try { p1 = PlayerRegistry.P1; } catch { p1 = null; }
                try { p2 = PlayerRegistry.P2; } catch { p2 = null; }
                if (ReferenceEquals(p1, null) || ReferenceEquals(p2, null)) return;
                if (ReferenceEquals(p1, p2)) return;
                Vector3 p1pos;
                Vector3 p2pos;
                try { p1pos = p1.transform.position; } catch { return; }
                try { p2pos = p2.transform.position; } catch { return; }
                if (ReferenceEquals(_trailField, null))
                {
                    try { _trailField = typeof(MapLocation).GetField("playerTrail", BindingFlags.NonPublic | BindingFlags.Instance); } catch { _trailField = null; }
                }
                if (ReferenceEquals(_trailField, null)) return;
                MapLocation[] all = null;
                try { all = UnityEngine.Object.FindObjectsOfType(typeof(MapLocation)) as MapLocation[]; } catch { all = null; }
                if (ReferenceEquals(all, null)) return;
                float best1 = float.MaxValue;
                float best2 = float.MaxValue;
                for (int i = 0; i < all.Length; i++)
                {
                    MapLocation ml = null;
                    try { ml = all[i]; } catch { continue; }
                    if (ReferenceEquals(ml, null)) continue;
                    bool isPlayer = false;
                    try { isPlayer = ml.mapIconType == MapLocation.MapIconType.PLAYER; } catch { continue; }
                    if (!isPlayer) continue;
                    Vector3 ip;
                    try { ip = ml.transform.position; } catch { continue; }
                    TrailRenderer tr = null;
                    try { tr = _trailField.GetValue(ml) as TrailRenderer; } catch { tr = null; }
                    if (ReferenceEquals(tr, null)) continue;
                    float d1 = 0f;
                    float d2 = 0f;
                    try { d1 = (ip - p1pos).sqrMagnitude; } catch { continue; }
                    try { d2 = (ip - p2pos).sqrMagnitude; } catch { continue; }
                    try
                    {
                        if (d1 <= d2)
                        {
                            if (d1 < best1) { best1 = d1; _cachedTrailP1 = tr; }
                        }
                        else
                        {
                            if (d2 < best2) { best2 = d2; _cachedTrailP2 = tr; }
                        }
                    }
                    catch { }
                }
            }
            catch { }
        }

        // ---------- 150u cull fix: icons tick near EITHER player ----------

        private static FieldInfo CullInstanceField()
        {
            try
            {
                if (ReferenceEquals(_instanceField, null))
                {
                    try { _instanceField = typeof(PlayerController).GetField("instance", BindingFlags.Static | BindingFlags.Public); } catch { _instanceField = null; }
                }
                return _instanceField;
            }
            catch { return null; }
        }

        private static Vector3 CullIconPos(MapLocation loc)
        {
            try
            {
                Quest q = null;
                try { q = loc.GetSelectableQuest(); } catch { q = null; }
                if (!ReferenceEquals(q, null))
                {
                    try
                    {
                        Quest.QuestPositionInfo info = q.GetQuestPosInfo();
                        if (!ReferenceEquals(info, null)) return info.pos;
                    }
                    catch { }
                }
            }
            catch { }
            try { return loc.GetMapPos(); } catch { }
            try
            {
                if (!ReferenceEquals(loc, null) && !ReferenceEquals(loc.transform, null)) return loc.transform.position;
            }
            catch { }
            return Vector3.zero;
        }

        private static bool TrySwapInstance(PlayerController target)
        {
            try
            {
                if (ReferenceEquals(target, null)) return false;
                FieldInfo f = null;
                try { f = CullInstanceField(); } catch { f = null; }
                if (ReferenceEquals(f, null)) return false;
                PlayerController cur = null;
                try { cur = (PlayerController)f.GetValue(null); } catch { cur = null; }
                if (ReferenceEquals(cur, target)) return false;
                try { _cullSaved = cur; } catch { }
                try { f.SetValue(null, target); } catch { return false; }
                try { _cullSwapped = true; } catch { }
                return true;
            }
            catch { return false; }
        }

        internal static void CullPrefix(MapLocation __instance)
        {
            try
            {
                try { _cullSwapped = false; _cullSaved = null; } catch { }
                if (!IsDualEnabled()) return;
                if (!PlayerRegistry.IsP2Active) return;
                if (ReferenceEquals(__instance, null)) return;
                try { if (P2MapPatch.IsMapSessionAlive()) return; } catch { }
                try { if (P2CompassPatch.IsCompassActive()) return; } catch { }
                try
                {
                    if (ReferenceEquals(SceneController.instance, null)) return;
                    if (!SceneController.instance.IsMiniMapMode) return;
                }
                catch { return; }
                PlayerController p1 = null;
                PlayerController p2 = null;
                try { p1 = PlayerRegistry.P1; } catch { p1 = null; }
                try { p2 = PlayerRegistry.P2; } catch { p2 = null; }
                if (ReferenceEquals(p1, null) || ReferenceEquals(p2, null)) return;
                if (ReferenceEquals(p1, p2)) return;
                Vector3 iconPos;
                try { iconPos = CullIconPos(__instance); } catch { return; }
                iconPos.y = 0f;
                Vector3 p1pos;
                Vector3 p2pos;
                try { p1pos = p1.transform.position; } catch { return; }
                try { p2pos = p2.transform.position; } catch { return; }
                p1pos.y = 0f;
                p2pos.y = 0f;
                float d1 = 0f;
                float d2 = 0f;
                try { d1 = (iconPos - p1pos).magnitude; } catch { return; }
                try { d2 = (iconPos - p2pos).magnitude; } catch { return; }
                bool isPlayer = false;
                try { isPlayer = __instance.mapIconType == MapLocation.MapIconType.PLAYER; } catch { isPlayer = false; }
                if (isPlayer)
                {
                    // Tick each PLAYER dot against its nearest owner so neither culls.
                    try
                    {
                        if (d2 + 1f < d1) TrySwapInstance(p2);
                    }
                    catch { }
                    return;
                }
                try
                {
                    if (d1 <= CullDist) return;
                    if (d2 <= CullDist) TrySwapInstance(p2);
                }
                catch { }
            }
            catch { }
        }

        internal static void CullPostfix()
        {
            try
            {
                bool swapped = false;
                try { swapped = _cullSwapped; } catch { swapped = false; }
                if (!swapped) return;
                try { _cullSwapped = false; } catch { }
                try
                {
                    FieldInfo f = CullInstanceField();
                    if (!ReferenceEquals(f, null) && !ReferenceEquals(_cullSaved, null))
                    {
                        try { f.SetValue(null, _cullSaved); } catch { }
                    }
                }
                catch { }
                try { _cullSaved = null; } catch { }
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(MapLocation), "OnUpdate")]
    internal static class Patch_MapLocation_OnUpdate_DualMinimap
    {
        static void Prefix(MapLocation __instance)
        {
            try { P2MinimapManager.CullPrefix(__instance); } catch { }
        }
        static void Postfix()
        {
            try { P2MinimapManager.CullPostfix(); } catch { }
        }
    }

    /// <summary>
    /// Per-camera minimap anchor swap. Attached to the P1 minimap camera
    /// (isP2=false) and the P2 clone (isP2=true). OnPreCull re-applies the
    /// shared map state (north marker, quest pointer/mark/line, gMapPos,
    /// bLookAtCamDir icon billboards) from this camera's owner; OnPostRender restores the P1 baseline so the
    /// main view, full map and later systems never observe P2 values.
    /// Pre-cull (not pre-render) is required: culling snapshots LineRenderer
    /// geometry, so a position write in OnPreRender is too late to be visible.
    /// Math mirrors MapController.UpdateMapPos exactly, except the quest-mark
    /// spin (cumulative *= rotation — replicating it per camera would speed up
    /// the animation; the vanilla tick remains its sole driver).
    /// </summary>
    internal class MinimapRenderSwap : MonoBehaviour
    {
        internal bool isP2 = false;

        private Vector3 _questPos = Vector3.zero;

        private bool _hasSaved = false;
        private Vector3 _savedNorthPos;
        private Vector3 _savedPtrPos;
        private Vector3 _savedPtrScale;
        private bool _savedPtrActive;
        private Vector3 _savedMarkPos;
        private Vector3 _savedMarkScale;
        private bool _savedMarkActive;
        private Vector3 _savedLine0;
        private Vector3 _savedLine1;
        private bool _savedLineActive;
        private Vector4 _savedMapPos;

        // Owner-only trails: each minimap renders just its owner's ribbon.
        // Same symmetric save/set/restore pattern as the north/pointer swap,
        // so the steady state is always both-enabled.
        private bool _hasTrailSaved = false;
        private TrailRenderer _savedTrailP1 = null;
        private TrailRenderer _savedTrailP2 = null;
        private bool _savedTrailP1On = true;
        private bool _savedTrailP2On = true;

        // Per-camera icon billboards: MapLocation.DoRotations(bLookAtCamDir)
        // squares each icon plane to the single vanilla CurrentMapCamera (P1),
        // so the P2 minimap cam (different yaw) sees them obliquely = rotated.
        // Same symmetric save/set/restore pattern: re-aim to selfCam in
        // OnPreCull (vanilla-identical LookAt math), restore in OnPostRender.
        // PLAYER arrows (bLockToParentRotation) excluded by the cache filter.
        private static FieldInfo _iconObjField = null;
        private static FieldInfo _lookAtField = null;
        private static MapLocation[] _cachedLookAtLocs = null;
        private static float _nextIconResolve = 0f;
        private const int MaxIconSwap = 64;
        private const float IconSwapRange = 300f;
        private MapLocation[] _savedIconLocs = new MapLocation[64];
        private Quaternion[] _savedIconRots = new Quaternion[64];
        private int _savedIconCount = 0;

        // Render diagnostics (static: shared across both camera instances).
        private static int _diagPreP1 = 0;
        private static int _diagPreP2 = 0;
        private static int _diagPostP1 = 0;
        private static int _diagPostP2 = 0;
        private static Vector3 _diagP1Pos = Vector3.zero;
        private static Vector3 _diagP2Pos = Vector3.zero;
        private static Vector3 _diagLine0P2 = Vector3.zero;
        private static Vector3 _diagLine1P2 = Vector3.zero;
        private static bool _diagLineActiveP2 = false;
        private static float _nextDiagTime = 0f;

        private void OnPreCull()
        {
            try
            {
                if (!P2MinimapManager.IsSplitMinimap()) return;
                if (ReferenceEquals(SceneController.instance, null)) return;
                Camera selfCam = null;
                try { selfCam = gameObject.GetComponent<Camera>(); } catch { selfCam = null; }
                if (ReferenceEquals(selfCam, null)) return;
                PlayerController owner = null;
                if (isP2)
                {
                    try { owner = PlayerRegistry.P2; } catch { owner = null; }
                }
                else
                {
                    // Match vanilla UpdateMapPos exactly, including P2MapPatch /
                    // P2CompassPatch instance swaps during their sessions.
                    try { owner = PlayerController.instance; } catch { owner = null; }
                }
                if (ReferenceEquals(owner, null)) return;
                // Symmetric save/restore on BOTH cameras: each pre-cull saves
                // whatever the vanilla tick (or the other camera) left, applies
                // its owner, and its post-render restores. Steady state always
                // equals tick state, independent of camera render order.
                try { if (isP2) _diagPreP2++; else _diagPreP1++; } catch { }
                try { SaveState(); } catch { }
                try { ApplyForOwner(selfCam, owner); } catch { }
                try { ApplyTrailIsolation(); } catch { }
                try { SaveAndApplyIconBillboards(selfCam, owner); } catch { }
                try { DiagTick(); } catch { }
            }
            catch { }
        }

        private void OnPostRender()
        {
            try
            {
                try { if (isP2) _diagPostP2++; else _diagPostP1++; } catch { }
                try { RestoreIconBillboards(); } catch { }
                if (_hasSaved)
                {
                    try { RestoreState(); } catch { }
                }
                try { RestoreTrailIsolation(); } catch { }
            }
            catch { }
        }

        private static void DiagTick()
        {
            // Throttled heartbeat proving per-render application. Includes an
            // anchor verdict for the P2 line: only meaningful when P1/P2 are
            // well separated (>~10m); when close together both anchors coincide.
            try
            {
                float now = 0f;
                try { now = Time.realtimeSinceStartup; } catch { try { now = Time.time; } catch { now = 0f; } }
                if (now < _nextDiagTime) return;
                try { _nextDiagTime = now + 5f; } catch { }
                int pre1 = 0;
                int pre2 = 0;
                int post1 = 0;
                int post2 = 0;
                Vector3 p1p;
                Vector3 p2p;
                Vector3 l0;
                Vector3 l1;
                bool lact = false;
                try { pre1 = _diagPreP1; } catch { }
                try { pre2 = _diagPreP2; } catch { }
                try { post1 = _diagPostP1; } catch { }
                try { post2 = _diagPostP2; } catch { }
                try { p1p = _diagP1Pos; } catch { p1p = Vector3.zero; }
                try { p2p = _diagP2Pos; } catch { p2p = Vector3.zero; }
                try { l0 = _diagLine0P2; } catch { l0 = Vector3.zero; }
                try { l1 = _diagLine1P2; } catch { l1 = Vector3.zero; }
                try { lact = _diagLineActiveP2; } catch { }
                float sep = 0f;
                float dP1 = -1f;
                float dP2 = -1f;
                try { sep = (p1p - p2p).magnitude; } catch { }
                try { dP1 = (l0 - p1p).magnitude; } catch { }
                try { dP2 = (l0 - p2p).magnitude; } catch { }
                string verdict = "unknown";
                try
                {
                    if (!lact) verdict = "line-inactive";
                    else if (sep < 10f) verdict = "too-close-to-tell";
                    else if (dP2 < 2f && dP1 >= 2f) verdict = "P2-ANCHORED-OK";
                    else if (dP1 < 2f && dP2 >= 2f) verdict = "P1-LEAK-BUG";
                    else verdict = "ambiguous";
                }
                catch { verdict = "unknown"; }
                string msg = "";
                try
                {
                    msg = string.Format("[YonderMultiplayerMod] minimap renderDiag preP1={0} preP2={1} postP1={2} postP2={3} sep={4:F1}m lineP2start->P1={5:F1}m ->P2={6:F1}m active={7} verdict={8}",
                        pre1, pre2, post1, post2, sep, dP1, dP2, lact, verdict);
                }
                catch { msg = "[YonderMultiplayerMod] minimap renderDiag failed to format"; }
                try { Debug.Log(msg); } catch { }
            }
            catch { }
        }

        private void SaveState()
        {
            try { _hasSaved = false; } catch { }
            try
            {
                Transform north = null;
                Transform ptr = null;
                Transform mark = null;
                LineRenderer line = null;
                try { north = SceneController.instance.miniMapNorthT; } catch { north = null; }
                try { ptr = SceneController.instance.miniMapPointerT; } catch { ptr = null; }
                try { mark = SceneController.instance.miniMapPointerMarkT; } catch { mark = null; }
                try { line = SceneController.instance.miniMapPointerLine; } catch { line = null; }
                try { if (!ReferenceEquals(north, null)) _savedNorthPos = north.localPosition; } catch { }
                try
                {
                    if (!ReferenceEquals(ptr, null))
                    {
                        _savedPtrPos = ptr.localPosition;
                        _savedPtrScale = ptr.localScale;
                        _savedPtrActive = ptr.gameObject.activeSelf;
                    }
                }
                catch { }
                try
                {
                    if (!ReferenceEquals(mark, null))
                    {
                        _savedMarkPos = mark.localPosition;
                        _savedMarkScale = mark.localScale;
                        _savedMarkActive = mark.gameObject.activeSelf;
                    }
                }
                catch { }
                try
                {
                    if (!ReferenceEquals(line, null))
                    {
                        _savedLine0 = line.GetPosition(0);
                        _savedLine1 = line.GetPosition(1);
                        _savedLineActive = line.gameObject.activeSelf;
                    }
                }
                catch { }
                try { _savedMapPos = Shader.GetGlobalVector("gMapPos"); } catch { }
                try { _hasSaved = true; } catch { }
            }
            catch { try { _hasSaved = false; } catch { } }
        }

        private void RestoreState()
        {
            try
            {
                try { _hasSaved = false; } catch { }
                Transform north = null;
                Transform ptr = null;
                Transform mark = null;
                LineRenderer line = null;
                try { north = SceneController.instance.miniMapNorthT; } catch { north = null; }
                try { ptr = SceneController.instance.miniMapPointerT; } catch { ptr = null; }
                try { mark = SceneController.instance.miniMapPointerMarkT; } catch { mark = null; }
                try { line = SceneController.instance.miniMapPointerLine; } catch { line = null; }
                try { if (!ReferenceEquals(north, null)) north.localPosition = _savedNorthPos; } catch { }
                try
                {
                    if (!ReferenceEquals(ptr, null))
                    {
                        ptr.localPosition = _savedPtrPos;
                        ptr.localScale = _savedPtrScale;
                        if (ptr.gameObject.activeSelf != _savedPtrActive) ptr.gameObject.SetActive(_savedPtrActive);
                    }
                }
                catch { }
                try
                {
                    if (!ReferenceEquals(mark, null))
                    {
                        mark.localPosition = _savedMarkPos;
                        mark.localScale = _savedMarkScale;
                        if (mark.gameObject.activeSelf != _savedMarkActive) mark.gameObject.SetActive(_savedMarkActive);
                    }
                }
                catch { }
                try
                {
                    if (!ReferenceEquals(line, null))
                    {
                        line.SetPosition(0, _savedLine0);
                        line.SetPosition(1, _savedLine1);
                        if (line.gameObject.activeSelf != _savedLineActive) line.gameObject.SetActive(_savedLineActive);
                    }
                }
                catch { }
                try { Shader.SetGlobalVector("gMapPos", _savedMapPos); } catch { }
            }
            catch { }
        }

        private void ApplyForOwner(Camera selfCam, PlayerController owner)
        {
            // North marker + quest pointer/mark/line + gMapPos per owner.
            // Vanilla-identical math; the vanilla tick's P1 baseline is restored
            // in OnPostRender.
            try
            {
                Vector3 ownerPos;
                try { ownerPos = owner.transform.position; } catch { return; }
                ownerPos.y = 0f;
                Transform north = null;
                Transform ptr = null;
                Transform mark = null;
                LineRenderer line = null;
                try { north = SceneController.instance.miniMapNorthT; } catch { north = null; }
                try { ptr = SceneController.instance.miniMapPointerT; } catch { ptr = null; }
                try { mark = SceneController.instance.miniMapPointerMarkT; } catch { mark = null; }
                try { line = SceneController.instance.miniMapPointerLine; } catch { line = null; }
                try { if (!ReferenceEquals(north, null)) north.localPosition = ownerPos; } catch { }
                bool fullMap = false;
                try
                {
                    if (!ReferenceEquals(SceneController.instance.mapCamera, null)) fullMap = SceneController.instance.mapCamera.enabled;
                }
                catch { fullMap = false; }
                Camera scaleCam = selfCam;
                try
                {
                    if (!isP2 && !ReferenceEquals(SceneController.instance.CurrentMapCamera, null)) scaleCam = SceneController.instance.CurrentMapCamera;
                }
                catch { scaleCam = selfCam; }
                if (ReferenceEquals(scaleCam, null)) scaleCam = selfCam;
                bool hasQuest = false;
                try
                {
                    if (!ReferenceEquals(QuestsCollection.instance, null)) hasQuest = QuestsCollection.instance.GetActiveQuestPos(ref _questPos);
                }
                catch { hasQuest = false; }
                if (hasQuest)
                {
                    try
                    {
                        _questPos.y = 0f;
                        Vector3 dir = _questPos - ownerPos;
                        float mag = 0f;
                        try { mag = dir.magnitude; } catch { mag = 0f; }
                        try { dir.Normalize(); } catch { }
                        Vector3 dest;
                        try { dest = ownerPos + dir * ((!fullMap) ? Mathf.Min(128f, mag) : mag); } catch { dest = ownerPos; }
                        float scale = 8f;
                        try
                        {
                            float d = 0f;
                            try { d = (scaleCam.transform.position - dest).magnitude; } catch { d = 0f; }
                            scale = Mathf.Lerp(8f, d * 0.025f, (!fullMap) ? 1f : 0.5f);
                        }
                        catch { scale = 8f; }
                        Vector3 camFwd;
                        try { camFwd = scaleCam.transform.forward; } catch { camFwd = new Vector3(0f, 0f, 1f); }
                        try { camFwd.Normalize(); } catch { }
                        Vector3 lookAt;
                        try
                        {
                            // Per-camera billboard from the fresh per-owner dest,
                            // not the stale ptr.position (other owner's dest when
                            // this camera renders second). Vanilla single-camera
                            // gets away with the stale read; dual-camera does not.
                            // dest is valid in both spaces here (parent identity),
                            // same as the localPosition = dest writes below.
                            lookAt = dest - camFwd;
                        }
                        catch { lookAt = dest; }
                        try
                        {
                            if (!ReferenceEquals(ptr, null))
                            {
                                ptr.localPosition = dest;
                                ptr.localScale = Vector3.one * scale;
                                ptr.LookAt(lookAt, Vector3.up);
                                bool showPtr = true;
                                try
                                {
                                    Quest sq = null;
                                    try { sq = owner.selectedQuest; } catch { sq = null; }
                                    showPtr = sq == null || sq.Type != QuestType.PATH_TO_DEST;
                                }
                                catch { showPtr = true; }
                                if (ptr.gameObject.activeSelf != showPtr) ptr.gameObject.SetActive(showPtr);
                            }
                        }
                        catch { }
                        try
                        {
                            if (!ReferenceEquals(mark, null))
                            {
                                mark.localPosition = dest;
                                mark.localScale = Vector3.one * scale * 2f;
                                mark.LookAt(lookAt, Vector3.up);
                                // NOTE: vanilla spin (localRotation *= ...) skipped on purpose.
                                if (!mark.gameObject.activeSelf) mark.gameObject.SetActive(true);
                            }
                        }
                        catch { }
                        try
                        {
                            if (!ReferenceEquals(line, null))
                            {
                                line.SetPosition(0, ownerPos);
                                line.SetPosition(1, dest);
                                if (!line.gameObject.activeSelf) line.gameObject.SetActive(true);
                                if (isP2)
                                {
                                    try { _diagLine0P2 = ownerPos; } catch { }
                                    try { _diagLine1P2 = dest; } catch { }
                                    try { _diagLineActiveP2 = true; } catch { }
                                }
                            }
                        }
                        catch { }
                    }
                    catch { }
                }
                else
                {
                    try { if (!ReferenceEquals(ptr, null) && ptr.gameObject.activeSelf) ptr.gameObject.SetActive(false); } catch { }
                    try { if (!ReferenceEquals(mark, null) && mark.gameObject.activeSelf) mark.gameObject.SetActive(false); } catch { }
                    try { if (!ReferenceEquals(line, null) && line.gameObject.activeSelf) line.gameObject.SetActive(false); } catch { }
                    try { if (isP2) _diagLineActiveP2 = false; } catch { }
                }
                try { Shader.SetGlobalVector("gMapPos", ownerPos); } catch { }
                try
                {
                    if (isP2) { try { _diagP2Pos = ownerPos; } catch { } }
                    else { try { _diagP1Pos = ownerPos; } catch { } }
                }
                catch { }
            }
            catch { }
        }

        private void ApplyTrailIsolation()
        {
            // Owner-only ribbon: this camera's map shows just its owner's trail.
            // Never Clear() — toggling enabled preserves the trail history.
            try
            {
                try { _hasTrailSaved = false; _savedTrailP1 = null; _savedTrailP2 = null; } catch { }
                TrailRenderer t1 = null;
                TrailRenderer t2 = null;
                try { P2MinimapManager.GetOwnerTrails(out t1, out t2); } catch { t1 = null; t2 = null; }
                try
                {
                    try { _savedTrailP1 = t1; } catch { }
                    try { _savedTrailP2 = t2; } catch { }
                    try { _savedTrailP1On = true; } catch { }
                    try { _savedTrailP2On = true; } catch { }
                    try { if (!ReferenceEquals(t1, null)) _savedTrailP1On = t1.enabled; } catch { }
                    try { if (!ReferenceEquals(t2, null)) _savedTrailP2On = t2.enabled; } catch { }
                    try { _hasTrailSaved = true; } catch { }
                }
                catch { try { _hasTrailSaved = false; } catch { } }
                try { if (!ReferenceEquals(t1, null)) t1.enabled = !isP2; } catch { }
                try { if (!ReferenceEquals(t2, null)) t2.enabled = isP2; } catch { }
            }
            catch { }
        }

        private void RestoreTrailIsolation()
        {
            try
            {
                if (!_hasTrailSaved) return;
                try { _hasTrailSaved = false; } catch { }
                try { if (!ReferenceEquals(_savedTrailP1, null)) _savedTrailP1.enabled = _savedTrailP1On; } catch { }
                try { if (!ReferenceEquals(_savedTrailP2, null)) _savedTrailP2.enabled = _savedTrailP2On; } catch { }
                try { _savedTrailP1 = null; _savedTrailP2 = null; } catch { }
            }
            catch { }
        }

        private static void ResolveLookAtCache()
        {
            try
            {
                float now = 0f;
                try { now = Time.realtimeSinceStartup; } catch { try { now = Time.time; } catch { now = 0f; } }
                try
                {
                    if (!ReferenceEquals(_cachedLookAtLocs, null) && now < _nextIconResolve) return;
                }
                catch { }
                try { _nextIconResolve = now + 2f; } catch { }
                try
                {
                    if (ReferenceEquals(_iconObjField, null))
                    {
                        try { _iconObjField = typeof(MapLocation).GetField("iconObj", BindingFlags.NonPublic | BindingFlags.Instance); } catch { _iconObjField = null; }
                    }
                }
                catch { }
                try
                {
                    if (ReferenceEquals(_lookAtField, null))
                    {
                        try { _lookAtField = typeof(MapLocation).GetField("bLookAtCamDir", BindingFlags.NonPublic | BindingFlags.Instance); } catch { _lookAtField = null; }
                    }
                }
                catch { }
                if (ReferenceEquals(_iconObjField, null)) return;
                if (ReferenceEquals(_lookAtField, null)) return;
                MapLocation[] all = null;
                try { all = UnityEngine.Object.FindObjectsOfType(typeof(MapLocation)) as MapLocation[]; } catch { all = null; }
                if (ReferenceEquals(all, null)) return;
                MapLocation[] filtered = new MapLocation[512];
                int count = 0;
                for (int i = 0; i < all.Length; i++)
                {
                    try
                    {
                        if (count >= 512) break;
                        MapLocation ml = null;
                        try { ml = all[i]; } catch { continue; }
                        if (ReferenceEquals(ml, null)) continue;
                        bool look = false;
                        try { look = (bool)_lookAtField.GetValue(ml); } catch { continue; }
                        if (!look) continue;
                        try { filtered[count] = ml; count++; } catch { }
                    }
                    catch { }
                }
                MapLocation[] trimmed = null;
                try
                {
                    trimmed = new MapLocation[count];
                    for (int j = 0; j < count; j++)
                    {
                        try { trimmed[j] = filtered[j]; } catch { }
                    }
                }
                catch { trimmed = null; }
                try { _cachedLookAtLocs = trimmed; } catch { }
            }
            catch { }
        }

        private void SaveAndApplyIconBillboards(Camera selfCam, PlayerController owner)
        {
            // Vanilla-identical re-aim per camera; restored in OnPostRender.
            try
            {
                try { _savedIconCount = 0; } catch { }
                if (ReferenceEquals(selfCam, null)) return;
                if (ReferenceEquals(owner, null)) return;
                try { ResolveLookAtCache(); } catch { }
                if (ReferenceEquals(_cachedLookAtLocs, null)) return;
                if (ReferenceEquals(_iconObjField, null)) return;
                Vector3 ownerPos;
                try { ownerPos = owner.transform.position; } catch { return; }
                ownerPos.y = 0f;
                Vector3 camFwd;
                try { camFwd = selfCam.transform.forward; } catch { return; }
                try { camFwd.Normalize(); } catch { }
                float rangeSqr = IconSwapRange * IconSwapRange;
                for (int i = 0; i < _cachedLookAtLocs.Length; i++)
                {
                    try
                    {
                        if (_savedIconCount >= MaxIconSwap) break;
                        MapLocation ml = null;
                        try { ml = _cachedLookAtLocs[i]; } catch { continue; }
                        if (ReferenceEquals(ml, null)) continue;
                        GameObject iconObj = null;
                        try { iconObj = _iconObjField.GetValue(ml) as GameObject; } catch { continue; }
                        if (ReferenceEquals(iconObj, null)) continue;
                        Transform t = null;
                        try { t = iconObj.transform; } catch { continue; }
                        if (ReferenceEquals(t, null)) continue;
                        Vector3 ip;
                        try { ip = t.position; } catch { continue; }
                        try
                        {
                            float dx = ip.x - ownerPos.x;
                            float dz = ip.z - ownerPos.z;
                            if (dx * dx + dz * dz > rangeSqr) continue;
                        }
                        catch { continue; }
                        try { _savedIconLocs[_savedIconCount] = ml; } catch { continue; }
                        try { _savedIconRots[_savedIconCount] = t.rotation; } catch { continue; }
                        try { _savedIconCount++; } catch { }
                        // Mirror MapLocation.DoRotations bLookAtCamDir branch.
                        try
                        {
                            Vector3 target = ip - camFwd;
                            t.LookAt(target, Vector3.up);
                        }
                        catch { }
                    }
                    catch { }
                }
            }
            catch { }
        }

        private void RestoreIconBillboards()
        {
            try
            {
                for (int i = 0; i < _savedIconCount; i++)
                {
                    try
                    {
                        MapLocation ml = null;
                        try { ml = _savedIconLocs[i]; } catch { continue; }
                        if (ReferenceEquals(ml, null)) continue;
                        GameObject iconObj = null;
                        try { iconObj = _iconObjField.GetValue(ml) as GameObject; } catch { continue; }
                        if (ReferenceEquals(iconObj, null)) continue;
                        try { iconObj.transform.rotation = _savedIconRots[i]; } catch { }
                    }
                    catch { }
                }
            }
            catch { }
            try
            {
                for (int i = 0; i < _savedIconCount; i++)
                {
                    try { _savedIconLocs[i] = null; } catch { }
                }
            }
            catch { }
            try { _savedIconCount = 0; } catch { }
        }
    }
}
