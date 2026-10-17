using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using HarmonyLib;

namespace YonderMultiplayerMod.Core
{
    public class P2ToolHUDManager : MonoBehaviour
    {
        private static P2ToolHUDManager _instance;
        public static P2ToolHUDManager Instance { get { return _instance; } }

        private class ToolSet
        {
            public Rect backingRect;
            public UIElement_SlidingElement backing;
            public UIElement_HudTool mainIcon;
            public UIElement_HudTool[] subIcons = new UIElement_HudTool[7];
            public UIElement_SlidingElement chevronL;
            public UIElement_SlidingElement chevronR;
            public UIElement_InputPrompt left;
            public UIElement_InputPrompt right;
            public float timer;
            public int dir;
            public int currentIdx;
            public bool created;
        }

        private ToolSet _p1 = new ToolSet();
        private ToolSet _p2 = new ToolSet();
        private const int ToolIconNum = 7;
        private const float CommonScale = 64f;
        private const float ToolSelectTime = 1.375f;

        public static void EnsureCreated()
        {
            try
            {
                if (!ReferenceEquals(_instance, null)) return;
                GameObject go = new GameObject("P2ToolHUDManager");
                try { GameObject.DontDestroyOnLoad(go); } catch { }
                _instance = go.AddComponent<P2ToolHUDManager>();
            }
            catch { }
        }

        private Rect GetVanillaBackingRect()
        {
            try { return UIMenu_InGameHUD.GetToolBackingRect(); } catch { }
            try
            {
                float s = Helpers.aspectRatioScaler;
                if (float.IsNaN(s) || float.IsInfinity(s) || s < 0.1f) s = 1f;
                return new Rect(Helpers.safeScreenRect.x + 8f * s * 2f, Helpers.safeScreenRect.y + 8f * s * 2f, 64f * s, 64f * s);
            }
            catch { return new Rect(20f, 20f, 64f, 64f); }
        }

        private Rect GetExpectedP2Rect()
        {
            Rect baseRect = GetVanillaBackingRect();
            try
            {
                bool vertical = true;
                try { vertical = CoopConfig.SplitVertical; } catch { vertical = true; }
                if (!vertical)
                {
                    // Side-by-side (SplitVertical=false, P1 left / P2 right): same Y as P1, shift right by half screen width.
                    float halfW = 0f;
                    try { halfW = Helpers.screenRect.width * 0.5f; } catch { halfW = 0f; }
                    if (float.IsNaN(halfW) || float.IsInfinity(halfW)) halfW = 0f;
                    baseRect.x += halfW;
                    try
                    {
                        float maxX = Helpers.screenRect.xMax - baseRect.width;
                        if (!float.IsNaN(maxX) && !float.IsInfinity(maxX) && baseRect.x > maxX) baseRect.x = maxX;
                    }
                    catch { }
                }
                else
                {
                    // Stacked (SplitVertical=true, P1 top / P2 bottom layout uses full-width viewports): keep current top behaviour.
                    float halfH = 0f;
                    try { halfH = Helpers.screenRect.height * 0.5f; } catch { halfH = 540f; }
                    if (float.IsNaN(halfH) || float.IsInfinity(halfH)) halfH = 540f;
                    baseRect.y += halfH;
                }
            }
            catch { }
            return baseRect;
        }

