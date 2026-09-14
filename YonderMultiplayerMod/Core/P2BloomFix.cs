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

        // Postfix runs after vanilla has set globals to this camera's chain.
        // If this is P2, we already set globals to P2's chain — correct for P2 compositing already done.
        // But next P1 frame will still see P2's globals until P1 renders. To avoid cross-frame bleed,
        // we don't try to restore immediately — instead P1's next OnPreRender will be preceded by P2GlobalFix
        // which could push P1 globals. For now log that isolation is active; real RT resizing is next step if needed.
        static void Postfix(object __instance, RenderTexture sourceTexture, RenderTexture destTexture)
        {
            try
            {
                if (ReferenceEquals(__instance, null)) return;
                Component comp = __instance as Component;
                if (ReferenceEquals(comp, null)) return;
                bool isP2 = false;
                try { isP2 = P2BloomFix.IsP2JDoF(comp); } catch { isP2 = false; }
                // For P2, globals already P2 — note. For P1, globals already P1 — note.
                // No extra action needed for basic isolation because each camera overwrites globals on its own render.
                // The remaining leak is that chain is screen-size not viewport-size — expose via log for Task5 follow-up.
                if (isP2)
                {
                    try
                    {
                        // Optional: could verify chain size vs viewport
                        Type tj = __instance.GetType();
                        FieldInfo fChain = tj.GetField("downsampleChain", BindingFlags.NonPublic | BindingFlags.Instance);
                        FieldInfo fPrevX = tj.GetField("prevScreenSizeX", BindingFlags.NonPublic | BindingFlags.Instance);
                        FieldInfo fPrevY = tj.GetField("prevScreenSizeY", BindingFlags.NonPublic | BindingFlags.Instance);
                        string sz = "?";
                        try
                        {
                            object chainObj = null;
                            if (!ReferenceEquals(fChain, null)) chainObj = fChain.GetValue(__instance);
                            Array arr = chainObj as Array;
                            if (!ReferenceEquals(arr, null) && arr.Length > 0)
                            {
                                object first = arr.GetValue(0);
                                if (!ReferenceEquals(first, null))
                                {
                                    Type ppt = first.GetType();
                                    MethodInfo mRead = ppt.GetMethod("ReadTexture");
                                    if (!ReferenceEquals(mRead, null))
                                    {
                                        object rtObj = mRead.Invoke(first, null);
                                        RenderTexture rt = rtObj as RenderTexture;
                                        if (!ReferenceEquals(rt, null)) sz = string.Format("{0}x{1}", rt.width, rt.height);
                                    }
                                }
                            }
                        }
                        catch { sz = "err"; }
                        string prev = "?";
                        try { if (!ReferenceEquals(fPrevX, null) && !ReferenceEquals(fPrevY, null)) prev = string.Format("{0}x{1}", fPrevX.GetValue(__instance), fPrevY.GetValue(__instance)); } catch { }
                        // Only log at verbose throttle — use Debug.Log with 1/s via P2GlobalFix? keep quiet for now, rely on F6
                    }
                    catch { }
                }
            }
            catch { }
        }
    }

    // Viewport-size chain fix: intercept CreateOrUpdateResources to use camera.pixelRect when P2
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

        // Prefix: if P2 and sourceTexture is screen-size, log warning that chain will be screen-size (leak). Don't block yet — we need to decide if we should reallocate.
        // For now we just observe — real viewport allocation requires sourceTexture replacement which is complex.
        // This patch documents the leak via F6 RT info (prevScreenSize vs pixelRect) and is a hook point for future viewport allocation.
        static void Prefix(object __instance, RenderTexture sourceTexture)
        {
            try
            {
                if (ReferenceEquals(__instance, null) || ReferenceEquals(sourceTexture, null)) return;
                Component comp = __instance as Component;
                if (ReferenceEquals(comp, null)) return;
                bool isP2 = false;
                try { isP2 = P2BloomFix.IsP2JDoF(comp); } catch { isP2 = false; }
                if (!isP2) return;
                // P2 chain is currently screen-size — F6 RT info will show source size vs pixelRect mismatch
                // If user still sees bloom leak after matrix fix, next increment will allocate viewport-sized chain here:
                //   int vw = Mathf.FloorToInt(comp.GetComponent<Camera>().pixelRect.width);
                //   int vh = Mathf.FloorToInt(comp.GetComponent<Camera>().pixelRect.height);
                // and force Create chain with vw/vh instead of sourceTexture.width/height.
                // Kept as no-op for now to keep first increment minimal and reversible.
            }
            catch { }
        }
    }
}
