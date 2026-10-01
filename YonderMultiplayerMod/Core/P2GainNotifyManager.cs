using System;
using System.Collections.Generic;
using UnityEngine;
using HarmonyLib;

namespace YonderMultiplayerMod.Core
{
    /// <summary>
    /// Per-picker item-gain feedback ("icon +N") for P2.
    /// Vanilla (UIMenu_InGameHUD gain pool + UIElement_TextBox.TickMe) anchors the
    /// text to PlayerController.instance.IconGOReference and projects it with the
    /// P1 active camera only, so P2 pickups showed (if at all) in P1's viewport.
    /// This manager owns a standalone UIElement_TextBox pool projected with
    /// SplitScreen.GetP2Camera(), mirroring vanilla timings
    /// (gainLifetime 0.8, notifySpawnTime 2.857143, pool 8). P1 keeps vanilla.
    /// Hidden outside pure gameplay via SplitHUDGate, like the other split clones.
    /// net35 Unity 5.6 CLR2 — try/catch + ReferenceEquals everywhere.
    /// </summary>
    public class P2GainNotifyManager : MonoBehaviour
    {
        private static P2GainNotifyManager _instance;
        public static P2GainNotifyManager Instance { get { return _instance; } }

        private class GainSlot
        {
            public UIElement_TextBox textRef;
            public IngredientTypes itemType;
            public int numGained;
            public GameObject anchor;
            public Vector3 fallbackPos;
            public float life;
            public bool active;
            public bool blindLogged;
            public Vector2 smC;
            public bool smInit;
        }

        private class QueuedGain
        {
            public IngredientTypes itemType;
            public int numGained;
            public GameObject anchor;
            public Vector3 fallbackPos;
        }

        private const int PoolNum = 8;
        private const float GainLifetime = 0.8f;
        private const float NotifySpawnTime = 2.857143f;
        private const float GainSizeDim = 32f;
        private const float GainSizeTextDim = 24f;
        // Screen-space smoothing for the tracked center: kills anchor bob
        // (head-bone idle sway) and sub-frame judder without gameplay lag.
        // Snap threshold avoids streaking on teleports/respawns.
        private const float SmoothRate = 15f;
        private const float SnapDistSqr = 160000f;

        private GainSlot[] _pool;
        private List<GainSlot> _available;
        private List<GainSlot> _used;
        private List<QueuedGain> _queue;
        private float _notifyTimer;
        private bool _poolLogged;
        private float _nextDiagTime;

        private static void Log(string msg)
        {
            try { Debug.Log("[P2Gain] " + msg); } catch { }
        }

        /// <summary>
        /// Unity-null-safe validity: destroyed objects fail ReferenceEquals but
        /// must still be rejected. The overloaded == operator is the only
        /// reliable destroyed-check, so it is used explicitly here.
        /// </summary>
        internal static bool IsValidGO(GameObject go)
        {
            try
            {
                if (ReferenceEquals(go, null)) return false;
                try { if (go == null) return false; } catch { return false; }
                return true;
            }
            catch { return false; }
        }

        internal static bool TryGetAnchorPos(GameObject anchor, out Vector3 pos)
        {
            pos = Vector3.zero;
            try
            {
                if (!IsValidGO(anchor)) return false;
                Transform t = null;
                try { t = anchor.transform; } catch { return false; }
                if (ReferenceEquals(t, null)) return false;
                try { pos = t.position; } catch { return false; }
                return true;
            }
            catch { return false; }
        }

        internal static GameObject ResolveP2Anchor(PlayerController p2)
        {
            try
            {
                if (ReferenceEquals(p2, null)) return null;
                GameObject a = null;
                try { a = p2.IconGOReference; } catch { a = null; }
                if (IsValidGO(a)) return a;
                try
                {
                    if (!ReferenceEquals(p2.gameObject, null)) a = p2.gameObject;
                    else a = null;
                }
                catch { a = null; }
                if (IsValidGO(a)) return a;
            }
            catch { }
            return null;
        }

        public static void EnsureCreated()
        {
            try
            {
                if (!ReferenceEquals(_instance, null)) return;
                GameObject go = new GameObject("P2GainNotifyManager");
                try { GameObject.DontDestroyOnLoad(go); } catch { }
                _instance = go.AddComponent<P2GainNotifyManager>();
            }
            catch { }
        }