        private bool EnsureSet(ToolSet set, bool isP1)
        {
            try
            {
                if (set.created && !ReferenceEquals(set.backing, null) && !ReferenceEquals(set.mainIcon, null)) return true;
                UIMenu_InGameHUD hud = null;
                try { hud = GameController.instance.menuInGameHUD; } catch { hud = null; }
                if (ReferenceEquals(hud, null)) return false;
                if (ReferenceEquals(SC_GUISprite.instance, null)) return false;
                MenuTemplate.FocusGroup fg = null;
                try { fg = hud.FG_Main; } catch { fg = null; }

                Rect backingRect = GetVanillaBackingRect();
                if (isP1)
                {
                    try { backingRect = GetExpectedP2Rect(); } catch { }
                }
                set.backingRect = backingRect;

                // create elements standalone (not added to MenuTemplate tick) but using FG for focus if available
                try { UIElement_SlidingElement.Create(ref set.backing, null, null, true); } catch { }
                try { UIElement_InputPrompt.Create(ref set.left, null, null, true); } catch { }
                try { UIElement_InputPrompt.Create(ref set.right, null, null, true); } catch { }
                if (ReferenceEquals(set.subIcons, null) || set.subIcons.Length != ToolIconNum) set.subIcons = new UIElement_HudTool[ToolIconNum];
                for (int i = 0; i < ToolIconNum; i++) try { UIElement_HudTool.Create(ref set.subIcons[i], null, null, true); } catch { }
                try { UIElement_HudTool.Create(ref set.mainIcon, null, null, true); } catch { }
                try { UIElement_SlidingElement.Create(ref set.chevronL, null, null, true); } catch { }
                try { UIElement_SlidingElement.Create(ref set.chevronR, null, null, true); } catch { }

                // Init like UIMenu_InGameHUD.InitTools but with our rect
                try
                {
                    Rect rect = backingRect;
                    Rect start = rect;
                    try { start.x = Helpers.screenRect.x - rect.width; start.y = Helpers.screenRect.y - rect.height; } catch { start.x -= rect.width; }
                    if (ReferenceEquals(set.backing, null)) return false;
                    set.backing.InitMe(start, rect, 0f, AtlasGUI.TC_GUI_ToolBacking);
                    try { set.backing.SetSorting(Sprite.DrawQueue.DPG1_BACKGROUND2); } catch { }
                    float num = CommonScale * Helpers.aspectRatioScaler;
                    Rect rect2 = new Rect(0f, 0f, num, num);
                    try { rect2.center = rect.center; } catch { }
                    if (!ReferenceEquals(set.mainIcon, null))
                    {
                        try { set.mainIcon.InitMe(set.backing, rect2, AtlasGUI.TC_Blank, AtlasGUI.TC_GUI_SubToolBacking); } catch { }
                        try { set.mainIcon.DisableBacking(); } catch { }
                    }
                    if (!ReferenceEquals(set.chevronL, null)) try { set.chevronL.InitMe(set.backing, rect2, AtlasGUI.TC_Blank); } catch { }
                    if (!ReferenceEquals(set.chevronR, null)) try { set.chevronR.InitMe(set.backing, rect2, AtlasGUI.TC_Blank); } catch { }
                    for (int i = 0; i < ToolIconNum; i++)
                    {
                        if (!ReferenceEquals(set.subIcons[i], null)) try { set.subIcons[i].InitMe(set.backing, rect2, AtlasGUI.TC_Blank, AtlasGUI.TC_GUI_SubToolBacking); } catch { }
                    }
                    SetToolIconPositionsForSet(set, 0f);
                    float iconW = 16f * Helpers.aspectRatioScaler;
                    Rect r3 = new Rect(0f, 0f, iconW, iconW);
                    try { r3.center = new Vector2(rect.x + r3.width * 0.5f, rect.yMax + 4f * Helpers.aspectRatioScaler); } catch { }
                    if (!ReferenceEquals(set.left, null)) try { set.left.InitMe(set.backing, r3, null, InputEventType.PLAYER_TOOLSELECTLEFT, r3.width); set.left.OnlyShowPrimary = true; } catch { }
                    try { r3.center = new Vector2(rect.xMax - r3.width * 0.5f, rect.yMax + 4f * Helpers.aspectRatioScaler); } catch { }
                    if (!ReferenceEquals(set.right, null)) try { set.right.InitMe(set.backing, r3, null, InputEventType.PLAYER_TOOLSELECTRIGHT, r3.width); set.right.OnlyShowPrimary = true; } catch { }
                    // start hidden
                    try { set.backing.TransitionOut(); } catch { }
                    try { set.mainIcon.TransitionOut(); } catch { }
                    try { set.left.TransitionOut(); } catch { }
                    try { set.right.TransitionOut(); } catch { }
                    try { set.chevronL.TransitionOut(); } catch { }
                    try { set.chevronR.TransitionOut(); } catch { }
                    for (int i = 0; i < ToolIconNum; i++) try { if (!ReferenceEquals(set.subIcons[i], null)) set.subIcons[i].TransitionOut(); } catch { }
                    set.created = true;
                    set.timer = 0f; set.dir = 0; set.currentIdx = 0;
                    return true;
                }
                catch { return false; }
            }
            catch { return false; }
        }

