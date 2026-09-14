using System;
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

        private static MethodInfo s_p2GetVirtualHeadPos = null;
        private static Vector3 s_pivotOffset = Vector3.zero;
        private static Quaternion s_pivotRotOffset = Quaternion.identity;
        private static bool s_pivotOffsetCached = false;
        private static FieldInfo s_ccGameRigField = null;
        private static FieldInfo s_ccViewCamField2 = null;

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
                if (ReferenceEquals(s_p2GetVirtualHeadPos, null))
                {
                    try { s_p2GetVirtualHeadPos = p2Type.GetMethod("GetVirtualHeadPos", BindingFlags.Public | BindingFlags.Instance); } catch { s_p2GetVirtualHeadPos = null; }
                    if (ReferenceEquals(s_p2GetVirtualHeadPos, null))
                    {
                        try { s_p2GetVirtualHeadPos = p2Type.GetMethod("GetVirtualHeadPos", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance); } catch { s_p2GetVirtualHeadPos = null; }
                    }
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

        private static Vector3 GetPivotOffsetForP2()
        {
            try
            {
                if (s_pivotOffsetCached) return s_pivotOffset;
                EnsureCcCache();
                Type ccTypeTmp = s_ccType;
                if (ReferenceEquals(ccTypeTmp, null)) try { ccTypeTmp = Type.GetType("CameraController, Assembly-CSharp"); s_ccType = ccTypeTmp; } catch { }
                if (ReferenceEquals(ccTypeTmp, null)) return Vector3.zero;
                object ccInstTmp = null;
                try
                {
                    FieldInfo fInstTmp = s_ccInstField;
                    if (ReferenceEquals(fInstTmp, null) && ReferenceEquals(s_ccInstProp, null))
                    {
                        try { fInstTmp = ccTypeTmp.GetField("instance", BindingFlags.Public | BindingFlags.Static); s_ccInstField = fInstTmp; } catch { }
                    }
                    if (!ReferenceEquals(fInstTmp, null)) ccInstTmp = fInstTmp.GetValue(null);
                    else
                    {
                        PropertyInfo piTmp = s_ccInstProp;
                        if (ReferenceEquals(piTmp, null)) try { piTmp = ccTypeTmp.GetProperty("instance", BindingFlags.Public | BindingFlags.Static); s_ccInstProp = piTmp; } catch { }
                        if (!ReferenceEquals(piTmp, null)) ccInstTmp = piTmp.GetValue(null, null);
                    }
                    if (ReferenceEquals(ccInstTmp, null)) try { ccInstTmp = CameraController.instance; } catch { }
                }
                catch { }
                if (ReferenceEquals(ccInstTmp, null)) return Vector3.zero;
                FieldInfo fRig = s_ccGameRigField;
                if (ReferenceEquals(fRig, null))
                {
                    try { fRig = ccTypeTmp.GetField("gameCameraRig", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance); s_ccGameRigField = fRig; } catch { fRig = null; }
                }
                if (ReferenceEquals(fRig, null)) return Vector3.zero;
                object rigObj = null;
                try { rigObj = fRig.GetValue(ccInstTmp); } catch { rigObj = null; }
                if (ReferenceEquals(rigObj, null)) return Vector3.zero;
                Type rigType = rigObj.GetType();
                // cached_OrigPos private Vector3
                FieldInfo fOrigPos = null;
                try { fOrigPos = rigType.GetField("cached_OrigPos", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance); } catch { fOrigPos = null; }
                Vector3 off = Vector3.zero;
                if (!ReferenceEquals(fOrigPos, null))
                {
                    try { object vo = fOrigPos.GetValue(rigObj); if (vo is Vector3) off = (Vector3)vo; } catch { }
                }
                else
                {
                    // fallback: rigPivotTransform.localPosition
                    try
                    {
                        FieldInfo fPivot = rigType.GetField("rigPivotTransform", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                        if (!ReferenceEquals(fPivot, null))
                        {
                            object trObj = fPivot.GetValue(rigObj);
                            Transform tr = trObj as Transform;
                            if (!ReferenceEquals(tr, null)) off = tr.localPosition;
                        }
                    }
                    catch { }
                }
                // also cached_OrigRot if needed (rare)
                Quaternion rotOff = Quaternion.identity;
                try
                {
                    FieldInfo fOrigRot = rigType.GetField("cached_OrigRot", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    if (!ReferenceEquals(fOrigRot, null))
                    {
                        object ro = fOrigRot.GetValue(rigObj);
                        if (ro is Quaternion) rotOff = (Quaternion)ro;
                    }
                }
                catch { }
                s_pivotOffset = off;
                s_pivotRotOffset = rotOff;
                s_pivotOffsetCached = true;
                // only keep offset if it is significant >1mm
                if (s_pivotOffset.sqrMagnitude < 0.000001f) s_pivotOffset = Vector3.zero;
                return s_pivotOffset;
            }
            catch { return Vector3.zero; }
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

        public static void ApplyRects()
        {
            try
            {
                if (ReferenceEquals(_p1cam, null) || ReferenceEquals(_p2cam, null)) return;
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
                    // FIX offset P2 mais alto: inicializa _p2VertAngle/_p2yaw do estado interno CameraController (vertAngle) quando disponivel,
                    // fallback para p1cam.transform.eulerAngles com validacao via forward.y para desambiguar 27 vs 286 (wrap).
                    float fallbackYaw = 0f;
                    float fallbackPitch = 0f;
                    try
                    {
                        Vector3 e = _initialP1Rotation.eulerAngles;
                        fallbackYaw = e.y;
                        float pe = e.x;
                        if (pe > 180f) pe -= 360f;
                        fallbackPitch = pe;
                    }
                    catch { fallbackYaw = 0f; fallbackPitch = 0f; }

                    float resolvedYaw = fallbackYaw;
                    float resolvedPitch = fallbackPitch;
                    bool usedInternal = false;
                    try
                    {
                        EnsureCcCache();
                        Type ccTypeTmp = s_ccType;
                        if (ReferenceEquals(ccTypeTmp, null)) try { ccTypeTmp = Type.GetType("CameraController, Assembly-CSharp"); s_ccType = ccTypeTmp; } catch { }
                        object ccInstTmp = null;
                        try
                        {
                            FieldInfo fInstTmp = s_ccInstField;
                            if (ReferenceEquals(fInstTmp, null) && ReferenceEquals(s_ccInstProp, null))
                            {
                                try { fInstTmp = ccTypeTmp.GetField("instance", BindingFlags.Public | BindingFlags.Static); s_ccInstField = fInstTmp; } catch { }
                            }
                            if (!ReferenceEquals(fInstTmp, null)) ccInstTmp = fInstTmp.GetValue(null);
                            else
                            {
                                PropertyInfo piTmp = s_ccInstProp;
                                if (ReferenceEquals(piTmp, null)) try { piTmp = ccTypeTmp.GetProperty("instance", BindingFlags.Public | BindingFlags.Static); s_ccInstProp = piTmp; } catch { }
                                if (!ReferenceEquals(piTmp, null)) ccInstTmp = piTmp.GetValue(null, null);
                            }
                            if (ReferenceEquals(ccInstTmp, null)) try { ccInstTmp = CameraController.instance; } catch { }
                        }
                        catch { }
                        if (!ReferenceEquals(ccInstTmp, null) && !ReferenceEquals(ccTypeTmp, null))
                        {
                            float probeVert = float.NaN;
                            string[] candNames = new string[] { "vertAngle", "verticalAngle", "m_vertAngle", "m_verticalAngle", "pitch", "cameraPitch", "orbitPitch", "m_pitch", "_vertAngle", "_verticalAngle" };
                            for (int ci = 0; ci < candNames.Length; ci++)
                            {
                                try
                                {
                                    FieldInfo fCand = ccTypeTmp.GetField(candNames[ci], BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static);
                                    if (ReferenceEquals(fCand, null)) continue;
                                    object vv = null;
                                    try { if ((fCand.Attributes & FieldAttributes.Static) != 0) vv = fCand.GetValue(null); else vv = fCand.GetValue(ccInstTmp); } catch { vv = null; }
                                    if (vv is float) { probeVert = (float)vv; break; }
                                }
                                catch { }
                            }
                            if (!float.IsNaN(probeVert) && probeVert >= -90f && probeVert <= 90f)
                            {
                                // valida contra forward para evitar campo stale (ex -74 vs 27 diff 101 > 30 => campo stale ou forward dir diverge)
                                bool forwardMatches = true;
                                try
                                {
                                    if (!ReferenceEquals(p1cam, null) && !ReferenceEquals(p1cam.transform, null))
                                    {
                                        float fwdY = p1cam.transform.forward.y;
                                        // forward.y = sin(pitch_rad); probe pitch sin deve ter mesmo sinal dentro de tolerancia
                                        float probeSin = Mathf.Sin(probeVert * Mathf.Deg2Rad);
                                        // tolerancia larga 0.5 pois quad interpolado e smoothed
                                        if (Mathf.Abs(Mathf.Sign(probeSin) - Mathf.Sign(fwdY)) > 0.1f && Mathf.Abs(probeVert) > 15f && Mathf.Abs(fwdY) > 0.2f)
                                        {
                                            // sinais opostos e ambos significativos => campo provavelmente nao eh camera pitch, ignora
                                            forwardMatches = false;
                                        }
                                    }
                                }
                                catch { forwardMatches = true; }
                                if (forwardMatches)
                                {
                                    resolvedPitch = probeVert;
                                    usedInternal = true;
                                    try { UnityEngine.Debug.Log(string.Format("[YonderMultiplayerMod] EnableSplit resolved P2 pitch from CameraController.{0}={1:F1} fallback was {2:F1}", "vertAngle", probeVert, fallbackPitch)); } catch { }
                                }
                            }
                            // yaw interno se disponivel
                            if (usedInternal)
                            {
                                string[] yawNames = new string[] { "yaw", "horizontalAngle", "m_yaw", "orbitYaw", "_yaw", "cameraYaw", "rotationY" };
                                for (int yi = 0; yi < yawNames.Length; yi++)
                                {
                                    try
                                    {
                                        FieldInfo fY = ccTypeTmp.GetField(yawNames[yi], BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static);
                                        if (ReferenceEquals(fY, null)) continue;
                                        object yv = null;
                                        try { if ((fY.Attributes & FieldAttributes.Static) != 0) yv = fY.GetValue(null); else yv = fY.GetValue(ccInstTmp); } catch { yv = null; }
                                        if (yv is float) { resolvedYaw = (float)yv; break; }
                                    }
                                    catch { }
                                }
                                // yaw fallback se interno NaN: mantem fallbackYaw (ja tem)
                            }
                        }
                    }
                    catch { usedInternal = false; }

                    // se nao usou interno, valida fallbackPitch contra forward para corrigir wrap errado 27 vs 286
                    if (!usedInternal)
                    {
                        try
                        {
                            if (!ReferenceEquals(p1cam, null) && !ReferenceEquals(p1cam.transform, null))
                            {
                                float fwdY = p1cam.transform.forward.y;
                                float sinFallback = Mathf.Sin(fallbackPitch * Mathf.Deg2Rad);
                                // se sinais opostos e |fwdY|>0.2, inverte pitch (ex fallback 27 sin+0.45 mas forward -0.99 sin-)
                                if (Mathf.Abs(fwdY) > 0.25f && Mathf.Sign(sinFallback) != Mathf.Sign(fwdY))
                                {
                                    // tenta corrigir: se fallback 27 e forward negativo forte, pitch real eh 27-360=-333 ou 286->-74
                                    // escolhe alternativa que alinha sinal: fallbackPitch - 360 ou fallbackPitch + 360 ou -fallbackPitch
                                    float alt1 = fallbackPitch - 360f;
                                    float alt2 = fallbackPitch + 360f;
                                    float best = fallbackPitch;
                                    float bestDiff = 999f;
                                    float[] alts = new float[] { alt1, alt2, -fallbackPitch };
                                    for (int ai = 0; ai < alts.Length; ai++)
                                    {
                                        float s = Mathf.Sin(alts[ai] * Mathf.Deg2Rad);
                                        float d = Mathf.Abs(s - fwdY);
                                        if (d < bestDiff) { bestDiff = d; best = alts[ai]; }
                                    }
                                    if (bestDiff < Mathf.Abs(sinFallback - fwdY) - 0.1f)
                                    {
                                        try { UnityEngine.Debug.Log(string.Format("[YonderMultiplayerMod] EnableSplit fallback pitch corrected {0:F1}->{1:F1} fwdY {2:F2}", fallbackPitch, best, fwdY)); } catch { }
                                        resolvedPitch = best;
                                    }
                                }
                            }
                        }
                        catch { }
                    }

                    _p2yaw = resolvedYaw;
                    float p = resolvedPitch;
                    // normaliza yaw para 0-360
                    try { if (_p2yaw > 360f) _p2yaw -= 360f; if (_p2yaw < -360f) _p2yaw += 360f; } catch { }
                    if (p > 180f) p -= 360f;
                    if (p < -180f) p += 360f;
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
                if (!ReferenceEquals(_p1cam, null))
                {
                    try { _p1cam.rect = new Rect(0f, 0f, 1f, 1f); } catch { }
                    try { _p1cam.targetTexture = null; } catch { }
                }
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
                    // tenta ler camPosOffset_High/Low live do CameraController (grid muda para 16/10) fallback 3/-0.9375
                    float liveHigh = 3f;
                    float liveLow = -0.9375f;
                    try
                    {
                        EnsureCcCache();
                        Type ccT2 = s_ccType;
                        if (ReferenceEquals(ccT2, null)) try { ccT2 = Type.GetType("CameraController, Assembly-CSharp"); s_ccType = ccT2; } catch { }
                        if (!ReferenceEquals(ccT2, null))
                        {
                            object ccInstLive = null;
                            try
                            {
                                FieldInfo fInstLive = s_ccInstField;
                                if (ReferenceEquals(fInstLive, null) && ReferenceEquals(s_ccInstProp, null))
                                {
                                    try { fInstLive = ccT2.GetField("instance", BindingFlags.Public | BindingFlags.Static); s_ccInstField = fInstLive; } catch { }
                                }
                                if (!ReferenceEquals(fInstLive, null)) ccInstLive = fInstLive.GetValue(null);
                                else
                                {
                                    PropertyInfo piLive = s_ccInstProp;
                                    if (ReferenceEquals(piLive, null)) try { piLive = ccT2.GetProperty("instance", BindingFlags.Public | BindingFlags.Static); s_ccInstProp = piLive; } catch { }
                                    if (!ReferenceEquals(piLive, null)) ccInstLive = piLive.GetValue(null, null);
                                }
                                if (ReferenceEquals(ccInstLive, null)) try { ccInstLive = CameraController.instance; } catch { }
                            }
                            catch { }
                            if (!ReferenceEquals(ccInstLive, null))
                            {
                                FieldInfo fHigh = ccT2.GetField("camPosOffset_High", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                                FieldInfo fLow = ccT2.GetField("camPosOffset_Low", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                                if (!ReferenceEquals(fHigh, null)) { object vh = fHigh.GetValue(ccInstLive); if (vh is float) liveHigh = (float)vh; }
                                if (!ReferenceEquals(fLow, null)) { object vl = fLow.GetValue(ccInstLive); if (vl is float) liveLow = (float)vl; }
                            }
                        }
                    }
                    catch { liveHigh = 3f; liveLow = -0.9375f; }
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
                            object res = mi.Invoke(null, new object[] { Vector3.up * liveHigh, Vector3.zero, Vector3.up * liveLow, t });
                            if (res is Vector3) { heightOffset = (Vector3)res; ok = true; }
                        }
                    }
                    catch { ok = false; }
                    if (!ok)
                    {
                        Vector3 a = Vector3.up * liveHigh;
                        Vector3 b = Vector3.zero;
                        Vector3 c = Vector3.up * liveLow;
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

                // paridade orbitOverride/Interp: se CameraController tem override ativo, interpola lookAtTarget igual vanilla GameCamera_UpdateOrbitOverridePos / UpdateOrbitInterp
                try
                {
                    EnsureCcCache();
                    Type ccTypeTmp2 = s_ccType;
                    if (ReferenceEquals(ccTypeTmp2, null)) try { ccTypeTmp2 = Type.GetType("CameraController, Assembly-CSharp"); s_ccType = ccTypeTmp2; } catch { }
                    object ccInst2 = null;
                    try
                    {
                        FieldInfo fInst2 = s_ccInstField;
                        if (ReferenceEquals(fInst2, null) && ReferenceEquals(s_ccInstProp, null))
                        {
                            try { fInst2 = ccTypeTmp2.GetField("instance", BindingFlags.Public | BindingFlags.Static); s_ccInstField = fInst2; } catch { }
                        }
                        if (!ReferenceEquals(fInst2, null)) ccInst2 = fInst2.GetValue(null);
                        else
                        {
                            PropertyInfo pi2 = s_ccInstProp;
                            if (ReferenceEquals(pi2, null)) try { pi2 = ccTypeTmp2.GetProperty("instance", BindingFlags.Public | BindingFlags.Static); s_ccInstProp = pi2; } catch { }
                            if (!ReferenceEquals(pi2, null)) ccInst2 = pi2.GetValue(null, null);
                        }
                        if (ReferenceEquals(ccInst2, null)) try { ccInst2 = CameraController.instance; } catch { }
                    }
                    catch { }
                    if (!ReferenceEquals(ccInst2, null) && !ReferenceEquals(ccTypeTmp2, null))
                    {
                        // orbitOverrideLookAtPos / orbitOverrideWeight / orbitOverrideInterpTime
                        try
                        {
                            FieldInfo fOverPos = ccTypeTmp2.GetField("orbitOverrideLookAtPos", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                            FieldInfo fOverTime = ccTypeTmp2.GetField("orbitOverrideInterpTime", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                            FieldInfo fOverWeight = ccTypeTmp2.GetField("orbitOverrideWeight", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                            if (!ReferenceEquals(fOverPos, null) && !ReferenceEquals(fOverTime, null) && !ReferenceEquals(fOverWeight, null))
                            {
                                object posObj = fOverPos.GetValue(ccInst2);
                                object timeObj = fOverTime.GetValue(ccInst2);
                                object weightObj = fOverWeight.GetValue(ccInst2);
                                if (posObj is Vector3 && timeObj is float && weightObj is float)
                                {
                                    float ovTime = (float)timeObj;
                                    float ovWeight = (float)weightObj;
                                    Vector3 ovPos = (Vector3)posObj;
                                    if (ovTime > 0f || ovWeight > 0f)
                                    {
                                        float curWeight = ovWeight;
                                        // vanilla re-calculates weight each frame using deltaTime, but for P2 just use current weight as lerp factor with CurveIn/Out
                                        float lerpW = Mathf.Clamp01(curWeight);
                                        // approx CurveIn/Out via Helpers.CurveIn/Out if available else smoothstep
                                        try
                                        {
                                            Type hT = Type.GetType("Helpers, Assembly-CSharp");
                                            if (!ReferenceEquals(hT, null))
                                            {
                                                MethodInfo curveIn = hT.GetMethod("CurveIn", new Type[] { typeof(float) });
                                                MethodInfo curveOut = hT.GetMethod("CurveOut", new Type[] { typeof(float) });
                                                if (ovTime <= 0f && !ReferenceEquals(curveIn, null))
                                                {
                                                    object r = curveIn.Invoke(null, new object[] { lerpW });
                                                    if (r is float) lerpW = (float)r;
                                                }
                                                else if (!ReferenceEquals(curveOut, null))
                                                {
                                                    object r2 = curveOut.Invoke(null, new object[] { lerpW });
                                                    if (r2 is float) lerpW = (float)r2;
                                                }
                                            }
                                        }
                                        catch { }
                                        lookAtTarget = Vector3.Lerp(lookAtTarget, ovPos, lerpW);
                                    }
                                }
                            }
                        }
                        catch { }
                        // orbitInterpLookat / orbitInterpTime
                        try
                        {
                            FieldInfo fInterpTime = ccTypeTmp2.GetField("orbitInterpTime", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                            FieldInfo fInterpLook = ccTypeTmp2.GetField("orbitInterpLookat", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                            if (!ReferenceEquals(fInterpTime, null) && !ReferenceEquals(fInterpLook, null))
                            {
                                object itObj = fInterpTime.GetValue(ccInst2);
                                object lookObj = fInterpLook.GetValue(ccInst2);
                                if (itObj is float && lookObj is Vector3)
                                {
                                    float it = (float)itObj;
                                    if (it > 0f)
                                    {
                                        // vanilla slerps yaw toward lookat, P2 mimics by lerping lookAtTarget toward interp lookat with weight = 1 - it (approx)
                                        Vector3 interpLook = (Vector3)lookObj;
                                        float w2 = Mathf.Clamp01(1f - it);
                                        try
                                        {
                                            Type hT2 = Type.GetType("Helpers, Assembly-CSharp");
                                            if (!ReferenceEquals(hT2, null))
                                            {
                                                MethodInfo curveIO = hT2.GetMethod("CurveInOut", new Type[] { typeof(float) });
                                                if (!ReferenceEquals(curveIO, null))
                                                {
                                                    object cr = curveIO.Invoke(null, new object[] { w2 });
                                                    if (cr is float) w2 = (float)cr;
                                                }
                                            }
                                        }
                                        catch { }
                                        lookAtTarget = Vector3.Lerp(lookAtTarget, interpLook, w2 * 0.5f);
                                    }
                                }
                            }
                        }
                        catch { }
                    }
                }
                catch { }

                // aplica pivot offset do rig (cached_OrigPos) para paridade CameraRig
                try
                {
                    Vector3 pivOff = GetPivotOffsetForP2();
                    if (pivOff.sqrMagnitude > 0.000001f)
                    {
                        // pivOff é localPosition da VO em relacao ao GO root; rotaciona pelo yaw da camera (aprox rigRoot rotation)
                        try { lookAtTarget += _p2RotQ * pivOff * 0.0f; } catch { }
                        // desiredPos will also get this offset below after gameCameraDist calc (handled there)
                    }
                }
                catch { }

                Vector3 gameCameraDist = new Vector3(0f, 0f, -3f);
                try
                {
                    EnsureCcCache();
                    Type ccTypeDist = s_ccType;
                    if (ReferenceEquals(ccTypeDist, null)) try { ccTypeDist = Type.GetType("CameraController, Assembly-CSharp"); s_ccType = ccTypeDist; } catch { }
                    object ccInstDist = null;
                    try
                    {
                        FieldInfo fInstDist = s_ccInstField;
                        if (ReferenceEquals(fInstDist, null) && ReferenceEquals(s_ccInstProp, null))
                        {
                            try { fInstDist = ccTypeDist.GetField("instance", BindingFlags.Public | BindingFlags.Static); s_ccInstField = fInstDist; } catch { }
                        }
                        if (!ReferenceEquals(fInstDist, null)) ccInstDist = fInstDist.GetValue(null);
                        else
                        {
                            PropertyInfo piDist = s_ccInstProp;
                            if (ReferenceEquals(piDist, null)) try { piDist = ccTypeDist.GetProperty("instance", BindingFlags.Public | BindingFlags.Static); s_ccInstProp = piDist; } catch { }
                            if (!ReferenceEquals(piDist, null)) ccInstDist = piDist.GetValue(null, null);
                        }
                        if (ReferenceEquals(ccInstDist, null)) try { ccInstDist = CameraController.instance; } catch { }
                    }
                    catch { }
                    bool gotDist = false;
                    if (!ReferenceEquals(ccInstDist, null) && !ReferenceEquals(ccTypeDist, null))
                    {
                        try
                        {
                            FieldInfo fInstDist2 = ccTypeDist.GetField("gameCameraDist", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                            if (!ReferenceEquals(fInstDist2, null))
                            {
                                object vv2 = fInstDist2.GetValue(ccInstDist);
                                if (vv2 is Vector3) { gameCameraDist = (Vector3)vv2; gotDist = true; }
                            }
                        }
                        catch { }
                    }
                    if (!gotDist)
                    {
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
                }
                catch { gameCameraDist = new Vector3(0f, 0f, -3f); }

                Vector3 desiredPos = Vector3.zero;
                try
                {
                    desiredPos = playerFollowTarget + heightOffset + _p2RotQ * gameCameraDist;
                    // pivot offset parity: CameraRig cached_OrigPos local offset of VO relative to GO
                    try
                    {
                        Vector3 pivOff = GetPivotOffsetForP2();
                        if (pivOff.sqrMagnitude > 0.000001f)
                        {
                            Vector3 rotatedOff = Vector3.zero;
                            try { rotatedOff = _p2RotQ * pivOff; } catch { rotatedOff = pivOff; }
                            desiredPos += rotatedOff;
                        }
                    }
                    catch { }
                }
                catch { desiredPos = playerFollowTarget + heightOffset; }

                // virtualHeadPos para colisao - tenta GetVirtualHeadPos() do P2 (paridade com PlayerController.instance.GetVirtualHeadPos()), fallback bodyPos+actorH*0.9
                Vector3 virtualHeadPos = playerFollowTarget;
                float actorHForLog = 1.72f;
                try
                {
                    bool gotVHead = false;
                    try
                    {
                        Type ptV = null;
                        try { ptV = p2.GetType(); } catch { ptV = null; }
                        if (!ReferenceEquals(ptV, null)) EnsureP2Cache(ptV);
                        MethodInfo mv = s_p2GetVirtualHeadPos;
                        if (ReferenceEquals(mv, null) && !ReferenceEquals(ptV, null))
                        {
                            try { mv = ptV.GetMethod("GetVirtualHeadPos", BindingFlags.Public | BindingFlags.Instance); s_p2GetVirtualHeadPos = mv; } catch { mv = null; }
                            if (ReferenceEquals(mv, null))
                            {
                                try { mv = ptV.GetMethod("GetVirtualHeadPos", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance); s_p2GetVirtualHeadPos = mv; } catch { mv = null; }
                            }
                        }
                        if (!ReferenceEquals(mv, null))
                        {
                            object vho = mv.Invoke(p2, null);
                            if (vho is Vector3)
                            {
                                Vector3 cand = (Vector3)vho;
                                bool isP1Head = false;
                                try
                                {
                                    // GetVirtualHeadPos em PlayerController usa instance=P1 quando chamado no clone p2 -> retorna head do P1
                                    // guard: se cand esta mais proximo de P1 do que de P2, descarta
                                    Vector3 p1HeadProbe = Vector3.zero;
                                    bool hasP1 = false;
                                    try
                                    {
                                        PlayerController p1Probe = null;
                                        try { p1Probe = PlayerRegistry.P1; } catch { p1Probe = null; }
                                        if (!ReferenceEquals(p1Probe, null) && !ReferenceEquals(p1Probe.gameObject, null))
                                        {
                                            try { p1HeadProbe = p1Probe.transform.position + Vector3.up * 1.5f; hasP1 = true; } catch { hasP1 = false; }
                                            // tenta head real via GetVirtualHeadPos do P1 para comparacao mais precisa
                                            try
                                            {
                                                MethodInfo mv1 = p1Probe.GetType().GetMethod("GetVirtualHeadPos", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                                                if (!ReferenceEquals(mv1, null))
                                                {
                                                    object v1 = mv1.Invoke(p1Probe, null);
                                                    if (v1 is Vector3) { p1HeadProbe = (Vector3)v1; hasP1 = true; }
                                                }
                                            }
                                            catch { }
                                        }
                                    }
                                    catch { hasP1 = false; }
                                    float dToP2 = (cand - p2pos).sqrMagnitude;
                                    float dToP1 = hasP1 ? (cand - p1HeadProbe).sqrMagnitude : 999f;
                                    // se cand esta a >2m de p2 e <1m de p1, eh head do P1
                                    if (dToP2 > 4f && hasP1 && dToP1 < 1f) isP1Head = true;
                                    // tambem se dToP2 > 4 e dToP1 << dToP2
                                    if (!isP1Head && hasP1 && dToP2 > 4f && dToP1 * 4f < dToP2) isP1Head = true;
                                }
                                catch { isP1Head = false; }
                                if (isP1Head)
                                {
                                    try { UnityEngine.Debug.Log(string.Format("[YonderMultiplayerMod] GetVirtualHeadPos returned P1 head {0} for P2 pos {1} -> fallback manual", cand, p2pos)); } catch { }
                                    gotVHead = false;
                                }
                                else
                                {
                                    virtualHeadPos = cand;
                                    gotVHead = true;
                                }
                            }
                        }
                    }
                    catch { gotVHead = false; }
                    if (!gotVHead)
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
                        actorHForLog = actorH;
                        virtualHeadPos = bodyPos + Vector3.up * actorH * 0.9f;
                    }
                    else
                    {
                        // quando veio de GetVirtualHeadPos, ainda captura actorH para log
                        try
                        {
                            object locoObj2 = null;
                            try { locoObj2 = p2.loco; } catch { locoObj2 = null; }
                            if (!ReferenceEquals(locoObj2, null))
                            {
                                Type lt2 = null;
                                try { lt2 = locoObj2.GetType(); } catch { lt2 = null; }
                                if (!ReferenceEquals(lt2, null)) EnsureLocoCache(lt2);
                                FieldInfo fH2 = s_locoHeightField;
                                if (!ReferenceEquals(fH2, null)) { object hv2 = fH2.GetValue(locoObj2); if (hv2 is float) actorHForLog = (float)hv2; }
                            }
                        }
                        catch { }
                    }
                }
                catch { virtualHeadPos = playerFollowTarget; actorHForLog = 1.72f; }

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

                // agua: replica vanilla IsBelowWaterRaycastHit para P2 (minCameraCollisionDist 0.3)
                try
                {
                    float minCollDist = 0.3f;
                    try
                    {
                        EnsureCcCache();
                        Type ccTWater = s_ccType;
                        if (ReferenceEquals(ccTWater, null)) try { ccTWater = Type.GetType("CameraController, Assembly-CSharp"); s_ccType = ccTWater; } catch { }
                        if (!ReferenceEquals(ccTWater, null))
                        {
                            object ccInstWater = null;
                            try
                            {
                                FieldInfo fInstW = s_ccInstField;
                                if (ReferenceEquals(fInstW, null) && ReferenceEquals(s_ccInstProp, null))
                                {
                                    try { fInstW = ccTWater.GetField("instance", BindingFlags.Public | BindingFlags.Static); s_ccInstField = fInstW; } catch { }
                                }
                                if (!ReferenceEquals(fInstW, null)) ccInstWater = fInstW.GetValue(null);
                                else
                                {
                                    PropertyInfo piW = s_ccInstProp;
                                    if (ReferenceEquals(piW, null)) try { piW = ccTWater.GetProperty("instance", BindingFlags.Public | BindingFlags.Static); s_ccInstProp = piW; } catch { }
                                    if (!ReferenceEquals(piW, null)) ccInstWater = piW.GetValue(null, null);
                                }
                                if (ReferenceEquals(ccInstWater, null)) try { ccInstWater = CameraController.instance; } catch { }
                            }
                            catch { }
                            if (!ReferenceEquals(ccInstWater, null))
                            {
                                FieldInfo fMinColl = ccTWater.GetField("minCameraCollisionDist", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static);
                                if (!ReferenceEquals(fMinColl, null))
                                {
                                    object vMin = null;
                                    try { if ((fMinColl.Attributes & FieldAttributes.Static) != 0) vMin = fMinColl.GetValue(null); else vMin = fMinColl.GetValue(ccInstWater); } catch { vMin = null; }
                                    if (vMin is float) minCollDist = (float)vMin;
                                }
                            }
                        }
                    }
                    catch { minCollDist = 0.3f; }
                    Type cmType = Type.GetType("CollisionManager, Assembly-CSharp");
                    if (!ReferenceEquals(cmType, null))
                    {
                        object cmInst = null;
                        try
                        {
                            PropertyInfo piCm = cmType.GetProperty("instance", BindingFlags.Public | BindingFlags.Static);
                            if (!ReferenceEquals(piCm, null)) cmInst = piCm.GetValue(null, null);
                            else
                            {
                                FieldInfo fCm = cmType.GetField("instance", BindingFlags.Public | BindingFlags.Static);
                                if (!ReferenceEquals(fCm, null)) cmInst = fCm.GetValue(null);
                            }
                        }
                        catch { cmInst = null; }
                        if (!ReferenceEquals(cmInst, null))
                        {
                            MethodInfo mWater = cmType.GetMethod("IsBelowWaterRaycastHit", BindingFlags.Public | BindingFlags.Instance);
                            if (!ReferenceEquals(mWater, null))
                            {
                                RaycastHit rchWater = new RaycastHit();
                                Vector3 testPos = finalPos - Vector3.up * minCollDist;
                                object[] argsW = new object[] { testPos, rchWater };
                                // IsBelowWaterRaycastHit has signature (Vector3, ref RaycastHit) - need to handle ref via array
                                // try with 2 args where second is ref; invoke via reflection will update array[1] if method uses ref
                                object retW = null;
                                try { retW = mWater.Invoke(cmInst, argsW); } catch { retW = null; }
                                bool isBelow = false;
                                if (retW is bool) isBelow = (bool)retW;
                                if (isBelow)
                                {
                                    try
                                    {
                                        RaycastHit hitW = (RaycastHit)argsW[1];
                                        finalPos = hitW.point + Vector3.up * minCollDist;
                                    }
                                    catch { }
                                }
                            }
                        }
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
                // FASE 1 diagnostico detalhado: t / heightOffset / lookAtOffset / virtualHeadPos / desiredPos / finalPos / ratio / actorH / rect/aspect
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
                        // FASE1 extra - todas as variaveis atomicas do orbit para comparar P2 vs vanilla P1
                        try
                        {
                            float tLog = 0f;
                            try { tLog = _p2VertAngle / 90f * 0.5f + 0.5f; tLog = Mathf.Clamp01(tLog); } catch { tLog = -1f; }
                            float p1VertProbe = float.NaN;
                            float p1YawProbe = float.NaN;
                            string p1VertSrc = "none";
                            try
                            {
                                EnsureCcCache();
                                Type ccTypeTmp = s_ccType;
                                if (ReferenceEquals(ccTypeTmp, null)) try { ccTypeTmp = Type.GetType("CameraController, Assembly-CSharp"); s_ccType = ccTypeTmp; } catch { }
                                object ccInstTmp = null;
                                try
                                {
                                    FieldInfo fInstTmp = s_ccInstField;
                                    if (ReferenceEquals(fInstTmp, null) && ReferenceEquals(s_ccInstProp, null))
                                    {
                                        try { fInstTmp = ccTypeTmp.GetField("instance", BindingFlags.Public | BindingFlags.Static); s_ccInstField = fInstTmp; } catch { }
                                    }
                                    if (!ReferenceEquals(fInstTmp, null)) ccInstTmp = fInstTmp.GetValue(null);
                                    else
                                    {
                                        PropertyInfo piTmp = s_ccInstProp;
                                        if (ReferenceEquals(piTmp, null)) try { piTmp = ccTypeTmp.GetProperty("instance", BindingFlags.Public | BindingFlags.Static); s_ccInstProp = piTmp; } catch { }
                                        if (!ReferenceEquals(piTmp, null)) ccInstTmp = piTmp.GetValue(null, null);
                                    }
                                    if (ReferenceEquals(ccInstTmp, null)) try { ccInstTmp = CameraController.instance; } catch { }
                                }
                                catch { }
                                if (!ReferenceEquals(ccInstTmp, null) && !ReferenceEquals(ccTypeTmp, null))
                                {
                                    string[] candNames = new string[] { "vertAngle", "verticalAngle", "m_vertAngle", "m_verticalAngle", "pitch", "cameraPitch", "orbitPitch", "m_pitch", "_vertAngle", "_verticalAngle" };
                                    for (int ci = 0; ci < candNames.Length; ci++)
                                    {
                                        try
                                        {
                                            FieldInfo fCand = ccTypeTmp.GetField(candNames[ci], BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static);
                                            if (ReferenceEquals(fCand, null)) continue;
                                            object vv = null;
                                            try { if ((fCand.Attributes & FieldAttributes.Static) != 0) vv = fCand.GetValue(null); else vv = fCand.GetValue(ccInstTmp); } catch { vv = null; }
                                            if (vv is float) { p1VertProbe = (float)vv; p1VertSrc = candNames[ci]; break; }
                                        }
                                        catch { }
                                    }
                                    if (float.IsNaN(p1VertProbe))
                                    {
                                        for (int ci = 0; ci < candNames.Length; ci++)
                                        {
                                            try
                                            {
                                                PropertyInfo pCand = ccTypeTmp.GetProperty(candNames[ci], BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static);
                                                if (ReferenceEquals(pCand, null)) continue;
                                                object vv2 = null;
                                                try { vv2 = pCand.GetValue(ccInstTmp, null); } catch { try { vv2 = pCand.GetValue(null, null); } catch { vv2 = null; } }
                                                if (vv2 is float) { p1VertProbe = (float)vv2; p1VertSrc = candNames[ci] + "(prop)"; break; }
                                            }
                                            catch { }
                                        }
                                    }
                                    // yaw probe
                                    string[] yawNames = new string[] { "yaw", "horizontalAngle", "m_yaw", "orbitYaw", "_yaw", "cameraYaw", "rotationY" };
                                    for (int yi = 0; yi < yawNames.Length; yi++)
                                    {
                                        try
                                        {
                                            FieldInfo fY = ccTypeTmp.GetField(yawNames[yi], BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static);
                                            if (ReferenceEquals(fY, null)) continue;
                                            object yv = null;
                                            try { if ((fY.Attributes & FieldAttributes.Static) != 0) yv = fY.GetValue(null); else yv = fY.GetValue(ccInstTmp); } catch { yv = null; }
                                            if (yv is float) { p1YawProbe = (float)yv; break; }
                                        }
                                        catch { }
                                    }
                                }
                            }
                            catch { }
                            // rect / aspect / pixelRect para H4
                            string p1RectS = "null";
                            string p2RectS = "null";
                            string p1AspectS = "?";
                            string p2AspectS = "?";
                            string p1PixS = "?";
                            string p2PixS = "?";
                            try { if (!ReferenceEquals(_p1cam, null)) { Rect r1 = _p1cam.rect; p1RectS = string.Format("{0:F2},{1:F2},{2:F2},{3:F2}", r1.x, r1.y, r1.width, r1.height); } } catch { }
                            try { if (!ReferenceEquals(_p2cam, null)) { Rect r2 = _p2cam.rect; p2RectS = string.Format("{0:F2},{1:F2},{2:F2},{3:F2}", r2.x, r2.y, r2.width, r2.height); } } catch { }
                            try { if (!ReferenceEquals(_p1cam, null)) p1AspectS = _p1cam.aspect.ToString("F3"); } catch { }
                            try { if (!ReferenceEquals(_p2cam, null)) p2AspectS = _p2cam.aspect.ToString("F3"); } catch { }
                            try { if (!ReferenceEquals(_p1cam, null)) { Rect pr1 = _p1cam.pixelRect; p1PixS = string.Format("{0:F0},{1:F0},{2:F0},{3:F0}", pr1.x, pr1.y, pr1.width, pr1.height); } } catch { }
                            try { if (!ReferenceEquals(_p2cam, null)) { Rect pr2 = _p2cam.pixelRect; p2PixS = string.Format("{0:F0},{1:F0},{2:F0},{3:F0}", pr2.x, pr2.y, pr2.width, pr2.height); } } catch { }
                            float actHDbg = 1.72f;
                            try
                            {
                                object locoDbg = null;
                                try { locoDbg = p2.loco; } catch { locoDbg = null; }
                                if (!ReferenceEquals(locoDbg, null))
                                {
                                    Type ltDbg = null;
                                    try { ltDbg = locoDbg.GetType(); } catch { ltDbg = null; }
                                    if (!ReferenceEquals(ltDbg, null)) EnsureLocoCache(ltDbg);
                                    FieldInfo fHDbg = s_locoHeightField;
                                    if (ReferenceEquals(fHDbg, null) && !ReferenceEquals(ltDbg, null)) try { fHDbg = ltDbg.GetField("actorHeight", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance); s_locoHeightField = fHDbg; } catch { }
                                    if (!ReferenceEquals(fHDbg, null)) { object hvDbg = fHDbg.GetValue(locoDbg); if (hvDbg is float) actHDbg = (float)hvDbg; }
                                }
                            }
                            catch { actHDbg = 1.72f; }
                            string diag2 = string.Format("FASE1 t={0:F3} P2 vert={1:F1} P1 vert~={2:F1}({3}) P1yaw~={4:F1} | P2 lookAtOff={5} heightOff={6} | followTarget={7} virtHead={8} desired={9} final={10} ratio={11:F3} actH={12:F2} dt={13:F4} | P1 rect={14} pix={15} asp={16} | P2 rect={17} pix={18} asp={19} | defOff={20} gameDist={21} fovBase={22:F1} finalFov={23:F1}",
                                tLog, _p2VertAngle, p1VertProbe, p1VertSrc, p1YawProbe,
                                lookAtOffset.ToString(), heightOffset.ToString(),
                                playerFollowTarget.ToString(), virtualHeadPos.ToString(), desiredPos.ToString(), finalPos.ToString(), ratio, actHDbg, dt,
                                p1RectS, p1PixS, p1AspectS, p2RectS, p2PixS, p2AspectS,
                                _defaultOffset.ToString(), gameCameraDist.ToString(), fovVal, finalFov);
                            try { UnityEngine.Debug.Log(diag2); } catch { }
                        }
                        catch { }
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
    }
}
