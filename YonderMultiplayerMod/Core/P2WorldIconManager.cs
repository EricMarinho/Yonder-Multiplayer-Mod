using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using HarmonyLib;

namespace YonderMultiplayerMod.Core
{
    // Raw Sprite pool for P2 - no MenuTemplate, no TickMe, fixes BOOOOM + NRE + UI vanish when P2 looks
    // P1 stays vanilla iconPool[24], P2 prompts + world markers (!) via Sprite.Create(SC_GUISprite) + UpdateDrawRect with P2 cam
    public class P2WorldIconManager : MonoBehaviour
    {
        private static P2WorldIconManager _instance;
        private Sprite _p2PromptSprite;
        private Sprite _p2PlayerSprite;
        private UIMenu_InGameHUD.WorldIconType _p2PromptType = UIMenu_InGameHUD.WorldIconType.NONE;
        private UIMenu_InGameHUD.WorldIconType _p2PlayerType = UIMenu_InGameHUD.WorldIconType.NONE;
        private GameObject _p2PromptGO;
        private GameObject _p2PlayerGO;
        private Vector2 _promptOffset = Vector2.zero;
        private Dictionary<GameObject, Sprite> _worldMarkerSprites = new Dictionary<GameObject, Sprite>();
        private Dictionary<GameObject, UIMenu_InGameHUD.WorldIconType> _worldMarkerTypes = new Dictionary<GameObject, UIMenu_InGameHUD.WorldIconType>();
        private List<GameObject> _worldMarkerToRemove = new List<GameObject>();
        private FieldInfo _usedPoolField;
        // Per-player context tips - clones for P1 top (300) and P2 bottom (840) simultaneous
        private UIElement_InputPrompt _p1ContextTip;
        private UIElement_InputPrompt _p1ContextTipAlt;
        private UIElement_InputPrompt _p2ContextTip;
        private UIElement_InputPrompt _p2ContextTipAlt;
        private UIMenu_InGameHUD.EContextTipType _p1ContextType = UIMenu_InGameHUD.EContextTipType.NONE;
        private UIMenu_InGameHUD.EContextTipType _p1ContextAltType = UIMenu_InGameHUD.EContextTipType.NONE;
        private string _p1ContextText = null;
        private string _p1ContextAltText = null;
        private UIMenu_InGameHUD.EContextTipType _p2ContextType = UIMenu_InGameHUD.EContextTipType.NONE;
        private UIMenu_InGameHUD.EContextTipType _p2ContextAltType = UIMenu_InGameHUD.EContextTipType.NONE;
        private string _p2ContextText = null;
        private string _p2ContextAltText = null;
        private static PlayerController _currentInteractionPlayer = null;
        private FieldInfo _hudContextTipField;
        private FieldInfo _hudContextTipAltField;
        private bool _p1ContextRepositioned = false;
        private Rect _p1ContextOrigRect;
        private Rect _p1ContextAltOrigRect;
        private Rect _p1TipRect15;
        private Rect _p1TipRect16;
        private Rect _p2TipRect15;
        private Rect _p2TipRect16;
        private bool _tipRectsInit = false;
        // Screen-space smoothing for world-projected P2 sprites: same anchor-bob
        // + desync judder as the gain popup. Keyed by sprite; dropped with it.
        private const float IconSmoothRate = 15f;
        private const float IconSnapDistSqr = 160000f;
        private Dictionary<Sprite, Vector2> _smCenters;

        private void GetExpectedContextTipRects(bool isP1, out Rect rect15, out Rect rect16)
        {
            float num11 = 20f;
            try { num11 = 20f * Helpers.aspectRatioScaler; } catch { num11 = 20f; }
            if (float.IsNaN(num11) || float.IsInfinity(num11) || num11 < 4f) num11 = 20f;
            float s = 1f;
            try { s = Helpers.aspectRatioScaler; } catch { s = 1f; }
            if (float.IsNaN(s) || float.IsInfinity(s) || s < 0.1f) s = 1f;
            rect15 = new Rect(0f, 0f, num11 * 64f, num11);
            rect16 = rect15;
            try
            {
                bool vertical = true;
                try { vertical = CoopConfig.SplitVertical; } catch { vertical = true; }
                float scrX = 0f;
                float scrW = 1280f;
                float scrYMax = 720f;
                float scrH = 720f;
                try { scrX = Helpers.screenRect.x; scrW = Helpers.screenRect.width; scrYMax = Helpers.screenRect.yMax; scrH = Helpers.screenRect.height; } catch { }
                if (float.IsNaN(scrW) || float.IsInfinity(scrW) || scrW < 100f) scrW = 1280f;
                if (float.IsNaN(scrH) || float.IsInfinity(scrH) || scrH < 100f) scrH = 720f;
                if (float.IsNaN(scrYMax) || float.IsInfinity(scrYMax)) scrYMax = scrH;
                if (float.IsNaN(scrX) || float.IsInfinity(scrX)) scrX = 0f;
                if (!vertical)
                {
                    float cx = scrX + scrW * (isP1 ? 0.25f : 0.75f);
                    float y = scrYMax - scrH / 4.5f;
                    rect15.center = new Vector2(cx, rect15.center.y);
                    rect15.y = y;
                    rect16 = rect15;
                    rect16.width = 0f;
                    try { rect16.center = rect15.center; } catch { }
                    try { rect16.y -= rect15.height * 2f; } catch { }
                    try { rect15.y -= rect15.height + 4f * s * 2f; } catch { }
                }
                else
                {
                    float halfH = scrH * 0.5f;
                    if (float.IsNaN(halfH) || float.IsInfinity(halfH)) halfH = 540f;
                    float cx = scrX + scrW * 0.5f;
                    float cyShift = isP1 ? halfH * 0.5f : 0f;
                    float yOff = isP1 ? halfH : 0f;
                    try
                    {
                        float baseCy = Helpers.screenRect.center.y - cyShift;
                        if (float.IsNaN(baseCy) || float.IsInfinity(baseCy)) baseCy = scrYMax - scrH * 0.5f - cyShift;
                        rect15.center = new Vector2(cx, baseCy);
                    }
                    catch { rect15.center = new Vector2(cx, rect15.center.y); }
                    try
                    {
                        float extra = 72f * s;
                        if (float.IsNaN(extra) || float.IsInfinity(extra)) extra = 24f;
                        rect15.y = scrYMax - scrH / 4.5f - yOff + extra;
                        float maxY = scrYMax - rect15.height - 4f * s;
                        if (!float.IsNaN(maxY) && !float.IsInfinity(maxY) && rect15.y > maxY) rect15.y = maxY;
                    }
                    catch { }
                    rect16 = rect15;
                    rect16.width = 0f;
                    try { rect16.center = rect15.center; } catch { }
                    try { rect16.y -= rect15.height * 2f; } catch { }
                    try { rect15.y -= rect15.height + 4f * s * 2f; } catch { }
                }
            }
            catch
            {
                try { rect15 = new Rect(0f, 0f, 200f, 20f); rect16 = rect15; } catch { }
            }
        }