        private void SetToolIconPositionsForSet(ToolSet set, float scrollOffset)
        {
            try
            {
                float num = Mathf.Clamp01(set.timer * 4f);
                float num2 = Mathf.Clamp01(set.timer * 8f);
                float s = Helpers.aspectRatioScaler;
                if (float.IsNaN(s) || float.IsInfinity(s)) s = 1f;
                float num3 = CommonScale * s;
                float num4 = 0.7f;
                float num5 = num3 * 0.5f;
                Vector2 vector = new Vector2(1f, 0f) * num3 * 0.8f;
                Rect rect = new Rect(0f, 0f, num3, num3);
                Vector2 vector2 = new Vector2(set.backingRect.center.x, set.backingRect.yMax - num3 * 0.5f);
                rect.width = num3 * num4;
                rect.height = num3 * num4;
                Rect rect2 = new Rect(0f, 0f, num3 * 0.5f, num3 * 0.5f);
                Vector2 vector3 = new Vector2(set.backingRect.xMax + rect2.width * 0.5f, vector2.y);
                rect2.center = Vector2.Lerp(vector2, vector3, num2);
                try { set.chevronL.UpdateRectBasis(rect2); } catch { }
                try { set.chevronL.UpdateSpriteColor(Color.white * num); } catch { }
                vector3.x += rect2.width * 0.5f + rect.width * 0.5f;
                for (int i = 0; i < ToolIconNum; i++)
                {
                    rect.center = Vector2.Lerp(vector2, vector3 + (float)i * vector, num2);
                    try { set.subIcons[i].UpdateRectBasis(rect); } catch { }
                    try { set.subIcons[i].UpdateSpriteColor(Color.white * num); } catch { }
                }
                Vector2 vector4 = new Vector2(rect.xMax + rect2.width * 0.5f, vector2.y);
                rect2.center = Vector2.Lerp(vector2, vector4, num2);
                try { set.chevronR.UpdateRectBasis(rect2); } catch { }
                try { set.chevronR.UpdateSpriteColor(Color.white * num); } catch { }
            }
            catch { }
        }

        // Preserves the off-screen startRect across viewport moves. Setting
        // startRect == targetRect == on-screen (the old behaviour) destroys the
        // TransitionOut slide path, leaving L1/R1 + main icon stuck on-screen
        // over pause / map / inventory after the first split-mode toggle.
        private static bool IsHidden(UIElement_AnimElement elem)
        {
            try
            {
                if (ReferenceEquals(elem, null)) return true;
                try { if (elem.Equals(null)) return true; }
                catch { }
                try { return !elem.IsVisible(); }
                catch { return false; }
            }
            catch { return false; }
        }

