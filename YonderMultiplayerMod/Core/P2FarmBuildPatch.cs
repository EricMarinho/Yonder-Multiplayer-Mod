using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace YonderMultiplayerMod.Core
{
    /// <summary>
    /// Farm Build Mode para o P2 — sessao compartilhada com qualquer-abridor (any-opener).
    /// Vanilla: Event_FarmGridEditMode + OBJ_OwnedBuilding leem so PlayerController.instance (P1):
    /// 1) SequenceStep1 segura a sessao via IsPlayerAtFarm (só P1) — P2 abrindo o livro nao entra
    ///    a menos que P1 esteja dentro; 2) o objeto flutuante ancora em P1.GetInterpPos() e o
    ///    auto-select parte de P1.transform — mesmo quando P2 escolheu o item.
    /// Fix: rastreia o builder/anchor (quem abriu / ultimo ator), presença vira OR (qualquer
    /// player dentro mantem a sessao), cursor e respawn seguem o anchor, e os polls do farm
    /// viram OR (P1 || P2) só durante GRID_EDIT_MODE / GRID_EDIT_MODE_SELECT_ITEM.
    /// Inventario é 100% compartilhado (P2 delega ao P1) — sem fork de Add/RemoveItem.
    /// Camera: P2 já reenquadra no split (verify-only, sem patch).
    /// net35 Unity 5.6 CLR2 — try/catch + ReferenceEquals em tudo, fail-open para vanilla.
    /// </summary>
    public static class P2FarmBuildPatch
    {
        public static PlayerController CurrentBuilder = null;
        public static PlayerController AnchorPlayer = null;
        public static OBJ_OwnedBuilding ActiveBuilding = null;

        private static bool _patched = false;
        private static readonly object _lock = new object();

        private static FieldInfo _fBPlayerIsAtFarm = null;
        private static FieldInfo _fDistFromBounds = null;
        private static MethodInfo _mCellBoundRespawn = null;

        public static void EnsurePatched()
        {
            try
            {
                lock (_lock)
                {
                    if (_patched) return;
                    try { ValidateTargets(); } catch { }
                    Harmony harmony = new Harmony("com.seuusuario.yondermultiplayer.p2farmbuild");
                    try
                    {
                        PatchCoordinator.EnsureAssemblyPatched(harmony);
                    }
                    catch (Exception ex)
                    {
                        try { Debug.Log(string.Format("[YonderMultiplayerMod] P2FarmBuildPatch PatchAll failed: {0}: {1}", ex.GetType().Name, ex.Message)); } catch { }
                        try { PatchCoordinator.EnsureAssemblyPatched(harmony); } catch { }
                    }
                    _patched = true;
                    try { Debug.Log("[YonderMultiplayerMod] P2FarmBuildPatch Harmony patches applied"); } catch { }
                }
            }
            catch { }
        }

        // Diagnóstico: confirma que todos os alvos existem antes/depois do PatchAll.
        // Não impede nada (PatchAll é único por assembly), só loga para facilitar debug.
        internal static void ValidateTargets()
        {
            try
            {
                string[] missing = new string[0];
                List<string> miss = new List<string>();
                try { if (typeof(OBJ_FarmGridEditInteract).GetMethod("Interact", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance) == null) miss.Add("OBJ_FarmGridEditInteract.Interact"); } catch { miss.Add("OBJ_FarmGridEditInteract.Interact?"); }
                try { if (typeof(GameController).GetMethod("Action_GridEditMode", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance) == null) miss.Add("GameController.Action_GridEditMode"); } catch { miss.Add("GameController.Action_GridEditMode?"); }
                try { if (typeof(OBJ_OwnedBuilding).GetMethod("Tick", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance) == null) miss.Add("OBJ_OwnedBuilding.Tick"); } catch { miss.Add("OBJ_OwnedBuilding.Tick?"); }
                try { if (typeof(Event_FarmGridEditMode).GetMethod("UpdateActiveObject", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance) == null) miss.Add("Event_FarmGridEditMode.UpdateActiveObject"); } catch { miss.Add("Event_FarmGridEditMode.UpdateActiveObject?"); }
                try { if (typeof(Event_FarmGridEditMode).GetMethod("UpdateAutoSelect", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance) == null) miss.Add("Event_FarmGridEditMode.UpdateAutoSelect"); } catch { miss.Add("Event_FarmGridEditMode.UpdateAutoSelect?"); }
                try { if (typeof(OBJ_OwnedBuilding).GetMethod("CheckIntersection", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance) == null) miss.Add("OBJ_OwnedBuilding.CheckIntersection"); } catch { miss.Add("OBJ_OwnedBuilding.CheckIntersection?"); }
                try { if (typeof(OBJ_OwnedBuilding).GetMethod("PlayerRespawnAtClosestEdge", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance) == null) miss.Add("OBJ_OwnedBuilding.PlayerRespawnAtClosestEdge"); } catch { miss.Add("OBJ_OwnedBuilding.PlayerRespawnAtClosestEdge?"); }
                try { if (typeof(OBJ_OwnedBuilding).GetMethod("PlayerRespawnAtEdge", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance) == null) miss.Add("OBJ_OwnedBuilding.PlayerRespawnAtEdge"); } catch { miss.Add("OBJ_OwnedBuilding.PlayerRespawnAtEdge?"); }
                try { if (typeof(OBJ_OwnedBuilding).GetMethod("AssessPlayerRespawn", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance) == null) miss.Add("OBJ_OwnedBuilding.AssessPlayerRespawn"); } catch { miss.Add("OBJ_OwnedBuilding.AssessPlayerRespawn?"); }
                try { if (typeof(Event_FarmGridEditMode).GetMethod("ResetEvent", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance) == null) miss.Add("Event_FarmGridEditMode.ResetEvent"); } catch { miss.Add("Event_FarmGridEditMode.ResetEvent?"); }
                try { if (typeof(Event_FarmGridEditMode).GetMethod("SequenceStep3", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance) == null) miss.Add("Event_FarmGridEditMode.SequenceStep3"); } catch { miss.Add("Event_FarmGridEditMode.SequenceStep3?"); }
                string[] polls = new string[] { "PollInput_PickUpFarmObject", "PollInput_PlaceFarmObject", "PollInput_DeleteFarmObject", "PollInput_RotateFarmObjectLeft", "PollInput_RotateFarmObjectRight", "PollInput_MenuAffirmative", "PollInput_MenuBack" };
                for (int i = 0; i < polls.Length; i++)
                {
                    try { if (typeof(InputController).GetMethod(polls[i], BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance) == null) miss.Add("InputController." + polls[i]); } catch { miss.Add("InputController." + polls[i] + "?"); }
                }
                try { missing = miss.ToArray(); } catch { missing = new string[0]; }
                if (missing.Length == 0)
                {
                    try { Debug.Log("[YonderMultiplayerMod] P2FarmBuildPatch targets OK (18)"); } catch { }
                }
                else
                {
                    try { Debug.Log("[YonderMultiplayerMod] P2FarmBuildPatch MISSING targets: " + string.Join(",", missing)); } catch { }
                }
            }
            catch { }
        }

        internal static bool IsFarmEditActive()
        {
            try
            {
                GameController gc = null;
                try { gc = GameController.instance; } catch { gc = null; }
                if (ReferenceEquals(gc, null)) return false;
                object phase = null;
                try { phase = gc.GetGamePhase(); } catch { phase = null; }
                if (ReferenceEquals(phase, null)) return false;
                string s = "";
                try { s = phase.ToString(); } catch { s = ""; }
                return s == "GRID_EDIT_MODE" || s == "GRID_EDIT_MODE_SELECT_ITEM";
            }
            catch { return false; }
        }

        internal static bool IsValidFarmPlayer(PlayerController pc)
        {
            try
            {
                if (ReferenceEquals(pc, null)) return false;
                try { if (pc.gameObject == null) return false; } catch { return false; }
                return true;
            }
            catch { return false; }
        }

        internal static bool IsP2Player(PlayerController pc)
        {
            try
            {
                if (ReferenceEquals(pc, null)) return false;
                try { if (P2InputGuard.IsP2Instance(pc)) return true; } catch { }
                try
                {
                    PlayerController p2 = null;
                    try { p2 = PlayerRegistry.P2; } catch { p2 = null; }
                    if (!ReferenceEquals(p2, null) && ReferenceEquals(pc, p2)) return true;
                }
                catch { }
                return false;
            }
            catch { return false; }
        }

        // Retorna o anchor quando ele é o P2; caso contrário null (caller faz fail-open p/ vanilla).
        internal static PlayerController GetAnchorP2OrNull()
        {
            try
            {
                bool p2active = false;
                try { p2active = PlayerRegistry.IsP2Active; } catch { p2active = false; }
                if (!p2active) return null;
                PlayerController a = AnchorPlayer;
                if (IsValidFarmPlayer(a) && IsP2Player(a)) return a;
                return null;
            }
            catch { return null; }
        }

        internal static void SetBuilder(PlayerController pc, OBJ_OwnedBuilding b)
        {
            try
            {
                if (ReferenceEquals(pc, null)) return;
                if (IsP2Player(pc))
                {
                    PlayerController p2c = null;
                    try { p2c = PlayerRegistry.P2; } catch { p2c = null; }
                    CurrentBuilder = ReferenceEquals(p2c, null) ? pc : p2c;
                    AnchorPlayer = CurrentBuilder;
                }
                else
                {
                    PlayerController p1c = null;
                    try { p1c = PlayerRegistry.P1; } catch { p1c = null; }
                    CurrentBuilder = ReferenceEquals(p1c, null) ? pc : p1c;
                    AnchorPlayer = CurrentBuilder;
                }
                if (!ReferenceEquals(b, null)) ActiveBuilding = b;
                try { Debug.Log("[YonderMultiplayerMod] Farm builder set: " + (IsP2Player(CurrentBuilder) ? "P2" : "P1")); } catch { }
            }
            catch { }
        }

        internal static void ClearSession()
        {
            try { CurrentBuilder = null; } catch { }
            try { AnchorPlayer = null; } catch { }
            try { ActiveBuilding = null; } catch { }
        }

        internal static void NoteP1Action()
        {
            try
            {
                bool locked = false;
                try { locked = CoopConfig.FarmAnchorLockedToOpener; } catch { locked = false; }
                if (locked) return;
                PlayerController p1 = null;
                try { p1 = PlayerRegistry.P1; } catch { p1 = null; }
                if (!IsValidFarmPlayer(p1)) return;
                AnchorPlayer = p1;
                if (!IsValidFarmPlayer(CurrentBuilder)) CurrentBuilder = p1;
            }
            catch { }
        }

        internal static void NoteP2Action()
        {
            try
            {
                bool locked = false;
                try { locked = CoopConfig.FarmAnchorLockedToOpener; } catch { locked = false; }
                if (locked) return;
                PlayerController p2 = null;
                try { p2 = PlayerRegistry.P2; } catch { p2 = null; }
                if (!IsValidFarmPlayer(p2)) return;
                AnchorPlayer = p2;
                if (!IsValidFarmPlayer(CurrentBuilder)) CurrentBuilder = p2;
            }
            catch { }
        }

        internal static void NoteFarmEdge(bool p1, bool p2)
        {
            try
            {
                if (p2 && !p1) NoteP2Action();
                else if (p1 && !p2) NoteP1Action();
            }
            catch { }
        }

        internal static FieldInfo FieldBPlayerIsAtFarm()
        {
            try
            {
                if (ReferenceEquals(_fBPlayerIsAtFarm, null))
                {
                    try { _fBPlayerIsAtFarm = typeof(OBJ_OwnedBuilding).GetField("bPlayerIsAtFarm", BindingFlags.NonPublic | BindingFlags.Instance); } catch { _fBPlayerIsAtFarm = null; }
                }
                return _fBPlayerIsAtFarm;
            }
            catch { return null; }
        }

        internal static FieldInfo FieldDistFromBounds()
        {
            try
            {
                if (ReferenceEquals(_fDistFromBounds, null))
                {
                    try { _fDistFromBounds = typeof(OBJ_OwnedBuilding).GetField("distFromBounds", BindingFlags.NonPublic | BindingFlags.Instance); } catch { _fDistFromBounds = null; }
                }
                return _fDistFromBounds;
            }
            catch { return null; }
        }

        // Replica IsPlayerOutsideBounds negado para um player arbitrário.
        internal static bool IsInsideFarm(OBJ_OwnedBuilding b, PlayerController pc)
        {
            try
            {
                if (ReferenceEquals(b, null)) return false;
                if (!IsValidFarmPlayer(pc)) return false;
                Collider bounds = null;
                try { bounds = b.boundsCollider; } catch { bounds = null; }
                if (ReferenceEquals(bounds, null)) return false;
                Vector3 pos = Vector3.zero;
                try { pos = pc.GetPos(); } catch { try { pos = pc.transform.position; } catch { return false; } }
                Vector3 closest = pos;
                try { closest = bounds.ClosestPointOnBounds(pos); } catch { return false; }
                float dist = 3f;
                try
                {
                    FieldInfo f = FieldDistFromBounds();
                    if (!ReferenceEquals(f, null))
                    {
                        object v = f.GetValue(b);
                        if (v is float) dist = (float)v;
                    }
                }
                catch { dist = 3f; }
                float sq = 0f;
                try { sq = (pos - closest).sqrMagnitude; } catch { return false; }
                return sq <= dist * dist;
            }
            catch { return false; }
        }

        // Replica Event_FarmGridEditMode.ClearSelectedCells + SelectCells com os campos injetados.
        internal static void SelectCellsFor(Event_FarmGridEditMode ev, OBJ_OwnedBuilding owned, List<FarmGridCell> selected,
            int x, int y, int xMax, int yMax, FarmGridCell.GridCellState cellState,
            ref int prevX, ref int prevY, ref int prevXMax, ref int prevYMax, ref FarmGridCell.GridCellState prevCellState)
        {
            try
            {
                if (ReferenceEquals(ev, null)) return;
                if (ReferenceEquals(owned, null)) return;
                if (ReferenceEquals(selected, null)) return;
                if (prevX == x && prevY == y && prevXMax == xMax && prevYMax == yMax && prevCellState == cellState) return;
                try
                {
                    if (selected.Count > 0)
                    {
                        for (int i = 0; i < selected.Count; i++)
                        {
                            try { if (!ReferenceEquals(selected[i], null)) selected[i].SetState(FarmGridCell.GridCellState.NORMAL); } catch { }
                        }
                        try { selected.Clear(); } catch { }
                        prevX = -1;
                    }
                }
                catch { }
                try { SoundController.instance.PlayGlobalSoundEffect(SoundController.Sounds.FARM_UI_Move); } catch { }
                for (int i = y; i <= yMax; i++)
                {
                    for (int j = x; j <= xMax; j++)
                    {
                        FarmGridCell cell = null;
                        try { cell = owned.GetGridCellAt(j, i); } catch { cell = null; }
                        if (!ReferenceEquals(cell, null))
                        {
                            try { cell.SetState(cellState); } catch { }
                            try { selected.Add(cell); } catch { }
                        }
                    }
                }
                prevX = x;
                prevY = y;
                prevXMax = xMax;
                prevYMax = yMax;
                prevCellState = cellState;
            }
            catch { }
        }

        internal static Vector3[] CellBoundRespawn(OBJ_OwnedBuilding b, FarmGridCellObject obj)
        {
            try
            {
                if (ReferenceEquals(b, null) || ReferenceEquals(obj, null)) return null;
                if (ReferenceEquals(_mCellBoundRespawn, null))
                {
                    try { _mCellBoundRespawn = typeof(OBJ_OwnedBuilding).GetMethod("GetCellBoundRespawnTestPos", BindingFlags.NonPublic | BindingFlags.Instance); } catch { _mCellBoundRespawn = null; }
                }
                if (ReferenceEquals(_mCellBoundRespawn, null)) return null;
                object r = null;
                try { r = _mCellBoundRespawn.Invoke(b, new object[] { obj }); } catch { return null; }
                return r as Vector3[];
            }
            catch { return null; }
        }

        internal static bool CheckIntersectionFor(OBJ_OwnedBuilding b, PlayerController pc)
        {
            try
            {
                if (ReferenceEquals(b, null)) return false;
                if (!IsValidFarmPlayer(pc)) return false;
                CharacterController cc = null;
                try { if (!ReferenceEquals(pc.loco, null)) cc = pc.loco.cc; } catch { cc = null; }
                if (ReferenceEquals(cc, null))
                {
                    try { cc = pc.GetComponent<CharacterController>(); } catch { cc = null; }
                }
                if (ReferenceEquals(cc, null)) return false;
                Vector3 center = Vector3.zero;
                float height = 1f;
                try { center = cc.center; } catch { return false; }
                try { height = cc.height; } catch { height = 1f; }
                Vector3 pos = Vector3.zero;
                try { pos = pc.GetPos(); } catch { try { pos = pc.transform.position; } catch { return false; } }
                int mask = 0;
                try { mask = ResourceCollection.instance.layerMask_WorldCollision; } catch { return false; }
                bool hit = false;
                try { hit = Physics.OverlapSphere(pos + center, height * 0.45f, mask).Length > 0; } catch { return false; }
                return hit;
            }
            catch { return false; }
        }

        internal static int RespawnClosestEdgeFor(OBJ_OwnedBuilding b, PlayerController pc, FarmGridCellObject obj)
        {
            try
            {
                if (ReferenceEquals(b, null) || ReferenceEquals(obj, null)) return -1;
                if (!IsValidFarmPlayer(pc)) return -1;
                if (ReferenceEquals(b.transform, null)) return -1;
                Vector3 pos = Vector3.zero;
                try { pos = pc.GetPos(); } catch { try { pos = pc.transform.position; } catch { return -1; } }
                Vector3 local = Vector3.zero;
                try { local = b.transform.InverseTransformPoint(pos); } catch { return -1; }
                Vector3[] edges = null;
                try { edges = CellBoundRespawn(b, obj); } catch { edges = null; }
                if (ReferenceEquals(edges, null) || edges.Length < 4) return -1;
                int num = -1;
                float best = float.PositiveInfinity;
                for (int i = 0; i < 4; i++)
                {
                    float sq = 0f;
                    try { sq = (local - edges[i]).sqrMagnitude; } catch { continue; }
                    if (sq < best) { best = sq; num = i; }
                }
                if (num < 0) return -1;
                Vector3 world = Vector3.zero;
                try { world = b.transform.TransformPoint(edges[num]); } catch { return -1; }
                try { pc.SetPlayerPos(world); } catch { return -1; }
                try
                {
                    if (!ReferenceEquals(obj.go, null) && !ReferenceEquals(obj.go.transform, null))
                    {
                        Vector3 dir = -(world - obj.go.transform.position);
                        dir.y = 0f;
                        if (dir.sqrMagnitude > 0.0001f)
                        {
                            try { pc.SetPlayerRot(Quaternion.LookRotation(dir.normalized, Vector3.up)); } catch { }
                        }
                    }
                }
                catch { }
                return num;
            }
            catch { return -1; }
        }

        internal static void RespawnAtEdgeFor(OBJ_OwnedBuilding b, PlayerController pc, FarmGridCellObject obj, int edgeChoice)
        {
            try
            {
                if (ReferenceEquals(b, null) || ReferenceEquals(obj, null)) return;
                if (!IsValidFarmPlayer(pc)) return;
                if (ReferenceEquals(b.transform, null)) return;
                Vector3[] edges = null;
                try { edges = CellBoundRespawn(b, obj); } catch { edges = null; }
                if (ReferenceEquals(edges, null) || edges.Length < 4) return;
                if (edgeChoice < 0 || edgeChoice >= edges.Length) return;
                Vector3 world = Vector3.zero;
                try { world = b.transform.TransformPoint(edges[edgeChoice]); } catch { return; }
                try { pc.SetPlayerPos(world); } catch { return; }
                try
                {
                    if (!ReferenceEquals(obj.go, null) && !ReferenceEquals(obj.go.transform, null))
                    {
                        Vector3 dir = -(world - obj.go.transform.position);
                        dir.y = 0f;
                        if (dir.sqrMagnitude > 0.0001f)
                        {
                            try { pc.SetPlayerRot(Quaternion.LookRotation(dir.normalized, Vector3.up)); } catch { }
                        }
                    }
                }
                catch { }
            }
            catch { }
        }

        internal static void AssessFor(OBJ_OwnedBuilding b, PlayerController pc, FarmGridCellObject obj, OBJ_ResourcePointBase rp)
        {
            try
            {
                if (ReferenceEquals(b, null) || ReferenceEquals(obj, null) || ReferenceEquals(rp, null)) return;
                if (!IsValidFarmPlayer(pc)) return;
                bool force = false;
                try { force = rp.bForcePlayerRespawnToEdge; } catch { force = false; }
                bool flag = force;
                if (!force)
                {
                    try { flag |= CheckIntersectionFor(b, pc); } catch { }
                }
                if (!flag) return;
                int num = -1;
                try { num = RespawnClosestEdgeFor(b, pc, obj); } catch { num = -1; }
                if (num < 0) return;
                for (int i = 1; i < 5; i++)
                {
                    if (i == 4)
                    {
                        bool hit = false;
                        try { hit = CheckIntersectionFor(b, pc); } catch { hit = false; }
                        if (hit)
                        {
                            try { pc.RespawnDueToCCPointer(); } catch { }
                        }
                    }
                    else
                    {
                        bool hit2 = false;
                        try { hit2 = CheckIntersectionFor(b, pc); } catch { hit2 = false; }
                        if (!hit2) return;
                        try { RespawnAtEdgeFor(b, pc, obj, (num + i) % 4); } catch { }
                    }
                }
            }
            catch { }
        }

        internal static bool RewiredBtnDown(int joyIdx, int btn)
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
                try
                {
                    System.Reflection.PropertyInfo jp = co.GetType().GetProperty("Joysticks");
                    if (!ReferenceEquals(jp, null)) sticks = jp.GetValue(co, null);
                }
                catch { sticks = null; }
                if (ReferenceEquals(sticks, null)) return false;
                int count = 0;
                bool hasCount = false;
                try
                {
                    System.Reflection.PropertyInfo pCount = sticks.GetType().GetProperty("Count");
                    if (!ReferenceEquals(pCount, null))
                    {
                        object c = pCount.GetValue(sticks, null);
                        if (c is int) { count = (int)c; hasCount = true; }
                    }
                }
                catch { }
                if (hasCount && joyIdx >= count) return false;
                object joy = null;
                try
                {
                    System.Reflection.MethodInfo gi = sticks.GetType().GetMethod("get_Item", new Type[] { typeof(int) });
                    if (!ReferenceEquals(gi, null)) joy = gi.Invoke(sticks, new object[] { joyIdx });
                }
                catch { joy = null; }
                if (ReferenceEquals(joy, null)) return false;
                try
                {
                    System.Reflection.MethodInfo gbd = joy.GetType().GetMethod("GetButtonDown", new Type[] { typeof(int) });
                    if (!ReferenceEquals(gbd, null))
                    {
                        object r = gbd.Invoke(joy, new object[] { btn });
                        if (r is bool && (bool)r) return true;
                    }
                }
                catch { }
                return false;
            }
            catch { return false; }
        }

        // Borda do pad 2 para um botao Rewired (2=pickup/place, 3=delete, 4/5=rotate, 0=affirm, 1=back).
        internal static bool IsP2FarmButtonDown(int btn)
        {
            try
            {
                try { if (PadRouter.IsBound && PadRouter.IsP2ButtonDown(btn)) return true; } catch { }
                IInputSource src = null;
                try { src = Plugin.P2SourceStatic; } catch { src = null; }
                if (!ReferenceEquals(src, null))
                {
                    try
                    {
                        if (btn == 2 && src.InteractDown()) return true;
                        if (btn == 3 && src.AltInteractDown()) return true;
                        if (btn == 4 && src.ToolPrevDown()) return true;
                        if (btn == 5 && src.ToolNextDown()) return true;
                        if (btn == 0 && src.JumpDown()) return true;
                        if (btn == 1 && src.MenuBackDown()) return true;
                    }
                    catch { }
                }
                if (PadRouter.IsBound) return false;
                try { if (RewiredBtnDown(1, btn)) return true; } catch { }
                try
                {
                    KeyCode kc = (KeyCode)((int)KeyCode.Joystick1Button0 + 20 + btn);
                    if (Input.GetKeyDown(kc)) return true;
                }
                catch { }
                return false;
            }
            catch { return false; }
        }

        internal static bool IsP1FarmButtonDown(int btn)
        {
            try
            {
                try { if (PadRouter.IsBound && PadRouter.IsP1ButtonDown(btn)) return true; } catch { }
                if (PadRouter.IsBound) return false;
                try { if (RewiredBtnDown(0, btn)) return true; } catch { }
                try
                {
                    KeyCode kc = (KeyCode)((int)KeyCode.Joystick1Button0 + btn);
                    if (Input.GetKeyDown(kc)) return true;
                }
                catch { }
                return false;
            }
            catch { return false; }
        }

        // Só computa bordas quando a fase é de farm E o P2 está ativo; fora disso devolve
        // false/false para o postfix preservar o vanilla intocado (mouse/agregado).
        internal static void FarmGate(out bool active)
        {
            active = false;
            try
            {
                if (!IsFarmEditActive()) return;
                bool p2active = false;
                try { p2active = PlayerRegistry.IsP2Active; } catch { p2active = false; }
                if (!p2active) return;
                active = true;
            }
            catch { active = false; }
        }

        internal static void FarmPickupPlaceEdges(out bool p1, out bool p2)
        {
            p1 = false;
            p2 = false;
            try
            {
                bool active = false;
                try { FarmGate(out active); } catch { active = false; }
                if (!active) return;
                try { if (Input.GetKeyDown(KeyCode.F)) p1 = true; } catch { }
                try { if (IsP1FarmButtonDown(2)) p1 = true; } catch { }
                try { if (IsP2FarmButtonDown(2)) p2 = true; } catch { }
            }
            catch { p1 = false; p2 = false; }
        }

        internal static void FarmDeleteEdges(out bool p1, out bool p2)
        {
            p1 = false;
            p2 = false;
            try
            {
                bool active = false;
                try { FarmGate(out active); } catch { active = false; }
                if (!active) return;
                try { if (Input.GetKeyDown(KeyCode.Delete)) p1 = true; } catch { }
                try { if (IsP1FarmButtonDown(3)) p1 = true; } catch { }
                try { if (IsP2FarmButtonDown(3)) p2 = true; } catch { }
            }
            catch { p1 = false; p2 = false; }
        }

        internal static void FarmRotateLeftEdges(out bool p1, out bool p2)
        {
            p1 = false;
            p2 = false;
            try
            {
                bool active = false;
                try { FarmGate(out active); } catch { active = false; }
                if (!active) return;
                try { if (Input.GetKeyDown(KeyCode.Q)) p1 = true; } catch { }
                try { if (IsP1FarmButtonDown(4)) p1 = true; } catch { }
                try { if (IsP2FarmButtonDown(4)) p2 = true; } catch { }
            }
            catch { p1 = false; p2 = false; }
        }

        internal static void FarmRotateRightEdges(out bool p1, out bool p2)
        {
            p1 = false;
            p2 = false;
            try
            {
                bool active = false;
                try { FarmGate(out active); } catch { active = false; }
                if (!active) return;
                try { if (Input.GetKeyDown(KeyCode.E)) p1 = true; } catch { }
                try { if (IsP1FarmButtonDown(5)) p1 = true; } catch { }
                try { if (IsP2FarmButtonDown(5)) p2 = true; } catch { }
            }
            catch { p1 = false; p2 = false; }
        }

        internal static void FarmAffirmEdges(out bool p1, out bool p2)
        {
            p1 = false;
            p2 = false;
            try
            {
                bool active = false;
                try { FarmGate(out active); } catch { active = false; }
                if (!active) return;
                try { if (Input.GetKeyDown(KeyCode.Return)) p1 = true; } catch { }
                try { if (IsP1FarmButtonDown(0)) p1 = true; } catch { }
                try { if (IsP2FarmButtonDown(0)) p2 = true; } catch { }
            }
            catch { p1 = false; p2 = false; }
        }

        internal static void FarmBackEdges(out bool p1, out bool p2)
        {
            p1 = false;
            p2 = false;
            try
            {
                bool active = false;
                try { FarmGate(out active); } catch { active = false; }
                if (!active) return;
                try { if (Input.GetKeyDown(KeyCode.Escape)) p1 = true; } catch { }
                try { if (IsP1FarmButtonDown(1)) p1 = true; } catch { }
                try { if (IsP2FarmButtonDown(1)) p2 = true; } catch { }
            }
            catch { p1 = false; p2 = false; }
        }
    }

    [HarmonyPatch(typeof(OBJ_FarmGridEditInteract), "Interact")]
    internal static class Patch_FarmBookInteract_Builder
    {
        static void Postfix(OBJ_FarmGridEditInteract __instance, Actor targetActor, ref bool __result)
        {
            try
            {
                if (!__result) return;
                if (ReferenceEquals(targetActor, null)) return;
                PlayerController pc = targetActor as PlayerController;
                if (ReferenceEquals(pc, null)) return;
                OBJ_OwnedBuilding b = null;
                try { b = __instance.building; } catch { b = null; }
                try { P2FarmBuildPatch.SetBuilder(pc, b); } catch { }
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(GameController), "Action_GridEditMode")]
    internal static class Patch_ActionGridEditMode_BuilderFallback
    {
        static void Prefix(OBJ_OwnedBuilding building)
        {
            try
            {
                if (!ReferenceEquals(building, null)) P2FarmBuildPatch.ActiveBuilding = building;
                if (!ReferenceEquals(P2FarmBuildPatch.CurrentBuilder, null)) return;
                OBJ_OwnedBuilding b = building;
                if (ReferenceEquals(b, null)) b = P2FarmBuildPatch.ActiveBuilding;
                if (ReferenceEquals(b, null)) return;
                bool p2active = false;
                try { p2active = PlayerRegistry.IsP2Active; } catch { p2active = false; }
                if (!p2active) return;
                PlayerController p1 = null;
                PlayerController p2 = null;
                try { p1 = PlayerRegistry.P1; } catch { p1 = null; }
                try { p2 = PlayerRegistry.P2; } catch { p2 = null; }
                bool p1in = false;
                bool p2in = false;
                try { p1in = P2FarmBuildPatch.IsInsideFarm(b, p1); } catch { p1in = false; }
                try { p2in = P2FarmBuildPatch.IsInsideFarm(b, p2); } catch { p2in = false; }
                if (p2in && !p1in && !ReferenceEquals(p2, null))
                {
                    P2FarmBuildPatch.CurrentBuilder = p2;
                    P2FarmBuildPatch.AnchorPlayer = p2;
                }
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(Event_FarmGridEditMode), "ResetEvent")]
    internal static class Patch_FarmEditReset_Clear
    {
        static void Postfix()
        {
            try { P2FarmBuildPatch.ClearSession(); } catch { }
        }
    }

    [HarmonyPatch(typeof(Event_FarmGridEditMode), "SequenceStep3")]
    internal static class Patch_FarmEditStep3_Clear
    {
        static void Postfix()
        {
            try { P2FarmBuildPatch.ClearSession(); } catch { }
        }
    }

    [HarmonyPatch(typeof(OBJ_OwnedBuilding), "Tick")]
    internal static class Patch_OwnedBuildingTick_PresenceOR
    {
        static void Postfix(OBJ_OwnedBuilding __instance)
        {
            try
            {
                bool p2active = false;
                try { p2active = PlayerRegistry.IsP2Active; } catch { p2active = false; }
                if (!p2active) return;
                if (ReferenceEquals(__instance, null)) return;
                PlayerController p2 = null;
                try { p2 = PlayerRegistry.P2; } catch { p2 = null; }
                if (ReferenceEquals(p2, null)) return;
                bool p2in = false;
                try { p2in = P2FarmBuildPatch.IsInsideFarm(__instance, p2); } catch { p2in = false; }
                if (!p2in) return;
                try
                {
                    FieldInfo f = P2FarmBuildPatch.FieldBPlayerIsAtFarm();
                    if (!ReferenceEquals(f, null)) f.SetValue(__instance, true);
                }
                catch { }
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(Event_FarmGridEditMode), "UpdateActiveObject")]
    internal static class Patch_FarmEditActiveObject_Anchor
    {
        static bool Prefix(Event_FarmGridEditMode __instance, ref FarmGridCellObject ___activeCellObject)
        {
            try
            {
                PlayerController anchor = null;
                try { anchor = P2FarmBuildPatch.GetAnchorP2OrNull(); } catch { anchor = null; }
                if (ReferenceEquals(anchor, null)) return true;
                if (ReferenceEquals(___activeCellObject, null)) return false;
                if (ReferenceEquals(___activeCellObject.go, null)) return false;
                OBJ_OwnedBuilding owned = null;
                try { owned = __instance.ownedBuilding; } catch { owned = null; }
                if (ReferenceEquals(owned, null)) return true;
                if (ReferenceEquals(owned.transform, null)) return true;
                Vector3 apos = Vector3.zero;
                bool gotPos = false;
                try { apos = anchor.GetInterpPos(); gotPos = true; } catch { gotPos = false; }
                if (!gotPos)
                {
                    try { apos = anchor.transform.position; gotPos = true; } catch { gotPos = false; }
                }
                if (!gotPos) return true;
                try
                {
                    Transform t = ___activeCellObject.go.transform;
                    if (ReferenceEquals(t, null)) return false;
                    Vector3 up = Vector3.up * 2.6f;
                    t.position = apos + up;
                    try { t.rotation = owned.transform.rotation * Quaternion.Euler(0f, (float)___activeCellObject.rotation * 90f, 0f); } catch { }
                }
                catch { return true; }
                return false;
            }
            catch { return true; }
        }
    }

    [HarmonyPatch(typeof(Event_FarmGridEditMode), "UpdateAutoSelect")]
    internal static class Patch_FarmEditAutoSelect_Anchor
    {
        static bool Prefix(Event_FarmGridEditMode __instance,
            ref FarmGridCellObject ___activeCellObject,
            ref FarmGridCellObject ___autoSelectCellObject,
            ref Event_FarmGridEditMode.FarmEditModeContext ___currentContext,
            ref List<FarmGridCell> ___selected,
            ref int ___prevX, ref int ___prevY, ref int ___prevXMax, ref int ___prevYMax,
            ref FarmGridCell.GridCellState ___prevCellState)
        {
            try
            {
                PlayerController anchor = null;
                try { anchor = P2FarmBuildPatch.GetAnchorP2OrNull(); } catch { anchor = null; }
                if (ReferenceEquals(anchor, null)) return true;
                OBJ_OwnedBuilding owned = null;
                try { owned = __instance.ownedBuilding; } catch { owned = null; }
                if (ReferenceEquals(owned, null)) return true;
                if (ReferenceEquals(___selected, null)) return true;
                if (!ReferenceEquals(___activeCellObject, null))
                {
                    ___autoSelectCellObject = null;
                    return false;
                }
                Transform at = null;
                try { at = anchor.transform; } catch { at = null; }
                if (ReferenceEquals(at, null)) return true;
                FarmGridCellObject sel = null;
                try { sel = owned.GetSelectableObject(at); } catch { sel = null; }
                if (!ReferenceEquals(sel, null) && !ReferenceEquals(sel.go, null) && sel.bPlaced)
                {
                    ___autoSelectCellObject = sel;
                    ___currentContext = Event_FarmGridEditMode.FarmEditModeContext.CELL_SELECT;
                    try { P2FarmBuildPatch.SelectCellsFor(__instance, owned, ___selected, sel.x, sel.y, sel.xMax, sel.yMax, FarmGridCell.GridCellState.SELECTED, ref ___prevX, ref ___prevY, ref ___prevXMax, ref ___prevYMax, ref ___prevCellState); } catch { }
                }
                else
                {
                    int gx = 0;
                    int gy = 0;
                    try { owned.GetGridCellAtWorldPos(at.position, out gx, out gy); } catch { gx = 0; gy = 0; }
                    try { P2FarmBuildPatch.SelectCellsFor(__instance, owned, ___selected, gx, gy, gx, gy, FarmGridCell.GridCellState.SELECTED, ref ___prevX, ref ___prevY, ref ___prevXMax, ref ___prevYMax, ref ___prevCellState); } catch { }
                }
                return false;
            }
            catch { return true; }
        }
    }

    [HarmonyPatch(typeof(OBJ_OwnedBuilding), "CheckIntersection")]
    internal static class Patch_OwnedBuildingCheckIntersection_Anchor
    {
        static bool Prefix(OBJ_OwnedBuilding __instance, ref bool __result)
        {
            try
            {
                PlayerController anchor = null;
                try { anchor = P2FarmBuildPatch.GetAnchorP2OrNull(); } catch { anchor = null; }
                if (ReferenceEquals(anchor, null)) return true;
                bool hit = false;
                try { hit = P2FarmBuildPatch.CheckIntersectionFor(__instance, anchor); } catch { return true; }
                __result = hit;
                return false;
            }
            catch { return true; }
        }
    }

    [HarmonyPatch(typeof(OBJ_OwnedBuilding), "PlayerRespawnAtClosestEdge")]
    internal static class Patch_OwnedBuildingRespawnClosest_Anchor
    {
        static bool Prefix(OBJ_OwnedBuilding __instance, FarmGridCellObject obj, ref int __result)
        {
            try
            {
                PlayerController anchor = null;
                try { anchor = P2FarmBuildPatch.GetAnchorP2OrNull(); } catch { anchor = null; }
                if (ReferenceEquals(anchor, null)) return true;
                int num = -1;
                try { num = P2FarmBuildPatch.RespawnClosestEdgeFor(__instance, anchor, obj); } catch { return true; }
                if (num < 0) return true;
                __result = num;
                return false;
            }
            catch { return true; }
        }
    }

    [HarmonyPatch(typeof(OBJ_OwnedBuilding), "PlayerRespawnAtEdge")]
    internal static class Patch_OwnedBuildingRespawnAtEdge_Anchor
    {
        static bool Prefix(OBJ_OwnedBuilding __instance, FarmGridCellObject obj, int edgeChoice)
        {
            try
            {
                PlayerController anchor = null;
                try { anchor = P2FarmBuildPatch.GetAnchorP2OrNull(); } catch { anchor = null; }
                if (ReferenceEquals(anchor, null)) return true;
                try { P2FarmBuildPatch.RespawnAtEdgeFor(__instance, anchor, obj, edgeChoice); } catch { return true; }
                return false;
            }
            catch { return true; }
        }
    }

    [HarmonyPatch(typeof(OBJ_OwnedBuilding), "AssessPlayerRespawn")]
    internal static class Patch_OwnedBuildingAssessRespawn_Anchor
    {
        static bool Prefix(OBJ_OwnedBuilding __instance, FarmGridCellObject obj, OBJ_ResourcePointBase rp)
        {
            try
            {
                PlayerController anchor = null;
                try { anchor = P2FarmBuildPatch.GetAnchorP2OrNull(); } catch { anchor = null; }
                if (ReferenceEquals(anchor, null)) return true;
                try { P2FarmBuildPatch.AssessFor(__instance, anchor, obj, rp); } catch { return true; }
                return false;
            }
            catch { return true; }
        }
    }

    [HarmonyPatch(typeof(InputController), "PollInput_PickUpFarmObject")]
    internal static class Patch_FarmPollPickup_OR
    {
        static void Postfix(ref bool __result)
        {
            try
            {
                bool p1 = false;
                bool p2 = false;
                try { P2FarmBuildPatch.FarmPickupPlaceEdges(out p1, out p2); } catch { return; }
                if (p1 || p2)
                {
                    __result = true;
                    try { P2FarmBuildPatch.NoteFarmEdge(p1, p2); } catch { }
                }
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(InputController), "PollInput_PlaceFarmObject")]
    internal static class Patch_FarmPollPlace_OR
    {
        static void Postfix(ref bool __result)
        {
            try
            {
                bool p1 = false;
                bool p2 = false;
                try { P2FarmBuildPatch.FarmPickupPlaceEdges(out p1, out p2); } catch { return; }
                if (p1 || p2)
                {
                    __result = true;
                    try { P2FarmBuildPatch.NoteFarmEdge(p1, p2); } catch { }
                }
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(InputController), "PollInput_DeleteFarmObject")]
    internal static class Patch_FarmPollDelete_OR
    {
        static void Postfix(ref bool __result)
        {
            try
            {
                bool p1 = false;
                bool p2 = false;
                try { P2FarmBuildPatch.FarmDeleteEdges(out p1, out p2); } catch { return; }
                if (p1 || p2)
                {
                    __result = true;
                    try { P2FarmBuildPatch.NoteFarmEdge(p1, p2); } catch { }
                }
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(InputController), "PollInput_RotateFarmObjectLeft")]
    internal static class Patch_FarmPollRotateLeft_OR
    {
        static void Postfix(ref bool __result)
        {
            try
            {
                bool p1 = false;
                bool p2 = false;
                try { P2FarmBuildPatch.FarmRotateLeftEdges(out p1, out p2); } catch { return; }
                if (p1 || p2)
                {
                    __result = true;
                    try { P2FarmBuildPatch.NoteFarmEdge(p1, p2); } catch { }
                }
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(InputController), "PollInput_RotateFarmObjectRight")]
    internal static class Patch_FarmPollRotateRight_OR
    {
        static void Postfix(ref bool __result)
        {
            try
            {
                bool p1 = false;
                bool p2 = false;
                try { P2FarmBuildPatch.FarmRotateRightEdges(out p1, out p2); } catch { return; }
                if (p1 || p2)
                {
                    __result = true;
                    try { P2FarmBuildPatch.NoteFarmEdge(p1, p2); } catch { }
                }
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(InputController), "PollInput_MenuAffirmative")]
    internal static class Patch_FarmPollAffirm_OR
    {
        static void Postfix(ref bool __result)
        {
            try
            {
                bool p1 = false;
                bool p2 = false;
                try { P2FarmBuildPatch.FarmAffirmEdges(out p1, out p2); } catch { return; }
                if (p1 || p2)
                {
                    __result = true;
                    try { P2FarmBuildPatch.NoteFarmEdge(p1, p2); } catch { }
                }
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(InputController), "PollInput_MenuBack")]
    internal static class Patch_FarmPollBack_OR
    {
        static void Postfix(ref bool __result)
        {
            try
            {
                bool p1 = false;
                bool p2 = false;
                try { P2FarmBuildPatch.FarmBackEdges(out p1, out p2); } catch { return; }
                if (p1 || p2)
                {
                    __result = true;
                    try { P2FarmBuildPatch.NoteFarmEdge(p1, p2); } catch { }
                }
            }
            catch { }
        }
    }
}
