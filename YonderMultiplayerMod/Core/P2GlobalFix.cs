using System;
using System.Reflection;
using UnityEngine;

namespace YonderMultiplayerMod.Core
{
    /// <summary>
    /// Fixes global shader leak for split-screen: keywords (ENABLE_GI/AO) + view-dependent matrices (gViewProj etc).
    /// Hooks Camera.onPreCull/onPreRender to push correct globals per-camera just before render.
    /// Net35 Unity 5.6 CLR2 — no ?. , no string interpolation, no LINQ.
    /// </summary>
    public static class P2GlobalFix
    {
        private static bool _hooked = false;
        private static Camera _p1;
        private static Camera _p2;
        private static readonly object _lock = new object();
        // Snapshot do estado P1 para restaurar apos P2 renderizar (evita state leak 1-frame jitter P1)
        private static Matrix4x4 _p1ViewProj = Matrix4x4.identity;
        private static Matrix4x4 _p1ViewProjInv = Matrix4x4.identity;
        private static Matrix4x4 _p1ViewProjInvAlt = Matrix4x4.identity;
        private static Matrix4x4 _p1ClipToWorld = Matrix4x4.identity;
        private static bool _hasSnapshot = false;
        private static bool _snapshotKeywordsAO = true;
        private static bool _snapshotKeywordsGI = false;

        internal static bool IsEnabled()
        {
            try { return CoopConfig.P2GlobalFixEnabled; } catch { return true; }
        }

        // Hook when split active
        public static void Hook(Camera p1cam, Camera p2cam)
        {
            try
            {
                if (!IsEnabled()) return;
                if (ReferenceEquals(p1cam, null) || ReferenceEquals(p2cam, null)) return;
                lock (_lock)
                {
                    if (_hooked && ReferenceEquals(_p1, p1cam) && ReferenceEquals(_p2, p2cam)) return;
                    // unhook old if different
                    if (_hooked) UnhookInternal();
                    _p1 = p1cam;
                    _p2 = p2cam;
                    try
                    {
                        Camera.onPreCull += OnPreCull;
                    }
                    catch (Exception ex) { try { Debug.Log(string.Format("[YonderMultiplayerMod] P2GlobalFix onPreCull hook fail {0}:{1}", ex.GetType().Name, ex.Message)); } catch { } }
                    try
                    {
                        Camera.onPreRender += OnPreRender;
                    }
                    catch (Exception ex2) { try { Debug.Log(string.Format("[YonderMultiplayerMod] P2GlobalFix onPreRender hook fail {0}:{1}", ex2.GetType().Name, ex2.Message)); } catch { } }
                    try
                    {
                        Camera.onPostRender += OnPostRender;
                    }
                    catch (Exception ex3) { try { Debug.Log(string.Format("[YonderMultiplayerMod] P2GlobalFix onPostRender hook fail {0}:{1}", ex3.GetType().Name, ex3.Message)); } catch { } }
                    _hooked = true;
                    try { Debug.Log(string.Format("[YonderMultiplayerMod] P2GlobalFix hooked p1={0} p2={1}", p1cam.GetInstanceID(), p2cam.GetInstanceID())); } catch { }
                }
            }
            catch { }
        }

        public static void Unhook()
        {
            try
            {
                lock (_lock)
                {
                    UnhookInternal();
                }
            }
            catch { }
        }

        private static void UnhookInternal()
        {
            try
            {
                if (_hooked)
                {
                    try { Camera.onPreCull -= OnPreCull; } catch { }
                    try { Camera.onPreRender -= OnPreRender; } catch { }
                    try { Camera.onPostRender -= OnPostRender; } catch { }
                    try { Debug.Log("[YonderMultiplayerMod] P2GlobalFix unhooked"); } catch { }
                }
            }
            catch { }
            _hooked = false;
            _hasSnapshot = false;
            _p1 = null;
            _p2 = null;
        }