        private static void ReanchorPreserve(UIElement_AnimElement elem, Rect newTarget)
        {
            try
            {
                if (ReferenceEquals(elem, null)) return;
                bool hidden = false;
                try { hidden = IsHidden(elem); } catch { hidden = false; }
                Rect oldTarget = newTarget;
                Rect oldStart = newTarget;
                try { oldTarget = elem.targetRect; } catch { oldTarget = newTarget; }
                try { oldStart = elem.startRect; } catch { oldStart = newTarget; }
                Vector2 delta = Vector2.zero;
                bool valid = false;
                try
                {
                    delta = oldStart.center - oldTarget.center;
                    if (!float.IsNaN(delta.x) && !float.IsNaN(delta.y) && !float.IsInfinity(delta.x) && !float.IsInfinity(delta.y) && delta.sqrMagnitude >= 1f) valid = true;
                }
                catch { valid = false; }
                Rect newStart = newTarget;
                if (valid)
                {
                    try { newStart.center = newTarget.center + delta; } catch { newStart = newTarget; }
                }
                else
                {
                    try
                    {
                        float sx = 0f;
                        float sy = 0f;
                        try { sx = Helpers.screenRect.x - newTarget.width; } catch { sx = newTarget.x - newTarget.width; }
                        try { sy = Helpers.screenRect.y - newTarget.height; } catch { sy = newTarget.y - newTarget.height; }
                        if (float.IsNaN(sx) || float.IsInfinity(sx)) sx = newTarget.x - newTarget.width;
                        if (float.IsNaN(sy) || float.IsInfinity(sy)) sy = newTarget.y - newTarget.height;
                        newStart = new Rect(sx, sy, newTarget.width, newTarget.height);
                    }
                    catch { newStart = newTarget; }
                }
                // Never snap the live rect of a fully hidden (INACTIVE) element:
                // UpdateRectBasis on a hidden prompt can resurrect it on-screen
                // (the intro/no-tools L1/R1 bug). Just move its slide path.
                if (!hidden)
                {
                    try { elem.UpdateRectBasis(newTarget); } catch { }
                }
                try { elem.startRect = newStart; } catch { }
                try { elem.targetRect = newTarget; } catch { }
            }
            catch { }
        }

        private void ReanchorBackingChildren(ToolSet set, Rect backingRect)
        {
            try
            {
                if (ReferenceEquals(set, null)) return;
                float s = 1f;
                try { s = Helpers.aspectRatioScaler; } catch { s = 1f; }
                if (float.IsNaN(s) || float.IsInfinity(s) || s < 0.1f) s = 1f;
                float num = CommonScale * s;
                Rect rect2 = new Rect(0f, 0f, num, num);
                try { rect2.center = backingRect.center; } catch { }
                try
                {
                    if (!ReferenceEquals(set.mainIcon, null))
                    {
                        try { ReanchorPreserve(set.mainIcon, rect2); } catch { }
                    }
                }
                catch { }
                float iconW = 16f * s;
                Rect r3 = new Rect(0f, 0f, iconW, iconW);
                try { r3.center = new Vector2(backingRect.x + r3.width * 0.5f, backingRect.yMax + 4f * s); } catch { }
                try
                {
                    if (!ReferenceEquals(set.left, null))
                    {
                        try { ReanchorPreserve(set.left, r3); } catch { }
                    }
                }
                catch { }
                try { r3.center = new Vector2(backingRect.xMax - r3.width * 0.5f, backingRect.yMax + 4f * s); } catch { }
                try
                {
                    if (!ReferenceEquals(set.right, null))
                    {
                        try { ReanchorPreserve(set.right, r3); } catch { }
                    }
                }
                catch { }
            }
            catch { }
        }

        // Called right after SplitVertical flips (see Plugin toggle). The per-frame
        // Update reanchor is skipped while a covering menu is open (show==false),
        // so without this the P2 rects stay stale until gameplay resumes and the
        // first L1/R1 TransitionIn slides from the old viewport. Force it now,
        // even when hidden, so hide/show keeps working across the toggle.
        public static void OnSplitModeChanged()
        {
            try
            {
                if (ReferenceEquals(_instance, null)) return;
                try { _instance.ForceReanchorForSplitToggle(); } catch { }
            }
            catch { }
        }

