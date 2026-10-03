using System;
using System.Reflection;
using UnityEngine;
using HarmonyLib;

namespace YonderMultiplayerMod.Core
{
    /// <summary>
    /// INC1 — exposicao independente por viewport (Unity 5.6.5p1).
    /// PP_JDoF usa downsampleChain + exposurePPRT 2x2 por instancia (ja clonado no P2 via P2PostMirror),
    /// mas compartilha globals _PrevPrim/_PrevSubBlurTexture via Shader.SetGlobalTexture + singleton PP_JDoF.instance.
    /// Isolamento total exige as DUAS direcoes (as cameras tem depth igual => ordem P1/P2 indefinida):
    /// escrita (P2 nao suja o estado do P1) E leitura (P2 nao amostra o blur do P1).
    /// Sem o lado leitura, o P2 mistura o blur do P1 todo frame: fantasma aditivo nas mesmas UVs
    /// (visivel com mesma rotacao, some quando o P1 desvia, mais visivel no escuro/oceano).
    /// O bracketing e POR CAMERA (P2GlobalFix OnPreCull/OnPostRender), nao por OnRenderImage:
    /// o scene-pass do P2 (oceano) amostra os globals DURANTE o render, e o hook de post chegava tarde.
    /// Double-buffering: salva P1, vincula historico do P2, captura o que o P2 escreveu, restaura P1;
    /// idem para o singleton PP_JDoF.instance. Os hooks de OnRenderImage mantem so ancoragem,
    /// flag do TAA e log.
    /// E forca o P2 a pular o path TAA (blit direto) para nao contaminar os
    /// reprojectionBuffers screen-size do singleton TemporalReprojection.
    /// Nao toca no sourceTexture nesta etapa (sem blackout/crop) — risco minimo a imagem.
    /// Flag: CoopConfig.P2ExposureIndependent (default true). net35 Unity 5.6 CLR2 — sem ?. , sem interpolacao, sem LINQ.
    /// </summary>
    public static class P2BloomFix
    {
        internal static bool s_inP2JDoF = false;

        private static object s_p1JDoF = null;
        private static Texture s_savedPrim = null;
        private static Texture s_savedSub = null;
        private static bool s_hasSaved = false;
        // Slots proprios do P2 (leitura isolada): blur escrito pelo ultimo render do P2.
        private static object s_p2JDoF = null;
        private static Texture s_p2Prim = null;
        private static Texture s_p2Sub = null;
        private static bool s_hasP2 = false;
        private static Type s_jdofType = null;
        private static float s_nextLogP1 = 0f;
        private static float s_nextLogP2 = 0f;

        internal static bool IsEnabled()
        {
            try { return CoopConfig.P2ExposureIndependent; } catch { return false; }
        }

        internal static bool IsP2JDoF(Component comp)
        {
            try { return P2PostMirror.IsP2PostComponent(comp); } catch { return false; }
        }

        internal static void NoteP1Instance(object instance)
        {
            try
            {
                if (ReferenceEquals(instance, null)) return;
                Component comp = instance as Component;
                if (ReferenceEquals(comp, null)) return;
                bool isP2 = false;
                try { isP2 = IsP2JDoF(comp); } catch { isP2 = false; }
                if (!isP2) s_p1JDoF = instance;
            }
            catch { }
        }

        internal static void SaveP1Globals()
        {
            try
            {
                s_hasSaved = false;
                s_savedPrim = null;
                s_savedSub = null;
                try { s_savedPrim = Shader.GetGlobalTexture("_PrevPrimBlurTexture"); } catch { s_savedPrim = null; }
                try { s_savedSub = Shader.GetGlobalTexture("_PrevSubBlurTexture"); } catch { s_savedSub = null; }
                s_hasSaved = true;
            }
            catch { s_hasSaved = false; }
        }

        internal static void RestoreP1Globals()
        {
            try
            {
                if (!s_hasSaved) return;
                try
                {
                    if (!ReferenceEquals(s_savedPrim, null)) Shader.SetGlobalTexture("_PrevPrimBlurTexture", s_savedPrim);
                }
                catch { }
                try
                {
                    if (!ReferenceEquals(s_savedSub, null)) Shader.SetGlobalTexture("_PrevSubBlurTexture", s_savedSub);
                }
                catch { }
                s_hasSaved = false;
            }
            catch { }
        }

        internal static void RestoreP1Singleton()
        {
            try
            {
                if (ReferenceEquals(s_p1JDoF, null)) return;
                Type t = GetJDoFType();
                if (ReferenceEquals(t, null)) return;
                FieldInfo fInst = t.GetField("instance", BindingFlags.Public | BindingFlags.Static);
                if (ReferenceEquals(fInst, null)) return;
                try { fInst.SetValue(null, s_p1JDoF); } catch { }
            }
            catch { }
        }

