using System;
using System.Reflection;
using UnityEngine;
using HarmonyLib;

namespace YonderMultiplayerMod.Core
{
    /// <summary>
    /// Bloom / exposure RT isolation per-camera (viewport-sized).
    /// PP_JDoF usa downsampleChain + internalDestination dimensionados da source + globais _Prev* (last-writer-wins P1<->P2).
    /// Com split rect, cada camera ganha chain do tamanho do seu pixelRect + Prev proprio (sem bleed cross-frame).
    /// Flags: CoopConfig.P2FullBloomFog (master kill-switch), P2ViewportBloom (viewport sizing, default true),
    /// P2BloomPrevIsolate (Prev push/save per-camera, default true). Heavy ok, desligar via bools se necessario.
    /// Net35 Unity 5.6 CLR2 — sem ?. , sem interpolacao, sem LINQ.
    /// </summary>
    public static class P2BloomFix
    {
        private static readonly object _prevLock = new object();
        private static Texture _p1PrevPrim;
        private static Texture _p1PrevSub;
        private static Texture _p2PrevPrim;
        private static Texture _p2PrevSub;

        internal static bool IsP2JDoF(Component comp)
        {
            try { return P2PostMirror.IsP2PostComponent(comp); } catch { return false; }
        }

        internal static bool IsFullBloomFog()
        {
            try { return CoopConfig.P2FullBloomFog; } catch { return true; }
        }

        internal static bool IsViewportEnabled()
        {
            try { return CoopConfig.P2ViewportBloom; } catch { return true; }
        }

        internal static bool IsPrevIsolateEnabled()
        {
            try { return CoopConfig.P2BloomPrevIsolate; } catch { return true; }
        }

        internal static bool TryGetViewportSize(Component comp, out int vw, out int vh)
        {
            vw = 0;
            vh = 0;
            try
            {
                if (ReferenceEquals(comp, null)) return false;
                Camera cam = null;
                try { cam = comp.GetComponent<Camera>(); } catch { cam = null; }
                if (ReferenceEquals(cam, null))
                {
                    try
                    {
                        GameObject go = comp.gameObject;
                        if (!ReferenceEquals(go, null)) cam = go.GetComponent<Camera>() as Camera;
                    }
                    catch { cam = null; }
                }
                if (ReferenceEquals(cam, null)) return false;
                Rect pr;
                try { pr = cam.pixelRect; } catch { return false; }
                try
                {
                    vw = Mathf.FloorToInt(pr.width);
                    vh = Mathf.FloorToInt(pr.height);
                }
                catch { return false; }
                if (vw < 8 || vh < 8) return false;
                return true;
            }
            catch { return false; }
        }

        internal static void PushPrevForCamera(bool isP2)
        {
            try
            {
                if (!IsPrevIsolateEnabled()) return;
                if (!IsFullBloomFog()) return;
                Texture prim = null;
                Texture sub = null;
                try
                {
                    lock (_prevLock)
                    {
                        if (isP2) { prim = _p2PrevPrim; sub = _p2PrevSub; }
                        else { prim = _p1PrevPrim; sub = _p1PrevSub; }
                    }
                }
                catch { prim = null; sub = null; }
                try { if (!ReferenceEquals(prim, null)) Shader.SetGlobalTexture("_PrevPrimBlurTexture", prim); } catch { }
                try { if (!ReferenceEquals(sub, null)) Shader.SetGlobalTexture("_PrevSubBlurTexture", sub); } catch { }
            }
            catch { }
        }

        internal static void SavePrevForCamera(bool isP2)
        {
            try
            {
                if (!IsPrevIsolateEnabled()) return;
                if (!IsFullBloomFog()) return;
                Texture curPrim = null;
                Texture curSub = null;
                try { curPrim = Shader.GetGlobalTexture("_PrevPrimBlurTexture"); } catch { curPrim = null; }
                try { curSub = Shader.GetGlobalTexture("_PrevSubBlurTexture"); } catch { curSub = null; }
                try
                {
                    lock (_prevLock)
                    {
                        if (isP2) { _p2PrevPrim = curPrim; _p2PrevSub = curSub; }
                        else { _p1PrevPrim = curPrim; _p1PrevSub = curSub; }
                    }
                }
                catch { }
            }
            catch { }
        }
    }

    // Isolate global Prev* blur textures per-camera: Prefix empurra historico proprio, Postfix salva novo.
    [HarmonyPatch]
    internal static class Patch_PP_JDoF_OnRenderImage_BloomIsolate
    {
        static MethodBase TargetMethod()
        {
            try
            {
                Type t = Type.GetType("PP_JDoF, Assembly-CSharp");
                if (ReferenceEquals(t, null)) t = P2PostMirror.FindType("PP_JDoF");
                if (!ReferenceEquals(t, null)) return t.GetMethod("OnRenderImage", BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Public);
            }
            catch { }
            return null;
        }

