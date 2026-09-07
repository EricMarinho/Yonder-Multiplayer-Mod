using System;
using UnityEngine;

namespace YonderMultiplayerMod.Core
{
    /// <summary>
    /// Drive direto de locomocao do P2 via IInputSource, sem Harmony em PollInput.
    /// FixedUpdate injeta cachedHorInput/cachedVertInput e QueueJump no PlayerController P2.
    /// Pausa/menu => RemoveAllMovement. Nunca toca P1 nem InputController. net35 Unity 5.6 CLR2.
    /// </summary>
    public class CoopPlayer : MonoBehaviour
    {
        private IInputSource _source;
        private PlayerController _p2;
        private float _nextInteractTime;
        private float _nextLogTime;
        private Vector3 _lastPos;
        private bool _hasLastPos;

        public void Init(IInputSource source)
        {
            _source = source;
            try
            {
                _p2 = GetComponent<PlayerController>();
            }
            catch { _p2 = null; }
            _nextInteractTime = 0f;
            try { _nextLogTime = Time.realtimeSinceStartup + 1f; } catch { _nextLogTime = 1f; }
            _hasLastPos = false;
            _lastPos = Vector3.zero;
        }

        private void Awake()
        {
            try
            {
                if (ReferenceEquals(_p2, null)) _p2 = GetComponent<PlayerController>();
            }
            catch { }
            try { if (_nextLogTime == 0f) _nextLogTime = Time.realtimeSinceStartup + 1f; } catch { _nextLogTime = 1f; }
        }

