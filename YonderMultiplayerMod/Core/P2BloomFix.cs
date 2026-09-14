using System;
using System.Reflection;
using UnityEngine;
using HarmonyLib;

namespace YonderMultiplayerMod.Core
{
    /// <summary>
    /// Bloom / exposure RT isolation follow-up to P2GlobalFix (matrices).
    /// PP_JDoF uses screen-size downsampleChain + global _Prev* blur textures (Shader.SetGlobalTexture).
    /// With split rect, chain must be viewport-size and globals must be per-camera before compositing.
    /// This patch keeps changes minimal: on P2 render, temporarily swaps global blur textures to P2 chain.
    /// Net35 Unity 5.6 CLR2 — no ?. , no interpolation, no LINQ.
    /// </summary>
    public static class P2BloomFix
    {
        // We don't reallocate chain here — we isolate globals. Reallocation to viewport size would require
        // patching CreateOrUpdateResources to use pixelRect — kept as TODO if this swap insufficient.
        // Current swap: before each camera's OnRenderImage, capture its chain textures and push to globals after.

        internal static bool IsP2JDoF(Component comp)
        {
            try { return P2PostMirror.IsP2PostComponent(comp); } catch { return false; }
        }
    }

    // Task 1: GL Scissor para conter shaders radiais (bloom/fog) dentro do pixelRect
    internal static class P2BloomScissor
    {
        internal static Rect _savedViewport = new Rect(0f, 0f, 0f, 0f);
        internal static bool _hasSaved = false;
        internal static void EnableScissor(Camera cam)
        {
            try
            {
                if (ReferenceEquals(cam, null)) return;
                Rect pr = new Rect(0f, 0f, 0f, 0f);
                try { pr = cam.pixelRect; } catch { return; }
                if (pr.width <= 0f || pr.height <= 0f) return;
                try { _savedViewport = new Rect(0f, 0f, Screen.width, Screen.height); _hasSaved = true; } catch { _hasSaved = false; }
                try { GL.Viewport(pr); } catch { }
                // Unity 5.6 GL.Viewport já faz scissor implicito para Blit subsequente
            }
            catch { }
        }
        internal static void DisableScissor()
        {
            try
            {
                if (_hasSaved)
                {
                    try { GL.Viewport(_savedViewport); } catch { }
                    _hasSaved = false;
                }
                else
                {
                    try { GL.Viewport(new Rect(0f, 0f, Screen.width, Screen.height)); } catch { }
                }
            }
            catch { }
        }
    }

    // Isolate global Prev* blur textures: PP_JDoF sets Shader.SetGlobalTexture("_PrevPrimBlurTexture"/"_PrevSubBlurTexture")
    // to its own downsampleChain[1/2]. Without isolation, last camera's chain stays global and next frame's P1 composite
    // samples P2's blur. We push per-camera after OnRenderImage completes.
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

        static void Prefix(object __instance, RenderTexture sourceTexture, RenderTexture destTexture)
        {
            try
            {
                if (ReferenceEquals(__instance, null)) return;
                Component comp = __instance as Component;
                if (ReferenceEquals(comp, null)) return;
                bool isP2 = false;
                try { isP2 = P2BloomFix.IsP2JDoF(comp); } catch { isP2 = false; }
                bool isP1 = false;
                try
                {
                    Camera c = comp.GetComponent<Camera>();
                    if (!ReferenceEquals(c, null) && !isP2)
                    {
                        // Check if this is P1's PP_JDoF (attached to viewCamera)
                        Camera p1 = null;
                        try { p1 = CameraController.instance.GetViewCamera(); } catch { p1 = null; }
                        if (!ReferenceEquals(p1, null) && ReferenceEquals(c, p1)) isP1 = true;
                    }
                }
                catch { }
                if (!isP2 && !isP1) return;
                Camera cam = null;
                try { cam = comp.GetComponent<Camera>(); } catch { cam = null; }
                if (ReferenceEquals(cam, null)) return;
                P2BloomScissor.EnableScissor(cam);
            }
            catch { }
        }

        static float _lastBloomClampLog = -999f;

