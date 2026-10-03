using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using BepInEx.Logging;
using HarmonyLib;

namespace YonderMultiplayerMod.Core
{
    public static class CoopSpawner
    {
        public static int isCloning = 0;
        public static HashSet<int> pendingCloneIDs = new HashSet<int>();
        private static readonly object _spawnLock = new object();
        private static bool _spawning = false;
        private static FieldInfo _fHeldItemTypeLeftSpawner;

        private static bool IsUmbrellaOpen(PlayerController pc)
        {
            if (ReferenceEquals(pc, null)) return false;
            try
            {
                if (ReferenceEquals(_fHeldItemTypeLeftSpawner, null))
                {
                    try { _fHeldItemTypeLeftSpawner = typeof(PlayerController).GetField("heldItemTypeLeft", BindingFlags.NonPublic | BindingFlags.Instance); } catch { _fHeldItemTypeLeftSpawner = null; }
                }
                if (ReferenceEquals(_fHeldItemTypeLeftSpawner, null)) return false;
                object v = _fHeldItemTypeLeftSpawner.GetValue(pc);
                int iv = -1;
                try { iv = (int)v; } catch { try { iv = (int)(PlayerController.HeldItemLeft)v; } catch { return false; } }
                return iv == 3;
            }
            catch { return false; }
        }