        private void ForceReanchorForSplitToggle()
        {
            try
            {
                Rect cur2 = GetVanillaBackingRect();
                try { cur2 = GetExpectedP2Rect(); } catch { }
                if (!ReferenceEquals(_p2.backing, null) && _p2.created)
                {
                    try { _p2.backingRect = cur2; } catch { }
                    try { ReanchorPreserve(_p2.backing, cur2); } catch { try { _p2.backing.UpdateRectBasis(cur2); _p2.backing.targetRect = cur2; } catch { } }
                    try { ReanchorBackingChildren(_p2, cur2); } catch { }
                    // Don't touch live wheel rects while fully hidden: refreshing
                    // sub-icon positions here resurrected L1/R1 at the intro.
                    bool hidden = true;
                    try { hidden = IsHidden(_p2.backing); } catch { hidden = false; }
                    if (!hidden)
                    {
                        try { SetToolIconPositionsForSet(_p2, (float)_p2.currentIdx); } catch { }
                    }
                }
                else
                {
                    try { _p2.backingRect = cur2; } catch { }
                }
            }
            catch { }
        }

        private void HideVanilla(bool hide)
        {
            try
            {
                UIMenu_InGameHUD hud = null;
                try { hud = GameController.instance.menuInGameHUD; } catch { hud = null; }
                if (ReferenceEquals(hud, null)) return;
                Type t = typeof(UIMenu_InGameHUD);
                FieldInfo fBacking = t.GetField("toolBacking", BindingFlags.NonPublic | BindingFlags.Instance);
                FieldInfo fMain = t.GetField("toolMainIcon", BindingFlags.NonPublic | BindingFlags.Instance);
                FieldInfo fSubs = t.GetField("toolSubIcons", BindingFlags.NonPublic | BindingFlags.Instance);
                FieldInfo fCL = t.GetField("toolChevronL", BindingFlags.NonPublic | BindingFlags.Instance);
                FieldInfo fCR = t.GetField("toolChevronR", BindingFlags.NonPublic | BindingFlags.Instance);
                FieldInfo fLeft = t.GetField("toolLeft", BindingFlags.NonPublic | BindingFlags.Instance);
                FieldInfo fRight = t.GetField("toolRight", BindingFlags.NonPublic | BindingFlags.Instance);
                UIElement_SlidingElement backing = null; UIElement_HudTool main = null; UIElement_HudTool[] subs = null;
                UIElement_SlidingElement cl = null, cr = null; UIElement_InputPrompt left = null, right = null;
                try { if (!ReferenceEquals(fBacking, null)) backing = fBacking.GetValue(hud) as UIElement_SlidingElement; } catch { }
                try { if (!ReferenceEquals(fMain, null)) main = fMain.GetValue(hud) as UIElement_HudTool; } catch { }
                try { if (!ReferenceEquals(fSubs, null)) subs = fSubs.GetValue(hud) as UIElement_HudTool[]; } catch { }
                try { if (!ReferenceEquals(fCL, null)) cl = fCL.GetValue(hud) as UIElement_SlidingElement; } catch { }
                try { if (!ReferenceEquals(fCR, null)) cr = fCR.GetValue(hud) as UIElement_SlidingElement; } catch { }
                try { if (!ReferenceEquals(fLeft, null)) left = fLeft.GetValue(hud) as UIElement_InputPrompt; } catch { }
                try { if (!ReferenceEquals(fRight, null)) right = fRight.GetValue(hud) as UIElement_InputPrompt; } catch { }
                if (hide)
                {
                    try { if (!ReferenceEquals(backing, null) && backing.IsVisible() && (int)backing.transitionState != 1) backing.TransitionOut(); } catch { }
                    try { if (!ReferenceEquals(main, null) && main.IsVisible() && (int)main.transitionState != 1) main.TransitionOut(); } catch { }
                    try { if (!ReferenceEquals(left, null) && left.IsVisible() && (int)left.transitionState != 1) left.TransitionOut(); } catch { }
                    try { if (!ReferenceEquals(right, null) && right.IsVisible() && (int)right.transitionState != 1) right.TransitionOut(); } catch { }
                    try { if (!ReferenceEquals(cl, null) && cl.IsVisible() && (int)cl.transitionState != 1) cl.TransitionOut(); } catch { }
                    try { if (!ReferenceEquals(cr, null) && cr.IsVisible() && (int)cr.transitionState != 1) cr.TransitionOut(); } catch { }
                    if (!ReferenceEquals(subs, null)) for (int i = 0; i < subs.Length; i++) try { if (!ReferenceEquals(subs[i], null) && subs[i].IsVisible() && (int)subs[i].transitionState != 1) subs[i].TransitionOut(); } catch { }
                }
                else
                {
                    // let vanilla UpdateToolSelectionDrawing handle transition; no force in
                }
            }
            catch { }
        }