        private static void SaveSnapshot()
        {
            try
            {
                try { _p1ViewProj = Shader.GetGlobalMatrix("gViewProj"); } catch { _p1ViewProj = Matrix4x4.identity; }
                try { _p1ViewProjInv = Shader.GetGlobalMatrix("gViewProjInv"); } catch { _p1ViewProjInv = Matrix4x4.identity; }
                try { _p1ViewProjInvAlt = Shader.GetGlobalMatrix("_ViewProjInv"); } catch { _p1ViewProjInvAlt = Matrix4x4.identity; }
                try { _p1ClipToWorld = Shader.GetGlobalMatrix("gClipToWorld"); } catch { _p1ClipToWorld = Matrix4x4.identity; }
                try { _snapshotKeywordsAO = Shader.IsKeywordEnabled("ENABLE_AO"); } catch { _snapshotKeywordsAO = true; }
                try { _snapshotKeywordsGI = Shader.IsKeywordEnabled("ENABLE_GI"); } catch { _snapshotKeywordsGI = false; }
                _hasSnapshot = true;
            }
            catch { _hasSnapshot = false; }
        }

        private static void RestoreSnapshot()
        {
            try
            {
                if (!_hasSnapshot) return;
                try { Shader.SetGlobalMatrix("gViewProj", _p1ViewProj); } catch { }
                try { Shader.SetGlobalMatrix("gViewProjInv", _p1ViewProjInv); } catch { }
                try { Shader.SetGlobalMatrix("_ViewProjInv", _p1ViewProjInvAlt); } catch { }
                try { Shader.SetGlobalMatrix("gClipToWorld", _p1ClipToWorld); } catch { }
                try
                {
                    if (_snapshotKeywordsAO) Shader.EnableKeyword("ENABLE_AO");
                    else Shader.DisableKeyword("ENABLE_AO");
                }
                catch { }
                try
                {
                    if (_snapshotKeywordsGI) Shader.EnableKeyword("ENABLE_GI");
                    else Shader.DisableKeyword("ENABLE_GI");
                }
                catch { }
                _hasSnapshot = false;
            }
            catch { }
        }

        private static void OnPreCull(Camera cam)
        {
            try
            {
                if (!IsEnabled()) return;
                if (ReferenceEquals(cam, null) || cam == null) return;
                try { if (ReferenceEquals(_p1, null) && _p1 == null && ReferenceEquals(_p2, null) && _p2 == null) return; } catch { }
                bool isP2 = false;
                bool isP1 = false;
                try { isP2 = ReferenceEquals(cam, _p2) || (!ReferenceEquals(_p2, null) && cam.GetInstanceID() == _p2.GetInstanceID()); } catch { }
                try { isP1 = ReferenceEquals(cam, _p1) || (!ReferenceEquals(_p1, null) && cam.GetInstanceID() == _p1.GetInstanceID()); } catch { }
                if (!isP1 && !isP2) return;
                try
                {
                    if (isP2 && SplitScreen.IsCinematicNow()) return;
                }
                catch { }
                if (isP2)
                {
                    // Salva estado P1 antes de sujar com P2
                    SaveSnapshot();
                }
                PushMatrices(cam);
            }
            catch { }
        }

        private static void OnPreRender(Camera cam)
        {
            try
            {
                if (!IsEnabled()) return;
                if (ReferenceEquals(cam, null) || cam == null) return;
                try { if (ReferenceEquals(_p1, null) && _p1 == null && ReferenceEquals(_p2, null) && _p2 == null) return; } catch { }
                bool isP2 = false;
                bool isP1 = false;
                try { isP2 = ReferenceEquals(cam, _p2) || (!ReferenceEquals(_p2, null) && cam.GetInstanceID() == _p2.GetInstanceID()); } catch { }
                try { isP1 = ReferenceEquals(cam, _p1) || (!ReferenceEquals(_p1, null) && cam.GetInstanceID() == _p1.GetInstanceID()); } catch { }
                if (!isP1 && !isP2) return;
                try
                {
                    if (isP2 && SplitScreen.IsCinematicNow()) return;
                }
                catch { }
                if (isP2 && !_hasSnapshot)
                {
                    SaveSnapshot();
                }
                // keywords are global — set per-camera before its opaque
                if (isP2) PushKeywordsP2();
                else PushKeywordsP1();
                // also push matrices again (OnPreRender fires after cull, ensures correct for image effects)
                PushMatrices(cam);
            }
            catch { }
        }

