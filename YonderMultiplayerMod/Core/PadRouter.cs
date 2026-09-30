using System;
using UnityEngine;

namespace YonderMultiplayerMod.Core
{
    /// <summary>
    /// Bind estavel pad -> personagem. Steam Input ON embaralha slots: quem apertar
    /// primeiro vira Joysticks[0] + Unity Joystick1. Hardcoded 0=P1,1=P2 quebra.
    /// PadRouter guarda no frame do join qual joystick realmente disparou (via
    /// Rewired Joystick[].GetButtonDown + Unity KeyCode.JoystickNButton) e amarra
    /// P2 a ele; P1 fica com KB + o pad sobrando. Lookup por stable id (Rewired
    /// joystick.id / guid / systemId quando disponivel) com fallback nome/indice.
    /// Usado por LocalInputSource e P2InputGuard para isolar Poll* do P1.
    /// net35 Unity 5.6, sem referencia estatica a Rewired.
    /// </summary>
    public static class PadRouter
    {
        private static readonly object _lock = new object();

        // binding
        private static bool _bound = false;
        private static int _p1RewiredIdx = -1;
        private static int _p2RewiredIdx = -1;
        private static int _p1UnitySlot = 0; // 1-based, 0 = unknown/disabled
        private static int _p2UnitySlot = 0;
        private static string _p1Name = "";
        private static string _p2Name = "";
        private static int _p1Id = -1;
        private static int _p2Id = -1;
        private static string _p1Guid = "";
        private static string _p2Guid = "";
        private static float _bindTime = 0f;
        private static string _bindSrc = "";

        private static string[] _unityNamesAtBind = null;

        private const float Deadzone = 0.2f;

        public static bool IsBound { get { try { lock (_lock) { return _bound; } } catch { return _bound; } } }
        public static int P1RewiredIdx { get { try { lock (_lock) { return _p1RewiredIdx; } } catch { return _p1RewiredIdx; } } }
        public static int P2RewiredIdx { get { try { lock (_lock) { return _p2RewiredIdx; } } catch { return _p2RewiredIdx; } } }
        public static int P1UnitySlot { get { try { lock (_lock) { return _p1UnitySlot; } } catch { return _p1UnitySlot; } } }
        public static int P2UnitySlot { get { try { lock (_lock) { return _p2UnitySlot; } } catch { return _p2UnitySlot; } } }

        public static void Reset()
        {
            try
            {
                lock (_lock)
                {
                    _bound = false;
                    _p1RewiredIdx = -1;
                    _p2RewiredIdx = -1;
                    _p1UnitySlot = 0;
                    _p2UnitySlot = 0;
                    _p1Name = "";
                    _p2Name = "";
                    _p1Id = -1;
                    _p2Id = -1;
                    _p1Guid = "";
                    _p2Guid = "";
                    _bindTime = 0f;
                    _bindSrc = "";
                    _unityNamesAtBind = null;
                }
                try { Debug.Log("[YonderMultiplayerMod] PadRouter reset"); } catch { }
            } catch { }
        }