        private void TransitionInSet(ToolSet set)
        {
            try
            {
                if (ReferenceEquals(set.backing, null) || set.backing.IsVisible()) return;
                // check transitionState via IsVisible
                try { set.backing.TransitionIn(); } catch { }
                try { set.mainIcon.TransitionIn(); } catch { }
                try { set.left.TransitionIn(); } catch { }
                try { set.right.TransitionIn(); } catch { }
                try { set.chevronL.TransitionIn(); } catch { }
                try { set.chevronR.TransitionIn(); } catch { }
                for (int i = 0; i < ToolIconNum; i++) try { if (!ReferenceEquals(set.subIcons[i], null)) set.subIcons[i].TransitionIn(); } catch { }
            }
            catch { }
        }

        private void TransitionOutSet(ToolSet set)
        {
            try
            {
                // Unconditional: never gate on backing.IsVisible(). The intro/no-tools
                // bug was backing INACTIVE while L1/R1 stayed ACTIVE, and the early
                // return meant the prompts never got TransitionOut().
                if (ReferenceEquals(set, null)) return;
                try { if (!ReferenceEquals(set.backing, null) && (int)set.backing.transitionState != 1) set.backing.TransitionOut(); } catch { }
                try { if (!ReferenceEquals(set.mainIcon, null) && (int)set.mainIcon.transitionState != 1) set.mainIcon.TransitionOut(); } catch { }
                try { if (!ReferenceEquals(set.left, null) && (int)set.left.transitionState != 1) set.left.TransitionOut(); } catch { }
                try { if (!ReferenceEquals(set.right, null) && (int)set.right.transitionState != 1) set.right.TransitionOut(); } catch { }
                try { if (!ReferenceEquals(set.chevronL, null) && (int)set.chevronL.transitionState != 1) set.chevronL.TransitionOut(); } catch { }
                try { if (!ReferenceEquals(set.chevronR, null) && (int)set.chevronR.transitionState != 1) set.chevronR.TransitionOut(); } catch { }
                for (int i = 0; i < ToolIconNum; i++) try { if (!ReferenceEquals(set.subIcons[i], null) && (int)set.subIcons[i].transitionState != 1) set.subIcons[i].TransitionOut(); } catch { }
            }
            catch { }
        }