        internal static void NoteP2Instance(object instance)
        {
            try
            {
                if (ReferenceEquals(instance, null)) return;
                Component comp = instance as Component;
                if (ReferenceEquals(comp, null)) return;
                bool isP2 = false;
                try { isP2 = IsP2JDoF(comp); } catch { isP2 = false; }
                if (!isP2) return;
                bool same = false;
                try { same = ReferenceEquals(instance, s_p2JDoF); } catch { same = false; }
                if (!same)
                {
                    // Instancia do P2 trocou (re-clone/reload): descarta historico obsoleto.
                    s_p2JDoF = instance;
                    s_p2Prim = null;
                    s_p2Sub = null;
                    s_hasP2 = false;
                }
            }
            catch { }
        }

        // Vincula os globals proprios do P2 para que o P2 amostre so seu proprio blur.
        // Primeira vez (sem historico): limpa (null), igual cold start vanilla.
        internal static void BindP2Globals()
        {
            try
            {
                if (s_hasP2)
                {
                    try { Shader.SetGlobalTexture("_PrevPrimBlurTexture", s_p2Prim); } catch { }
                    try { Shader.SetGlobalTexture("_PrevSubBlurTexture", s_p2Sub); } catch { }
                }
                else
                {
                    try { Shader.SetGlobalTexture("_PrevPrimBlurTexture", null); } catch { }
                    try { Shader.SetGlobalTexture("_PrevSubBlurTexture", null); } catch { }
                }
            }
            catch { }
        }

        // Captura o que o P2 acabou de escrever para o proximo frame do P2.
        internal static void CaptureP2Globals()
        {
            try
            {
                s_p2Prim = null;
                s_p2Sub = null;
                try { s_p2Prim = Shader.GetGlobalTexture("_PrevPrimBlurTexture"); } catch { s_p2Prim = null; }
                try { s_p2Sub = Shader.GetGlobalTexture("_PrevSubBlurTexture"); } catch { s_p2Sub = null; }
                s_hasP2 = true;
            }
            catch { s_hasP2 = false; }
        }

        internal static void SetSingleton(object instance)
        {
            try
            {
                if (ReferenceEquals(instance, null)) return;
                Type t = GetJDoFType();
                if (ReferenceEquals(t, null)) return;
                FieldInfo fInst = t.GetField("instance", BindingFlags.Public | BindingFlags.Static);
                if (ReferenceEquals(fInst, null)) return;
                try { fInst.SetValue(null, instance); } catch { }
            }
            catch { }
        }

        internal static object GetP2Instance()
        {
            try { return s_p2JDoF; } catch { return null; }
        }

        private static Type GetJDoFType()
        {
            try
            {
                if (!ReferenceEquals(s_jdofType, null)) return s_jdofType;
                Type t = null;
                try { t = Type.GetType("PP_JDoF, Assembly-CSharp"); } catch { t = null; }
                if (ReferenceEquals(t, null))
                {
                    try { t = P2PostMirror.FindType("PP_JDoF"); } catch { t = null; }
                }
                if (!ReferenceEquals(t, null)) s_jdofType = t;
                return t;
            }
            catch { return null; }
        }

        internal static void LogSourceInfo(object instance, RenderTexture source)
        {
            try
            {
                Component comp = instance as Component;
                bool isP2 = false;
                try { isP2 = IsP2JDoF(comp); } catch { isP2 = false; }
                float now = 0f;
                try { now = Time.realtimeSinceStartup; } catch { try { now = Time.time; } catch { now = 0f; } }
                if (isP2)
                {
                    if (now < s_nextLogP2) return;
                    s_nextLogP2 = now + 5f;
                }
                else
                {
                    if (now < s_nextLogP1) return;
                    s_nextLogP1 = now + 5f;
                }
                string who = isP2 ? "P2" : "P1";
                string src = "null";
                try
                {
                    if (!ReferenceEquals(source, null)) src = string.Format("{0}x{1} fmt={2}", source.width, source.height, source.format);
                }
                catch { src = "err"; }
                string rect = "unknown";
                try
                {
                    Camera cam = null;
                    if (!ReferenceEquals(comp, null)) cam = comp.GetComponent<Camera>();
                    if (!ReferenceEquals(cam, null))
                    {
                        Rect r = cam.rect;
                        Rect pr = cam.pixelRect;
                        rect = string.Format("rect={0:F2},{1:F2},{2:F2},{3:F2} pixelRect={4:F0},{5:F0},{6:F0},{7:F0}", r.x, r.y, r.width, r.height, pr.x, pr.y, pr.width, pr.height);
                    }
                }
                catch { rect = "err"; }
                string glob = "unknown";
                try
                {
                    Texture t1 = Shader.GetGlobalTexture("_PrevPrimBlurTexture");
                    Texture t2 = Shader.GetGlobalTexture("_PrevSubBlurTexture");
                    string s1 = ReferenceEquals(t1, null) ? "null" : string.Format("{0}x{1}", t1.width, t1.height);
                    string s2 = ReferenceEquals(t2, null) ? "null" : string.Format("{0}x{1}", t2.width, t2.height);
                    glob = string.Format("PrevPrim={0} PrevSub={1}", s1, s2);
                }
                catch { glob = "err"; }
                string ocean = "unknown";
                try { ocean = P2GlobalFix.GetOceanXZ(); } catch { ocean = "err"; }
                try { Debug.Log(string.Format("[YonderMultiplayerMod] INC1 {0} src={1} {2} {3} oceanXZ={4} screen={5}x{6}", who, src, rect, glob, ocean, Screen.width, Screen.height)); } catch { }
            }
            catch { }
        }
    }