        public static void BindAtJoin()
        {
            try
            {
                lock (_lock)
                {
                    if (_bound) return;
                }
                int fired = DetectFiringRewiredIndex();
                int firedUnity = DetectFiringUnitySlot(); // 1-based, 0=none
                string src = "";
                try { if (fired >= 0) src = "Rewired" + fired; else if (firedUnity > 0) src = "Unity" + firedUnity; else src = "heuristic"; } catch { src = "unknown"; }

                if (fired < 0 && firedUnity > 0) fired = firedUnity - 1;

                int count = GetRewiredJoystickCount();
                string[] names = GetUnityJoystickNames();
                int unityCount = 0;
                try { if (!ReferenceEquals(names, null)) unityCount = names.Length; } catch { unityCount = 0; }
                int effectiveCount = count;
                try { if (effectiveCount == 0 && unityCount > 0) effectiveCount = unityCount; } catch { }

                int p2Idx = -1;
                int p1Idx = -1;
                int p2UnitySlot = 0;
                int p1UnitySlot = 0;
                string p2Name = "";
                string p1Name = "";
                int p2Id = -1;
                int p1Id = -1;
                string p2Guid = "";
                string p1Guid = "";

                if (fired >= 0)
                {
                    p2Idx = fired;
                    if (effectiveCount >= 2)
                    {
                        p1Idx = (fired == 0) ? 1 : 0;
                        if (p1Idx >= effectiveCount) p1Idx = -1;
                        if (count > 0 && p1Idx >= count) p1Idx = -1;
                    }
                    else
                    {
                        p1Idx = -1;
                    }
                    // Unity slot correlation: only when we actually detected Unity firing, store real correlation
                    if (firedUnity > 0)
                    {
                        p2UnitySlot = firedUnity;
                        if (effectiveCount >= 2)
                        {
                            // other slot is the remaining one (2-pad case)
                            p1UnitySlot = (firedUnity == 1) ? 2 : 1;
                            if (p1UnitySlot > unityCount) p1UnitySlot = 0;
                        }
                    }
                    else
                    {
                        // No Unity detection — disable Unity fallback and rely on Rewired only (Steam names are distinct)
                        p2UnitySlot = 0;
                        p1UnitySlot = 0;
                    }
                }
                else
                {
                    if (effectiveCount >= 2) { p2Idx = 1; p1Idx = 0; }
                    else if (effectiveCount == 1) { p2Idx = 0; p1Idx = -1; }
                    else { p2Idx = -1; p1Idx = -1; }
                    // heuristic without firing: no Unity correlation known, keep 0 (Rewired-only)
                    p2UnitySlot = 0;
                    p1UnitySlot = 0;
                }

                try { if (p2Idx >= 0) { p2Name = GetRewiredJoystickName(p2Idx); if (string.IsNullOrEmpty(p2Name) && !ReferenceEquals(names, null) && p2Idx < names.Length) p2Name = names[p2Idx] ?? ""; p2Id = GetRewiredJoystickId(p2Idx); p2Guid = GetRewiredJoystickGuid(p2Idx); } } catch { }
                try { if (p1Idx >= 0) { p1Name = GetRewiredJoystickName(p1Idx); if (string.IsNullOrEmpty(p1Name) && !ReferenceEquals(names, null) && p1Idx < names.Length) p1Name = names[p1Idx] ?? ""; p1Id = GetRewiredJoystickId(p1Idx); p1Guid = GetRewiredJoystickGuid(p1Idx); } } catch { }

                if (p2Idx >= 0 && effectiveCount > 0 && p2Idx >= effectiveCount) p2Idx = effectiveCount - 1;
                if (p1Idx >= 0 && effectiveCount > 0 && p1Idx >= effectiveCount) p1Idx = -1;
                if (p2Idx >= 0 && count > 0 && p2Idx >= count) p2Idx = count - 1;
                if (p1Idx >= 0 && count > 0 && p1Idx >= count) p1Idx = -1;

                // Unity slot clamp to unityCount
                if (p2UnitySlot > unityCount) p2UnitySlot = 0;
                if (p1UnitySlot > unityCount) p1UnitySlot = 0;

                float now = 0f;
                try { now = Time.realtimeSinceStartup; } catch { try { now = Time.time; } catch { now = 0f; } }

                lock (_lock)
                {
                    _p1RewiredIdx = p1Idx;
                    _p2RewiredIdx = p2Idx;
                    _p1UnitySlot = p1UnitySlot;
                    _p2UnitySlot = p2UnitySlot;
                    _p1Name = p1Name ?? "";
                    _p2Name = p2Name ?? "";
                    _p1Id = p1Id;
                    _p2Id = p2Id;
                    _p1Guid = p1Guid ?? "";
                    _p2Guid = p2Guid ?? "";
                    _bindTime = now;
                    _bindSrc = src;
                    _unityNamesAtBind = names;
                    _bound = true;
                }

                try
                {
                    string unityStr = "";
                    try
                    {
                        if (!ReferenceEquals(names, null))
                            for (int i = 0; i < names.Length; i++) unityStr += "[" + i + "]=" + (names[i] ?? "null") + " ";
                    } catch { unityStr = "err"; }
                    string msg = string.Format("[YonderMultiplayerMod] PadRouter bound via {0} count={1} P1 idx={2} slot={3} id={4} name='{5}' guid='{6}' | P2 idx={7} slot={8} id={9} name='{10}' guid='{11}' | firedRewired={12} firedUnity={13} | unity={14}",
                        src, count, p1Idx, p1UnitySlot, p1Id, p1Name, p1Guid, p2Idx, p2UnitySlot, p2Id, p2Name, p2Guid, fired, firedUnity, unityStr);
                    try { Debug.Log(msg); } catch { }
                } catch { }
            } catch (Exception ex)
            {
                try { Debug.Log(string.Format("[YonderMultiplayerMod] PadRouter BindAtJoin falhou: {0}: {1}", ex.GetType().Name, ex.Message)); } catch { }
            }
        }