        private void ReanchorContextTips()
        {
            try
            {
                Rect eP1_15;
                Rect eP1_16;
                Rect eP2_15;
                Rect eP2_16;
                try { GetExpectedContextTipRects(true, out eP1_15, out eP1_16); } catch { return; }
                try { GetExpectedContextTipRects(false, out eP2_15, out eP2_16); } catch { return; }
                // Derive alt (Y / hire) rects below primary (X) — Y below ensures hire prompt does not overlap interact prompt
                Rect eP1_15Alt = eP1_15;
                Rect eP1_16Alt = eP1_16;
                Rect eP2_15Alt = eP2_15;
                Rect eP2_16Alt = eP2_16;
                try
                {
                    float s = 1f;
                    try { s = Helpers.aspectRatioScaler; } catch { s = 1f; }
                    if (float.IsNaN(s) || float.IsInfinity(s) || s < 0.1f) s = 1f;
                    try { eP1_15Alt.y = eP1_15.y + eP1_15.height + 4f * s * 4f; } catch { }
                    try { eP1_16Alt.y = eP1_16.y + eP1_15.height * 4f; } catch { }
                    try { eP2_15Alt.y = eP2_15.y + eP2_15.height + 4f * s * 4f; } catch { }
                    try { eP2_16Alt.y = eP2_16.y + eP2_15.height * 4f; } catch { }
                }
                catch { }
                bool need1 = false;
                bool need2 = false;
                try
                {
                    if (!_tipRectsInit) { need1 = true; need2 = true; }
                    else
                    {
                        if (Math.Abs(_p1TipRect15.x - eP1_15.x) > 1f || Math.Abs(_p1TipRect15.y - eP1_15.y) > 1f) need1 = true;
                        if (Math.Abs(_p2TipRect15.x - eP2_15.x) > 1f || Math.Abs(_p2TipRect15.y - eP2_15.y) > 1f) need2 = true;
                    }
                }
                catch { need1 = true; need2 = true; }
                if (need1)
                {
                    try
                    {
                        if (!ReferenceEquals(_p1ContextTip, null)) { try { _p1ContextTip.UpdateRectBasis(eP1_15); } catch { } try { _p1ContextTip.startRect = eP1_16; } catch { } try { _p1ContextTip.targetRect = eP1_15; } catch { } }
                    }
                    catch { }
                    try
                    {
                        if (!ReferenceEquals(_p1ContextTipAlt, null)) { try { _p1ContextTipAlt.UpdateRectBasis(eP1_15Alt); } catch { } try { _p1ContextTipAlt.startRect = eP1_16Alt; } catch { } try { _p1ContextTipAlt.targetRect = eP1_15Alt; } catch { } }
                    }
                    catch { }
                    try { _p1TipRect15 = eP1_15; _p1TipRect16 = eP1_16; } catch { }
                }
                if (need2)
                {
                    try
                    {
                        if (!ReferenceEquals(_p2ContextTip, null)) { try { _p2ContextTip.UpdateRectBasis(eP2_15); } catch { } try { _p2ContextTip.startRect = eP2_16; } catch { } try { _p2ContextTip.targetRect = eP2_15; } catch { } }
                    }
                    catch { }
                    try
                    {
                        if (!ReferenceEquals(_p2ContextTipAlt, null)) { try { _p2ContextTipAlt.UpdateRectBasis(eP2_15Alt); } catch { } try { _p2ContextTipAlt.startRect = eP2_16Alt; } catch { } try { _p2ContextTipAlt.targetRect = eP2_15Alt; } catch { } }
                    }
                    catch { }
                    try { _p2TipRect15 = eP2_15; _p2TipRect16 = eP2_16; } catch { }
                }
                try { _tipRectsInit = true; } catch { }
            }
            catch { }
        }

        public static void EnsureCreated()
        {
            try
            {
                if (!ReferenceEquals(_instance, null)) return;
                GameObject go = new GameObject("P2WorldIconManager");
                try { GameObject.DontDestroyOnLoad(go); } catch { }
                _instance = go.AddComponent<P2WorldIconManager>();
            }
            catch { }
        }

        public static P2WorldIconManager Instance { get { return _instance; } }

        // Called right after SplitVertical flips. World-projected sprites smooth
        // their screen centers (SmoothIconCenter) and context tips cache their
        // viewport rects (_tipRectsInit). Without a reset the first prompt after
        // the toggle slides from the old half-viewport and tips reuse stale
        // rects when the toggle happens under a covering menu (Update early-outs
        // while !show). Snap immediately, even when hidden.
        public static void OnSplitModeChanged()
        {
            try
            {
                if (ReferenceEquals(_instance, null)) return;
                try { if (!ReferenceEquals(_instance._smCenters, null)) _instance._smCenters.Clear(); } catch { }
                try { _instance._tipRectsInit = false; } catch { }
                try { _instance._promptOffset = new Vector2(46f * Helpers.aspectRatioScaler, -64f * Helpers.aspectRatioScaler); } catch { }
                try { _instance.ReanchorContextTips(); } catch { }
            }
            catch { }
        }

        private void Awake()
        {
            try { _promptOffset = new Vector2(46f * Helpers.aspectRatioScaler, -64f * Helpers.aspectRatioScaler); } catch { _promptOffset = Vector2.zero; }
        }

        private bool EnsureP2Sprites()
        {
            try
            {
                if (ReferenceEquals(SC_GUISprite.instance, null)) return false;
                float w = 92f * Helpers.aspectRatioScaler; float h = 92f * Helpers.aspectRatioScaler;
                if (w < 4f) w = 32f; if (h < 4f) h = 32f; if (w > 500f) w = 92f; if (h > 500f) h = 92f;
                Rect dummy = new Rect(0f, 0f, w, h);
                if (ReferenceEquals(_p2PromptSprite, null))
                {
                    try { _p2PromptSprite = Sprite.Create(SC_GUISprite.instance, null, dummy, AtlasGUI.TC_GUI_Icon_ThoughtPickup, Sprite.DrawQueue.DPG1_CONTENT2); } catch { _p2PromptSprite = null; }
                    try { if (!ReferenceEquals(_p2PromptSprite, null)) _p2PromptSprite.Hide(); } catch { }
                }
                if (ReferenceEquals(_p2PlayerSprite, null))
                {
                    try { _p2PlayerSprite = Sprite.Create(SC_GUISprite.instance, null, dummy, AtlasGUI.TC_GUI_Icon_ThoughtPickup, Sprite.DrawQueue.DPG1_CONTENT2); } catch { _p2PlayerSprite = null; }
                    try { if (!ReferenceEquals(_p2PlayerSprite, null)) _p2PlayerSprite.Hide(); } catch { }
                }
                return !ReferenceEquals(_p2PromptSprite, null) && !ReferenceEquals(_p2PlayerSprite, null);
            }
            catch { return false; }
        }

        private Rect GetTexForType(UIMenu_InGameHUD.WorldIconType type)
        {
            try
            {
                switch (type)
                {
                    case UIMenu_InGameHUD.WorldIconType.QUESTCOMPLETE: return AtlasGUI.TC_GUI_Icon_QuestComplete;
                    case UIMenu_InGameHUD.WorldIconType.QUESTOFFER: return AtlasGUI.TC_GUI_Icon_QuestOffer;
                    case UIMenu_InGameHUD.WorldIconType.TRADEOFFER: return AtlasGUI.TC_GUI_Icon_TradeOffer;
                    case UIMenu_InGameHUD.WorldIconType.UPCYCLEOFFER: return AtlasGUI.TC_GUI_Icon_UpcycleOffer;
                    case UIMenu_InGameHUD.WorldIconType.PLAYERTHOUGHT_WAIT: return AtlasGUI.TC_GUI_Icon_ThoughtWait;
                    case UIMenu_InGameHUD.WorldIconType.PLAYERTHOUGHT_FISHONHOOK: return AtlasGUI.TC_GUI_Icon_ThoughtFishOnHook;
                    case UIMenu_InGameHUD.WorldIconType.PROMPT_FISH: return AtlasGUI.TC_GUI_Icon_ThoughtFishingTool;
                    case UIMenu_InGameHUD.WorldIconType.PROMPT_AXE: return AtlasGUI.TC_GUI_Icon_ThoughtAxeTool;
                    case UIMenu_InGameHUD.WorldIconType.PROMPT_SICKLE: return AtlasGUI.TC_GUI_Icon_ThoughtSickleTool;
                    case UIMenu_InGameHUD.WorldIconType.PROMPT_SPEAK: return AtlasGUI.TC_GUI_Icon_ThoughtSpeak;
                    case UIMenu_InGameHUD.WorldIconType.PROMPT_PICKUP: return AtlasGUI.TC_GUI_Icon_ThoughtPickup;
                    case UIMenu_InGameHUD.WorldIconType.PROMPT_GIVE: return AtlasGUI.TC_GUI_Icon_ThoughtGive;
                    case UIMenu_InGameHUD.WorldIconType.PROMPT_LOOK: return AtlasGUI.TC_GUI_Icon_ThoughtLook;
                    case UIMenu_InGameHUD.WorldIconType.PROMPT_PICKAXE: return AtlasGUI.TC_GUI_Icon_ThoughtPickaxeTool;
                    case UIMenu_InGameHUD.WorldIconType.PROMPT_MALLET: return AtlasGUI.TC_GUI_Icon_ThoughtMalletTool;
                    case UIMenu_InGameHUD.WorldIconType.PROMPT_PLANTSEED: return AtlasGUI.TC_GUI_Icon_PlantSeed;
                    default: return AtlasGUI.TC_GUI_Icon_ThoughtPickup;
                }
            }
            catch { return AtlasGUI.TC_GUI_Icon_ThoughtPickup; }
        }