        /// <returns>True when the P2 entry was actually queued.</returns>
        public static bool ShowGain(IngredientTypes itemType, int numGained, GameObject anchor)
        {
            try
            {
                bool split = false;
                try { split = PlayerRegistry.IsP2Active && !SplitScreen.IsCinematicNow(); } catch { split = false; }
                if (!split) return false;
                P2GainNotifyManager mgr = _instance;
                if (ReferenceEquals(mgr, null))
                {
                    try { EnsureCreated(); mgr = _instance; } catch { mgr = null; }
                    if (ReferenceEquals(mgr, null)) return false;
                }
                bool ok = false;
                try { ok = mgr.Enqueue(itemType, numGained, anchor); } catch { ok = false; }
                return ok;
            }
            catch { return false; }
        }

        private bool Enqueue(IngredientTypes itemType, int numGained, GameObject anchor)
        {
            try
            {
                if (ReferenceEquals(_queue, null)) _queue = new List<QueuedGain>();
                Vector3 fb = Vector3.zero;
                bool anchorOk = false;
                try { anchorOk = TryGetAnchorPos(anchor, out fb); } catch { anchorOk = false; }
                if (!anchorOk)
                {
                    // anchor dead/null: snapshot P2's live position so the popup
                    // still has a world position instead of world origin
                    try
                    {
                        PlayerController p2 = PlayerRegistry.P2;
                        if (!ReferenceEquals(p2, null) && !ReferenceEquals(p2.transform, null)) fb = p2.transform.position;
                    }
                    catch { }
                }
                // merge rapid same-item pickups, like vanilla SetGainNotify
                try
                {
                    for (int i = 0; i < _queue.Count; i++)
                    {
                        QueuedGain q = _queue[i];
                        if (ReferenceEquals(q, null)) continue;
                        if (q.itemType == itemType)
                        {
                            try { q.numGained += numGained; } catch { }
                            try { q.anchor = anchor; q.fallbackPos = fb; } catch { }
                            try { Log(string.Format("merged {0} x{1} anchorOk={2} fb={3}", itemType, q.numGained, anchorOk, fb)); } catch { }
                            return true;
                        }
                    }
                }
                catch { }
                try
                {
                    if (_queue.Count >= PoolNum) _queue.RemoveAt(0);
                }
                catch { }
                QueuedGain nq = new QueuedGain();
                try { nq.itemType = itemType; nq.numGained = numGained; nq.anchor = anchor; nq.fallbackPos = fb; } catch { return false; }
                try { _queue.Add(nq); } catch { return false; }
                try { Log(string.Format("queued {0} x{1} anchorOk={2} fb={3} qlen={4}", itemType, numGained, anchorOk, fb, _queue.Count)); } catch { }
                return true;
            }
            catch { return false; }
        }

        private bool PoolHealthy()
        {
            try
            {
                if (ReferenceEquals(_pool, null) || ReferenceEquals(_available, null) || ReferenceEquals(_used, null) || ReferenceEquals(_queue, null)) return false;
                if (_available.Count + _used.Count == 0) return false;
                return true;
            }
            catch { return false; }
        }

