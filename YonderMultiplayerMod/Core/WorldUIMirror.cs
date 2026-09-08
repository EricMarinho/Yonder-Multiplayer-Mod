using System;
using System.Collections.Generic;
using UnityEngine;
using HarmonyLib;

namespace YonderMultiplayerMod.Core
{
    public static class WorldUIMirror
    {
        private static readonly Dictionary<int, int> _iconOwner = new Dictionary<int, int>();
        private static readonly object _lock = new object();

        internal static void RegisterIconOwner(UIElement_WorldIconElement icon, PlayerController owner)
        {
            try
            {
                if (ReferenceEquals(icon, null) || ReferenceEquals(owner, null)) return;
                int key = 0;
                try { key = icon.GetHashCode(); } catch { key = 0; }
                if (key == 0) try { key = icon.GetInstanceID(); } catch { }
                if (key == 0) return;
                int ownerId = 0;
                try { ownerId = owner.GetInstanceID(); } catch { ownerId = 0; }
                if (ownerId == 0) return;
                lock (_lock) { _iconOwner[key] = ownerId; }
            }
            catch { }
        }

        internal static PlayerController GetIconOwner(UIElement_WorldIconElement icon)
        {
            try
            {
                if (ReferenceEquals(icon, null)) return null;
                int key = 0;
                try { key = icon.GetHashCode(); } catch { key = 0; }
                if (key == 0) try { key = icon.GetInstanceID(); } catch { }
                if (key == 0) return null;
                int ownerId = 0;
                lock (_lock)
                {
                    if (!_iconOwner.TryGetValue(key, out ownerId)) return null;
                }
                if (ownerId == 0) return null;
                try { if (!ReferenceEquals(PlayerRegistry.P1, null) && PlayerRegistry.P1.GetInstanceID() == ownerId) return PlayerRegistry.P1; } catch { }
                try { if (!ReferenceEquals(PlayerRegistry.P2, null) && PlayerRegistry.P2.GetInstanceID() == ownerId) return PlayerRegistry.P2; } catch { }
                // fallback via hash
                try
                {
                    if (!ReferenceEquals(PlayerRegistry.P1, null) && PlayerRegistry.P1.GetHashCode() == ownerId) return PlayerRegistry.P1;
                    if (!ReferenceEquals(PlayerRegistry.P2, null) && PlayerRegistry.P2.GetHashCode() == ownerId) return PlayerRegistry.P2;
                }
                catch { }
            }
            catch { }
            return null;
        }

        internal static Camera GetCameraForIcon(UIElement_WorldIconElement icon)
        {
            try
            {
                PlayerController owner = GetIconOwner(icon);
                if (!ReferenceEquals(owner, null) && P2InputGuard.IsP2Instance(owner))
                {
                    Camera c2 = null;
                    try { c2 = SplitScreen.GetP2Camera(); } catch { c2 = null; }
                    if (!ReferenceEquals(c2, null) && c2.enabled) return c2;
                }
                // fallback: choose closer player to worldPos
                Vector3 wpos = Vector3.zero;
                try { wpos = icon.GetWorldPos(); } catch { wpos = Vector3.zero; }
                PlayerController p1 = null, p2 = null;
                try { p1 = PlayerRegistry.P1; } catch { p1 = null; }
                try { p2 = PlayerRegistry.P2; } catch { p2 = null; }
                Vector3 p1pos = Vector3.zero, p2pos = Vector3.zero;
                bool hasP1 = false, hasP2 = false;
                try { if (!ReferenceEquals(p1, null)) { p1pos = p1.transform.position; hasP1 = true; } } catch { }
                try { if (!ReferenceEquals(p2, null)) { p2pos = p2.transform.position; hasP2 = true; } } catch { }
                if (hasP1 && hasP2)
                {
                    float d1 = 0f, d2 = 0f;
                    try { d1 = (wpos - p1pos).sqrMagnitude; } catch { d1 = float.MaxValue; }
                    try { d2 = (wpos - p2pos).sqrMagnitude; } catch { d2 = float.MaxValue; }
                    // if P2 is significantly closer, use P2 cam
                    if (d2 + 1f < d1)
                    {
                        Camera c2b = null;
                        try { c2b = SplitScreen.GetP2Camera(); } catch { c2b = null; }
                        if (!ReferenceEquals(c2b, null) && c2b.enabled) return c2b;
                    }
                }
                else if (hasP2 && !hasP1)
                {
                    Camera c2c = null;
                    try { c2c = SplitScreen.GetP2Camera(); } catch { c2c = null; }
                    if (!ReferenceEquals(c2c, null) && c2c.enabled) return c2c;
                }
            }
            catch { }
            try
            {
                CameraRig rig = CameraController.instance.GetActiveCameraObject();
                if (!ReferenceEquals(rig, null) && !ReferenceEquals(rig.camera, null)) return rig.camera;
            }
            catch { }
            return null;
        }
    }