        private bool IsWorldMarkerType(UIMenu_InGameHUD.WorldIconType t)
        {
            try
            {
                if (t == UIMenu_InGameHUD.WorldIconType.QUESTOFFER) return true;
                if (t == UIMenu_InGameHUD.WorldIconType.QUESTCOMPLETE) return true;
                if (t == UIMenu_InGameHUD.WorldIconType.TRADEOFFER) return true;
                if (t == UIMenu_InGameHUD.WorldIconType.UPCYCLEOFFER) return true;
                return false;
            }
            catch { return false; }
        }

        private bool EnsureP2ContextTips()
        {
            try
            {
                if (!ReferenceEquals(_p2ContextTip, null) && !ReferenceEquals(_p2ContextTipAlt, null)) return true;
                UIMenu_InGameHUD hud = null;
                try { hud = GameController.instance.menuInGameHUD; } catch { hud = null; }
                if (ReferenceEquals(hud, null)) return false;
                if (ReferenceEquals(SC_GUISprite.instance, null)) return false;
                if (ReferenceEquals(DynamicTextController.instance, null)) return false;
                // create standalone InputPrompts not added to MenuTemplate tick - we manage rect manually per split mode
                float num11 = 20f * Helpers.aspectRatioScaler;
                Rect rect15 = new Rect(0f, 0f, num11 * 64f, num11);
                Rect rect16 = rect15;
                try { GetExpectedContextTipRects(false, out rect15, out rect16); } catch { }
                try { num11 = 20f * Helpers.aspectRatioScaler; } catch { }
                // Primary (X) at base, Alt (Y / hire) below it
                if (ReferenceEquals(_p2ContextTip, null))
                {
                    try
                    {
                        UIElement_InputPrompt.Create(ref _p2ContextTip, null, null, true);
                        if (!ReferenceEquals(_p2ContextTip, null))
                        {
                            TextContainer tc4 = new TextContainer(StringLibrary.SYS_EMPTY, 0, num11, TextAnchor.MiddleCenter, false, Sprite.DrawQueue.DPG1_TEXT);
                            _p2ContextTip.InitMe(rect16, rect15, 0f, tc4, InputEventType.NONE, 32f * Helpers.aspectRatioScaler);
                            _p2ContextTip.SetAnimationType(UIAnimationType.INSTANT);
                            _p2ContextTip.TransitionOut();
                        }
                    }
                    catch { _p2ContextTip = null; }
                }
                // shift for alt tip below primary (Y below X)
                Rect alt15 = rect15;
                Rect alt16 = rect16;
                try { float s = Helpers.aspectRatioScaler; alt15.y += alt15.height + 4f * s * 4f; alt16.y += alt15.height * 4f; } catch { try { alt15.y += alt15.height + 4f * 1f * 4f; alt16.y += alt15.height * 4f; } catch { } }
                if (ReferenceEquals(_p2ContextTipAlt, null))
                {
                    try
                    {
                        UIElement_InputPrompt.Create(ref _p2ContextTipAlt, null, null, true);
                        if (!ReferenceEquals(_p2ContextTipAlt, null))
                        {
                            TextContainer tc3 = new TextContainer(StringLibrary.SYS_EMPTY, 0, num11, TextAnchor.UpperCenter, false, Sprite.DrawQueue.DPG1_TEXT);
                            _p2ContextTipAlt.InitMe(alt16, alt15, 0f, tc3, InputEventType.NONE, 32f * Helpers.aspectRatioScaler);
                            _p2ContextTipAlt.SetAnimationType(UIAnimationType.INSTANT);
                            _p2ContextTipAlt.TransitionOut();
                        }
                    }
                    catch { _p2ContextTipAlt = null; }
                }
                return !ReferenceEquals(_p2ContextTip, null) && !ReferenceEquals(_p2ContextTipAlt, null);
            }
            catch { return false; }
        }

        private bool EnsureP1ContextTips()
        {
            try
            {
                if (!ReferenceEquals(_p1ContextTip, null) && !ReferenceEquals(_p1ContextTipAlt, null)) return true;
                UIMenu_InGameHUD hud = null;
                try { hud = GameController.instance.menuInGameHUD; } catch { hud = null; }
                if (ReferenceEquals(hud, null)) return false;
                if (ReferenceEquals(SC_GUISprite.instance, null)) return false;
                if (ReferenceEquals(DynamicTextController.instance, null)) return false;
                float num11 = 20f * Helpers.aspectRatioScaler;
                Rect rect15 = new Rect(0f, 0f, num11 * 64f, num11);
                Rect rect16 = rect15;
                try { GetExpectedContextTipRects(true, out rect15, out rect16); } catch { }
                // Primary (X) at base, Alt (Y / hire) below it
                if (ReferenceEquals(_p1ContextTip, null))
                {
                    try
                    {
                        UIElement_InputPrompt.Create(ref _p1ContextTip, null, null, true);
                        if (!ReferenceEquals(_p1ContextTip, null))
                        {
                            TextContainer tc4 = new TextContainer(StringLibrary.SYS_EMPTY, 0, num11, TextAnchor.MiddleCenter, false, Sprite.DrawQueue.DPG1_TEXT);
                            _p1ContextTip.InitMe(rect16, rect15, 0f, tc4, InputEventType.NONE, 32f * Helpers.aspectRatioScaler);
                            _p1ContextTip.SetAnimationType(UIAnimationType.INSTANT);
                            _p1ContextTip.TransitionOut();
                        }
                    }
                    catch { _p1ContextTip = null; }
                }
                Rect alt15 = rect15;
                Rect alt16 = rect16;
                try { float s = Helpers.aspectRatioScaler; alt15.y += alt15.height + 4f * s * 4f; alt16.y += alt15.height * 4f; } catch { try { alt15.y += alt15.height + 4f * 1f * 4f; alt16.y += alt15.height * 4f; } catch { } }
                if (ReferenceEquals(_p1ContextTipAlt, null))
                {
                    try
                    {
                        UIElement_InputPrompt.Create(ref _p1ContextTipAlt, null, null, true);
                        if (!ReferenceEquals(_p1ContextTipAlt, null))
                        {
                            TextContainer tc3 = new TextContainer(StringLibrary.SYS_EMPTY, 0, num11, TextAnchor.UpperCenter, false, Sprite.DrawQueue.DPG1_TEXT);
                            _p1ContextTipAlt.InitMe(alt16, alt15, 0f, tc3, InputEventType.NONE, 32f * Helpers.aspectRatioScaler);
                            _p1ContextTipAlt.SetAnimationType(UIAnimationType.INSTANT);
                            _p1ContextTipAlt.TransitionOut();
                        }
                    }
                    catch { _p1ContextTipAlt = null; }
                }
                return !ReferenceEquals(_p1ContextTip, null) && !ReferenceEquals(_p1ContextTipAlt, null);
            }
            catch { return false; }
        }

        public void SetP1ContextTip(UIMenu_InGameHUD.EContextTipType type, UIMenu_InGameHUD.EContextTipType altType, string text, string altText)
        {
            try
            {
                _p1ContextType = type; _p1ContextAltType = altType; _p1ContextText = text; _p1ContextAltText = altText;
                if (!EnsureP1ContextTips()) return;
                UpdateP2ContextTipDrawing(_p1ContextTip, type, text);
                UpdateP2ContextTipDrawing(_p1ContextTipAlt, altType, altText);
            }
            catch { }
        }

        public void SetP2ContextTip(UIMenu_InGameHUD.EContextTipType type, UIMenu_InGameHUD.EContextTipType altType, string text, string altText)
        {
            try
            {
                _p2ContextType = type;
                _p2ContextAltType = altType;
                _p2ContextText = text;
                _p2ContextAltText = altText;
                if (!EnsureP2ContextTips()) return;
                // update drawing for P2 tips at bottom half (vanilla rect already bottom half)
                UpdateP2ContextTipDrawing(_p2ContextTip, type, text);
                UpdateP2ContextTipDrawing(_p2ContextTipAlt, altType, altText);
            }
            catch { }
        }