        private bool EnsurePool()
        {
            try
            {
                if (PoolHealthy()) return true;
                // reset partial state so a half-built pool can never brick spawns
                try { _pool = null; _available = null; _used = null; } catch { }
                if (ReferenceEquals(_queue, null))
                {
                    try { _queue = new List<QueuedGain>(PoolNum); } catch { return false; }
                }
                try
                {
                    if (ReferenceEquals(DynamicTextController.instance, null)) return false;
                }
                catch { return false; }
                float s = 1f;
                try { s = Helpers.aspectRatioScaler; } catch { s = 1f; }
                if (float.IsNaN(s) || float.IsInfinity(s) || s < 0.1f) s = 1f;
                float num4 = GainSizeDim * s;
                float num5 = GainSizeTextDim * s;
                Rect rect6 = new Rect(0f, 0f, num4, num4);
                try { rect6.x = -Helpers.screenRect.width - num4; rect6.y = -Helpers.screenRect.height - num4; } catch { rect6 = new Rect(-2000f, -2000f, num4, num4); }
                Rect rect7 = rect6;
                try { rect7.width = 0f; rect7.height = 0f; rect7.center = rect6.center; } catch { }
                GainSlot[] pool = null;
                List<GainSlot> avail = null;
                try
                {
                    pool = new GainSlot[PoolNum];
                    avail = new List<GainSlot>(PoolNum);
                    int made = 0;
                    for (int i = 0; i < PoolNum; i++)
                    {
                        GainSlot slot = new GainSlot();
                        UIElement_TextBox tb = null;
                        try { UIElement_TextBox.Create(ref tb, null, null, true); } catch { tb = null; }
                        if (ReferenceEquals(tb, null)) continue;
                        TextContainer tc = null;
                        try { tc = new TextContainer(StringLibrary.SYS_EMPTY, 0, num5, TextAnchor.MiddleLeft, false, global::Sprite.DrawQueue.DPG1_TEXT); } catch { tc = null; }
                        if (ReferenceEquals(tc, null)) continue;
                        try { tb.InitMe(rect7, rect6, 0f, tc); } catch { continue; }
                        try { tb.SetAnimationType(UIAnimationType.SQUISHY); } catch { }
                        try { tb.SetSorting(global::Sprite.DrawQueue.DPG0_CONTENT3); } catch { }
                        try { tb.TransitionOut(); } catch { }
                        try { tb.SetGOParent(null); } catch { }
                        slot.textRef = tb;
                        slot.active = false;
                        slot.life = 0f;
                        slot.blindLogged = false;
                        pool[made] = slot;
                        avail.Add(slot);
                        made++;
                    }
                    if (made == 0) return false;
                    // compact pool to the slots actually built
                    GainSlot[] tight = null;
                    try
                    {
                        tight = new GainSlot[made];
                        for (int k = 0; k < made; k++) tight[k] = pool[k];
                    }
                    catch { tight = null; }
                    if (ReferenceEquals(tight, null)) return false;
                    try { _pool = tight; _available = avail; _used = new List<GainSlot>(PoolNum); } catch { return false; }
                }
                catch { return false; }
                _notifyTimer = 0f;
                bool ok = PoolHealthy();
                try
                {
                    if (ok && !_poolLogged)
                    {
                        _poolLogged = true;
                        Log(string.Format("pool ready slots={0}", _available.Count));
                    }
                }
                catch { }
                return ok;
            }
            catch { return false; }
        }

        private static float AppDelta()
        {
            try
            {
                if (!ReferenceEquals(TimeController.instance, null)) return TimeController.instance.GetAppTimeDelta();
            }
            catch { }
            try { return Time.deltaTime; } catch { return 0.016f; }
        }

        private void TickAll()
        {
            try
            {
                if (!ReferenceEquals(_pool, null))
                {
                    for (int i = 0; i < _pool.Length; i++)
                    {
                        try { if (!ReferenceEquals(_pool[i], null) && !ReferenceEquals(_pool[i].textRef, null)) _pool[i].textRef.TickMe(); } catch { }
                    }
                }
            }
            catch { }
        }

        private void HideVisualsKeepQueue()
        {
            try
            {
                if (!ReferenceEquals(_used, null))
                {
                    for (int i = _used.Count - 1; i >= 0; i--)
                    {
                        GainSlot sl = null;
                        try { sl = _used[i]; } catch { continue; }
                        if (ReferenceEquals(sl, null) || ReferenceEquals(sl.textRef, null)) continue;
                        try { sl.textRef.TransitionOut(); } catch { }
                        try { sl.active = false; } catch { }
                        try { if (!ReferenceEquals(_available, null)) _available.Add(sl); } catch { }
                        try { _used.RemoveAt(i); } catch { }
                    }
                }
            }
            catch { }
        }