        static void Prefix(object __instance)
        {
            try
            {
                if (ReferenceEquals(__instance, null)) return;
                if (!P2BloomFix.IsFullBloomFog()) return;
                if (!P2BloomFix.IsPrevIsolateEnabled()) return;
                Component comp = __instance as Component;
                if (ReferenceEquals(comp, null)) return;
                bool isP2 = false;
                try { isP2 = P2BloomFix.IsP2JDoF(comp); } catch { isP2 = false; }
                // So isola quando split ativo; em single-P1 nao ha outra camera para vazar.
                bool split = false;
                try { split = PlayerRegistry.IsP2Active; } catch { split = isP2; }
                if (!split && !isP2) return;
                try { P2BloomFix.PushPrevForCamera(isP2); } catch { }
            }
            catch { }
        }

        static void Postfix(object __instance, RenderTexture sourceTexture, RenderTexture destTexture)
        {
            try
            {
                if (ReferenceEquals(__instance, null)) return;
                if (!P2BloomFix.IsFullBloomFog()) return;
                if (!P2BloomFix.IsPrevIsolateEnabled()) return;
                Component comp = __instance as Component;
                if (ReferenceEquals(comp, null)) return;
                bool isP2 = false;
                try { isP2 = P2BloomFix.IsP2JDoF(comp); } catch { isP2 = false; }
                bool split = false;
                try { split = PlayerRegistry.IsP2Active; } catch { split = isP2; }
                if (!split && !isP2) return;
                try { P2BloomFix.SavePrevForCamera(isP2); } catch { }
            }
            catch { }
        }
    }

    // Viewport-size chain fix: aloca downsampleChain/internalDestination pelo pixelRect quando split ativo.
    [HarmonyPatch]
    internal static class Patch_PP_JDoF_CreateOrUpdateResources_ViewportSize
    {
        static MethodBase TargetMethod()
        {
            try
            {
                Type t = Type.GetType("PP_JDoF, Assembly-CSharp");
                if (ReferenceEquals(t, null)) t = P2PostMirror.FindType("PP_JDoF");
                if (!ReferenceEquals(t, null)) return t.GetMethod("CreateOrUpdateResources", BindingFlags.NonPublic | BindingFlags.Instance);
            }
            catch { }
            return null;
        }

        // true = roda vanilla; false = pulamos vanilla (ja alocamos por viewport).
        static bool Prefix(object __instance, RenderTexture sourceTexture)
        {
            try
            {
                if (ReferenceEquals(__instance, null) || ReferenceEquals(sourceTexture, null)) return true;
                if (!P2BloomFix.IsFullBloomFog()) return true;
                if (!P2BloomFix.IsViewportEnabled()) return true;
                Component comp = __instance as Component;
                if (ReferenceEquals(comp, null)) return true;
                bool split = false;
                try { split = PlayerRegistry.IsP2Active; } catch { split = false; }
                if (!split) return true;
                int vw = 0;
                int vh = 0;
                try
                {
                    if (!P2BloomFix.TryGetViewportSize(comp, out vw, out vh)) return true;
                }
                catch { return true; }
                // Se viewport == source, vanilla ja esta certo — deixa rodar.
                try
                {
                    if (vw == sourceTexture.width && vh == sourceTexture.height) return true;
                }
                catch { return true; }
                try
                {
                    if (AllocateViewportChain(__instance, vw, vh)) return false;
                }
                catch { return true; }
                return true;
            }
            catch { return true; }
        }