        private void UpdateP2ContextTipDrawing(UIElement_InputPrompt prompt, UIMenu_InGameHUD.EContextTipType tipType, string text)
        {
            try
            {
                if (ReferenceEquals(prompt, null)) return;
                bool flag = false;
                switch (tipType)
                {
                    case UIMenu_InGameHUD.EContextTipType.NONE:
                        if (prompt.transitionState == GUITransitional.TransitionStates.ACTIVE || prompt.transitionState == GUITransitional.TransitionStates.TRANSITION_IN) prompt.TransitionOut();
                        break;
                    case UIMenu_InGameHUD.EContextTipType.INTERACT:
                        prompt.UpdateInputAction(InputEventType.PLAYER_INTERACT); prompt.UpdateString(string.IsNullOrEmpty(text) ? GetDefaultContextText(tipType) : text); flag = true; break;
                    case UIMenu_InGameHUD.EContextTipType.INTERACT_ALTERNATIVE:
                        prompt.UpdateInputAction(InputEventType.PLAYER_INTERACT_ALTERNATIVE); prompt.UpdateString(string.IsNullOrEmpty(text) ? GetDefaultContextText(tipType) : text); flag = true; break;
                    case UIMenu_InGameHUD.EContextTipType.FISHING_CANCEL:
                        prompt.UpdateInputAction(InputController.instance.GetCancelEventType()); prompt.UpdateString(string.IsNullOrEmpty(text) ? GetDefaultContextText(tipType) : text); flag = true; break;
                    case UIMenu_InGameHUD.EContextTipType.FISHING_MOVEBOBBER:
                        prompt.UpdateInputAction(InputEventType.MENU_MOVEX_LSTICK); prompt.UpdateString(string.IsNullOrEmpty(text) ? GetDefaultContextText(tipType) : text); flag = true; break;
                    case UIMenu_InGameHUD.EContextTipType.FISHING_REELIN:
                        prompt.UpdateInputAction(InputEventType.MENU_MOVEX_LSTICK); prompt.UpdateString(string.IsNullOrEmpty(text) ? GetDefaultContextText(tipType) : text); flag = true; break;
                    case UIMenu_InGameHUD.EContextTipType.COMPASS_CLOSE:
                        prompt.UpdateInputAction(InputController.instance.GetCancelEventType()); prompt.UpdateString(string.IsNullOrEmpty(text) ? GetDefaultContextText(tipType) : text); flag = true; break;
                    case UIMenu_InGameHUD.EContextTipType.SELECT_QUEST:
                        prompt.UpdateInputAction(InputController.instance.GetAcceptEventType()); prompt.UpdateString(string.IsNullOrEmpty(text) ? GetDefaultContextText(tipType) : text); flag = true; break;
                    default: prompt.UpdateString(string.IsNullOrEmpty(text) ? "" : text); flag = !string.IsNullOrEmpty(text); break;
                }
                if (flag) prompt.TransitionIn();
            }
            catch { }
        }

        private string GetDefaultContextText(UIMenu_InGameHUD.EContextTipType t)
        {
            try
            {
                UIMenu_InGameHUD hud = null;
                try { hud = GameController.instance.menuInGameHUD; } catch { hud = null; }
                if (ReferenceEquals(hud, null)) return "";
                // reflect GetDefaultText private
                MethodInfo mi = typeof(UIMenu_InGameHUD).GetMethod("GetDefaultText", BindingFlags.NonPublic | BindingFlags.Instance);
                if (ReferenceEquals(mi, null)) return "";
                object r = mi.Invoke(hud, new object[] { t });
                return r as string ?? "";
            }
            catch { return ""; }
        }

        public static void SetCurrentInteractionPlayer(PlayerController pc)
        {
            try { _currentInteractionPlayer = pc; } catch { }
        }
        public static PlayerController GetCurrentInteractionPlayer()
        {
            try { return _currentInteractionPlayer; } catch { return null; }
        }

        private void RepositionP1ContextForSplit(bool isSplit)
        {
            try
            {
                if (isSplit)
                {
                    try
                    {
                        UIMenu_InGameHUD h = null; try { h = GameController.instance.menuInGameHUD; } catch { h = null; }
                        if (!ReferenceEquals(h, null))
                        {
                            FieldInfo f1 = typeof(UIMenu_InGameHUD).GetField("contextTipText", BindingFlags.NonPublic | BindingFlags.Instance);
                            FieldInfo f2 = typeof(UIMenu_InGameHUD).GetField("contextTipTextAlternative", BindingFlags.NonPublic | BindingFlags.Instance);
                            UIElement_InputPrompt t1 = null; UIElement_InputPrompt t2 = null;
                            try { if (!ReferenceEquals(f1, null)) t1 = f1.GetValue(h) as UIElement_InputPrompt; } catch { }
                            try { if (!ReferenceEquals(f2, null)) t2 = f2.GetValue(h) as UIElement_InputPrompt; } catch { }
                            try { if (!ReferenceEquals(t1, null) && t1.IsVisible()) t1.TransitionOut(); } catch { }
                            try { if (!ReferenceEquals(t2, null) && t2.IsVisible()) t2.TransitionOut(); } catch { }
                        }
                    }
                    catch { }
                    return;
                }
                UIMenu_InGameHUD hud = null;
                try { hud = GameController.instance.menuInGameHUD; } catch { hud = null; }
                if (ReferenceEquals(hud, null)) return;
                if (ReferenceEquals(_hudContextTipField, null))
                    _hudContextTipField = typeof(UIMenu_InGameHUD).GetField("contextTipText", BindingFlags.NonPublic | BindingFlags.Instance);
                if (ReferenceEquals(_hudContextTipAltField, null))
                    _hudContextTipAltField = typeof(UIMenu_InGameHUD).GetField("contextTipTextAlternative", BindingFlags.NonPublic | BindingFlags.Instance);
                UIElement_InputPrompt p1Tip = null; UIElement_InputPrompt p1Alt = null;
                try { if (!ReferenceEquals(_hudContextTipField, null)) p1Tip = _hudContextTipField.GetValue(hud) as UIElement_InputPrompt; } catch { }
                try { if (!ReferenceEquals(_hudContextTipAltField, null)) p1Alt = _hudContextTipAltField.GetValue(hud) as UIElement_InputPrompt; } catch { }
                float halfH = 0f;
                try { halfH = Helpers.screenRect.height * 0.5f; } catch { halfH = 540f; }
                if (isSplit)
                {
                    // move P1 tips to top half (subtract halfH from y)
                    if (!ReferenceEquals(p1Tip, null))
                    {
                        try
                        {
                            if (!_p1ContextRepositioned)
                            {
                                try { _p1ContextOrigRect = p1Tip.currentRect; } catch { _p1ContextOrigRect = p1Tip.targetRect; }
                                try { _p1ContextAltOrigRect = p1Alt.currentRect; } catch { _p1ContextAltOrigRect = p1Alt.targetRect; }
                            }
                            Rect r = p1Tip.currentRect;
                            Rect r2 = p1Tip.targetRect;
                            // if not yet offset, offset by -halfH (move up to top viewport)
                            if (Math.Abs(r.center.y - (_p1ContextOrigRect.center.y - halfH)) > 1f)
                            {
                                Rect nr = r; nr.center = new Vector2(r.center.x, r.center.y - halfH);
                                Rect nr2 = r2; nr2.center = new Vector2(r2.center.x, r2.center.y - halfH);
                                p1Tip.UpdateRectBasis(nr);
                                // also adjust anim startRect for transition
                                try { p1Tip.startRect = nr; } catch { }
                                p1Tip.targetRect = nr2;
                            }
                        }
                        catch { }
                    }
                    if (!ReferenceEquals(p1Alt, null))
                    {
                        try
                        {
                            Rect r = p1Alt.currentRect;
                            if (Math.Abs(r.center.y - (_p1ContextAltOrigRect.center.y - halfH)) > 1f)
                            {
                                Rect nr = r; nr.center = new Vector2(r.center.x, r.center.y - halfH);
                                p1Alt.UpdateRectBasis(nr);
                                try { p1Alt.startRect = nr; } catch { }
                            }
                        }
                        catch { }
                    }
                    _p1ContextRepositioned = true;
                }
                else
                {
                    if (_p1ContextRepositioned)
                    {
                        try { if (!ReferenceEquals(p1Tip, null)) { p1Tip.UpdateRectBasis(_p1ContextOrigRect); try { p1Tip.startRect = _p1ContextOrigRect; } catch { } } } catch { }
                        try { if (!ReferenceEquals(p1Alt, null)) { p1Alt.UpdateRectBasis(_p1ContextAltOrigRect); try { p1Alt.startRect = _p1ContextAltOrigRect; } catch { } } } catch { }
                        _p1ContextRepositioned = false;
                    }
                }
            }
            catch { }
        }