        private void Update()
        {
            try
            {
                bool isSplit = false;
                try { isSplit = PlayerRegistry.IsP2Active && !SplitScreen.IsCinematicNow(); } catch { isSplit = false; }
                bool show = false;
                try { show = isSplit && SplitHUDGate.ShouldShowSplitHUD(); } catch { show = false; }
                if (!show)
                {
                    // hide fully outside pure gameplay, but keep ticking so
                    // TransitionOut completes instead of freezing mid-fade.
                    // The pending queue is PRESERVED (capped) so pickups are not
                    // lost to a single gated frame. Draw ticks run on the late
                    // after-camera path; Update only advances logic here.
                    try { HideVisualsKeepQueue(); } catch { }
                    try
                    {
                        if (!ReferenceEquals(_queue, null) && _queue.Count > PoolNum) _queue.RemoveRange(0, _queue.Count - PoolNum);
                    }
                    catch { }
                    return;
                }
                if (!EnsurePool()) return;
                Camera p2cam = null;
                try { p2cam = SplitScreen.GetP2Camera(); } catch { p2cam = null; }
                if (ReferenceEquals(p2cam, null))
                {
                    try
                    {
                        float now = 0f;
                        bool got = false;
                        try { now = Time.realtimeSinceStartup; got = true; } catch { try { now = Time.time; got = true; } catch { got = false; } }
                        if (!got || now >= _nextDiagTime)
                        {
                            try { _nextDiagTime = now + 5f; } catch { }
                            try { Log("p2cam null, spawn deferred"); } catch { }
                        }
                    }
                    catch { }
                    return;
                }

                float dt = 0f;
                try { dt = AppDelta(); } catch { dt = 0.016f; }
                if (float.IsNaN(dt) || float.IsInfinity(dt) || dt < 0f) dt = 0.016f;
                if (dt > 0.5f) dt = 0.5f;

                // spawn throttle, mirrors vanilla UpdateGainNotifyAnims
                try
                {
                    _notifyTimer -= dt * NotifySpawnTime;
                    if (!ReferenceEquals(_queue, null) && _queue.Count > 0 && !ReferenceEquals(_available, null) && _available.Count > 0 && _notifyTimer <= 0f)
                    {
                        _notifyTimer = 1f;
                        QueuedGain q = _queue[0];
                        try { _queue.RemoveAt(0); } catch { q = null; }
                        if (!ReferenceEquals(q, null)) Spawn(q, p2cam);
                    }
                }
                catch { }

                // age used slots here; repositioning + draw ticks run on the
                // late after-camera path so projection uses the final camera.
                try
                {
                    for (int i = _used.Count - 1; i >= 0; i--)
                    {
                        GainSlot sl = null;
                        try { sl = _used[i]; } catch { continue; }
                        if (ReferenceEquals(sl, null) || ReferenceEquals(sl.textRef, null)) continue;
                        try { sl.life += dt * GainLifetime; } catch { }
                        if (sl.life >= 1f)
                        {
                            try { sl.textRef.TransitionOut(); } catch { }
                            try { sl.active = false; } catch { }
                            try { _available.Add(sl); } catch { }
                            try { _used.RemoveAt(i); } catch { }
                            continue;
                        }
                    }
                }
                catch { }
            }
            catch { }
        }

        /// <summary>
        /// Late after-camera pass, called explicitly from Plugin.LateUpdate right
        /// after SplitScreen.LateTickP2 and before the global UI draw, so world
        /// projection uses the finalized P2 camera (no 1-frame desync judder).
        /// Owns ALL draw ticks: Update never ticks, exactly one tick per frame.
        /// </summary>
        public static void LateTickAfterCamera()
        {
            try { if (!ReferenceEquals(_instance, null)) _instance.LateTickAfterCameraInst(); } catch { }
        }

        private void LateTickAfterCameraInst()
        {
            try
            {
                bool isSplit = false;
                try { isSplit = PlayerRegistry.IsP2Active && !SplitScreen.IsCinematicNow(); } catch { isSplit = false; }
                bool show = false;
                try { show = isSplit && SplitHUDGate.ShouldShowSplitHUD(); } catch { show = false; }
                if (!show || !PoolHealthy()) { try { TickAll(); } catch { } return; }
                Camera p2cam = null;
                try { p2cam = SplitScreen.GetP2Camera(); } catch { p2cam = null; }
                if (ReferenceEquals(p2cam, null)) { try { TickAll(); } catch { } return; }
                try
                {
                    if (!ReferenceEquals(_used, null))
                    {
                        for (int i = 0; i < _used.Count; i++)
                        {
                            GainSlot sl = null;
                            try { sl = _used[i]; } catch { continue; }
                            if (ReferenceEquals(sl, null) || ReferenceEquals(sl.textRef, null)) continue;
                            try { Reposition(sl, p2cam); } catch { }
                        }
                    }
                }
                catch { }
                try { TickAll(); } catch { }
            }
            catch { }
        }