        public static void BindP2ToRewiredIndex(int rewiredIdx)
        {
            try
            {
                int count = GetRewiredJoystickCount();
                if (rewiredIdx < 0 || rewiredIdx >= count) return;
                int p1Idx = -1;
                if (count >= 2) p1Idx = (rewiredIdx == 0 ? 1 : 0);
                string p2Name = GetRewiredJoystickName(rewiredIdx);
                string p1Name = p1Idx >= 0 ? GetRewiredJoystickName(p1Idx) : "";
                int p2Id = GetRewiredJoystickId(rewiredIdx);
                int p1Id = p1Idx >= 0 ? GetRewiredJoystickId(p1Idx) : -1;
                string p2Guid = GetRewiredJoystickGuid(rewiredIdx);
                string p1Guid = p1Idx >= 0 ? GetRewiredJoystickGuid(p1Idx) : "";
                float now = 0f;
                try { now = Time.realtimeSinceStartup; } catch { now = 0f; }
                lock (_lock)
                {
                    _p1RewiredIdx = p1Idx;
                    _p2RewiredIdx = rewiredIdx;
                    _p1UnitySlot = 0;
                    _p2UnitySlot = 0;
                    _p1Name = p1Name ?? "";
                    _p2Name = p2Name ?? "";
                    _p1Id = p1Id;
                    _p2Id = p2Id;
                    _p1Guid = p1Guid ?? "";
                    _p2Guid = p2Guid ?? "";
                    _bindTime = now;
                    _bindSrc = "manual";
                    _bound = true;
                }
                try { Debug.Log(string.Format("[YonderMultiplayerMod] PadRouter manual bind P1 idx={0} P2 idx={1}", p1Idx, rewiredIdx)); } catch { }
            } catch { }
        }

        public static void Swap()
        {
            try
            {
                lock (_lock)
                {
                    if (!_bound) { try { Debug.Log("[YonderMultiplayerMod] PadRouter swap: not bound yet"); } catch { } return; }
                    int tmpIdx = _p1RewiredIdx; _p1RewiredIdx = _p2RewiredIdx; _p2RewiredIdx = tmpIdx;
                    int tmpSlot = _p1UnitySlot; _p1UnitySlot = _p2UnitySlot; _p2UnitySlot = tmpSlot;
                    string tmpN = _p1Name; _p1Name = _p2Name; _p2Name = tmpN;
                    int tmpId = _p1Id; _p1Id = _p2Id; _p2Id = tmpId;
                    string tmpG = _p1Guid; _p1Guid = _p2Guid; _p2Guid = tmpG;
                    try { _bindTime = Time.realtimeSinceStartup; } catch { }
                    _bindSrc = "swap";
                }
                try
                {
                    string msg = string.Format("[YonderMultiplayerMod] pads swapped P1 idx={0} slot={1} id={2} name='{3}' | P2 idx={4} slot={5} id={6} name='{7}'",
                        _p1RewiredIdx, _p1UnitySlot, _p1Id, _p1Name, _p2RewiredIdx, _p2UnitySlot, _p2Id, _p2Name);
                    try { Debug.Log(msg); } catch { }
                } catch { }
            } catch (Exception ex)
            {
                try { Debug.Log(string.Format("[YonderMultiplayerMod] PadRouter Swap falhou: {0}: {1}", ex.GetType().Name, ex.Message)); } catch { }
            }
        }

        public static string Dump()
        {
            try
            {
                string s = "";
                try
                {
                    lock (_lock)
                    {
                        s = string.Format("bound={0} src={1} t={2:F1} P1 idx={3} slot={4} id={5} guid={6} name='{7}' | P2 idx={8} slot={9} id={10} guid={11} name='{12}'",
                            _bound, _bindSrc, _bindTime, _p1RewiredIdx, _p1UnitySlot, _p1Id, _p1Guid, _p1Name, _p2RewiredIdx, _p2UnitySlot, _p2Id, _p2Guid, _p2Name);
                    }
                } catch { s = "dump err1"; }
                try
                {
                    int cnt = GetRewiredJoystickCount();
                    s += " | rewiredCount=" + cnt;
                    for (int i = 0; i < cnt && i < 4; i++)
                    {
                        try
                        {
                            string n = GetRewiredJoystickName(i);
                            int id = GetRewiredJoystickId(i);
                            s += string.Format(" J{0} id={1} '{2}'", i, id, n);
                        } catch { }
                    }
                } catch { }
                try
                {
                    string[] un = GetUnityJoystickNames();
                    if (!ReferenceEquals(un, null))
                    {
                        s += " | unity=[";
                        for (int i = 0; i < un.Length && i < 4; i++) s += i + ":" + (un[i] ?? "null") + " ";
                        s += "]";
                    }
                } catch { }
                return s;
            } catch { return "PadRouter Dump falhou"; }
        }

