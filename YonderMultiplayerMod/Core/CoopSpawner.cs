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

                try { cloneGO.SetActive(true); } catch { }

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
                            int p2cnt = 0;
                            FieldInfo fFixed2 = typeof(UpdateController).GetField("fixedUpdates", BindingFlags.NonPublic | BindingFlags.Instance);
                            if (!ReferenceEquals(fFixed2, null))
                            {
                                object lo = fFixed2.GetValue(uc);
                                System.Collections.IList ll = lo as System.Collections.IList;
                                if (!ReferenceEquals(ll, null))
                                {
                                    cnt = ll.Count;
                                    for (int li = 0; li < ll.Count; li++)
                                    {
                                        try
                                        {
                                            object h = ll[li];
                                            if (ReferenceEquals(h, null)) continue;
                                            FieldInfo bf = h.GetType().GetField("behaviour", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                                            if (ReferenceEquals(bf, null)) bf = h.GetType().GetField("behaviour");
                                            if (ReferenceEquals(bf, null)) continue;
                                            if (ReferenceEquals(bf.GetValue(h), p2)) p2cnt++;
                                        }
                                        catch { }
                                    }
                                }
                            }
                            try { if (!ReferenceEquals(log, null)) log.LogInfo(string.Format("[YonderMultiplayerMod] UpdateController fixedUpdates count={0} p2handles={1}", cnt, p2cnt)); } catch { }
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
                try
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
            try
            {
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
                            UpdateControllerHandle newH = new UpdateControllerHandle();
                            newH.behaviour = p2;
                            newH.handleId = -1;
                            hf.SetValue(p2, newH);
                        }
                        catch { }
                    }
                }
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
            try { p2.DestroySpriteCompanion(); } catch { }
            try
            {
                if (!ReferenceEquals(p2.Companions, null)) p2.Companions.Reset();
            }
            catch { }
            try
            {
                if (!ReferenceEquals(p2.CritterFollowers, null)) p2.CritterFollowers.Reset();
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
                    }
                }
            }
            catch { }

            // FIX UpdateHeldWeights NRE: clone's AnimationState refs are null after Instantiate (AnimationState is not cloned). Rebind as Yonder PreInit does, using same needed logic from P1.
            try
            {
                // ensure single skeleton: only CreateAndBindSkeleton when hierarchy truly lacks one;
                // extra roots destroyed (double-body fix). Field null-reads alone must not trigger create.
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

                // da airControl temporario ate primeiro bGrounded True (senao sem chao nao anda)
                try
                {
                    if (!ReferenceEquals(p2.loco, null))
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
                try { if (!ReferenceEquals(log, null)) log.LogInfo(string.Format("[YonderMultiplayerMod] census {0} skels={1}[{2}] anims={3} rends={4} skeletonRoot={5} p2.anim@{6} p2.skel@{7}", stage, skelCount, skelNames, animCount, rendCount, skRootName, animGO, skelGO)); } catch { }
                try { Debug.Log(string.Format("[YonderMultiplayerMod] census {0} skels={1} anims={2} rends={3}", stage, skelCount, animCount, rendCount)); } catch { }
            }
            catch { }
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