        private void UpdateForPlayer(PlayerController pc, ToolSet set)
        {
            try
            {
                if (ReferenceEquals(pc, null) || ReferenceEquals(set.backing, null)) { try { set.timer = 0f; set.dir = 0; } catch { } TransitionOutSet(set); return; }
                List<IngredientTypes> toolList = null; List<int> toolListNum = null; int selIdx = 0;
                try { toolList = pc.toolList; } catch { toolList = null; }
                try { toolListNum = pc.toolListNum; } catch { toolListNum = null; }
                try { selIdx = pc.selectedToolIndex; } catch { selIdx = 0; }
                if (ReferenceEquals(toolList, null) || toolList.Count <= 1) { try { set.timer = 0f; set.dir = 0; } catch { } TransitionOutSet(set); return; }
                TransitionInSet(set);
                if (set.currentIdx != selIdx) { set.dir = 1; set.currentIdx = selIdx; }
                if (set.dir != 0)
                {
                    float dt = 0f;
                    try { dt = TimeController.instance.GetAppTimeDelta(); } catch { try { dt = Time.deltaTime; } catch { dt = 0.016f; } }
                    set.timer += dt * (float)set.dir;
                    if (set.timer >= ToolSelectTime) { set.dir = -1; set.timer = ToolSelectTime; }
                    else if (set.timer <= 0f) { set.dir = 0; set.timer = 0f; }
                }
                int num = selIdx;
                try { num = Helpers.WrapInt(num, 0, toolList.Count - 1); } catch { if (num < 0) num = 0; if (num >= toolList.Count) num = toolList.Count - 1; }
                SetToolIconPositionsForSet(set, (float)num);
                if (!ReferenceEquals(set.subIcons, null) && !ReferenceEquals(set.mainIcon, null))
                {
                    if (ReferenceEquals(toolList, null))
                    {
                        try { set.mainIcon.UpdateIconTexcoords(AtlasGUI.TC_Tool_Hand); set.mainIcon.SetNumItem(0); } catch { }
                        try { set.chevronL.UpdateTexcoords(AtlasGUI.TC_Blank); } catch { }
                        try { set.chevronR.UpdateTexcoords(AtlasGUI.TC_Blank); } catch { }
                    }
                    else
                    {
                        try
                        {
                            IngredientTypes t = toolList[num];
                            if (t == IngredientTypes.NONE) { set.mainIcon.UpdateIconTexcoords(AtlasGUI.TC_Tool_Hand); set.mainIcon.SetNumItem(0); }
                            else { set.mainIcon.UpdateIconTexcoords(IngredientsCollection.instance.GetTemplateFromType(t).iconRect); set.mainIcon.SetNumItem(toolListNum[num]); }
                        }
                        catch { }
                        try
                        {
                            if (toolList.Count > ToolIconNum) { set.chevronL.UpdateTexcoords(AtlasGUI.TC_GUI_ChevronLeft); set.chevronR.UpdateTexcoords(AtlasGUI.TC_GUI_ChevronRight); }
                            else { set.chevronL.UpdateTexcoords(AtlasGUI.TC_Blank); set.chevronR.UpdateTexcoords(AtlasGUI.TC_Blank); }
                        }
                        catch { }
                    }
                    int num2 = 0;
                    try { if (toolList.Count > ToolIconNum && num > ToolIconNum / 2) { num2 = num - ToolIconNum / 2; num2 = Mathf.Min(num2, toolList.Count - ToolIconNum); } } catch { num2 = 0; }
                    for (int i = 0; i < ToolIconNum; i++)
                    {
                        try
                        {
                            if (ReferenceEquals(set.subIcons[i], null)) continue;
                            int idx = i + num2;
                            if (ReferenceEquals(toolList, null) || toolList.Count <= idx) { set.subIcons[i].UpdateIconTexcoords(AtlasGUI.TC_Blank); set.subIcons[i].UpdateBackingTexcoords(AtlasGUI.TC_Blank); set.subIcons[i].SetNumItem(0); }
                            else
                            {
                                IngredientTypes tt = toolList[idx];
                                if (tt == IngredientTypes.NONE) { set.subIcons[i].UpdateIconTexcoords(AtlasGUI.TC_Tool_Hand); set.subIcons[i].SetNumItem(0); }
                                else { set.subIcons[i].UpdateIconTexcoords(IngredientsCollection.instance.GetTemplateFromType(tt).iconRect); set.subIcons[i].SetNumItem(toolListNum[idx]); }
                                set.subIcons[i].SetSelected(idx == num);
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }
        }

        private void TickSet(ToolSet set)
        {
            try { if (!ReferenceEquals(set.backing, null)) set.backing.TickMe(); } catch { }
            try { if (!ReferenceEquals(set.mainIcon, null)) set.mainIcon.TickMe(); } catch { }
            try { if (!ReferenceEquals(set.left, null)) set.left.TickMe(); } catch { }
            try { if (!ReferenceEquals(set.right, null)) set.right.TickMe(); } catch { }
            try { if (!ReferenceEquals(set.chevronL, null)) set.chevronL.TickMe(); } catch { }
            try { if (!ReferenceEquals(set.chevronR, null)) set.chevronR.TickMe(); } catch { }
            if (!ReferenceEquals(set.subIcons, null)) for (int i = 0; i < set.subIcons.Length; i++) try { if (!ReferenceEquals(set.subIcons[i], null)) set.subIcons[i].TickMe(); } catch { }
        }

        private void Update()
        {
            try
            {
                try { P2ToolSync.Tick(); } catch { }
                bool isSplit = false;
                try { isSplit = PlayerRegistry.IsP2Active && !SplitScreen.IsCinematicNow(); } catch { isSplit = false; }
                // Split-clone UI belongs to no menu, so no menu ever hides it: without an
                // explicit gate it renders on top of map / pause / inventory / main menu.
                // Hide fully outside pure gameplay; always tick so TransitionOut can
                // complete (IsVisible is state != INACTIVE, skipping TickMe freezes the
                // elements mid-transition, visibly stuck over the next menu forever).
                bool show = false;
                try { show = isSplit && SplitHUDGate.ShouldShowSplitHUD(); } catch { show = false; }
                if (!show)
                {
                    if (!isSplit)
                    {
                        HideVanilla(false);
                    }
                    try { TransitionOutSet(_p1); } catch { }
                    try { TransitionOutSet(_p2); } catch { }
                    try { TickSet(_p1); } catch { }
                    try { TickSet(_p2); } catch { }
                    return;
                }
                // split: hide vanilla, ensure clones
                HideVanilla(true);
                bool ok1 = false, ok2 = false;
                try { ok1 = EnsureSet(_p1, false); } catch { ok1 = false; }
                try { ok2 = EnsureSet(_p2, true); } catch { ok2 = false; }
                // update rect if screen changed (aspect res) — P1 bottom, P2 top
                try
                {
                    Rect cur1 = GetVanillaBackingRect();
                    Rect cur2 = GetVanillaBackingRect();
                    try { cur2 = GetExpectedP2Rect(); } catch { }
                    if (ok1 && (Math.Abs(_p1.backingRect.x - cur1.x) > 1f || Math.Abs(_p1.backingRect.y - cur1.y) > 1f))
                    {
                        _p1.backingRect = cur1;
                        try { ReanchorPreserve(_p1.backing, cur1); } catch { }
                        // re-init positions will be set in UpdateForPlayer
                    }
                    if (ok2 && (Math.Abs(_p2.backingRect.x - cur2.x) > 1f || Math.Abs(_p2.backingRect.y - cur2.y) > 1f))
                    {
                        _p2.backingRect = cur2;
                        // Preserve off-screen startRect for TransitionOut slide: never overwrite with on-screen cur2,
                        // otherwise TransitionOut animates target->start = nowhere and sprite stays on-screen over menus.
                        // ReanchorPreserve skips UpdateRectBasis on fully hidden elements so a
                        // reanchor can never resurrect intro/no-tools L1/R1.
                        try { ReanchorPreserve(_p2.backing, cur2); } catch { try { if (!ReferenceEquals(_p2.backing, null)) _p2.backing.targetRect = cur2; } catch { } }
                        try { ReanchorBackingChildren(_p2, cur2); } catch { }
                    }
                }
                catch { }
                PlayerController p1 = null, p2 = null;
                try { p1 = PlayerRegistry.P1; } catch { p1 = null; }
                try { p2 = PlayerRegistry.P2; } catch { p2 = null; }
                try { if (ok1) UpdateForPlayer(p1, _p1); else if (_p1.created) TransitionOutSet(_p1); } catch { }
                try { if (ok2) UpdateForPlayer(p2, _p2); else if (_p2.created) TransitionOutSet(_p2); } catch { }
                try { TickSet(_p1); } catch { }
                try { TickSet(_p2); } catch { }
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(UIMenu_InGameHUD), "UpdateToolSelectionDrawing")]
    internal static class Patch_UIMenuInGameHUD_UpdateToolSelectionDrawing_Split
    {
        static bool Prefix()
        {
            try
            {
                bool isSplit = false;
                try { isSplit = PlayerRegistry.IsP2Active && !SplitScreen.IsCinematicNow(); } catch { isSplit = false; }
                if (isSplit) return false;
                return true;
            }
            catch { return true; }
        }
    }
}