        // Resolve live Rewired index by stable id/guid/name (handles Steam reorder after bind)
        private static int ResolveLiveIdx(int storedIdx, int storedId, string storedName, string storedGuid)
        {
            try
            {
                int cnt = GetRewiredJoystickCount();
                if (cnt == 0) return storedIdx;
                // try id match
                if (storedId != -1)
                {
                    for (int i = 0; i < cnt; i++)
                    {
                        try
                        {
                            int curId = GetRewiredJoystickId(i);
                            if (curId == storedId) return i;
                        } catch { }
                    }
                }
                // guid match
                if (!string.IsNullOrEmpty(storedGuid))
                {
                    for (int i = 0; i < cnt; i++)
                    {
                        try
                        {
                            string curG = GetRewiredJoystickGuid(i);
                            if (!string.IsNullOrEmpty(curG) && curG == storedGuid) return i;
                        } catch { }
                    }
                }
                // name match (XInput Gamepad 1 vs 2 distinct)
                if (!string.IsNullOrEmpty(storedName))
                {
                    for (int i = 0; i < cnt; i++)
                    {
                        try
                        {
                            string curN = GetRewiredJoystickName(i);
                            if (!string.IsNullOrEmpty(curN) && curN == storedName) return i;
                        } catch { }
                    }
                }
                // fallback stored idx if in range
                if (storedIdx >= 0 && storedIdx < cnt) return storedIdx;
                return storedIdx;
            } catch { return storedIdx; }
        }

        // --- Query helpers for P1/P2 ---

        public static bool IsP1ButtonDown(int button)
        {
            try
            {
                bool bound = false; int sIdx = -1; int sId = -1; string sName = ""; string sGuid = ""; int uSlot = 0;
                try { lock (_lock) { bound = _bound; sIdx = _p1RewiredIdx; sId = _p1Id; sName = _p1Name; sGuid = _p1Guid; uSlot = _p1UnitySlot; } } catch { bound = _bound; sIdx = _p1RewiredIdx; }
                if (!bound) return RewiredBtnDown(0, button) || UnityBtnDown(1, button);
                if (sIdx < 0 && uSlot == 0) return false;
                int liveIdx = ResolveLiveIdx(sIdx, sId, sName, sGuid);
                if (liveIdx >= 0 && RewiredBtnDown(liveIdx, button)) return true;
                if (uSlot > 0 && UnityBtnDown(uSlot, button)) return true;
                return false;
            } catch { return false; }
        }

        public static bool IsP2ButtonDown(int button)
        {
            try
            {
                bool bound = false; int sIdx = -1; int sId = -1; string sName = ""; string sGuid = ""; int uSlot = 0;
                try { lock (_lock) { bound = _bound; sIdx = _p2RewiredIdx; sId = _p2Id; sName = _p2Name; sGuid = _p2Guid; uSlot = _p2UnitySlot; } } catch { bound = _bound; sIdx = _p2RewiredIdx; }
                if (!bound) return RewiredBtnDown(1, button) || UnityBtnDown(2, button);
                if (sIdx < 0 && uSlot == 0) return false;
                int liveIdx = ResolveLiveIdx(sIdx, sId, sName, sGuid);
                if (liveIdx >= 0 && RewiredBtnDown(liveIdx, button)) return true;
                if (uSlot > 0 && UnityBtnDown(uSlot, button)) return true;
                return false;
            } catch { return false; }
        }

        public static bool IsP1ButtonHeld(int button)
        {
            try
            {
                bool bound = false; int sIdx = -1; int sId = -1; string sName = ""; string sGuid = ""; int uSlot = 0;
                try { lock (_lock) { bound = _bound; sIdx = _p1RewiredIdx; sId = _p1Id; sName = _p1Name; sGuid = _p1Guid; uSlot = _p1UnitySlot; } } catch { bound = _bound; sIdx = _p1RewiredIdx; }
                if (!bound) return RewiredBtnHeld(0, button) || UnityBtnHeld(1, button);
                if (sIdx < 0 && uSlot == 0) return false;
                int liveIdx = ResolveLiveIdx(sIdx, sId, sName, sGuid);
                if (liveIdx >= 0 && RewiredBtnHeld(liveIdx, button)) return true;
                if (uSlot > 0 && UnityBtnHeld(uSlot, button)) return true;
                return false;
            } catch { return false; }
        }