        private void Spawn(QueuedGain q, Camera p2cam)
        {
            try
            {
                if (ReferenceEquals(q, null)) return;
                if (ReferenceEquals(_available, null) || _available.Count == 0) return;
                GainSlot sl = null;
                try { sl = _available[0]; _available.RemoveAt(0); } catch { return; }
                if (ReferenceEquals(sl, null) || ReferenceEquals(sl.textRef, null)) return;
                string s = "";
                try { s = IngredientsCollection.instance.GetFriendlyIngredientIcon(q.itemType) + " +" + q.numGained.ToString(); } catch { try { s = " +" + q.numGained.ToString(); } catch { s = "+1"; } }
                try { sl.textRef.UpdateString(s); } catch { }
                try { sl.itemType = q.itemType; sl.numGained = q.numGained; sl.anchor = q.anchor; sl.fallbackPos = q.fallbackPos; sl.life = 0f; sl.active = true; sl.blindLogged = false; sl.smInit = false; } catch { }
                try { sl.textRef.SetGOParent(null); } catch { }
                try { sl.textRef.TransitionIn(); } catch { }
                try { _used.Add(sl); } catch { }
                if (!ReferenceEquals(p2cam, null))
                {
                    try { Reposition(sl, p2cam); } catch { }
                }
                try { Log(string.Format("spawn {0} x{1} {2}", q.itemType, q.numGained, s)); } catch { }
            }
            catch { }
        }

