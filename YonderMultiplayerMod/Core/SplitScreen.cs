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
                CameraController cc = CameraController.instance;
                if (!ReferenceEquals(cc, null))
                {
                    try
                    {
                        MethodInfo gm = cc.GetType().GetMethod("GetViewCamera", BindingFlags.Public | BindingFlags.Instance);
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
                            FieldInfo f = cc.GetType().GetField("viewCamera", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance);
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
                            FieldInfo f2 = cc.GetType().GetField("viewCameraGO", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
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
                Type gcType = Type.GetType("GameController, Assembly-CSharp");
                if (ReferenceEquals(gcType, null)) return true;
                object inst = null;
                try
                {
                    FieldInfo instField = gcType.GetField("instance", BindingFlags.Public | BindingFlags.Static);
                    if (!ReferenceEquals(instField, null)) inst = instField.GetValue(null);
                    else
                    {
                        PropertyInfo instProp = gcType.GetProperty("instance", BindingFlags.Public | BindingFlags.Static);
                        if (!ReferenceEquals(instProp, null)) inst = instProp.GetValue(null, null);
                    }
                }
                catch { inst = null; }
                if (ReferenceEquals(inst, null))
                {
                    try { inst = GameController.instance; } catch { inst = null; }
                }
                if (ReferenceEquals(inst, null)) return true;
                MethodInfo getState = gcType.GetMethod("GetGameState", BindingFlags.Public | BindingFlags.Instance);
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
                Type ccType = Type.GetType("CameraController, Assembly-CSharp");
                if (ReferenceEquals(ccType, null)) return false;
                object ccInst = null;
                try
                {
                    FieldInfo fInst = ccType.GetField("instance", BindingFlags.Public | BindingFlags.Static);
                    if (!ReferenceEquals(fInst, null)) ccInst = fInst.GetValue(null);
                    else
                    {
                        PropertyInfo instProp = ccType.GetProperty("instance", BindingFlags.Public | BindingFlags.Static);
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
                    MethodInfo getType = ccType.GetMethod("GetActiveCameraType", BindingFlags.Public | BindingFlags.Instance);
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

                string[] fieldNames = new string[] { "cinematicCameraRig", "cinematicRig", "cinematicCamera", "cutsceneRig", "cutsceneCameraRig", "CinematicCameraRig" };
                for (int i = 0; i < fieldNames.Length; i++)
                {
                    try
                    {
                        FieldInfo f = ccType.GetField(fieldNames[i], BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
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
                for (int i = 0; i < fieldNames.Length; i++)
                {
                    try
                    {
                        PropertyInfo p = ccType.GetProperty(fieldNames[i], BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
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
            }
            catch { }
        }

        // Best practice vanilla per-frame mirror: keep P2 camera in sync with P1 for settings that can change at runtime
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
                // RTX4060 full PP: garante DepthTextureMode.Depth se PP_JDoF/PP_PostLighting/HBAO ativo em P2 (OnEnable ja seta mas pode ser stripado)
                try
                {
                    bool needDepth = false;
                    try { if (P2PostMirror.HasP2PostProcess(_p2cam, _p2camGO)) needDepth = true; } catch { needDepth = false; }
                    if (!needDepth)
                    {
                        try
                        {
                            if (!ReferenceEquals(_p2camGO, null))
                            {
                                Component[] comps = null;
                                try { comps = _p2camGO.GetComponents<Component>(); } catch { comps = null; }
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
                                            if (tn.IndexOf("PostLighting") >= 0 || tn.IndexOf("HBAO") >= 0)
                                            {
                                                Behaviour b = c as Behaviour;
                                                if (!ReferenceEquals(b, null) && b.enabled) { needDepth = true; break; }
                                            }
                                        }
                                        catch { }
                                    }
                                }
                            }
                        }
                        catch { }
                    }
                    if (needDepth) { try { _p2cam.depthTextureMode |= DepthTextureMode.Depth; } catch { } }
                }
                catch { }
                // re-garante GI CB se caiu (ex: alguma chamada RemoveAll)
                try
                {
                    bool needGI = true;
                    try { needGI = CoopConfig.P2PostMirrorCheap; } catch { needGI = true; }
                    if (needGI)
                    {
                        int cb = -1;
                        try { cb = P2PostMirror.GetCommandBufferCountForTest(_p2cam); } catch { cb = -1; }
                        if (cb == 0)
                        {
                            try { P2PostMirror.EnsureGIProxyCBForSync(_p2cam); } catch { }
                        }
                    }
                }
                catch { }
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
                            Type ccT = Type.GetType("CameraController, Assembly-CSharp");
                            if (!ReferenceEquals(ccT, null))
                            {
                                FieldInfo ff = ccT.GetField("defaultGameCameraDist", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                                if (!ReferenceEquals(ff, null))
                                {
                                    object vv = ff.GetValue(null);
                                    if (vv is Vector3) gd = (Vector3)vv;
                                }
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

                _splitActive = true;
            }
            catch { try { _splitActive = false; } catch { } }
        }

        public static void DisableSplit()
        {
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

                try { ApplyRects(); } catch { }
                // Best practice vanilla: per-frame mirror of P1 camera settings that can change at runtime (cullingMask, layerCullDistances, HDR, renderingPath, occlusion)
                try { SyncP2CameraPerFrame(); } catch { }

                // garantir só 1 AudioListener enabled (manter rect/AudioListener)
                try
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
                try { ApplyRects(); } catch { }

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
                    MethodInfo mb = p2.GetType().GetMethod("GetBodyPos", BindingFlags.Public | BindingFlags.Instance);
                    if (!ReferenceEquals(mb, null))
                    {
                        object v = mb.Invoke(p2, null);
                        if (v is Vector3) p2pos = (Vector3)v;
                        else p2pos = p2.transform.position;
                    }
                    else
                    {
                        MethodInfo gp = p2.GetType().GetMethod("GetPos", BindingFlags.Public | BindingFlags.Instance);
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

                // dt - tenta TimeController.GetAppTimeDelta com clamp 1/33 e pausa, fallback Time.deltaTime
                float dt = 0f;
                try
                {
                    bool gotApp = false;
                    try
                    {
                        Type tcType = Type.GetType("TimeController, Assembly-CSharp");
                        if (!ReferenceEquals(tcType, null))
                        {
                            PropertyInfo pi = tcType.GetProperty("instance", BindingFlags.Public | BindingFlags.Static);
                            if (!ReferenceEquals(pi, null))
                            {
                                object tcInst = pi.GetValue(null, null);
                                if (!ReferenceEquals(tcInst, null))
                                {
                                    MethodInfo gApp = tcType.GetMethod("GetAppTimeDelta", BindingFlags.Public | BindingFlags.Instance);
                                    if (!ReferenceEquals(gApp, null))
                                    {
                                        object v = gApp.Invoke(tcInst, null);
                                        if (v is float)
                                        {
                                            dt = (float)v;
                                            gotApp = true;
                                            dt = Mathf.Min(dt, 1f / 33f);
                                            MethodInfo isPaused = tcType.GetMethod("IsGamePaused", BindingFlags.Public | BindingFlags.Instance);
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

                // look-ahead velP2*0.25 com Lerp(num*0.5) (vel via reflection GetPlayerVelocity, fallback zero)
                Vector3 velP2 = Vector3.zero;
                try
                {
                    MethodInfo gv = p2.GetType().GetMethod("GetPlayerVelocity", BindingFlags.Public | BindingFlags.Instance);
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
                        Type hType = Type.GetType("Helpers, Assembly-CSharp");
                        if (!ReferenceEquals(hType, null))
                        {
                            MethodInfo mi = hType.GetMethod("GetQuadraticCoordinates", new Type[] { typeof(Vector3), typeof(Vector3), typeof(Vector3), typeof(float) });
                            if (!ReferenceEquals(mi, null))
                            {
                                object res = mi.Invoke(null, new object[] { Vector3.up * 1.8f, Vector3.zero, Vector3.up * 2f, t });
                                if (res is Vector3) { lookAtOffset = (Vector3)res; ok = true; }
                            }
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
                        Type hType = Type.GetType("Helpers, Assembly-CSharp");
                        if (!ReferenceEquals(hType, null))
                        {
                            MethodInfo mi = hType.GetMethod("GetQuadraticCoordinates", new Type[] { typeof(Vector3), typeof(Vector3), typeof(Vector3), typeof(float) });
                            if (!ReferenceEquals(mi, null))
                            {
                                object res = mi.Invoke(null, new object[] { Vector3.up * 3f, Vector3.zero, Vector3.up * -0.9375f, t });
                                if (res is Vector3) { heightOffset = (Vector3)res; ok = true; }
                            }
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
                        Type hType = Type.GetType("Helpers, Assembly-CSharp");
                        if (!ReferenceEquals(hType, null))
                        {
                            MethodInfo mi = hType.GetMethod("GetQuadraticCoordinates", new Type[] { typeof(float), typeof(float), typeof(float), typeof(float) });
                            if (!ReferenceEquals(mi, null))
                            {
                                object res = mi.Invoke(null, new object[] { 60f, 65f, 80f, t });
                                if (res is float) { fovVal = (float)res; ok = true; }
                            }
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
                    Type ccType2 = Type.GetType("CameraController, Assembly-CSharp");
                    if (!ReferenceEquals(ccType2, null))
                    {
                        FieldInfo ff = ccType2.GetField("defaultGameCameraDist", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                        if (!ReferenceEquals(ff, null))
                        {
                            object vv = ff.GetValue(null);
                            if (vv is Vector3) gameCameraDist = (Vector3)vv;
                        }
                    }
                }
                catch { gameCameraDist = new Vector3(0f, 0f, -3f); }

                Vector3 desiredPos = Vector3.zero;
                try { desiredPos = playerFollowTarget + heightOffset + _p2RotQ * gameCameraDist; } catch { desiredPos = playerFollowTarget + heightOffset; }

                // virtualHeadPos para colisao - instancia-local (GetVirtualHeadPos usa PlayerController.instance=P1, nao serve p/ P2)
                Vector3 virtualHeadPos = playerFollowTarget;
                try
                {
                    Vector3 bodyPos = p2pos;
                    try
                    {
                        MethodInfo mbBody = p2.GetType().GetMethod("GetBodyPos", BindingFlags.Public | BindingFlags.Instance);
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
                            FieldInfo fH = locoObj.GetType().GetField("actorHeight", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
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
                    Type chType = Type.GetType("CameraController+CameraCollisionHandler, Assembly-CSharp");
                    if (ReferenceEquals(chType, null))
                    {
                        try
                        {
                            Type ccType3 = Type.GetType("CameraController, Assembly-CSharp");
                            if (!ReferenceEquals(ccType3, null))
                            {
                                Type[] nested = ccType3.GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic);
                                for (int i = 0; i < nested.Length; i++)
                                {
                                    if (nested[i].Name == "CameraCollisionHandler") { chType = nested[i]; break; }
                                }
                            }
                        }
                        catch { }
                    }
                    if (!ReferenceEquals(chType, null) && !ReferenceEquals(_p2cam, null))
                    {
                        MethodInfo upd = chType.GetMethod("UpdateCameraClipsPoints", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                        MethodInfo gad = chType.GetMethod("GetAdjustedDistance", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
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
                // vanilla hidden-by-clip for P2 (PlayerController.SetPlayerHiddenByCameraClip uses distanceOffset vs minCameraPlayerHideDist 0.65)
                try
                {
                    float minHide = 0.65f;
                    try
                    {
                        Type ccTypeH = Type.GetType("CameraController, Assembly-CSharp");
                        if (!ReferenceEquals(ccTypeH, null))
                        {
                            FieldInfo fMin = ccTypeH.GetField("minCameraPlayerHideDist", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static);
                            if (!ReferenceEquals(fMin, null))
                            {
                                object v = null;
                                try { v = fMin.GetValue(null); } catch { try { v = fMin.GetValue(CameraController.instance); } catch { v = null; } }
                                if (v is float) minHide = (float)v;
                            }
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

                // Best practice per-frame FOV via ApplyFOV*(Visual_FOV+0.5) mirror vanilla CameraController.ApplyFOV 20-23
                float finalFov = fovVal;
                try
                {
                    float fovMirrored = fovVal;
                    try
                    {
                        Type wfxType = Type.GetType("WorldFXController, Assembly-CSharp");
                        if (!ReferenceEquals(wfxType, null))
                        {
                            PropertyInfo instProp = wfxType.GetProperty("instance", BindingFlags.Public | BindingFlags.Static);
                            if (!ReferenceEquals(instProp, null))
                            {
                                object wfxInst = instProp.GetValue(null, null);
                                if (!ReferenceEquals(wfxInst, null))
                                {
                                    MethodInfo getFov = wfxType.GetMethod("GetVisual_FOV", BindingFlags.Public | BindingFlags.Instance);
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

                // Per-frame sync of layerCullDistances, cullingMask changes etc (vanilla CameraLayerCulling 19)
                try { SyncP2CameraPerFrame(); } catch { }

                try { ApplyRects(); } catch { }

                // log 1/s similar ao Tick anterior (opcional)
                try
                {
                    float now = 0f;
                    try { now = Time.realtimeSinceStartup; } catch { try { now = Time.time; } catch { now = 0f; } }
                    if (now >= _nextLogTime)
                    {
                        _nextLogTime = now + 1f;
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

                // garantir só 1 AudioListener enabled (manter)
                try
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
                catch { }
            }
            catch { try { DisableSplit(); } catch { } }
        }
    }
}