        public static bool IsP2ButtonHeld(int button)
        {
            try
            {
                bool bound = false; int sIdx = -1; int sId = -1; string sName = ""; string sGuid = ""; int uSlot = 0;
                try { lock (_lock) { bound = _bound; sIdx = _p2RewiredIdx; sId = _p2Id; sName = _p2Name; sGuid = _p2Guid; uSlot = _p2UnitySlot; } } catch { bound = _bound; sIdx = _p2RewiredIdx; }
                if (!bound) return RewiredBtnHeld(1, button) || UnityBtnHeld(2, button);
                if (sIdx < 0 && uSlot == 0) return false;
                int liveIdx = ResolveLiveIdx(sIdx, sId, sName, sGuid);
                if (liveIdx >= 0 && RewiredBtnHeld(liveIdx, button)) return true;
                if (uSlot > 0 && UnityBtnHeld(uSlot, button)) return true;
                return false;
            } catch { return false; }
        }

        public static float GetP1Axis(int axisIdx)
        {
            try
            {
                bool bound = false; int sIdx = -1; int sId = -1; string sName = ""; string sGuid = "";
                try { lock (_lock) { bound = _bound; sIdx = _p1RewiredIdx; sId = _p1Id; sName = _p1Name; sGuid = _p1Guid; } } catch { bound = _bound; sIdx = _p1RewiredIdx; }
                if (!bound) return TryGetRewiredJoystickAxis(0, axisIdx);
                if (sIdx < 0) return float.NaN;
                int liveIdx = ResolveLiveIdx(sIdx, sId, sName, sGuid);
                if (liveIdx < 0) return float.NaN;
                float v = TryGetRewiredJoystickAxis(liveIdx, axisIdx);
                return v;
            } catch { return float.NaN; }
        }

        public static float GetP2Axis(int axisIdx)
        {
            try
            {
                bool bound = false; int sIdx = -1; int sId = -1; string sName = ""; string sGuid = "";
                try { lock (_lock) { bound = _bound; sIdx = _p2RewiredIdx; sId = _p2Id; sName = _p2Name; sGuid = _p2Guid; } } catch { bound = _bound; sIdx = _p2RewiredIdx; }
                if (!bound) return TryGetRewiredJoystickAxis(1, axisIdx);
                if (sIdx < 0) return float.NaN;
                int liveIdx = ResolveLiveIdx(sIdx, sId, sName, sGuid);
                if (liveIdx < 0) return float.NaN;
                float v = TryGetRewiredJoystickAxis(liveIdx, axisIdx);
                return v;
            } catch { return float.NaN; }
        }