        public void SetP2Prompt(UIMenu_InGameHUD.WorldIconType newType, GameObject refGO)
        {
            try
            {
                if (newType == UIMenu_InGameHUD.WorldIconType.NONE || ReferenceEquals(refGO, null) || refGO.Equals(null))
                {
                    _p2PromptType = UIMenu_InGameHUD.WorldIconType.NONE;
                    _p2PromptGO = null;
                    try { if (!ReferenceEquals(_p2PromptSprite, null)) _p2PromptSprite.Hide(); } catch { }
                    return;
                }
                if (!EnsureP2Sprites()) return;
                try { _promptOffset = new Vector2(46f * Helpers.aspectRatioScaler, -64f * Helpers.aspectRatioScaler); } catch { }
                _p2PromptType = newType;
                _p2PromptGO = refGO;
                try
                {
                    Rect tex = GetTexForType(newType);
                    _p2PromptSprite.SetUV(tex);
                    // Show will be handled in Update after positioning; ensure not hidden prematurely
                    if (_p2PromptSprite.Hidden) _p2PromptSprite.Show();
                }
                catch { }
            }
            catch { }
        }

        public void SetP2PlayerIcon(UIMenu_InGameHUD.WorldIconType newType, GameObject refGO)
        {
            try
            {
                if (newType == UIMenu_InGameHUD.WorldIconType.NONE || ReferenceEquals(refGO, null) || refGO.Equals(null))
                {
                    _p2PlayerType = UIMenu_InGameHUD.WorldIconType.NONE;
                    _p2PlayerGO = null;
                    try { if (!ReferenceEquals(_p2PlayerSprite, null)) _p2PlayerSprite.Hide(); } catch { }
                    return;
                }
                if (!EnsureP2Sprites()) return;
                _p2PlayerType = newType;
                _p2PlayerGO = refGO;
                try
                {
                    Rect tex = GetTexForType(newType);
                    _p2PlayerSprite.SetUV(tex);
                    if (_p2PlayerSprite.Hidden) _p2PlayerSprite.Show();
                }
                catch { }
            }
            catch { }
        }

        public void ClearP2()
        {
            try { SetP2Prompt(UIMenu_InGameHUD.WorldIconType.NONE, null); } catch { }
            try { SetP2PlayerIcon(UIMenu_InGameHUD.WorldIconType.NONE, null); } catch { }
            try { SetP2ContextTip(UIMenu_InGameHUD.EContextTipType.NONE, UIMenu_InGameHUD.EContextTipType.NONE, null, null); } catch { }
            try
            {
                if (_worldMarkerSprites != null)
                {
                    foreach (var kv in _worldMarkerSprites)
                    {
                        try { if (!ReferenceEquals(kv.Value, null)) kv.Value.Hide(); } catch { }
                        try { if (!ReferenceEquals(kv.Value, null)) kv.Value.RemoveSprite(); } catch { }
                    }
                    _worldMarkerSprites.Clear();
                    _worldMarkerTypes.Clear();
                    try { if (!ReferenceEquals(_smCenters, null)) _smCenters.Clear(); } catch { }
                }
            }
            catch { }
            try { if (!ReferenceEquals(_p2ContextTip, null)) _p2ContextTip.TransitionOut(); } catch { }
            try { if (!ReferenceEquals(_p2ContextTipAlt, null)) _p2ContextTipAlt.TransitionOut(); } catch { }
        }

        // Split-start handoff: vanilla HUD holds P1's pre-split prompt in shared
        // contextTipType/contextText. Once split begins every SetContextTipText is
        // routed to per-player clones, so the stale vanilla state would be re-shown
        // forever by UpdateContextTipAnims (blink vs. RepositionP1ContextForSplit).
        // Snapshot it into the P1 clone, then clear vanilla so the shared tip stays hidden.
        public void EnterSplitContextState()
        {
            try
            {
                UIMenu_InGameHUD hud = null;
                try { hud = GameController.instance.menuInGameHUD; } catch { hud = null; }
                if (ReferenceEquals(hud, null)) return;
                Type ht = typeof(UIMenu_InGameHUD);
                UIMenu_InGameHUD.EContextTipType vType = UIMenu_InGameHUD.EContextTipType.NONE;
                UIMenu_InGameHUD.EContextTipType vAltType = UIMenu_InGameHUD.EContextTipType.NONE;
                string vText = null;
                string vAltText = null;
                try
                {
                    FieldInfo f = ht.GetField("contextTipType", BindingFlags.NonPublic | BindingFlags.Instance);
                    if (!ReferenceEquals(f, null)) vType = (UIMenu_InGameHUD.EContextTipType)f.GetValue(hud);
                }
                catch { }
                try
                {
                    FieldInfo f = ht.GetField("contextTipAlternativeType", BindingFlags.NonPublic | BindingFlags.Instance);
                    if (!ReferenceEquals(f, null)) vAltType = (UIMenu_InGameHUD.EContextTipType)f.GetValue(hud);
                }
                catch { }
                try
                {
                    FieldInfo f = ht.GetField("contextText", BindingFlags.NonPublic | BindingFlags.Instance);
                    if (!ReferenceEquals(f, null)) vText = f.GetValue(hud) as string;
                }
                catch { }
                try
                {
                    FieldInfo f = ht.GetField("contextTextAlternative", BindingFlags.NonPublic | BindingFlags.Instance);
                    if (!ReferenceEquals(f, null)) vAltText = f.GetValue(hud) as string;
                }
                catch { }
                // Seed P1 clone so P1's prompt survives the handoff without a 1-frame gap.
                // Only clear vanilla once the clone actually holds the snapshot: if the
                // clone tips can't be created (SC_GUISprite/DynamicTextController not
                // ready during an UpdateInteractionTarget race), clearing here would
                // erase P1's live chest/book/plot prompt with nothing to show it.
                bool seeded = false;
                try { SetP1ContextTip(vType, vAltType, vText, vAltText); } catch { seeded = false; }
                try { seeded = !ReferenceEquals(_p1ContextTip, null) && !ReferenceEquals(_p1ContextTipAlt, null); } catch { seeded = false; }
                if (!seeded) return;
                // Clear vanilla stored state so UpdateContextTipAnims has nothing to resurrect.
                try
                {
                    FieldInfo f = ht.GetField("contextTipType", BindingFlags.NonPublic | BindingFlags.Instance);
                    if (!ReferenceEquals(f, null)) f.SetValue(hud, UIMenu_InGameHUD.EContextTipType.NONE);
                }
                catch { }
                try
                {
                    FieldInfo f = ht.GetField("contextTipAlternativeType", BindingFlags.NonPublic | BindingFlags.Instance);
                    if (!ReferenceEquals(f, null)) f.SetValue(hud, UIMenu_InGameHUD.EContextTipType.NONE);
                }
                catch { }
                try
                {
                    FieldInfo f = ht.GetField("contextText", BindingFlags.NonPublic | BindingFlags.Instance);
                    if (!ReferenceEquals(f, null)) f.SetValue(hud, string.Empty);
                }
                catch { }
                try
                {
                    FieldInfo f = ht.GetField("contextTextAlternative", BindingFlags.NonPublic | BindingFlags.Instance);
                    if (!ReferenceEquals(f, null)) f.SetValue(hud, string.Empty);
                }
                catch { }
                try
                {
                    FieldInfo f1 = ht.GetField("contextTipText", BindingFlags.NonPublic | BindingFlags.Instance);
                    FieldInfo f2 = ht.GetField("contextTipTextAlternative", BindingFlags.NonPublic | BindingFlags.Instance);
                    UIElement_InputPrompt t1 = null;
                    UIElement_InputPrompt t2 = null;
                    try { if (!ReferenceEquals(f1, null)) t1 = f1.GetValue(hud) as UIElement_InputPrompt; } catch { }
                    try { if (!ReferenceEquals(f2, null)) t2 = f2.GetValue(hud) as UIElement_InputPrompt; } catch { }
                    try { if (!ReferenceEquals(t1, null) && t1.IsVisible()) t1.TransitionOut(); } catch { }
                    try { if (!ReferenceEquals(t2, null) && t2.IsVisible()) t2.TransitionOut(); } catch { }
                }
                catch { }
            }
            catch { }
        }