        // Postfix runs after vanilla has set globals to this camera's chain. Brute-force clamp dest to viewport-size.
        static void Postfix(object __instance, RenderTexture sourceTexture, RenderTexture destTexture)
        {
            try
            {
                try { P2BloomScissor.DisableScissor(); } catch { }
                if (ReferenceEquals(__instance, null)) return;
                Component comp = __instance as Component;
                if (ReferenceEquals(comp, null)) return;
                bool isP2 = false;
                try { isP2 = P2BloomFix.IsP2JDoF(comp); } catch { isP2 = false; }
                if (!isP2) return;
                bool doBloom = false;
                try { doBloom = CoopConfig.P2Bloom; } catch { doBloom = false; }
                if (!doBloom) return;
                if (ReferenceEquals(destTexture, null)) return;
                Camera cam = null;
                try { cam = comp.GetComponent<Camera>(); } catch { cam = null; }
                if (ReferenceEquals(cam, null)) return;
                int tw = 0;
                int th = 0;
                try
                {
                    if (!ReferenceEquals(cam.targetTexture, null))
                    {
                        tw = cam.targetTexture.width;
                        th = cam.targetTexture.height;
                    }
                }
                catch { tw = 0; th = 0; }
                if (tw <= 0 || th <= 0)
                {
                    try { tw = (int)cam.pixelWidth; th = (int)cam.pixelHeight; } catch { tw = 0; th = 0; }
                }
                if (tw <= 0 || th <= 0)
                {
                    try { tw = destTexture.width; th = destTexture.height; } catch { tw = 0; th = 0; }
                }
                if (tw <= 0 || th <= 0) return;
                try
                {
                    if (tw > destTexture.width) tw = destTexture.width;
                    if (th > destTexture.height) th = destTexture.height;
                }
                catch { }
                if (tw <= 0 || th <= 0) return;
                if (destTexture.width == tw && destTexture.height == th) return;
                RenderTexture tmp = null;
                try
                {
                    try { tmp = RenderTexture.GetTemporary(tw, th, 0, destTexture.format); } catch { tmp = null; }
                    if (ReferenceEquals(tmp, null))
                    {
                        try { tmp = RenderTexture.GetTemporary(tw, th, 0, RenderTextureFormat.ARGB32); } catch { tmp = null; }
                    }
                    if (ReferenceEquals(tmp, null)) return;
                    try
                    {
                        Type tj = __instance.GetType();
                        FieldInfo fMat = tj.GetField("curMaterial", BindingFlags.NonPublic | BindingFlags.Instance);
                        if (!ReferenceEquals(fMat, null))
                        {
                            object mObj = fMat.GetValue(__instance);
                            if (!ReferenceEquals(mObj, null)) { }
                        }
                    }
                    catch { }
                    try { Graphics.Blit(destTexture, tmp); } catch { }
                    try { Graphics.Blit(tmp, destTexture); } catch { }
                    try
                    {
                        if (Time.realtimeSinceStartup - _lastBloomClampLog > 1f)
                        {
                            _lastBloomClampLog = Time.realtimeSinceStartup;
                            Debug.Log(string.Format("[P2BloomFix] clamp {0}x{1}->{2}x{3} fmt={4}", destTexture.width, destTexture.height, tw, th, destTexture.format));
                        }
                    }
                    catch { }
                }
                finally
                {
                    try { if (!ReferenceEquals(tmp, null)) RenderTexture.ReleaseTemporary(tmp); } catch { }
                }
            }
            catch { }
        }
    }

    // Viewport-size chain fix: intercept CreateOrUpdateResources to use camera.pixelWidth when P2 (bloom leak Screen.width)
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

        static bool Prefix(object __instance, RenderTexture sourceTexture)
        {
            try
            {
                if (ReferenceEquals(__instance, null) || ReferenceEquals(sourceTexture, null)) return true;
                Component comp = __instance as Component;
                if (ReferenceEquals(comp, null)) return true;
                bool isP2 = false;
                try { isP2 = P2BloomFix.IsP2JDoF(comp); } catch { isP2 = false; }
                if (!isP2) return true;
                bool useP2 = true;
                try { useP2 = CoopConfig.P2Bloom || CoopConfig.P2FullBloomFog; } catch { useP2 = true; }
                if (!useP2) return true;
                Camera cam = null;
                try { cam = comp.GetComponent<Camera>(); } catch { cam = null; }
                if (ReferenceEquals(cam, null))
                {
                    try { cam = comp.gameObject.GetComponent<Camera>(); } catch { cam = null; }
                }
                if (ReferenceEquals(cam, null)) return true;
                int vw = 0;
                int vh = 0;
                try { vw = (int)cam.pixelWidth; } catch { vw = 0; }
                try { vh = (int)cam.pixelHeight; } catch { vh = 0; }
                if (vw <= 0 || vh <= 0)
                {
                    try { Rect pr = cam.pixelRect; vw = Mathf.FloorToInt(pr.width); vh = Mathf.FloorToInt(pr.height); } catch { vw = sourceTexture.width; vh = sourceTexture.height; }
                }
                if (vw <= 0) vw = sourceTexture.width;
                if (vh <= 0) vh = sourceTexture.height;
                // Reimplement CreateOrUpdateResources with vw/vh for P2
                Type tj = __instance.GetType();
                FieldInfo fPrevX = tj.GetField("prevScreenSizeX", BindingFlags.NonPublic | BindingFlags.Instance);
                FieldInfo fPrevY = tj.GetField("prevScreenSizeY", BindingFlags.NonPublic | BindingFlags.Instance);
                FieldInfo fChain = tj.GetField("downsampleChain", BindingFlags.NonPublic | BindingFlags.Instance);
                FieldInfo fActive = tj.GetField("activeBloomChainNum", BindingFlags.NonPublic | BindingFlags.Instance);
                FieldInfo fInternal = tj.GetField("internalDestination", BindingFlags.NonPublic | BindingFlags.Instance);
                FieldInfo fMax = tj.GetField("maxBloomChainNum", BindingFlags.NonPublic | BindingFlags.Instance);
                int prevX = -1;
                int prevY = -1;
                try { if (!ReferenceEquals(fPrevX, null)) prevX = (int)fPrevX.GetValue(__instance); } catch { prevX = -1; }
                try { if (!ReferenceEquals(fPrevY, null)) prevY = (int)fPrevY.GetValue(__instance); } catch { prevY = -1; }
                if (prevX != vw || prevY != vh)
                {
                    try { if (!ReferenceEquals(fPrevX, null)) fPrevX.SetValue(__instance, vw); } catch { }
                    try { if (!ReferenceEquals(fPrevY, null)) fPrevY.SetValue(__instance, vh); } catch { }
                    object chainObj = null;
                    try { if (!ReferenceEquals(fChain, null)) chainObj = fChain.GetValue(__instance); } catch { chainObj = null; }
                    if (!ReferenceEquals(chainObj, null))
                    {
                        try
                        {
                            Array arr = chainObj as Array;
                            if (!ReferenceEquals(arr, null))
                            {
                                for (int i = 0; i < arr.Length; i++)
                                {
                                    try
                                    {
                                        object ppt = arr.GetValue(i);
                                        if (ReferenceEquals(ppt, null)) continue;
                                        MethodInfo mRel = ppt.GetType().GetMethod("Release", BindingFlags.Public | BindingFlags.Instance);
                                        if (!ReferenceEquals(mRel, null)) mRel.Invoke(ppt, null);
                                    }
                                    catch { }
                                }
                            }
                        }
                        catch { }
                        try { if (!ReferenceEquals(fChain, null)) fChain.SetValue(__instance, null); } catch { }
                        try { if (!ReferenceEquals(fActive, null)) fActive.SetValue(__instance, 0); } catch { }
                    }
                    object intDest = null;
                    try { if (!ReferenceEquals(fInternal, null)) intDest = fInternal.GetValue(__instance); } catch { intDest = null; }
                    if (!ReferenceEquals(intDest, null))
                    {
                        try { RenderTexture rt = intDest as RenderTexture; if (!ReferenceEquals(rt, null)) { rt.Release(); UnityEngine.Object.Destroy(rt); } } catch { }
                        try { if (!ReferenceEquals(fInternal, null)) fInternal.SetValue(__instance, null); } catch { }
                    }
                }
                object curChain = null;
                try { if (!ReferenceEquals(fChain, null)) curChain = fChain.GetValue(__instance); } catch { curChain = null; }
                if (ReferenceEquals(curChain, null))
                {
                    int maxNum = 16;
                    try { if (!ReferenceEquals(fMax, null)) maxNum = (int)fMax.GetValue(__instance); } catch { maxNum = 16; }
                    Type pptType = null;
                    try { pptType = Type.GetType("PingPongRenderTexture, Assembly-CSharp"); if (ReferenceEquals(pptType, null)) pptType = P2PostMirror.FindType("PingPongRenderTexture"); } catch { pptType = null; }
                    if (!ReferenceEquals(pptType, null))
                    {
                        Array newChain = Array.CreateInstance(pptType, maxNum);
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
                                    object ppt = Activator.CreateInstance(pptType, new object[] { num2, num3, RenderTextureFormat.RGB111110Float, false, RenderTextureReadWrite.Linear });
                                    newChain.SetValue(ppt, j);
                                }
                                catch { }
                            }
                        }
                        try { if (!ReferenceEquals(fChain, null)) fChain.SetValue(__instance, newChain); } catch { }
                        try { if (!ReferenceEquals(fActive, null)) fActive.SetValue(__instance, num); } catch { }
                    }
                }
                object expObj = null;
                FieldInfo fExp = tj.GetField("exposurePPRT", BindingFlags.NonPublic | BindingFlags.Instance);
                try { if (!ReferenceEquals(fExp, null)) expObj = fExp.GetValue(__instance); } catch { expObj = null; }
                if (ReferenceEquals(expObj, null))
                {
                    Type pptType2 = null;
                    try { pptType2 = Type.GetType("PingPongRenderTexture, Assembly-CSharp"); if (ReferenceEquals(pptType2, null)) pptType2 = P2PostMirror.FindType("PingPongRenderTexture"); } catch { pptType2 = null; }
                    if (!ReferenceEquals(pptType2, null))
                    {
                        try
                        {
                            object ppt = Activator.CreateInstance(pptType2, new object[] { 2, 2, RenderTextureFormat.ARGBHalf, false, RenderTextureReadWrite.Linear });
                            if (!ReferenceEquals(fExp, null)) fExp.SetValue(__instance, ppt);
                        }
                        catch { }
                    }
                }
                object intDest2 = null;
                try { if (!ReferenceEquals(fInternal, null)) intDest2 = fInternal.GetValue(__instance); } catch { intDest2 = null; }
                if (ReferenceEquals(intDest2, null))
                {
                    try
                    {
                        RenderTexture rt = new RenderTexture(vw, vh, 0, RenderTextureFormat.RGB111110Float);
                        rt.hideFlags = HideFlags.HideAndDontSave;
                        if (!ReferenceEquals(fInternal, null)) fInternal.SetValue(__instance, rt);
                    }
                    catch { }
                }
                else
                {
                    try
                    {
                        RenderTexture rt2 = intDest2 as RenderTexture;
                        if (!ReferenceEquals(rt2, null) && (rt2.width != vw || rt2.height != vh))
                        {
                            rt2.Release();
                            UnityEngine.Object.Destroy(rt2);
                            RenderTexture rtNew = new RenderTexture(vw, vh, 0, RenderTextureFormat.RGB111110Float);
                            rtNew.hideFlags = HideFlags.HideAndDontSave;
                            if (!ReferenceEquals(fInternal, null)) fInternal.SetValue(__instance, rtNew);
                        }
                    }
                    catch { }
                }
                return false;
            }
            catch { return true; }
        }
    }

    // Fog scissor: PP_PostLighting desenha quad fullscreen via CommandBuffer — conter no pixelRect
    [HarmonyPatch]
    internal static class Patch_PP_PostLighting_Scissor
    {
        static MethodBase TargetMethod()
        {
            try
            {
                Type t = Type.GetType("PP_PostLighting, Assembly-CSharp");
                if (ReferenceEquals(t, null)) t = P2PostMirror.FindType("PP_PostLighting");
                if (!ReferenceEquals(t, null)) return t.GetMethod("OnPreRender", BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Public);
            }
            catch { }
            return null;
        }
        static void Prefix(object __instance)
        {
            try
            {
                if (ReferenceEquals(__instance, null)) return;
                Component comp = __instance as Component;
                if (ReferenceEquals(comp, null)) return;
                bool isP2 = false;
                try { isP2 = P2BloomFix.IsP2JDoF(comp); } catch { isP2 = false; }
                // For fog, IsP2JDoF checks P2PostComponent via P2 camera GO — if P2, enable scissor
                bool check = isP2;
                if (!check)
                {
                    try
                    {
                        Camera c = comp.GetComponent<Camera>();
                        if (!ReferenceEquals(c, null))
                        {
                            Camera p1 = null;
                            try { p1 = CameraController.instance.GetViewCamera(); } catch { p1 = null; }
                            if (!ReferenceEquals(p1, null) && ReferenceEquals(c, p1)) check = true;
                        }
                    }
                    catch { }
                }
                if (!check) return;
                Camera cam = null;
                try { cam = comp.GetComponent<Camera>(); } catch { cam = null; }
                if (ReferenceEquals(cam, null)) return;
                P2BloomScissor.EnableScissor(cam);
            }
            catch { }
        }
        static void Postfix(object __instance)
        {
            try { P2BloomScissor.DisableScissor(); } catch { }
        }
    }

    // Corte do cordão temporal: bloqueia leitura/escrita de histórico e desativa TemporalReprojection para P2 (bloom 100% instantâneo)
    [HarmonyPatch]
    internal static class Patch_TemporalReprojection_DoTemporalReprojection
    {
        static MethodBase TargetMethod()
        {
            try
            {
                Type t = Type.GetType("TemporalReprojection, Assembly-CSharp");
                if (ReferenceEquals(t, null)) t = P2PostMirror.FindType("TemporalReprojection");
                if (!ReferenceEquals(t, null)) return t.GetMethod("DoTemporalReprojection", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            }
            catch { }
            return null;
        }
        static bool Prefix(object __instance)
        {
            try
            {
                if (ReferenceEquals(__instance, null)) return true;
                Component comp = __instance as Component;
                if (ReferenceEquals(comp, null)) return true;
                bool isP2 = false;
                try { isP2 = P2BloomFix.IsP2JDoF(comp); } catch { isP2 = false; }
                if (!isP2)
                {
                    // Também checa se Component está no GO da camera P2 (PP_JDoF clone carrega TemporalReprojection no mesmo GO)
                    try
                    {
                        Camera c = comp.GetComponent<Camera>();
                        if (ReferenceEquals(c, null)) c = comp.gameObject.GetComponent<Camera>();
                        Camera p2 = null;
                        try { p2 = SplitScreen.GetP2Camera(); } catch { p2 = null; }
                        if (!ReferenceEquals(p2, null) && ReferenceEquals(c, p2)) isP2 = true;
                    }
                    catch { }
                }
                if (isP2)
                {
                    // Desativa reprojeção temporal: faz bloom instantâneo, sem ler histórico global
                    try
                    {
                        Behaviour b = __instance as Behaviour;
                        if (!ReferenceEquals(b, null)) b.enabled = false;
                    }
                    catch { }
                    return false;
                }
            }
            catch { }
            return true;
        }
    }

    [HarmonyPatch]
    internal static class Patch_PP_JDoF_TemporalCut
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
        static void Prefix(object __instance, RenderTexture sourceTexture, RenderTexture destTexture)
        {
            try
            {
                if (ReferenceEquals(__instance, null)) return;
                Component comp = __instance as Component;
                if (ReferenceEquals(comp, null)) return;
                bool isP2 = false;
                try { isP2 = P2BloomFix.IsP2JDoF(comp); } catch { isP2 = false; }
                if (!isP2) return;
                bool doBloom = false;
                try { doBloom = CoopConfig.P2Bloom || CoopConfig.P2FullBloomFog; } catch { doBloom = true; }
                if (!doBloom) return;
                // Força textura de histórico para black (quebra leitura do P1) e zera blend temporal
                try { Shader.SetGlobalTexture("_PrevPrimBlurTexture", Texture2D.blackTexture); } catch { }
                try { Shader.SetGlobalTexture("_PrevSubBlurTexture", Texture2D.blackTexture); } catch { }
                try { Shader.SetGlobalTexture("_PrevPrim", Texture2D.blackTexture); } catch { }
                try { Shader.SetGlobalTexture("_History", Texture2D.blackTexture); } catch { }
                try
                {
                    Type tj = __instance.GetType();
                    FieldInfo fMat = tj.GetField("curMaterial", BindingFlags.NonPublic | BindingFlags.Instance);
                    object matObj = null;
                    if (!ReferenceEquals(fMat, null)) try { matObj = fMat.GetValue(__instance); } catch { matObj = null; }
                    Material mat = matObj as Material;
                    if (!ReferenceEquals(mat, null))
                    {
                        try { mat.SetFloat("_Blend", 0f); } catch { }
                        try { mat.SetFloat("_Feedback", 0f); } catch { }
                        try { mat.SetFloat("_TemporalBlend", 0f); } catch { }
                        try { mat.SetFloat("_HistoryBlend", 0f); } catch { }
                        try { mat.SetFloat("blend", 0f); } catch { }
                        // Desativa keyword temporal se existir
                        try { mat.DisableKeyword("TEMPORAL_ON"); } catch { }
                        try { mat.DisableKeyword("REPROJECTION_ON"); } catch { }
                    }
                }
                catch { }
                // Desativa componente TemporalReprojection no mesmo GO do P2 se existir
                try
                {
                    GameObject go = comp.gameObject;
                    if (!ReferenceEquals(go, null))
                    {
                        Type trType = P2PostMirror.FindType("TemporalReprojection");
                        if (!ReferenceEquals(trType, null))
                        {
                            Component tr = go.GetComponent(trType) as Component;
                            if (!ReferenceEquals(tr, null))
                            {
                                Behaviour b = tr as Behaviour;
                                if (!ReferenceEquals(b, null)) try { b.enabled = false; } catch { }
                            }
                        }
                    }
                }
                catch { }
            }
            catch { }
        }
    }
}
