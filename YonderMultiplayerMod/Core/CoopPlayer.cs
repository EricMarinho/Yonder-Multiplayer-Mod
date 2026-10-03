using System;
using System.Reflection;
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
        private float _nextToolTime;
        private float _nextLogTime;
        private float _nextAnimLogTime;
        private System.Collections.Hashtable _prevBonePos;
        private System.Collections.Hashtable _prevRelPos;
        private bool _keeperKidsLogged;
        private float _prevIdleTime;
        private bool _hasPrevIdleTime;
        private float _prevWalkTime;
        private bool _hasPrevWalkTime;
        private Vector3 _lastPos;
        private bool _hasLastPos;
        private float _lastMx;
        private float _lastMy;
        private bool _hasLastDrive;
        private float _spawnTime;
        private float _nextGroundedRecoveryTime;
        private bool _jumpQueued;
        private bool _toolPrevQueued;
        private bool _toolNextQueued;
        private bool _useToolQueued;
        private bool _interactQueued;
        private bool _altInteractQueued;
        private bool _altStrictEdge;
        private bool _teleportQueued;
        private float _nextUseToolTime;

        public void Init(IInputSource source)
        {
            _source = source;
            try
            {
                _p2 = GetComponent<PlayerController>();
            }
            catch { _p2 = null; }
            _nextInteractTime = 0f;
            _nextToolTime = 0f;
            _nextUseToolTime = 0f;
            try { _nextLogTime = Time.realtimeSinceStartup + 1f; } catch { _nextLogTime = 1f; }
            _hasLastPos = false;
            _lastPos = Vector3.zero;
            _hasLastDrive = false;
            _lastMx = 0f;
            _lastMy = 0f;
            try { _spawnTime = Time.realtimeSinceStartup; } catch { _spawnTime = 0f; }
            try { _nextGroundedRecoveryTime = Time.realtimeSinceStartup + 1.5f; } catch { _nextGroundedRecoveryTime = 1.5f; }
            try { P2InputGuard.EnsurePatched(); } catch { }
            try { if (!ReferenceEquals(_p2, null)) P2InputGuard.RegisterP2(_p2); } catch { }
            try { WakeP2Animation(); } catch { }
        }

        private void WakeP2Animation()
        {
            try
            {
                if (ReferenceEquals(_p2, null)) return;
                Animation anim = null;
                try { anim = _p2.GetComponentInChildren<Animation>(); } catch { anim = null; }
                if (ReferenceEquals(anim, null)) try { anim = GetFieldUp(_p2, "anim") as Animation; } catch { anim = null; }
                if (ReferenceEquals(anim, null)) return;
                try { anim.enabled = true; } catch { }
                try { anim.cullingType = AnimationCullingType.AlwaysAnimate; } catch { }
                try
                {
                    foreach (AnimationState state in anim)
                    {
                        if (ReferenceEquals(state, null)) continue;
                        string n = "";
                        try { n = state.name; } catch { n = ""; }
                        if (!string.IsNullOrEmpty(n) && (n.Contains("Pose_") || n.Contains("Additive"))) continue;
                        try { state.enabled = true; } catch { }
                        try { state.speed = 1f; } catch { }
                    }
                }
                catch { }
                try { anim.Sample(); } catch { }
            }
            catch { }
        }

        private void Awake()
        {
            try
            {
                if (ReferenceEquals(_p2, null)) _p2 = GetComponent<PlayerController>();
            }
            catch { }
            try { if (_nextLogTime == 0f) _nextLogTime = Time.realtimeSinceStartup + 1f; } catch { _nextLogTime = 1f; }
            try { if (_spawnTime == 0f) _spawnTime = Time.realtimeSinceStartup; } catch { _spawnTime = 0f; }
            try { if (_nextGroundedRecoveryTime == 0f) _nextGroundedRecoveryTime = Time.realtimeSinceStartup + 1.5f; } catch { _nextGroundedRecoveryTime = 1.5f; }
            try { P2InputGuard.EnsurePatched(); } catch { }
            try { if (!ReferenceEquals(_p2, null)) P2InputGuard.RegisterP2(_p2); } catch { }
            try { if (!_hasLastDrive) { _hasLastDrive = false; _lastMx = 0f; _lastMy = 0f; } } catch { }
            try { WakeP2Animation(); } catch { }
        }

        private void FixedUpdate()
        {
            try
            {
                if (ReferenceEquals(_source, null))
                {
                    TryStop();
                    try { DropQueuedEdges(); } catch { }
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
                    try { DropQueuedEdges(); } catch { }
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
                    // Bordas discretas nunca sobrevivem a pausa: sem isto um Y
                    // enfileirado 1 frame antes de abrir um menu era reconsumido
                    // ao fechar, reabrindo o inventario (ou teleportando/usando
                    // tool) sem novo aperto. Mesmo principio do farmMode abaixo,
                    // cujos leitores sempre drenam as filas.
                    try { DropQueuedEdges(); } catch { }
                    try { MaybeLogPause(); } catch { }
                    return;
                }

                // Farm build mode (GRID_EDIT_MODE): while P2 participates (inside the farm),
                // P2 keeps walking (builder positioning needs movement) but discrete world
                // actions are suppressed — farm keys are consumed by P2FarmBuildPatch
                // OR-routing instead. Prevents tool swing on X (AttemptInteraction ->
                // UseSelecedTool fallback), jump, teleport, etc. When P2 roams OUTSIDE the
                // farm, suppression lifts and P2 acts on the world normally (farm polls
                // ignore outsiders). Queues are still drained by the readers below so
                // nothing fires on transitions.
                bool farmMode = false;
                try { farmMode = P2FarmBuildPatch.IsP2FarmParticipant(); } catch { farmMode = false; }

                // hover fix guarded by IsUmbrellaOpen (preserve 0.4 umbrella glide)
                try
                {
                    if (!ReferenceEquals(_p2.loco, null))
                    {
                        bool grounded = false;
                        try
                        {
                            FieldInfo bg = _p2.loco.GetType().GetField("bGrounded", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                            if (!ReferenceEquals(bg, null)) { object v = bg.GetValue(_p2.loco); if (v is bool) grounded = (bool)v; }
                        }
                        catch { }
                        bool isUmb = false;
                        try { isUmb = IsUmbrellaOpen(_p2); } catch { isUmb = false; }
                        if (isUmb)
                        {
                            try { _nextGroundedRecoveryTime = Time.realtimeSinceStartup + 1.5f; } catch { }
                        }
                        else if (grounded)
                        {
                            try
                            {
                                FieldInfo acF2 = _p2.loco.GetType().GetField("airControl", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                                if (!ReferenceEquals(acF2, null)) try { acF2.SetValue(_p2.loco, 0.5f); } catch { }
                            }
                            catch { }
                            try
                            {
                                FieldInfo earlyF = _p2.loco.GetType().GetField("bAllowGravityEarlyOut", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                                if (!ReferenceEquals(earlyF, null)) try { earlyF.SetValue(_p2.loco, false); } catch { }
                            }
                            catch { }
                            try { _nextGroundedRecoveryTime = Time.realtimeSinceStartup + 1.5f; } catch { }
                        }
                        else
                        {
                            // static kinematic fallback: se sem chao por >1.5s apos spawn, força re-enable e Move down para colar
                            try
                            {
                                float now = 0f;
                                try { now = Time.realtimeSinceStartup; } catch { try { now = Time.time; } catch { now = 0f; } }
                                if (now >= _nextGroundedRecoveryTime)
                                {
                                    _nextGroundedRecoveryTime = now + 1.0f;
                                    bool didFix = false;
                                    // garante CC e loco enabled e bGravity/bStasis sane
                                    try
                                    {
                                        if (!ReferenceEquals(_p2.loco, null))
                                        {
                                            try { ((Behaviour)_p2.loco).enabled = true; _p2.loco.enabled = true; } catch { }
                                            try { _p2.loco.bGravity = true; _p2.loco.bAllowGravityEarlyOut = false; } catch { }
                                        }
                                    }
                                    catch { }
                                    try { ((Behaviour)_p2).enabled = true; _p2.enabled = true; } catch { }
                                    try
                                    {
                                        Type at = typeof(Actor);
                                        FieldInfo fb = at.GetField("bStasis", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                                        if (!ReferenceEquals(fb, null)) try { fb.SetValue(_p2, false); } catch { }
                                        fb = at.GetField("bAutoStasis", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                                        if (!ReferenceEquals(fb, null)) try { fb.SetValue(_p2, false); } catch { }
                                        FieldInfo fa = at.GetField("bActorActive", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                                        if (!ReferenceEquals(fa, null)) try { fa.SetValue(_p2, true); } catch { }
                                        FieldInfo fp = at.GetField("bPostInit", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                                        if (!ReferenceEquals(fp, null)) try { fp.SetValue(_p2, true); } catch { }
                                    }
                                    catch { }
                                    // garante UpdateController
                                    try
                                    {
                                        UpdateController uc = SingletonSubController<UpdateController>.instance;
                                        if (!ReferenceEquals(uc, null))
                                        {
                                            bool already = false;
                                            try
                                            {
                                                FieldInfo fFixed = typeof(UpdateController).GetField("fixedUpdates", BindingFlags.NonPublic | BindingFlags.Instance);
                                                if (!ReferenceEquals(fFixed, null))
                                                {
                                                    object lo = fFixed.GetValue(uc);
                                                    System.Collections.IList ll = lo as System.Collections.IList;
                                                    if (!ReferenceEquals(ll, null))
                                                    {
                                                        for (int i = 0; i < ll.Count; i++)
                                                        {
                                                            try
                                                            {
                                                                object h = ll[i];
                                                                if (ReferenceEquals(h, null)) continue;
                                                                FieldInfo bf = h.GetType().GetField("behaviour", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                                                                if (ReferenceEquals(bf, null)) bf = h.GetType().GetField("behaviour");
                                                                if (ReferenceEquals(bf, null)) continue;
                                                                object beh = bf.GetValue(h);
                                                                if (ReferenceEquals(beh, _p2)) { already = true; break; }
                                                            }
                                                            catch { }
                                                        }
                                                    }
                                                }
                                            }
                                            catch { }
                                            if (!already)
                                            {
                                                try { uc.Add(_p2); didFix = true; } catch { }
                                                try { Debug.Log("[YonderMultiplayerMod] CoopPlayer recovery Add(P2) forced"); } catch { }
                                            }
                                            try
                                            {
                                                FieldInfo fToggle = typeof(UpdateController).GetField("bToggleTicking", BindingFlags.NonPublic | BindingFlags.Instance);
                                                if (!ReferenceEquals(fToggle, null))
                                                {
                                                    object v = fToggle.GetValue(uc);
                                                    if (v is bool && !(bool)v) { fToggle.SetValue(uc, true); didFix = true; }
                                                }
                                            }
                                            catch { }
                                        }
                                    }
                                    catch { }
                                    // tenta rewiring CC se necessário
                                    try
                                    {
                                        if (!ReferenceEquals(_p2.loco, null))
                                        {
                                            FieldInfo ccF = _p2.loco.GetType().GetField("cc", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                                            CharacterController ccFld = null;
                                            if (!ReferenceEquals(ccF, null)) { try { object o = ccF.GetValue(_p2.loco); ccFld = o as CharacterController; } catch { } }
                                            CharacterController ccGO = null;
                                            try { ccGO = _p2.GetComponent<CharacterController>(); } catch { }
                                            if (ReferenceEquals(ccFld, null) && !ReferenceEquals(ccGO, null) && !ReferenceEquals(ccF, null))
                                            {
                                                try { ccF.SetValue(_p2.loco, ccGO); ccFld = ccGO; didFix = true; } catch { }
                                            }
                                            if (!ReferenceEquals(ccFld, null)) try { ccFld.enabled = true; } catch { }
                                            if (!ReferenceEquals(ccGO, null)) try { ccGO.enabled = true; } catch { }
                                        }
                                    }
                                    catch { }
                                    // força Move para colar no chao (cc so cola apos Move)
                                    try
                                    {
                                        CharacterController ccMove = null;
                                        try { ccMove = _p2.GetComponent<CharacterController>(); } catch { ccMove = null; }
                                        if (ReferenceEquals(ccMove, null) && !ReferenceEquals(_p2.loco, null)) try { ccMove = _p2.loco.cc; } catch { }
                                        if (!ReferenceEquals(ccMove, null) && ccMove.enabled)
                                        {
                                            try { ccMove.Move(Vector3.down * 0.5f); didFix = true; } catch { }
                                        }
                                    }
                                    catch { }
                                    try
                                    {
                                        CharacterController ccDbg = null;
                                        try { ccDbg = _p2.GetComponent<CharacterController>(); } catch { }
                                        if (ReferenceEquals(ccDbg, null) && !ReferenceEquals(_p2.loco, null)) try { ccDbg = _p2.loco.cc; } catch { }
                                        string ccIsG = "na"; string locoIsG = "na";
                                        try { if (!ReferenceEquals(ccDbg, null)) ccIsG = ccDbg.isGrounded.ToString(); } catch { }
                                        try { if (!ReferenceEquals(_p2.loco, null)) locoIsG = _p2.loco.bGrounded.ToString(); } catch { }
                                        try { Debug.Log(string.Format("[YonderMultiplayerMod] CoopPlayer grounded recovery didFix={0} cc.isGrounded={1} loco.bGrounded={2} pos={3}", didFix, ccIsG, locoIsG, _p2.transform.position)); } catch { }
                                    }
                                    catch { }
                                }
                            }
                            catch { }
                        }
                    }
                }
                catch { }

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
                    try { P2InputGuard.BeginCoopDrive(); } catch { }
                    _p2.Action_SetHorVertAxis(mx, my);
                    applied = true;
                }
                catch { applied = false; }
                finally { try { P2InputGuard.EndCoopDrive(); } catch { } }

                if (!applied)
                {
                    try
                    {
                        Type t = _p2.GetType();
                        System.Reflection.FieldInfo fHor = t.GetField("cachedHorInput", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                        System.Reflection.FieldInfo fVert = t.GetField("cachedVertInput", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                        try { P2InputGuard.BeginCoopDrive(); } catch { }
                        if (!ReferenceEquals(fHor, null)) fHor.SetValue(_p2, mx);
                        if (!ReferenceEquals(fVert, null)) fVert.SetValue(_p2, my);
                    }
                    catch { }
                    finally { try { P2InputGuard.EndCoopDrive(); } catch { } }
                }

                try { _lastMx = mx; _lastMy = my; _hasLastDrive = true; } catch { }

                bool jump = false;
                try { jump = _jumpQueued; _jumpQueued = false; } catch { jump = false; }
                // fallback direct poll if queue missed (e.g., Update throttled)
                try { if (!jump) jump = _source.JumpDown(); } catch { }
                if (jump && !farmMode)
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

                // garantir P2 nunca fique em stasis (streaming pode religar)
                try
                {
                    bool st = false;
                    try
                    {
                        MethodInfo gm = _p2.GetType().GetMethod("GetStasis", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                        if (!ReferenceEquals(gm, null)) { object r = gm.Invoke(_p2, null); if (r is bool) st = (bool)r; }
                    }
                    catch { }
                    if (st) try { _p2.SetStasis(false); } catch { }
                }
                catch { }

                bool didInteractThisFrame = false;
                bool didAltThisFrame = false;
                bool interact = false;
                try { interact = _interactQueued; _interactQueued = false; } catch { interact = false; }
                try { if (!interact) interact = _source.InteractDown(); } catch { }
                if (interact && !farmMode)
                {
                    didInteractThisFrame = true;
                    float now = 0f;
                    try { now = Time.realtimeSinceStartup; } catch { try { now = Time.time; } catch { now = 0f; } }
                    if (now >= _nextInteractTime)
                    {
                        _nextInteractTime = now + 0.2f;
                        bool res = false;
                        try { res = _p2.AttemptInteraction(); } catch { res = false; }
                        try { Debug.Log(string.Format("[YonderMultiplayerMod] P2 interact res={0}", res)); } catch { try { Debug.Log("[YonderMultiplayerMod] P2 interact"); } catch { } }
                        if (res)
                        {
                            try { _nextUseToolTime = now + 0.45f; } catch { }
                            try { _useToolQueued = false; } catch { }
                        }
                    }
                    else
                    {
                        try { _useToolQueued = false; } catch { }
                    }
                }

                bool altInteract = false;
                bool altStrict = false;
                try { altInteract = _altInteractQueued; _altInteractQueued = false; altStrict = _altStrictEdge; _altStrictEdge = false; } catch { altInteract = false; altStrict = false; }
                try
                {
                    if (!altInteract)
                    {
                        try { altInteract = _source.AltInteractDown(); } catch { altInteract = false; }
                        if (altInteract)
                        {
                            // Fallback de leitura direta (fila perdida): bordas nao sao
                            // confiaveis no FixedUpdate, valida por nivel segurado.
                            try { altStrict = P2InventoryPatch.CheckStrictP2YHeld(); } catch { altStrict = false; }
                        }
                    }
                }
                catch { }
                if (altInteract && !farmMode)
                {
                    didAltThisFrame = true;
                    float now2 = 0f;
                    try { now2 = Time.realtimeSinceStartup; } catch { try { now2 = Time.time; } catch { now2 = 0f; } }
                    if (now2 >= _nextInteractTime)
                    {
                        _nextInteractTime = now2 + 0.2f;
                        bool altRes = false;
                        try { altRes = _p2.AttemptAlternativeInteraction(); } catch { altRes = false; }
                        try { Debug.Log(string.Format("[YonderMultiplayerMod] P2 alt interact res={0}", altRes)); } catch { try { Debug.Log("[YonderMultiplayerMod] P2 alt interact"); } catch { } }
                        if (altRes)
                        {
                            // Y pickup must never re-place on the next frame: arm the same
                            // useTool cooldown as the X-path and drop any queued useTool.
                            try { _nextUseToolTime = now2 + 0.45f; } catch { }
                            try { _useToolQueued = false; } catch { }
                        }
                        else if (altStrict)
                        {
                            // Single-fire: este e o UNICO AttemptAlternativeInteraction
                            // do gesto (o PollP2Trigger nao tenta mais). So abre o
                            // inventario quando o alt falha — prioridade alt-primeiro.
                            try { P2InventoryPatch.RequestP2Inventory(); } catch { }
                        }
                    }
                    else
                    {
                        try { _useToolQueued = false; } catch { }
                    }
                }

                bool toolPrev = false;
                try { toolPrev = _toolPrevQueued; _toolPrevQueued = false; } catch { toolPrev = false; }
                try { if (!toolPrev) toolPrev = _source.ToolPrevDown(); } catch { }
                if (toolPrev && !farmMode)
                {
                    float now3 = 0f;
                    try { now3 = Time.realtimeSinceStartup; } catch { try { now3 = Time.time; } catch { now3 = 0f; } }
                    if (now3 >= _nextToolTime)
                    {
                        _nextToolTime = now3 + 0.2f;
                        try { _p2.ScrollSelectTool(-1); } catch { }
                        try { Debug.Log("[YonderMultiplayerMod] P2 tool prev"); } catch { }
                    }
                }
                bool toolNext = false;
                try { toolNext = _toolNextQueued; _toolNextQueued = false; } catch { toolNext = false; }
                try { if (!toolNext) toolNext = _source.ToolNextDown(); } catch { }
                if (toolNext && !farmMode)
                {
                    float now4 = 0f;
                    try { now4 = Time.realtimeSinceStartup; } catch { try { now4 = Time.time; } catch { now4 = 0f; } }
                    if (now4 >= _nextToolTime)
                    {
                        _nextToolTime = now4 + 0.2f;
                        try { _p2.ScrollSelectTool(1); } catch { }
                        try { Debug.Log("[YonderMultiplayerMod] P2 tool next"); } catch { }
                    }
                }
                bool useTool = false;
                try { useTool = _useToolQueued; _useToolQueued = false; } catch { useTool = false; }
                try { if (!useTool) useTool = _source.UseToolDown(); } catch { }
                if (useTool && !farmMode)
                {
                    if (didInteractThisFrame || didAltThisFrame)
                    {
                        try { Debug.Log("[YonderMultiplayerMod] P2 useTool suppressed by interact this frame"); } catch { }
                    }
                    else
                    {
                        float nowU = 0f;
                        try { nowU = Time.realtimeSinceStartup; } catch { try { nowU = Time.time; } catch { nowU = 0f; } }
                        if (nowU < _nextUseToolTime)
                        {
                            try { Debug.Log("[YonderMultiplayerMod] P2 useTool suppressed by cooldown"); } catch { }
                        }
                        else
                        {
                            bool resU = false;
                            try { resU = _p2.UseSelecedTool(); } catch { resU = false; }
                            try { if (resU) Debug.Log(string.Format("[YonderMultiplayerMod] P2 useTool res={0}", resU)); } catch { }
                            if (resU)
                            {
                                try { _nextUseToolTime = nowU + 0.45f; } catch { }
                            }
                            else
                            {
                                try { _nextUseToolTime = nowU + 0.15f; } catch { }
                            }
                        }
                    }
                }

                bool teleport = false;
                try { teleport = _teleportQueued; _teleportQueued = false; } catch { teleport = false; }
                try { if (!teleport) teleport = _source.TeleportDown(); } catch { }
                if (teleport && !farmMode)
                {
                    try { CoopTeleport.TryTeleportToOther(_p2); } catch { }
                }

                try { MaybeLogDrive(mx, my); } catch { }
                try { MaybeLogAnimState(); } catch { }
            }
            catch (Exception)
            {
                try { TryStop(); } catch { }
            }
        }

        private void Update()
        {
            try
            {
                if (ReferenceEquals(_p2, null)) return;
                if (ReferenceEquals(_source, null)) return;
                if (ShouldPauseDrive()) return;
                if (!_hasLastDrive) return;
                // Late re-assert pós-vanilla: garante que Action_SetHorVertAxis do P2 não foi sobrescrito por P1 input
                try
                {
                    try { P2InputGuard.BeginCoopDrive(); } catch { }
                    try { _p2.Action_SetHorVertAxis(_lastMx, _lastMy); } catch { }
                }
                catch
                {
                    try
                    {
                        Type t = _p2.GetType();
                        System.Reflection.FieldInfo fHor = t.GetField("cachedHorInput", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                        System.Reflection.FieldInfo fVert = t.GetField("cachedVertInput", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                        if (!ReferenceEquals(fHor, null)) fHor.SetValue(_p2, _lastMx);
                        if (!ReferenceEquals(fVert, null)) fVert.SetValue(_p2, _lastMy);
                    }
                    catch { }
                }
                finally { try { P2InputGuard.EndCoopDrive(); } catch { } }

                // Best practice vanilla: queue discrete inputs at Update rate (GetKeyDown is per-frame) then consume in FixedUpdate
                try
                {
                    bool j = false; try { j = _source.JumpDown(); } catch { j = false; }
                    if (j) _jumpQueued = true;
                }
                catch { }
                try
                {
                    bool tp = false; try { tp = _source.ToolPrevDown(); } catch { tp = false; }
                    if (tp) _toolPrevQueued = true;
                }
                catch { }
                try
                {
                    bool tn = false; try { tn = _source.ToolNextDown(); } catch { tn = false; }
                    if (tn) _toolNextQueued = true;
                }
                catch { }
                try
                {
                    bool ut = false; try { ut = _source.UseToolDown(); } catch { ut = false; }
                    if (ut) _useToolQueued = true;
                }
                catch { }
                try
                {
                    bool it = false; try { it = _source.InteractDown(); } catch { it = false; }
                    if (it) _interactQueued = true;
                }
                catch { }
                try
                {
                    bool at = false; try { at = _source.AltInteractDown(); } catch { at = false; }
                    if (at)
                    {
                        try { _altInteractQueued = true; } catch { }
                        // Validacao strict anti-aliasing no Update (borda valida
                        // aqui): consumida no FixedUpdate para pedir inventario so
                        // quando o Y for mesmo do P2.
                        try { _altStrictEdge = P2InventoryPatch.CheckStrictP2YEdge(); } catch { _altStrictEdge = false; }
                    }
                }
                catch { }
                try
                {
                    bool tp2 = false; try { tp2 = _source.TeleportDown(); } catch { tp2 = false; }
                    if (tp2) _teleportQueued = true;
                }
                catch { }

                // Native AlwaysAnimate only — manual advance disabled to prevent 2x post-interaction
                try
                {
                    Animation a = null;
                    try { a = _p2.anim; } catch { a = null; }
                    if (!ReferenceEquals(a, null))
                    {
                        try { if (a.cullingType != AnimationCullingType.AlwaysAnimate) a.cullingType = AnimationCullingType.AlwaysAnimate; } catch { }
                    }
                }
                catch { }
            }
            catch { }
        }

        private static FieldInfo _fHeldItemTypeLeftP2;
        private static bool IsUmbrellaOpen(PlayerController pc)
        {
            if (ReferenceEquals(pc, null)) return false;
            try
            {
                if (ReferenceEquals(_fHeldItemTypeLeftP2, null))
                {
                    try { _fHeldItemTypeLeftP2 = typeof(PlayerController).GetField("heldItemTypeLeft", BindingFlags.NonPublic | BindingFlags.Instance); } catch { _fHeldItemTypeLeftP2 = null; }
                }
                if (ReferenceEquals(_fHeldItemTypeLeftP2, null)) return false;
                object v = _fHeldItemTypeLeftP2.GetValue(pc);
                int iv = -1;
                try { iv = (int)v; } catch { try { iv = (int)(PlayerController.HeldItemLeft)v; } catch { return false; } }
                return iv == 3;
            }
            catch { return false; }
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
                    // congela P2 durante cinematic (dialogo/fishing/teleport/compass): P2 cam escondida via HideP2Camera
                    try { if (SplitScreen.IsCinematicNow()) return true; } catch { }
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

        private static object GetFieldUp(object obj, string name)
        {
            try
            {
                if (ReferenceEquals(obj, null)) return null;
                Type t = obj.GetType();
                while (!ReferenceEquals(t, null))
                {
                    System.Reflection.FieldInfo f = null;
                    try { f = t.GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance); } catch { f = null; }
                    if (!ReferenceEquals(f, null))
                    {
                        try { return f.GetValue(obj); } catch { return null; }
                    }
                    try { t = t.BaseType; } catch { return null; }
                }
            }
            catch { }
            return null;
        }

        // Task 1 diagnostic: samples visual-side anim state every 5s regardless of movement
        private void MaybeLogAnimState()
        {
            try
            {
                float now = 0f;
                bool got = false;
                try { now = Time.realtimeSinceStartup; got = true; } catch { try { now = Time.time; got = true; } catch { got = false; now = 0f; } }
                if (got && now < _nextAnimLogTime) return;
                try { _nextAnimLogTime = now + 5f; } catch { }
                if (ReferenceEquals(_p2, null)) return;
                string peA = "?";
                string peM = "?";
                string mw = "?";
                try { object o = GetFieldUp(_p2, "pe_Action"); if (!ReferenceEquals(o, null)) peA = o.ToString(); } catch { peA = "err"; }
                try { object o = GetFieldUp(_p2, "pe_Movement"); if (!ReferenceEquals(o, null)) peM = o.ToString(); } catch { peM = "err"; }
                try { object o = GetFieldUp(_p2, "moveWeight"); if (!ReferenceEquals(o, null)) mw = o.ToString(); } catch { mw = "err"; }
                Animation anim = null;
                try { anim = _p2.anim; } catch { anim = null; }
                if (ReferenceEquals(anim, null))
                {
                    try { anim = GetFieldUp(_p2, "anim") as Animation; } catch { anim = null; }
                }
                string owner = "null";
                string en = "?";
                string cull = "?";
                string states = "";
                string animClock = "?";
                try
                {
                    if (!ReferenceEquals(anim, null))
                    {
                        try { if (!ReferenceEquals(anim.gameObject, null)) owner = anim.gameObject.name; } catch { owner = "?"; }
                        try { en = anim.enabled ? "en" : "dis"; } catch { }
                        try { cull = anim.cullingType.ToString(); } catch { }
                        try
                        {
                            int shown = 0;
                            foreach (AnimationState st in anim)
                            {
                                try
                                {
                                    if (ReferenceEquals(st, null)) continue;
                                    if (st.weight < 0.01f && !st.enabled) continue;
                                    string nm = "?";
                                    try { nm = st.name; } catch { }
                                    string w = "?";
                                    try { w = st.weight.ToString("F2"); } catch { }
                                    string sEn = "?";
                                    try { sEn = st.enabled ? "en" : "dis"; } catch { }
                                    string spd = "?";
                                    try { spd = st.speed.ToString("F2"); } catch { }
                                    string ply = "?";
                                    try { ply = anim.IsPlaying(st.name) ? "PLAY" : "stop"; } catch { }
                                    if (states.Length > 0) states = states + "|";
                                    states = states + nm + ":" + w + ":" + sEn + ":sp" + spd + ":" + ply;
                                    shown++;
                                    if (shown >= 8) break;
                                }
                                catch { }
                            }
                            if (states.Length == 0) states = "none-active";
                        }
                        catch { states = "enum-err"; }
                        // AnimClock probe: does the keeper Animation's clock advance? (Step A - Walk+Idle + NaN)
                        try
                        {
                            int cc = -1;
                            try { cc = anim.GetClipCount(); } catch { }
                            AnimationState walkSt = null;
                            AnimationState idleSt = null;
                            try { walkSt = anim[StringLibrary.Walk]; } catch { walkSt = null; }
                            try { idleSt = anim[StringLibrary.Idle]; } catch { idleSt = null; }
                            string walkT = "?", walkLen = "?", walkN = "?", walkSp = "?", walkWt = "?";
                            string idleT = "?", idleLen = "?", idleN = "?", idleSp = "?", idleWt = "?";
                            float tWalk = float.NaN, tIdle = float.NaN;
                            try
                            {
                                if (!ReferenceEquals(walkSt, null))
                                {
                                    try { tWalk = walkSt.time; walkT = tWalk.ToString("F3"); } catch { }
                                    try { float l = -1f; try { if (!ReferenceEquals(walkSt.clip, null)) l = walkSt.clip.length; } catch { } walkLen = l.ToString("F3"); } catch { }
                                    try { walkN = walkSt.normalizedTime.ToString("F3"); } catch { }
                                    try { walkSp = walkSt.speed.ToString("F2"); } catch { }
                                    try { walkWt = walkSt.weight.ToString("F2"); } catch { }
                                }
                                else walkT = "no-walk";
                            }
                            catch { }
                            try
                            {
                                if (!ReferenceEquals(idleSt, null))
                                {
                                    try { tIdle = idleSt.time; idleT = tIdle.ToString("F3"); } catch { }
                                    try { float l = -1f; try { if (!ReferenceEquals(idleSt.clip, null)) l = idleSt.clip.length; } catch { } idleLen = l.ToString("F3"); } catch { }
                                    try { idleN = idleSt.normalizedTime.ToString("F3"); } catch { }
                                    try { idleSp = idleSt.speed.ToString("F2"); } catch { }
                                    try { idleWt = idleSt.weight.ToString("F2"); } catch { }
                                }
                                else idleT = "no-idle";
                            }
                            catch { }
                            string dtW = "first", dtI = "first";
                            try
                            {
                                if (_hasPrevWalkTime && !float.IsNaN(tWalk) && !float.IsNaN(_prevWalkTime)) dtW = (tWalk - _prevWalkTime).ToString("F3");
                                if (!float.IsNaN(tWalk)) { _prevWalkTime = tWalk; _hasPrevWalkTime = true; }
                            }
                            catch { dtW = "err"; }
                            try
                            {
                                if (_hasPrevIdleTime && !float.IsNaN(tIdle) && !float.IsNaN(_prevIdleTime)) dtI = (tIdle - _prevIdleTime).ToString("F3");
                                if (!float.IsNaN(tIdle)) { _prevIdleTime = tIdle; _hasPrevIdleTime = true; }
                            }
                            catch { dtI = "err"; }
                            string locoPt = "?"; string locoNaN = "?";
                            try
                            {
                                object o = GetFieldUp(_p2, "locoAnimPoint");
                                if (!ReferenceEquals(o, null))
                                {
                                    locoPt = o.ToString();
                                    try { float f = (o is float) ? (float)o : float.Parse(locoPt); locoNaN = float.IsNaN(f) ? "NaN" : "ok"; if (float.IsNaN(f)) locoPt = locoPt + "(NaN)"; } catch { locoNaN = "?"; }
                                }
                            }
                            catch { locoPt = "err"; }
                            // Step B Sample delta check: can this Animation drive bones at all? (catch curve/path mismatch)
                            string sampleDelta = "?";
                            try
                            {
                                if (!ReferenceEquals(walkSt, null) && !ReferenceEquals(anim, null))
                                {
                                    float beforeW = float.NaN;
                                    Transform foot = null;
                                    string footNm = "";
                                    try
                                    {
                                        CharacterSkeletonRefs ksTmp = null;
                                        try { ksTmp = _p2.GetSkeletonRef(); } catch { ksTmp = null; }
                                        if (!ReferenceEquals(ksTmp, null))
                                        {
                                            try { foot = ksTmp.skel_LeftFoot; } catch { foot = null; }
                                            if (ReferenceEquals(foot, null)) try { foot = ksTmp.skel_RightFoot; } catch { foot = null; }
                                        }
                                        if (!ReferenceEquals(foot, null)) try { footNm = foot.name; } catch { }
                                    }
                                    catch { }
                                    Vector3 beforePos = Vector3.zero;
                                    try
                                    {
                                        beforeW = walkSt.time;
                                        if (!ReferenceEquals(foot, null)) beforePos = foot.position;
                                    }
                                    catch { }
                                    try { anim.Sample(); } catch { }
                                    float afterW = float.NaN;
                                    Vector3 afterPos = Vector3.zero;
                                    try
                                    {
                                        afterW = walkSt.time;
                                        if (!ReferenceEquals(foot, null)) afterPos = foot.position;
                                    }
                                    catch { }
                                    string footD = "?";
                                    try
                                    {
                                        if (!ReferenceEquals(foot, null)) footD = (afterPos - beforePos).magnitude.ToString("F4");
                                    }
                                    catch { footD = "err"; }
                                    string td = "?";
                                    try
                                    {
                                        if (!float.IsNaN(beforeW) && !float.IsNaN(afterW)) td = (afterW - beforeW).ToString("F4");
                                    }
                                    catch { td = "err"; }
                                    sampleDelta = "sampWdt=" + td + " foot#" + footNm + "=" + footD;
                                }
                                else sampleDelta = "no-walk";
                            }
                            catch { sampleDelta = "err"; }
                            animClock = "clips=" + cc + " walkT=" + walkT + "/len" + walkLen + "/n" + walkN + "/sp" + walkSp + "/wt" + walkWt + " dtW=" + dtW + " | idleT=" + idleT + "/len" + idleLen + "/n" + idleN + "/sp" + idleSp + "/wt" + idleWt + " dtI=" + dtI + " locoPt=" + locoPt + ":" + locoNaN + " " + sampleDelta;
                        }
                        catch { animClock = "err"; }
                    }
                }
                catch { owner = "err"; }
                // Task 2-diag: skeleton active flags + keeper structure (dup-Bip001?) + bone motion deltas
                string skActive = "?";
                string keeperKids = "";
                string boneMotion = "";
                string relMotion = "";
                string rbAudit = "?";
                try
                {
                    try
                    {
                        object rObj = GetFieldUp(_p2, "skeletonRoot");
                        GameObject rgo = rObj as GameObject;
                        if (!ReferenceEquals(rgo, null))
                            skActive = (rgo.activeSelf ? "selfOn" : "selfOff") + "/" + (rgo.activeInHierarchy ? "hierOn" : "hierOff");
                        else skActive = "null";
                    }
                    catch { skActive = "err"; }
                    object skObj = null;
                    try { skObj = GetFieldUp(_p2, "skeleton"); } catch { skObj = null; }
                    CharacterSkeletonRefs kref = null;
                    try { kref = skObj as CharacterSkeletonRefs; } catch { kref = null; }
                    if (ReferenceEquals(kref, null)) { try { kref = _p2.GetSkeletonRef(); } catch { kref = null; } }
                    GameObject kgo = null;
                    try { if (!ReferenceEquals(kref, null)) kgo = kref.gameObject; } catch { kgo = null; }
                    if (!ReferenceEquals(kgo, null))
                    {
                        Transform[] allT = null;
                        try { allT = kgo.GetComponentsInChildren<Transform>(true); } catch { allT = null; }
                        if (!_keeperKidsLogged)
                        {
                            _keeperKidsLogged = true;
                            try
                            {
                                string kids = "";
                                int shown = 0;
                                try
                                {
                                    for (int ki = 0; ki < kgo.transform.childCount && shown < 12; ki++)
                                    {
                                        try
                                        {
                                            Transform ch = kgo.transform.GetChild(ki);
                                            if (ReferenceEquals(ch, null)) continue;
                                            if (kids.Length > 0) kids = kids + "|";
                                            kids = kids + ch.name;
                                            shown++;
                                        }
                                        catch { }
                                    }
                                }
                                catch { }
                                int bipRoots = 0;
                                try
                                {
                                    if (!ReferenceEquals(allT, null))
                                    {
                                        for (int bi = 0; bi < allT.Length; bi++)
                                        {
                                            try { if (!ReferenceEquals(allT[bi], null) && allT[bi].name == "Bip001") bipRoots++; } catch { }
                                        }
                                    }
                                }
                                catch { }
                                keeperKids = "kids=[" + kids + "] bipRoots=" + bipRoots;
                            }
                            catch { keeperKids = "err"; }
                        }
                        try
                        {
                            if (_prevBonePos == null) _prevBonePos = new System.Collections.Hashtable();
                            if (!ReferenceEquals(allT, null))
                            {
                                int pelvisIdx = 0, handIdx = 0, footIdx = 0, tracked = 0;
                                for (int mi = 0; mi < allT.Length && tracked < 4; mi++)
                                {
                                    try
                                    {
                                        if (ReferenceEquals(allT[mi], null)) continue;
                                        string tn = "";
                                        try { tn = allT[mi].name; } catch { continue; }
                                        bool want = false;
                                        string tag = "";
                                        if (tn == "Bip001 Pelvis") { tag = "Pelvis#" + pelvisIdx; pelvisIdx++; want = true; }
                                        else if (tn == "skel_RightHand" || tn == "Bip001 Right Hand" || tn == "Bip001 R Hand") { tag = "RHand#" + handIdx; handIdx++; want = true; }
                                        else if (tn.EndsWith("Foot")) { tag = "Foot#" + footIdx; footIdx++; want = true; }
                                        if (!want) continue;
                                        Vector3 cp = Vector3.zero;
                                        try { cp = allT[mi].position; } catch { continue; }
                                        string d = "first";
                                        try
                                        {
                                            if (_prevBonePos.ContainsKey(tag))
                                            {
                                                object po = _prevBonePos[tag];
                                                if (po is Vector3)
                                                {
                                                    Vector3 pp = (Vector3)po;
                                                    d = ((cp - pp).magnitude).ToString("F3");
                                                }
                                            }
                                            _prevBonePos[tag] = cp;
                                        }
                                        catch { d = "err"; }
                                        if (boneMotion.Length > 0) boneMotion = boneMotion + "|";
                                        boneMotion = boneMotion + tag + ":" + d;
                                        // keeper-relative delta: immune to P2 root motion, exposes real limb movement
                                        string rd = "first";
                                        try
                                        {
                                            if (_prevRelPos == null) _prevRelPos = new System.Collections.Hashtable();
                                            Vector3 rel = Vector3.zero;
                                            try { if (!ReferenceEquals(kgo, null)) rel = kgo.transform.InverseTransformPoint(cp); } catch { }
                                            string rk = tag + "R";
                                            try
                                            {
                                                if (_prevRelPos.ContainsKey(rk))
                                                {
                                                    object po2 = _prevRelPos[rk];
                                                    if (po2 is Vector3)
                                                    {
                                                        Vector3 pp2 = (Vector3)po2;
                                                        rd = ((rel - pp2).magnitude).ToString("F3");
                                                    }
                                                }
                                                _prevRelPos[rk] = rel;
                                            }
                                            catch { rd = "err"; }
                                        }
                                        catch { rd = "err"; }
                                        if (relMotion.Length > 0) relMotion = relMotion + "|";
                                        relMotion = relMotion + tag + "R:" + rd;
                                        tracked++;
                                    }
                                    catch { }
                                }
                                if (boneMotion.Length == 0) boneMotion = "none-tracked";
                                if (relMotion.Length == 0) relMotion = "none-tracked";
                            }
                        }
                        catch { boneMotion = "err"; }
                    }
                    // rootBone audit (read-only): stale/destroyed rootBone freezes skinning with green flags
                    try
                    {
                        if (!ReferenceEquals(kgo, null))
                        {
                            SkinnedMeshRenderer[] ksmrs = null;
                            try { ksmrs = kgo.GetComponentsInChildren<SkinnedMeshRenderer>(true); } catch { ksmrs = null; }
                            if (!ReferenceEquals(ksmrs, null))
                            {
                                for (int ri = 0; ri < ksmrs.Length; ri++)
                                {
                                    try
                                    {
                                        if (ReferenceEquals(ksmrs[ri], null)) continue;
                                        string mn = "?";
                                        try { mn = ksmrs[ri].gameObject.name; } catch { }
                                        string rb = "?";
                                        try
                                        {
                                            Transform rbt = null;
                                            try { rbt = ksmrs[ri].rootBone; } catch { rbt = null; }
                                            if (ReferenceEquals(rbt, null)) rb = "null";
                                            else
                                            {
                                                try
                                                {
                                                    string rbn = rbt.name;
                                                    string uk = "?";
                                                    try { uk = rbt.IsChildOf(kgo.transform) ? "k" : "OUT"; } catch { uk = "err"; }
                                                    rb = rbn + ":" + uk;
                                                }
                                                catch { rb = "dead"; }
                                            }
                                        }
                                        catch { rb = "err"; }
                                        if (rbAudit.Length > 0) rbAudit = rbAudit + "|";
                                        rbAudit = rbAudit + mn + "=" + rb;
                                    }
                                    catch { }
                                }
                            }
                            if (rbAudit.Length == 0) rbAudit = "none";
                        }
                        else rbAudit = "nokeeper";
                    }
                    catch { rbAudit = "err"; }
                }
                catch { }
                try { Debug.Log(string.Format("[YonderMultiplayerMod] P2Anim peA={0} peM={1} moveWeight={2} anim@{3} {4} cull={5} skRoot={6} states=[{7}] bone=[{8}] rel=[{9}] clock=[{10}] rb=[{11}] {12}", peA, peM, mw, owner, en, cull, skActive, states, boneMotion, relMotion, animClock, rbAudit, keeperKids)); } catch { }
                // C1 P1 baseline: same clock for P1 to compare wrapMode/animatePhysics/isPlaying
                try
                {
                    PlayerController p1b = null;
                    try { p1b = PlayerController.instance; } catch { p1b = null; }
                    if (!ReferenceEquals(p1b, null))
                    {
                        Animation a1 = null;
                        try { a1 = p1b.anim; } catch { a1 = null; }
                        if (!ReferenceEquals(a1, null))
                        {
                            string a1En = "?"; string a1Cull = "?"; string a1Phys = "?"; string a1Auto = "?";
                            try { a1En = a1.enabled ? "en" : "dis"; } catch { }
                            try { a1Cull = a1.cullingType.ToString(); } catch { }
                            try { a1Phys = a1.animatePhysics ? "phys" : "noPhys"; } catch { }
                            try { a1Auto = a1.playAutomatically ? "auto" : "noAuto"; } catch { }
                            AnimationState w1 = null, i1 = null;
                            try { w1 = a1[StringLibrary.Walk]; } catch { w1 = null; }
                            try { i1 = a1[StringLibrary.Idle]; } catch { i1 = null; }
                            string w1T = "?", w1Len = "?", w1Wrap = "?", w1WrapC = "?", w1Sp = "?", w1Wt = "?"; string i1T = "?", i1Len = "?", i1Wrap = "?", i1WrapC = "?", i1Sp = "?", i1Wt = "?";
                            try { if (!ReferenceEquals(w1, null)) { w1T = w1.time.ToString("F3"); w1Sp = w1.speed.ToString("F2"); w1Wt = w1.weight.ToString("F2"); try { w1Wrap = w1.wrapMode.ToString(); } catch { } try { if (!ReferenceEquals(w1.clip, null)) { w1Len = w1.clip.length.ToString("F3"); try { w1WrapC = w1.clip.wrapMode.ToString(); } catch { } } } catch { } } } catch { }
                            try { if (!ReferenceEquals(i1, null)) { i1T = i1.time.ToString("F3"); i1Sp = i1.speed.ToString("F2"); i1Wt = i1.weight.ToString("F2"); try { i1Wrap = i1.wrapMode.ToString(); } catch { } try { if (!ReferenceEquals(i1.clip, null)) { i1Len = i1.clip.length.ToString("F3"); try { i1WrapC = i1.clip.wrapMode.ToString(); } catch { } } } catch { } } } catch { }
                            string p1PlayW = "?"; string p1PlayI = "?";
                            try { p1PlayW = a1.IsPlaying(StringLibrary.Walk) ? "PLAY" : "stop"; } catch { }
                            try { p1PlayI = a1.IsPlaying(StringLibrary.Idle) ? "PLAY" : "stop"; } catch { }
                            string p1Loc = "?";
                            try { object o1 = GetFieldUp(p1b, "locoAnimPoint"); if (!ReferenceEquals(o1, null)) p1Loc = o1.ToString(); } catch { p1Loc = "err"; }
                            try { Debug.Log(string.Format("[YonderMultiplayerMod] P1Anim cull={0} {1} {2} small={3} walkT={4}/len{5}/wrap{6}/clipWrap{7} sp{8} wt{9} {10} idleT={11}/len{12}/wrap{13}/clipWrap{14} sp{15} wt{16} {17} locoPt={18}", a1Cull, a1En, a1Phys, a1Auto, w1T, w1Len, w1Wrap, w1WrapC, w1Sp, w1Wt, p1PlayW, i1T, i1Len, i1Wrap, i1WrapC, i1Sp, i1Wt, p1PlayI, p1Loc)); } catch { }
                        }
                    }
                }
                catch { }
            }
            catch { }
        }

        // Disabled — manual advance caused 2x post-interaction (native AlwaysAnimate now handles it). Keep stub to avoid call sites breaking.
        private void TryManualAdvanceP2Anim(Animation anim)
        {
            return;
        }

        private void MaybeLogDrive(float mx, float my)
        {
            try
            {
                float now = 0f;
                bool got = false;
                try { now = Time.realtimeSinceStartup; got = true; } catch { try { now = Time.time; got = true; } catch { got = false; now = 0f; } }
                if (got && now < _nextLogTime) return;
                // throttle: 5s when not verbose, 1s when verbose (reduces spam)
                try
                {
                    bool verbose = false;
                    try { verbose = CoopConfig.VerboseInputLog; } catch { verbose = false; }
                    _nextLogTime = now + (verbose ? 1f : 5f);
                }
                catch { try { _nextLogTime = now + 5f; } catch { } }
                // when not verbose, skip drive log unless anomaly (not grounded or moving)
                try
                {
                    bool verbose2 = false;
                    try { verbose2 = CoopConfig.VerboseInputLog; } catch { verbose2 = false; }
                    if (!verbose2)
                    {
                        bool groundedTmp = true;
                        try
                        {
                            if (!ReferenceEquals(_p2, null) && !ReferenceEquals(_p2.loco, null))
                            {
                                FieldInfo bgTmp = _p2.loco.GetType().GetField("bGrounded", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                                if (!ReferenceEquals(bgTmp, null)) { object vTmp = bgTmp.GetValue(_p2.loco); if (vTmp is bool) groundedTmp = (bool)vTmp; }
                            }
                        }
                        catch { groundedTmp = true; }
                        bool isMoving = false;
                        try { isMoving = (Math.Abs(mx) > 0.01f || Math.Abs(my) > 0.01f); } catch { }
                        if (groundedTmp && !isMoving) return;
                    }
                }
                catch { }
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
                string locoEnabled = "na";
                string locoActive = "na";
                string ccEnabled = "na";
                string bGroundedStr = "na";
                string stateStr = "na";
                string speedStr = "na";
                string horAngleStr = "na";
                string targetDirStr = "na";
                string currentVelStr = "na";
                string lockGameControlsStr = "na";
                string isGamePausedStr = "na";
                string timeScaleStr = "na";
                string stasisStr = "na";
                string bDoWaterChecksStr = "na";
                object locoObjTmp = null;
                try { locoObjTmp = _p2.loco; } catch { locoObjTmp = null; }
                try
                {
                    if (ReferenceEquals(locoObjTmp, null)) { locoEnabled = "null"; locoActive = "null"; }
                    else
                    {
                        try
                        {
                            System.Reflection.PropertyInfo pi = locoObjTmp.GetType().GetProperty("enabled", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                            if (!ReferenceEquals(pi, null)) { object v = pi.GetValue(locoObjTmp, null); if (!ReferenceEquals(v, null)) locoEnabled = v.ToString(); else locoEnabled = "null"; }
                            else { try { Behaviour beh = locoObjTmp as Behaviour; if (!ReferenceEquals(beh, null)) locoEnabled = beh.enabled.ToString(); else locoEnabled = "na"; } catch { locoEnabled = "err"; } }
                        }
                        catch { locoEnabled = "err"; }
                        try
                        {
                            System.Reflection.PropertyInfo pi2 = locoObjTmp.GetType().GetProperty("isActiveAndEnabled", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                            if (!ReferenceEquals(pi2, null)) { object v2 = pi2.GetValue(locoObjTmp, null); if (!ReferenceEquals(v2, null)) locoActive = v2.ToString(); else locoActive = "null"; }
                            else { try { Behaviour beh2 = locoObjTmp as Behaviour; if (!ReferenceEquals(beh2, null)) locoActive = beh2.isActiveAndEnabled.ToString(); else locoActive = "na"; } catch { locoActive = "err"; } }
                        }
                        catch { locoActive = "err"; }
                    }
                }
                catch { locoEnabled = "err"; locoActive = "err"; }
                try
                {
                    CharacterController cc = null;
                    try
                    {
                        if (!ReferenceEquals(locoObjTmp, null))
                        {
                            System.Reflection.FieldInfo ccF = locoObjTmp.GetType().GetField("cc", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                            if (!ReferenceEquals(ccF, null)) { object ccObj = ccF.GetValue(locoObjTmp); cc = ccObj as CharacterController; }
                        }
                    }
                    catch { }
                    if (ReferenceEquals(cc, null)) { try { cc = _p2.GetComponent<CharacterController>(); } catch { } }
                    if (ReferenceEquals(cc, null))
                    {
                        try
                        {
                            Component comp = locoObjTmp as Component;
                            if (!ReferenceEquals(comp, null)) cc = comp.GetComponent<CharacterController>();
                        }
                        catch { }
                    }
                    if (ReferenceEquals(cc, null)) { try { cc = _p2.gameObject.GetComponent<CharacterController>(); } catch { } }
                    if (ReferenceEquals(cc, null)) ccEnabled = "null";
                    else { try { ccEnabled = cc.enabled.ToString(); } catch { ccEnabled = "err"; } }
                }
                catch { ccEnabled = "err"; }
                try
                {
                    if (!ReferenceEquals(locoObjTmp, null))
                    {
                        System.Reflection.FieldInfo f = locoObjTmp.GetType().GetField("bGrounded", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                        if (!ReferenceEquals(f, null)) { object v = f.GetValue(locoObjTmp); if (!ReferenceEquals(v, null)) bGroundedStr = v.ToString(); else bGroundedStr = "null"; }
                        else bGroundedStr = "na";
                    }
                    else bGroundedStr = "null";
                }
                catch { bGroundedStr = "err"; }
                try
                {
                    string s = "na";
                    bool gotState = false;
                    if (!ReferenceEquals(locoObjTmp, null))
                    {
                        System.Reflection.MethodInfo gm = locoObjTmp.GetType().GetMethod("GetState", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                        if (!ReferenceEquals(gm, null)) { try { object o = gm.Invoke(locoObjTmp, null); if (!ReferenceEquals(o, null)) { s = o.ToString(); gotState = true; } } catch { } }
                    }
                    if (!gotState)
                    {
                        try
                        {
                            System.Reflection.MethodInfo m1 = _p2.GetType().GetMethod("GetPEMovement", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                            if (!ReferenceEquals(m1, null)) { object o1 = m1.Invoke(_p2, null); if (!ReferenceEquals(o1, null)) { s = o1.ToString(); gotState = true; } }
                        }
                        catch { }
                    }
                    if (!gotState)
                    {
                        try
                        {
                            System.Reflection.FieldInfo f1 = _p2.GetType().GetField("pe_Movement", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                            if (!ReferenceEquals(f1, null)) { object o2 = f1.GetValue(_p2); if (!ReferenceEquals(o2, null)) { s = o2.ToString(); gotState = true; } }
                        }
                        catch { }
                    }
                    if (!gotState && !ReferenceEquals(locoObjTmp, null)) { try { s = locoObjTmp.ToString(); gotState = true; } catch { } }
                    if (!gotState)
                    {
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
                                        if (!ReferenceEquals(getState, null)) { object st = getState.Invoke(inst, null); if (!ReferenceEquals(st, null)) { s = st.ToString(); gotState = true; } }
                                    }
                                }
                            }
                        }
                        catch { }
                    }
                    stateStr = s;
                }
                catch { stateStr = "err"; }
                try
                {
                    if (!ReferenceEquals(locoObjTmp, null))
                    {
                        System.Reflection.FieldInfo fSp = locoObjTmp.GetType().GetField("speed", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                        if (!ReferenceEquals(fSp, null)) { object v = fSp.GetValue(locoObjTmp); if (!ReferenceEquals(v, null)) speedStr = v.ToString(); else speedStr = "null"; }
                        else
                        {
                            System.Reflection.PropertyInfo pSp = locoObjTmp.GetType().GetProperty("speed", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                            if (!ReferenceEquals(pSp, null)) { object v = pSp.GetValue(locoObjTmp, null); if (!ReferenceEquals(v, null)) speedStr = v.ToString(); }
                            else speedStr = "na";
                        }
                    }
                    else speedStr = "null";
                }
                catch { speedStr = "err"; }
                try
                {
                    string ha = "na";
                    bool found = false;
                    if (!ReferenceEquals(locoObjTmp, null))
                    {
                        System.Reflection.FieldInfo fHa = locoObjTmp.GetType().GetField("horAngle", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                        if (!ReferenceEquals(fHa, null)) { object v = fHa.GetValue(locoObjTmp); if (!ReferenceEquals(v, null)) { ha = v.ToString(); found = true; } }
                        if (!found)
                        {
                            System.Reflection.FieldInfo fDir = locoObjTmp.GetType().GetField("direction", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                            if (!ReferenceEquals(fDir, null)) { object v = fDir.GetValue(locoObjTmp); if (!ReferenceEquals(v, null)) { ha = v.ToString(); found = true; } }
                        }
                    }
                    if (!found)
                    {
                        try
                        {
                            System.Reflection.FieldInfo fHa2 = _p2.GetType().GetField("horAngle", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                            if (!ReferenceEquals(fHa2, null)) { object v = fHa2.GetValue(_p2); if (!ReferenceEquals(v, null)) { ha = v.ToString(); found = true; } }
                        }
                        catch { }
                    }
                    horAngleStr = ha;
                }
                catch { horAngleStr = "err"; }
                try
                {
                    if (!ReferenceEquals(locoObjTmp, null))
                    {
                        System.Reflection.FieldInfo fTd = locoObjTmp.GetType().GetField("targetDir", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                        if (!ReferenceEquals(fTd, null)) { object v = fTd.GetValue(locoObjTmp); if (!ReferenceEquals(v, null)) targetDirStr = v.ToString(); else targetDirStr = "null"; }
                        else
                        {
                            System.Reflection.FieldInfo fAlt = locoObjTmp.GetType().GetField("targetDirection", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                            if (!ReferenceEquals(fAlt, null)) { object v = fAlt.GetValue(locoObjTmp); if (!ReferenceEquals(v, null)) targetDirStr = v.ToString(); else targetDirStr = "null"; }
                            else targetDirStr = "na";
                        }
                    }
                    else targetDirStr = "null";
                }
                catch { targetDirStr = "err"; }
                try { currentVelStr = vel.ToString(); } catch { currentVelStr = "err"; }
                try
                {
                    Type icType = Type.GetType("InputController, Assembly-CSharp");
                    if (!ReferenceEquals(icType, null))
                    {
                        object inst = null;
                        try
                        {
                            System.Reflection.PropertyInfo instP = icType.GetProperty("instance", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                            if (!ReferenceEquals(instP, null)) inst = instP.GetValue(null, null);
                        }
                        catch { }
                        if (ReferenceEquals(inst, null))
                        {
                            try
                            {
                                System.Reflection.FieldInfo instF2 = icType.GetField("instance", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                                if (!ReferenceEquals(instF2, null)) inst = instF2.GetValue(null);
                                else
                                {
                                    FieldInfo fInst2 = icType.GetField("Instance", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                                    if (!ReferenceEquals(fInst2, null)) inst = fInst2.GetValue(null);
                                }
                            }
                            catch { }
                        }
                        if (ReferenceEquals(inst, null))
                        {
                            try { inst = UnityEngine.Object.FindObjectOfType(icType) as UnityEngine.Object; } catch { }
                            if (ReferenceEquals(inst, null))
                            {
                                try
                                {
                                    var all = UnityEngine.Object.FindObjectsOfType(icType) as UnityEngine.Object[];
                                    if (!ReferenceEquals(all, null) && all.Length > 0) inst = all[0];
                                }
                                catch { }
                            }
                        }
                        if (!ReferenceEquals(inst, null))
                        {
                            System.Reflection.MethodInfo areLocked = icType.GetMethod("AreControlsLocked", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                            if (!ReferenceEquals(areLocked, null))
                            {
                                try
                                {
                                    // try overload with enum param? first try no param, then with flags
                                    object r = null;
                                    try { r = areLocked.Invoke(inst, null); } catch { r = null; }
                                    if (ReferenceEquals(r, null))
                                    {
                                        try
                                        {
                                            var pars = areLocked.GetParameters();
                                            if (!ReferenceEquals(pars, null) && pars.Length == 1)
                                            {
                                                object arg = 0;
                                                try { arg = Enum.ToObject(pars[0].ParameterType, 0); } catch { arg = 0; }
                                                r = areLocked.Invoke(inst, new object[] { arg });
                                            }
                                        }
                                        catch { }
                                    }
                                    if (r is bool) lockGameControlsStr = ((bool)r).ToString();
                                    else if (!ReferenceEquals(r, null)) lockGameControlsStr = r.ToString();
                                    else lockGameControlsStr = "na";
                                }
                                catch { lockGameControlsStr = "err2"; }
                            }
                            else
                            {
                                System.Reflection.MethodInfo lockM = icType.GetMethod("LockGameControls", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                                if (!ReferenceEquals(lockM, null)) lockGameControlsStr = "methodExists";
                                else
                                {
                                    System.Reflection.FieldInfo flg = icType.GetField("inputLockedFlags", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                                    if (!ReferenceEquals(flg, null)) { object v = flg.GetValue(inst); if (!ReferenceEquals(v, null)) lockGameControlsStr = v.ToString(); else lockGameControlsStr = "null"; }
                                    else lockGameControlsStr = "na";
                                }
                            }
                        }
                        else lockGameControlsStr = "nullInst";
                    }
                    else lockGameControlsStr = "na";
                }
                catch { lockGameControlsStr = "err"; }
                try
                {
                    Type tcType = Type.GetType("TimeController, Assembly-CSharp");
                    if (!ReferenceEquals(tcType, null))
                    {
                        System.Reflection.PropertyInfo pi = tcType.GetProperty("instance", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                        if (!ReferenceEquals(pi, null))
                        {
                            object inst = pi.GetValue(null, null);
                            if (!ReferenceEquals(inst, null))
                            {
                                System.Reflection.MethodInfo m = tcType.GetMethod("IsGamePaused", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                                if (!ReferenceEquals(m, null)) { object r = m.Invoke(inst, null); if (r is bool) isGamePausedStr = ((bool)r).ToString(); else if (!ReferenceEquals(r, null)) isGamePausedStr = r.ToString(); }
                                else isGamePausedStr = "na";
                            }
                            else isGamePausedStr = "nullInst";
                        }
                        else isGamePausedStr = "na";
                    }
                    else isGamePausedStr = "na";
                }
                catch { isGamePausedStr = "err"; }
                try { timeScaleStr = Time.timeScale.ToString(); } catch { timeScaleStr = "err"; }
                try
                {
                    System.Reflection.MethodInfo m = _p2.GetType().GetMethod("GetStasis", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                    if (!ReferenceEquals(m, null)) { object r = m.Invoke(_p2, null); if (r is bool) stasisStr = ((bool)r).ToString(); else if (!ReferenceEquals(r, null)) stasisStr = r.ToString(); }
                    else
                    {
                        System.Reflection.FieldInfo f = _p2.GetType().GetField("bStasis", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                        if (!ReferenceEquals(f, null)) { object v = f.GetValue(_p2); if (!ReferenceEquals(v, null)) stasisStr = v.ToString(); else stasisStr = "null"; }
                        else
                        {
                            Type bt = _p2.GetType().BaseType;
                            bool foundS = false;
                            while (!ReferenceEquals(bt, null) && !foundS)
                            {
                                System.Reflection.FieldInfo fb = bt.GetField("bStasis", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                                if (!ReferenceEquals(fb, null)) { object v = fb.GetValue(_p2); if (!ReferenceEquals(v, null)) { stasisStr = v.ToString(); foundS = true; } }
                                else { fb = bt.GetField("bAutoStasis", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance); if (!ReferenceEquals(fb, null)) { object v = fb.GetValue(_p2); if (!ReferenceEquals(v, null)) { stasisStr = v.ToString(); foundS = true; } } }
                                bt = bt.BaseType;
                            }
                            if (!foundS) stasisStr = "na";
                        }
                    }
                }
                catch { stasisStr = "err"; }
                try
                {
                    if (!ReferenceEquals(locoObjTmp, null))
                    {
                        System.Reflection.FieldInfo f = locoObjTmp.GetType().GetField("bDoWaterChecks", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                        if (!ReferenceEquals(f, null)) { object v = f.GetValue(locoObjTmp); if (!ReferenceEquals(v, null)) bDoWaterChecksStr = v.ToString(); else bDoWaterChecksStr = "null"; }
                        else bDoWaterChecksStr = "na";
                    }
                    else bDoWaterChecksStr = "null";
                }
                catch { bDoWaterChecksStr = "err"; }
                try { Debug.Log(string.Format("[YonderMultiplayerMod] CoopPlayer drive mx={0:F2} my={1:F2} cachedHor={2:F2} cachedVert={3:F2} vel={4} currentVel={5} dPos={6:F2} pos={7} loco.enabled={8} loco.isActiveAndEnabled={9} CharacterController.enabled={10} bGrounded={11} state={12} speed={13} horAngle={14} targetDir={15} LockGameControls={16} IsGamePaused={17} timeScale={18} stasis={19} bDoWaterChecks={20}", mx, my, cachedHor, cachedVert, vel, currentVelStr, dPos, pos, locoEnabled, locoActive, ccEnabled, bGroundedStr, stateStr, speedStr, horAngleStr, targetDirStr, lockGameControlsStr, isGamePausedStr, timeScaleStr, stasisStr, bDoWaterChecksStr)); } catch { }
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

        private void DropQueuedEdges()
        {
            try
            {
                try { _jumpQueued = false; } catch { }
                try { _toolPrevQueued = false; } catch { }
                try { _toolNextQueued = false; } catch { }
                try { _useToolQueued = false; } catch { }
                try { _interactQueued = false; } catch { }
                try { _altInteractQueued = false; } catch { }
                try { _altStrictEdge = false; } catch { }
                try { _teleportQueued = false; } catch { }
            }
            catch { }
        }
    }
}
