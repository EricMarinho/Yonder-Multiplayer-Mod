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
                }
            }
            catch { }
        }

        private void Update()
        {
            try
            {
                if (!PlayerRegistry.IsP2Active) return;
                if (SplitScreen.IsCinematicNow()) return;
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
}