        private static bool AllocateViewportChain(object inst, int vw, int vh)
        {
            try
            {
                if (ReferenceEquals(inst, null)) return false;
                if (vw < 8 || vh < 8) return false;
                Type t = inst.GetType();
                FieldInfo fPrevX = t.GetField("prevScreenSizeX", BindingFlags.NonPublic | BindingFlags.Instance);
                FieldInfo fPrevY = t.GetField("prevScreenSizeY", BindingFlags.NonPublic | BindingFlags.Instance);
                FieldInfo fChain = t.GetField("downsampleChain", BindingFlags.NonPublic | BindingFlags.Instance);
                FieldInfo fActive = t.GetField("activeBloomChainNum", BindingFlags.NonPublic | BindingFlags.Instance);
                FieldInfo fMax = t.GetField("maxBloomChainNum", BindingFlags.NonPublic | BindingFlags.Instance);
                FieldInfo fInternal = t.GetField("internalDestination", BindingFlags.NonPublic | BindingFlags.Instance);
                FieldInfo fExposure = t.GetField("exposurePPRT", BindingFlags.NonPublic | BindingFlags.Instance);
                if (ReferenceEquals(fPrevX, null) || ReferenceEquals(fPrevY, null)) return false;
                if (ReferenceEquals(fChain, null) || ReferenceEquals(fActive, null)) return false;
                if (ReferenceEquals(fMax, null) || ReferenceEquals(fInternal, null) || ReferenceEquals(fExposure, null)) return false;

                int prevX = 0;
                int prevY = 0;
                try { prevX = (int)fPrevX.GetValue(inst); } catch { prevX = -1; }
                try { prevY = (int)fPrevY.GetValue(inst); } catch { prevY = -1; }
                if (prevX != vw || prevY != vh)
                {
                    try { fPrevX.SetValue(inst, vw); } catch { }
                    try { fPrevY.SetValue(inst, vh); } catch { }
                    try
                    {
                        object chainObj = fChain.GetValue(inst);
                        Array arr = chainObj as Array;
                        if (!ReferenceEquals(arr, null))
                        {
                            for (int i = 0; i < arr.Length; i++)
                            {
                                try
                                {
                                    object el = arr.GetValue(i);
                                    if (!ReferenceEquals(el, null))
                                    {
                                        MethodInfo mRel = el.GetType().GetMethod("Release", BindingFlags.Public | BindingFlags.Instance);
                                        if (!ReferenceEquals(mRel, null)) mRel.Invoke(el, null);
                                    }
                                }
                                catch { }
                            }
                        }
                    }
                    catch { }
                    try { fChain.SetValue(inst, null); } catch { }
                    try { fActive.SetValue(inst, 0); } catch { }
                    try
                    {
                        object internalObj = fInternal.GetValue(inst);
                        RenderTexture rt = internalObj as RenderTexture;
                        if (!ReferenceEquals(rt, null))
                        {
                            try { rt.Release(); } catch { }
                        }
                    }
                    catch { }
                    try { fInternal.SetValue(inst, null); } catch { }
                }

                object curChain = null;
                try { curChain = fChain.GetValue(inst); } catch { curChain = null; }
                if (ReferenceEquals(curChain, null))
                {
                    int maxNum = 0;
                    try { maxNum = (int)fMax.GetValue(inst); } catch { maxNum = 0; }
                    if (maxNum <= 0 || maxNum > 16) return false;
                    Type pptType = P2PostMirror.FindType("PingPongRenderTexture");
                    if (ReferenceEquals(pptType, null)) return false;
                    ConstructorInfo ctor = pptType.GetConstructor(new Type[] { typeof(int), typeof(int), typeof(RenderTextureFormat), typeof(bool), typeof(RenderTextureReadWrite) });
                    if (ReferenceEquals(ctor, null)) return false;
                    Array arr = null;
                    try { arr = Array.CreateInstance(pptType, maxNum); } catch { return false; }
                    int num = 0;
                    for (int j = 0; j < maxNum; j++)
                    {
                        int num2 = vw >> (j + 1);
                        int num3 = vh >> (j + 1);
                        if (num2 > 1 && num3 > 1)
                        {
                            num = j;
                            try
                            {
                                object pp = ctor.Invoke(new object[] { num2, num3, RenderTextureFormat.RGB111110Float, false, RenderTextureReadWrite.Linear });
                                try { arr.SetValue(pp, j); } catch { }
                            }
                            catch { }
                        }
                    }
                    try { fChain.SetValue(inst, arr); } catch { return false; }
                    try { fActive.SetValue(inst, num); } catch { }
                }

                object curExp = null;
                try { curExp = fExposure.GetValue(inst); } catch { curExp = null; }
                if (ReferenceEquals(curExp, null))
                {
                    try
                    {
                        Type pptType2 = P2PostMirror.FindType("PingPongRenderTexture");
                        if (ReferenceEquals(pptType2, null)) return false;
                        ConstructorInfo ctor2 = pptType2.GetConstructor(new Type[] { typeof(int), typeof(int), typeof(RenderTextureFormat), typeof(bool), typeof(RenderTextureReadWrite) });
                        if (ReferenceEquals(ctor2, null)) return false;
                        object pp2 = ctor2.Invoke(new object[] { 2, 2, RenderTextureFormat.ARGBHalf, false, RenderTextureReadWrite.Linear });
                        try { fExposure.SetValue(inst, pp2); } catch { return false; }
                    }
                    catch { return false; }
                }

                object curInternal = null;
                try { curInternal = fInternal.GetValue(inst); } catch { curInternal = null; }
                if (ReferenceEquals(curInternal, null))
                {
                    try
                    {
                        RenderTexture rtNew = new RenderTexture(vw, vh, 0, RenderTextureFormat.RGB111110Float);
                        try { fInternal.SetValue(inst, rtNew); } catch { return false; }
                    }
                    catch { return false; }
                }
                return true;
            }
            catch { return false; }
        }
    }

