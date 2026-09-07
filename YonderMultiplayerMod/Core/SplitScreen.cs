using System;
using System.Reflection;
using UnityEngine;

namespace YonderMultiplayerMod.Core
{
    /// <summary>
    /// Split-screen vertical stacked (P1 topo, P2 baixo). Ultrawide 2560x1080 friendly.
    /// CoopConfig.SplitVertical reserva lado-a-lado futuro. net35 Unity 5.6 CLR2 — try/catch + ReferenceEquals + string.Format.
    /// </summary>
    public static class SplitScreen
    {
        private static GameObject _p2camGO;
        private static Camera _p1cam;
        private static Camera _p2cam;
        private static bool _splitActive;
        private static Vector3 _defaultOffset = new Vector3(0f, 2f, 0f);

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
            if (ReferenceEquals(cam, null))
            {
                try { cam = Camera.main; } catch { cam = null; }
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
                            // prefer enabled camera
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
                            cam = all[0];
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
                            // check enabled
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

                // capturar offset defaultGameCameraTargetPos (static)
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

                // rect inicial sera aplicado via ApplyRects após criar p2cam (sem Destroy na troca futuro)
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

                // destruir AudioListener/AkGameObj no ramo P2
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

                // garantir só 1 AudioListener enabled (P1)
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
                    try { DisableSplit(); } catch { }
                    return;
                }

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

                Vector3 offset = _defaultOffset;
                try { if (offset.sqrMagnitude < 0.01f) offset = new Vector3(0f, 2f, 0f); } catch { offset = new Vector3(0f, 2f, 0f); }

                try
                {
                    PlayerController p1 = null;
                    try { p1 = PlayerRegistry.P1; } catch { p1 = null; }
                    if (!ReferenceEquals(p1, null) && !ReferenceEquals(_p1cam, null))
                    {
                        Vector3 p1pos = Vector3.zero;
                        try
                        {
                            MethodInfo mb1 = p1.GetType().GetMethod("GetBodyPos", BindingFlags.Public | BindingFlags.Instance);
                            if (!ReferenceEquals(mb1, null))
                            {
                                object v = mb1.Invoke(p1, null);
                                if (v is Vector3) p1pos = (Vector3)v;
                                else p1pos = p1.transform.position;
                            }
                            else
                            {
                                MethodInfo gp1 = p1.GetType().GetMethod("GetPos", BindingFlags.Public | BindingFlags.Instance);
                                if (!ReferenceEquals(gp1, null))
                                {
                                    object v = gp1.Invoke(p1, null);
                                    if (v is Vector3) p1pos = (Vector3)v;
                                    else p1pos = p1.transform.position;
                                }
                                else p1pos = p1.transform.position;
                            }
                        }
                        catch { try { p1pos = p1.transform.position; } catch { } }

                        Vector3 p1camPos = Vector3.zero;
                        try { p1camPos = _p1cam.transform.position; } catch { }

                        Vector3 delta = Vector3.zero;
                        try { delta = p1camPos - (p1pos + offset); } catch { delta = Vector3.zero; }

                        Vector3 target = p2pos + offset + delta;
                        try { _p2cam.transform.position = target; } catch { }
                        try { _p2cam.transform.rotation = _p1cam.transform.rotation; } catch { }
                    }
                    else
                    {
                        try { _p2cam.transform.position = p2pos + offset; } catch { }
                        try { if (!ReferenceEquals(_p1cam, null)) _p2cam.transform.rotation = _p1cam.transform.rotation; } catch { }
                    }
                }
                catch
                {
                    try { _p2cam.transform.position = p2pos + offset; } catch { }
                }

                // garantir só 1 AudioListener enabled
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