    [HarmonyPatch(typeof(PlayerController), "SetInteractionPromptIcon")]
    internal static class Patch_PlayerController_SetInteractionPromptIcon
    {
        static void Postfix(PlayerController __instance, UIMenu_InGameHUD.WorldIconType worldIconType)
        {
            try
            {
                if (ReferenceEquals(__instance, null)) return;
                // record owner for current prompt icon
                System.Reflection.FieldInfo f = __instance.GetType().GetField("playerInteractPromptRef", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                if (!ReferenceEquals(f, null))
                {
                    object icon = f.GetValue(__instance);
                    UIElement_WorldIconElement elem = icon as UIElement_WorldIconElement;
                    if (!ReferenceEquals(elem, null)) WorldUIMirror.RegisterIconOwner(elem, __instance);
                }
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(PlayerController), "SetPlayerIcon")]
    internal static class Patch_PlayerController_SetPlayerIcon
    {
        static void Postfix(PlayerController __instance)
        {
            try
            {
                if (ReferenceEquals(__instance, null)) return;
                System.Reflection.FieldInfo f = __instance.GetType().GetField("playerIconRef", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | BindingFlags.Instance);
                if (ReferenceEquals(f, null)) f = __instance.GetType().GetField("playerIconRef", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.FlattenHierarchy);
                if (!ReferenceEquals(f, null))
                {
                    object icon = f.GetValue(__instance);
                    UIElement_WorldIconElement elem = icon as UIElement_WorldIconElement;
                    if (!ReferenceEquals(elem, null)) WorldUIMirror.RegisterIconOwner(elem, __instance);
                }
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(UIElement_WorldIconElement), "TickMe")]
    internal static class Patch_UIElement_WorldIconElement_TickMe
    {
        static bool Prefix(UIElement_WorldIconElement __instance, ref bool __result)
        {
            try
            {
                if (ReferenceEquals(__instance, null)) return true;
                // only override if P2 is active and we can determine owner/camera
                bool isP2Active = false;
                try { isP2Active = PlayerRegistry.IsP2Active; } catch { isP2Active = false; }
                if (!isP2Active) return true;
                Camera cam = WorldUIMirror.GetCameraForIcon(__instance);
                if (ReferenceEquals(cam, null)) return true;
                // if cam is P1's camera, let vanilla run
                Camera p1cam = null;
                try
                {
                    CameraRig rig = CameraController.instance.GetActiveCameraObject();
                    if (!ReferenceEquals(rig, null)) p1cam = rig.camera;
                }
                catch { p1cam = null; }
                if (ReferenceEquals(cam, p1cam)) return true;
                // else use P2 camera path (mirror vanilla TickMe but with cam)
                try
                {
                    // replicate TickMe logic with cam instead of singleton
                    System.Reflection.FieldInfo fParent = typeof(UIElement_WorldIconElement).GetField("parentGO", BindingFlags.NonPublic | BindingFlags.Instance);
                    GameObject parentGO = null;
                    if (!ReferenceEquals(fParent, null)) parentGO = fParent.GetValue(__instance) as GameObject;
                    Vector3 worldPos = Vector3.zero;
                    Vector3 worldPosOffset = Vector3.zero;
                    try
                    {
                        System.Reflection.FieldInfo fWorldPos = typeof(UIElement_WorldIconElement).GetField("worldPos", BindingFlags.NonPublic | BindingFlags.Instance);
                        if (!ReferenceEquals(fWorldPos, null)) worldPos = (Vector3)fWorldPos.GetValue(__instance);
                    }
                    catch { }
                    try
                    {
                        System.Reflection.FieldInfo fOffset = typeof(UIElement_WorldIconElement).GetField("worldPosOffset", BindingFlags.NonPublic | BindingFlags.Instance);
                        if (!ReferenceEquals(fOffset, null)) worldPosOffset = (Vector3)fOffset.GetValue(__instance);
                    }
                    catch { }
                    if (!ReferenceEquals(parentGO, null)) try { worldPos = parentGO.transform.position; } catch { }
                    Vector3 wPos = worldPos + worldPosOffset;
                    Vector3 vector = cam.WorldToScreenPoint(wPos);
                    // GUIController.ScreenPosToUIPos expects full screen
                    Vector3 uiPos = Vector3.zero;
                    try { uiPos = GUIController.instance.ScreenPosToUIPos(vector); } catch { uiPos = vector; }
                    // handle viewport rect for split: GUIController's ScreenPosToUIPos already accounts for full screen, but P2 rect is bottom half (0,0.5)
                    // WorldToScreenPoint for P2 cam with rect 0,0,1,0.5 returns y 0..540, which maps correctly
                    if (vector.z >= 0f)
                    {
                        // show
                        System.Reflection.FieldInfo fSprite = typeof(UIElement_WorldIconElement).GetField("mainSprite", BindingFlags.NonPublic | BindingFlags.Instance);
                        object sprite = null;
                        if (!ReferenceEquals(fSprite, null)) sprite = fSprite.GetValue(__instance);
                        bool hidden = true;
                        try
                        {
                            if (!ReferenceEquals(sprite, null))
                            {
                                var prop = sprite.GetType().GetProperty("Hidden");
                                if (!ReferenceEquals(prop, null)) hidden = (bool)prop.GetValue(sprite, null);
                            }
                        }
                        catch { hidden = true; }
                        if (hidden)
                        {
                            try
                            {
                                var mi = sprite.GetType().GetMethod("Show");
                                if (!ReferenceEquals(mi, null)) mi.Invoke(sprite, null);
                            }
                            catch { }
                        }
                        float magnitude = 0f;
                        try { magnitude = (cam.transform.position - wPos).magnitude; } catch { magnitude = 0f; }
                        Vector2 screenPosOffset = Vector2.zero;
                        try
                        {
                            var fScreenOff = typeof(UIElement_WorldIconElement).GetField("screenPosOffset", BindingFlags.NonPublic | BindingFlags.Instance);
                            if (!ReferenceEquals(fScreenOff, null)) screenPosOffset = (Vector2)fScreenOff.GetValue(__instance);
                        }
                        catch { }
                        Rect currentRect = new Rect();
                        try
                        {
                            var fCur = typeof(UIElement_WorldIconElement).GetField("currentRect", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                            // Try base class fields via hierarchy
                            if (ReferenceEquals(fCur, null))
                            {
                                Type t = __instance.GetType().BaseType;
                                while (!ReferenceEquals(t, null) && ReferenceEquals(fCur, null))
                                {
                                    try { fCur = t.GetField("currentRect", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance); } catch { fCur = null; }
                                    if (!ReferenceEquals(fCur, null)) break;
                                    try { t = t.BaseType; } catch { break; }
                                }
                            }
                            if (!ReferenceEquals(fCur, null)) currentRect = (Rect)fCur.GetValue(__instance);
                        }
                        catch { currentRect = new Rect(0,0,32,32); }
                        Vector2 vector2 = new Vector2(uiPos.x, (float)Screen.height - uiPos.y - currentRect.height / 2f) + screenPosOffset;
                        // update rects via reflection
                        try
                        {
                            Type t = __instance.GetType();
                            while (!ReferenceEquals(t, null))
                            {
                                var fStart = t.GetField("startRect", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                                var fTarget = t.GetField("targetRect", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                                var fCur2 = t.GetField("currentRect", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                                if (!ReferenceEquals(fStart, null))
                                {
                                    try { Rect r = (Rect)fStart.GetValue(__instance); r.center = vector2; fStart.SetValue(__instance, r); } catch { }
                                }
                                if (!ReferenceEquals(fTarget, null))
                                {
                                    try { Rect r = (Rect)fTarget.GetValue(__instance); r.center = vector2; fTarget.SetValue(__instance, r); } catch { }
                                }
                                if (!ReferenceEquals(fCur2, null))
                                {
                                    try { Rect r = (Rect)fCur2.GetValue(__instance); r.center = vector2; fCur2.SetValue(__instance, r); } catch { }
                                }
                                if (!ReferenceEquals(fStart, null) || !ReferenceEquals(fTarget, null) || !ReferenceEquals(fCur2, null)) break;
                                try { t = t.BaseType; } catch { break; }
                            }
                        }
                        catch { }
                        // call base TickMe for animation lerp
                        try
                        {
                            var baseMi = typeof(UIElement_AnimElement).GetMethod("TickMe", BindingFlags.Public | BindingFlags.Instance);
                            if (!ReferenceEquals(baseMi, null)) baseMi.Invoke(__instance, null);
                        }
                        catch { }
                        // fade
                        try
                        {
                            var fFadeDist = typeof(UIElement_WorldIconElement).GetField("fadeDist", BindingFlags.NonPublic | BindingFlags.Instance);
                            float fadeDist = -1f;
                            if (!ReferenceEquals(fFadeDist, null)) fadeDist = (float)fFadeDist.GetValue(__instance);
                            if (fadeDist > 0f)
                            {
                                var fFadeRange = typeof(UIElement_WorldIconElement).GetField("fadeRange", BindingFlags.NonPublic | BindingFlags.Instance);
                                var fVertDist = typeof(UIElement_WorldIconElement).GetField("vertDist", BindingFlags.NonPublic | BindingFlags.Instance);
                                float fadeRange = 5f; float vertDist = 4f;
                                if (!ReferenceEquals(fFadeRange, null)) try { fadeRange = (float)fFadeRange.GetValue(__instance); } catch { }
                                if (!ReferenceEquals(fVertDist, null)) try { vertDist = (float)fVertDist.GetValue(__instance); } catch { }
                                float num = 1f - Mathf.Clamp01((magnitude - fadeDist) / fadeRange);
                                float num2 = Mathf.Abs(cam.transform.position.y - (wPos.y));
                                num *= 1f - Mathf.Clamp01((num2 - vertDist) / fadeRange);
                                try
                                {
                                    var setColor = sprite.GetType().GetMethod("SetColor");
                                    if (!ReferenceEquals(setColor, null)) setColor.Invoke(sprite, new object[] { new Color(num, num, num, num) });
                                    if (num < 0.001f)
                                    {
                                        var hideMi = sprite.GetType().GetMethod("Hide");
                                        if (!ReferenceEquals(hideMi, null)) hideMi.Invoke(sprite, null);
                                    }
                                }
                                catch { }
                            }
                            else
                            {
                                try
                                {
                                    var setColor = sprite.GetType().GetMethod("SetColor");
                                    if (!ReferenceEquals(setColor, null)) setColor.Invoke(sprite, new object[] { Color.white });
                                }
                                catch { }
                            }
                        }
                        catch { }
                        // update draw rect
                        try
                        {
                            var fSprite2 = typeof(UIElement_WorldIconElement).GetField("mainSprite", BindingFlags.NonPublic | BindingFlags.Instance);
                            object spr = null;
                            if (!ReferenceEquals(fSprite2, null)) spr = fSprite2.GetValue(__instance);
                            if (!ReferenceEquals(spr, null))
                            {
                                var fCurRect = __instance.GetType().BaseType.GetField("currentRect", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                                if (ReferenceEquals(fCurRect, null))
                                {
                                    Type tb = __instance.GetType().BaseType;
                                    while (!ReferenceEquals(tb, null) && ReferenceEquals(fCurRect, null))
                                    {
                                        try { fCurRect = tb.GetField("currentRect", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance); } catch { fCurRect = null; }
                                        if (!ReferenceEquals(fCurRect, null)) break;
                                        try { tb = tb.BaseType; } catch { break; }
                                    }
                                }
                                Rect rect = new Rect();
                                if (!ReferenceEquals(fCurRect, null)) try { rect = (Rect)fCurRect.GetValue(__instance); } catch { }
                                var fWorldScaling = typeof(UIElement_WorldIconElement).GetField("bWorldScaling", BindingFlags.NonPublic | BindingFlags.Instance);
                                bool bWorldScaling = false;
                                if (!ReferenceEquals(fWorldScaling, null)) try { bWorldScaling = (bool)fWorldScaling.GetValue(__instance); } catch { }
                                var fRot = typeof(UIElement_WorldIconElement).GetField("rotationAngle", BindingFlags.NonPublic | BindingFlags.Instance);
                                float rot = 0f;
                                if (!ReferenceEquals(fRot, null)) try { rot = (float)fRot.GetValue(__instance); } catch { }
                                if (bWorldScaling)
                                {
                                    Rect rect2 = rect;
                                    rect2.width = rect.width / magnitude * 8f;
                                    rect2.height = rect.height / magnitude * 8f;
                                    rect2.center = rect.center;
                                    rect2.y = rect.yMax - rect2.height;
                                    rect = rect2;
                                }
                                var upd = spr.GetType().GetMethod("UpdateDrawRect", new Type[] { typeof(Rect), typeof(float) });
                                if (!ReferenceEquals(upd, null) && rot != 0f) try { upd.Invoke(spr, new object[] { rect, rot }); } catch { }
                                else
                                {
                                    var upd2 = spr.GetType().GetMethod("UpdateDrawRect", new Type[] { typeof(Rect) });
                                    if (!ReferenceEquals(upd2, null)) try { upd2.Invoke(spr, new object[] { rect }); } catch { }
                                }
                            }
                        }
                        catch { }
                    }
                    else
                    {
                        try
                        {
                            var fSprite = typeof(UIElement_WorldIconElement).GetField("mainSprite", BindingFlags.NonPublic | BindingFlags.Instance);
                            object sprite = null;
                            if (!ReferenceEquals(fSprite, null)) sprite = fSprite.GetValue(__instance);
                            if (!ReferenceEquals(sprite, null))
                            {
                                var hideMi = sprite.GetType().GetMethod("Hide");
                                if (!ReferenceEquals(hideMi, null)) hideMi.Invoke(sprite, null);
                            }
                        }
                        catch { }
                    }
                    __result = false;
                    try
                    {
                        var fNeeds = __instance.GetType().GetField("bNeedsSpriteUpdate", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                        if (ReferenceEquals(fNeeds, null))
                        {
                            Type tb = __instance.GetType().BaseType;
                            while (!ReferenceEquals(tb, null) && ReferenceEquals(fNeeds, null))
                            {
                                try { fNeeds = tb.GetField("bNeedsSpriteUpdate", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance); } catch { fNeeds = null; }
                                if (!ReferenceEquals(fNeeds, null)) break;
                                try { tb = tb.BaseType; } catch { break; }
                            }
                        }
                        if (!ReferenceEquals(fNeeds, null)) __result = (bool)fNeeds.GetValue(__instance);
                        else __result = false;
                    }
                    catch { __result = false; }
                    return false;
                }
                catch (Exception ex)
                {
                    try { Debug.Log(string.Format("[YonderMultiplayerMod] WorldUIMirror TickMe P2 fallback: {0}: {1}", ex.GetType().Name, ex.Message)); } catch { }
                    return true;
                }
            }
            catch
            {
                return true;
            }
        }
    }

    [HarmonyPatch(typeof(UIElement_WorldIconElement), "GetWorldZSortingKey")]
    internal static class Patch_UIElement_WorldIconElement_GetWorldZSortingKey
    {
        static bool Prefix(UIElement_WorldIconElement __instance, ref float __result)
        {
            try
            {
                if (ReferenceEquals(__instance, null)) return true;
                bool isP2Active = false;
                try { isP2Active = PlayerRegistry.IsP2Active; } catch { isP2Active = false; }
                if (!isP2Active) return true;
                Camera cam = WorldUIMirror.GetCameraForIcon(__instance);
                if (ReferenceEquals(cam, null)) return true;
                Camera p1cam = null;
                try
                {
                    CameraRig rig = CameraController.instance.GetActiveCameraObject();
                    if (!ReferenceEquals(rig, null)) p1cam = rig.camera;
                }
                catch { p1cam = null; }
                if (ReferenceEquals(cam, p1cam)) return true;
                Vector3 wpos = Vector3.zero;
                try { wpos = __instance.GetWorldPos(); } catch { wpos = Vector3.zero; }
                Vector3 viewPos = Vector3.zero;
                try { viewPos = cam.transform.position; } catch { viewPos = Vector3.zero; }
                __result = (viewPos - wpos).sqrMagnitude;
                return false;
            }
            catch { return true; }
        }
    }

    [HarmonyPatch(typeof(PlayerController), "GetVirtualHeadPos")]
    internal static class Patch_PlayerController_GetVirtualHeadPos
    {
        static bool Prefix(PlayerController __instance, ref Vector3 __result)
        {
            try
            {
                if (ReferenceEquals(__instance, null)) return true;
                bool isP2 = false;
                try { isP2 = P2InputGuard.IsP2Instance(__instance); } catch { isP2 = false; }
                if (!isP2) return true;
                Vector3 bodyPos = Vector3.zero;
                try
                {
                    var mb = __instance.GetType().GetMethod("GetBodyPos", BindingFlags.Public | BindingFlags.Instance);
                    if (!ReferenceEquals(mb, null))
                    {
                        object v = mb.Invoke(__instance, null);
                        if (v is Vector3) bodyPos = (Vector3)v;
                        else bodyPos = __instance.transform.position;
                    }
                    else bodyPos = __instance.transform.position;
                }
                catch { try { bodyPos = __instance.transform.position; } catch { bodyPos = Vector3.zero; } }
                float h = 1.8f;
                try
                {
                    var loco = __instance.GetType().GetField("loco", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    if (!ReferenceEquals(loco, null))
                    {
                        object locoObj = loco.GetValue(__instance);
                        if (!ReferenceEquals(locoObj, null))
                        {
                            var fH = locoObj.GetType().GetField("actorHeight", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                            if (!ReferenceEquals(fH, null))
                            {
                                object hv = fH.GetValue(locoObj);
                                if (hv is float) h = (float)hv;
                            }
                        }
                    }
                }
                catch { h = 1.8f; }
                __result = bodyPos + Vector3.up * h * 0.9f;
                return false;
            }
            catch { return true; }
        }
    }
}
