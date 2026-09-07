using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using BepInEx.Logging;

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
                        try { p2.BuildOrUpdatePaperDoll(); } catch { }
                    }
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

                // position direto sem SetPlayerPos
                try { cloneGO.transform.position = target; } catch { }
                try { p2.transform.position = target; } catch { }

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

                // safeRespawnPos array via safeRespawnNum
                try
                {
                    FieldInfo fNum = p2.GetType().GetField("safeRespawnNum", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    if (ReferenceEquals(fNum, null))
                    {
                        try { fNum = p2.GetType().GetField("m_safeRespawnNum", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance); } catch { fNum = null; }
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
                    if (!ReferenceEquals(fNum, null) && !ReferenceEquals(fArr, null))
                    {
                        object numObj = null;
                        try { numObj = fNum.GetValue(p2); } catch { numObj = null; }
                        int num = 0;
                        if (numObj is int) num = (int)numObj;
                        object arrObj = null;
                        try { arrObj = fArr.GetValue(p2); } catch { arrObj = null; }
                        if (arrObj is Vector3[])
                        {
                            Vector3[] arr = (Vector3[])arrObj;
                            if (!ReferenceEquals(arr, null) && arr.Length > 0)
                            {
                                int idx = num;
                                if (idx < 0) idx = 0;
                                if (idx >= arr.Length) idx = arr.Length - 1;
                                try { arr[idx] = target; } catch { }
                                try { fArr.SetValue(p2, arr); } catch { }
                            }
                        }
                        else if (!ReferenceEquals(arrObj, null) && arrObj is Array)
                        {
                            try
                            {
                                Array arr2 = (Array)arrObj;
                                if (!ReferenceEquals(arr2, null) && arr2.Length > 0)
                                {
                                    int idx = num;
                                    if (idx < 0) idx = 0;
                                    if (idx >= arr2.Length) idx = arr2.Length - 1;
                                    try { arr2.SetValue(target, idx); } catch { }
                                }
                            }
                            catch { }
                        }
                    }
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