        private static void OnPostRender(Camera cam)
        {
            try
            {
                if (!IsEnabled()) return;
                if (ReferenceEquals(cam, null) || cam == null) return;
                try { if (ReferenceEquals(_p1, null) && _p1 == null && ReferenceEquals(_p2, null) && _p2 == null) return; } catch { }
                bool isP2 = false;
                try { isP2 = ReferenceEquals(cam, _p2) || (!ReferenceEquals(_p2, null) && cam.GetInstanceID() == _p2.GetInstanceID()); } catch { isP2 = false; }
                if (!isP2) return;
                try
                {
                    if (SplitScreen.IsCinematicNow()) return;
                }
                catch { }
                // Restaura P1 imediatamente apos P2 desenhar — evita state leak no proximo LateTick de P1
                RestoreSnapshot();
            }
            catch { }
        }

        private static void PushMatrices(Camera cam)
        {
            try
            {
                if (ReferenceEquals(cam, null)) return;
                Matrix4x4 w2c = cam.worldToCameraMatrix;
                Matrix4x4 proj = cam.projectionMatrix;
                Matrix4x4 gpuProj = GL.GetGPUProjectionMatrix(proj, false);
                // OpenGL fix parity with WorldFXController.UpdateDependantSystems (5.6) — use string match to avoid GraphicsDeviceType compile variance
                bool isOpenGL = false;
                try
                {
                    string gdt = "";
                    try { gdt = SystemInfo.graphicsDeviceType.ToString(); } catch { gdt = ""; }
                    if (gdt != null && gdt.IndexOf("OpenGL") >= 0) isOpenGL = true;
                    if (isOpenGL)
                    {
                        for (int i = 0; i < 4; i++)
                        {
                            try { gpuProj[2, i] = gpuProj[2, i] * 0.5f + gpuProj[3, i] * 0.5f; } catch { }
                        }
                    }
                }
                catch { }
                Matrix4x4 viewProj = gpuProj * w2c;
                Matrix4x4 viewProjInv = Matrix4x4.zero;
                try { viewProjInv = viewProj.inverse; } catch { try { viewProjInv = Matrix4x4.Inverse(viewProj); } catch { viewProjInv = Matrix4x4.identity; } }

                // gViewProj / gViewProjInv / gClipToWorld are used by fog/grass/GI shaders
                try { Shader.SetGlobalMatrix("gViewProj", viewProj); } catch { }
                try { Shader.SetGlobalMatrix("gViewProjInv", viewProjInv); } catch { }
                try { Shader.SetGlobalMatrix("_ViewProjInv", viewProjInv); } catch { }

                // gClipToWorld = Inverse(gpuProj2 * w2c) * TRS(0,0,-gpuProj2[2,2])  — matches WorldFXController 406
                try
                {
                    Matrix4x4 gpuProj2 = GL.GetGPUProjectionMatrix(proj, false);
                    // extra variant used in WorldFXController for clipToWorld (with [3,2]=0)
                    int a = 2;
                    int b = 3;
                    float backup = 0f;
                    try { backup = gpuProj2[2, 2]; } catch { backup = 0f; }
                    try { gpuProj2[3, 2] = 0f; } catch { }
                    try { gpuProj2[a, b] = 0f; } catch { }
                    try { gpuProj2[3, 3] = 1f; } catch { }
                    Matrix4x4 clipToWorld = Matrix4x4.identity;
                    try { clipToWorld = Matrix4x4.Inverse(gpuProj2 * w2c) * Matrix4x4.TRS(new Vector3(0f, 0f, -backup), Quaternion.identity, Vector3.one); } catch { }
                    try { Shader.SetGlobalMatrix("gClipToWorld", clipToWorld); } catch { }
                }
                catch { }

                // also ensure per-cam depthTextureMode etc already synced elsewhere — no-op here
            }
            catch { }
        }