    // Isola globals + singleton ao redor do OnRenderImage de cada camera.
    // Prefix salva (quando P2 vai renderizar, globals atuais sao do P1 deste frame).
    // Postfix restaura imediatamente apos o P2 compor, antes do proximo frame do P1.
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
                if (!P2BloomFix.IsEnabled()) return;
                if (ReferenceEquals(__instance, null)) return;
                Component comp = __instance as Component;
                if (ReferenceEquals(comp, null)) return;
                bool isP2 = false;
                try { isP2 = P2BloomFix.IsP2JDoF(comp); } catch { isP2 = false; }
                if (!isP2)
                {
                    try { P2BloomFix.NoteP1Instance(__instance); } catch { }
                    try { P2BloomFix.LogSourceInfo(__instance, sourceTexture); } catch { }
                    return;
                }
                // Bracketing de globals/singleton agora e por camera (P2GlobalFix OnPreCull/OnPostRender),
                // que cobre o scene-pass (oceano) — aqui resta so ancora, flag do TAA e log.
                try { P2BloomFix.NoteP2Instance(__instance); } catch { }
                try { P2BloomFix.s_inP2JDoF = true; } catch { }
                try { P2BloomFix.LogSourceInfo(__instance, sourceTexture); } catch { }
            }
            catch { }
        }

        static void Postfix(object __instance, RenderTexture sourceTexture, RenderTexture destTexture)
        {
            try
            {
                if (!P2BloomFix.IsEnabled()) return;
                if (ReferenceEquals(__instance, null)) return;
                Component comp = __instance as Component;
                if (ReferenceEquals(comp, null)) return;
                bool isP2 = false;
                try { isP2 = P2BloomFix.IsP2JDoF(comp); } catch { isP2 = false; }
                if (!isP2) return;
                // Restore/capture agora sao por camera (OnPostRender do P2); aqui so limpa a flag do TAA.
                try { P2BloomFix.s_inP2JDoF = false; } catch { }
            }
            catch
            {
                try { P2BloomFix.s_inP2JDoF = false; } catch { }
            }
        }
    }

    // P2 pula o path TAA: TemporalReprojection.instance e singleton do P1 com buffers screen-size.
    // Se o P2 usasse DoTemporalReprojection, misturaria reprojectionBuffer do P1 + exposure do P2.
    // Com este patch o P2 faz blit direto (sem ghost), o P1 mantem TAA normal.
    [HarmonyPatch]
    internal static class Patch_TemporalReprojection_IsAAEnabled_P2Bypass
    {
        static MethodBase TargetMethod()
        {
            try
            {
                Type t = Type.GetType("TemporalReprojection, Assembly-CSharp");
                if (ReferenceEquals(t, null)) t = P2PostMirror.FindType("TemporalReprojection");
                if (!ReferenceEquals(t, null)) return t.GetMethod("IsAAEnabled", BindingFlags.Public | BindingFlags.Instance);
            }
            catch { }
            return null;
        }

        static bool Prefix(ref bool __result)
        {
            try
            {
                if (!P2BloomFix.IsEnabled()) return true;
                if (P2BloomFix.s_inP2JDoF)
                {
                    __result = false;
                    return false;
                }
            }
            catch { }
            return true;
        }
    }

    // Hook point para INC2 (chain em tamanho viewport). Mantido como no-op observacional:
    // apenas registra a instancia P1 para o restore do singleton, sem realocar nada.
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

        static void Prefix(object __instance, RenderTexture sourceTexture)
        {
            try
            {
                if (ReferenceEquals(__instance, null)) return;
                // Apenas ancora as instancias o mais cedo possivel (antes do primeiro OnRenderImage).
                try { P2BloomFix.NoteP1Instance(__instance); } catch { }
                try { P2BloomFix.NoteP2Instance(__instance); } catch { }
            }
            catch { }
        }
    }
}