        private void Update()
        {
            try
            {
                bool isSplit = false;
                try { isSplit = PlayerRegistry.IsP2Active && !SplitScreen.IsCinematicNow(); } catch { isSplit = false; }
                // Same always-on-top class as the tool clones: context tips and marker
                // sprites belong to no menu, so hide them fully outside pure gameplay.
                // Always tick the tips so TransitionOut completes (skipping TickMe
                // freezes them mid-transition, visibly stuck over the next menu).
                bool show = false;
                try { show = isSplit && SplitHUDGate.ShouldShowSplitHUD(); } catch { show = false; }
                try { RepositionP1ContextForSplit(show); } catch { }
                if (!show)
                {
                    try { if (!ReferenceEquals(_p1ContextTip, null) && _p1ContextTip.IsVisible()) _p1ContextTip.TransitionOut(); } catch { }
                    try { if (!ReferenceEquals(_p1ContextTipAlt, null) && _p1ContextTipAlt.IsVisible()) _p1ContextTipAlt.TransitionOut(); } catch { }
                    try { if (!ReferenceEquals(_p2ContextTip, null) && _p2ContextTip.IsVisible()) _p2ContextTip.TransitionOut(); } catch { }
                    try { if (!ReferenceEquals(_p2ContextTipAlt, null) && _p2ContextTipAlt.IsVisible()) _p2ContextTipAlt.TransitionOut(); } catch { }
                    try { if (!ReferenceEquals(_p2PromptSprite, null) && !_p2PromptSprite.Hidden) _p2PromptSprite.Hide(); } catch { }
                    try { if (!ReferenceEquals(_p2PlayerSprite, null) && !_p2PlayerSprite.Hidden) _p2PlayerSprite.Hide(); } catch { }
                    try
                    {
                        if (!ReferenceEquals(_worldMarkerSprites, null))
                        {
                            foreach (var kv in _worldMarkerSprites)
                            {
                                try { if (!ReferenceEquals(kv.Value, null) && !kv.Value.Hidden) kv.Value.Hide(); } catch { }
                            }
                        }
                    }
                    catch { }
                    try { if (!ReferenceEquals(_p1ContextTip, null)) _p1ContextTip.TickMe(); } catch { }
                    try { if (!ReferenceEquals(_p1ContextTipAlt, null)) _p1ContextTipAlt.TickMe(); } catch { }
                    try { if (!ReferenceEquals(_p2ContextTip, null)) _p2ContextTip.TickMe(); } catch { }
                    try { if (!ReferenceEquals(_p2ContextTipAlt, null)) _p2ContextTipAlt.TickMe(); } catch { }
                    return;
                }
                Camera p2cam = null;
                try { p2cam = SplitScreen.GetP2Camera(); } catch { p2cam = null; }
                if (ReferenceEquals(p2cam, null)) return;
                if (ReferenceEquals(SC_GUISprite.instance, null)) return;
                try { ReanchorContextTips(); } catch { }

                // tick per-player context tips manually (standalone, screen-space:
                // order-insensitive, stays here). World-sprite projection moved to
                // LateTickWorldIconsAfterCamera (after the finalized P2 camera).
                try { if (!ReferenceEquals(_p1ContextTip, null)) _p1ContextTip.TickMe(); } catch { }
                try { if (!ReferenceEquals(_p1ContextTipAlt, null)) _p1ContextTipAlt.TickMe(); } catch { }
                try { if (!ReferenceEquals(_p2ContextTip, null)) _p2ContextTip.TickMe(); } catch { }
                try { if (!ReferenceEquals(_p2ContextTipAlt, null)) _p2ContextTipAlt.TickMe(); } catch { }
            }
            catch { }
        }

        /// <summary>
        /// Late after-camera pass, called explicitly from Plugin.LateUpdate right
        /// after SplitScreen.LateTickP2, so P2 sprite projection uses the finalized
        /// camera (no 1-frame desync judder). Owns only world-sprite positioning.
        /// </summary>
        public static void LateTickAfterCamera()
        {
            try { if (!ReferenceEquals(_instance, null)) _instance.LateTickWorldIcons(); } catch { }
        }

        private void LateTickWorldIcons()
        {
            try
            {
                bool isSplit = false;
                try { isSplit = PlayerRegistry.IsP2Active && !SplitScreen.IsCinematicNow(); } catch { isSplit = false; }
                bool show = false;
                try { show = isSplit && SplitHUDGate.ShouldShowSplitHUD(); } catch { show = false; }
                if (!show) return;
                Camera p2cam = null;
                try { p2cam = SplitScreen.GetP2Camera(); } catch { p2cam = null; }
                if (ReferenceEquals(p2cam, null)) return;
                if (ReferenceEquals(SC_GUISprite.instance, null)) return;
                // P2 prompts
                UpdateSpriteOne(_p2PromptSprite, _p2PromptType, _p2PromptGO, _promptOffset, p2cam, -1f, false);
                UpdateSpriteOne(_p2PlayerSprite, _p2PlayerType, _p2PlayerGO, Vector2.zero, p2cam, -1f, false);
                // world markers like !
                UpdateWorldMarkers(p2cam);
            }
            catch { }
        }

        private Vector2 SmoothIconCenter(Sprite key, Vector2 target)
        {
            try
            {
                if (ReferenceEquals(key, null)) return target;
                if (ReferenceEquals(_smCenters, null)) _smCenters = new Dictionary<Sprite, Vector2>();
                try { if (_smCenters.Count > 96) _smCenters.Clear(); } catch { }
                Vector2 last = target;
                bool has = false;
                try { has = _smCenters.TryGetValue(key, out last); } catch { has = false; }
                bool snap = false;
                try
                {
                    if (!has) snap = true;
                    else if (key.Hidden) snap = true;
                    else
                    {
                        Vector2 dd = target - last;
                        if (dd.sqrMagnitude > IconSnapDistSqr) snap = true;
                    }
                }
                catch { snap = true; }
                if (snap)
                {
                    try { _smCenters[key] = target; } catch { }
                    return target;
                }
                float dt = 0.016f;
                try
                {
                    if (!ReferenceEquals(TimeController.instance, null)) dt = TimeController.instance.GetAppTimeDelta();
                    else dt = Time.deltaTime;
                }
                catch { dt = 0.016f; }
                if (float.IsNaN(dt) || float.IsInfinity(dt) || dt < 0f) dt = 0.016f;
                if (dt > 0.1f) dt = 0.1f;
                float t = 1f;
                try { t = 1f - Mathf.Exp(-dt * IconSmoothRate); } catch { t = 1f; }
                if (float.IsNaN(t) || float.IsInfinity(t) || t <= 0f || t > 1f) t = 1f;
                Vector2 sm = last + (target - last) * t;
                if (float.IsNaN(sm.x) || float.IsNaN(sm.y) || float.IsInfinity(sm.x) || float.IsInfinity(sm.y))
                {
                    try { _smCenters[key] = target; } catch { }
                    return target;
                }
                try { _smCenters[key] = sm; } catch { }
                return sm;
            }
            catch { return target; }
        }