    // GI temporal avanca 2x/frame com 2x PP_PostLighting (P1+P2 chamam ManualUpdate). Trava 1x/frame (P1 vence, P2 pula).
    [HarmonyPatch]
    internal static class Patch_GIProxy_ManualUpdate_OncePerFrame
    {
        private static int _lastFrame = -1;

        static MethodBase TargetMethod()
        {
            try
            {
                Type t = Type.GetType("GIProxy, Assembly-CSharp");
                if (ReferenceEquals(t, null)) t = P2PostMirror.FindType("GIProxy");
                if (!ReferenceEquals(t, null)) return t.GetMethod("ManualUpdate", BindingFlags.Public | BindingFlags.Instance);
            }
            catch { }
            return null;
        }

        static bool Prefix()
        {
            try
            {
                bool split = false;
                try { split = PlayerRegistry.IsP2Active; } catch { split = false; }
                if (!split) return true;
                bool full = true;
                try { full = CoopConfig.P2FullBloomFog; } catch { full = true; }
                if (!full) return true;
                int f = 0;
                try { f = Time.frameCount; } catch { return true; }
                if (f == _lastFrame) return false;
                _lastFrame = f;
                return true;
            }
            catch { return true; }
        }
    }

    // HBAO ProjInfo usa Screen-size; no split corrige para pixelRect do P2 (melhor visual, sem leak de raio).
    [HarmonyPatch]
    internal static class Patch_HBAO_SetupRender_Viewport
    {
        static MethodBase TargetMethod()
        {
            try
            {
                Type t = Type.GetType("HBAO, Assembly-CSharp");
                if (ReferenceEquals(t, null)) t = P2PostMirror.FindType("HBAO");
                if (!ReferenceEquals(t, null)) return t.GetMethod("SetupRender", BindingFlags.Public | BindingFlags.Instance);
            }
            catch { }
            return null;
        }

        static void Postfix(object __instance)
        {
            try
            {
                if (ReferenceEquals(__instance, null)) return;
                if (!P2BloomFix.IsFullBloomFog()) return;
                if (!P2BloomFix.IsViewportEnabled()) return;
                bool allowHBAO = false;
                try { allowHBAO = CoopConfig.P2PostMirrorHBAO; } catch { allowHBAO = true; }
                if (!allowHBAO) return;
                Component comp = __instance as Component;
                if (ReferenceEquals(comp, null)) return;
                bool isP2 = false;
                try { isP2 = P2PostMirror.IsP2PostComponent(comp); } catch { isP2 = false; }
                if (!isP2) return;
                int vw = 0;
                int vh = 0;
                try
                {
                    if (!P2BloomFix.TryGetViewportSize(comp, out vw, out vh)) return;
                }
                catch { return; }
                if (vw == Screen.width && vh == Screen.height) return;
                try
                {
                    Type t = __instance.GetType();
                    FieldInfo fMat = t.GetField("_hbaoMaterial", BindingFlags.NonPublic | BindingFlags.Instance);
                    FieldInfo fCam = t.GetField("_hbaoCamera", BindingFlags.NonPublic | BindingFlags.Instance);
                    FieldInfo fProj = t.GetField("_projMatrix", BindingFlags.NonPublic | BindingFlags.Instance);
                    if (ReferenceEquals(fMat, null) || ReferenceEquals(fCam, null)) return;
                    object matObj = null;
                    object camObj = null;
                    try { matObj = fMat.GetValue(__instance); } catch { matObj = null; }
                    try { camObj = fCam.GetValue(__instance); } catch { camObj = null; }
                    Material m = matObj as Material;
                    Camera cam = camObj as Camera;
                    if (ReferenceEquals(m, null) || ReferenceEquals(cam, null)) return;
                    Matrix4x4 proj;
                    try { proj = cam.projectionMatrix; } catch { return; }
                    try
                    {
                        if (!ReferenceEquals(fProj, null))
                        {
                            try
                            {
                                Matrix4x4 cached = (Matrix4x4)fProj.GetValue(__instance);
                                if (cached.m00 != 0f) proj = cached;
                            }
                            catch { }
                        }
                    }
                    catch { }
                    if (proj.m00 == 0f || proj.m11 == 0f) return;
                    Vector4 v = new Vector4(-2f / ((float)vw * proj.m00), -2f / ((float)vh * proj.m11), (1f - proj.m02) / proj.m00, (1f + proj.m12) / proj.m11);
                    try { m.SetVector("_ProjInfo", v); } catch { }
                }
                catch { }
            }
            catch { }
        }
    }
}
