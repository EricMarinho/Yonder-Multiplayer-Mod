using System;
using System.Reflection;
using UnityEngine;
using HarmonyLib;

namespace YonderMultiplayerMod.Core
{
    /// <summary>
    /// Per-viewport mask for world-space icons (quest/trade markers, interaction prompts).
    /// The in-game UI sprite system (SC_GUISprite) renders fullscreen via the GUI camera, so
    /// nothing stops an icon projected by one player's camera from drawing over the other
    /// player's split-screen half when the target is outside that camera's viewport but still
    /// within fade distance. Rule implemented here: a world icon may only be drawn inside the
    /// pixelRect of the camera that projected it. Clipped icons are re-issued via
    /// Sprite.UpdateDrawRect(rect, texCoords) with proportionally cropped atlas UVs, so a
    /// marker slides under the split line instead of bleeding into the other half.
    /// Covers P2 sprites (P2WorldIconManager.UpdateSpriteOne) and P1's vanilla icon pool
    /// (UIElement_WorldIconElement.TickMe postfix). No-op in single-player (P2 inactive) and
    /// whenever the projecting camera is fullscreen (cinematics restore 0,0,1,1).
    /// </summary>
    internal static class WorldIconViewportMask
    {
        // Draw space used by Sprite.UpdateDrawRect: x right (UI units), y down from Screen.height
        // (same transform shape both draw paths already use: Screen.height - ScreenPosToUIPos(y)).
        internal static bool TryGetViewportDrawRect(Camera cam, out Rect vp)
        {
            vp = new Rect(0f, 0f, 0f, 0f);
            try
            {
                if (ReferenceEquals(cam, null)) return false;
                Rect px = new Rect(0f, 0f, 0f, 0f);
                try { px = cam.pixelRect; } catch { return false; }
                float xMin = px.xMin;
                float xMax = px.xMax;
                float yMinDraw = (float)Screen.height - px.yMax;
                float yMaxDraw = (float)Screen.height - px.yMin;
                try
                {
                    GUIController gc = GUIController.instance;
                    if (!ReferenceEquals(gc, null))
                    {
                        Vector2 bl = gc.ScreenPosToUIPos(new Vector2(px.xMin, px.yMin));
                        Vector2 tr = gc.ScreenPosToUIPos(new Vector2(px.xMax, px.yMax));
                        xMin = bl.x;
                        xMax = tr.x;
                        yMinDraw = (float)Screen.height - tr.y;
                        yMaxDraw = (float)Screen.height - bl.y;
                    }
                }
                catch { }
                if (float.IsNaN(xMin) || float.IsNaN(xMax) || float.IsNaN(yMinDraw) || float.IsNaN(yMaxDraw)) return false;
                if (float.IsInfinity(xMin) || float.IsInfinity(xMax) || float.IsInfinity(yMinDraw) || float.IsInfinity(yMaxDraw)) return false;
                if (xMax - xMin < 1f || yMaxDraw - yMinDraw < 1f) return false;
                vp = new Rect(xMin, yMinDraw, xMax - xMin, yMaxDraw - yMinDraw);
                return true;
            }
            catch { return false; }
        }

        /// <summary>
        /// Re-issue spr's draw rect clipped to cam's viewport. Fully visible: full rect + full
        /// atlas tex (self-heals UVs after a clipped frame). Partially crossing: cropped rect
        /// with proportionally cropped UVs. Fully outside: hide. Rotated sprites (angle != 0)
        /// cannot be rect-clipped axis-aligned; they only hide when fully outside.
        /// </summary>
        internal static void ApplyClipToSprite(Sprite spr, Rect iconRect, Rect fullTex, float angle, Camera cam)
        {
            try
            {
                if (ReferenceEquals(spr, null)) return;
                if (spr.Hidden) return;
                if (iconRect.width < 1f || iconRect.height < 1f) return;
                Rect vp;
                if (!TryGetViewportDrawRect(cam, out vp))
                {
                    spr.UpdateDrawRect(iconRect);
                    return;
                }
                float xMin = Mathf.Max(iconRect.xMin, vp.xMin);
                float xMax = Mathf.Min(iconRect.xMax, vp.xMax);
                float yMin = Mathf.Max(iconRect.yMin, vp.yMin);
                float yMax = Mathf.Min(iconRect.yMax, vp.yMax);
                float w = xMax - xMin;
                float h = yMax - yMin;
                bool inside = (xMin - iconRect.xMin) < 0.25f && (iconRect.xMax - xMax) < 0.25f
                    && (yMin - iconRect.yMin) < 0.25f && (iconRect.yMax - yMax) < 0.25f;
                if (inside)
                {
                    if (angle != 0f) spr.UpdateDrawRect(iconRect, fullTex, angle);
                    else spr.UpdateDrawRect(iconRect, fullTex);
                    return;
                }
                if (w <= 0.5f || h <= 0.5f)
                {
                    try { spr.Hide(); } catch { }
                    return;
                }
                if (angle != 0f)
                {
                    // rotated quad: keep vanilla rect (rare/none for HUD world icons)
                    spr.UpdateDrawRect(iconRect, fullTex, angle);
                    return;
                }
                // Proportional atlas crop. Draw space y is down; texture v is bottom-up, so the
                // quad's bottom edge (larger draw y) carries the texture lower edge.
                float fx0 = Mathf.Clamp01((xMin - iconRect.xMin) / iconRect.width);
                float fx1 = Mathf.Clamp01((xMax - iconRect.xMin) / iconRect.width);
                float fBottom = Mathf.Clamp01((iconRect.yMax - yMax) / iconRect.height);
                float fTop = Mathf.Clamp01((iconRect.yMax - yMin) / iconRect.height);
                float u0 = fullTex.x + fullTex.width * fx0;
                float du = fullTex.width * (fx1 - fx0);
                float v0 = fullTex.y + fullTex.height * fBottom;
                float dv = fullTex.height * (fTop - fBottom);
                if (du < 0.0001f || dv < 0.0001f)
                {
                    try { spr.Hide(); } catch { }
                    return;
                }
                if (float.IsNaN(u0) || float.IsNaN(du) || float.IsNaN(v0) || float.IsNaN(dv)) return;
                if (float.IsInfinity(u0) || float.IsInfinity(du) || float.IsInfinity(v0) || float.IsInfinity(dv)) return;
                spr.UpdateDrawRect(new Rect(xMin, yMin, w, h), new Rect(u0, v0, du, dv));
            }
            catch
            {
                try { spr.UpdateDrawRect(iconRect); } catch { }
            }
        }
    }

