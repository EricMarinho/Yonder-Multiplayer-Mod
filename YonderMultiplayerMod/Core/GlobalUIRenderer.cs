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

        /// <summary>
        /// Ordered draw after the late after-camera passes (called explicitly
        /// from Plugin.LateUpdate). The internal frame guard makes the
        /// MonoBehaviour's own LateUpdate a harmless no-op on the same frame.
        /// </summary>
        public static void DrawAfterLateTicks()
        {
            try { if (!ReferenceEquals(_instance, null)) _instance.DoGlobalUI(); } catch { }
        }

        private int _lastFrame = -1;

        private void Update()
        {
            // Keep Update for non-split fallback, but dedup via frame guard in DoGlobalUI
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
                // Frame guard — ManualDraw/CBUpdate are consume-and-clear, must run once per frame when Global owns UI
                try
                {
                    int cur = Time.frameCount;
                    if (cur == _lastFrame) return;
                    _lastFrame = cur;
                }
                catch { }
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
                // When P2 active, PP_JDoF's DrawWithCB is skipped, Global handles via CBUpdate+UIcam enabled
                // Detect if called from PP_JDoF by checking if Global is active - if Global is active, skip PP_JDoF's call
                // Simple: always skip DrawWithCB when P2 active, Global will have already populated CBUpdate
                return false;
            }
            catch { return true; }
        }
    }
}