        private void FixedUpdate()
        {
            try
            {
                if (ReferenceEquals(_source, null))
                {
                    TryStop();
                    return;
                }
                if (ReferenceEquals(_p2, null))
                {
                    try { _p2 = GetComponent<PlayerController>(); } catch { _p2 = null; }
                    if (ReferenceEquals(_p2, null))
                    {
                        return;
                    }
                }

                PlayerController p1 = null;
                PlayerController p2reg = null;
                try { p1 = PlayerRegistry.P1; } catch { p1 = null; }
                try { p2reg = PlayerRegistry.P2; } catch { p2reg = null; }

                if (ReferenceEquals(p1, null) || ReferenceEquals(p2reg, null))
                {
                    TryStop();
                    return;
                }
                // garantir que este componente ainda esta no P2 ativo
                if (!ReferenceEquals(p2reg, _p2))
                {
                    try { _p2 = p2reg; } catch { }
                }
                if (ReferenceEquals(_p2, null) || ReferenceEquals(_p2.gameObject, null))
                {
                    TryStop();
                    return;
                }

                if (ShouldPauseDrive())
                {
                    TryStop();
                    try { MaybeLogPause(); } catch { }
                    return;
                }

                float mx = 0f;
                float my = 0f;
                try { mx = _source.MoveX(); } catch { mx = 0f; }
                try { my = _source.MoveY(); } catch { my = 0f; }

                // Deadzone/clamp ja feito na source, mas garante clamp extra
                try
                {
                    mx = Mathf.Clamp(mx, -1f, 1f);
                    my = Mathf.Clamp(my, -1f, 1f);
                }
                catch { }

                // Aplica movimento no P2 pelos mesmos campos/metodos que P1 usa
                bool applied = false;
                try
                {
                    _p2.Action_SetHorVertAxis(mx, my);
                    applied = true;
                }
                catch { applied = false; }

                if (!applied)
                {
                    try
                    {
                        Type t = _p2.GetType();
                        System.Reflection.FieldInfo fHor = t.GetField("cachedHorInput", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                        System.Reflection.FieldInfo fVert = t.GetField("cachedVertInput", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                        if (!ReferenceEquals(fHor, null)) fHor.SetValue(_p2, mx);
                        if (!ReferenceEquals(fVert, null)) fVert.SetValue(_p2, my);
                    }
                    catch { }
                }

                bool jump = false;
                try { jump = _source.JumpDown(); } catch { jump = false; }
                if (jump)
                {
                    try
                    {
                        if (!ReferenceEquals(_p2.loco, null))
                        {
                            _p2.loco.QueueJump();
                        }
                        else
                        {
                            // fallback reflexao QueueJump via loco field
                            Type pt = _p2.GetType();
                            System.Reflection.FieldInfo locoField = pt.GetField("loco", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
                            if (!ReferenceEquals(locoField, null))
                            {
                                object locoObj = locoField.GetValue(_p2);
                                if (!ReferenceEquals(locoObj, null))
                                {
                                    System.Reflection.MethodInfo qj = locoObj.GetType().GetMethod("QueueJump");
                                    if (!ReferenceEquals(qj, null)) qj.Invoke(locoObj, null);
                                }
                            }
                        }
                    }
                    catch { }
                }

                bool interact = false;
                try { interact = _source.InteractDown(); } catch { interact = false; }
                if (interact)
                {
                    float now = 0f;
                    try { now = Time.realtimeSinceStartup; } catch { try { now = Time.time; } catch { now = 0f; } }
                    if (now >= _nextInteractTime)
                    {
                        _nextInteractTime = now + 0.2f;
                        // Neste WP nao implementa pickup, apenas debounce sem quebrar P1
                    }
                }

                try { MaybeLogDrive(mx, my); } catch { }
            }
            catch (Exception)
            {
                try { TryStop(); } catch { }
            }
        }

        private bool ShouldPauseDrive()
        {
            try
            {
                Type gcType = Type.GetType("GameController, Assembly-CSharp");
                if (ReferenceEquals(gcType, null))
                {
                    // fallback: tenta typeof via GetType de instancia existente
                    try
                    {
                        PlayerController p1 = PlayerRegistry.P1;
                        if (!ReferenceEquals(p1, null)) gcType = Type.GetType("GameController, Assembly-CSharp");
                    }
                    catch { }
                }
                if (ReferenceEquals(gcType, null))
                {
                    return false;
                }

                System.Reflection.PropertyInfo instProp = gcType.GetProperty("instance", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                if (ReferenceEquals(instProp, null)) return false;
                object inst = null;
                try { inst = instProp.GetValue(null, null); } catch { inst = null; }
                if (ReferenceEquals(inst, null)) return false;

                System.Reflection.MethodInfo getState = gcType.GetMethod("GetGameState", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
                if (ReferenceEquals(getState, null)) return false;
                object state = null;
                try { state = getState.Invoke(inst, null); } catch { state = null; }
                if (ReferenceEquals(state, null)) return false;
                string s = "";
                try { s = state.ToString(); } catch { s = ""; }
                // drive apenas em GAME; qualquer outro (GAME_PAUSED, FRONTEND, LOAD etc) pausa
                if (s == "GAME") 
                {
                    // ainda checa TimeController.IsGamePaused como redundancia
                    try
                    {
                        Type tcType = Type.GetType("TimeController, Assembly-CSharp");
                        if (!ReferenceEquals(tcType, null))
                        {
                            System.Reflection.PropertyInfo tcInstProp = tcType.GetProperty("instance", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                            if (!ReferenceEquals(tcInstProp, null))
                            {
                                object tcInst = tcInstProp.GetValue(null, null);
                                if (!ReferenceEquals(tcInst, null))
                                {
                                    System.Reflection.MethodInfo isPaused = tcType.GetMethod("IsGamePaused", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
                                    if (!ReferenceEquals(isPaused, null))
                                    {
                                        object pausedObj = isPaused.Invoke(tcInst, null);
                                        if (pausedObj is bool && (bool)pausedObj) return true;
                                    }
                                }
                            }
                        }
                    }
                    catch { }
                    return false;
                }
                return true;
            }
            catch
            {
                // fallback: assuma drive sempre (nao pausar) se reflexao falhar
                return false;
            }
        }

        private void MaybeLogPause()
        {
            try
            {
                float now = 0f;
                bool got = false;
                try { now = Time.realtimeSinceStartup; got = true; } catch { try { now = Time.time; got = true; } catch { got = false; now = 0f; } }
                if (got && now < _nextLogTime) return;
                try { _nextLogTime = now + 1f; } catch { _nextLogTime = now + 1f; }
                string state = "PAUSED";
                try
                {
                    Type gcType = Type.GetType("GameController, Assembly-CSharp");
                    if (!ReferenceEquals(gcType, null))
                    {
                        System.Reflection.PropertyInfo instProp = gcType.GetProperty("instance", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                        if (!ReferenceEquals(instProp, null))
                        {
                            object inst = instProp.GetValue(null, null);
                            if (!ReferenceEquals(inst, null))
                            {
                                System.Reflection.MethodInfo getState = gcType.GetMethod("GetGameState", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
                                if (!ReferenceEquals(getState, null))
                                {
                                    object st = getState.Invoke(inst, null);
                                    if (!ReferenceEquals(st, null)) state = st.ToString();
                                }
                            }
                        }
                    }
                }
                catch { }
                try { Debug.Log(string.Format("[YonderMultiplayerMod] CoopPlayer paused state={0}", state)); } catch { }
            }
            catch { }
        }

        private void MaybeLogDrive(float mx, float my)
        {
            try
            {
                float now = 0f;
                bool got = false;
                try { now = Time.realtimeSinceStartup; got = true; } catch { try { now = Time.time; got = true; } catch { got = false; now = 0f; } }
                if (got && now < _nextLogTime) return;
                try { _nextLogTime = now + 1f; } catch { }
                float cachedHor = 0f;
                float cachedVert = 0f;
                try
                {
                    Type t = _p2.GetType();
                    System.Reflection.FieldInfo fHor = t.GetField("cachedHorInput", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                    System.Reflection.FieldInfo fVert = t.GetField("cachedVertInput", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                    if (!ReferenceEquals(fHor, null))
                    {
                        object v = fHor.GetValue(_p2);
                        if (v is float) cachedHor = (float)v;
                    }
                    if (!ReferenceEquals(fVert, null))
                    {
                        object v2 = fVert.GetValue(_p2);
                        if (v2 is float) cachedVert = (float)v2;
                    }
                }
                catch { }
                Vector3 vel = Vector3.zero;
                try
                {
                    if (!ReferenceEquals(_p2.loco, null))
                    {
                        object locoObj = _p2.loco;
                        Type lt = locoObj.GetType();
                        System.Reflection.FieldInfo velField = lt.GetField("currentVel", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                        if (ReferenceEquals(velField, null)) velField = lt.GetField("velocity", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                        if (!ReferenceEquals(velField, null))
                        {
                            object vv = velField.GetValue(locoObj);
                            if (vv is Vector3) vel = (Vector3)vv;
                        }
                        else
                        {
                            System.Reflection.PropertyInfo velProp = lt.GetProperty("velocity", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                            if (!ReferenceEquals(velProp, null))
                            {
                                object vv = velProp.GetValue(locoObj, null);
                                if (vv is Vector3) vel = (Vector3)vv;
                            }
                        }
                    }
                }
                catch { }
                Vector3 pos = Vector3.zero;
                try { pos = _p2.transform.position; } catch { }
                float dPos = 0f;
                try
                {
                    if (_hasLastPos) dPos = Vector3.Distance(pos, _lastPos);
                    _lastPos = pos;
                    _hasLastPos = true;
                }
                catch { }
                try { Debug.Log(string.Format("[YonderMultiplayerMod] CoopPlayer drive mx={0:F2} my={1:F2} cachedHor={2:F2} cachedVert={3:F2} vel={4} dPos={5:F2} pos={6}", mx, my, cachedHor, cachedVert, vel, dPos, pos)); } catch { }
            }
            catch { }
        }

        private void TryStop()
        {
            try
            {
                if (!ReferenceEquals(_p2, null))
                {
                    try { _p2.RemoveAllMovement(); } catch { }
                    try
                    {
                        if (!ReferenceEquals(_p2.loco, null)) _p2.loco.RemoveAllMovement();
                    }
                    catch { }
                    // fallback zerar cached
                    try
                    {
                        Type t = _p2.GetType();
                        System.Reflection.FieldInfo fHor = t.GetField("cachedHorInput", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                        System.Reflection.FieldInfo fVert = t.GetField("cachedVertInput", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                        if (!ReferenceEquals(fHor, null)) fHor.SetValue(_p2, 0f);
                        if (!ReferenceEquals(fVert, null)) fVert.SetValue(_p2, 0f);
                    }
                    catch { }
                }
                else
                {
                    try
                    {
                        PlayerController p2r = PlayerRegistry.P2;
                        if (!ReferenceEquals(p2r, null)) p2r.RemoveAllMovement();
                    }
                    catch { }
                }
            }
            catch { }
        }
    }
}