        private void UpdateWorldMarkers(Camera p2cam)
        {
            try
            {
                UIMenu_InGameHUD hud = null;
                try { hud = GameController.instance.menuInGameHUD; } catch { hud = null; }
                if (ReferenceEquals(hud, null)) return;
                // reflect usedIconPool
                try
                {
                    if (ReferenceEquals(_usedPoolField, null))
                    {
                        _usedPoolField = typeof(UIMenu_InGameHUD).GetField("usedIconPool", BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Public);
                    }
                }
                catch { _usedPoolField = null; }
                if (ReferenceEquals(_usedPoolField, null)) return;
                object usedObj = null;
                try { usedObj = _usedPoolField.GetValue(hud); } catch { usedObj = null; }
                if (ReferenceEquals(usedObj, null)) return;
                System.Collections.IList usedList = usedObj as System.Collections.IList;
                if (ReferenceEquals(usedList, null)) return;

                // mark all current GORefs for removal tracking
                HashSet<GameObject> seen = new HashSet<GameObject>();
                for (int i = 0; i < usedList.Count; i++)
                {
                    object wi = null;
                    try { wi = usedList[i]; } catch { continue; }
                    if (ReferenceEquals(wi, null)) continue;
                    GameObject goRef = null; UIMenu_InGameHUD.WorldIconType type = UIMenu_InGameHUD.WorldIconType.NONE;
                    try
                    {
                        FieldInfo fGo = wi.GetType().GetField("GORef", BindingFlags.Public | BindingFlags.Instance);
                        FieldInfo fType = wi.GetType().GetField("type", BindingFlags.Public | BindingFlags.Instance);
                        if (!ReferenceEquals(fGo, null)) goRef = fGo.GetValue(wi) as GameObject;
                        if (!ReferenceEquals(fType, null)) type = (UIMenu_InGameHUD.WorldIconType)fType.GetValue(wi);
                    }
                    catch { continue; }
                    if (ReferenceEquals(goRef, null) || goRef.Equals(null)) continue;
                    if (!IsWorldMarkerType(type)) continue;
                    seen.Add(goRef);
                    Sprite spr = null;
                    UIMenu_InGameHUD.WorldIconType prevType = UIMenu_InGameHUD.WorldIconType.NONE;
                    try { _worldMarkerTypes.TryGetValue(goRef, out prevType); } catch { }
                    bool needCreate = false;
                    try { needCreate = !_worldMarkerSprites.TryGetValue(goRef, out spr) || ReferenceEquals(spr, null); } catch { needCreate = true; }
                    if (needCreate)
                    {
                        float w = 92f * Helpers.aspectRatioScaler; float h = 92f * Helpers.aspectRatioScaler;
                        if (w < 4f) w = 32f; if (h < 4f) h = 32f;
                        Rect dummy = new Rect(0f, 0f, w, h);
                        Rect tex = GetTexForType(type);
                        try { spr = Sprite.Create(SC_GUISprite.instance, null, dummy, tex, Sprite.DrawQueue.DPG1_CONTENT2); } catch { spr = null; }
                        try { if (!ReferenceEquals(spr, null)) spr.Hide(); } catch { }
                        try { _worldMarkerSprites[goRef] = spr; _worldMarkerTypes[goRef] = type; } catch { }
                    }
                    else
                    {
                        if (prevType != type)
                        {
                            try { Rect tex = GetTexForType(type); spr.SetUV(tex); _worldMarkerTypes[goRef] = type; } catch { }
                        }
                    }
                    // fade/dist for markers: 35 for quest, 22 for trade/upcycle
                    float fadeDist = -1f; bool bWorldScaling = false;
                    try
                    {
                        if (type == UIMenu_InGameHUD.WorldIconType.QUESTOFFER || type == UIMenu_InGameHUD.WorldIconType.QUESTCOMPLETE) { fadeDist = 35f; bWorldScaling = true; }
                        else if (type == UIMenu_InGameHUD.WorldIconType.TRADEOFFER || type == UIMenu_InGameHUD.WorldIconType.UPCYCLEOFFER) { fadeDist = 22f; bWorldScaling = true; }
                    }
                    catch { }
                    try { UpdateSpriteOne(spr, type, goRef, Vector2.zero, p2cam, fadeDist, bWorldScaling); } catch { }
                }
                // remove stale markers no longer in usedPool
                try
                {
                    _worldMarkerToRemove.Clear();
                    foreach (var kv in _worldMarkerSprites)
                    {
                        try { if (!seen.Contains(kv.Key)) _worldMarkerToRemove.Add(kv.Key); } catch { }
                    }
                    for (int r = 0; r < _worldMarkerToRemove.Count; r++)
                    {
                        GameObject k = _worldMarkerToRemove[r];
                        Sprite s = null;
                        try { _worldMarkerSprites.TryGetValue(k, out s); } catch { s = null; }
                        try { if (!ReferenceEquals(s, null)) s.Hide(); } catch { }
                        try { if (!ReferenceEquals(s, null)) s.RemoveSprite(); } catch { }
                        try { _worldMarkerSprites.Remove(k); } catch { }
                        try { _worldMarkerTypes.Remove(k); } catch { }
                        try { if (!ReferenceEquals(_smCenters, null)) _smCenters.Remove(s); } catch { }
                    }
                }
                catch { }
            }
            catch { }
        }

        private void UpdateSpriteOne(Sprite spr, UIMenu_InGameHUD.WorldIconType type, GameObject goRef, Vector2 screenOffset, Camera p2cam, float fadeDist, bool bWorldScaling)
        {
            try
            {
                if (ReferenceEquals(spr, null)) return;
                if (type == UIMenu_InGameHUD.WorldIconType.NONE) { try { if (!spr.Hidden) spr.Hide(); } catch { } return; }
                if (ReferenceEquals(goRef, null) || goRef.Equals(null)) { try { if (!spr.Hidden) spr.Hide(); } catch { } return; }
                Vector3 wPos = Vector3.zero;
                try { wPos = goRef.transform.position; } catch { try { if (!spr.Hidden) spr.Hide(); } catch { } return; }
                if (float.IsNaN(wPos.x) || float.IsNaN(wPos.y) || float.IsNaN(wPos.z) || float.IsInfinity(wPos.x) || float.IsInfinity(wPos.y) || float.IsInfinity(wPos.z)) { try { if (!spr.Hidden) spr.Hide(); } catch { } return; }
                Vector3 screen = Vector3.zero;
                try { screen = p2cam.WorldToScreenPoint(wPos); } catch { try { if (!spr.Hidden) spr.Hide(); } catch { } return; }
                if (float.IsNaN(screen.x) || float.IsNaN(screen.y) || float.IsNaN(screen.z) || float.IsInfinity(screen.x) || float.IsInfinity(screen.y) || float.IsInfinity(screen.z)) { try { if (!spr.Hidden) spr.Hide(); } catch { } return; }
                if (screen.z < 0f) { try { if (!spr.Hidden) spr.Hide(); } catch { } return; }
                Vector3 ui = Vector3.zero;
                try { ui = GUIController.instance.ScreenPosToUIPos(screen); } catch { ui = screen; }
                if (float.IsNaN(ui.x) || float.IsNaN(ui.y) || float.IsInfinity(ui.x) || float.IsInfinity(ui.y)) { try { if (!spr.Hidden) spr.Hide(); } catch { } return; }
                float w = 92f * Helpers.aspectRatioScaler; float h = 92f * Helpers.aspectRatioScaler;
                if (w < 4f) w = 32f; if (h < 4f) h = 32f; if (w > 500f) w = 92f; if (h > 500f) h = 92f;
                float magnitude = 0f;
                try { magnitude = (p2cam.transform.position - wPos).magnitude; } catch { magnitude = 10f; }
                if (float.IsNaN(magnitude) || float.IsInfinity(magnitude) || magnitude < 0.01f) magnitude = 10f;
                // world scaling for markers
                float curW = w; float curH = h;
                if (bWorldScaling)
                {
                    try { curW = w / magnitude * 8f; curH = h / magnitude * 8f; if (float.IsNaN(curW) || float.IsInfinity(curW) || curW < 4f) curW = w; if (float.IsNaN(curH) || float.IsInfinity(curH) || curH < 4f) curH = h; if (curW > 500f) curW = w; if (curH > 500f) curH = h; } catch { curW = w; curH = h; }
                }
                Vector2 vector2 = Vector2.zero;
                try { vector2 = new Vector2(ui.x, (float)Screen.height - ui.y - curH / 2f) + screenOffset; } catch { vector2 = Vector2.zero; }
                if (float.IsNaN(vector2.x) || float.IsNaN(vector2.y) || float.IsInfinity(vector2.x) || float.IsInfinity(vector2.y)) { try { if (!spr.Hidden) spr.Hide(); } catch { } return; }
                // Damp anchor bob + sub-frame judder in screen space; snap on
                // first sight / re-show / teleports (see SmoothIconCenter).
                try { vector2 = SmoothIconCenter(spr, vector2); } catch { }
                // fade for markers
                Color col = Color.white;
                if (fadeDist > 0f)
                {
                    try
                    {
                        float fadeRange = 5f; float vertDist = 4f;
                        float num = 1f - Mathf.Clamp01((magnitude - fadeDist) / fadeRange);
                        float num2 = Mathf.Abs(p2cam.transform.position.y - wPos.y);
                        num *= 1f - Mathf.Clamp01((num2 - vertDist) / fadeRange);
                        if (num < 0.001f) { try { if (!spr.Hidden) spr.Hide(); } catch { } return; }
                        col = new Color(num, num, num, num);
                    }
                    catch { col = Color.white; }
                }
                try { spr.SetColor(col); } catch { }
                try { if (spr.Hidden) spr.Show(); } catch { }
                try
                {
                    Rect r = new Rect(0f, 0f, curW, curH);
                    r.center = vector2;
                    if (float.IsNaN(r.x) || float.IsNaN(r.y) || float.IsInfinity(r.x) || float.IsInfinity(r.y) || r.width < 4f || r.height < 4f || r.width > 500f) return;
                    // Sprite.UpdateDrawRect handles Hidden check internally, but we already ensured Show
                    spr.UpdateDrawRect(r);
                    // y adjust for world scaling like vanilla yMax - height
                    if (bWorldScaling)
                    {
                        // vanilla does rect2.y = rect.yMax - rect2.height, but our rect already centered, so no extra
                    }
                }
                catch { }
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(PlayerController), "SetInteractionPromptIcon")]
    internal static class Patch_PlayerController_SetInteractionPromptIcon_P2
    {
        static bool Prefix(PlayerController __instance, UIMenu_InGameHUD.WorldIconType newIconType)
        {
            try
            {
                if (ReferenceEquals(__instance, null)) return true;
                bool isP2 = false;
                try { isP2 = !ReferenceEquals(PlayerRegistry.P2, null) && ReferenceEquals(__instance, PlayerRegistry.P2); } catch { isP2 = false; }
                if (!isP2) return true;
                try
                {
                    P2WorldIconManager mgr = P2WorldIconManager.Instance;
                    if (ReferenceEquals(mgr, null)) { try { P2WorldIconManager.EnsureCreated(); mgr = P2WorldIconManager.Instance; } catch { mgr = null; } }
                    GameObject refGO = null;
                    try { refGO = __instance.InteractPromptGOReference; } catch { refGO = null; }
                    if (!ReferenceEquals(mgr, null)) mgr.SetP2Prompt(newIconType, refGO);
                }
                catch { }
                return false;
            }
            catch { return true; }
        }
    }

