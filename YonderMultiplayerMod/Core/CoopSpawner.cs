using System;
using UnityEngine;
using BepInEx.Logging;

namespace YonderMultiplayerMod.Core
{
    public static class CoopSpawner
    {
        public static bool isCloning = false;

        public static void TrySpawnP2(ManualLogSource log, IInputSource p2source)
        {
            try
            {
                if (!PlayerRegistry.IsP1Available) return;
                if (PlayerRegistry.IsP2Active) return;
                PlayerController p1 = null;
                try { p1 = PlayerRegistry.P1; } catch { p1 = null; }
                if (ReferenceEquals(p1, null)) return;
                if (ReferenceEquals(p1.gameObject, null)) return;

                GameObject cloneGO = null;
                try
                {
                    isCloning = true;
                    cloneGO = UnityEngine.Object.Instantiate(p1.gameObject);
                }
                catch (Exception ex)
                {
                    try { if (!ReferenceEquals(log, null)) log.LogInfo(string.Format("[YonderMultiplayerMod] TrySpawnP2 Instantiate falhou: {0}: {1}", ex.GetType().Name, ex.Message)); } catch { }
                    return;
                }
                finally
                {
                    try { isCloning = false; } catch { }
                }

                if (ReferenceEquals(cloneGO, null)) return;

                try { cloneGO.SetActive(false); } catch { }

                PlayerController p2 = null;
                try { p2 = cloneGO.GetComponent<PlayerController>(); } catch { p2 = null; }
                if (ReferenceEquals(p2, null))
                {
                    try { UnityEngine.Object.Destroy(cloneGO); } catch { }
                    try { if (!ReferenceEquals(log, null)) log.LogInfo("[YonderMultiplayerMod] TrySpawnP2 clone sem PlayerController - destruido"); } catch { }
                    return;
                }

                try
                {
                    SanitizeClone(p1, p2, cloneGO, log);
                }
                catch (Exception ex)
                {
                    try { if (!ReferenceEquals(log, null)) log.LogInfo(string.Format("[YonderMultiplayerMod] TrySpawnP2 Sanitize falhou: {0}: {1}", ex.GetType().Name, ex.Message)); } catch { }
                    try { UnityEngine.Object.Destroy(cloneGO); } catch { }
                    try { PlayerRegistry.ClearP2(); } catch { }
                    return;
                }

                try { PlayerRegistry.SetP2(p2); } catch { }

                try
                {
                    CoopPlayer coop = cloneGO.AddComponent<CoopPlayer>();
                    if (!ReferenceEquals(coop, null)) coop.Init(p2source);
                }
                catch (Exception ex2)
                {
                    try { if (!ReferenceEquals(log, null)) log.LogInfo(string.Format("[YonderMultiplayerMod] CoopPlayer attach falhou: {0}: {1}", ex2.GetType().Name, ex2.Message)); } catch { }
                }

                try { cloneGO.SetActive(true); } catch { }

                try { if (!ReferenceEquals(log, null)) log.LogInfo("[YonderMultiplayerMod] P2 spawned"); } catch { }

                // WP3.1 — ativa split vertical (P1 topo / P2 baixo)
                try { SplitScreen.EnableSplit(); } catch { }
            }
            catch (Exception ex)
            {
                try { if (!ReferenceEquals(log, null)) log.LogInfo(string.Format("[YonderMultiplayerMod] TrySpawnP2 outer falhou: {0}: {1}", ex.GetType().Name, ex.Message)); } catch { }
                try { isCloning = false; } catch { }
            }
        }

        private static void SanitizeClone(PlayerController p1, PlayerController p2, GameObject cloneGO, ManualLogSource log)
        {
            // Nome e tag
            try { cloneGO.name = "Player(P2)"; } catch { }
            try
            {
                cloneGO.tag = "CoopP2";
            }
            catch
            {
                try { cloneGO.tag = "Untagged"; } catch { }
            }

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

            // Remover movimento e posicionar ao lado de P1
            try { p2.RemoveAllMovement(); } catch { }
            try
            {
                Vector3 pos = Vector3.zero;
                Vector3 right = Vector3.right;
                try { pos = p1.GetPos(); } catch { try { pos = p1.transform.position; } catch { } }
                try { right = p1.GetRight(); } catch { try { right = p1.transform.right; } catch { } }
                Vector3 target = pos + right * 2f;
                try { p2.SetPlayerPos(target); } catch
                {
                    try { cloneGO.transform.position = target; } catch { }
                }
                // Forcar ForgetPreviousTransforms apos mover
                try
                {
                    if (!ReferenceEquals(p2.interpolatedTransform, null)) p2.interpolatedTransform.ForgetPreviousTransforms();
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
                    try
                    {
                        GameObject go = p2.gameObject;
                        if (!ReferenceEquals(go, null)) UnityEngine.Object.Destroy(go);
                    }
                    catch { }
                }
            }
            catch { }
            try { PlayerRegistry.ClearP2(); } catch { }
        }
    }
}