    /// <summary>
    /// P1's vanilla world icons (HUD iconPool) are positioned by UIElement_WorldIconElement.TickMe
    /// using the active camera (P1's viewCamera, whose .rect the mod sets to the top/side half).
    /// Postfix re-issues the sprite clipped to that camera's viewport so markers whose target is
    /// outside P1's half (but within fade distance) no longer draw over P2's half. Runs after
    /// vanilla's UpdateDrawRect in the same tick, so the clipped rect is the one materialized by
    /// the sprite layers; next tick vanilla re-issues from scratch, so this is stateless/self-healing.
    /// </summary>
    [HarmonyPatch(typeof(UIElement_WorldIconElement), "TickMe")]
    internal static class Patch_UIElement_WorldIconElement_TickMe_ViewportMask
    {
        private static FieldInfo _mainSpriteField;
        private static FieldInfo _texCoordsField;
        private static FieldInfo _rotationAngleField;
        private static FieldInfo _spriteDrawRectField;
        private static FieldInfo _spriteDeferRectField;

        static void Postfix(UIElement_WorldIconElement __instance)
        {
            try
            {
                if (ReferenceEquals(__instance, null)) return;
                if (!CoopConfig.WorldIconViewportMask) return;
                bool isSplit = false;
                try { isSplit = PlayerRegistry.IsP2Active; } catch { isSplit = false; }
                if (!isSplit) return;

                Type et = typeof(UIElement_WorldIconElement);
                if (ReferenceEquals(_mainSpriteField, null))
                    try { _mainSpriteField = et.GetField("mainSprite", BindingFlags.NonPublic | BindingFlags.Instance); } catch { _mainSpriteField = null; }
                if (ReferenceEquals(_texCoordsField, null))
                    try { _texCoordsField = et.GetField("texCoords", BindingFlags.NonPublic | BindingFlags.Instance); } catch { _texCoordsField = null; }
                if (ReferenceEquals(_rotationAngleField, null))
                    try { _rotationAngleField = et.GetField("rotationAngle", BindingFlags.NonPublic | BindingFlags.Instance); } catch { _rotationAngleField = null; }
                if (ReferenceEquals(_spriteDrawRectField, null))
                    try { _spriteDrawRectField = typeof(Sprite).GetField("drawRect_DCache", BindingFlags.NonPublic | BindingFlags.Instance); } catch { _spriteDrawRectField = null; }
                if (ReferenceEquals(_spriteDeferRectField, null))
                    try { _spriteDeferRectField = typeof(Sprite).GetField("defer_UpdateDrawRect", BindingFlags.NonPublic | BindingFlags.Instance); } catch { _spriteDeferRectField = null; }
                if (ReferenceEquals(_mainSpriteField, null) || ReferenceEquals(_texCoordsField, null) || ReferenceEquals(_spriteDrawRectField, null)) return;

                Sprite spr = null;
                try { spr = _mainSpriteField.GetValue(__instance) as Sprite; } catch { spr = null; }
                if (ReferenceEquals(spr, null)) return;
                if (spr.Hidden) return;
                if (!ReferenceEquals(_spriteDeferRectField, null))
                {
                    int defer = 0;
                    try { defer = (int)_spriteDeferRectField.GetValue(spr); } catch { defer = 0; }
                    if (defer == 0) return;
                }
                Rect rect = new Rect(0f, 0f, 0f, 0f);
                try { rect = (Rect)_spriteDrawRectField.GetValue(spr); } catch { return; }
                Rect tex = new Rect(0f, 0f, 0f, 0f);
                try { tex = (Rect)_texCoordsField.GetValue(__instance); } catch { return; }
                float angle = 0f;
                if (!ReferenceEquals(_rotationAngleField, null))
                {
                    try { angle = (float)_rotationAngleField.GetValue(__instance); } catch { angle = 0f; }
                }
                Camera cam = null;
                try { cam = CameraController.instance.GetActiveCameraObject().camera; } catch { cam = null; }
                if (ReferenceEquals(cam, null)) return;
                WorldIconViewportMask.ApplyClipToSprite(spr, rect, tex, angle, cam);
            }
            catch { }
        }
    }
}
