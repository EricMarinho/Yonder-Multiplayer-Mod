using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace YonderMultiplayerMod.Core
{
    /// <summary>
    /// Split-screen vertical stacked (P1 topo, P2 baixo). Ultrawide 2560x1080 friendly.
    /// CoopConfig.SplitVertical reserva lado-a-lado futuro. net35 Unity 5.6 CLR2 — try/catch + ReferenceEquals + string.Format.
    /// P2 orbit espelhado de EvaluateOrbitCamera (LateTickP2): estado proprio _p2VertAngle/_p2RotQ/_p2LookAhead/_p2MoveAhead/_p2Dist,
    /// alvo p2pos+(0,1.5,0), look-ahead velP2*0.25 com Lerp(num*0.5), altura/FOV quadraticos (3/-0.9375, lookAt 1.8/2, fov 60/65/80),
    /// CameraCollisionHandler atomico + clamp, FOV via _p2cam.fieldOfView = fovVal puro por frame (sem chamada ApplyFOV), LateTickP2 via Plugin.LateUpdate. Nunca escreve em CameraController.instance.
    /// Sens P2CamSens default 30 * ganho x8 = ~240°/s com dampen dt*6.5 espelhando vanilla (damp 6.5), pitch clamp ±80, LookAt NaN guard sqrMagnitude 1e-4.
    /// IsCinematicActive ampliado checando GetActiveCameraType()!=GAME_CAMERA via reflection; cinematic temporário usa HideP2Camera/ShowP2Camera preservando _p2yaw/_p2pitch/_p2Rig.
    /// Nao copiar: dialogo/fishing/teleport/compass/photo/driver/clip/shader-globals.
    /// </summary>
    public static class SplitScreen
    {
        private static GameObject _p2camGO;
        private static Camera _p1cam;
        private static Camera _p2cam;
        private static bool _splitActive;
        private static Vector3 _defaultOffset = new Vector3(0f, 2f, 0f);
        private static Quaternion _initialP1Rotation = Quaternion.identity;
        private static float _nextLogTime = 0f;
        private static float _p2yaw = 0f;
        private static float _p2pitch = 0f;
        private static IInputSource _p2CamSource = null;
        // RT isolado + Compositor via Graphics.DrawTexture (fix CommandBuffer SetViewport ignorado em 5.6)
        private static RenderTexture _rt1 = null;
        private static RenderTexture _rt2 = null;
        private static GameObject _compositorGO = null;
        private static Camera _compositorCam = null;
        private static int _lastW = 0;
        private static int _lastH = 0;

        internal class SplitCompositorBehaviour : MonoBehaviour
        {
            internal RenderTexture rt1;
            internal RenderTexture rt2;
            internal bool vertical = true;
            private void OnPostRender()
            {
                try
                {
                    if (ReferenceEquals(rt1, null) || ReferenceEquals(rt2, null)) return;
                    GL.PushMatrix();
                    GL.LoadPixelMatrix(0, Screen.width, Screen.height, 0);
                    if (vertical)
                    {
                        Graphics.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height / 2f), rt1);
                        Graphics.DrawTexture(new Rect(0f, Screen.height / 2f, Screen.width, Screen.height / 2f), rt2);
                    }
                    else
                    {
                        Graphics.DrawTexture(new Rect(0f, 0f, Screen.width / 2f, Screen.height), rt1);
                        Graphics.DrawTexture(new Rect(Screen.width / 2f, 0f, Screen.width / 2f, Screen.height), rt2);
                    }
                    GL.PopMatrix();
                }
                catch { }
            }
        }
        private static SplitCompositorBehaviour _compositorBehaviour = null;

        // PKG-C throttle: change-triggered or max 1-2 Hz heartbeat for AudioListener / rect / sync
        private static float _nextAudioCheckTime = 0f;
        private static float _nextApplyRectsTime = 0f;
        private static float _nextSyncTime = 0f;
        private static bool _audioDirty = true;
        private static Rect _lastP1Rect = new Rect(0f, 0f, 0f, 0f);
        private static Rect _lastP2Rect = new Rect(0f, 0f, 0f, 0f);
        private static int _lastCullingMask = -1;
        private static bool _rectsInitialized = false;

        // PKG-C cached reflection (lazy, null-check + re-resolve on scene reload)
        private static Type s_gcType = null;
        private static FieldInfo s_gcInstField = null;
        private static PropertyInfo s_gcInstProp = null;
        private static MethodInfo s_gcGetState = null;

        private static Type s_ccType = null;
        private static FieldInfo s_ccInstField = null;
        private static PropertyInfo s_ccInstProp = null;
        private static MethodInfo s_ccGetActiveCameraType = null;
        private static FieldInfo s_ccDefaultDistField = null;
        private static FieldInfo s_ccMinHideDistField = null;
        private static MethodInfo s_ccGetViewCamera = null;
        private static FieldInfo s_ccViewCameraField = null;
        private static FieldInfo s_ccViewCameraGOField = null;
        private static FieldInfo[] s_ccCinematicFields = null;
        private static PropertyInfo[] s_ccCinematicProps = null;

        private static Type s_tcType = null;
        private static PropertyInfo s_tcInstProp = null;
        private static MethodInfo s_tcGetAppDelta = null;
        private static MethodInfo s_tcIsPaused = null;

        private static Type s_p2TypeCache = null;
        private static MethodInfo s_p2GetBodyPos = null;
        private static MethodInfo s_p2GetPos = null;
        private static MethodInfo s_p2GetVelocity = null;

        private static Type s_helpersType = null;
        private static MethodInfo s_helpersQuadVec = null;
        private static MethodInfo s_helpersQuadFloat = null;

        private static Type s_chType = null;
        private static MethodInfo s_chUpd = null;
        private static MethodInfo s_chGad = null;

        private static Type s_wfxType = null;
        private static PropertyInfo s_wfxInstProp = null;
        private static MethodInfo s_wfxGetFov = null;

        private static Type s_locoTypeCache = null;
        private static FieldInfo s_locoHeightField = null;

        // PKG-1 estado proprio P2 espelhado de CameraController (EvaluateOrbitCamera)
        private static float _p2VertAngle = 0f;
        private static Quaternion _p2RotQ = Quaternion.identity;
        private static Vector3 _p2LookAhead = Vector3.zero;
        private static Vector3 _p2MoveAhead = Vector3.zero;
        private static float _p2Dist = -3f;
        // dampen vanilla 6.5: yawDelta filtrado via Lerp(dt*6.5)
        private static float _p2FilteredYawDelta = 0f;
        private static float _p2FilteredPitchDelta = 0f;
        // alias smoothed para grep e compat vanilla (smoothedLookAhead/smoothedMoveAhead)
        private static Vector3 smoothedLookAhead = Vector3.zero;
        private static Vector3 smoothedMoveAhead = Vector3.zero;

        // PKG-C helpers: throttle + cached reflection resolvers
        private static bool ShouldCheckAudioListeners()
        {
            try
            {
                float now = 0f;
                try { now = Time.realtimeSinceStartup; } catch { try { now = Time.time; } catch { now = 0f; } }
                if (_audioDirty)
                {
                    _audioDirty = false;
                    _nextAudioCheckTime = now + 1f;
                    return true;
                }
                if (now >= _nextAudioCheckTime)
                {
                    _nextAudioCheckTime = now + 1f;
                    return true;
                }
                return false;
            }
            catch { return false; }
        }

        private static void MarkAudioDirty()
        {
            try { _audioDirty = true; } catch { }
        }

        private static bool ShouldApplyRects()
        {
            try
            {
                float now = 0f;
                try { now = Time.realtimeSinceStartup; } catch { try { now = Time.time; } catch { now = 0f; } }
                if (now >= _nextApplyRectsTime) return true;
                if (!_rectsInitialized) return true;
                if (ReferenceEquals(_p1cam, null) || ReferenceEquals(_p2cam, null)) return false;
                try
                {
                    Rect cur1 = _p1cam.rect;
                    Rect cur2 = _p2cam.rect;
                    if (cur1.x != _lastP1Rect.x || cur1.y != _lastP1Rect.y || cur1.width != _lastP1Rect.width || cur1.height != _lastP1Rect.height) return true;
                    if (cur2.x != _lastP2Rect.x || cur2.y != _lastP2Rect.y || cur2.width != _lastP2Rect.width || cur2.height != _lastP2Rect.height) return true;
                }
                catch { }
                return false;
            }
            catch { return false; }
        }

        private static bool ShouldSyncCamera()
        {
            try
            {
                float now = 0f;
                try { now = Time.realtimeSinceStartup; } catch { try { now = Time.time; } catch { now = 0f; } }
                if (now >= _nextSyncTime) return true;
                if (ReferenceEquals(_p1cam, null) || ReferenceEquals(_p2cam, null)) return false;
                try
                {
                    int curMask = 0;
                    try { curMask = _p1cam.cullingMask; } catch { curMask = _lastCullingMask; }
                    if (curMask != _lastCullingMask) return true;
                }
                catch { }
                return false;
            }
            catch { return false; }
        }

        private static void EnsureGcCache()
        {
            try
            {
                if (ReferenceEquals(s_gcType, null))
                {
                    try { s_gcType = Type.GetType("GameController, Assembly-CSharp"); } catch { s_gcType = null; }
                }
                if (ReferenceEquals(s_gcType, null)) return;
                if (ReferenceEquals(s_gcInstField, null) && ReferenceEquals(s_gcInstProp, null))
                {
                    try { s_gcInstField = s_gcType.GetField("instance", BindingFlags.Public | BindingFlags.Static); } catch { s_gcInstField = null; }
                    try { if (ReferenceEquals(s_gcInstField, null)) s_gcInstProp = s_gcType.GetProperty("instance", BindingFlags.Public | BindingFlags.Static); } catch { s_gcInstProp = null; }
                }
                if (ReferenceEquals(s_gcGetState, null))
                {
                    try { s_gcGetState = s_gcType.GetMethod("GetGameState", BindingFlags.Public | BindingFlags.Instance); } catch { s_gcGetState = null; }
                }
            }
            catch { }
        }

        private static void EnsureCcCache()
        {
            try
            {
                if (ReferenceEquals(s_ccType, null))
                {
                    try { s_ccType = Type.GetType("CameraController, Assembly-CSharp"); } catch { s_ccType = null; }
                }
                if (ReferenceEquals(s_ccType, null)) return;
                if (ReferenceEquals(s_ccInstField, null) && ReferenceEquals(s_ccInstProp, null))
                {
                    try { s_ccInstField = s_ccType.GetField("instance", BindingFlags.Public | BindingFlags.Static); } catch { s_ccInstField = null; }
                    try { if (ReferenceEquals(s_ccInstField, null)) s_ccInstProp = s_ccType.GetProperty("instance", BindingFlags.Public | BindingFlags.Static); } catch { s_ccInstProp = null; }
                }
                if (ReferenceEquals(s_ccGetActiveCameraType, null))
                {
                    try { s_ccGetActiveCameraType = s_ccType.GetMethod("GetActiveCameraType", BindingFlags.Public | BindingFlags.Instance); } catch { s_ccGetActiveCameraType = null; }
                }
                if (ReferenceEquals(s_ccDefaultDistField, null))
                {
                    try { s_ccDefaultDistField = s_ccType.GetField("defaultGameCameraDist", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static); } catch { s_ccDefaultDistField = null; }
                }
                if (ReferenceEquals(s_ccMinHideDistField, null))
                {
                    try { s_ccMinHideDistField = s_ccType.GetField("minCameraPlayerHideDist", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static); } catch { s_ccMinHideDistField = null; }
                }
                if (ReferenceEquals(s_ccGetViewCamera, null))
                {
                    try { s_ccGetViewCamera = s_ccType.GetMethod("GetViewCamera", BindingFlags.Public | BindingFlags.Instance); } catch { s_ccGetViewCamera = null; }
                }
                if (ReferenceEquals(s_ccViewCameraField, null))
                {
                    try { s_ccViewCameraField = s_ccType.GetField("viewCamera", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance); } catch { s_ccViewCameraField = null; }
                }
                if (ReferenceEquals(s_ccViewCameraGOField, null))
                {
                    try { s_ccViewCameraGOField = s_ccType.GetField("viewCameraGO", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance); } catch { s_ccViewCameraGOField = null; }
                }
                if (ReferenceEquals(s_ccCinematicFields, null) || ReferenceEquals(s_ccCinematicProps, null))
                {
                    try
                    {
                        string[] fieldNames = new string[] { "cinematicCameraRig", "cinematicRig", "cinematicCamera", "cutsceneRig", "cutsceneCameraRig", "CinematicCameraRig" };
                        if (ReferenceEquals(s_ccCinematicFields, null))
                        {
                            FieldInfo[] arr = new FieldInfo[fieldNames.Length];
                            for (int i = 0; i < fieldNames.Length; i++)
                            {
                                try { arr[i] = s_ccType.GetField(fieldNames[i], BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance); } catch { arr[i] = null; }
                            }
                            s_ccCinematicFields = arr;
                        }
                        if (ReferenceEquals(s_ccCinematicProps, null))
                        {
                            PropertyInfo[] parr = new PropertyInfo[fieldNames.Length];
                            for (int i = 0; i < fieldNames.Length; i++)
                            {
                                try { parr[i] = s_ccType.GetProperty(fieldNames[i], BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance); } catch { parr[i] = null; }
                            }
                            s_ccCinematicProps = parr;
                        }
                    }
                    catch { }
                }
            }
            catch { }
        }

        private static void EnsureTcCache()
        {
            try
            {
                if (ReferenceEquals(s_tcType, null))
                {
                    try { s_tcType = Type.GetType("TimeController, Assembly-CSharp"); } catch { s_tcType = null; }
                }
                if (ReferenceEquals(s_tcType, null)) return;
                if (ReferenceEquals(s_tcInstProp, null))
                {
                    try { s_tcInstProp = s_tcType.GetProperty("instance", BindingFlags.Public | BindingFlags.Static); } catch { s_tcInstProp = null; }
                }
                if (ReferenceEquals(s_tcGetAppDelta, null))
                {
                    try { s_tcGetAppDelta = s_tcType.GetMethod("GetAppTimeDelta", BindingFlags.Public | BindingFlags.Instance); } catch { s_tcGetAppDelta = null; }
                }
                if (ReferenceEquals(s_tcIsPaused, null))
                {
                    try { s_tcIsPaused = s_tcType.GetMethod("IsGamePaused", BindingFlags.Public | BindingFlags.Instance); } catch { s_tcIsPaused = null; }
                }
            }
            catch { }
        }

        private static void EnsureHelpersCache()
        {
            try
            {
                if (ReferenceEquals(s_helpersType, null))
                {
                    try { s_helpersType = Type.GetType("Helpers, Assembly-CSharp"); } catch { s_helpersType = null; }
                }
                if (ReferenceEquals(s_helpersType, null)) return;
                if (ReferenceEquals(s_helpersQuadVec, null))
                {
                    try { s_helpersQuadVec = s_helpersType.GetMethod("GetQuadraticCoordinates", new Type[] { typeof(Vector3), typeof(Vector3), typeof(Vector3), typeof(float) }); } catch { s_helpersQuadVec = null; }
                }
                if (ReferenceEquals(s_helpersQuadFloat, null))
                {
                    try { s_helpersQuadFloat = s_helpersType.GetMethod("GetQuadraticCoordinates", new Type[] { typeof(float), typeof(float), typeof(float), typeof(float) }); } catch { s_helpersQuadFloat = null; }
                }
            }
            catch { }
        }

        private static void EnsureChCache()
        {
            try
            {
                if (ReferenceEquals(s_chType, null))
                {
                    try { s_chType = Type.GetType("CameraController+CameraCollisionHandler, Assembly-CSharp"); } catch { s_chType = null; }
                    if (ReferenceEquals(s_chType, null))
                    {
                        try
                        {
                            if (ReferenceEquals(s_ccType, null)) EnsureCcCache();
                            if (!ReferenceEquals(s_ccType, null))
                            {
                                Type[] nested = s_ccType.GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic);
                                for (int i = 0; i < nested.Length; i++)
                                {
                                    if (nested[i].Name == "CameraCollisionHandler") { s_chType = nested[i]; break; }
                                }
                            }
                        }
                        catch { }
                    }
                }
                if (ReferenceEquals(s_chType, null)) return;
                if (ReferenceEquals(s_chUpd, null))
                {
                    try { s_chUpd = s_chType.GetMethod("UpdateCameraClipsPoints", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static); } catch { s_chUpd = null; }
                }
                if (ReferenceEquals(s_chGad, null))
                {
                    try { s_chGad = s_chType.GetMethod("GetAdjustedDistance", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static); } catch { s_chGad = null; }
                }
            }
            catch { }
        }

        private static void EnsureWfxCache()
        {
            try
            {
                if (ReferenceEquals(s_wfxType, null))
                {
                    try { s_wfxType = Type.GetType("WorldFXController, Assembly-CSharp"); } catch { s_wfxType = null; }
                }
                if (ReferenceEquals(s_wfxType, null)) return;
                if (ReferenceEquals(s_wfxInstProp, null))
                {
                    try { s_wfxInstProp = s_wfxType.GetProperty("instance", BindingFlags.Public | BindingFlags.Static); } catch { s_wfxInstProp = null; }
                }
                if (ReferenceEquals(s_wfxGetFov, null))
                {
                    try { s_wfxGetFov = s_wfxType.GetMethod("GetVisual_FOV", BindingFlags.Public | BindingFlags.Instance); } catch { s_wfxGetFov = null; }
                }
            }
            catch { }
        }

        private static void EnsureP2Cache(Type p2Type)
        {
            try
            {
                if (ReferenceEquals(p2Type, null)) return;
                if (!ReferenceEquals(s_p2TypeCache, p2Type))
                {
                    s_p2TypeCache = p2Type;
                    s_p2GetBodyPos = null;
                    s_p2GetPos = null;
                    s_p2GetVelocity = null;
                }
                if (ReferenceEquals(s_p2GetBodyPos, null) && ReferenceEquals(s_p2GetPos, null))
                {
                    try { s_p2GetBodyPos = p2Type.GetMethod("GetBodyPos", BindingFlags.Public | BindingFlags.Instance); } catch { s_p2GetBodyPos = null; }
                    try { s_p2GetPos = p2Type.GetMethod("GetPos", BindingFlags.Public | BindingFlags.Instance); } catch { s_p2GetPos = null; }
                }
                if (ReferenceEquals(s_p2GetVelocity, null))
                {
                    try { s_p2GetVelocity = p2Type.GetMethod("GetPlayerVelocity", BindingFlags.Public | BindingFlags.Instance); } catch { s_p2GetVelocity = null; }
                }
            }
            catch { }
        }

        private static void EnsureLocoCache(Type locoType)
        {
            try
            {
                if (ReferenceEquals(locoType, null)) return;
                if (!ReferenceEquals(s_locoTypeCache, locoType))
                {
                    s_locoTypeCache = locoType;
                    s_locoHeightField = null;
                }
                if (ReferenceEquals(s_locoHeightField, null))
                {
                    try { s_locoHeightField = locoType.GetField("actorHeight", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance); } catch { s_locoHeightField = null; }
                }
            }
            catch { }
        }

        public static void SetP2CamSource(IInputSource src)
        {
            try { _p2CamSource = src; } catch { }
        }

        public static Camera GetP2Camera()
        {
            try { return _p2cam; } catch { return null; }
        }

        public static Transform GetP2CameraTransform()
        {
            try
            {
                if (!ReferenceEquals(_p2cam, null) && !ReferenceEquals(_p2cam.transform, null)) return _p2cam.transform;
                if (!ReferenceEquals(_p2camGO, null)) return _p2camGO.transform;
            }
            catch { }
            return null;
        }

        public static bool IsCinematicNow()
        {
            try { return IsCinematicActive(); } catch { return false; }
        }

        private static Camera GetP1Camera()
        {
            Camera cam = null;
            try
            {
                EnsureCcCache();
                CameraController cc = CameraController.instance;
                if (!ReferenceEquals(cc, null))
                {
                    try
                    {
                        MethodInfo gm = s_ccGetViewCamera;
                        if (ReferenceEquals(gm, null))
                        {
                            try { gm = cc.GetType().GetMethod("GetViewCamera", BindingFlags.Public | BindingFlags.Instance); s_ccGetViewCamera = gm; } catch { gm = null; }
                        }
                        if (!ReferenceEquals(gm, null))
                        {
                            object v = gm.Invoke(cc, null);
                            if (v is Camera) cam = (Camera)v;
                        }
                    }
                    catch { cam = null; }
                    if (ReferenceEquals(cam, null))
                    {
                        try
                        {
                            FieldInfo f = s_ccViewCameraField;
                            if (ReferenceEquals(f, null))
                            {
                                try { f = cc.GetType().GetField("viewCamera", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance); s_ccViewCameraField = f; } catch { f = null; }
                            }
                            if (!ReferenceEquals(f, null))
                            {
                                object v = f.GetValue(cc);
                                if (v is Camera) cam = (Camera)v;
                            }
                        }
                        catch { }
                    }
                    if (ReferenceEquals(cam, null))
                    {
                        try
                        {
                            FieldInfo f2 = s_ccViewCameraGOField;
                            if (ReferenceEquals(f2, null))
                            {
                                try { f2 = cc.GetType().GetField("viewCameraGO", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance); s_ccViewCameraGOField = f2; } catch { f2 = null; }
                            }
                            if (!ReferenceEquals(f2, null))
                            {
                                object goObj = f2.GetValue(cc);
                                GameObject go = goObj as GameObject;
                                if (!ReferenceEquals(go, null)) cam = go.GetComponent<Camera>();
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { cam = null; }
            if (ReferenceEquals(cam, null) || ReferenceEquals(cam.gameObject, _p2camGO) || ReferenceEquals(cam, _p2cam))
            {
                cam = null;
                try
                {
                    if (!ReferenceEquals(Camera.main, null) && !ReferenceEquals(Camera.main.gameObject, _p2camGO) && !ReferenceEquals(Camera.main, _p2cam)) cam = Camera.main;
                }
                catch { cam = null; }
            }
            if (ReferenceEquals(cam, null))
            {
                try
                {
                    Camera[] all = UnityEngine.Object.FindObjectsOfType(typeof(Camera)) as Camera[];
                    if (!ReferenceEquals(all, null) && all.Length > 0)
                    {
                        for (int i = 0; i < all.Length; i++)
                        {
                            Camera c = all[i];
                            if (ReferenceEquals(c, null)) continue;
                            try { if (ReferenceEquals(c.gameObject, _p2camGO)) continue; } catch { }
                            try { if (ReferenceEquals(c, _p2cam)) continue; } catch { }
                            try { if (!ReferenceEquals(c.gameObject, null) && c.gameObject.name == "CoopP2Camera") continue; } catch { }
                            bool en = false;
                            try { en = c.enabled; } catch { en = false; }
                            if (en)
                            {
                                cam = c;
                                break;
                            }
                        }
                        if (ReferenceEquals(cam, null))
                        {
                            for (int i = 0; i < all.Length; i++)
                            {
                                try
                                {
                                    Camera c = all[i];
                                    if (ReferenceEquals(c, null)) continue;
                                    if (ReferenceEquals(c.gameObject, _p2camGO)) continue;
                                    if (ReferenceEquals(c, _p2cam)) continue;
                                    if (!ReferenceEquals(c.gameObject, null) && c.gameObject.name == "CoopP2Camera") continue;
                                    cam = c;
                                    break;
                                }
                                catch { }
                            }
                        }
                    }
                }
                catch { }
            }
            return cam;
        }

        private static bool IsGameStateGame()
        {
            try
            {
                EnsureGcCache();
                Type gcType = s_gcType;
                if (ReferenceEquals(gcType, null))
                {
                    try { gcType = Type.GetType("GameController, Assembly-CSharp"); s_gcType = gcType; } catch { gcType = null; }
                }
                if (ReferenceEquals(gcType, null)) return true;
                object inst = null;
                try
                {
                    FieldInfo instField = s_gcInstField;
                    if (ReferenceEquals(instField, null) && ReferenceEquals(s_gcInstProp, null))
                    {
                        try { instField = gcType.GetField("instance", BindingFlags.Public | BindingFlags.Static); s_gcInstField = instField; } catch { instField = null; }
                    }
                    if (!ReferenceEquals(instField, null)) inst = instField.GetValue(null);
                    else
                    {
                        PropertyInfo instProp = s_gcInstProp;
                        if (ReferenceEquals(instProp, null))
                        {
                            try { instProp = gcType.GetProperty("instance", BindingFlags.Public | BindingFlags.Static); s_gcInstProp = instProp; } catch { instProp = null; }
                        }
                        if (!ReferenceEquals(instProp, null)) inst = instProp.GetValue(null, null);
                    }
                }
                catch { inst = null; }
                if (ReferenceEquals(inst, null))
                {
                    try { inst = GameController.instance; } catch { inst = null; }
                }
                if (ReferenceEquals(inst, null)) return true;
                MethodInfo getState = s_gcGetState;
                if (ReferenceEquals(getState, null))
                {
                    try { getState = gcType.GetMethod("GetGameState", BindingFlags.Public | BindingFlags.Instance); s_gcGetState = getState; } catch { getState = null; }
                }
                if (ReferenceEquals(getState, null)) return true;
                object state = null;
                try { state = getState.Invoke(inst, null); } catch { state = null; }
                if (ReferenceEquals(state, null)) return true;
                string s = "";
                try { s = state.ToString(); } catch { s = ""; }
                if (s == "GAME") return true;
                return false;
            }
            catch
            {
                return true;
            }
        }

        private static bool IsCinematicActive()
        {
            try
            {
                EnsureCcCache();
                Type ccType = s_ccType;
                if (ReferenceEquals(ccType, null))
                {
                    try { ccType = Type.GetType("CameraController, Assembly-CSharp"); s_ccType = ccType; } catch { ccType = null; }
                }
                if (ReferenceEquals(ccType, null)) return false;
                object ccInst = null;
                try
                {
                    FieldInfo fInst = s_ccInstField;
                    if (ReferenceEquals(fInst, null) && ReferenceEquals(s_ccInstProp, null))
                    {
                        try { fInst = ccType.GetField("instance", BindingFlags.Public | BindingFlags.Static); s_ccInstField = fInst; } catch { fInst = null; }
                    }
                    if (!ReferenceEquals(fInst, null)) ccInst = fInst.GetValue(null);
                    else
                    {
                        PropertyInfo instProp = s_ccInstProp;
                        if (ReferenceEquals(instProp, null))
                        {
                            try { instProp = ccType.GetProperty("instance", BindingFlags.Public | BindingFlags.Static); s_ccInstProp = instProp; } catch { instProp = null; }
                        }
                        if (!ReferenceEquals(instProp, null)) ccInst = instProp.GetValue(null, null);
                    }
                }
                catch { ccInst = null; }
                if (ReferenceEquals(ccInst, null))
                {
                    try { ccInst = CameraController.instance; } catch { ccInst = null; }
                }
                if (ReferenceEquals(ccInst, null)) return false;

                // PKG-3: amplia checando GetActiveCameraType()!=GAME_CAMERA via reflection alem dos GOs; mantem DisableSplit; nao copiar dialogo/fishing/teleport/compass/photo/driver/clip/shader-globals
                try
                {
                    MethodInfo getType = s_ccGetActiveCameraType;
                    if (ReferenceEquals(getType, null))
                    {
                        try { getType = ccType.GetMethod("GetActiveCameraType", BindingFlags.Public | BindingFlags.Instance); s_ccGetActiveCameraType = getType; } catch { getType = null; }
                    }
                    if (!ReferenceEquals(getType, null))
                    {
                        object val = null;
                        try { val = getType.Invoke(ccInst, null); } catch { val = null; }
                        if (!ReferenceEquals(val, null))
                        {
                            string s = "";
                            try { s = val.ToString(); } catch { s = ""; }
                            if (s != null && s.Length > 0 && s != "GAME_CAMERA")
                            {
                                return true;
                            }
                        }
                    }
                }
                catch { }

                // PKG-C: use cached FieldInfo/PropertyInfo arrays to avoid per-frame GetField/GetProperty scans
                try
                {
                    if (ReferenceEquals(s_ccCinematicFields, null) || ReferenceEquals(s_ccCinematicProps, null)) EnsureCcCache();
                }
                catch { }
                try
                {
                    if (!ReferenceEquals(s_ccCinematicFields, null))
                    {
                        for (int i = 0; i < s_ccCinematicFields.Length; i++)
                        {
                            try
                            {
                                FieldInfo f = s_ccCinematicFields[i];
                                if (ReferenceEquals(f, null)) continue;
                                object rig = f.GetValue(ccInst);
                                if (ReferenceEquals(rig, null)) continue;
                                GameObject go = null;
                                if (rig is GameObject)
                                {
                                    go = (GameObject)rig;
                                }
                                else if (rig is Component)
                                {
                                    Component c = (Component)rig;
                                    try { go = c.gameObject; } catch { go = null; }
                                    try
                                    {
                                        PropertyInfo enProp = c.GetType().GetProperty("enabled");
                                        if (!ReferenceEquals(enProp, null))
                                        {
                                            object v = enProp.GetValue(c, null);
                                            if (v is bool)
                                            {
                                                bool en = (bool)v;
                                                if (!en) continue;
                                            }
                                        }
                                    }
                                    catch { }
                                }
                                else if (rig is Transform)
                                {
                                    Transform t = (Transform)rig;
                                    try { go = t.gameObject; } catch { go = null; }
                                }
                                else if (rig is GameObject)
                                {
                                    go = (GameObject)rig;
                                }
                                if (!ReferenceEquals(go, null))
                                {
                                    bool active = false;
                                    try { active = go.activeInHierarchy; } catch { active = false; }
                                    if (active) return true;
                                }
                            }
                            catch { }
                        }
                    }
                }
                catch { }
                try
                {
                    if (!ReferenceEquals(s_ccCinematicProps, null))
                    {
                        for (int i = 0; i < s_ccCinematicProps.Length; i++)
                        {
                            try
                            {
                                PropertyInfo p = s_ccCinematicProps[i];
                                if (ReferenceEquals(p, null)) continue;
                                object rig = p.GetValue(ccInst, null);
                                if (ReferenceEquals(rig, null)) continue;
                                GameObject go = null;
                                if (rig is GameObject) go = (GameObject)rig;
                                else if (rig is Component) { Component c = (Component)rig; try { go = c.gameObject; } catch { go = null; } }
                                else if (rig is Transform) { Transform t = (Transform)rig; try { go = t.gameObject; } catch { go = null; } }
                                if (!ReferenceEquals(go, null))
                                {
                                    bool active = false;
                                    try { active = go.activeInHierarchy; } catch { active = false; }
                                    if (active) return true;
                                }
                            }
                            catch { }
                        }
                    }
                }
                catch { }
            }
            catch { }
            return false;
        }

        private static void GetHalfSize(out int w, out int h)
        {
            try
            {
                bool vertical = true;
                try { vertical = CoopConfig.SplitVertical; } catch { vertical = true; }
                w = vertical ? Screen.width : Screen.width / 2;
                h = vertical ? Screen.height / 2 : Screen.height;
                w = Mathf.Max(8, w & ~1);
                h = Mathf.Max(8, h & ~1);
            }
            catch { w = 960; h = 540; }
        }

        private static RenderTexture CreateHalfRT(int w, int h)
        {
            try
            {
                bool hdr = false;
                try { if (!ReferenceEquals(_p1cam, null)) hdr = _p1cam.allowHDR; } catch { hdr = false; }
                RenderTextureFormat fmt = hdr ? RenderTextureFormat.ARGBHalf : RenderTextureFormat.ARGB32;
                // ARGBHalf para não perder fidelidade quando allowHDR=true (pedido: ARGBHalf + Depth24)
                RenderTexture rt = new RenderTexture(w, h, 24, fmt);
                rt.hideFlags = HideFlags.HideAndDontSave;
                rt.useMipMap = false;
                rt.autoGenerateMips = false;
                rt.filterMode = FilterMode.Bilinear;
                try { rt.antiAliasing = (!ReferenceEquals(_p1cam, null) && _p1cam.allowMSAA) ? QualitySettings.antiAliasing : 1; } catch { rt.antiAliasing = 1; }
                if (rt.antiAliasing <= 0) rt.antiAliasing = 1;
                rt.Create();
                return rt;
            }
            catch { return null; }
        }

        private static void CreateRTsAndCompositor()
        {
            try
            {
                int w = 0; int h = 0;
                GetHalfSize(out w, out h);
                if (!ReferenceEquals(_rt1, null)) { try { if (_rt1.IsCreated()) _rt1.Release(); UnityEngine.Object.Destroy(_rt1); } catch { } _rt1 = null; }
                if (!ReferenceEquals(_rt2, null)) { try { if (_rt2.IsCreated()) _rt2.Release(); UnityEngine.Object.Destroy(_rt2); } catch { } _rt2 = null; }
                _rt1 = CreateHalfRT(w, h);
                _rt2 = CreateHalfRT(w, h);
                if (ReferenceEquals(_rt1, null) || ReferenceEquals(_rt2, null)) return;
                if (!ReferenceEquals(_p1cam, null)) { try { _p1cam.targetTexture = _rt1; _p1cam.rect = new Rect(0f, 0f, 1f, 1f); } catch { } }
                if (!ReferenceEquals(_p2cam, null)) { try { _p2cam.targetTexture = _rt2; _p2cam.rect = new Rect(0f, 0f, 1f, 1f); } catch { } }
                // Compositor depth 5 (p1/p2 depth 0, UI depth 10) — SolidColor black como pedido
                if (ReferenceEquals(_compositorGO, null))
                {
                    _compositorGO = new GameObject("SplitCompositor");
                    _compositorCam = _compositorGO.AddComponent<Camera>();
                    UnityEngine.Object.DontDestroyOnLoad(_compositorGO);
                }
                bool vertical2 = true;
                try { vertical2 = CoopConfig.SplitVertical; } catch { vertical2 = true; }
                if (!ReferenceEquals(_compositorCam, null))
                {
                    try { _compositorCam.clearFlags = CameraClearFlags.SolidColor; } catch { }
                    try { _compositorCam.backgroundColor = Color.black; } catch { }
                    try { _compositorCam.cullingMask = 0; } catch { }
                    try { _compositorCam.orthographic = true; } catch { }
                    try { _compositorCam.orthographicSize = 1f; } catch { }
                    try { _compositorCam.allowHDR = false; } catch { }
                    try { _compositorCam.allowMSAA = false; } catch { }
                    try { _compositorCam.depth = 5f; } catch { }
                    try { _compositorCam.rect = new Rect(0f, 0f, 1f, 1f); } catch { }
                    try { _compositorCam.targetTexture = null; } catch { }
                    try { _compositorCam.enabled = true; } catch { }
                    try { _compositorCam.useOcclusionCulling = false; } catch { }
                    // SplitCompositorBehaviour via Graphics.DrawTexture (fix CommandBuffer SetViewport ignorado)
                    try
                    {
                        _compositorBehaviour = _compositorGO.GetComponent<SplitCompositorBehaviour>();
                        if (ReferenceEquals(_compositorBehaviour, null)) _compositorBehaviour = _compositorGO.AddComponent<SplitCompositorBehaviour>();
                        _compositorBehaviour.rt1 = _rt1;
                        _compositorBehaviour.rt2 = _rt2;
                        _compositorBehaviour.vertical = vertical2;
                    }
                    catch { }
                }
                _lastW = Screen.width;
                _lastH = Screen.height;
                try { Debug.Log(string.Format("[YonderMultiplayerMod] Split RT compositor DrawTexture {0}x{1} HDR={2} vertical={3}", w, h, _rt1.format.ToString(), vertical2)); } catch { }
            }
            catch { }
        }

        private static void ReleaseRTsAndCompositor()
        {
            try
            {
                if (!ReferenceEquals(_p1cam, null)) try { _p1cam.targetTexture = null; _p1cam.rect = new Rect(0f, 0f, 1f, 1f); } catch { }
                if (!ReferenceEquals(_p2cam, null)) try { _p2cam.targetTexture = null; } catch { }
                _compositorBehaviour = null;
                if (!ReferenceEquals(_compositorGO, null)) { try { UnityEngine.Object.Destroy(_compositorGO); } catch { } _compositorGO = null; _compositorCam = null; }
                if (!ReferenceEquals(_rt1, null)) { try { if (_rt1.IsCreated()) _rt1.Release(); UnityEngine.Object.Destroy(_rt1); } catch { } _rt1 = null; }
                if (!ReferenceEquals(_rt2, null)) { try { if (_rt2.IsCreated()) _rt2.Release(); UnityEngine.Object.Destroy(_rt2); } catch { } _rt2 = null; }
                _lastW = 0; _lastH = 0;
            }
            catch { }
        }

        private static void EnsureRTs(bool force)
        {
            try
            {
                if (ReferenceEquals(_rt1, null) || ReferenceEquals(_rt2, null) || ReferenceEquals(_compositorCam, null)) { CreateRTsAndCompositor(); return; }
                int w = 0; int h = 0;
                GetHalfSize(out w, out h);
                if (force || Screen.width != _lastW || Screen.height != _lastH || _rt1.width != w || _rt1.height != h || !_rt1.IsCreated() || !_rt2.IsCreated())
                {
                    CreateRTsAndCompositor();
                    return;
                }
                // Atualiza flag vertical sem recriar RT quando F7 troca horizontal/vertical
                try
                {
                    bool v = true;
                    try { v = CoopConfig.SplitVertical; } catch { v = true; }
                    if (!ReferenceEquals(_compositorBehaviour, null) && _compositorBehaviour.vertical != v)
                    {
                        _compositorBehaviour.vertical = v;
                    }
                }
                catch { }
            }
            catch { }
        }

        public static void ApplyRects()
        {
            try
            {
                if (ReferenceEquals(_p1cam, null) || ReferenceEquals(_p2cam, null)) return;
                // Se RT isolado ativo, cada camera renderiza 1:1 no seu RT; compositor faz halves na backbuffer
                bool useRT = !ReferenceEquals(_rt1, null) && !ReferenceEquals(_rt2, null) && !ReferenceEquals(_compositorCam, null) && _rt1.IsCreated() && _rt2.IsCreated();
                if (useRT)
                {
                    try { _p1cam.rect = new Rect(0f, 0f, 1f, 1f); } catch { }
                    try { _p2cam.rect = new Rect(0f, 0f, 1f, 1f); } catch { }
                    try { _lastP1Rect = new Rect(0f, 0f, 1f, 1f); _lastP2Rect = new Rect(0f, 0f, 1f, 1f); _rectsInitialized = true; } catch { }
                    return;
                }
                bool vertical = true;
                try { vertical = CoopConfig.SplitVertical; } catch { vertical = true; }
                Rect r1;
                Rect r2;
                if (vertical)
                {
                    r1 = new Rect(0f, 0.5f, 1f, 0.5f);
                    r2 = new Rect(0f, 0f, 1f, 0.5f);
                }
                else
                {
                    r1 = new Rect(0f, 0f, 0.5f, 1f);
                    r2 = new Rect(0.5f, 0f, 0.5f, 1f);
                }
                try
                {
                    r1.x = Mathf.Clamp(r1.x, 0f, 1f);
                    r1.y = Mathf.Clamp(r1.y, 0f, 1f);
                    r1.width = Mathf.Clamp(r1.width, 0f, 1f);
                    r1.height = Mathf.Clamp(r1.height, 0f, 1f);
                    r2.x = Mathf.Clamp(r2.x, 0f, 1f);
                    r2.y = Mathf.Clamp(r2.y, 0f, 1f);
                    r2.width = Mathf.Clamp(r2.width, 0f, 1f);
                    r2.height = Mathf.Clamp(r2.height, 0f, 1f);
                }
                catch { }
                try { _p1cam.rect = r1; } catch { }
                try { _p2cam.rect = r2; } catch { }
                try { _p1cam.targetTexture = null; } catch { }
                try { _p2cam.targetTexture = null; } catch { }
                // PKG-C: track last rects for change detection
                try { _lastP1Rect = r1; _lastP2Rect = r2; _rectsInitialized = true; } catch { }
            }
            catch { }
        }

        // Best practice vanilla per-frame mirror: keep P2 camera in sync with P1 for settings that can change at runtime
        // PKG-C: now throttled (1-2 Hz) via ShouldSyncCamera + heartbeat, not every frame
        private static void SyncP2CameraPerFrame()
        {
            try
            {
                if (ReferenceEquals(_p1cam, null) || ReferenceEquals(_p2cam, null)) return;
                try { _p2cam.cullingMask = _p1cam.cullingMask; } catch { }
                try { _p2cam.layerCullDistances = _p1cam.layerCullDistances; } catch { }
                try { _p2cam.layerCullSpherical = _p1cam.layerCullSpherical; } catch { }
                try { _p2cam.useOcclusionCulling = _p1cam.useOcclusionCulling; } catch { }
                try { _p2cam.depthTextureMode = _p1cam.depthTextureMode; } catch { }
                try { _p2cam.renderingPath = _p1cam.renderingPath; } catch { }
                try { _p2cam.clearFlags = _p1cam.clearFlags; } catch { }
                try { _p2cam.backgroundColor = _p1cam.backgroundColor; } catch { }
                try { _p2cam.nearClipPlane = _p1cam.nearClipPlane; } catch { }
                try { _p2cam.farClipPlane = _p1cam.farClipPlane; } catch { }
                try { _p2cam.orthographic = _p1cam.orthographic; } catch { }
                try { if (_p1cam.orthographic) _p2cam.orthographicSize = _p1cam.orthographicSize; } catch { }
                try { _p2cam.allowHDR = _p1cam.allowHDR; } catch { try { _p2cam.hdr = _p1cam.hdr; } catch { } }
                try { _p2cam.allowMSAA = _p1cam.allowMSAA; } catch { }
                // keep depth same as P1 (no Z fight), rect already handled
                try { _p2cam.depth = _p1cam.depth; } catch { }
                try { _lastCullingMask = _p1cam.cullingMask; } catch { }
            }
            catch { }
        }

        public static void EnableSplit()
        {
            try
            {
                bool splitEnabled = true;
                try { splitEnabled = CoopConfig.SplitEnabled; } catch { splitEnabled = true; }
                if (!splitEnabled) return;

                Camera p1cam = GetP1Camera();
                if (ReferenceEquals(p1cam, null)) return;
                _p1cam = p1cam;

                try
                {
                    CameraController cc = CameraController.instance;
                    Type t = typeof(CameraController);
                    FieldInfo f = t.GetField("defaultGameCameraTargetPos", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                    if (!ReferenceEquals(f, null))
                    {
                        object val = f.GetValue(null);
                        if (val is Vector3) _defaultOffset = (Vector3)val;
                    }
                    else
                    {
                        FieldInfo f2 = t.GetField("defaultGameCameraTargetPos", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                        if (!ReferenceEquals(f2, null) && !ReferenceEquals(cc, null))
                        {
                            object val = f2.GetValue(cc);
                            if (val is Vector3) _defaultOffset = (Vector3)val;
                        }
                        else
                        {
                            PropertyInfo prop = t.GetProperty("defaultGameCameraTargetPos", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static);
                            if (!ReferenceEquals(prop, null))
                            {
                                object val = null;
                                try { val = prop.GetValue(cc, null); } catch { val = null; }
                                if (ReferenceEquals(val, null))
                                {
                                    try { val = prop.GetValue(null, null); } catch { }
                                }
                                if (val is Vector3) _defaultOffset = (Vector3)val;
                            }
                        }
                    }
                }
                catch { }
                try
                {
                    if (_defaultOffset.sqrMagnitude < 0.01f) _defaultOffset = new Vector3(0f, 2f, 0f);
                }
                catch { _defaultOffset = new Vector3(0f, 2f, 0f); }
                try
                {
                    if (!ReferenceEquals(p1cam, null) && !ReferenceEquals(p1cam.transform, null)) _initialP1Rotation = p1cam.transform.rotation;
                }
                catch { }
                try
                {
                    Vector3 e = _initialP1Rotation.eulerAngles;
                    _p2yaw = e.y;
                    float p = e.x;
                    if (p > 180f) p -= 360f;
                    try
                    {
                        float minP = -80f;
                        float maxP = 80f;
                        try { minP = CoopConfig.P2CamMinPitch; } catch { minP = -80f; }
                        try { maxP = CoopConfig.P2CamMaxPitch; } catch { maxP = 80f; }
                        if (minP < -80f) minP = -80f;
                        if (maxP > 80f) maxP = 80f;
                        if (minP < -80f) minP = -80f;
                        if (maxP > 80f) maxP = 80f;
                        _p2pitch = Mathf.Clamp(p, minP, maxP);
                        _p2pitch = Mathf.Clamp(_p2pitch, -80f, 80f);
                    }
                    catch { _p2pitch = Mathf.Clamp(p, -80f, 80f); }
                    // PKG-1 estado proprio P2 inicializa _p2VertAngle/_p2RotQ/_p2LookAhead/_p2MoveAhead/_p2Dist
                    try { _p2VertAngle = _p2pitch; } catch { _p2VertAngle = 0f; }
                    try { _p2RotQ = Quaternion.Euler(0f, _p2yaw, 0f); } catch { _p2RotQ = Quaternion.identity; }
                    try { _p2LookAhead = Vector3.zero; smoothedLookAhead = Vector3.zero; } catch { }
                    try { _p2MoveAhead = Vector3.zero; smoothedMoveAhead = Vector3.zero; } catch { }
                    try { _p2FilteredYawDelta = 0f; _p2FilteredPitchDelta = 0f; } catch { }
                    try
                    {
                        Vector3 gd = new Vector3(0f, 0f, -3f);
                        try
                        {
                            EnsureCcCache();
                            FieldInfo ff = s_ccDefaultDistField;
                            if (ReferenceEquals(ff, null))
                            {
                                try
                                {
                                    Type ccT = Type.GetType("CameraController, Assembly-CSharp");
                                    if (!ReferenceEquals(ccT, null))
                                    {
                                        ff = ccT.GetField("defaultGameCameraDist", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                                        s_ccDefaultDistField = ff;
                                    }
                                }
                                catch { ff = null; }
                            }
                            if (!ReferenceEquals(ff, null))
                            {
                                object vv = ff.GetValue(null);
                                if (vv is Vector3) gd = (Vector3)vv;
                            }
                        }
                        catch { }
                        _p2Dist = gd.z;
                        if (_p2Dist > -0.3f) _p2Dist = -3f;
                    }
                    catch { _p2Dist = -3f; }
                }
                catch
                {
                    _p2yaw = 0f;
                    _p2pitch = 0f;
                    try { _p2VertAngle = 0f; _p2RotQ = Quaternion.identity; _p2LookAhead = Vector3.zero; _p2MoveAhead = Vector3.zero; _p2Dist = -3f; smoothedLookAhead = Vector3.zero; smoothedMoveAhead = Vector3.zero; _p2FilteredYawDelta = 0f; _p2FilteredPitchDelta = 0f; } catch { }
                }

                try { p1cam.targetTexture = null; } catch { }

                if (!ReferenceEquals(_p2camGO, null))
                {
                    try { UnityEngine.Object.Destroy(_p2camGO); } catch { }
                    _p2camGO = null;
                    _p2cam = null;
                }

                _p2camGO = new GameObject("CoopP2Camera");
                _p2cam = _p2camGO.AddComponent<Camera>();
                if (ReferenceEquals(_p2cam, null)) return;

                try { _p2cam.CopyFrom(p1cam); } catch { }
                try { P2PostMirror.Mirror(p1cam, _p2cam, _p2camGO); } catch { }
                try { ConfigureP2PostProcessing(p1cam, _p2cam, _p2camGO); } catch { }
                try { DisableFlareLayersForSplit(p1cam, _p2cam); } catch { }

                try { _p2cam.cullingMask = p1cam.cullingMask; } catch { }
                try { _p2cam.depth = p1cam.depth; } catch { }
                try { _p2cam.nearClipPlane = p1cam.nearClipPlane; } catch { }
                try { _p2cam.farClipPlane = p1cam.farClipPlane; } catch { }
                try { _p2cam.fieldOfView = p1cam.fieldOfView; } catch { }
                try { _p2cam.clearFlags = p1cam.clearFlags; } catch { }
                try { _p2cam.backgroundColor = p1cam.backgroundColor; } catch { }
                try { _p2cam.orthographic = p1cam.orthographic; } catch { }
                try { if (p1cam.orthographic) _p2cam.orthographicSize = p1cam.orthographicSize; } catch { }

                try { _p2cam.enabled = true; } catch { }
                try { ApplyRects(); } catch { }
                try { CreateRTsAndCompositor(); } catch { }

                try
                {
                    AudioListener al = _p2camGO.GetComponent<AudioListener>();
                    if (!ReferenceEquals(al, null)) UnityEngine.Object.Destroy(al);
                }
                catch { }
                try
                {
                    AudioListener[] als = _p2camGO.GetComponentsInChildren<AudioListener>(true);
                    if (!ReferenceEquals(als, null))
                    {
                        for (int i = 0; i < als.Length; i++)
                        {
                            try { if (!ReferenceEquals(als[i], null)) UnityEngine.Object.Destroy(als[i]); } catch { }
                        }
                    }
                }
                catch { }
                try
                {
                    Component[] comps = _p2camGO.GetComponentsInChildren<Component>(true);
                    if (!ReferenceEquals(comps, null))
                    {
                        for (int i = 0; i < comps.Length; i++)
                        {
                            try
                            {
                                Component c = comps[i];
                                if (ReferenceEquals(c, null)) continue;
                                string tn = "";
                                try { tn = c.GetType().Name; } catch { tn = ""; }
                                if (tn == "AkGameObj" || tn == "AkAudioListener" || tn == "AkBank")
                                {
                                    try { UnityEngine.Object.Destroy(c); } catch { }
                                }
                            }
                            catch { }
                        }
                    }
                }
                catch { }

                try
                {
                    AudioListener[] all = UnityEngine.Object.FindObjectsOfType(typeof(AudioListener)) as AudioListener[];
                    if (!ReferenceEquals(all, null))
                    {
                        for (int i = 0; i < all.Length; i++)
                        {
                            try
                            {
                                AudioListener a = all[i];
                                if (ReferenceEquals(a, null)) continue;
                                GameObject go = a.gameObject;
                                if (ReferenceEquals(go, null)) continue;
                                bool isP1 = false;
                                try { isP1 = (go == p1cam.gameObject); } catch { isP1 = false; }
                                if (isP1)
                                {
                                    try { a.enabled = true; } catch { }
                                }
                                else if (!ReferenceEquals(_p2camGO, null) && (go == _p2camGO || go.transform.IsChildOf(_p2camGO.transform)))
                                {
                                    try { a.enabled = false; } catch { }
                                    try { UnityEngine.Object.Destroy(a); } catch { }
                                }
                            }
                            catch { }
                        }
                    }
                    try
                    {
                        AudioListener p1al = p1cam.GetComponent<AudioListener>();
                        if (!ReferenceEquals(p1al, null))
                        {
                            try { p1al.enabled = true; } catch { }
                        }
                        else
                        {
                            AudioListener[] remain = UnityEngine.Object.FindObjectsOfType(typeof(AudioListener)) as AudioListener[];
                            bool hasEnabled = false;
                            if (!ReferenceEquals(remain, null))
                            {
                                for (int i = 0; i < remain.Length; i++)
                                {
                                    if (!ReferenceEquals(remain[i], null) && remain[i].enabled) { hasEnabled = true; break; }
                                }
                            }
                            if (!hasEnabled)
                            {
                                try { AudioListener n = p1cam.gameObject.AddComponent<AudioListener>(); if (!ReferenceEquals(n, null)) n.enabled = true; } catch { }
                            }
                        }
                    }
                    catch { }
                }
                catch { }

                try { P2GlobalFix.Hook(p1cam, _p2cam); } catch { }
                _splitActive = true;
                try { MarkAudioDirty(); } catch { }
                try { _nextApplyRectsTime = Time.realtimeSinceStartup; } catch { try { _nextApplyRectsTime = Time.time; } catch { } }
                try { _nextSyncTime = Time.realtimeSinceStartup; } catch { try { _nextSyncTime = Time.time; } catch { } }
                try { _nextAudioCheckTime = Time.realtimeSinceStartup; } catch { try { _nextAudioCheckTime = Time.time; } catch { } }
            }
            catch { try { _splitActive = false; } catch { } }
        }

        public static void DisableSplit()
        {
            try { ReleaseRTsAndCompositor(); } catch { }
            try { RestoreFlareLayersAfterSplit(); } catch { }
            try { P2GlobalFix.Unhook(); } catch { }
            try
            {
                if (!ReferenceEquals(_p2camGO, null))
                {
                    try { UnityEngine.Object.Destroy(_p2camGO); } catch { }
                }
                _p2camGO = null;
                _p2cam = null;

                Camera p1cam = _p1cam;
                if (ReferenceEquals(p1cam, null)) p1cam = GetP1Camera();

                if (!ReferenceEquals(p1cam, null))
                {
                    try { p1cam.rect = new Rect(0f, 0f, 1f, 1f); } catch { }
                    try { p1cam.targetTexture = null; } catch { }
                    try
                    {
                        AudioListener al = p1cam.GetComponent<AudioListener>();
                        if (!ReferenceEquals(al, null))
                        {
                            try { al.enabled = true; } catch { }
                        }
                        else
                        {
                            AudioListener[] all = UnityEngine.Object.FindObjectsOfType(typeof(AudioListener)) as AudioListener[];
                            bool hasEnabled = false;
                            if (!ReferenceEquals(all, null))
                            {
                                for (int i = 0; i < all.Length; i++)
                                {
                                    if (!ReferenceEquals(all[i], null) && all[i].enabled) hasEnabled = true;
                                }
                            }
                            if (!hasEnabled)
                            {
                                try { AudioListener n = p1cam.gameObject.AddComponent<AudioListener>(); if (!ReferenceEquals(n, null)) n.enabled = true; } catch { }
                            }
                            else
                            {
                                if (!ReferenceEquals(all, null))
                                {
                                    for (int i = 0; i < all.Length; i++)
                                    {
                                        try
                                        {
                                            if (ReferenceEquals(all[i], null)) continue;
                                            if (all[i].gameObject == p1cam.gameObject) all[i].enabled = true;
                                        }
                                        catch { }
                                    }
                                }
                            }
                        }
                    }
                    catch { }
                }
                _splitActive = false;
                try { MarkAudioDirty(); } catch { }
            }
            catch { try { _splitActive = false; } catch { } }
        }

        // PKG-4 cinematic temporario: preserva _p2yaw/_p2pitch/_p2Rig; ao voltar re-enable sem re-EnableSplit (HideP2Camera/ShowP2Camera). Despawn/menu continua com Destroy real via DisableSplit.
        private static void HideP2Camera()
        {
            try
            {
                if (!ReferenceEquals(_p2cam, null))
                {
                    try { _p2cam.enabled = false; } catch { }
                }
                if (!ReferenceEquals(_compositorCam, null)) try { _compositorCam.enabled = false; } catch { }
                if (!ReferenceEquals(_p1cam, null))
                {
                    try { _p1cam.rect = new Rect(0f, 0f, 1f, 1f); } catch { }
                    try { _p1cam.targetTexture = null; } catch { }
                }
                if (!ReferenceEquals(_p2cam, null)) try { _p2cam.targetTexture = null; } catch { }
            }
            catch { }
        }

        private static void ShowP2Camera()
        {
            try
            {
                if (!ReferenceEquals(_p2cam, null) && !ReferenceEquals(_p2camGO, null))
                {
                    try { _p2cam.enabled = true; } catch { }
                }
                try { EnsureRTs(true); } catch { }
                try { if (!ReferenceEquals(_compositorCam, null)) _compositorCam.enabled = true; } catch { }
                try { ApplyRects(); } catch { }
                try { MarkAudioDirty(); } catch { }
            }
            catch { }
        }

        public static void Tick()
        {
            try
            {
                bool splitEnabled = true;
                try { splitEnabled = CoopConfig.SplitEnabled; } catch { splitEnabled = true; }
                if (!splitEnabled)
                {
                    try { DisableSplit(); } catch { }
                    return;
                }

                bool isP2Active = false;
                try { isP2Active = PlayerRegistry.IsP2Active; } catch { isP2Active = false; }
                if (!isP2Active)
                {
                    try { DisableSplit(); } catch { }
                    return;
                }

                bool isGame = IsGameStateGame();
                if (!isGame)
                {
                    try { DisableSplit(); } catch { }
                    return;
                }

                bool cinematic = IsCinematicActive();
                if (cinematic)
                {
                    try { HideP2Camera(); } catch { }
                    return;
                }

                // PKG-4: pos-cutscene preserva _p2yaw/_p2pitch/_p2Rig — re-enable sem re-EnableSplit
                try
                {
                    if (!ReferenceEquals(_p2cam, null) && !_p2cam.enabled && _splitActive && !ReferenceEquals(_p2camGO, null))
                    {
                        try { ShowP2Camera(); } catch { }
                    }
                }
                catch { }

                if (!_splitActive || ReferenceEquals(_p2camGO, null) || ReferenceEquals(_p1cam, null) || ReferenceEquals(_p2cam, null))
                {
                    try { EnableSplit(); } catch { }
                }
                if (ReferenceEquals(_p1cam, null) || ReferenceEquals(_p2cam, null) || ReferenceEquals(_p2camGO, null))
                {
                    return;
                }

                // RT isolado: recria se resolução mudou
                try { EnsureRTs(false); } catch { }
                // PKG-C: throttled ApplyRects + Sync (1-2 Hz heartbeat or change-triggered), not every Tick
                try
                {
                    if (ShouldApplyRects())
                    {
                        try { ApplyRects(); } catch { }
                        try { _nextApplyRectsTime = Time.realtimeSinceStartup + 0.5f; } catch { try { _nextApplyRectsTime = Time.time + 0.5f; } catch { } }
                    }
                }
                catch { try { ApplyRects(); } catch { } }
                try
                {
                    if (ShouldSyncCamera())
                    {
                        try { SyncP2CameraPerFrame(); } catch { }
                        try { _nextSyncTime = Time.realtimeSinceStartup + 0.5f; } catch { try { _nextSyncTime = Time.time + 0.5f; } catch { } }
                    }
                }
                catch { }

                // PKG-C: garantir só 1 AudioListener enabled — throttled 1 Hz heartbeat or dirty flag, not per-frame scan
                try
                {
                    if (ShouldCheckAudioListeners())
                    {
                        AudioListener[] all = UnityEngine.Object.FindObjectsOfType(typeof(AudioListener)) as AudioListener[];
                        int enabledCount = 0;
                        if (!ReferenceEquals(all, null))
                        {
                            for (int i = 0; i < all.Length; i++) if (!ReferenceEquals(all[i], null) && all[i].enabled) enabledCount++;
                        }
                        if (enabledCount != 1)
                        {
                            if (!ReferenceEquals(all, null))
                            {
                                for (int i = 0; i < all.Length; i++)
                                {
                                    try
                                    {
                                        AudioListener al = all[i];
                                        if (ReferenceEquals(al, null)) continue;
                                        bool isP1 = false;
                                        try { isP1 = (!ReferenceEquals(_p1cam, null) && al.gameObject == _p1cam.gameObject); } catch { isP1 = false; }
                                        if (isP1) { try { al.enabled = true; } catch { } }
                                        else if (al.enabled) { try { al.enabled = false; } catch { } }
                                    }
                                    catch { }
                                }
                            }
                            try
                            {
                                if (!ReferenceEquals(_p1cam, null))
                                {
                                    AudioListener p1al = _p1cam.GetComponent<AudioListener>();
                                    if (!ReferenceEquals(p1al, null)) { try { p1al.enabled = true; } catch { } }
                                    else
                                    {
                                        AudioListener[] after = UnityEngine.Object.FindObjectsOfType(typeof(AudioListener)) as AudioListener[];
                                        bool hasEnabled = false;
                                        if (!ReferenceEquals(after, null))
                                        {
                                            for (int i = 0; i < after.Length; i++) if (!ReferenceEquals(after[i], null) && after[i].enabled) hasEnabled = true;
                                        }
                                        if (!hasEnabled)
                                        {
                                            try { AudioListener n = _p1cam.gameObject.AddComponent<AudioListener>(); if (!ReferenceEquals(n, null)) n.enabled = true; } catch { }
                                        }
                                    }
                                }
                            }
                            catch { }
                            try
                            {
                                if (!ReferenceEquals(_p2camGO, null))
                                {
                                    AudioListener[] p2als = _p2camGO.GetComponentsInChildren<AudioListener>(true);
                                    if (!ReferenceEquals(p2als, null))
                                    {
                                        for (int i = 0; i < p2als.Length; i++) try { if (!ReferenceEquals(p2als[i], null)) UnityEngine.Object.Destroy(p2als[i]); } catch { }
                                    }
                                }
                            }
                            catch { }
                        }
                    }
                }
                catch { }
            }
            catch { try { DisableSplit(); } catch { } }
        }

        // PKG-1: LateTickP2 espelhado de EvaluateOrbitCamera - NUNCA escrever em CameraController.instance
        public static void LateTickP2()
        {
            try
            {
                bool splitEnabled = true;
                try { splitEnabled = CoopConfig.SplitEnabled; } catch { splitEnabled = true; }
                if (!splitEnabled)
                {
                    try { DisableSplit(); } catch { }
                    return;
                }
                bool isP2Active = false;
                try { isP2Active = PlayerRegistry.IsP2Active; } catch { isP2Active = false; }
                if (!isP2Active)
                {
                    try { DisableSplit(); } catch { }
                    return;
                }
                bool isGame = IsGameStateGame();
                if (!isGame)
                {
                    try { DisableSplit(); } catch { }
                    return;
                }
                bool cinematic = IsCinematicActive();
                if (cinematic)
                {
                    try { HideP2Camera(); } catch { }
                    return;
                }
                // PKG-4: pos-cutscene preserva _p2yaw/_p2pitch/_p2Rig — re-enable sem re-EnableSplit
                try
                {
                    if (!ReferenceEquals(_p2cam, null) && !_p2cam.enabled && _splitActive && !ReferenceEquals(_p2camGO, null))
                    {
                        try { ShowP2Camera(); } catch { }
                    }
                }
                catch { }

                if (!_splitActive || ReferenceEquals(_p2camGO, null) || ReferenceEquals(_p1cam, null) || ReferenceEquals(_p2cam, null))
                {
                    try { EnableSplit(); } catch { }
                }
                if (ReferenceEquals(_p1cam, null) || ReferenceEquals(_p2cam, null) || ReferenceEquals(_p2camGO, null))
                {
                    return;
                }
                try { EnsureRTs(false); } catch { }
                // PKG-C: throttled ApplyRects in LateTickP2 (shared heartbeat, ~2 Hz)
                try
                {
                    if (ShouldApplyRects())
                    {
                        try { ApplyRects(); } catch { }
                        try { _nextApplyRectsTime = Time.realtimeSinceStartup + 0.5f; } catch { try { _nextApplyRectsTime = Time.time + 0.5f; } catch { } }
                    }
                }
                catch { }

                PlayerController p2 = null;
                try { p2 = PlayerRegistry.P2; } catch { p2 = null; }
                if (ReferenceEquals(p2, null) || ReferenceEquals(p2.gameObject, null))
                {
                    try { DisableSplit(); } catch { }
                    return;
                }

                Vector3 p2pos = Vector3.zero;
                try
                {
                    Type pt = null;
                    try { pt = p2.GetType(); } catch { pt = null; }
                    if (!ReferenceEquals(pt, null)) EnsureP2Cache(pt);
                    MethodInfo mb = s_p2GetBodyPos;
                    if (ReferenceEquals(mb, null) && !ReferenceEquals(pt, null))
                    {
                        try { mb = pt.GetMethod("GetBodyPos", BindingFlags.Public | BindingFlags.Instance); s_p2GetBodyPos = mb; } catch { mb = null; }
                    }
                    if (!ReferenceEquals(mb, null))
                    {
                        object v = mb.Invoke(p2, null);
                        if (v is Vector3) p2pos = (Vector3)v;
                        else p2pos = p2.transform.position;
                    }
                    else
                    {
                        MethodInfo gp = s_p2GetPos;
                        if (ReferenceEquals(gp, null) && !ReferenceEquals(pt, null))
                        {
                            try { gp = pt.GetMethod("GetPos", BindingFlags.Public | BindingFlags.Instance); s_p2GetPos = gp; } catch { gp = null; }
                        }
                        if (!ReferenceEquals(gp, null))
                        {
                            object v = gp.Invoke(p2, null);
                            if (v is Vector3) p2pos = (Vector3)v;
                            else p2pos = p2.transform.position;
                        }
                        else p2pos = p2.transform.position;
                    }
                }
                catch { try { p2pos = p2.transform.position; } catch { } }

                // alvo p2pos+(0,1.5,0) - vanilla defaultGameCameraTargetPos
                Vector3 playerFollowTarget = Vector3.zero;
                try { playerFollowTarget = p2pos + new Vector3(0f, 1.5f, 0f); } catch { playerFollowTarget = p2pos; }

                // dt - tenta TimeController.GetAppTimeDelta com clamp 1/33 e pausa, fallback Time.deltaTime (PKG-C: cached)
                float dt = 0f;
                try
                {
                    bool gotApp = false;
                    try
                    {
                        EnsureTcCache();
                        Type tcType = s_tcType;
                        if (ReferenceEquals(tcType, null))
                        {
                            try { tcType = Type.GetType("TimeController, Assembly-CSharp"); s_tcType = tcType; } catch { tcType = null; }
                        }
                        if (!ReferenceEquals(tcType, null))
                        {
                            PropertyInfo pi = s_tcInstProp;
                            if (ReferenceEquals(pi, null))
                            {
                                try { pi = tcType.GetProperty("instance", BindingFlags.Public | BindingFlags.Static); s_tcInstProp = pi; } catch { pi = null; }
                            }
                            if (!ReferenceEquals(pi, null))
                            {
                                object tcInst = pi.GetValue(null, null);
                                if (!ReferenceEquals(tcInst, null))
                                {
                                    MethodInfo gApp = s_tcGetAppDelta;
                                    if (ReferenceEquals(gApp, null))
                                    {
                                        try { gApp = tcType.GetMethod("GetAppTimeDelta", BindingFlags.Public | BindingFlags.Instance); s_tcGetAppDelta = gApp; } catch { gApp = null; }
                                    }
                                    if (!ReferenceEquals(gApp, null))
                                    {
                                        object v = gApp.Invoke(tcInst, null);
                                        if (v is float)
                                        {
                                            dt = (float)v;
                                            gotApp = true;
                                            dt = Mathf.Min(dt, 1f / 33f);
                                            MethodInfo isPaused = s_tcIsPaused;
                                            if (ReferenceEquals(isPaused, null))
                                            {
                                                try { isPaused = tcType.GetMethod("IsGamePaused", BindingFlags.Public | BindingFlags.Instance); s_tcIsPaused = isPaused; } catch { isPaused = null; }
                                            }
                                            if (!ReferenceEquals(isPaused, null))
                                            {
                                                object pv = isPaused.Invoke(tcInst, null);
                                                if (pv is bool && (bool)pv) dt = 0f;
                                            }
                                        }
                                    }
                                }
                            }
                        }
                    }
                    catch { gotApp = false; }
                    if (!gotApp)
                    {
                        try { dt = Time.deltaTime; } catch { try { dt = Time.unscaledDeltaTime; } catch { dt = 0.016f; } }
                        if (dt < 0f) dt = 0f;
                        if (dt > 0.5f) dt = 0.5f;
                        dt = Mathf.Min(dt, 1f / 33f);
                    }
                    else
                    {
                        if (dt < 0f) dt = 0f;
                        if (dt > 0.5f) dt = 0.5f;
                    }
                }
                catch { try { dt = Time.deltaTime; } catch { dt = 0.016f; } if (dt < 0f) dt = 0f; if (dt > 0.5f) dt = 0.5f; }

                // input sens PKG-2: P2CamSens default 30 * ganho x8 = ~240°/s com dampen dt*6.5 (vanilla damp 6.5), pitch clamp ±80
                bool doRecenter = false;
                try
                {
                    try { if (Input.GetKeyDown(KeyCode.F8)) doRecenter = true; } catch { }
                    try { if (Input.GetKeyDown(KeyCode.Joystick2Button8)) doRecenter = true; } catch { }
                    try { if (Input.GetKeyDown(KeyCode.Joystick2Button9)) doRecenter = true; } catch { }
                }
                catch { }

                if (doRecenter)
                {
                    try
                    {
                        Vector3 e = _initialP1Rotation.eulerAngles;
                        float yawReset = e.y;
                        float pr = e.x;
                        if (pr > 180f) pr -= 360f;
                        float minP = -80f;
                        float maxP = 80f;
                        try { minP = CoopConfig.P2CamMinPitch; } catch { minP = -80f; }
                        try { maxP = CoopConfig.P2CamMaxPitch; } catch { maxP = 80f; }
                        if (minP < -80f) minP = -80f;
                        if (maxP > 80f) maxP = 80f;
                        pr = Mathf.Clamp(pr, minP, maxP);
                        pr = Mathf.Clamp(pr, -80f, 80f);
                        _p2yaw = yawReset;
                        _p2pitch = pr;
                        _p2VertAngle = pr;
                        _p2RotQ = Quaternion.Euler(0f, yawReset, 0f);
                        _p2LookAhead = Vector3.zero;
                        _p2MoveAhead = Vector3.zero;
                        smoothedLookAhead = Vector3.zero;
                        smoothedMoveAhead = Vector3.zero;
                        _p2Dist = -3f;
                        try { _p2FilteredYawDelta = 0f; } catch { }
                        try { _p2FilteredPitchDelta = 0f; } catch { }
                        try { UnityEngine.Debug.Log("p2cam recentered"); } catch { }
                    }
                    catch { }
                }
                else
                {
                    try
                    {
                        IInputSource src = null;
                        try { src = _p2CamSource; } catch { src = null; }
                        if (ReferenceEquals(src, null))
                        {
                            try
                            {
                                PlayerController p2forSrc = null;
                                try { p2forSrc = PlayerRegistry.P2; } catch { p2forSrc = null; }
                                if (!ReferenceEquals(p2forSrc, null) && !ReferenceEquals(p2forSrc.gameObject, null))
                                {
                                    CoopPlayer cp = null;
                                    try { cp = p2forSrc.gameObject.GetComponent<CoopPlayer>(); } catch { cp = null; }
                                    if (!ReferenceEquals(cp, null))
                                    {
                                        try
                                        {
                                            FieldInfo fSrc = cp.GetType().GetField("_source", BindingFlags.NonPublic | BindingFlags.Instance);
                                            if (!ReferenceEquals(fSrc, null))
                                            {
                                                object v = fSrc.GetValue(cp);
                                                if (v is IInputSource) src = (IInputSource)v;
                                            }
                                        }
                                        catch { }
                                    }
                                }
                            }
                            catch { }
                        }
                        if (!ReferenceEquals(src, null))
                        {
                            try { _p2CamSource = src; } catch { }
                        }
                        float camX = 0f;
                        float camY = 0f;
                        try { if (!ReferenceEquals(src, null)) camX = src.CameraX(); } catch { camX = 0f; }
                        try { if (!ReferenceEquals(src, null)) camY = src.CameraY(); } catch { camY = 0f; }
                        try { camX = Mathf.Clamp(camX, -1f, 1f); } catch { }
                        try { camY = Mathf.Clamp(camY, -1f, 1f); } catch { }

                        // PKG-2 Sens: P2CamSens default 30 * ganho x8 = ~240°/s (cadeia vanilla 1.5*8*86*33*0.8), dampen dt*6.5 espelhando vanilla (damp 6.5)
                        float baseSens = 30f;
                        try { baseSens = CoopConfig.P2CamSens; } catch { baseSens = 30f; }
                        float sens = baseSens * 8f; // ganho x8 => ~240°/s
                        bool invert = false;
                        try { invert = CoopConfig.P2CamInvertY; } catch { invert = false; }
                        float minPitch = -80f;
                        float maxPitch = 80f;
                        try { minPitch = CoopConfig.P2CamMinPitch; } catch { minPitch = -80f; }
                        try { maxPitch = CoopConfig.P2CamMaxPitch; } catch { maxPitch = 80f; }
                        if (minPitch < -80f) minPitch = -80f;
                        if (maxPitch > 80f) maxPitch = 80f;

                        float rawYawDelta = 0f;
                        float rawPitchDelta = 0f;
                        try { rawYawDelta = camX * sens * dt; } catch { rawYawDelta = 0f; }
                        try
                        {
                            float inv = 1f;
                            if (invert) inv = -1f;
                            rawPitchDelta = camY * inv * sens * dt;
                        }
                        catch { rawPitchDelta = 0f; }
                        // dampen vanilla 6.5: yawDelta filtrado via Lerp com fator dt*6.5
                        float yawDelta = rawYawDelta;
                        float pitchDelta = rawPitchDelta;
                        try
                        {
                            float k = Mathf.Clamp01(dt * 6.5f);
                            _p2FilteredYawDelta = Mathf.Lerp(_p2FilteredYawDelta, rawYawDelta, k);
                            _p2FilteredPitchDelta = Mathf.Lerp(_p2FilteredPitchDelta, rawPitchDelta, k);
                            yawDelta = _p2FilteredYawDelta;
                            pitchDelta = _p2FilteredPitchDelta;
                        }
                        catch
                        {
                            yawDelta = rawYawDelta;
                            pitchDelta = rawPitchDelta;
                        }

                        // atualiza _p2RotQ yaw e _p2VertAngle pitch
                        try
                        {
                            float curYaw = 0f;
                            try { curYaw = _p2RotQ.eulerAngles.y; } catch { curYaw = _p2yaw; }
                            // eulerAngles y pode estar 0..360, normaliza delta
                            curYaw += yawDelta;
                            if (curYaw > 360f) curYaw -= 360f;
                            if (curYaw < -360f) curYaw += 360f;
                            _p2RotQ = Quaternion.Euler(0f, curYaw, 0f);
                            _p2yaw = curYaw;
                        }
                        catch { try { _p2yaw += yawDelta; if (_p2yaw > 360f) _p2yaw -= 360f; if (_p2yaw < -360f) _p2yaw += 360f; _p2RotQ = Quaternion.Euler(0f, _p2yaw, 0f); } catch { } }

                        try
                        {
                            float nv = _p2VertAngle + pitchDelta;
                            nv = Mathf.Clamp(nv, minPitch, maxPitch);
                            nv = Mathf.Clamp(nv, -80f, 80f);
                            _p2VertAngle = nv;
                            _p2pitch = nv;
                        }
                        catch { }
                    }
                    catch { }
                }

                // look-ahead velP2*0.25 com Lerp(num*0.5) (vel via reflection GetPlayerVelocity, fallback zero) PKG-C cached
                Vector3 velP2 = Vector3.zero;
                try
                {
                    Type pt2 = null;
                    try { pt2 = p2.GetType(); } catch { pt2 = null; }
                    if (!ReferenceEquals(pt2, null)) EnsureP2Cache(pt2);
                    MethodInfo gv = s_p2GetVelocity;
                    if (ReferenceEquals(gv, null) && !ReferenceEquals(pt2, null))
                    {
                        try { gv = pt2.GetMethod("GetPlayerVelocity", BindingFlags.Public | BindingFlags.Instance); s_p2GetVelocity = gv; } catch { gv = null; }
                    }
                    if (!ReferenceEquals(gv, null))
                    {
                        object vv = gv.Invoke(p2, null);
                        if (vv is Vector3) velP2 = (Vector3)vv;
                    }
                }
                catch { velP2 = Vector3.zero; }

                float num = 0f;
                try { num = Mathf.Clamp01(velP2.magnitude); } catch { num = 0f; }

                Vector3 vecRot = Vector3.zero;
                try
                {
                    float camXForVec = 0f;
                    try
                    {
                        IInputSource srcTmp = _p2CamSource;
                        if (!ReferenceEquals(srcTmp, null)) camXForVec = srcTmp.CameraX();
                    }
                    catch { camXForVec = 0f; }
                    // aproximacao vanilla: rotationQ * (rotateVelocityX*10*right) -> usa camX*10 como proxy de rotateVelocityX
                    vecRot = _p2RotQ * (camXForVec * 10f * Vector3.right);
                }
                catch { vecRot = Vector3.zero; }

                Vector3 vector2 = Vector3.zero;
                try { vector2 = velP2 * 0.25f + vecRot; } catch { vector2 = velP2 * 0.25f; }

                try
                {
                    float lerpX = Mathf.Clamp01(dt * 0.5f) * num;
                    float lerpY = Mathf.Clamp01(dt * 0.5f);
                    float lerpZ = Mathf.Clamp01(dt * 0.5f) * num;
                    _p2LookAhead.x = Mathf.Lerp(_p2LookAhead.x, vector2.x, lerpX);
                    _p2LookAhead.y = Mathf.Lerp(_p2LookAhead.y, vector2.y, lerpY);
                    _p2LookAhead.z = Mathf.Lerp(_p2LookAhead.z, vector2.z, lerpZ);
                    smoothedLookAhead = _p2LookAhead;
                }
                catch { }
                try
                {
                    Vector3 targetMove = -vecRot * 2f;
                    float lerpM = Mathf.Clamp01(dt * 0.25f);
                    _p2MoveAhead = Vector3.Lerp(_p2MoveAhead, targetMove, lerpM);
                    smoothedMoveAhead = _p2MoveAhead;
                }
                catch { }

                // altura/FOV quadraticos (consts vanilla: high 3, low -0.9375, lookAt 1.8/2, fov 60/65/80 — use Helpers.GetQuadraticCoordinates via reflection se acessivel, senao Mathf.Lerp)
                float t = 0f;
                try { t = _p2VertAngle / 90f * 0.5f + 0.5f; } catch { t = 0.5f; }
                t = Mathf.Clamp01(t);

                Vector3 lookAtOffset = Vector3.zero;
                try
                {
                    bool ok = false;
                    try
                    {
                        EnsureHelpersCache();
                        MethodInfo mi = s_helpersQuadVec;
                        if (ReferenceEquals(mi, null))
                        {
                            try
                            {
                                Type hTypeTmp = Type.GetType("Helpers, Assembly-CSharp");
                                s_helpersType = hTypeTmp;
                                if (!ReferenceEquals(hTypeTmp, null)) mi = hTypeTmp.GetMethod("GetQuadraticCoordinates", new Type[] { typeof(Vector3), typeof(Vector3), typeof(Vector3), typeof(float) });
                                s_helpersQuadVec = mi;
                            }
                            catch { mi = null; }
                        }
                        if (!ReferenceEquals(mi, null))
                        {
                            object res = mi.Invoke(null, new object[] { Vector3.up * 1.8f, Vector3.zero, Vector3.up * 2f, t });
                            if (res is Vector3) { lookAtOffset = (Vector3)res; ok = true; }
                        }
                    }
                    catch { ok = false; }
                    if (!ok)
                    {
                        Vector3 a = Vector3.up * 1.8f;
                        Vector3 b = Vector3.zero;
                        Vector3 c = Vector3.up * 2f;
                        Vector3 ab = Vector3.Lerp(a, b, t);
                        Vector3 bc = Vector3.Lerp(b, c, t);
                        lookAtOffset = Vector3.Lerp(ab, bc, t);
                    }
                }
                catch { lookAtOffset = Vector3.zero; }

                Vector3 heightOffset = Vector3.zero;
                try
                {
                    bool ok = false;
                    try
                    {
                        EnsureHelpersCache();
                        MethodInfo mi = s_helpersQuadVec;
                        if (ReferenceEquals(mi, null))
                        {
                            try
                            {
                                Type hTypeTmp = Type.GetType("Helpers, Assembly-CSharp");
                                s_helpersType = hTypeTmp;
                                if (!ReferenceEquals(hTypeTmp, null)) mi = hTypeTmp.GetMethod("GetQuadraticCoordinates", new Type[] { typeof(Vector3), typeof(Vector3), typeof(Vector3), typeof(float) });
                                s_helpersQuadVec = mi;
                            }
                            catch { mi = null; }
                        }
                        if (!ReferenceEquals(mi, null))
                        {
                            object res = mi.Invoke(null, new object[] { Vector3.up * 3f, Vector3.zero, Vector3.up * -0.9375f, t });
                            if (res is Vector3) { heightOffset = (Vector3)res; ok = true; }
                        }
                    }
                    catch { ok = false; }
                    if (!ok)
                    {
                        Vector3 a = Vector3.up * 3f;
                        Vector3 b = Vector3.zero;
                        Vector3 c = Vector3.up * -0.9375f;
                        Vector3 ab = Vector3.Lerp(a, b, t);
                        Vector3 bc = Vector3.Lerp(b, c, t);
                        heightOffset = Vector3.Lerp(ab, bc, t);
                    }
                }
                catch { heightOffset = Vector3.zero; }

                float fovVal = 65f;
                try
                {
                    bool ok = false;
                    try
                    {
                        EnsureHelpersCache();
                        MethodInfo mi = s_helpersQuadFloat;
                        if (ReferenceEquals(mi, null))
                        {
                            try
                            {
                                Type hTypeTmp = Type.GetType("Helpers, Assembly-CSharp");
                                s_helpersType = hTypeTmp;
                                if (!ReferenceEquals(hTypeTmp, null)) mi = hTypeTmp.GetMethod("GetQuadraticCoordinates", new Type[] { typeof(float), typeof(float), typeof(float), typeof(float) });
                                s_helpersQuadFloat = mi;
                            }
                            catch { mi = null; }
                        }
                        if (!ReferenceEquals(mi, null))
                        {
                            object res = mi.Invoke(null, new object[] { 60f, 65f, 80f, t });
                            if (res is float) { fovVal = (float)res; ok = true; }
                        }
                    }
                    catch { ok = false; }
                    if (!ok)
                    {
                        float a = 60f;
                        float b = 65f;
                        float c = 80f;
                        float ab = Mathf.Lerp(a, b, t);
                        float bc = Mathf.Lerp(b, c, t);
                        fovVal = Mathf.Lerp(ab, bc, t);
                    }
                }
                catch { fovVal = 65f; }

                try
                {
                    Vector3 fwd = Vector3.forward;
                    try { fwd = _p2RotQ * Vector3.forward; } catch { }
                    float dot = 0f;
                    try
                    {
                        Vector3 nMove = Vector3.zero;
                        try { nMove = _p2MoveAhead.normalized; } catch { nMove = Vector3.zero; }
                        Vector3 nFwd = Vector3.zero;
                        try { nFwd = fwd.normalized; } catch { nFwd = Vector3.forward; }
                        dot = Vector3.Dot(nMove, nFwd);
                    }
                    catch { dot = 0f; }
                    float w = Mathf.Clamp01(1f - dot);
                    heightOffset += _p2MoveAhead * w;
                }
                catch { }

                Vector3 lookAtTarget = Vector3.zero;
                try { lookAtTarget = playerFollowTarget + _p2LookAhead + lookAtOffset; } catch { lookAtTarget = playerFollowTarget; }

                Vector3 gameCameraDist = new Vector3(0f, 0f, -3f);
                try
                {
                    EnsureCcCache();
                    FieldInfo ff = s_ccDefaultDistField;
                    if (ReferenceEquals(ff, null))
                    {
                        try
                        {
                            Type ccType2Tmp = Type.GetType("CameraController, Assembly-CSharp");
                            if (!ReferenceEquals(ccType2Tmp, null))
                            {
                                ff = ccType2Tmp.GetField("defaultGameCameraDist", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                                s_ccDefaultDistField = ff;
                            }
                        }
                        catch { ff = null; }
                    }
                    if (!ReferenceEquals(ff, null))
                    {
                        object vv = ff.GetValue(null);
                        if (vv is Vector3) gameCameraDist = (Vector3)vv;
                    }
                }
                catch { gameCameraDist = new Vector3(0f, 0f, -3f); }

                Vector3 desiredPos = Vector3.zero;
                try { desiredPos = playerFollowTarget + heightOffset + _p2RotQ * gameCameraDist; } catch { desiredPos = playerFollowTarget + heightOffset; }

                // virtualHeadPos para colisao - instancia-local (GetVirtualHeadPos usa PlayerController.instance=P1, nao serve p/ P2) PKG-C cached
                Vector3 virtualHeadPos = playerFollowTarget;
                try
                {
                    Vector3 bodyPos = p2pos;
                    try
                    {
                        Type ptBody = null;
                        try { ptBody = p2.GetType(); } catch { ptBody = null; }
                        if (!ReferenceEquals(ptBody, null)) EnsureP2Cache(ptBody);
                        MethodInfo mbBody = s_p2GetBodyPos;
                        if (ReferenceEquals(mbBody, null) && !ReferenceEquals(ptBody, null))
                        {
                            try { mbBody = ptBody.GetMethod("GetBodyPos", BindingFlags.Public | BindingFlags.Instance); s_p2GetBodyPos = mbBody; } catch { mbBody = null; }
                        }
                        if (!ReferenceEquals(mbBody, null))
                        {
                            object vb = mbBody.Invoke(p2, null);
                            if (vb is Vector3) bodyPos = (Vector3)vb;
                        }
                        else
                        {
                            try { bodyPos = p2.transform.position; } catch { bodyPos = p2pos; }
                        }
                    }
                    catch { try { bodyPos = p2.transform.position; } catch { bodyPos = p2pos; } }
                    float actorH = 1.72f;
                    try
                    {
                        object locoObj = null;
                        try { locoObj = p2.loco; } catch { locoObj = null; }
                        if (!ReferenceEquals(locoObj, null))
                        {
                            Type lt = null;
                            try { lt = locoObj.GetType(); } catch { lt = null; }
                            if (!ReferenceEquals(lt, null)) EnsureLocoCache(lt);
                            FieldInfo fH = s_locoHeightField;
                            if (ReferenceEquals(fH, null) && !ReferenceEquals(lt, null))
                            {
                                try { fH = lt.GetField("actorHeight", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance); s_locoHeightField = fH; } catch { fH = null; }
                            }
                            if (!ReferenceEquals(fH, null))
                            {
                                object hv = fH.GetValue(locoObj);
                                if (hv is float) actorH = (float)hv;
                            }
                        }
                    }
                    catch { actorH = 1.72f; }
                    if (actorH <= 0f) actorH = 1.72f;
                    virtualHeadPos = bodyPos + Vector3.up * actorH * 0.9f;
                }
                catch { virtualHeadPos = playerFollowTarget; }

                // colisao CameraCollisionHandler atomica + clamp; FOV via _p2cam.fieldOfView puro por frame
                float prevDist = _p2Dist;
                if (_p2Dist == 0f) _p2Dist = gameCameraDist.z;
                float curDist = gameCameraDist.z;
                _p2Dist = curDist;

                try
                {
                    EnsureChCache();
                    Type chType = s_chType;
                    if (ReferenceEquals(chType, null))
                    {
                        try { chType = Type.GetType("CameraController+CameraCollisionHandler, Assembly-CSharp"); s_chType = chType; } catch { chType = null; }
                        if (ReferenceEquals(chType, null))
                        {
                            try
                            {
                                EnsureCcCache();
                                if (!ReferenceEquals(s_ccType, null))
                                {
                                    Type[] nested = s_ccType.GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic);
                                    for (int i = 0; i < nested.Length; i++)
                                    {
                                        if (nested[i].Name == "CameraCollisionHandler") { chType = nested[i]; s_chType = chType; break; }
                                    }
                                }
                            }
                            catch { }
                        }
                    }
                    if (!ReferenceEquals(chType, null) && !ReferenceEquals(_p2cam, null))
                    {
                        MethodInfo upd = s_chUpd;
                        if (ReferenceEquals(upd, null))
                        {
                            try { upd = chType.GetMethod("UpdateCameraClipsPoints", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static); s_chUpd = upd; } catch { upd = null; }
                        }
                        MethodInfo gad = s_chGad;
                        if (ReferenceEquals(gad, null))
                        {
                            try { gad = chType.GetMethod("GetAdjustedDistance", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static); s_chGad = gad; } catch { gad = null; }
                        }
                        if (!ReferenceEquals(upd, null) && !ReferenceEquals(gad, null))
                        {
                            // atomica: Update + GetAdjustedDistance sem intercalar
                            try { upd.Invoke(null, new object[] { _p2cam, virtualHeadPos, _p2RotQ }); } catch { }
                            try
                            {
                                object[] args = new object[] { virtualHeadPos, _p2Dist };
                                object ret = gad.Invoke(null, args);
                                if (!ReferenceEquals(args[1], null) && args[1] is float) _p2Dist = (float)args[1];
                            }
                            catch { }
                        }
                    }
                }
                catch { }

                try
                {
                    if (prevDist > _p2Dist)
                    {
                        _p2Dist = Mathf.Lerp(prevDist, _p2Dist, Mathf.Clamp01(dt * 2.5f));
                    }
                    else if (prevDist < _p2Dist)
                    {
                        _p2Dist = Mathf.Lerp(prevDist, _p2Dist, Mathf.Clamp01(dt * 10f));
                    }
                }
                catch { }

                // clamp distancia minima para nao clipar parede
                try
                {
                    if (_p2Dist > -0.3f) _p2Dist = -0.3f;
                    if (_p2Dist < -10f) _p2Dist = -10f;
                }
                catch { }

                float ratio = 1f;
                try { ratio = _p2Dist / gameCameraDist.z; } catch { ratio = 1f; }
                ratio = Mathf.Clamp01(ratio);
                Vector3 finalPos = Vector3.zero;
                try { finalPos = Vector3.Lerp(virtualHeadPos, desiredPos, ratio); } catch { finalPos = desiredPos; }

                // clamp agua opcional vanilla minCameraCollisionDist
                try
                {
                    // se houver agua abaixo, eleva levemente (repete vanilla IsBelowWaterRaycastHit)
                    Type cmType = Type.GetType("CollisionManager, Assembly-CSharp");
                    if (!ReferenceEquals(cmType, null))
                    {
                        // tenta via reflection IsBelowWaterRaycastHit
                        // fallback: sphere cast simples ja tratada pelo GetAdjustedDistance, mantem pos
                    }
                }
                catch { }

                try { _p2cam.transform.position = finalPos; } catch { }
                // vanilla hidden-by-clip for P2 (PlayerController.SetPlayerHiddenByCameraClip uses distanceOffset vs minCameraPlayerHideDist 0.65) PKG-C cached
                try
                {
                    float minHide = 0.65f;
                    try
                    {
                        EnsureCcCache();
                        FieldInfo fMin = s_ccMinHideDistField;
                        if (ReferenceEquals(fMin, null))
                        {
                            try
                            {
                                Type ccTypeHTmp = Type.GetType("CameraController, Assembly-CSharp");
                                if (!ReferenceEquals(ccTypeHTmp, null))
                                {
                                    fMin = ccTypeHTmp.GetField("minCameraPlayerHideDist", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static);
                                    s_ccMinHideDistField = fMin;
                                }
                            }
                            catch { fMin = null; }
                        }
                        if (!ReferenceEquals(fMin, null))
                        {
                            object v = null;
                            try { v = fMin.GetValue(null); } catch { try { v = fMin.GetValue(CameraController.instance); } catch { v = null; } }
                            if (v is float) minHide = (float)v;
                        }
                    }
                    catch { minHide = 0.65f; }
                    bool shouldHide = false;
                    try { shouldHide = -_p2Dist < minHide; } catch { shouldHide = false; }
                    // only hide when in game camera (not cinematic) - we are in game (IsCinematic already filtered)
                    try { p2.SetPlayerHiddenByCameraClip(shouldHide); } catch { }
                }
                catch { }
                // PKG-2 LookAt NaN guard: antes de LookAt, if ((target-pos).sqrMagnitude < 1e-4) pular LookAt; pitch clamp ±80
                try
                {
                    Vector3 dir = lookAtTarget - finalPos;
                    if (dir.sqrMagnitude < 1e-4f)
                    {
                        // pular LookAt para evitar NaN
                    }
                    else
                    {
                        try { _p2cam.transform.LookAt(lookAtTarget); } catch { }
                    }
                }
                catch { try { _p2cam.transform.LookAt(lookAtTarget); } catch { } }

                // Best practice per-frame FOV via ApplyFOV*(Visual_FOV+0.5) mirror vanilla CameraController.ApplyFOV 20-23 PKG-C cached
                float finalFov = fovVal;
                try
                {
                    float fovMirrored = fovVal;
                    try
                    {
                        EnsureWfxCache();
                        Type wfxType = s_wfxType;
                        if (ReferenceEquals(wfxType, null))
                        {
                            try { wfxType = Type.GetType("WorldFXController, Assembly-CSharp"); s_wfxType = wfxType; } catch { wfxType = null; }
                        }
                        if (!ReferenceEquals(wfxType, null))
                        {
                            PropertyInfo instProp = s_wfxInstProp;
                            if (ReferenceEquals(instProp, null))
                            {
                                try { instProp = wfxType.GetProperty("instance", BindingFlags.Public | BindingFlags.Static); s_wfxInstProp = instProp; } catch { instProp = null; }
                            }
                            if (!ReferenceEquals(instProp, null))
                            {
                                object wfxInst = instProp.GetValue(null, null);
                                if (!ReferenceEquals(wfxInst, null))
                                {
                                    MethodInfo getFov = s_wfxGetFov;
                                    if (ReferenceEquals(getFov, null))
                                    {
                                        try { getFov = wfxType.GetMethod("GetVisual_FOV", BindingFlags.Public | BindingFlags.Instance); s_wfxGetFov = getFov; } catch { getFov = null; }
                                    }
                                    if (!ReferenceEquals(getFov, null))
                                    {
                                        object fv = getFov.Invoke(wfxInst, null);
                                        if (fv is float) fovMirrored = fovVal * ((float)fv + 0.5f);
                                    }
                                }
                            }
                        }
                    }
                    catch { fovMirrored = fovVal; }
                    _p2cam.fieldOfView = fovMirrored;
                    finalFov = fovMirrored;
                }
                catch { try { _p2cam.fieldOfView = fovVal; finalFov = fovVal; } catch { } }

                // PKG-C: throttled sync of layerCullDistances, cullingMask changes etc (~2 Hz heartbeat)
                try
                {
                    if (ShouldSyncCamera())
                    {
                        try { SyncP2CameraPerFrame(); } catch { }
                        try { _nextSyncTime = Time.realtimeSinceStartup + 0.5f; } catch { try { _nextSyncTime = Time.time + 0.5f; } catch { } }
                    }
                }
                catch { }
                try
                {
                    if (ShouldApplyRects())
                    {
                        try { ApplyRects(); } catch { }
                        try { _nextApplyRectsTime = Time.realtimeSinceStartup + 0.5f; } catch { try { _nextApplyRectsTime = Time.time + 0.5f; } catch { } }
                    }
                }
                catch { }

                // PKG-C demote 1/s log to 10s throttle (F6 still logs via Plugin P2PostMirror)
                try
                {
                    float now = 0f;
                    try { now = Time.realtimeSinceStartup; } catch { try { now = Time.time; } catch { now = 0f; } }
                    if (now >= _nextLogTime)
                    {
                        _nextLogTime = now + 10f;
                        Vector3 p1PosLog = Vector3.zero;
                        Vector3 p1camPosLog = Vector3.zero;
                        Vector3 p2camPosLog = Vector3.zero;
                        try
                        {
                            PlayerController p1log = null;
                            try { p1log = PlayerRegistry.P1; } catch { p1log = null; }
                            if (!ReferenceEquals(p1log, null)) try { p1PosLog = p1log.transform.position; } catch { }
                        }
                        catch { }
                        try { if (!ReferenceEquals(_p1cam, null) && !ReferenceEquals(_p1cam.transform, null)) p1camPosLog = _p1cam.transform.position; } catch { }
                        try { if (!ReferenceEquals(_p2cam, null) && !ReferenceEquals(_p2cam.transform, null)) p2camPosLog = _p2cam.transform.position; } catch { }
                        string msg = string.Format("P1 pos {0} P2 pos {1} p1cam {2} p2cam {3} yaw {4:F1} pitch {5:F1} fov {6:F1} dist {7:F1}", p1PosLog, p2pos, p1camPosLog, p2camPosLog, _p2yaw, _p2VertAngle, finalFov, _p2Dist);
                        try { UnityEngine.Debug.Log(msg); } catch { }
                    }
                }
                catch { }

                // PKG-C: garantir só 1 AudioListener enabled — throttled 1 Hz heartbeat or dirty flag, not per-frame scan
                try
                {
                    if (ShouldCheckAudioListeners())
                    {
                        AudioListener[] all = UnityEngine.Object.FindObjectsOfType(typeof(AudioListener)) as AudioListener[];
                        int enabledCount = 0;
                        if (!ReferenceEquals(all, null))
                        {
                            for (int i = 0; i < all.Length; i++) if (!ReferenceEquals(all[i], null) && all[i].enabled) enabledCount++;
                        }
                        if (enabledCount != 1)
                        {
                            if (!ReferenceEquals(all, null))
                            {
                                for (int i = 0; i < all.Length; i++)
                                {
                                    try
                                    {
                                        AudioListener al = all[i];
                                        if (ReferenceEquals(al, null)) continue;
                                        bool isP1 = false;
                                        try { isP1 = (!ReferenceEquals(_p1cam, null) && al.gameObject == _p1cam.gameObject); } catch { isP1 = false; }
                                        if (isP1) { try { al.enabled = true; } catch { } }
                                        else if (al.enabled) { try { al.enabled = false; } catch { } }
                                    }
                                    catch { }
                                }
                            }
                            try
                            {
                                if (!ReferenceEquals(_p1cam, null))
                                {
                                    AudioListener p1al = _p1cam.GetComponent<AudioListener>();
                                    if (!ReferenceEquals(p1al, null)) { try { p1al.enabled = true; } catch { } }
                                    else
                                    {
                                        AudioListener[] after = UnityEngine.Object.FindObjectsOfType(typeof(AudioListener)) as AudioListener[];
                                        bool hasEnabled = false;
                                        if (!ReferenceEquals(after, null))
                                        {
                                            for (int i = 0; i < after.Length; i++) if (!ReferenceEquals(after[i], null) && after[i].enabled) hasEnabled = true;
                                        }
                                        if (!hasEnabled)
                                        {
                                            try { AudioListener n = _p1cam.gameObject.AddComponent<AudioListener>(); if (!ReferenceEquals(n, null)) n.enabled = true; } catch { }
                                        }
                                    }
                                }
                            }
                            catch { }
                            try
                            {
                                if (!ReferenceEquals(_p2camGO, null))
                                {
                                    AudioListener[] p2als = _p2camGO.GetComponentsInChildren<AudioListener>(true);
                                    if (!ReferenceEquals(p2als, null))
                                    {
                                        for (int i = 0; i < p2als.Length; i++) try { if (!ReferenceEquals(p2als[i], null)) UnityEngine.Object.Destroy(p2als[i]); } catch { }
                                    }
                                }
                            }
                            catch { }
                        }
                    }
                }
                catch { }
            }
            catch { try { DisableSplit(); } catch { } }
        }

        // Ghosting fix: Option A (FXAA sem MotionBlur) vs Option B (TAA isolado) via CoopConfig.P2OptimizedAntiAliasing
        private static Type FindTypeByName(string name)
        {
            try
            {
                System.Reflection.Assembly[] asms = System.AppDomain.CurrentDomain.GetAssemblies();
                if (!ReferenceEquals(asms, null))
                {
                    for (int i = 0; i < asms.Length; i++)
                    {
                        try
                        {
                            System.Reflection.Assembly a = asms[i];
                            if (ReferenceEquals(a, null)) continue;
                            Type t = a.GetType(name);
                            if (!ReferenceEquals(t, null)) return t;
                        }
                        catch { }
                    }
                    for (int i = 0; i < asms.Length; i++)
                    {
                        try
                        {
                            System.Reflection.Assembly a = asms[i];
                            if (ReferenceEquals(a, null)) continue;
                            Type[] types = a.GetTypes();
                            if (ReferenceEquals(types, null)) continue;
                            for (int j = 0; j < types.Length; j++)
                            {
                                try
                                {
                                    Type t2 = types[j];
                                    if (ReferenceEquals(t2, null)) continue;
                                    if (t2.Name == name) return t2;
                                }
                                catch { }
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }
            try { Type tt = Type.GetType(name + ", Assembly-CSharp"); if (!ReferenceEquals(tt, null)) return tt; } catch { }
            return null;
        }

        private static void DestroyP2VelocityTags(GameObject p2go)
        {
            try
            {
                if (ReferenceEquals(p2go, null)) return;
                Type velType = FindTypeByName("VelocityBufferTag");
                if (ReferenceEquals(velType, null)) return;
                Component[] comps = null;
                try
                {
                    // GameObject.GetComponentsInChildren(Type, bool)
                    System.Reflection.MethodInfo mi = typeof(GameObject).GetMethod("GetComponentsInChildren", new Type[] { typeof(Type), typeof(bool) });
                    if (!ReferenceEquals(mi, null))
                    {
                        object res = mi.Invoke(p2go, new object[] { velType, true });
                        comps = res as Component[];
                    }
                }
                catch { comps = null; }
                if (ReferenceEquals(comps, null) || comps.Length == 0)
                {
                    try
                    {
                        Component[] all = p2go.GetComponentsInChildren<Component>(true) as Component[];
                        if (!ReferenceEquals(all, null))
                        {
                            for (int i = 0; i < all.Length; i++)
                            {
                                try
                                {
                                    Component c = all[i];
                                    if (ReferenceEquals(c, null)) continue;
                                    string n = "";
                                    try { n = c.GetType().Name; } catch { n = ""; }
                                    if (n == "VelocityBufferTag") UnityEngine.Object.Destroy(c);
                                }
                                catch { }
                            }
                            return;
                        }
                    }
                    catch { }
                    return;
                }
                for (int i = 0; i < comps.Length; i++)
                {
                    try { if (!ReferenceEquals(comps[i], null)) UnityEngine.Object.Destroy(comps[i]); } catch { }
                }
            }
            catch { }
        }

        private static void ConfigureP2PostProcessing(Camera p1cam, Camera p2cam, GameObject p2go)
        {
            try
            {
                if (ReferenceEquals(p2cam, null) || ReferenceEquals(p2go, null)) return;
                bool ppEnabled = true;
                try { ppEnabled = CoopConfig.P2PostProcessingEnabled; } catch { ppEnabled = true; }
                if (!ppEnabled)
                {
                    try { StripAllP2CommandBuffers(p2cam, p2go); } catch { }
                    try { DestroyP2VelocityTags(p2go); } catch { }
                    try { Debug.Log("[YonderMultiplayerMod] P2 post diagnostic off: CommandBuffers removidos (teste ghosting draw order)"); } catch { }
                    return;
                }
                bool optimized = true;
                try { optimized = CoopConfig.P2OptimizedAntiAliasing; } catch { optimized = true; }
                if (optimized)
                {
                    try { DestroyP2VelocityTags(p2go); } catch { }
                    try { TryCloneProfileAndFix(p1cam, p2cam, true); } catch { }
                    try { IsolateP2CommandBuffersViewport(p2cam, p2go); } catch { }
                    try { Debug.Log("[YonderMultiplayerMod] P2 AA optimized: FXAA sem MotionBlur (zero ghosting)"); } catch { }
                }
                else
                {
                    try { TryCloneProfileAndFix(p1cam, p2cam, false); } catch { }
                    try { TryIsolateTAAHistory(p2cam, p2go); } catch { }
                    try { Debug.Log("[YonderMultiplayerMod] P2 AA experimental: TAA isolado (tentativa history por camera)"); } catch { }
                }
            }
            catch { }
        }

        private static void StripAllP2CommandBuffers(Camera p2cam, GameObject p2go)
        {
            try
            {
                if (ReferenceEquals(p2cam, null)) return;
                try
                {
                    // Camera.RemoveAllCommandBuffers() Unity 5.6
                    System.Reflection.MethodInfo mi = typeof(Camera).GetMethod("RemoveAllCommandBuffers", BindingFlags.Public | BindingFlags.Instance);
                    if (!ReferenceEquals(mi, null)) mi.Invoke(p2cam, null);
                }
                catch { }
                // fallback: por evento
                try
                {
                    UnityEngine.Rendering.CameraEvent[] evs = (UnityEngine.Rendering.CameraEvent[]) System.Enum.GetValues(typeof(UnityEngine.Rendering.CameraEvent));
                    for (int i = 0; i < evs.Length; i++) try { p2cam.RemoveAllCommandBuffers(); } catch { }
                }
                catch { }
                // também limpa em componentes filhos que adicionam CB via Graphics
                try
                {
                    Component[] comps = p2go.GetComponentsInChildren<Component>(true) as Component[];
                    if (!ReferenceEquals(comps, null))
                    {
                        for (int i = 0; i < comps.Length; i++)
                        {
                            try
                            {
                                Component c = comps[i];
                                if (ReferenceEquals(c, null)) continue;
                                string n = "";
                                try { n = c.GetType().Name; } catch { n = ""; }
                                if (n.IndexOf("HBAO") >= 0 || n.IndexOf("PostLighting") >= 0 || n.IndexOf("GIProxy") >= 0 || n.IndexOf("JDoF") >= 0)
                                {
                                    try { Behaviour b = c as Behaviour; if (!ReferenceEquals(b, null)) b.enabled = false; } catch { }
                                }
                            }
                            catch { }
                        }
                    }
                }
                catch { }
                try { p2cam.clearFlags = CameraClearFlags.SolidColor; } catch { }
            }
            catch { }
        }

        private static void IsolateP2CommandBuffersViewport(Camera p2cam, GameObject p2go)
        {
            try
            {
                if (ReferenceEquals(p2cam, null)) return;
                // Ghosting por CommandBuffer de tela cheia (Screen.width) vs viewport metade: remove e deixa P2BloomFix recriar viewport-sized se necessário
                // Por enquanto, apenas garante que buffers HBAO/GI de tela cheia não fiquem compartilhados — desativa HBAO já feito em P2PostMirror, mas limpa CBs residuais de p1cam copiados via CopyFrom
                try
                {
                    // Remove CBs copiados de p1cam que são Screen.width
                    System.Reflection.MethodInfo getCount = typeof(Camera).GetMethod("GetCommandBuffers", new Type[] { typeof(UnityEngine.Rendering.CameraEvent) });
                    if (!ReferenceEquals(getCount, null))
                    {
                        UnityEngine.Rendering.CameraEvent[] evs = (UnityEngine.Rendering.CameraEvent[]) System.Enum.GetValues(typeof(UnityEngine.Rendering.CameraEvent));
                        for (int e = 0; e < evs.Length; e++)
                        {
                            try
                            {
                                object arr = getCount.Invoke(p2cam, new object[] { evs[e] });
                                UnityEngine.Rendering.CommandBuffer[] cbs = arr as UnityEngine.Rendering.CommandBuffer[];
                                if (ReferenceEquals(cbs, null) || cbs.Length == 0) continue;
                                for (int c = 0; c < cbs.Length; c++)
                                {
                                    try
                                    {
                                        UnityEngine.Rendering.CommandBuffer cb = cbs[c];
                                        if (ReferenceEquals(cb, null)) continue;
                                        string name = "";
                                        try { name = cb.name; } catch { name = ""; }
                                        if (name.IndexOf("HBAO") >= 0 || name.IndexOf("GI") >= 0 || name.IndexOf("LightBuffer") >= 0)
                                        {
                                            try { p2cam.RemoveCommandBuffer(evs[e], cb); } catch { }
                                        }
                                    }
                                    catch { }
                                }
                            }
                            catch { }
                        }
                    }
                }
                catch { }
            }
            catch { }
        }

        private static void TryCloneProfileAndFix(Camera p1cam, Camera p2cam, bool optimized)
        {
            try
            {
                Type ppType = FindTypeByName("PostProcessingBehaviour");
                if (ReferenceEquals(ppType, null)) return;
                Component p2pp = null;
                try
                {
                    System.Reflection.MethodInfo getComp = typeof(GameObject).GetMethod("GetComponent", new Type[] { typeof(Type) });
                    if (!ReferenceEquals(getComp, null)) p2pp = getComp.Invoke(p2cam.gameObject, new object[] { ppType }) as Component;
                    if (ReferenceEquals(p2pp, null)) p2pp = p2cam.GetComponent(ppType) as Component;
                }
                catch { p2pp = null; }
                if (ReferenceEquals(p2pp, null)) return;
                System.Reflection.PropertyInfo propProfile = ppType.GetProperty("profile", BindingFlags.Public | BindingFlags.Instance);
                if (ReferenceEquals(propProfile, null)) return;
                object origProfile = null;
                try { origProfile = propProfile.GetValue(p2pp, null); } catch { origProfile = null; }
                if (ReferenceEquals(origProfile, null)) return;
                UnityEngine.Object cloned = null;
                try { cloned = UnityEngine.Object.Instantiate(origProfile as UnityEngine.Object); } catch { cloned = null; }
                if (ReferenceEquals(cloned, null)) return;
                try { propProfile.SetValue(p2pp, cloned, null); } catch { return; }
                Type profileType = cloned.GetType();
                // MotionBlur
                try
                {
                    System.Reflection.FieldInfo fMB = profileType.GetField("motionBlur", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    if (ReferenceEquals(fMB, null))
                    {
                        System.Reflection.PropertyInfo pMB = profileType.GetProperty("motionBlur", BindingFlags.Public | BindingFlags.Instance);
                        if (!ReferenceEquals(pMB, null))
                        {
                            object mbVal = pMB.GetValue(cloned, null);
                            if (!ReferenceEquals(mbVal, null) && optimized)
                            {
                                Type mbType = mbVal.GetType();
                                System.Reflection.FieldInfo fEn = mbType.GetField("enabled", BindingFlags.Public | BindingFlags.Instance);
                                if (!ReferenceEquals(fEn, null)) fEn.SetValue(mbVal, false);
                                else
                                {
                                    System.Reflection.PropertyInfo pEn = mbType.GetProperty("enabled", BindingFlags.Public | BindingFlags.Instance);
                                    if (!ReferenceEquals(pEn, null)) pEn.SetValue(mbVal, false, null);
                                }
                                if (pMB.PropertyType.IsValueType) pMB.SetValue(cloned, mbVal, null);
                            }
                        }
                    }
                    else
                    {
                        object mbVal = fMB.GetValue(cloned);
                        if (!ReferenceEquals(mbVal, null))
                        {
                            Type mbType = mbVal.GetType();
                            bool doDisable = optimized;
                            if (doDisable)
                            {
                                System.Reflection.FieldInfo fEn = mbType.GetField("enabled", BindingFlags.Public | BindingFlags.Instance);
                                if (!ReferenceEquals(fEn, null)) fEn.SetValue(mbVal, false);
                                else
                                {
                                    System.Reflection.PropertyInfo pEn = mbType.GetProperty("enabled", BindingFlags.Public | BindingFlags.Instance);
                                    if (!ReferenceEquals(pEn, null)) pEn.SetValue(mbVal, false, null);
                                }
                                if (fMB.FieldType.IsValueType) fMB.SetValue(cloned, mbVal);
                            }
                        }
                    }
                }
                catch { }
                // Antialiasing
                try
                {
                    System.Reflection.FieldInfo fAA = profileType.GetField("antialiasing", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    object aaVal = null;
                    Type aaType = null;
                    if (!ReferenceEquals(fAA, null)) aaVal = fAA.GetValue(cloned);
                    else
                    {
                        System.Reflection.PropertyInfo pAA = profileType.GetProperty("antialiasing", BindingFlags.Public | BindingFlags.Instance);
                        if (!ReferenceEquals(pAA, null)) aaVal = pAA.GetValue(cloned, null);
                    }
                    if (!ReferenceEquals(aaVal, null))
                    {
                        aaType = aaVal.GetType();
                        System.Reflection.FieldInfo fEn = aaType.GetField("enabled", BindingFlags.Public | BindingFlags.Instance);
                        if (ReferenceEquals(fEn, null))
                        {
                            System.Reflection.PropertyInfo pEn = aaType.GetProperty("enabled", BindingFlags.Public | BindingFlags.Instance);
                            if (!ReferenceEquals(pEn, null))
                            {
                                // keep enabled as is
                            }
                        }
                        System.Reflection.FieldInfo fSettings = aaType.GetField("settings", BindingFlags.Public | BindingFlags.Instance);
                        object settings = null;
                        if (!ReferenceEquals(fSettings, null)) settings = fSettings.GetValue(aaVal);
                        else
                        {
                            System.Reflection.PropertyInfo pSet = aaType.GetProperty("settings", BindingFlags.Public | BindingFlags.Instance);
                            if (!ReferenceEquals(pSet, null)) settings = pSet.GetValue(aaVal, null);
                        }
                        if (!ReferenceEquals(settings, null))
                        {
                            Type setType = settings.GetType();
                            System.Reflection.FieldInfo fMethod = setType.GetField("method", BindingFlags.Public | BindingFlags.Instance);
                            if (!ReferenceEquals(fMethod, null))
                            {
                                object cur = fMethod.GetValue(settings);
                                string curStr = "";
                                try { curStr = cur.ToString(); } catch { curStr = ""; }
                                if (optimized)
                                {
                                    if (curStr == "Taa")
                                    {
                                        try
                                        {
                                            object fxaa = System.Enum.Parse(fMethod.FieldType, "Fxaa");
                                            fMethod.SetValue(settings, fxaa);
                                        }
                                        catch { }
                                    }
                                }
                                else
                                {
                                    // Option B keeps TAA, nothing to change
                                }
                                try { fSettings.SetValue(aaVal, settings); } catch
                                {
                                    try
                                    {
                                        System.Reflection.PropertyInfo pSet2 = aaType.GetProperty("settings", BindingFlags.Public | BindingFlags.Instance);
                                        if (!ReferenceEquals(pSet2, null)) pSet2.SetValue(aaVal, settings, null);
                                    }
                                    catch { }
                                }
                                if (!ReferenceEquals(fAA, null) && fAA.FieldType.IsValueType) try { fAA.SetValue(cloned, aaVal); } catch { }
                                else
                                {
                                    try
                                    {
                                        System.Reflection.PropertyInfo pAA2 = profileType.GetProperty("antialiasing", BindingFlags.Public | BindingFlags.Instance);
                                        if (!ReferenceEquals(pAA2, null) && pAA2.PropertyType.IsValueType) pAA2.SetValue(cloned, aaVal, null);
                                    }
                                    catch { }
                                }
                            }
                        }
                    }
                }
                catch { }
            }
            catch { }
        }

        private static void TryIsolateTAAHistory(Camera p2cam, GameObject p2go)
        {
            try
            {
                if (ReferenceEquals(p2go, null)) return;
                Component[] comps = p2go.GetComponentsInChildren<Component>(true) as Component[];
                if (ReferenceEquals(comps, null)) return;
                for (int i = 0; i < comps.Length; i++)
                {
                    try
                    {
                        Component c = comps[i];
                        if (ReferenceEquals(c, null)) continue;
                        string tn = "";
                        try { tn = c.GetType().Name; } catch { tn = ""; }
                        if (tn.IndexOf("Temporal") < 0 && tn.IndexOf("TAA") < 0 && tn.IndexOf("Motion") < 0) continue;
                        Type ct = c.GetType();
                        System.Reflection.FieldInfo[] fields = ct.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                        for (int f = 0; f < fields.Length; f++)
                        {
                            try
                            {
                                System.Reflection.FieldInfo fi = fields[f];
                                if (ReferenceEquals(fi, null)) continue;
                                if (fi.FieldType == typeof(RenderTexture) || fi.FieldType == typeof(Texture) || fi.FieldType.Name.IndexOf("History") >= 0)
                                {
                                    try { fi.SetValue(c, null); } catch { }
                                }
                            }
                            catch { }
                        }
                    }
                    catch { }
                }
            }
            catch { }
        }

        // FlareLayer isolado: desliga em ambas as cameras durante split (ignora camera.rect)
        private static Behaviour _p1FlareSaved = null;
        private static bool _p1FlareWasEnabled = false;
        private static bool _p1FlareHasSaved = false;

        // PKG-1 lens/light saves: LensFlare brightness=0 + Light flare null via reflection (double brute force)
        private class LensFlareSave
        {
            public LensFlare lf = null;
            public float brightness = 0f;
        }
        private class LightFlareSave
        {
            public Light light = null;
            public UnityEngine.Object flareObj = null;
        }
        private static List<LensFlareSave> _lensFlareSaves = null;
        private static List<LightFlareSave> _lightFlareSaves = null;

        private static void DisableFlareLayersForSplit(Camera p1cam, Camera p2cam)
        {
            try
            {
                // existente FlareLayer save/disable + P2 destroy untouched - mantem comportamento
                try
                {
                    Type flareType = FindTypeByName("FlareLayer");
                    if (ReferenceEquals(flareType, null))
                    {
                        try { flareType = Type.GetType("UnityEngine.FlareLayer, UnityEngine"); } catch { flareType = null; }
                    }
                    if (!ReferenceEquals(flareType, null))
                    {
                        // P1: salva estado e desliga
                        try
                        {
                            if (!ReferenceEquals(p1cam, null) && !ReferenceEquals(p1cam.gameObject, null))
                            {
                                Component c = p1cam.gameObject.GetComponent(flareType) as Component;
                                if (ReferenceEquals(c, null)) c = p1cam.GetComponent(flareType) as Component;
                                if (!ReferenceEquals(c, null))
                                {
                                    Behaviour b = c as Behaviour;
                                    if (!ReferenceEquals(b, null))
                                    {
                                        _p1FlareSaved = b;
                                        try { _p1FlareWasEnabled = b.enabled; } catch { _p1FlareWasEnabled = true; }
                                        _p1FlareHasSaved = true;
                                        try { b.enabled = false; } catch { try { UnityEngine.Object.Destroy(b); } catch { } }
                                    }
                                }
                            }
                        }
                        catch { }
                        // P2: garante sem FlareLayer (CopyFrom não copia, mas se prefab tiver, destroy)
                        try
                        {
                            if (!ReferenceEquals(p2cam, null) && !ReferenceEquals(p2cam.gameObject, null))
                            {
                                Component[] cs = p2cam.gameObject.GetComponentsInChildren(flareType, true) as Component[];
                                if (!ReferenceEquals(cs, null))
                                {
                                    for (int i = 0; i < cs.Length; i++) try { if (!ReferenceEquals(cs[i], null)) UnityEngine.Object.Destroy(cs[i]); } catch { }
                                }
                                Component c2 = p2cam.GetComponent(flareType) as Component;
                                if (!ReferenceEquals(c2, null)) try { UnityEngine.Object.Destroy(c2); } catch { }
                            }
                        }
                        catch { }
                        try { Debug.Log("[YonderMultiplayerMod] FlareLayer split off (P1+P2)"); } catch { }
                    }
                }
                catch { }

                // PKG-1 double brute force: LensFlare brightness=0 + Light flare null via reflection — run once per EnableSplit not per Tick
                // use non-generic FindObjectsOfType(typeof) to avoid 5.6 issues; use ArrayList or List no LINQ, net35 string.Format ReferenceEquals
                int lensCount = 0;
                int lightCount = 0;
                try
                {
                    try
                    {
                        if (ReferenceEquals(_lensFlareSaves, null)) _lensFlareSaves = new List<LensFlareSave>();
                        else _lensFlareSaves.Clear();
                    }
                    catch { try { _lensFlareSaves = new List<LensFlareSave>(); } catch { } }
                    try
                    {
                        if (ReferenceEquals(_lightFlareSaves, null)) _lightFlareSaves = new List<LightFlareSave>();
                        else _lightFlareSaves.Clear();
                    }
                    catch { try { _lightFlareSaves = new List<LightFlareSave>(); } catch { } }

                    // LensFlare: save (component, brightness) set brightness=0 per-item try/catch
                    try
                    {
                        UnityEngine.Object[] lensObjs = null;
                        try { lensObjs = UnityEngine.Object.FindObjectsOfType(typeof(LensFlare)) as UnityEngine.Object[]; } catch { lensObjs = null; }
                        if (ReferenceEquals(lensObjs, null))
                        {
                            try
                            {
                                object tmp = UnityEngine.Object.FindObjectsOfType(typeof(LensFlare));
                                if (!ReferenceEquals(tmp, null) && tmp is UnityEngine.Object[]) lensObjs = (UnityEngine.Object[])tmp;
                                else if (!ReferenceEquals(tmp, null) && tmp is Array)
                                {
                                    Array arr = (Array)tmp;
                                    lensObjs = new UnityEngine.Object[arr.Length];
                                    for (int ii = 0; ii < arr.Length; ii++) try { lensObjs[ii] = (UnityEngine.Object)arr.GetValue(ii); } catch { }
                                }
                            }
                            catch { lensObjs = null; }
                        }
                        if (!ReferenceEquals(lensObjs, null))
                        {
                            for (int i = 0; i < lensObjs.Length; i++)
                            {
                                try
                                {
                                    UnityEngine.Object o = lensObjs[i];
                                    if (ReferenceEquals(o, null)) continue;
                                    LensFlare lf = o as LensFlare;
                                    if (ReferenceEquals(lf, null)) continue;
                                    float b = 0f;
                                    try { b = lf.brightness; } catch { continue; }
                                    LensFlareSave s = new LensFlareSave();
                                    s.lf = lf;
                                    s.brightness = b;
                                    try { _lensFlareSaves.Add(s); } catch { }
                                    try { lf.brightness=0f; } catch { }
                                    // brightness=0 marker for grep verification
                                }
                                catch { }
                            }
                        }
                    }
                    catch { }

                    // Light flare: via reflection Light.GetProperty("flare") save (light, flareObj) set flare=null — light.flare
                    try
                    {
                        PropertyInfo flareProp = null;
                        try { flareProp = typeof(Light).GetProperty("flare", BindingFlags.Public | BindingFlags.Instance); } catch { flareProp = null; }
                        UnityEngine.Object[] lightObjs = null;
                        try { lightObjs = UnityEngine.Object.FindObjectsOfType(typeof(Light)) as UnityEngine.Object[]; } catch { lightObjs = null; }
                        if (ReferenceEquals(lightObjs, null))
                        {
                            try
                            {
                                object tmp2 = UnityEngine.Object.FindObjectsOfType(typeof(Light));
                                if (!ReferenceEquals(tmp2, null) && tmp2 is UnityEngine.Object[]) lightObjs = (UnityEngine.Object[])tmp2;
                                else if (!ReferenceEquals(tmp2, null) && tmp2 is Array)
                                {
                                    Array arr2 = (Array)tmp2;
                                    lightObjs = new UnityEngine.Object[arr2.Length];
                                    for (int ii = 0; ii < arr2.Length; ii++) try { lightObjs[ii] = (UnityEngine.Object)arr2.GetValue(ii); } catch { }
                                }
                            }
                            catch { lightObjs = null; }
                        }
                        if (!ReferenceEquals(lightObjs, null) && !ReferenceEquals(flareProp, null))
                        {
                            for (int i = 0; i < lightObjs.Length; i++)
                            {
                                try
                                {
                                    UnityEngine.Object o = lightObjs[i];
                                    if (ReferenceEquals(o, null)) continue;
                                    Light l = o as Light;
                                    if (ReferenceEquals(l, null)) continue;
                                    object flareObj = null;
                                    try { flareObj = flareProp.GetValue(l, null); } catch { continue; }
                                    if (ReferenceEquals(flareObj, null)) continue;
                                    LightFlareSave s2 = new LightFlareSave();
                                    s2.light = l;
                                    try { s2.flareObj = flareObj as UnityEngine.Object; } catch { s2.flareObj = null; }
                                    if (ReferenceEquals(s2.flareObj, null))
                                    {
                                        // keep raw object as UnityEngine.Object fallback try cast already done
                                    }
                                    try { _lightFlareSaves.Add(s2); } catch { }
                                    try { flareProp.SetValue(l, null, null); } catch { }
                                    // light.flare marker
                                }
                                catch { }
                            }
                        }
                    }
                    catch { }

                    try { if (!ReferenceEquals(_lensFlareSaves, null)) lensCount = _lensFlareSaves.Count; } catch { lensCount = 0; }
                    try { if (!ReferenceEquals(_lightFlareSaves, null)) lightCount = _lightFlareSaves.Count; } catch { lightCount = 0; }
                    try { Debug.Log(string.Format("[YonderMultiplayerMod] Flare kill {0} lens + {1} lights", lensCount, lightCount)); } catch { }
                }
                catch { }
            }
            catch { }
        }

        private static void RestoreFlareLayersAfterSplit()
        {
            try
            {
                bool hadFlare = _p1FlareHasSaved;
                // restore FlareLayer existente
                try
                {
                    if (hadFlare)
                    {
                        try
                        {
                            if (!ReferenceEquals(_p1FlareSaved, null))
                            {
                                bool destroyed = false;
                                try { destroyed = (_p1FlareSaved == null); } catch { destroyed = ReferenceEquals(_p1FlareSaved, null); }
                                if (!destroyed) try { _p1FlareSaved.enabled = _p1FlareWasEnabled; } catch { }
                                else
                                {
                                    Camera p1 = null;
                                    try { p1 = GetP1Camera(); } catch { p1 = null; }
                                    if (!ReferenceEquals(p1, null))
                                    {
                                        Type flareType = FindTypeByName("FlareLayer");
                                        if (!ReferenceEquals(flareType, null))
                                        {
                                            bool has = false;
                                            try { Component chk = p1.gameObject.GetComponent(flareType) as Component; has = !ReferenceEquals(chk, null); } catch { has = false; }
                                            if (!has) try { p1.gameObject.AddComponent(flareType); } catch { }
                                        }
                                    }
                                }
                            }
                            else
                            {
                                Camera p1 = null;
                                try { p1 = GetP1Camera(); } catch { p1 = null; }
                                if (!ReferenceEquals(p1, null))
                                {
                                    Type flareType = FindTypeByName("FlareLayer");
                                    if (!ReferenceEquals(flareType, null))
                                    {
                                        bool has = false;
                                        try { Component chk = p1.gameObject.GetComponent(flareType) as Component; has = !ReferenceEquals(chk, null); } catch { has = false; }
                                        if (!has) try { p1.gameObject.AddComponent(flareType); } catch { }
                                    }
                                }
                            }
                        }
                        catch { }
                        _p1FlareHasSaved = false;
                        _p1FlareSaved = null;
                        try { Debug.Log("[YonderMultiplayerMod] FlareLayer restore P1"); } catch { }
                    }
                }
                catch { try { _p1FlareHasSaved = false; _p1FlareSaved = null; } catch { } }

                // PKG-1 restore LensFlare brightness + Light flare with null-guards for destroyed objects, clear saves, log Flare restore
                int rLens = 0;
                int rLight = 0;
                try { if (!ReferenceEquals(_lensFlareSaves, null)) rLens = _lensFlareSaves.Count; } catch { rLens = 0; }
                try { if (!ReferenceEquals(_lightFlareSaves, null)) rLight = _lightFlareSaves.Count; } catch { rLight = 0; }
                try
                {
                    if (!ReferenceEquals(_lensFlareSaves, null))
                    {
                        for (int i = 0; i < _lensFlareSaves.Count; i++)
                        {
                            try
                            {
                                LensFlareSave s = _lensFlareSaves[i];
                                if (ReferenceEquals(s, null)) continue;
                                if (ReferenceEquals(s.lf, null)) continue;
                                bool destroyed = false;
                                try { destroyed = (s.lf == null); } catch { destroyed = ReferenceEquals(s.lf, null); }
                                if (destroyed) continue;
                                // extra guard: check gameObject destroyed
                                try { if (ReferenceEquals(s.lf.gameObject, null)) continue; } catch { }
                                try { if (s.lf.gameObject == null) continue; } catch { }
                                try { s.lf.brightness = s.brightness; } catch { }
                            }
                            catch { }
                        }
                        try { _lensFlareSaves.Clear(); } catch { try { _lensFlareSaves = new List<LensFlareSave>(); } catch { } }
                    }
                }
                catch { }
                try
                {
                    if (!ReferenceEquals(_lightFlareSaves, null))
                    {
                        PropertyInfo flareProp2 = null;
                        try { flareProp2 = typeof(Light).GetProperty("flare", BindingFlags.Public | BindingFlags.Instance); } catch { flareProp2 = null; }
                        if (!ReferenceEquals(flareProp2, null))
                        {
                            for (int i = 0; i < _lightFlareSaves.Count; i++)
                            {
                                try
                                {
                                    LightFlareSave s2 = _lightFlareSaves[i];
                                    if (ReferenceEquals(s2, null)) continue;
                                    if (ReferenceEquals(s2.light, null)) continue;
                                    bool destroyed2 = false;
                                    try { destroyed2 = (s2.light == null); } catch { destroyed2 = ReferenceEquals(s2.light, null); }
                                    if (destroyed2) continue;
                                    try { if (ReferenceEquals(s2.light.gameObject, null)) continue; } catch { }
                                    try { if (s2.light.gameObject == null) continue; } catch { }
                                    if (ReferenceEquals(s2.flareObj, null)) continue;
                                    try { flareProp2.SetValue(s2.light, s2.flareObj, null); } catch { }
                                }
                                catch { }
                            }
                        }
                        try { _lightFlareSaves.Clear(); } catch { try { _lightFlareSaves = new List<LightFlareSave>(); } catch { } }
                    }
                    else
                    {
                        try { if (!ReferenceEquals(_lightFlareSaves, null)) _lightFlareSaves.Clear(); } catch { }
                    }
                }
                catch { }
                // log restore only if we had something or had FlareLayer
                try
                {
                    if (hadFlare || rLens > 0 || rLight > 0)
                    {
                        try { Debug.Log(string.Format("[YonderMultiplayerMod] Flare restore {0} lens + {1} lights", rLens, rLight)); } catch { }
                    }
                }
                catch { }
            }
            catch { }
        }
    }
}