        public static float GetP1MoveX()
        {
            try
            {
                float rw = GetP1Axis(0);
                if (!float.IsNaN(rw) && Math.Abs(rw) > 0.001f) return ApplyDeadzoneClamp(rw);
                float kb = 0f;
                try
                {
                    if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) kb -= 1f;
                    if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) kb += 1f;
                } catch { }
                return ApplyDeadzoneClamp(kb);
            } catch { return 0f; }
        }

        public static float GetP1MoveY()
        {
            try
            {
                float rw = GetP1Axis(1);
                if (!float.IsNaN(rw) && Math.Abs(rw) > 0.001f) return ApplyDeadzoneClamp(rw);
                float kb = 0f;
                try
                {
                    if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) kb -= 1f;
                    if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) kb += 1f;
                } catch { }
                return ApplyDeadzoneClamp(kb);
            } catch { return 0f; }
        }

        public static float GetP2MoveX()
        {
            try
            {
                float rw = GetP2Axis(0);
                if (!float.IsNaN(rw)) return ApplyDeadzoneClamp(rw);
                return 0f;
            } catch { return 0f; }
        }

        public static float GetP2MoveY()
        {
            try
            {
                float rw = GetP2Axis(1);
                if (!float.IsNaN(rw)) return ApplyDeadzoneClamp(rw);
                return 0f;
            } catch { return 0f; }
        }

        public static bool IsP1JumpDown()
        {
            try
            {
                if (Input.GetKeyDown(KeyCode.Space)) return true;
                if (IsP1ButtonDown(0)) return true;
                return false;
            } catch { return false; }
        }

        public static bool IsP2JumpDown()
        {
            try { if (IsP2ButtonDown(0)) return true; } catch { }
            return false;
        }

        private static int DetectFiringRewiredIndex()
        {
            try
            {
                int cnt = GetRewiredJoystickCount();
                for (int joy = 0; joy < cnt; joy++)
                {
                    for (int b = 0; b < 20; b++)
                    {
                        try { if (RewiredBtnDown(joy, b)) return joy; } catch { }
                    }
                    try
                    {
                        for (int a = 0; a < 6; a++)
                        {
                            float v = TryGetRewiredJoystickAxis(joy, a);
                            if (!float.IsNaN(v) && Math.Abs(v) > 0.6f) return joy;
                        }
                    } catch { }
                }
                return -1;
            } catch { return -1; }
        }

        private static int DetectFiringUnitySlot()
        {
            try
            {
                for (int slot = 1; slot <= 4; slot++)
                {
                    for (int b = 0; b < 20; b++)
                    {
                        try
                        {
                            int base0 = (int)KeyCode.Joystick1Button0 + (slot - 1) * 20;
                            KeyCode kc2 = (KeyCode)(base0 + b);
                            if (Input.GetKeyDown(kc2)) return slot;
                        } catch { }
                    }
                }
                return 0;
            } catch { return 0; }
        }

        private static bool UnityBtnDown(int unitySlot, int button)
        {
            try
            {
                if (unitySlot < 1 || unitySlot > 8) return false;
                int base0 = (int)KeyCode.Joystick1Button0 + (unitySlot - 1) * 20;
                KeyCode kc = (KeyCode)(base0 + button);
                return Input.GetKeyDown(kc);
            } catch { return false; }
        }

        private static bool UnityBtnHeld(int unitySlot, int button)
        {
            try
            {
                if (unitySlot < 1 || unitySlot > 8) return false;
                int base0 = (int)KeyCode.Joystick1Button0 + (unitySlot - 1) * 20;
                KeyCode kc = (KeyCode)(base0 + button);
                return Input.GetKey(kc);
            } catch { return false; }
        }

        private static bool RewiredBtnDown(int joyIdx, int btn)
        {
            try
            {
                Type t = Type.GetType("Rewired.ReInput, Rewired_Core");
                if (ReferenceEquals(t, null)) return false;
                System.Reflection.PropertyInfo cp = t.GetProperty("controllers");
                if (ReferenceEquals(cp, null)) return false;
                object co = cp.GetValue(null, null);
                if (ReferenceEquals(co, null)) return false;
                object sticks = null;
                try { var jp = co.GetType().GetProperty("Joysticks"); if (!ReferenceEquals(jp, null)) sticks = jp.GetValue(co, null); } catch { sticks = null; }
                if (ReferenceEquals(sticks, null)) return false;
                int count = 0; bool hasCount = false;
                try { var pCount = sticks.GetType().GetProperty("Count"); if (!ReferenceEquals(pCount, null)) { object c = pCount.GetValue(sticks, null); if (c is int) { count = (int)c; hasCount = true; } } } catch { }
                if (hasCount && joyIdx >= count) return false;
                object joy = null;
                try { var gi = sticks.GetType().GetMethod("get_Item", new Type[] { typeof(int) }); if (!ReferenceEquals(gi, null)) joy = gi.Invoke(sticks, new object[] { joyIdx }); } catch { joy = null; }
                if (ReferenceEquals(joy, null)) return false;
                try { var gbd = joy.GetType().GetMethod("GetButtonDown", new Type[] { typeof(int) }); if (!ReferenceEquals(gbd, null)) { object r = gbd.Invoke(joy, new object[] { btn }); if (r is bool && (bool)r) return true; } } catch { }
                return false;
            } catch { return false; }
        }

        private static bool RewiredBtnHeld(int joyIdx, int btn)
        {
            try
            {
                Type t = Type.GetType("Rewired.ReInput, Rewired_Core");
                if (ReferenceEquals(t, null)) return false;
                System.Reflection.PropertyInfo cp = t.GetProperty("controllers");
                if (ReferenceEquals(cp, null)) return false;
                object co = cp.GetValue(null, null);
                if (ReferenceEquals(co, null)) return false;
                object sticks = null;
                try { var jp = co.GetType().GetProperty("Joysticks"); if (!ReferenceEquals(jp, null)) sticks = jp.GetValue(co, null); } catch { sticks = null; }
                if (ReferenceEquals(sticks, null)) return false;
                int count = 0; bool hasCount = false;
                try { var pCount = sticks.GetType().GetProperty("Count"); if (!ReferenceEquals(pCount, null)) { object c = pCount.GetValue(sticks, null); if (c is int) { count = (int)c; hasCount = true; } } } catch { }
                if (hasCount && joyIdx >= count) return false;
                object joy = null;
                try { var gi = sticks.GetType().GetMethod("get_Item", new Type[] { typeof(int) }); if (!ReferenceEquals(gi, null)) joy = gi.Invoke(sticks, new object[] { joyIdx }); } catch { joy = null; }
                if (ReferenceEquals(joy, null)) return false;
                try { var gb = joy.GetType().GetMethod("GetButton", new Type[] { typeof(int) }); if (!ReferenceEquals(gb, null)) { object r = gb.Invoke(joy, new object[] { btn }); if (r is bool && (bool)r) return true; } } catch { }
                return false;
            } catch { return false; }
        }

        private static int GetRewiredJoystickCount()
        {
            try
            {
                Type t = Type.GetType("Rewired.ReInput, Rewired_Core");
                if (ReferenceEquals(t, null)) return 0;
                System.Reflection.PropertyInfo cp = t.GetProperty("controllers");
                if (ReferenceEquals(cp, null)) return 0;
                object co = cp.GetValue(null, null);
                if (ReferenceEquals(co, null)) return 0;
                object sticks = null;
                try { var jp = co.GetType().GetProperty("Joysticks"); if (!ReferenceEquals(jp, null)) sticks = jp.GetValue(co, null); } catch { sticks = null; }
                if (ReferenceEquals(sticks, null)) return 0;
                try { var pCount = sticks.GetType().GetProperty("Count"); if (!ReferenceEquals(pCount, null)) { object c = pCount.GetValue(sticks, null); if (c is int) return (int)c; } } catch { }
                return 0;
            } catch { return 0; }
        }

        private static string GetRewiredJoystickName(int idx)
        {
            try
            {
                Type t = Type.GetType("Rewired.ReInput, Rewired_Core");
                if (ReferenceEquals(t, null)) return "";
                System.Reflection.PropertyInfo cp = t.GetProperty("controllers");
                if (ReferenceEquals(cp, null)) return "";
                object co = cp.GetValue(null, null);
                if (ReferenceEquals(co, null)) return "";
                object sticks = null;
                try { var jp = co.GetType().GetProperty("Joysticks"); if (!ReferenceEquals(jp, null)) sticks = jp.GetValue(co, null); } catch { sticks = null; }
                if (ReferenceEquals(sticks, null)) return "";
                object joy = null;
                try { var gi = sticks.GetType().GetMethod("get_Item", new Type[] { typeof(int) }); if (!ReferenceEquals(gi, null)) joy = gi.Invoke(sticks, new object[] { idx }); } catch { joy = null; }
                if (ReferenceEquals(joy, null)) return "";
                try { var np = joy.GetType().GetProperty("name"); if (!ReferenceEquals(np, null)) { object n = np.GetValue(joy, null); if (n is string) return (string)n; } } catch { }
                try { var hp = joy.GetType().GetProperty("hardwareName"); if (!ReferenceEquals(hp, null)) { object n = hp.GetValue(joy, null); if (n is string) return (string)n; } } catch { }
                return "";
            } catch { return ""; }
        }

        private static int GetRewiredJoystickId(int idx)
        {
            try
            {
                Type t = Type.GetType("Rewired.ReInput, Rewired_Core");
                if (ReferenceEquals(t, null)) return -1;
                System.Reflection.PropertyInfo cp = t.GetProperty("controllers");
                if (ReferenceEquals(cp, null)) return -1;
                object co = cp.GetValue(null, null);
                if (ReferenceEquals(co, null)) return -1;
                object sticks = null;
                try { var jp = co.GetType().GetProperty("Joysticks"); if (!ReferenceEquals(jp, null)) sticks = jp.GetValue(co, null); } catch { sticks = null; }
                if (ReferenceEquals(sticks, null)) return -1;
                object joy = null;
                try { var gi = sticks.GetType().GetMethod("get_Item", new Type[] { typeof(int) }); if (!ReferenceEquals(gi, null)) joy = gi.Invoke(sticks, new object[] { idx }); } catch { joy = null; }
                if (ReferenceEquals(joy, null)) return -1;
                string[] cand = new string[] { "id", "Id", "systemId", "SystemId", "deviceId", "instanceGuid", "guid", "uniqueId" };
                for (int i = 0; i < cand.Length; i++)
                {
                    try
                    {
                        var p = joy.GetType().GetProperty(cand[i]);
                        if (ReferenceEquals(p, null)) continue;
                        object v = p.GetValue(joy, null);
                        if (v is int) return (int)v;
                        if (v is uint) return (int)(uint)v;
                        if (v is Guid) return ((Guid)v).GetHashCode();
                    } catch { }
                }
                try { string n = GetRewiredJoystickName(idx); if (!string.IsNullOrEmpty(n)) return n.GetHashCode(); } catch { }
                return -1;
            } catch { return -1; }
        }

        private static string GetRewiredJoystickGuid(int idx)
        {
            try
            {
                Type t = Type.GetType("Rewired.ReInput, Rewired_Core");
                if (ReferenceEquals(t, null)) return "";
                System.Reflection.PropertyInfo cp = t.GetProperty("controllers");
                if (ReferenceEquals(cp, null)) return "";
                object co = cp.GetValue(null, null);
                if (ReferenceEquals(co, null)) return "";
                object sticks = null;
                try { var jp = co.GetType().GetProperty("Joysticks"); if (!ReferenceEquals(jp, null)) sticks = jp.GetValue(co, null); } catch { sticks = null; }
                if (ReferenceEquals(sticks, null)) return "";
                object joy = null;
                try { var gi = sticks.GetType().GetMethod("get_Item", new Type[] { typeof(int) }); if (!ReferenceEquals(gi, null)) joy = gi.Invoke(sticks, new object[] { idx }); } catch { joy = null; }
                if (ReferenceEquals(joy, null)) return "";
                string[] cand = new string[] { "guid", "Guid", "systemGuid", "instanceGuid", "hardwareGuid", "uniqueId", "id" };
                for (int i = 0; i < cand.Length; i++)
                {
                    try
                    {
                        var p = joy.GetType().GetProperty(cand[i]);
                        if (ReferenceEquals(p, null)) continue;
                        object v = p.GetValue(joy, null);
                        if (v != null) return v.ToString();
                    } catch { }
                }
                return "";
            } catch { return ""; }
        }

        private static float TryGetRewiredJoystickAxis(int joyIdx, int axisIndex)
        {
            try
            {
                Type t = Type.GetType("Rewired.ReInput, Rewired_Core");
                if (ReferenceEquals(t, null)) return float.NaN;
                System.Reflection.PropertyInfo cp = t.GetProperty("controllers");
                if (ReferenceEquals(cp, null)) return float.NaN;
                object co = cp.GetValue(null, null);
                if (ReferenceEquals(co, null)) return float.NaN;
                object sticks = null;
                try { var jp = co.GetType().GetProperty("Joysticks"); if (!ReferenceEquals(jp, null)) sticks = jp.GetValue(co, null); } catch { sticks = null; }
                if (ReferenceEquals(sticks, null)) return float.NaN;
                int cnt = 0; bool has = false;
                try { var pc = sticks.GetType().GetProperty("Count"); if (!ReferenceEquals(pc, null)) { object c = pc.GetValue(sticks, null); if (c is int) { cnt = (int)c; has = true; } } } catch { }
                if (has && joyIdx >= cnt) return float.NaN;
                object joy = null;
                try { var gi = sticks.GetType().GetMethod("get_Item", new Type[] { typeof(int) }); if (!ReferenceEquals(gi, null)) joy = gi.Invoke(sticks, new object[] { joyIdx }); } catch { joy = null; }
                if (ReferenceEquals(joy, null)) return float.NaN;
                try { var ga = joy.GetType().GetMethod("GetAxis", new Type[] { typeof(int) }); if (!ReferenceEquals(ga, null)) { object r = ga.Invoke(joy, new object[] { axisIndex }); if (r is float) return (float)r; } } catch { }
                return float.NaN;
            } catch { return float.NaN; }
        }

        private static string[] GetUnityJoystickNames()
        {
            try { return Input.GetJoystickNames(); } catch { return null; }
        }

        private static float ApplyDeadzoneClamp(float v)
        {
            try
            {
                if (Math.Abs(v) < Deadzone) return 0f;
                return Mathf.Clamp(v, -1f, 1f);
            } catch { return 0f; }
        }
    }
}