    [HarmonyPatch(typeof(PlayerController), "SetPlayerIcon")]
    internal static class Patch_PlayerController_SetPlayerIcon_P2
    {
        static bool Prefix(PlayerController __instance, UIMenu_InGameHUD.WorldIconType newIconType)
        {
            try
            {
                if (ReferenceEquals(__instance, null)) return true;
                bool isP2 = false;
                try { isP2 = !ReferenceEquals(PlayerRegistry.P2, null) && ReferenceEquals(__instance, PlayerRegistry.P2); } catch { isP2 = false; }
                if (!isP2) return true;
                try
                {
                    P2WorldIconManager mgr = P2WorldIconManager.Instance;
                    if (ReferenceEquals(mgr, null)) { try { P2WorldIconManager.EnsureCreated(); mgr = P2WorldIconManager.Instance; } catch { mgr = null; } }
                    GameObject refGO = null;
                    try { refGO = __instance.IconGOReference; } catch { refGO = null; }
                    if (!ReferenceEquals(mgr, null)) mgr.SetP2PlayerIcon(newIconType, refGO);
                }
                catch { }
                return false;
            }
            catch { return true; }
        }
    }

    [HarmonyPatch(typeof(PlayerController), "OnDestroy")]
    internal static class Patch_PlayerController_OnDestroy_P2
    {
        static void Postfix(PlayerController __instance)
        {
            try
            {
                if (ReferenceEquals(__instance, null)) return;
                bool isP2 = false;
                try { isP2 = !ReferenceEquals(PlayerRegistry.P2, null) && ReferenceEquals(__instance, PlayerRegistry.P2); } catch { isP2 = false; }
                if (!isP2) return;
                try { P2WorldIconManager mgr = P2WorldIconManager.Instance; if (!ReferenceEquals(mgr, null)) mgr.ClearP2(); } catch { }
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(PlayerController), "UpdateInteractionTarget")]
    internal static class Patch_PlayerController_UpdateInteractionTarget_Current
    {
        static void Prefix(PlayerController __instance)
        {
            try { P2WorldIconManager.SetCurrentInteractionPlayer(__instance); } catch { }
        }
        static void Postfix()
        {
            try { P2WorldIconManager.SetCurrentInteractionPlayer(null); } catch { }
        }
    }

    [HarmonyPatch(typeof(UIMenu_InGameHUD), "SetContextTipText")]
    internal static class Patch_UIMenuInGameHUD_SetContextTipText_P2
    {
        static bool Prefix(UIMenu_InGameHUD __instance, UIMenu_InGameHUD.EContextTipType type, UIMenu_InGameHUD.EContextTipType alternativeType, string text, string textAlternative)
        {
            try
            {
                bool isSplit = false;
                try { isSplit = PlayerRegistry.IsP2Active && !SplitScreen.IsCinematicNow(); } catch { isSplit = false; }
                if (!isSplit) return true;
                PlayerController cur = null;
                try { cur = P2WorldIconManager.GetCurrentInteractionPlayer(); } catch { cur = null; }
                P2WorldIconManager mgr = P2WorldIconManager.Instance;
                if (ReferenceEquals(mgr, null)) { try { P2WorldIconManager.EnsureCreated(); mgr = P2WorldIconManager.Instance; } catch { mgr = null; } }
                // Fail-open to vanilla when the clone router isn't ready: dropping the
                // tip here (return false) would hide P1's prompt with no clone to show it.
                if (ReferenceEquals(mgr, null)) return true;
                bool isP2 = false; bool isP1 = false;
                try { isP2 = !ReferenceEquals(cur, null) && !ReferenceEquals(PlayerRegistry.P2, null) && ReferenceEquals(cur, PlayerRegistry.P2); } catch { isP2 = false; }
                try { isP1 = !ReferenceEquals(cur, null) && !ReferenceEquals(PlayerRegistry.P1, null) && ReferenceEquals(cur, PlayerRegistry.P1); } catch { isP1 = false; }
                if (isP2) { try { mgr.SetP2ContextTip(type, alternativeType, text, textAlternative); } catch { } return false; }
                if (isP1) { try { mgr.SetP1ContextTip(type, alternativeType, text, textAlternative); } catch { } return false; }
                // cur == null (fishing/event, stale UpdateInteractionTarget, P1/P2 tick
                // race inside farms): fall back to the P1 clone instead of dropping the
                // tip. P1 owns the shared vanilla HUD state, so its clone is the safe
                // default; P2's own scan will overwrite its clone on its own tick.
                try { mgr.SetP1ContextTip(type, alternativeType, text, textAlternative); } catch { }
                return false;
            }
            catch { return true; }
        }
    }

    // While split, the shared vanilla tip is hidden by design (per-player clones are
    // authoritative). Without this, UpdateContextTipAnims resurrects the stale
    // pre-split contextTipType every frame, fighting RepositionP1ContextForSplit's
    // TransitionOut -> constant enable/disable blink ("Press X to fish", "Talk...").
    [HarmonyPatch(typeof(UIMenu_InGameHUD), "UpdateContextTipAnims")]
    internal static class Patch_UIMenuInGameHUD_UpdateContextTipAnims_Split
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