        private void Reposition(GainSlot sl, Camera p2cam)
        {
            try
            {
                if (ReferenceEquals(sl, null) || ReferenceEquals(sl.textRef, null) || ReferenceEquals(p2cam, null)) return;
                Vector3 wPos = sl.fallbackPos;
                bool haveAnchor = false;
                try
                {
                    Vector3 ap = Vector3.zero;
                    if (TryGetAnchorPos(sl.anchor, out ap))
                    {
                        wPos = ap;
                        haveAnchor = true;
                        try { sl.fallbackPos = wPos; } catch { }
                    }
                }
                catch { }
                if (float.IsNaN(wPos.x) || float.IsNaN(wPos.y) || float.IsNaN(wPos.z) || float.IsInfinity(wPos.x) || float.IsInfinity(wPos.y) || float.IsInfinity(wPos.z)) return;
                Vector3 off = Vector3.zero;
                try { off = Vector3.up * Mathf.Pow(Mathf.Max(sl.life, 0f), 0.5f) * 0.7f; } catch { off = Vector3.zero; }
                Vector3 screen = p2cam.WorldToScreenPoint(wPos + off);
                if (float.IsNaN(screen.x) || float.IsNaN(screen.y) || float.IsNaN(screen.z) || float.IsInfinity(screen.x) || float.IsInfinity(screen.y) || float.IsInfinity(screen.z)) return;
                if (screen.z < 0f)
                {
                    try { sl.textRef.SetColorMultiplier(new Color(1f, 1f, 1f, 0f)); } catch { }
                    try
                    {
                        if (!sl.blindLogged)
                        {
                            sl.blindLogged = true;
                            Log(string.Format("behind-cam {0} anchorAlive={1} wpos={2}", sl.itemType, haveAnchor, wPos));
                        }
                    }
                    catch { }
                    return;
                }
                Vector3 ui = screen;
                try { ui = GUIController.instance.ScreenPosToUIPos(screen); } catch { ui = screen; }
                if (float.IsNaN(ui.x) || float.IsNaN(ui.y) || float.IsInfinity(ui.x) || float.IsInfinity(ui.y)) return;
                float s = 1f;
                try { s = Helpers.aspectRatioScaler; } catch { s = 1f; }
                if (float.IsNaN(s) || float.IsInfinity(s) || s < 0.1f) s = 1f;
                float curH = GainSizeDim * s;
                Vector2 c = Vector2.zero;
                try { c = new Vector2(ui.x, (float)Screen.height - ui.y - curH / 2f); } catch { return; }
                if (float.IsNaN(c.x) || float.IsNaN(c.y) || float.IsInfinity(c.x) || float.IsInfinity(c.y)) return;
                // Screen-space smoothing: snap on first sight or large jumps
                // (teleport/respawn), otherwise damp anchor bob + sub-frame judder.
                try
                {
                    if (!sl.smInit) { sl.smC = c; sl.smInit = true; }
                    else
                    {
                        Vector2 dd = c - sl.smC;
                        if (dd.sqrMagnitude > SnapDistSqr) sl.smC = c;
                        else
                        {
                            float sdt = 0f;
                            try { sdt = AppDelta(); } catch { sdt = 0.016f; }
                            if (float.IsNaN(sdt) || float.IsInfinity(sdt) || sdt < 0f) sdt = 0.016f;
                            if (sdt > 0.1f) sdt = 0.1f;
                            float t = 1f - Mathf.Exp(-sdt * SmoothRate);
                            if (float.IsNaN(t) || float.IsInfinity(t) || t <= 0f || t > 1f) t = 1f;
                            sl.smC = sl.smC + dd * t;
                        }
                    }
                    c = sl.smC;
                }
                catch { }
                // Move CENTERS only, exactly like vanilla UIElement_TextBox.TickMe.
                // Sizes must stay as initialized (start 0x0 -> target 32px) so the
                // SQUISHY transition animates the pop-in. UpdateRectBasis here
                // would freeze all rects at 0x0 (current starts zero-size) and the
                // text would draw at zero scale forever.
                try
                {
                    Rect sr = sl.textRef.startRect;
                    sr.center = c;
                    sl.textRef.startRect = sr;
                    Rect tr = sl.textRef.targetRect;
                    tr.center = c;
                    sl.textRef.targetRect = tr;
                    Rect cr = sl.textRef.currentRect;
                    cr.center = c;
                    sl.textRef.currentRect = cr;
                }
                catch { }
                try { sl.textRef.SetColorMultiplier(new Color(1f, 1f, 1f, 1f)); } catch { }
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(PlayerController), "SetGainNotifyIcon")]
    internal static class Patch_PlayerController_SetGainNotifyIcon_P2
    {
        static bool Prefix(PlayerController __instance, IngredientTypes newIconType, int numGained)
        {
            try
            {
                if (ReferenceEquals(__instance, null)) return true;
                bool split = false;
                try { split = PlayerRegistry.IsP2Active && !SplitScreen.IsCinematicNow(); } catch { split = false; }
                if (!split) return true;
                PlayerController p2 = null;
                try { p2 = PlayerRegistry.P2; } catch { p2 = null; }
                if (ReferenceEquals(p2, null)) return true;

                bool pickerIsP2 = false;
                try
                {
                    if (ReferenceEquals(__instance, p2)) pickerIsP2 = true;
                    else
                    {
                        try { pickerIsP2 = P2InputGuard.IsP2Instance(__instance); } catch { }
                    }
                }
                catch { }
                // P2's own pickup scan calls PlayerController.instance (P1).AddItem,
                // so __instance is P1 even when P2 picked it up. The interaction
                // router knows whose tick is running.
                if (!pickerIsP2)
                {
                    try
                    {
                        PlayerController cur = P2WorldIconManager.GetCurrentInteractionPlayer();
                        if (!ReferenceEquals(cur, null) && !ReferenceEquals(p2, null) && ReferenceEquals(cur, p2)) pickerIsP2 = true;
                    }
                    catch { }
                }
                // P2-caught fish credits P1 explicitly (P2FishingPatch calls
                // p1.AddItem). Route the popup to the fisher's viewport.
                if (!pickerIsP2)
                {
                    try
                    {
                        if (!ReferenceEquals(P2FishingPatch.CurrentFisher, null) && !ReferenceEquals(p2, null) && ReferenceEquals(P2FishingPatch.CurrentFisher, p2)) pickerIsP2 = true;
                    }
                    catch { }
                }
                if (!pickerIsP2) return true;

                // Fail-open: only suppress the vanilla P1 popup when the P2 entry
                // was actually accepted. Otherwise let vanilla show as before.
                GameObject anchor = null;
                try { anchor = P2GainNotifyManager.ResolveP2Anchor(p2); } catch { anchor = null; }
                bool queued = false;
                try { queued = P2GainNotifyManager.ShowGain(newIconType, numGained, anchor); } catch { queued = false; }
                try
                {
                    bool anchorOk = P2GainNotifyManager.IsValidGO(anchor);
                    Debug.Log(string.Format("[P2Gain] route {0} x{1} anchorOk={2} queued={3}", newIconType, numGained, anchorOk, queued));
                }
                catch { }
                if (queued) return false;
                return true;
            }
            catch { return true; }
        }
    }
}
