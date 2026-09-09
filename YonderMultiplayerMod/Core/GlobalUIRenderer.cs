using System;
using UnityEngine;
using HarmonyLib;

namespace YonderMultiplayerMod.Core
{
    public class GlobalUIRenderer : MonoBehaviour
    {
        private static GlobalUIRenderer _instance;

        public static void EnsureCreated()
        {
            try
            {
                if (!ReferenceEquals(_instance, null)) return;
                GameObject go = new GameObject("GlobalUIRenderer");
                try { GameObject.DontDestroyOnLoad(go); } catch { }
                _instance = go.AddComponent<GlobalUIRenderer>();
            }
            catch { }
        }

        private void Update()
        {
            try { DoGlobalUI(); } catch { }
        }

        private void LateUpdate()
        {
            try { DoGlobalUI(); } catch { }
        }

        private void DoGlobalUI()
        {
            try
            {
                if (ReferenceEquals(UICameraRender.instance, null) || ReferenceEquals(UICameraRender.instance.UIcam, null)) return;
                var uiCam = UICameraRender.instance.UIcam;
                bool shouldGlobal = false;
                try { shouldGlobal = PlayerRegistry.IsP2Active && !SplitScreen.IsCinematicNow(); } catch { shouldGlobal = false; }
                if (!shouldGlobal)
                {
                    // restore vanilla: disabled at -49, PP_JDoF will handle DrawWithCB
                    try
                    {
                        if (uiCam.enabled || Math.Abs(uiCam.depth - (-49f)) > 0.01f)
                        {
                            uiCam.enabled = false;
                            uiCam.depth = -49f;
                            uiCam.rect = new Rect(0f, 0f, 1f, 1f);
                        }
                    }
                    catch { }
                    return;
                }
                try
                {
                    if (!uiCam.enabled)
                    {
                        uiCam.enabled = true;
                        uiCam.depth = 10f;
                        uiCam.clearFlags = CameraClearFlags.Nothing;
                        uiCam.cullingMask = 0;
                        uiCam.rect = new Rect(0f, 0f, 1f, 1f);
                    }
                    else if (Math.Abs(uiCam.depth - 10f) > 0.01f)
                    {
                        uiCam.depth = 10f;
                    }
                }
                catch { }

                try
                {
                    if (!ReferenceEquals(DynamicTextController.instance, null))
                        DynamicTextController.instance.ManualDraw();
                }
                catch { }

                try
                {
                    var mi = typeof(UICameraRender).GetMethod("CBUpdate", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public);
                    if (!ReferenceEquals(mi, null))
                        mi.Invoke(UICameraRender.instance, null);
                }
                catch { }
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(UICameraRender), "DrawWithCB")]
    internal static class Patch_UICameraRender_DrawWithCB_SkipForP2
    {
        static bool Prefix()
        {
            try
            {
                if (!PlayerRegistry.IsP2Active) return true;
                if (SplitScreen.IsCinematicNow()) return true;
                // RTX4060 full PP: se p2 tem PP_JDoF ativo, cada camera faz seu proprio DrawWithCB dentro de OnRenderImage
                // Nao suprimir nesse caso, senao P2 ficaria sem UI; Global continua como fallback quando P2 sem PP_JDoF
                try
                {
                    Camera p2cam = null;
                    GameObject p2go = null;
                    try { p2cam = SplitScreen.GetP2Camera(); } catch { p2cam = null; }
                    try
                    {
                        if (!ReferenceEquals(p2cam, null) && !ReferenceEquals(p2cam.gameObject, null)) p2go = p2cam.gameObject;
                        else
                        {
                            Transform t = SplitScreen.GetP2CameraTransform();
                            if (!ReferenceEquals(t, null)) p2go = t.gameObject;
                        }
                    }
                    catch { p2go = null; }
                    bool hasPP = false;
                    try { hasPP = P2PostMirror.HasP2PostProcess(p2cam, p2go); } catch { hasPP = false; }
                    if (hasPP) return true;
                }
                catch { }
                // fallback antigo: P2 sem PP_JDoF, Global ja fez CBUpdate+UIcam, suprime duplicata do P1
                return false;
            }
            catch { return true; }
        }
    }
}