        public static void TrySpawnP2(ManualLogSource log, IInputSource p2source)
        {
            try
            {
                bool bypass = false;
                try { bypass = CoopConfig.EnableJoinInMenus; } catch { bypass = false; }
                if (!bypass)
                {
                    bool ready = false;
                    try { ready = GameplayGate.IsGameplayReady(); } catch { ready = false; }
                    if (!ready) return;
                }

                if (!PlayerRegistry.IsP1Available) return;
                if (PlayerRegistry.IsP2Active)
                {
                    try { if (!ReferenceEquals(log, null)) log.LogInfo("[YonderMultiplayerMod] spawn rejected (already active)"); } catch { }
                    return;
                }
                bool alreadySpawning = false;
                try
                {
                    lock (_spawnLock)
                    {
                        if (_spawning)
                        {
                            alreadySpawning = true;
                        }
                        else
                        {
                            _spawning = true;
                        }
                    }
                }
                catch { alreadySpawning = false; }
                if (alreadySpawning)
                {
                    try { if (!ReferenceEquals(log, null)) log.LogInfo("[YonderMultiplayerMod] spawn rejected (already spawning)"); } catch { }
                    return;
                }
                PlayerController p1 = null;
                try { p1 = PlayerRegistry.P1; } catch { p1 = null; }
                if (ReferenceEquals(p1, null))
                {
                    try { lock (_spawnLock) { _spawning = false; } } catch { }
                    return;
                }
                if (ReferenceEquals(p1.gameObject, null))
                {
                    try { lock (_spawnLock) { _spawning = false; } } catch { }
                    return;
                }

                GameObject cloneGO = null;
                int cloneInstanceID = 0;
                try
                {
                    isCloning++;
                    cloneGO = UnityEngine.Object.Instantiate(p1.gameObject);
                    if (!ReferenceEquals(cloneGO, null))
                    {
                        try { cloneInstanceID = cloneGO.GetInstanceID(); } catch { cloneInstanceID = 0; }
                        try
                        {
                            if (cloneInstanceID != 0) pendingCloneIDs.Add(cloneInstanceID);
                        }
                        catch { }
                        // aloca novos handles ANTES do SetActive(false) para nao corromper lista do P1 (shared handleId)
                        try
                        {
                            PlayerController p2h = null;
                            try { p2h = cloneGO.GetComponent<PlayerController>(); } catch { p2h = null; }
                            if (!ReferenceEquals(p2h, null))
                            {
                                Type umbType = typeof(UpdateMonoBehaviour);
                                string[] handleNames = new string[] { "updateHandle", "fixedUpdateHandle", "lateUpdateHandle", "preFixedUpdateHandle", "flagCheckingHandle" };
                                for (int hi = 0; hi < handleNames.Length; hi++)
                                {
                                    try
                                    {
                                        FieldInfo hf = umbType.GetField(handleNames[hi], BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                                        if (ReferenceEquals(hf, null)) continue;
                                        UpdateControllerHandle newH = new UpdateControllerHandle();
                                        newH.behaviour = p2h;
                                        newH.handleId = -1;
                                        hf.SetValue(p2h, newH);
                                    }
                                    catch { }
                                }
                            }
                        }
                        catch { }
                        // also pending via GameObject hash for safety - store instanceID already covers
                    }
                }
                catch (Exception ex)
                {
                    try { if (!ReferenceEquals(log, null)) log.LogInfo(string.Format("[YonderMultiplayerMod] TrySpawnP2 Instantiate falhou: {0}: {1}", ex.GetType().Name, ex.Message)); } catch { }
                    try
                    {
                        if (cloneInstanceID != 0) pendingCloneIDs.Remove(cloneInstanceID);
                    }
                    catch { }
                    try { lock (_spawnLock) { _spawning = false; } } catch { }
                    return;
                }
                finally
                {
                    try
                    {
                        isCloning--;
                        if (isCloning < 0) isCloning = 0;
                    }
                    catch { }
                }

                if (ReferenceEquals(cloneGO, null))
                {
                    try
                    {
                        if (cloneInstanceID != 0) pendingCloneIDs.Remove(cloneInstanceID);
                    }
                    catch { }
                    try { lock (_spawnLock) { _spawning = false; } } catch { }
                    return;
                }

                // recheck IsP2Active apos Instantiate (latch reentrante - evita duplo spawn via F9+Joy2 concorrente)
                try
                {
                    if (PlayerRegistry.IsP2Active)
                    {
                        try { if (!ReferenceEquals(log, null)) log.LogInfo("[YonderMultiplayerMod] spawn rejected (already active/spawning)"); } catch { }
                        try { UnityEngine.Object.Destroy(cloneGO); } catch { }
                        try { if (cloneInstanceID != 0) pendingCloneIDs.Remove(cloneInstanceID); } catch { }
                        try { lock (_spawnLock) { _spawning = false; } } catch { }
                        return;
                    }
                }
                catch { }

                try { cloneGO.SetActive(false); } catch { }

                PlayerController p2 = null;
                try { p2 = cloneGO.GetComponent<PlayerController>(); } catch { p2 = null; }
                if (ReferenceEquals(p2, null))
                {
                    try { UnityEngine.Object.Destroy(cloneGO); } catch { }
                    try
                    {
                        if (cloneInstanceID != 0) pendingCloneIDs.Remove(cloneInstanceID);
                    }
                    catch { }
                    try { if (!ReferenceEquals(log, null)) log.LogInfo("[YonderMultiplayerMod] TrySpawnP2 clone sem PlayerController - destruido"); } catch { }
                    try { lock (_spawnLock) { _spawning = false; } } catch { }
                    return;
                }

                // garantir pending para p2 instance (PlayerController may have different instanceID? usar GameObject ID)
                try
                {
                    int p2id = 0;
                    try { p2id = p2.GetInstanceID(); } catch { p2id = 0; }
                    if (p2id != 0) pendingCloneIDs.Add(p2id);
                    // também garantir cloneGO id ainda pending (já adicionado)
                }
                catch { }

                try
                {
                    SanitizeClone(p1, p2, cloneGO, log);
                }
                catch (Exception ex)
                {
                    try { if (!ReferenceEquals(log, null)) log.LogInfo(string.Format("[YonderMultiplayerMod] TrySpawnP2 Sanitize falhou: {0}: {1}", ex.GetType().Name, ex.Message)); } catch { }
                    try { UnityEngine.Object.Destroy(cloneGO); } catch { }
                    try { PlayerRegistry.ClearP2(); } catch { }
                    try
                    {
                        if (cloneInstanceID != 0) pendingCloneIDs.Remove(cloneInstanceID);
                        int p2id2 = 0;
                        try { p2id2 = p2.GetInstanceID(); } catch { p2id2 = 0; }
                        if (p2id2 != 0) pendingCloneIDs.Remove(p2id2);
                    }
                    catch { }
                    try { lock (_spawnLock) { _spawning = false; } } catch { }
                    return;
                }

                try
                {
                    CoopPlayer coop = cloneGO.AddComponent<CoopPlayer>();
                    if (!ReferenceEquals(coop, null)) coop.Init(p2source);
                }
                catch (Exception ex2)
                {
                    try { if (!ReferenceEquals(log, null)) log.LogInfo(string.Format("[YonderMultiplayerMod] CoopPlayer attach falhou: {0}: {1}", ex2.GetType().Name, ex2.Message)); } catch { }
                }

                // contrato: SetP2 + RegisterP2 IMEDIATAMENTE antes de SetActive(true) para guard persist cobrir Actor.Start no próximo frame; pending clear tardio permanece
                try { PlayerRegistry.SetP2(p2); } catch { }
                try { P2InputGuard.RegisterP2(p2); } catch { }
                // Split-start HUD handoff: snapshot P1's live prompt into the P1 clone and
                // clear stale vanilla state, else the shared tip blinks forever
                // (UpdateContextTipAnims vs RepositionP1ContextForSplit).
                try { P2WorldIconManager.EnsureCreated(); } catch { }
                try { P2WorldIconManager mgr = P2WorldIconManager.Instance; if (!ReferenceEquals(mgr, null)) mgr.EnterSplitContextState(); } catch { }

                try { cloneGO.SetActive(true); } catch { }
                // Refresh both players from live proximity so each clone tip is authoritative.
                try { p2.UpdateInteractionTarget(); } catch { }
                try { if (!ReferenceEquals(p1, null)) p1.UpdateInteractionTarget(); } catch { }

                // FIX: garante UpdateController registration e bToggleTicking (static kinematic se P2 nao ticka)
                try
                {
                    UpdateController uc = SingletonSubController<UpdateController>.instance;
                    if (!ReferenceEquals(uc, null) && !ReferenceEquals(p2, null))
                    {
                        bool already = false;
                        try
                        {
                            FieldInfo fFixed = typeof(UpdateController).GetField("fixedUpdates", BindingFlags.NonPublic | BindingFlags.Instance);
                            if (!ReferenceEquals(fFixed, null))
                            {
                                object listObj = fFixed.GetValue(uc);
                                System.Collections.IList list = listObj as System.Collections.IList;
                                if (!ReferenceEquals(list, null))
                                {
                                    for (int i = 0; i < list.Count; i++)
                                    {
                                        try
                                        {
                                            object h = list[i];
                                            if (ReferenceEquals(h, null)) continue;
                                            FieldInfo bf = h.GetType().GetField("behaviour", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                                            if (ReferenceEquals(bf, null)) bf = h.GetType().GetField("behaviour");
                                            if (ReferenceEquals(bf, null)) continue;
                                            object beh = bf.GetValue(h);
                                            if (ReferenceEquals(beh, p2)) { already = true; break; }
                                        }
                                        catch { }
                                    }
                                }
                            }
                        }
                        catch { }
                        if (!already)
                        {
                            try { uc.Add(p2); } catch { }
                            try { if (!ReferenceEquals(log, null)) log.LogInfo("[YonderMultiplayerMod] UpdateController.Add(P2) forced post-activate"); } catch { }
                            try { Debug.Log("[YonderMultiplayerMod] UpdateController.Add(P2) forced"); } catch { }
                        }
                        else
                        {
                            try { if (!ReferenceEquals(log, null)) log.LogInfo("[YonderMultiplayerMod] UpdateController P2 already registered"); } catch { }
                        }
                        try
                        {
                            FieldInfo fToggle = typeof(UpdateController).GetField("bToggleTicking", BindingFlags.NonPublic | BindingFlags.Instance);
                            if (!ReferenceEquals(fToggle, null))
                            {
                                object v = fToggle.GetValue(uc);
                                if (v is bool && !(bool)v)
                                {
                                    fToggle.SetValue(uc, true);
                                    try { if (!ReferenceEquals(log, null)) log.LogInfo("[YonderMultiplayerMod] UpdateController bToggleTicking forced true"); } catch { }
                                }
                            }
                        }
                        catch { }
                        try
                        {
                            int cnt = 0;
                            FieldInfo fFixed2 = typeof(UpdateController).GetField("fixedUpdates", BindingFlags.NonPublic | BindingFlags.Instance);
                            if (!ReferenceEquals(fFixed2, null))
                            {
                                object lo = fFixed2.GetValue(uc);
                                System.Collections.IList ll = lo as System.Collections.IList;
                                if (!ReferenceEquals(ll, null)) cnt = ll.Count;
                            }
                            string p2FixedIds = "";
                            int p2cnt = CountHandlesFor(uc, "fixedUpdates", p2, out p2FixedIds);
                            string p2UpIds = "";
                            int p2UpCnt = CountHandlesFor(uc, "updates", p2, out p2UpIds);
                            string p2LateIds = "";
                            int p2LateCnt = CountHandlesFor(uc, "lateUpdates", p2, out p2LateIds);
                            int p1rends = -1;
                            try
                            {
                                if (!ReferenceEquals(p1, null) && !ReferenceEquals(p1.gameObject, null))
                                {
                                    Renderer[] pr = p1.gameObject.GetComponentsInChildren<Renderer>(true);
                                    if (!ReferenceEquals(pr, null)) p1rends = pr.Length;
                                }
                            }
                            catch { }
                            try { if (!ReferenceEquals(log, null)) log.LogInfo(string.Format("[YonderMultiplayerMod] UpdateController fixedUpdates count={0} p2handles={1}[{2}] updatesP2={3}[{4}] lateP2={5}[{6}] p1rends={7}", cnt, p2cnt, p2FixedIds, p2UpCnt, p2UpIds, p2LateCnt, p2LateIds, p1rends)); } catch { }
                            // Task 2: pcs census post-activate (clone active now) + P1 anim baseline + renderer names
                            try
                            {
                                string pcPost = "";
                                try
                                {
                                    PlayerController[] pcs = UnityEngine.Object.FindObjectsOfType<PlayerController>();
                                    if (!ReferenceEquals(pcs, null))
                                    {
                                        for (int i = 0; i < pcs.Length; i++)
                                        {
                                            try
                                            {
                                                if (ReferenceEquals(pcs[i], null)) continue;
                                                string nm = "?";
                                                try { nm = pcs[i].gameObject.name; } catch { nm = "?"; }
                                                bool act = false;
                                                try { act = pcs[i].gameObject.activeInHierarchy; } catch { act = false; }
                                                string which = "?";
                                                try
                                                {
                                                    if (ReferenceEquals(pcs[i], p2)) which = "P2";
                                                    else if (!ReferenceEquals(PlayerController.instance, null) && ReferenceEquals(pcs[i], PlayerController.instance)) which = "P1singleton";
                                                }
                                                catch { which = "?"; }
                                                if (pcPost.Length > 0) pcPost = pcPost + "|";
                                                pcPost = pcPost + nm + "[" + which + "]" + (act ? "(on)" : "(off)");
                                            }
                                            catch { }
                                        }
                                    }
                                }
                                catch { pcPost = "err"; }
                                int p1anims = -1;
                                try
                                {
                                    if (!ReferenceEquals(p1, null) && !ReferenceEquals(p1.gameObject, null))
                                    {
                                        Animation[] pa = p1.gameObject.GetComponentsInChildren<Animation>(true);
                                        if (!ReferenceEquals(pa, null)) p1anims = pa.Length;
                                    }
                                }
                                catch { p1anims = -2; }
                                string p1rendNames = "";
                                try
                                {
                                    if (!ReferenceEquals(p1, null) && !ReferenceEquals(p1.gameObject, null))
                                    {
                                        Renderer[] pr = p1.gameObject.GetComponentsInChildren<Renderer>(true);
                                        if (!ReferenceEquals(pr, null))
                                        {
                                            int shown = 0;
                                            for (int i = 0; i < pr.Length && shown < 16; i++)
                                            {
                                                try
                                                {
                                                    if (ReferenceEquals(pr[i], null)) continue;
                                                    if (p1rendNames.Length > 0) p1rendNames = p1rendNames + "|";
                                                    p1rendNames = p1rendNames + pr[i].gameObject.name;
                                                    shown++;
                                                }
                                                catch { }
                                            }
                                        }
                                    }
                                }
                                catch { }
                                string p2rendNames = "";
                                try
                                {
                                    if (!ReferenceEquals(cloneGO, null))
                                    {
                                        Renderer[] pr2 = cloneGO.GetComponentsInChildren<Renderer>(true);
                                        if (!ReferenceEquals(pr2, null))
                                        {
                                            int shown2 = 0;
                                            for (int i = 0; i < pr2.Length && shown2 < 16; i++)
                                            {
                                                try
                                                {
                                                    if (ReferenceEquals(pr2[i], null)) continue;
                                                    if (p2rendNames.Length > 0) p2rendNames = p2rendNames + "|";
                                                    p2rendNames = p2rendNames + pr2[i].gameObject.name;
                                                    shown2++;
                                                }
                                                catch { }
                                            }
                                        }
                                    }
                                }
                                catch { }
                                try { if (!ReferenceEquals(log, null)) log.LogInfo(string.Format("[YonderMultiplayerMod] post-activate pcs=[{0}] p1anims={1} p1rends=[{2}] p2rends=[{3}]", pcPost, p1anims, p1rendNames, p2rendNames)); } catch { }
                            }
                            catch { }
                        }
                        catch { }
                    }
                }
                catch { }

                // garante locomocao e CC enabled pos-activate (OnEnable pode desabilitar via Actor state)
                try
                {
                    try { ((Behaviour)p2).enabled = true; } catch { }
                    try { p2.enabled = true; } catch { }
                    if (!ReferenceEquals(p2.loco, null))
                    {
                        try { ((Behaviour)p2.loco).enabled = true; p2.loco.enabled = true; } catch { }
                        try { p2.loco.bGravity = true; p2.loco.bAllowGravityEarlyOut = false; } catch { }
                        try
                        {
                            FieldInfo ccF2 = p2.loco.GetType().GetField("cc", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                            CharacterController ccTmp = null;
                            if (!ReferenceEquals(ccF2, null))
                            {
                                object cco = ccF2.GetValue(p2.loco);
                                ccTmp = cco as CharacterController;
                                if (ReferenceEquals(ccTmp, null))
                                {
                                    try { ccTmp = p2.GetComponent<CharacterController>(); } catch { ccTmp = null; }
                                    if (!ReferenceEquals(ccTmp, null)) try { ccF2.SetValue(p2.loco, ccTmp); } catch { }
                                }
                                if (!ReferenceEquals(ccTmp, null)) try { ccTmp.enabled = true; } catch { }
                            }
                        }
                        catch { }
                        try
                        {
                            CharacterController ccAny = p2.GetComponent<CharacterController>();
                            if (!ReferenceEquals(ccAny, null)) try { ccAny.enabled = true; } catch { }
                        }
                        catch { }
                    }
                    // bStasis double-guard pos-activate
                    try { p2.SetStasis(false); } catch { }
                    try
                    {
                        Type at2 = typeof(Actor);
                        FieldInfo fb2 = at2.GetField("bStasis", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                        if (!ReferenceEquals(fb2, null)) try { fb2.SetValue(p2, false); } catch { }
                        fb2 = at2.GetField("bAutoStasis", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                        if (!ReferenceEquals(fb2, null)) try { fb2.SetValue(p2, false); } catch { }
                        FieldInfo fa = at2.GetField("bActorActive", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                        if (!ReferenceEquals(fa, null)) try { fa.SetValue(p2, true); } catch { }
                        FieldInfo fp = at2.GetField("bPostInit", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                        if (!ReferenceEquals(fp, null)) try { fp.SetValue(p2, true); } catch { }
                    }
                    catch { }
                }
                catch { }

                // garante chao apos ativar (CC so cola quando active) - warp + Move para primar isGrounded (robusto)
                try
                {
                    Vector3 curPos = Vector3.zero;
                    try { curPos = p2.transform.position; } catch { }
                    Vector3 grounded2 = curPos;
                    try { grounded2 = p2.GetSpawnPosWithRaycast(curPos, false); } catch { grounded2 = curPos; }
                    try
                    {
                        bool same2 = false;
                        try { same2 = (grounded2 - curPos).sqrMagnitude < 0.0001f; } catch { same2 = false; }
                        if (same2)
                        {
                            RaycastHit hit2;
                            Vector3 from2 = curPos + Vector3.up * 32f;
                            try { if (Physics.Raycast(from2, Vector3.down, out hit2, 64f)) grounded2 = hit2.point + Vector3.up * 0.12f; } catch { }
                        }
                        else
                        {
                            try { grounded2 = grounded2 + Vector3.up * 0.12f; } catch { }
                        }
                    }
                    catch { }
                    // extra ray se ainda sem chao proximo (hover)
                    try
                    {
                        RaycastHit hitChk2;
                        bool hasNear = false;
                        try { hasNear = Physics.Raycast(grounded2 + Vector3.up * 1.5f, Vector3.down, out hitChk2, 3f); } catch { hasNear = false; }
                        if (!hasNear)
                        {
                            RaycastHit hit2b;
                            Vector3 from2b = curPos + Vector3.up * 32f;
                            try { if (Physics.Raycast(from2b, Vector3.down, out hit2b, 64f)) grounded2 = hit2b.point + Vector3.up * 0.12f; } catch { }
                        }
                    }
                    catch { }
                    try
                    {
                        CharacterController cc2 = null;
                        try { cc2 = p2.GetComponent<CharacterController>(); } catch { cc2 = null; }
                        try { if (!ReferenceEquals(cc2, null)) cc2.enabled = true; } catch { }
                        try { if (!ReferenceEquals(p2.loco, null)) { p2.loco.enabled = true; } } catch { }
                        // warp sem desabilitar CC (desabilitar perde estado)
                        try { cloneGO.transform.position = grounded2; } catch { }
                        try { p2.transform.position = grounded2; } catch { }
                        try { MethodInfo miSt = typeof(Physics).GetMethod("SyncTransforms", BindingFlags.Public | BindingFlags.Static); if (!ReferenceEquals(miSt, null)) miSt.Invoke(null, null); } catch { }
                        bool didMove = false;
                        if (!ReferenceEquals(cc2, null) && cc2.enabled)
                        {
                            try { cc2.Move(Vector3.down * 0.35f); didMove = true; } catch { }
                            try { MethodInfo miSt2 = typeof(Physics).GetMethod("SyncTransforms", BindingFlags.Public | BindingFlags.Static); if (!ReferenceEquals(miSt2, null)) miSt2.Invoke(null, null); } catch { }
                        }
                        // atualiza cachedPos para nao snap back via interpolador
                        try
                        {
                            FieldInfo fCache = p2.GetType().GetField("cachedPos", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                            if (!ReferenceEquals(fCache, null)) try { fCache.SetValue(p2, grounded2); } catch { }
                            FieldInfo fTrans = p2.GetType().GetField("cachedTransform", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                            if (!ReferenceEquals(fTrans, null)) try { fTrans.SetValue(p2, p2.transform); } catch { }
                            if (!ReferenceEquals(p2.interpolatedTransform, null)) try { p2.interpolatedTransform.ForgetPreviousTransforms(); } catch { }
                            try
                            {
                                InterpolatedTransform it2 = cloneGO.GetComponentInChildren<InterpolatedTransform>();
                                if (!ReferenceEquals(it2, null)) try { it2.ForgetPreviousTransforms(); } catch { }
                            }
                            catch { }
                        }
                        catch { }
                        try
                        {
                            bool isG = false;
                            try { if (!ReferenceEquals(cc2, null)) isG = cc2.isGrounded; } catch { }
                            bool bG = false;
                            try { if (!ReferenceEquals(p2.loco, null)) bG = p2.loco.bGrounded; } catch { }
                            string locoEn = "na"; string ccEn = "na";
                            try { if (!ReferenceEquals(p2.loco, null)) locoEn = ((Behaviour)p2.loco).enabled.ToString(); } catch { }
                            try { if (!ReferenceEquals(cc2, null)) ccEn = cc2.enabled.ToString(); } catch { }
                            try { if (!ReferenceEquals(log, null)) log.LogInfo(string.Format("[YonderMultiplayerMod] post-warp grounded2={0} didMove={1} cc.isGrounded={2} loco.bGrounded={3} loco.enabled={4} cc.enabled={5}", grounded2, didMove, isG, bG, locoEn, ccEn)); } catch { }
                        }
                        catch { }
                    }
                    catch { }
                }
                catch { }

                // pós-SetActive(true): varrer PlayerController[] via FindObjectsOfType, se >1 com nome Player(P2) destruir extras mantendo PlayerRegistry.P2, companion null, log "extra P2 destroyed"
                try
                {
                    PlayerController[] allPcs = null;
                    try { allPcs = UnityEngine.Object.FindObjectsOfType(typeof(PlayerController)) as PlayerController[]; } catch { allPcs = null; }
                    if (!ReferenceEquals(allPcs, null) && allPcs.Length > 1)
                    {
                        PlayerController keeper = null;
                        try { keeper = PlayerRegistry.P2; } catch { keeper = null; }
                        int p2NameCount = 0;
                        for (int i = 0; i < allPcs.Length; i++)
                        {
                            try
                            {
                                PlayerController pc = allPcs[i];
                                if (ReferenceEquals(pc, null)) continue;
                                GameObject go = null;
                                try { go = pc.gameObject; } catch { go = null; }
                                if (ReferenceEquals(go, null)) continue;
                                string n = "";
                                try { n = go.name; } catch { n = ""; }
                                if (n == "Player(P2)") p2NameCount++;
                            }
                            catch { }
                        }
                        if (p2NameCount > 1)
                        {
                            for (int i = 0; i < allPcs.Length; i++)
                            {
                                try
                                {
                                    PlayerController pc = allPcs[i];
                                    if (ReferenceEquals(pc, null)) continue;
                                    if (!ReferenceEquals(keeper, null) && ReferenceEquals(pc, keeper)) continue;
                                    GameObject go = null;
                                    try { go = pc.gameObject; } catch { go = null; }
                                    if (ReferenceEquals(go, null)) continue;
                                    string n = "";
                                    try { n = go.name; } catch { n = ""; }
                                    if (n != "Player(P2)") continue;
                                    try { pc.DestroySpriteCompanion(); } catch { }
                                    try
                                    {
                                        if (!ReferenceEquals(pc.Companions, null)) pc.Companions.Reset();
                                    }
                                    catch { }
                                    try { UnityEngine.Object.Destroy(go); } catch { }
                                    try { if (!ReferenceEquals(log, null)) log.LogInfo("[YonderMultiplayerMod] extra P2 destroyed"); } catch { }
                                }
                                catch { }
                            }
                        }
                    }
                }
                catch { }

                // logs "P2 spawned count/id/hash/pending"
                // P2 pode herdar LanternVis clonada + criar outra via CreateLanternObject (2 tochas) — mantem 1
                try { P2LanternDedupe.EnsureSingleLantern(p2); } catch { }                try
                {
                    int count = 0;
                    try
                    {
                        PlayerController[] pcs = UnityEngine.Object.FindObjectsOfType(typeof(PlayerController)) as PlayerController[];
                        if (!ReferenceEquals(pcs, null)) count = pcs.Length;
                    }
                    catch { count = 0; }
                    int id = 0;
                    try { id = p2.GetInstanceID(); } catch { id = 0; }
                    int hash = 0;
                    try { hash = p2.GetHashCode(); } catch { hash = 0; }
                    int pending = 0;
                    try { pending = pendingCloneIDs.Count; } catch { pending = 0; }
                    try { if (!ReferenceEquals(log, null)) log.LogInfo(string.Format("[YonderMultiplayerMod] P2 spawned count={0} id={1} hash={2} pending={3}", count, id, hash, pending)); } catch { }
                }
                catch { }

                // limpar pending após ativação + log (tardio) - pending cleared post-Start-guard persist
                try
                {
                    if (cloneInstanceID != 0 && pendingCloneIDs.Contains(cloneInstanceID)) pendingCloneIDs.Remove(cloneInstanceID);
                }
                catch { }
                try
                {
                    int p2id3 = 0;
                    try { p2id3 = p2.GetInstanceID(); } catch { p2id3 = 0; }
                    if (p2id3 != 0 && pendingCloneIDs.Contains(p2id3)) pendingCloneIDs.Remove(p2id3);
                }
                catch { }
                try
                {
                    int goId = 0;
                    try { goId = cloneGO.GetInstanceID(); } catch { goId = 0; }
                    if (goId != 0 && pendingCloneIDs.Contains(goId)) pendingCloneIDs.Remove(goId);
                }
                catch { }
                try { pendingCloneIDs.Clear(); } catch { }
                try { if (!ReferenceEquals(log, null)) log.LogInfo("[YonderMultiplayerMod] pending cleared post-Start-guard persist"); } catch { }
                try { Debug.Log("[YonderMultiplayerMod] pending cleared post-Start-guard persist"); } catch { }
                try { lock (_spawnLock) { _spawning = false; } } catch { }

                // WP3.1 — ativa split vertical (P1 topo / P2 baixo) — único ponto de EnableSplit (removido duplicado em Plugin.cs)
                try { SplitScreen.EnableSplit(); } catch { }
            }
            catch (Exception ex)
            {
                try { if (!ReferenceEquals(log, null)) log.LogInfo(string.Format("[YonderMultiplayerMod] TrySpawnP2 outer falhou: {0}: {1}", ex.GetType().Name, ex.Message)); } catch { }
                try
                {
                    isCloning--;
                    if (isCloning < 0) isCloning = 0;
                }
                catch { }
                try { lock (_spawnLock) { _spawning = false; } } catch { }
            }
        }

        private static void SanitizeClone(PlayerController p1, PlayerController p2, GameObject cloneGO, ManualLogSource log)
        {
            // Nome e tag - PKG-2 remove CoopP2, vai direto Untagged
            try { cloneGO.name = "Player(P2)"; } catch { }
            try { cloneGO.tag = "Untagged"; } catch { }
            try { LogSkeletonCensus("sanitize-start", p2, cloneGO, log); } catch { }

            // GUID novo, type, layer
            try { p2.SetGUID(Guid.NewGuid().ToString()); } catch { }
            try { p2.type = Actor.ActorType.PLAYER; } catch { }
            try
            {
                int layer = LayerMask.NameToLayer(StringLibrary.Layer_Player);
                if (layer >= 0) SetLayerRecursively(cloneGO, layer);
            }
            catch { }

            // Destruir AudioListener e AkGameObj em toda hierarquia
            try { RemoveAudioComponents(cloneGO); } catch { }

            // Limpar InterpolatedTransform duplicados
            try { SanitizeInterpolated(cloneGO, p2); } catch { }

            // Reset UpdateController handles copiados via Instantiate (senao P2 nunca entra em FixedTick)
            // Correto: aloca novos handles (se so zerar id no objeto compartilhado, corrompe P1)
            // Step B: also dedupe if Instantiate left duplicate ids (p2handles=2 -> double Tick/FixedTick -> frozen locoAnimPoint + 2x speed)
            try
            {
                try
                {
                    // safe dedupe: scan controller lists and remove any existing handles pointing to P2 before we replace them (avoid Remove(handleId) collision that would corrupt P1)
                    if (!ReferenceEquals(UpdateController.instance, null))
                    {
                        string[] listNames = new string[] { "updates", "fixedUpdates", "lateUpdates", "preFixedTick", "flagChecking" };
                        for (int li = 0; li < listNames.Length; li++)
                        {
                            try
                            {
                                FieldInfo lf = typeof(UpdateController).GetField(listNames[li], BindingFlags.NonPublic | BindingFlags.Instance);
                                if (ReferenceEquals(lf, null)) continue;
                                object listObj = lf.GetValue(UpdateController.instance);
                                System.Collections.IList lst = listObj as System.Collections.IList;
                                if (ReferenceEquals(lst, null)) continue;
                                for (int idx = lst.Count - 1; idx >= 0; idx--)
                                {
                                    try
                                    {
                                        object h = lst[idx];
                                        if (ReferenceEquals(h, null)) continue;
                                        FieldInfo bf = h.GetType().GetField("behaviour", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                                        if (ReferenceEquals(bf, null)) continue;
                                        object beh = bf.GetValue(h);
                                        if (!ReferenceEquals(beh, p2)) continue;
                                        // remove this handle entry safely (swap-remove pattern like controller does)
                                        try
                                        {
                                            FieldInfo idf = h.GetType().GetField("handleId", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                                            if (!ReferenceEquals(idf, null)) idf.SetValue(h, -1);
                                        }
                                        catch { }
                                        try
                                        {
                                            int last = lst.Count - 1;
                                            if (idx != last)
                                            {
                                                object lastH = lst[last];
                                                lst[idx] = lastH;
                                                try
                                                {
                                                    FieldInfo lastId = lastH.GetType().GetField("handleId", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                                                    if (!ReferenceEquals(lastId, null)) lastId.SetValue(lastH, idx);
                                                }
                                                catch { }
                                            }
                                            lst.RemoveAt(last);
                                        }
                                        catch { }
                                    }
                                    catch { }
                                }
                            }
                            catch { }
                        }
                    }
                }
                catch { }
                Type upb = null;
                try { upb = typeof(UpdateMonoBehaviour); } catch { upb = null; }
                if (!ReferenceEquals(upb, null))
                {
                    string[] handleNames = new string[] { "updateHandle", "fixedUpdateHandle", "lateUpdateHandle", "preFixedUpdateHandle", "flagCheckingHandle" };
                    for (int hi = 0; hi < handleNames.Length; hi++)
                    {
                        try
                        {
                            FieldInfo hf = upb.GetField(handleNames[hi], BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                            if (ReferenceEquals(hf, null)) continue;
                            UpdateControllerHandle cur = null;
                            try { cur = hf.GetValue(p2) as UpdateControllerHandle; } catch { cur = null; }
                            if (!ReferenceEquals(cur, null))
                            {
                                try { cur.handleId = -1; } catch { }
                                try { cur.behaviour = p2; } catch { }
                            }
                            UpdateControllerHandle newH = new UpdateControllerHandle();
                            newH.behaviour = p2;
                            newH.handleId = -1;
                            hf.SetValue(p2, newH);
                        }
                        catch { }
                    }
                }
                // will be re-added on next OnEnable; ensure not double-added via manual Add here - let OnEnable handle it
                try { if (!ReferenceEquals(log, null)) log.LogInfo("[YonderMultiplayerMod] handles deduped pre-orphan"); } catch { }
            }
            catch { }

            // Step A probe fix: snapshot bones BEFORE orphan-destroy (needs pre-destroy names; old post-destroy snap was empty -> boneRemap SKIPPED)
            try
            {
                System.Collections.Hashtable snapPre = new System.Collections.Hashtable();
                try
                {
                    SkinnedMeshRenderer[] smrsPre = cloneGO.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                    if (!ReferenceEquals(smrsPre, null))
                    {
                        for (int si = 0; si < smrsPre.Length; si++)
                        {
                            try
                            {
                                if (ReferenceEquals(smrsPre[si], null)) continue;
                                Transform[] bonesPre = null;
                                try { bonesPre = smrsPre[si].bones; } catch { bonesPre = null; }
                                if (ReferenceEquals(bonesPre, null)) continue;
                                string[] namesPre = new string[bonesPre.Length];
                                for (int bi = 0; bi < bonesPre.Length; bi++)
                                {
                                    try { namesPre[bi] = ReferenceEquals(bonesPre[bi], null) ? null : bonesPre[bi].name; } catch { namesPre[bi] = null; }
                                }
                                try { snapPre[smrsPre[si]] = namesPre; } catch { }
                            }
                            catch { }
                        }
                    }
                }
                catch { }
                try { _smrBoneSnapshot = snapPre; } catch { }
                try { if (!ReferenceEquals(log, null)) log.LogInfo(string.Format("[YonderMultiplayerMod] snapPre count={0} smrs", snapPre.Count)); } catch { }
            }
            catch { }

            // Limpa double-body: destroy mesh orfa congelada do clone antes de rebuildar
            try
            {
                GameObject skRoot = null;
                try
                {
                    CharacterSkeletonRefs sk = null;
                    try { sk = p2.GetSkeletonRef(); } catch { sk = null; }
                    if (!ReferenceEquals(sk, null)) skRoot = sk.gameObject;
                    else
                    {
                        // fallback via reflection private field skeletonRoot
                        FieldInfo fSk = p2.GetType().GetField("skeletonRoot", BindingFlags.NonPublic | BindingFlags.Instance);
                        if (!ReferenceEquals(fSk, null)) skRoot = fSk.GetValue(p2) as GameObject;
                    }
                    // Task 2-fix: fields are still null this early post-Instantiate; resolve from
                    // hierarchy so stale renderer-GOs are destroyed BEFORE rebuild (else rebuild appends).
                    if (ReferenceEquals(skRoot, null))
                    {
                        try
                        {
                            CharacterSkeletonRefs[] preAll = cloneGO.GetComponentsInChildren<CharacterSkeletonRefs>(true);
                            if (!ReferenceEquals(preAll, null))
                            {
                                for (int pi = 0; pi < preAll.Length; pi++)
                                {
                                    try
                                    {
                                        if (ReferenceEquals(preAll[pi], null)) continue;
                                        skRoot = preAll[pi].gameObject;
                                        if (!ReferenceEquals(skRoot, null)) break;
                                    }
                                    catch { }
                                }
                            }
                        }
                        catch { }
                        try { if (!ReferenceEquals(log, null)) log.LogInfo(string.Format("[YonderMultiplayerMod] orphan-destroy root={0}", ReferenceEquals(skRoot, null) ? "null" : skRoot.name)); } catch { }
                    }
                }
                catch { skRoot = null; }
                if (!ReferenceEquals(skRoot, null))
                {
                    Renderer[] orphans = null;
                    try { orphans = skRoot.GetComponentsInChildren<Renderer>(true); } catch { orphans = null; }
                    if (!ReferenceEquals(orphans, null))
                    {
                        for (int oi = 0; oi < orphans.Length; oi++)
                        {
                            try
                            {
                                Renderer r = orphans[oi];
                                if (ReferenceEquals(r, null)) continue;
                                GameObject goR = r.gameObject;
                                // best practice: LanternVis/PFX_ColdBreath are code-driven (never rebuilt) - keep them to stay 13/13 vanilla
                                bool exempt = false;
                                try
                                {
                                    if (!ReferenceEquals(goR, null) && (goR.name == "LanternVis" || goR.name == "PFX_ColdBreath")) exempt = true;
                                }
                                catch { }
                                if (exempt) continue;
                                if (!ReferenceEquals(goR, null) && !ReferenceEquals(goR, skRoot))
                                {
                                    try { UnityEngine.Object.DestroyImmediate(goR); } catch { try { UnityEngine.Object.Destroy(goR); } catch { } }
                                }
                            }
                            catch { }
                        }
                    }
                }
            }
            catch { }

            try { LogSkeletonCensus("post-orphan-destroy", p2, cloneGO, log); } catch { }

            // Companions / held items / movimento
            // Listas PROPRIAS do P2 (nao Reset): o clone do Unity pode compartilhar a
            // referencia com o P1, e Reset() apagaria os pets do P1 no join. Instancias
            // novas isolam os dois jogadores (P2CritterPatch registra aqui os pets do P2).
            try { p2.DestroySpriteCompanion(); } catch { }
            try
            {
                p2.Companions = new CritterCompanions(1);
            }
            catch { }
            try
            {
                p2.CritterFollowers = new CritterCompanions(10);
            }
            catch { }
            try { p2.DetachSupportItem(false); } catch { }
            try { p2.DetachHeldTool(); } catch { }
            try { p2.DetachFishingBobber(); } catch { }

            // garantir P2 saudavel: sair de stasis, habilitar locomocao e controller + rewiring CC (static fix)
            try
            {
                try { p2.SetStasis(false); } catch { }
                try
                {
                    // limpa bStasis via reflexao se metodo nao resolver
                    Type at = typeof(Actor);
                    FieldInfo fb = null;
                    try { fb = at.GetField("bStasis", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance); } catch { fb = null; }
                    if (!ReferenceEquals(fb, null)) try { fb.SetValue(p2, false); } catch { }
                    try { fb = at.GetField("bAutoStasis", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance); } catch { }
                    if (!ReferenceEquals(fb, null)) try { fb.SetValue(p2, false); } catch { }
                    // garante bActorActive e bPostInit para FixedTick rodar
                    try
                    {
                        FieldInfo fActive = at.GetField("bActorActive", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                        if (!ReferenceEquals(fActive, null)) try { fActive.SetValue(p2, true); } catch { }
                        FieldInfo fPost = at.GetField("bPostInit", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                        if (!ReferenceEquals(fPost, null)) try { fPost.SetValue(p2, true); } catch { }
                    }
                    catch { }
                }
                catch { }
                try
                {
                    // garante PlayerController enabled em si
                    try { ((Behaviour)p2).enabled = true; } catch { }
                    try { p2.enabled = true; } catch { }
                }
                catch { }
                try
                {
                    if (!ReferenceEquals(p2.loco, null))
                    {
                        try { ((Behaviour)p2.loco).enabled = true; } catch { }
                        try { p2.loco.enabled = true; } catch { }
                        CharacterController ccFromField = null;
                        FieldInfo ccF = null;
                        try
                        {
                            ccF = p2.loco.GetType().GetField("cc", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                            if (!ReferenceEquals(ccF, null))
                            {
                                object ccObj = ccF.GetValue(p2.loco);
                                ccFromField = ccObj as CharacterController;
                                if (!ReferenceEquals(ccFromField, null)) try { ccFromField.enabled = true; } catch { }
                            }
                        }
                        catch { }
                        CharacterController ccOnGO = null;
                        try
                        {
                            ccOnGO = p2.GetComponent<CharacterController>();
                            if (!ReferenceEquals(ccOnGO, null)) try { ccOnGO.enabled = true; } catch { }
                        }
                        catch { }
                        // CRITICAL FIX: se loco.cc null ou aponta para P1/GO errado, rewira para CC do clone (static kinematic -> TransformLocomote vazio)
                        try
                        {
                            bool needRewire = false;
                            if (ReferenceEquals(ccFromField, null)) needRewire = true;
                            else
                            {
                                try
                                {
                                    if (ReferenceEquals(ccFromField.gameObject, null)) needRewire = true;
                                    else if (!ReferenceEquals(ccFromField.gameObject, p2.gameObject) && !ReferenceEquals(ccFromField.gameObject, cloneGO)) needRewire = true;
                                }
                                catch { needRewire = true; }
                            }
                            if (needRewire && !ReferenceEquals(ccOnGO, null) && !ReferenceEquals(ccF, null))
                            {
                                try { ccF.SetValue(p2.loco, ccOnGO); } catch { }
                                try { ccFromField = ccOnGO; } catch { }
                                try { if (!ReferenceEquals(log, null)) log.LogInfo("[YonderMultiplayerMod] Locomotion.cc rewired to P2 CC"); } catch { }
                                try { Debug.Log("[YonderMultiplayerMod] Locomotion.cc rewired"); } catch { }
                            }
                        }
                        catch { }
                        // sanidade do CC: height/radius/skinWidth/stepOffset zerados fazem isGrounded falhar
                        try
                        {
                            CharacterController ccFinal = null;
                            try { ccFinal = ccFromField; } catch { ccFinal = null; }
                            if (ReferenceEquals(ccFinal, null)) try { ccFinal = ccOnGO; } catch { }
                            if (ReferenceEquals(ccFinal, null)) try { ccFinal = p2.loco.cc; } catch { }
                            if (!ReferenceEquals(ccFinal, null))
                            {
                                try { if (ccFinal.height < 0.5f) ccFinal.height = 1.8f; } catch { }
                                try { if (ccFinal.radius < 0.1f) ccFinal.radius = 0.3f; } catch { }
                                try { if (ccFinal.skinWidth < 0.01f) ccFinal.skinWidth = 0.08f; } catch { }
                                try { if (ccFinal.stepOffset < 0.1f) ccFinal.stepOffset = 0.3f; } catch { }
                                try { if (ccFinal.slopeLimit < 30f) ccFinal.slopeLimit = 45f; } catch { }
                                try { ccFinal.enabled = true; } catch { }
                                try { if (!ReferenceEquals(log, null)) log.LogInfo(string.Format("[YonderMultiplayerMod] CC sanity h={0:F2} r={1:F2} skin={2:F3} step={3:F2} enabled={4}", ccFinal.height, ccFinal.radius, ccFinal.skinWidth, ccFinal.stepOffset, ccFinal.enabled)); } catch { }
                            }
                            else
                            {
                                try { if (!ReferenceEquals(log, null)) log.LogInfo("[YonderMultiplayerMod] CC sanity failed - ccFinal still null"); } catch { }
                            }
                        }
                        catch { }
                    }
                    else
                    {
                        try { if (!ReferenceEquals(log, null)) log.LogInfo("[YonderMultiplayerMod] loco null in sanity"); } catch { }
                    }
                }
                catch { }
            }
            catch { }

            // Task 2 root-cause: skeleton fields read null post-Instantiate while the root survives;
            // re-point them from hierarchy BEFORE doll rebuild so RebuildPaperdoll reuses the cloned
            // root instead of spawning a duplicate (whose destroy orphans SMR bones = frozen body).
            try
            {
                CharacterSkeletonRefs preSkel = null;
                try { preSkel = p2.GetSkeletonRef(); } catch { preSkel = null; }
                if (ReferenceEquals(preSkel, null))
                {
                    try
                    {
                        CharacterSkeletonRefs[] preAll = cloneGO.GetComponentsInChildren<CharacterSkeletonRefs>(true);
                        if (!ReferenceEquals(preAll, null))
                        {
                            for (int pi = 0; pi < preAll.Length; pi++)
                            {
                                try { if (!ReferenceEquals(preAll[pi], null)) { preSkel = preAll[pi]; break; } } catch { }
                            }
                        }
                    }
                    catch { }
                }
                if (!ReferenceEquals(preSkel, null))
                {
                    try
                    {
                        FieldInfo fSkel = FindFieldUp(p2.GetType(), "skeleton");
                        if (!ReferenceEquals(fSkel, null)) try { fSkel.SetValue(p2, preSkel); } catch { }
                    }
                    catch { }
                    GameObject preRoot = null;
                    try { preRoot = preSkel.gameObject; } catch { preRoot = null; }
                    if (!ReferenceEquals(preRoot, null))
                    {
                        try
                        {
                            FieldInfo fRoot = FindFieldUp(p2.GetType(), "skeletonRoot");
                            if (!ReferenceEquals(fRoot, null)) try { fRoot.SetValue(p2, preRoot); } catch { }
                        }
                        catch { }
                        Animation preAnim = null;
                        try { preAnim = preRoot.GetComponent<Animation>(); } catch { preAnim = null; }
                        if (!ReferenceEquals(preAnim, null))
                        {
                            try
                            {
                                FieldInfo fAnim = FindFieldUp(p2.GetType(), "anim");
                                if (!ReferenceEquals(fAnim, null)) try { fAnim.SetValue(p2, preAnim); } catch { }
                            }
                            catch { }
                        }
                    }
                    string preName = "?";
                    try { if (!ReferenceEquals(preRoot, null)) preName = preRoot.name; } catch { }
                    try { if (!ReferenceEquals(log, null)) log.LogInfo(string.Format("[YonderMultiplayerMod] skel-preresolve keeper={0}", preName)); } catch { }
                }
                else
                {
                    try { if (!ReferenceEquals(log, null)) log.LogInfo("[YonderMultiplayerMod] skel-preresolve none-found"); } catch { }
                }
            }
            catch { }
            // (snapshot already taken pre-destroy - Step A - see snapPre count above)

            // dollData clone + rebuild paperdoll
            try
            {
                PaperDollData src = null;
                try { src = p1.GetPaperDoll(); } catch { src = null; }
                if (!ReferenceEquals(src, null))
                {
                    PaperDollData cloned = null;
                    try { cloned = src.Clone(); } catch { cloned = null; }
                    if (!ReferenceEquals(cloned, null))
                    {
                        try
                        {
                            CharacterSkeletonRefs skel = null;
                            try { skel = p2.GetSkeletonRef(); } catch { skel = null; }
                            if (!ReferenceEquals(skel, null)) cloned.SetLinkedSkeleton(skel);
                        }
                        catch { }
                        try { p2.dollData = cloned; } catch { }
                        try { cloned.ClearBuiltComponents(); } catch { }
                        try { p2.BuildOrUpdatePaperDoll(); } catch { }
                        // vanilla InitActor also does UpdateDollBodyMods after Build
                        try { System.Reflection.MethodInfo miUpdBody = p2.GetType().GetMethod("UpdateDollBodyMods", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance); if (!ReferenceEquals(miUpdBody, null)) miUpdBody.Invoke(p2, null); } catch { }
                    }
                }
            }
            catch { }

            // FIX UpdateHeldWeights NRE: clone's AnimationState refs are null after Instantiate (AnimationState is not cloned). Rebind as Yonder PreInit does, using same needed logic from P1.
            // Best practice: keep vanilla reuse (clone's skeleton) for mesh 13/13. Fresh prefab destroyed doll meshes (rends 1) - reverted.
            // Stalled time (idleT 0 vs P1 advancing) is fixed via minimal manual advance below, not by fresh instantiate.
            try
            {
                bool needCreate = false;
                try
                {
                    CharacterSkeletonRefs[] allSkels = null;
                    try { allSkels = cloneGO.GetComponentsInChildren<CharacterSkeletonRefs>(true); } catch { allSkels = null; }
                    int skelCount = 0;
                    try { if (!ReferenceEquals(allSkels, null)) skelCount = allSkels.Length; } catch { skelCount = 0; }
                    if (skelCount == 0)
                    {
                        needCreate = true;
                    }
                    else
                    {
                        // re-point p2 fields at the keeper so anim/tools bind the visible rig
                        CharacterSkeletonRefs keeper = null;
                        try { keeper = p2.GetSkeletonRef(); } catch { keeper = null; }
                        bool keeperValid = false;
                        try
                        {
                            if (!ReferenceEquals(keeper, null) && !ReferenceEquals(allSkels, null))
                            {
                                for (int si = 0; si < allSkels.Length; si++)
                                {
                                    try { if (ReferenceEquals(allSkels[si], keeper)) { keeperValid = true; break; } } catch { }
                                }
                            }
                        }
                        catch { keeperValid = false; }
                        if (!keeperValid)
                        {
                            try { keeper = allSkels[0]; } catch { keeper = null; }
                        }
                        if (skelCount > 1 && !ReferenceEquals(keeper, null))
                        {
                            try
                            {
                                for (int si = 0; si < allSkels.Length; si++)
                                {
                                    try
                                    {
                                        CharacterSkeletonRefs s = allSkels[si];
                                        if (ReferenceEquals(s, null) || ReferenceEquals(s, keeper)) continue;
                                        GameObject goS = null;
                                        try { goS = s.gameObject; } catch { goS = null; }
                                        if (!ReferenceEquals(goS, null)) try { UnityEngine.Object.DestroyImmediate(goS); } catch { try { UnityEngine.Object.Destroy(goS); } catch { } }
                                    }
                                    catch { }
                                }
                            }
                            catch { }
                        }
                        try
                        {
                            if (!ReferenceEquals(keeper, null))
                            {
                                FieldInfo fSkel = FindFieldUp(p2.GetType(), "skeleton");
                                if (!ReferenceEquals(fSkel, null)) try { fSkel.SetValue(p2, keeper); } catch { }
                                GameObject kRoot = null;
                                try { kRoot = keeper.gameObject; } catch { kRoot = null; }
                                if (!ReferenceEquals(kRoot, null))
                                {
                                    Animation kAnim = null;
                                    try { kAnim = kRoot.GetComponent<Animation>(); } catch { kAnim = null; }
                                    if (!ReferenceEquals(kAnim, null))
                                    {
                                        FieldInfo fAnim = FindFieldUp(p2.GetType(), "anim");
                                        if (!ReferenceEquals(fAnim, null)) try { fAnim.SetValue(p2, kAnim); } catch { }
                                    }
                                    FieldInfo fRoot = FindFieldUp(p2.GetType(), "skeletonRoot");
                                    if (!ReferenceEquals(fRoot, null)) try { fRoot.SetValue(p2, kRoot); } catch { }
                                }
                            }
                        }
                        catch { }
                        try { if (!ReferenceEquals(log, null) && skelCount > 1) log.LogInfo(string.Format("[YonderMultiplayerMod] skeleton dedupe count={0} keeper={1}", skelCount, ReferenceEquals(keeper, null) ? "null" : keeper.gameObject.name)); } catch { }
                        needCreate = false;
                    }
                    if (needCreate)
                    {
                        try
                        {
                            System.Reflection.MethodInfo miCreate = p2.GetType().GetMethod("CreateAndBindSkeleton", BindingFlags.NonPublic | BindingFlags.Instance);
                            if (!ReferenceEquals(miCreate, null)) try { miCreate.Invoke(p2, null); } catch { }
                            else
                            {
                                // fallback via base type
                                Type t = p2.GetType();
                                while (!ReferenceEquals(t, null) && ReferenceEquals(miCreate, null))
                                {
                                    miCreate = t.GetMethod("CreateAndBindSkeleton", BindingFlags.NonPublic | BindingFlags.Instance);
                                    t = t.BaseType;
                                }
                                if (!ReferenceEquals(miCreate, null)) try { miCreate.Invoke(p2, null); } catch { }
                            }
                            try { if (!ReferenceEquals(log, null)) log.LogInfo("[YonderMultiplayerMod] CreateAndBindSkeleton invoked for P2"); } catch { }
                            // vanilla: after fresh skeleton, re-link dollData and rebuild (otherwise meshes still bound to destroyed old)
                            try
                            {
                                PaperDollData dd = null;
                                try { dd = p2.dollData; } catch { dd = null; }
                                if (!ReferenceEquals(dd, null))
                                {
                                    CharacterSkeletonRefs sk2 = null;
                                    try { sk2 = p2.GetSkeletonRef(); } catch { sk2 = null; }
                                    if (!ReferenceEquals(sk2, null)) try { dd.SetLinkedSkeleton(sk2); } catch { }
                                    try { dd.ClearBuiltComponents(); } catch { }
                                    try { p2.BuildOrUpdatePaperDoll(); } catch { }
                                    try { System.Reflection.MethodInfo miBody = p2.GetType().GetMethod("UpdateDollBodyMods", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance); if (!ReferenceEquals(miBody, null)) miBody.Invoke(p2, null); } catch { }
                                }
                            }
                            catch { }
                        }
                        catch { }
                    }
                }
                catch { }
                // rebind anim states as in PlayerController.PreInitActor:412-452
                try
                {
                    Animation anim = null;
                    CharacterSkeletonRefs skeleton = null;
                    try { anim = p2.anim; } catch { }
                    if (ReferenceEquals(anim, null))
                    {
                        try { FieldInfo fA = p2.GetType().GetField("anim", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance); if (!ReferenceEquals(fA, null)) anim = fA.GetValue(p2) as Animation; } catch { }
                    }
                    try { skeleton = p2.GetSkeletonRef(); } catch { }
                    if (ReferenceEquals(skeleton, null))
                    {
                        try { FieldInfo fS = p2.GetType().GetField("skeleton", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance); if (!ReferenceEquals(fS, null)) skeleton = fS.GetValue(p2) as CharacterSkeletonRefs; } catch { }
                    }
                    if (!ReferenceEquals(anim, null) && !ReferenceEquals(skeleton, null))
                    {
                        try { System.Reflection.MethodInfo miSetup = p2.GetType().GetMethod("SetupChoppingAnims", BindingFlags.NonPublic | BindingFlags.Instance); if (!ReferenceEquals(miSetup, null)) try { miSetup.Invoke(p2, null); } catch { } } catch { }
                        try { if (!ReferenceEquals(anim[StringLibrary.Sword_Swipe01], null)) { var s = anim[StringLibrary.Sword_Swipe01]; s.AddMixingTransform(skeleton.skel_Spine0, true); s.layer = 3; } } catch { }
                        try { if (!ReferenceEquals(anim[StringLibrary.Anim_GrassSlash_01], null)) { var s = anim[StringLibrary.Anim_GrassSlash_01]; s.layer = 3; s.AddMixingTransform(skeleton.skel_Spine0, true); } } catch { }
                        try { if (!ReferenceEquals(anim[StringLibrary.Anim_Jump], null)) anim[StringLibrary.Anim_Jump].layer = 4; } catch { }
                        try { if (!ReferenceEquals(anim[StringLibrary.Anim_Fall], null)) anim[StringLibrary.Anim_Fall].layer = 4; } catch { }
                        try { var s = anim[StringLibrary.Anim_FallRecoverTop]; if (!ReferenceEquals(s, null)) { s.layer = 4; Helpers.Anim_AddMixingList(s, skeleton.recoverTopList); } } catch { }
                        try { var s = anim[StringLibrary.Anim_FallRecoverLegs]; if (!ReferenceEquals(s, null)) { s.layer = 5; Helpers.Anim_AddMixingList(s, skeleton.recoverLegsList); } } catch { }
                        try { var s = anim[StringLibrary.Anim_JumpRecoverTop]; if (!ReferenceEquals(s, null)) { s.layer = 4; Helpers.Anim_AddMixingList(s, skeleton.recoverTopList); } } catch { }
                        try { var s = anim[StringLibrary.Anim_JumpRecoverLegs]; if (!ReferenceEquals(s, null)) { s.layer = 5; Helpers.Anim_AddMixingList(s, skeleton.recoverLegsList); } } catch { }
                        try { if (!ReferenceEquals(anim[StringLibrary.Anim_ButtSlide], null)) anim[StringLibrary.Anim_ButtSlide].layer = 6; } catch { }
                        try { if (!ReferenceEquals(anim[StringLibrary.Anim_ForwardRoll], null)) anim[StringLibrary.Anim_ForwardRoll].layer = 6; } catch { }
                        // held lantern/tool - same as Yonder PreInit 429-444
                        try
                        {
                            AnimationState lan = null;
                            AnimationState tool = null;
                            try { lan = anim[StringLibrary.HoldLantern]; } catch { lan = null; }
                            try { tool = anim[StringLibrary.HoldTool]; } catch { tool = null; }
                            if (!ReferenceEquals(lan, null))
                            {
                                try { lan.AddMixingTransform(skeleton.skel_LeftClavicle, true); } catch { }
                                try { lan.blendMode = AnimationBlendMode.Blend; } catch { }
                                try { lan.layer = 7; } catch { }
                                try { lan.weight = 0f; } catch { }
                                try { lan.enabled = false; } catch { }
                                try { FieldInfo fLanState = p2.GetType().GetField("heldLanternAnimState", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance); if (!ReferenceEquals(fLanState, null)) fLanState.SetValue(p2, lan); } catch { }
                            }
                            if (!ReferenceEquals(tool, null))
                            {
                                try { tool.AddMixingTransform(skeleton.skel_RightClavicle, true); } catch { }
                                try { tool.blendMode = AnimationBlendMode.Blend; } catch { }
                                try { tool.layer = 7; } catch { }
                                try { tool.weight = 0f; } catch { }
                                try { tool.enabled = false; } catch { }
                                try { FieldInfo fToolState = p2.GetType().GetField("heldToolAnimState", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance); if (!ReferenceEquals(fToolState, null)) fToolState.SetValue(p2, tool); } catch { }
                            }
                            try { FieldInfo fLanW = p2.GetType().GetField("heldLanternWeightTarget", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance); if (!ReferenceEquals(fLanW, null)) fLanW.SetValue(p2, 0f); } catch { }
                            try { FieldInfo fLanWC = p2.GetType().GetField("heldLanternWeightCurrent", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance); if (!ReferenceEquals(fLanWC, null)) fLanWC.SetValue(p2, 0f); } catch { }
                            try { FieldInfo fToolW = p2.GetType().GetField("heldToolWeightTarget", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance); if (!ReferenceEquals(fToolW, null)) fToolW.SetValue(p2, 0f); } catch { }
                            try { FieldInfo fToolWC = p2.GetType().GetField("heldToolWeightCurrent", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance); if (!ReferenceEquals(fToolWC, null)) fToolWC.SetValue(p2, 0f); } catch { }
                        }
                        catch { }
                        try { if (!ReferenceEquals(anim[StringLibrary.Fishing_IdleForward], null)) anim[StringLibrary.Fishing_IdleForward].layer = 3; } catch { }
                        try { if (!ReferenceEquals(anim[StringLibrary.Fishing_IdleBack], null)) anim[StringLibrary.Fishing_IdleBack].layer = 3; } catch { }
                        try { if (!ReferenceEquals(anim[StringLibrary.Fishing_IdleLeft], null)) anim[StringLibrary.Fishing_IdleLeft].layer = 3; } catch { }
                        try { if (!ReferenceEquals(anim[StringLibrary.Fishing_IdleRight], null)) anim[StringLibrary.Fishing_IdleRight].layer = 3; } catch { }
                        try { if (!ReferenceEquals(anim[StringLibrary.Fishing_ReelingForward], null)) anim[StringLibrary.Fishing_ReelingForward].layer = 3; } catch { }
                        try { if (!ReferenceEquals(anim[StringLibrary.Fishing_ReelingBack], null)) anim[StringLibrary.Fishing_ReelingBack].layer = 3; } catch { }
                        try { if (!ReferenceEquals(anim[StringLibrary.Fishing_ReelingLeft], null)) anim[StringLibrary.Fishing_ReelingLeft].layer = 3; } catch { }
                        try { if (!ReferenceEquals(anim[StringLibrary.Fishing_ReelingRight], null)) anim[StringLibrary.Fishing_ReelingRight].layer = 3; } catch { }
                        try { FieldInfo fBInter = p2.GetType().GetField("bInteraction", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance); if (!ReferenceEquals(fBInter, null)) fBInter.SetValue(p2, false); } catch { }
                        // Spawn hygiene: Instantiate copies P1's live interaction state into P2
                        // (targetActor, prompt type, shared WorldIcon refs). If P1 had a prompt
                        // ("Press X to fish", "Talk...") P2 is born holding it and blinks/fights
                        // P1 over the shared HUD pool. P2 recomputes its own target on next
                        // UpdateInteractionTarget; P2 icons are driven by P2WorldIconManager.
                        try { FieldInfo f = FindFieldUp(p2.GetType(), "targetActor"); if (!ReferenceEquals(f, null)) f.SetValue(p2, null); } catch { }
                        try { FieldInfo f = FindFieldUp(p2.GetType(), "interactPromptType"); if (!ReferenceEquals(f, null)) f.SetValue(p2, UIMenu_InGameHUD.WorldIconType.NONE); } catch { }
                        try { FieldInfo f = FindFieldUp(p2.GetType(), "playerInteractPromptRef"); if (!ReferenceEquals(f, null)) f.SetValue(p2, null); } catch { }
                        try { FieldInfo f = FindFieldUp(p2.GetType(), "playerIconRef"); if (!ReferenceEquals(f, null)) f.SetValue(p2, null); } catch { }
                        try { FieldInfo f = FindFieldUp(p2.GetType(), "iconType"); if (!ReferenceEquals(f, null)) f.SetValue(p2, UIMenu_InGameHUD.WorldIconType.NONE); } catch { }
                        try { FieldInfo f = FindFieldUp(p2.GetType(), "bHideInteractionPromptIcons"); if (!ReferenceEquals(f, null)) f.SetValue(p2, false); } catch { }
                        // Step B vanilla-faithful: mirror P1's anim globals instead of hardcoding, then PlayIdle as P1 InitActor:579/3445
                        try
                        {
                            // copy globals from P1 to stay vanilla (P1 was AlwaysAnimate/noPhys/auto per P1Anim log)
                            try
                            {
                                Animation p1Anim = null;
                                try { p1Anim = p1.anim; } catch { p1Anim = null; }
                                if (!ReferenceEquals(p1Anim, null) && !ReferenceEquals(anim, null))
                                {
                                    try { anim.cullingType = p1Anim.cullingType; } catch { try { anim.cullingType = AnimationCullingType.AlwaysAnimate; } catch { } }
                                    try { anim.enabled = p1Anim.enabled; } catch { try { anim.enabled = true; } catch { } }
                                    try { anim.animatePhysics = p1Anim.animatePhysics; } catch { }
                                    try { anim.playAutomatically = p1Anim.playAutomatically; } catch { }
                                    // copy wrapMode for key clips from P1 to stay vanilla
                                    string[] keys = new string[] { StringLibrary.Idle, StringLibrary.Walk, StringLibrary.Run, StringLibrary.Anim_Jump, StringLibrary.Anim_Fall };
                                    for (int ki = 0; ki < keys.Length; ki++)
                                    {
                                        try
                                        {
                                            AnimationState s1 = p1Anim[keys[ki]];
                                            AnimationState s2 = anim[keys[ki]];
                                            if (ReferenceEquals(s1, null) || ReferenceEquals(s2, null)) continue;
                                            try { s2.wrapMode = s1.wrapMode; } catch { }
                                            try { if (!ReferenceEquals(s1.clip, null) && !ReferenceEquals(s2.clip, null)) s2.clip.wrapMode = s1.clip.wrapMode; } catch { }
                                        }
                                        catch { }
                                    }
                                    try { if (!ReferenceEquals(anim[StringLibrary.Idle], null)) { var st = anim[StringLibrary.Idle]; try { st.enabled = true; } catch { } try { st.weight = 1f; } catch { } } } catch { }
                                }
                                else
                                {
                                    try { anim.cullingType = AnimationCullingType.AlwaysAnimate; } catch { }
                                    try { anim.enabled = true; } catch { }
                                    try { anim.animatePhysics = false; } catch { }
                                    try { anim.playAutomatically = true; } catch { }
                                    try { if (!ReferenceEquals(anim[StringLibrary.Idle], null)) { var st = anim[StringLibrary.Idle]; try { st.wrapMode = WrapMode.Loop; } catch { } try { st.enabled = true; } catch { } try { st.weight = 1f; } catch { } } } catch { }
                                    try { if (!ReferenceEquals(anim[StringLibrary.Walk], null)) { var st = anim[StringLibrary.Walk]; try { st.wrapMode = WrapMode.Loop; } catch { } } } catch { }
                                    try { if (!ReferenceEquals(anim[StringLibrary.Run], null)) { var st = anim[StringLibrary.Run]; try { st.wrapMode = WrapMode.Loop; } catch { } } } catch { }
                                }
                            }
                            catch { }
                            string playDiag = "?";
                            try
                            {
                                try { anim.Play(StringLibrary.Idle); playDiag = "PlayIdle"; } catch (Exception ex) { playDiag = "PlayIdleEx:" + ex.GetType().Name; }
                                try { anim.Sample(); } catch { }
                                // mirror P1 InitActor's PlayAnimation_Idle: moveWeight 0 pe_Action IDLE AnimUpdate
                                try { FieldInfo fMw = p2.GetType().GetField("moveWeight", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance); if (!ReferenceEquals(fMw, null)) fMw.SetValue(p2, 0f); } catch { }
                                try { FieldInfo fPeA = p2.GetType().GetField("pe_Action", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance); if (!ReferenceEquals(fPeA, null) && !ReferenceEquals(fPeA.FieldType, null)) { try { object idleVal = Enum.Parse(fPeA.FieldType, "IDLE"); fPeA.SetValue(p2, idleVal); } catch { } } } catch { }
                                try
                                {
                                    System.Reflection.MethodInfo miUpd = p2.GetType().GetMethod("AnimUpdate", BindingFlags.NonPublic | BindingFlags.Instance);
                                    if (!ReferenceEquals(miUpd, null)) miUpd.Invoke(p2, null);
                                }
                                catch { }
                            }
                            catch { }
                            try { if (!ReferenceEquals(log, null)) log.LogInfo(string.Format("[YonderMultiplayerMod] force PlayIdle {0} wrap Loop cull AlwaysAnimate sample", playDiag)); } catch { }
                        }
                        catch { }
                        try { if (!ReferenceEquals(log, null)) log.LogInfo("[YonderMultiplayerMod] anim states rebound for P2 (Yonder PreInit)"); } catch { }
                    }
                    else
                    {
                        try { if (!ReferenceEquals(log, null)) log.LogInfo(string.Format("[YonderMultiplayerMod] anim rebind skipped animNull={0} skelNull={1}", ReferenceEquals(anim, null), ReferenceEquals(skeleton, null))); } catch { }
                    }
                }
                catch { }
            }
            catch { }

            // Task 2 safety net: remap SMR bones to keeper by name (repairs refs to destroyed dup root).
            // Safe no-op when all live: rewrites identical refs. fixed=0 leftDead=0 means healthy.
            try
            {
                CharacterSkeletonRefs keeper = null;
                try { keeper = p2.GetSkeletonRef(); } catch { keeper = null; }
                GameObject keeperGO = null;
                try { if (!ReferenceEquals(keeper, null)) keeperGO = keeper.gameObject; } catch { keeperGO = null; }
                System.Collections.Hashtable snap = null;
                try { snap = _smrBoneSnapshot; } catch { snap = null; }
                if (!ReferenceEquals(keeperGO, null) && !ReferenceEquals(snap, null) && snap.Count > 0)
                {
                    System.Collections.Hashtable byName = new System.Collections.Hashtable();
                    try
                    {
                        Transform[] allT = keeperGO.GetComponentsInChildren<Transform>(true);
                        if (!ReferenceEquals(allT, null))
                        {
                            for (int ti = 0; ti < allT.Length; ti++)
                            {
                                try
                                {
                                    if (ReferenceEquals(allT[ti], null)) continue;
                                    if (byName.ContainsKey(allT[ti].name)) continue;
                                    byName[allT[ti].name] = allT[ti];
                                }
                                catch { }
                            }
                        }
                    }
                    catch { }
                    int fixedCount = 0;
                    int leftDead = 0;
                    try
                    {
                        foreach (System.Collections.DictionaryEntry de in snap)
                        {
                            try
                            {
                                SkinnedMeshRenderer smr = de.Key as SkinnedMeshRenderer;
                                string[] names = de.Value as string[];
                                if (ReferenceEquals(smr, null) || ReferenceEquals(names, null)) continue;
                                Transform[] cur = null;
                                try { cur = smr.bones; } catch { cur = null; }
                                if (ReferenceEquals(cur, null) || cur.Length != names.Length) continue;
                                bool changed = false;
                                bool hasDead = false;
                                for (int bi = 0; bi < cur.Length; bi++)
                                {
                                    bool ok = false;
                                    try
                                    {
                                        if (!ReferenceEquals(cur[bi], null)) { string bn = cur[bi].name; ok = true; }
                                    }
                                    catch { ok = false; }
                                    // Task B: live bones bound OUTSIDE the keeper (e.g. P1's Bip001 via
                                    // dollData refs) render P1's pose, not P2's -> remap by name like dead ones
                                    bool needsFix = !ok;
                                    if (ok && !ReferenceEquals(keeperGO, null))
                                    {
                                        try { if (!cur[bi].IsChildOf(keeperGO.transform)) needsFix = true; } catch { needsFix = true; }
                                    }
                                    if (needsFix)
                                    {
                                        hasDead = true;
                                        string want = null;
                                        try { if (bi < names.Length) want = names[bi]; } catch { want = null; }
                                        if (!ReferenceEquals(want, null) && byName.ContainsKey(want))
                                        {
                                            try { cur[bi] = byName[want] as Transform; changed = true; } catch { }
                                        }
                                    }
                                }
                                if (changed) { try { smr.bones = cur; fixedCount++; } catch { } }
                                if (hasDead && !changed) leftDead++;
                            }
                            catch { }
                        }
                    }
                    catch { }
                    try { if (!ReferenceEquals(log, null)) log.LogInfo(string.Format("[YonderMultiplayerMod] boneRemap fixed={0} leftDead={1}", fixedCount, leftDead)); } catch { }
                }
                else
                {
                    int sc = -2;
                    try { if (!ReferenceEquals(snap, null)) sc = snap.Count; } catch { sc = -3; }
                    try { if (!ReferenceEquals(log, null)) log.LogInfo(string.Format("[YonderMultiplayerMod] boneRemap SKIPPED keeperNull={0} snapNull={1} snapCount={2}", ReferenceEquals(keeperGO, null), ReferenceEquals(snap, null), sc)); } catch { }
                }
            }
            catch { }

            // PKG-2 init manual minimo sem SetPlayerPos: cachedTransform, cachedPos, safeRespawnPos, ForgetPreviousTransforms, position direto, RemoveAllMovement guardado
            try { p2.RemoveAllMovement(); } catch { }
            try
            {
                Vector3 pos = Vector3.zero;
                Vector3 right = Vector3.right;
                try { pos = p1.GetPos(); } catch { try { pos = p1.transform.position; } catch { } }
                try { right = p1.GetRight(); } catch { try { right = p1.transform.right; } catch { } }
                Vector3 target = pos + right * 2f;
                // raycast para chao: evita bGrounded=False / hover -> airControl 0 mata walk
                try
                {
                    Vector3 grounded = target;
                    try { grounded = p1.GetSpawnPosWithRaycast(target, false); } catch { grounded = target; }
                    // fallback local se vanilla ray retornou o proprio target (array.Length 0 ou layerMask invalido)
                    try
                    {
                        bool same = false;
                        try { same = (grounded - target).sqrMagnitude < 0.0001f; } catch { same = false; }
                        if (same)
                        {
                            RaycastHit hit;
                            Vector3 from = target + Vector3.up * 32f;
                            try
                            {
                                if (Physics.Raycast(from, Vector3.down, out hit, 64f))
                                {
                                    grounded = hit.point + Vector3.up * 0.08f;
                                }
                            }
                            catch { }
                        }
                        else
                        {
                            // garante pequeno offset acima do chao para o CC nao enterrar
                            try { grounded = grounded + Vector3.up * 0.08f; } catch { }
                        }
                    }
                    catch { }
                    target = grounded;
                }
                catch { }

                // position direto sem SetPlayerPos (warp manual, nao chama Reset) - faz CC warp correto para nao ficar hover (fix: nao desabilitar CC antes de pos, SyncTransforms, move maior)
                try
                {
                    CharacterController ccWarp = null;
                    try { ccWarp = p2.GetComponent<CharacterController>(); } catch { ccWarp = null; }
                    if (!ReferenceEquals(ccWarp, null)) try { ccWarp.enabled = true; } catch { }
                    try { if (!ReferenceEquals(p2.loco, null)) try { p2.loco.enabled = true; p2.loco.bGravity = true; } catch { } } catch { }
                    try { ((Behaviour)p2).enabled = true; } catch { }
                    try
                    {
                        // garante pos valida: se target ainda hover, refaz raycast generico
                        try
                        {
                            bool needRay = false;
                            try { needRay = (target - (pos + right * 2f)).sqrMagnitude < 0.0001f; } catch { needRay = false; }
                            // se ainda no ar, tenta ray com layermask generico
                            RaycastHit hitChk;
                            Vector3 probe = target + Vector3.up * 1.5f;
                            bool hasGroundNear = false;
                            try { hasGroundNear = Physics.Raycast(probe, Vector3.down, out hitChk, 3f); } catch { hasGroundNear = false; }
                            if (!hasGroundNear) needRay = true;
                            if (needRay)
                            {
                                RaycastHit hit;
                                Vector3 from = (pos + right * 2f) + Vector3.up * 32f;
                                try { if (Physics.Raycast(from, Vector3.down, out hit, 64f)) target = hit.point + Vector3.up * 0.12f; } catch { }
                            }
                        }
                        catch { }
                    }
                    catch { }
                    try
                    {
                        // warp direto sem toggle enabled (toggling perde collision state)
                        try { cloneGO.transform.position = target; } catch { }
                        try { p2.transform.position = target; } catch { }
                        try { MethodInfo miSt = typeof(Physics).GetMethod("SyncTransforms", BindingFlags.Public | BindingFlags.Static); if (!ReferenceEquals(miSt, null)) miSt.Invoke(null, null); } catch { }
                    }
                    catch { }
                    try
                    {
                        if (!ReferenceEquals(ccWarp, null) && ccWarp.enabled)
                        {
                            try { ccWarp.Move(Vector3.down * 0.35f); } catch { }
                            try { MethodInfo miSt2 = typeof(Physics).GetMethod("SyncTransforms", BindingFlags.Public | BindingFlags.Static); if (!ReferenceEquals(miSt2, null)) miSt2.Invoke(null, null); } catch { }
                            try
                            {
                                bool groundedAfter = false;
                                try { groundedAfter = ccWarp.isGrounded; } catch { groundedAfter = false; }
                                try { if (!ReferenceEquals(log, null)) log.LogInfo(string.Format("[YonderMultiplayerMod] Sanitize warp target={0} isGroundedAfterMove={1} enabled={2}", target, groundedAfter, ccWarp.enabled)); } catch { }
                            }
                            catch { }
                        }
                        else
                        {
                            try { if (!ReferenceEquals(log, null)) log.LogInfo(string.Format("[YonderMultiplayerMod] Sanitize warp target={0} cc null/disabled, pos set only", target)); } catch { }
                        }
                    }
                    catch { }
                }
                catch
                {
                    try { cloneGO.transform.position = target; } catch { }
                    try { p2.transform.position = target; } catch { }
                }

                // hover fix: 0.5f temp guarded by IsUmbrellaOpen (preserve 0.4 umbrella glide)
                try
                {
                    bool isUmbSpawner = false;
                    try { isUmbSpawner = IsUmbrellaOpen(p2); } catch { isUmbSpawner = false; }
                    if (!isUmbSpawner && !ReferenceEquals(p2.loco, null))
                    {
                        FieldInfo acF = p2.loco.GetType().GetField("airControl", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                        if (!ReferenceEquals(acF, null)) try { acF.SetValue(p2.loco, 0.5f); } catch { }
                    }
                }
                catch { }

                // cachedTransform = transform
                try
                {
                    FieldInfo f = p2.GetType().GetField("cachedTransform", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    if (!ReferenceEquals(f, null))
                    {
                        try { f.SetValue(p2, p2.transform); } catch { }
                    }
                }
                catch { }

                // cachedPos
                try
                {
                    FieldInfo f2 = p2.GetType().GetField("cachedPos", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    if (!ReferenceEquals(f2, null))
                    {
                        try { f2.SetValue(p2, target); } catch { }
                    }
                    else
                    {
                        FieldInfo f2b = p2.GetType().GetField("m_cachedPos", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                        if (!ReferenceEquals(f2b, null))
                        {
                            try { f2b.SetValue(p2, target); } catch { }
                        }
                    }
                }
                catch { }

                // safeRespawnPos array via safeRespawnNum - FIX NRE when clone has null array (Reset skipped via SaveGuard)
                try
                {
                    FieldInfo fNum = p2.GetType().GetField("safeRespawnNum", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    if (ReferenceEquals(fNum, null))
                    {
                        try { fNum = p2.GetType().GetField("m_safeRespawnNum", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance); } catch { fNum = null; }
                    }
                    // fallback: busca na hierarquia (PlayerController define static)
                    if (ReferenceEquals(fNum, null))
                    {
                        try { fNum = typeof(PlayerController).GetField("safeRespawnNum", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic); } catch { fNum = null; }
                    }
                    FieldInfo fArr = p2.GetType().GetField("safeRespawnPos", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    if (ReferenceEquals(fArr, null))
                    {
                        try { fArr = p2.GetType().GetField("safeRespawnPositions", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance); } catch { fArr = null; }
                    }
                    if (ReferenceEquals(fArr, null))
                    {
                        try { fArr = p2.GetType().GetField("m_safeRespawnPos", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance); } catch { fArr = null; }
                    }
                    // fallback base chain
                    if (ReferenceEquals(fArr, null))
                    {
                        try
                        {
                            Type bt = p2.GetType().BaseType;
                            while (!ReferenceEquals(bt, null) && ReferenceEquals(fArr, null))
                            {
                                fArr = bt.GetField("safeRespawnPos", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                                bt = bt.BaseType;
                            }
                        }
                        catch { }
                    }
                    int numVal = 10;
                    try
                    {
                        if (!ReferenceEquals(fNum, null))
                        {
                            object no = null;
                            try { no = fNum.GetValue(p2); } catch { try { no = fNum.GetValue(null); } catch { no = null; } }
                            if (no is int) numVal = (int)no;
                        }
                    }
                    catch { numVal = 10; }
                    if (numVal <= 0) numVal = 10;
                    Vector3[] arr = null;
                    bool needCreate = false;
                    object arrObj = null;
                    try { if (!ReferenceEquals(fArr, null)) arrObj = fArr.GetValue(p2); } catch { arrObj = null; }
                    if (arrObj is Vector3[]) arr = (Vector3[])arrObj;
                    if (ReferenceEquals(arr, null)) needCreate = true;
                    else if (arr.Length != numVal) needCreate = true;
                    if (needCreate && !ReferenceEquals(fArr, null))
                    {
                        try
                        {
                            Vector3[] newArr = new Vector3[numVal];
                            for (int ni = 0; ni < newArr.Length; ni++) newArr[ni] = target;
                            fArr.SetValue(p2, newArr);
                            arr = newArr;
                            try { if (!ReferenceEquals(log, null)) log.LogInfo(string.Format("[YonderMultiplayerMod] safeRespawnPos allocated len={0}", numVal)); } catch { }
                        }
                        catch { }
                    }
                    else if (!ReferenceEquals(arr, null) && arr.Length > 0)
                    {
                        try
                        {
                            int idx = 0;
                            try
                            {
                                FieldInfo fIdx = p2.GetType().GetField("respawnPosIndex", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                                if (!ReferenceEquals(fIdx, null)) { object io = fIdx.GetValue(p2); if (io is int) idx = (int)io; }
                            }
                            catch { idx = 0; }
                            if (idx < 0) idx = 0;
                            if (idx >= arr.Length) idx = arr.Length - 1;
                            arr[idx] = target;
                            try { fArr.SetValue(p2, arr); } catch { }
                        }
                        catch { }
                    }
                    // garante candidatos e follow
                    try
                    {
                        FieldInfo fCand = p2.GetType().GetField("safeRespawnPosCandidate", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                        if (ReferenceEquals(fCand, null)) fCand = p2.GetType().GetField("m_safeRespawnPosCandidate", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                        if (!ReferenceEquals(fCand, null)) try { fCand.SetValue(p2, target); } catch { }
                    }
                    catch { }
                    try
                    {
                        FieldInfo fFollow = p2.GetType().GetField("safeFollowPos", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                        if (ReferenceEquals(fFollow, null)) fFollow = p2.GetType().GetField("m_safeFollowPos", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                        if (!ReferenceEquals(fFollow, null)) try { fFollow.SetValue(p2, target); } catch { }
                    }
                    catch { }
                    try
                    {
                        FieldInfo fDue = p2.GetType().GetField("bDueForCandidateUpdate", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                        if (!ReferenceEquals(fDue, null)) try { fDue.SetValue(p2, false); } catch { }
                        FieldInfo fNew = p2.GetType().GetField("bNewSafePosCandidate", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                        if (!ReferenceEquals(fNew, null)) try { fNew.SetValue(p2, false); } catch { }
                        FieldInfo fRidx = p2.GetType().GetField("respawnPosIndex", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                        if (!ReferenceEquals(fRidx, null)) try { fRidx.SetValue(p2, 0); } catch { }
                        FieldInfo fLidx = p2.GetType().GetField("lastRespawnIndex", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                        if (!ReferenceEquals(fLidx, null)) try { fLidx.SetValue(p2, 0); } catch { }
                        FieldInfo fHv = p2.GetType().GetField("heightVariance", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                        if (!ReferenceEquals(fHv, null)) try { fHv.SetValue(p2, 5f); } catch { }
                        FieldInfo fPy = p2.GetType().GetField("prevYPos", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                        if (!ReferenceEquals(fPy, null)) try { fPy.SetValue(p2, target.y); } catch { }
                    }
                    catch { }
                }
                catch { }

                // ForgetPreviousTransforms apos mover
                try
                {
                    if (!ReferenceEquals(p2.interpolatedTransform, null)) p2.interpolatedTransform.ForgetPreviousTransforms();
                }
                catch { }
                try
                {
                    InterpolatedTransform it = null;
                    try { it = cloneGO.GetComponentInChildren<InterpolatedTransform>(); } catch { it = null; }
                    if (!ReferenceEquals(it, null)) it.ForgetPreviousTransforms();
                }
                catch { }

                // RemoveAllMovement guardado apos posicionar
                try { p2.RemoveAllMovement(); } catch { }
                try
                {
                    if (!ReferenceEquals(p2.loco, null)) p2.loco.RemoveAllMovement();
                }
                catch { }
                try { LogSkeletonCensus("sanitize-end", p2, cloneGO, log); } catch { }
            }
            catch { }
        }

        private static System.Collections.Hashtable _smrBoneSnapshot;

        private static FieldInfo FindFieldUp(Type t, string name)
        {
            try
            {
                while (!ReferenceEquals(t, null))
                {
                    FieldInfo f = null;
                    try { f = t.GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance); } catch { f = null; }
                    if (!ReferenceEquals(f, null)) return f;
                    try { t = t.BaseType; } catch { return null; }
                }
            }
            catch { }
            return null;
        }

        internal static void LogSkeletonCensus(string stage, PlayerController p2, GameObject cloneGO, ManualLogSource log)
        {
            try
            {
                int skelCount = -1;
                string skelNames = "";
                try
                {
                    CharacterSkeletonRefs[] all = cloneGO.GetComponentsInChildren<CharacterSkeletonRefs>(true);
                    if (!ReferenceEquals(all, null))
                    {
                        skelCount = all.Length;
                        for (int i = 0; i < all.Length; i++)
                        {
                            try
                            {
                                if (ReferenceEquals(all[i], null)) continue;
                                string nm = "?";
                                try { nm = all[i].gameObject.name; } catch { nm = "?"; }
                                bool active = false;
                                try { active = all[i].gameObject.activeInHierarchy; } catch { }
                                if (skelNames.Length > 0) skelNames = skelNames + "|";
                                skelNames = skelNames + nm + (active ? "(on)" : "(off)");
                            }
                            catch { }
                        }
                    }
                }
                catch { }
                int animCount = -1;
                try
                {
                    Animation[] anims = cloneGO.GetComponentsInChildren<Animation>(true);
                    if (!ReferenceEquals(anims, null)) animCount = anims.Length;
                }
                catch { }
                int rendCount = -1;
                try
                {
                    Renderer[] rends = cloneGO.GetComponentsInChildren<Renderer>(true);
                    if (!ReferenceEquals(rends, null)) rendCount = rends.Length;
                }
                catch { }
                string skRootName = "null";
                try
                {
                    FieldInfo fR = FindFieldUp(p2.GetType(), "skeletonRoot");
                    if (!ReferenceEquals(fR, null))
                    {
                        GameObject r = fR.GetValue(p2) as GameObject;
                        if (!ReferenceEquals(r, null)) skRootName = r.name;
                    }
                }
                catch { skRootName = "err"; }
                string animGO = "null";
                string skelGO = "null";
                try
                {
                    Animation a = null;
                    try { a = p2.anim; } catch { }
                    if (ReferenceEquals(a, null))
                    {
                        FieldInfo fA = FindFieldUp(p2.GetType(), "anim");
                        if (!ReferenceEquals(fA, null)) a = fA.GetValue(p2) as Animation;
                    }
                    if (!ReferenceEquals(a, null) && !ReferenceEquals(a.gameObject, null)) animGO = a.gameObject.name;
                }
                catch { animGO = "err"; }
                try
                {
                    CharacterSkeletonRefs s = null;
                    try { s = p2.GetSkeletonRef(); } catch { }
                    if (!ReferenceEquals(s, null) && !ReferenceEquals(s.gameObject, null)) skelGO = s.gameObject.name;
                }
                catch { skelGO = "err"; }
                // Task 1: anim owners + renderer grouping vs keeper + PlayerController census
                string animOwners = "";
                try
                {
                    Animation[] anims = cloneGO.GetComponentsInChildren<Animation>(true);
                    if (!ReferenceEquals(anims, null))
                    {
                        for (int i = 0; i < anims.Length; i++)
                        {
                            try
                            {
                                if (ReferenceEquals(anims[i], null)) continue;
                                string path = "?";
                                try { path = RelPath(anims[i].transform, cloneGO); } catch { path = "?"; }
                                string aEn = "?";
                                try { aEn = anims[i].enabled ? "en" : "dis"; } catch { }
                                string cull = "?";
                                try { cull = anims[i].cullingType.ToString(); } catch { }
                                if (animOwners.Length > 0) animOwners = animOwners + "|";
                                animOwners = animOwners + path + ":" + aEn + ":" + cull;
                            }
                            catch { }
                        }
                    }
                }
                catch { }
                int rendsUnderKeeper = -1;
                string rendOutsiders = "";
                try
                {
                    GameObject keeperGO = null;
                    try
                    {
                        CharacterSkeletonRefs ks = null;
                        try { ks = p2.GetSkeletonRef(); } catch { ks = null; }
                        if (!ReferenceEquals(ks, null)) keeperGO = ks.gameObject;
                    }
                    catch { }
                    Renderer[] rends = cloneGO.GetComponentsInChildren<Renderer>(true);
                    if (!ReferenceEquals(rends, null))
                    {
                        rendsUnderKeeper = 0;
                        for (int i = 0; i < rends.Length; i++)
                        {
                            try
                            {
                                if (ReferenceEquals(rends[i], null)) continue;
                                bool under = false;
                                try { if (!ReferenceEquals(keeperGO, null)) under = rends[i].transform.IsChildOf(keeperGO.transform); } catch { }
                                if (under) rendsUnderKeeper++;
                                else
                                {
                                    string nm = "?";
                                    try { nm = rends[i].gameObject.name; } catch { }
                                    if (rendOutsiders.Length > 0) rendOutsiders = rendOutsiders + "|";
                                    rendOutsiders = rendOutsiders + nm;
                                }
                            }
                            catch { }
                        }
                    }
                }
                catch { }
                string pcCensus = "";
                try
                {
                    PlayerController[] pcs = UnityEngine.Object.FindObjectsOfType<PlayerController>();
                    if (!ReferenceEquals(pcs, null))
                    {
                        for (int i = 0; i < pcs.Length; i++)
                        {
                            try
                            {
                                if (ReferenceEquals(pcs[i], null)) continue;
                                string nm = "?";
                                try { nm = pcs[i].gameObject.name; } catch { }
                                bool act = false;
                                try { act = pcs[i].gameObject.activeInHierarchy; } catch { }
                                string tg = "?";
                                try { tg = pcs[i].gameObject.tag; } catch { }
                                string which = "?";
                                try
                                {
                                    if (ReferenceEquals(pcs[i], p2)) which = "P2";
                                    else if (!ReferenceEquals(PlayerController.instance, null) && ReferenceEquals(pcs[i], PlayerController.instance)) which = "P1singleton";
                                }
                                catch { }
                                if (pcCensus.Length > 0) pcCensus = pcCensus + "|";
                                pcCensus = pcCensus + nm + "[" + which + "]" + (act ? "(on)" : "(off)") + "#" + tg;
                            }
                            catch { }
                        }
                    }
                }
                catch { pcCensus = "err"; }
                // Task 2 probe: per-SMR bone liveness + root ownership (keeper-bound vs P1-bound)
                string smrBones = "";
                try
                {
                    GameObject keeperGO2 = null;
                    try
                    {
                        CharacterSkeletonRefs ks2 = null;
                        try { ks2 = p2.GetSkeletonRef(); } catch { ks2 = null; }
                        if (!ReferenceEquals(ks2, null)) keeperGO2 = ks2.gameObject;
                    }
                    catch { keeperGO2 = null; }
                    SkinnedMeshRenderer[] smrs = cloneGO.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                    if (!ReferenceEquals(smrs, null))
                    {
                        for (int i = 0; i < smrs.Length; i++)
                        {
                            try
                            {
                                if (ReferenceEquals(smrs[i], null)) continue;
                                string mn = "?";
                                try { mn = smrs[i].gameObject.name; } catch { mn = "?"; }
                                int live = 0, nullc = 0, dead = 0, total = 0, under = 0;
                                string top = "?";
                                try
                                {
                                    Transform[] bones = smrs[i].bones;
                                    if (!ReferenceEquals(bones, null))
                                    {
                                        total = bones.Length;
                                        Transform firstLive = null;
                                        for (int bi = 0; bi < bones.Length; bi++)
                                        {
                                            try
                                            {
                                                if (ReferenceEquals(bones[bi], null)) { nullc++; continue; }
                                                string bn = bones[bi].name;
                                                live++;
                                                if (ReferenceEquals(firstLive, null)) firstLive = bones[bi];
                                                try
                                                {
                                                    if (!ReferenceEquals(keeperGO2, null) && bones[bi].IsChildOf(keeperGO2.transform)) under++;
                                                }
                                                catch { }
                                            }
                                            catch { dead++; }
                                        }
                                        if (!ReferenceEquals(firstLive, null))
                                        {
                                            try
                                            {
                                                Transform cur = firstLive;
                                                int depth = 0;
                                                try { while (!ReferenceEquals(cur.parent, null) && depth < 24) { cur = cur.parent; depth++; } } catch { }
                                                try { top = cur.name; } catch { top = "?"; }
                                            }
                                            catch { top = "?"; }
                                        }
                                        else if (total > 0) top = "all-dead";
                                    }
                                }
                                catch { }
                                if (smrBones.Length > 0) smrBones = smrBones + "|";
                                smrBones = smrBones + mn + "=" + live + "/" + total + "/dead" + dead + "/k" + under + "@" + top + (nullc > 0 ? "/null" + nullc : "");
                            }
                            catch { }
                        }
                    }
                    if (smrBones.Length == 0) smrBones = "none";
                }
                catch { }
                try { if (!ReferenceEquals(log, null)) log.LogInfo(string.Format("[YonderMultiplayerMod] census {0} skels={1}[{2}] anims={3} rends={4} skeletonRoot={5} p2.anim@{6} p2.skel@{7} animOwn=[{8}] rendsKeeper={9} outsiders=[{10}] pcs=[{11}] smr=[{12}]", stage, skelCount, skelNames, animCount, rendCount, skRootName, animGO, skelGO, animOwners, rendsUnderKeeper, rendOutsiders, pcCensus, smrBones)); } catch { }
                try { Debug.Log(string.Format("[YonderMultiplayerMod] census {0} skels={1} anims={2} rends={3}", stage, skelCount, animCount, rendCount)); } catch { }
            }
            catch { }
        }

        private static string RelPath(Transform t, GameObject root)
        {
            try
            {
                string p = "";
                int depth = 0;
                Transform cur = t;
                while (!ReferenceEquals(cur, null) && depth < 12)
                {
                    string nm = "?";
                    try { nm = cur.name; } catch { }
                    p = (p.Length == 0) ? nm : (nm + "/" + p);
                    try
                    {
                        if (!ReferenceEquals(root, null) && !ReferenceEquals(cur.gameObject, null) && ReferenceEquals(cur.gameObject, root)) break;
                        cur = cur.parent;
                    }
                    catch { break; }
                    depth++;
                }
                return p;
            }
            catch { return "?"; }
        }

        private static int CountHandlesFor(UpdateController uc, string listField, PlayerController p2, out string idList)
        {
            idList = "";
            int n = 0;
            try
            {
                if (ReferenceEquals(uc, null) || ReferenceEquals(p2, null)) return 0;
                FieldInfo f = typeof(UpdateController).GetField(listField, BindingFlags.NonPublic | BindingFlags.Instance);
                if (ReferenceEquals(f, null)) return 0;
                object lo = f.GetValue(uc);
                System.Collections.IList ll = lo as System.Collections.IList;
                if (ReferenceEquals(ll, null)) return 0;
                for (int i = 0; i < ll.Count; i++)
                {
                    try
                    {
                        object h = ll[i];
                        if (ReferenceEquals(h, null)) continue;
                        FieldInfo bf = h.GetType().GetField("behaviour", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                        if (ReferenceEquals(bf, null)) bf = h.GetType().GetField("behaviour");
                        if (ReferenceEquals(bf, null)) continue;
                        if (!ReferenceEquals(bf.GetValue(h), p2)) continue;
                        n++;
                        int hid = -999;
                        try
                        {
                            FieldInfo hf = h.GetType().GetField("handleId", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                            if (!ReferenceEquals(hf, null))
                            {
                                object hv = hf.GetValue(h);
                                if (hv is int) hid = (int)hv;
                            }
                        }
                        catch { }
                        if (idList.Length > 0) idList = idList + ",";
                        idList = idList + i + ":h" + hid;
                    }
                    catch { }
                }
            }
            catch { }
            return n;
        }

        private static void SetLayerRecursively(GameObject go, int layer)
        {
            try
            {
                if (ReferenceEquals(go, null)) return;
                go.layer = layer;
                Transform t = go.transform;
                if (ReferenceEquals(t, null)) return;
                for (int i = 0; i < t.childCount; i++)
                {
                    try
                    {
                        Transform child = t.GetChild(i);
                        if (!ReferenceEquals(child, null)) SetLayerRecursively(child.gameObject, layer);
                    }
                    catch { }
                }
            }
            catch { }
        }

        private static void RemoveAudioComponents(GameObject root)
        {
            try
            {
                AudioListener[] listeners = null;
                try { listeners = root.GetComponentsInChildren<AudioListener>(true); } catch { listeners = null; }
                if (!ReferenceEquals(listeners, null))
                {
                    for (int i = 0; i < listeners.Length; i++)
                    {
                        try
                        {
                            AudioListener al = listeners[i];
                            if (!ReferenceEquals(al, null)) UnityEngine.Object.Destroy(al);
                        }
                        catch { }
                    }
                }

                // Remover AkGameObj e similares via nome de tipo (evita hard ref)
                Component[] comps = null;
                try { comps = root.GetComponentsInChildren<Component>(true); } catch { comps = null; }
                if (!ReferenceEquals(comps, null))
                {
                    for (int i = 0; i < comps.Length; i++)
                    {
                        try
                        {
                            Component c = comps[i];
                            if (ReferenceEquals(c, null)) continue;
                            string tn = "";
                            try { tn = c.GetType().Name; } catch { tn = ""; }
                            if (tn == "AkGameObj" || tn == "AkAudioListener" || tn == "AkBank")
                            {
                                try { UnityEngine.Object.Destroy(c); } catch { }
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }
        }

        private static void SanitizeInterpolated(GameObject cloneGO, PlayerController p2)
        {
            try
            {
                InterpolatedTransform[] its = null;
                try { its = cloneGO.GetComponentsInChildren<InterpolatedTransform>(true); } catch { its = null; }
                if (!ReferenceEquals(its, null) && its.Length > 1)
                {
                    for (int i = 1; i < its.Length; i++)
                    {
                        try { if (!ReferenceEquals(its[i], null)) UnityEngine.Object.Destroy(its[i]); } catch { }
                    }
                }

                InterpolatedTransformUpdater[] ups = null;
                try { ups = cloneGO.GetComponentsInChildren<InterpolatedTransformUpdater>(true); } catch { ups = null; }
                if (!ReferenceEquals(ups, null) && ups.Length > 1)
                {
                    for (int i = 1; i < ups.Length; i++)
                    {
                        try { if (!ReferenceEquals(ups[i], null)) UnityEngine.Object.Destroy(ups[i]); } catch { }
                    }
                }

                // Garantir 1 par e Forget
                try
                {
                    if (!ReferenceEquals(p2.interpolatedTransform, null)) p2.interpolatedTransform.ForgetPreviousTransforms();
                }
                catch { }
                try
                {
                    InterpolatedTransform it = null;
                    try { it = cloneGO.GetComponentInChildren<InterpolatedTransform>(); } catch { it = null; }
                    if (!ReferenceEquals(it, null)) it.ForgetPreviousTransforms();
                }
                catch { }
            }
            catch { }
        }

        public static void DespawnP2()
        {
            // WP3.1 — restaura single-P1 antes de destruir P2
            try { SplitScreen.DisableSplit(); } catch { }
            try
            {
                PlayerController p2 = null;
                try { p2 = PlayerRegistry.P2; } catch { p2 = null; }
                if (!ReferenceEquals(p2, null))
                {
                    try { P2InputGuard.UnregisterP2(p2); } catch { }
                    try
                    {
                        GameObject go = p2.gameObject;
                        if (!ReferenceEquals(go, null)) UnityEngine.Object.Destroy(go);
                    }
                    catch { }
                }
            }
            catch { }
            try { P2InputGuard.UnregisterAll(); } catch { }
            try { PlayerRegistry.ClearP2(); } catch { }
            try { pendingCloneIDs.Clear(); } catch { }
            try { isCloning = 0; } catch { }
            try { lock (_spawnLock) { _spawning = false; } } catch { }
        }

    }
}