        private static void PushKeywordsP1()
        {
            try
            {
                // P1 should respect vanilla quality settings
                bool wantAO = true;
                try
                {
                    if (!ReferenceEquals(WorldFXController.instance, null))
                    {
                        int q = 0;
                        try { q = WorldFXController.instance.GetVisual_AOQuality(); } catch { q = 1; }
                        wantAO = q > 0;
                    }
                }
                catch { wantAO = true; }
                try
                {
                    if (wantAO) Shader.EnableKeyword("ENABLE_AO");
                    else Shader.DisableKeyword("ENABLE_AO");
                }
                catch { }
                // GI follows singleton
                try
                {
                    Type t = P2PostMirror.FindType("GIProxy");
                    bool giOn = false;
                    if (!ReferenceEquals(t, null))
                    {
                        FieldInfo fInst = t.GetField("instance", BindingFlags.Public | BindingFlags.Static);
                        if (ReferenceEquals(fInst, null)) fInst = t.GetField("instance", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                        object inst = null;
                        if (!ReferenceEquals(fInst, null)) inst = fInst.GetValue(null);
                        if (!ReferenceEquals(inst, null))
                        {
                            MethodInfo mi = t.GetMethod("IsGISystemEnabled", BindingFlags.Public | BindingFlags.Instance);
                            if (!ReferenceEquals(mi, null))
                            {
                                object v = mi.Invoke(inst, null);
                                if (v is bool) giOn = (bool)v;
                            }
                        }
                    }
                    if (giOn) Shader.EnableKeyword("ENABLE_GI");
                    else Shader.DisableKeyword("ENABLE_GI");
                }
                catch { }
            }
            catch { }
        }

        private static void PushKeywordsP2()
        {
            try
            {
                bool allowHBAO = false;
                try { allowHBAO = CoopConfig.P2PostMirrorHBAO; } catch { allowHBAO = false; }
                // When HBAO off, force AO keyword off for P2 to avoid sampling black AO (P1-only HBAO buffer)
                if (!allowHBAO)
                {
                    try { Shader.DisableKeyword("ENABLE_AO"); } catch { }
                }
                else
                {
                    // if HBAO allowed, mirror P1 logic (quality>0 enables)
                    bool wantAO = true;
                    try
                    {
                        if (!ReferenceEquals(WorldFXController.instance, null))
                        {
                            int q = 0;
                            try { q = WorldFXController.instance.GetVisual_AOQuality(); } catch { q = 1; }
                            wantAO = q > 0;
                        }
                    }
                    catch { wantAO = true; }
                    try
                    {
                        if (wantAO) Shader.EnableKeyword("ENABLE_AO");
                        else Shader.DisableKeyword("ENABLE_AO");
                    }
                    catch { }
                }
                // GI keyword: must match singleton, but P2 fog's CommandBuffer samples GIProxy_Deferred lightBuffer (singleton screen-size)
                // If GI disabled, ensure P2 also disabled — P1 already does, but enforce for P2 render order
                try
                {
                    Type t = P2PostMirror.FindType("GIProxy");
                    bool giOn = false;
                    if (!ReferenceEquals(t, null))
                    {
                        FieldInfo fInst = t.GetField("instance", BindingFlags.Public | BindingFlags.Static);
                        if (ReferenceEquals(fInst, null)) fInst = t.GetField("instance", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                        object inst = null;
                        if (!ReferenceEquals(fInst, null)) inst = fInst.GetValue(null);
                        if (!ReferenceEquals(inst, null))
                        {
                            MethodInfo mi = t.GetMethod("IsGISystemEnabled", BindingFlags.Public | BindingFlags.Instance);
                            if (!ReferenceEquals(mi, null))
                            {
                                object v = mi.Invoke(inst, null);
                                if (v is bool) giOn = (bool)v;
                            }
                        }
                    }
                    if (giOn) Shader.EnableKeyword("ENABLE_GI");
                    else Shader.DisableKeyword("ENABLE_GI");
                }
                catch { }
            }
            catch { }
        }

        // For F6 diagnostics
        public static string GetHookState()
        {
            try
            {
                string p1s = ReferenceEquals(_p1, null) ? "null" : _p1.GetInstanceID().ToString();
                string p2s = ReferenceEquals(_p2, null) ? "null" : _p2.GetInstanceID().ToString();
                return string.Format("hooked={0} p1={1} p2={2}", _hooked, p1s, p2s);
            }
            catch { return "err"; }
        }
    }
}
