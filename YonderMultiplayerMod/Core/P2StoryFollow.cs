using System;
using System.Reflection;
using UnityEngine;
using HarmonyLib;

namespace YonderMultiplayerMod.Core
{
    /// <summary>
    /// Auto-follow de historia: quando P1 teleporta via qualquer evento (GenericTeleport/fast-travel,
    /// TeleportKnot, intro barco/caverna, dream to/from hub), P2 é levado junto (+1.2m offset).
    /// FerryRide é per-interactor (P2FerryRidePatch) e nunca espelha — cada jogador viaja sozinho.
    /// Statue hub travel também é per-player — cada um viaja sozinho.
    /// Unica excecao: revive (SetPlayerPos[..., bIsRespawn=true]) nunca entra — cada jogador respawna sozinho.
    /// Anti-void: warp sem chao embaixo é recusado (sem commitar) e reagendado via
    /// pending retry (deadline 15s) em vez de largar o P2 no vazio. Bypass cinematic.
    /// </summary>
    public static class P2StoryFollow
    {
        private static bool _isMirroring = false;
        private static Vector3 _pendingDest = Vector3.zero;
        private static Quaternion _pendingRot = Quaternion.identity;
        private static string _pendingReason = "";
        private static float _nextRetryTime = 0f;
        private static float _pendingDeadline = 0f;
        private static bool _hasPending = false;
        private static Vector3 _lastMirroredDest = new Vector3(9999f, 9999f, 9999f);
        private static float _lastMirrorTime = -999f;

        private static float NowSec()
        {
            try { return Time.realtimeSinceStartup; } catch { try { return Time.time; } catch { return 0f; } }
        }

        private static void ArmPending(Vector3 dest, Quaternion rot, string reason)
        {
            try
            {
                float now = NowSec();
                // preserva deadline original entre re-armes (só cria se não há pendente)
                if (!_hasPending) _pendingDeadline = now + 15f;
                _pendingDest = dest;
                _pendingRot = rot;
                _pendingReason = reason;
                _nextRetryTime = now + 0.5f;
                _hasPending = true;
            }
            catch { }
        }

        public static bool IsEnabled()
        {
            try { return CoopConfig.P2AutoFollowStoryTeleport; } catch { return true; }
        }

        public static void EnsurePatched()
        {
            try
            {
                if (!IsEnabled()) return;
                Harmony harmony = new Harmony("com.seuusuario.yondermultiplayer.p2storyfollow");
                try { PatchCoordinator.EnsureAssemblyPatched(harmony); } catch { }
            }
            catch { }
        }

        public static bool TryMirror(Vector3 dest, Quaternion rot, string reason)
        {
            try
            {
                if (!IsEnabled()) return false;
                if (_isMirroring) return false;
                if (CoopSpawner.isCloning != 0) return false;
                if (!PlayerRegistry.IsP2Active) return false;
                PlayerController p1 = null;
                PlayerController p2 = null;
                try { p1 = PlayerRegistry.P1; } catch { p1 = null; }
                try { p2 = PlayerRegistry.P2; } catch { p2 = null; }
                if (ReferenceEquals(p1, null) || ReferenceEquals(p2, null)) return false;
                if (ReferenceEquals(p1.gameObject, null) || ReferenceEquals(p2.gameObject, null)) return false;

                // debounce: se mesmo destino a <2s, ignora (evita duplo mirror de Step0+Step1 do mesmo evento)
                try
                {
                    float now = 0f;
                    try { now = Time.realtimeSinceStartup; } catch { try { now = Time.time; } catch { now = 0f; } }
                    if ((dest - _lastMirroredDest).sqrMagnitude < 4f && now - _lastMirrorTime < 2f) return false;
                }
                catch { }

                // streaming ainda não pronto? agenda retry em vez de falhar silencioso
                bool worldReady = true;
                bool near = true;
                try
                {
                    worldReady = StreamingController.instance.IsWorldReady();
                }
                catch { worldReady = true; }
                try
                {
                    var node = StreamingController.instance.GetEnclosedMapNode(dest);
                    if (!ReferenceEquals(node, null)) near = node.IsActiveNear();
                }
                catch { near = true; }
                if (!worldReady || !near)
                {
                    try
                    {
                        ArmPending(dest, rot, reason);
                        try { Debug.Log(string.Format("[YonderMultiplayerMod] P2StoryFollow {0} pending worldReady={1} near={2} to {3}", reason, worldReady, near, dest)); } catch { }
                    }
                    catch { }
                    return false;
                }

                _isMirroring = true;
                bool ok = false;
                try { ok = CoopTeleport.MirrorP2To(dest, rot); } catch { ok = false; }
                finally { _isMirroring = false; }
                if (ok)
                {
                    try { _lastMirroredDest = dest; } catch { }
                    try { _lastMirrorTime = NowSec(); } catch { }
                    try
                    {
                        // sucesso supera retry pendente do mesmo destino
                        if (_hasPending && (_pendingDest - dest).sqrMagnitude < 4f) _hasPending = false;
                    }
                    catch { }
                    try { Debug.Log(string.Format("[YonderMultiplayerMod] P2StoryFollow {0} to {1}", reason, dest)); } catch { }
                }
                else
                {
                    // warp recusado (sem chao — hub ainda streamando): reagenda em vez
                    // de dropar, senao o P2 nunca chega / fica no void.
                    try { ArmPending(dest, rot, string.IsNullOrEmpty(reason) ? "retry-noground" : reason + "-noground"); } catch { }
                    try { Debug.Log(string.Format("[YonderMultiplayerMod] P2StoryFollow {0} refused (no ground), pending to {1}", reason, dest)); } catch { }
                }
                return ok;
            }
            catch { return false; }
        }

        public static void Tick()
        {
            try
            {
                if (!_hasPending) return;
                if (!IsEnabled()) { _hasPending = false; return; }
                if (!PlayerRegistry.IsP2Active) { _hasPending = false; return; }
                float now = NowSec();
                if (now < _nextRetryTime) return;
                // deadline 15s desde o primeiro agendamento (cobre streaming da intro)
                if (now > _pendingDeadline) { _hasPending = false; return; }
                bool worldReady = true;
                bool near = true;
                try { worldReady = StreamingController.instance.IsWorldReady(); } catch { worldReady = true; }
                try { var node = StreamingController.instance.GetEnclosedMapNode(_pendingDest); if (!ReferenceEquals(node, null)) near = node.IsActiveNear(); } catch { near = true; }
                if (!worldReady || !near)
                {
                    _nextRetryTime = now + 0.5f;
                    return;
                }
                string reason = _pendingReason;
                Vector3 dest = _pendingDest;
                Quaternion rot = _pendingRot;
                float dl = _pendingDeadline;
                _hasPending = false;
                bool ok = false;
                try { ok = TryMirror(dest, rot, string.IsNullOrEmpty(reason) ? "retry" : reason); } catch { ok = false; }
                // TryMirror re-arma o pending sozinho quando recusa; preserva o
                // deadline original para o retry nao se estender para sempre.
                try { if (_hasPending) _pendingDeadline = dl; } catch { }
                // TryMirror re-arma o pending sozinho quando recusa; se TryMirror
                //debounceou (duplo evento do mesmo destino), considera entregue.
                try
                {
                    if (!ok && !_hasPending)
                    {
                        float t = 0f;
                        try { t = _lastMirrorTime; } catch { t = -999f; }
                        if ((dest - _lastMirroredDest).sqrMagnitude < 4f && now - t < 2f) return;
                        ArmPending(dest, rot, string.IsNullOrEmpty(reason) ? "retry" : reason);
                    }
                }
                catch { }
            }
            catch { _hasPending = false; }
        }
    }

    [HarmonyPatch(typeof(Event_GenericPlayerTeleport), "SequenceStep1")]
    internal static class Patch_GenericPlayerTeleport_Step1
    {
        static void Postfix(Event_GenericPlayerTeleport __instance)
        {
            try
            {
                if (ReferenceEquals(__instance, null)) return;
                // Statue fast-travel is per-player: never mirror. A recent statue
                // interactor (Interact or light-collision trigger) means this
                // GenericTeleport came from a statue, not story/ferry/boat.
                try { if (P2FastTravelStatuePatch.HasRecentInteractor(10f)) return; } catch { }
                // Statue hub travel is also per-player even without a recorded interactor.
                // Dream hub travel (DREAM_TO_HUB / DREAM_FROM_HUB, ex: intro) é historia:
                // P2 vai junto — com destino resolvido abaixo.
                bool dreamIn = false;
                bool dreamOut = false;
                try
                {
                    FieldInfo fh = typeof(Event_GenericPlayerTeleport).GetField("genericTeleportBody", BindingFlags.NonPublic | BindingFlags.Instance);
                    if (!ReferenceEquals(fh, null))
                    {
                        object hb = fh.GetValue(__instance);
                        if (!ReferenceEquals(hb, null))
                        {
                            MethodInfo mToHub = hb.GetType().GetMethod("IsTravelToHub", BindingFlags.Public | BindingFlags.Instance);
                            MethodInfo mFromHub = hb.GetType().GetMethod("IsTravelFromHub", BindingFlags.Public | BindingFlags.Instance);
                            MethodInfo mDreamIn = hb.GetType().GetMethod("IsDreamSequenceIn", BindingFlags.Public | BindingFlags.Instance);
                            MethodInfo mDreamOut = hb.GetType().GetMethod("IsDreamSequenceOut", BindingFlags.Public | BindingFlags.Instance);
                            bool toHub = false;
                            bool fromHub = false;
                            try { object r = !ReferenceEquals(mToHub, null) ? mToHub.Invoke(hb, null) : null; if (r is bool) toHub = (bool)r; } catch { }
                            try { object r2 = !ReferenceEquals(mFromHub, null) ? mFromHub.Invoke(hb, null) : null; if (r2 is bool) fromHub = (bool)r2; } catch { }
                            try { object r3 = !ReferenceEquals(mDreamIn, null) ? mDreamIn.Invoke(hb, null) : null; if (r3 is bool) dreamIn = (bool)r3; } catch { }
                            try { object r4 = !ReferenceEquals(mDreamOut, null) ? mDreamOut.Invoke(hb, null) : null; if (r4 is bool) dreamOut = (bool)r4; } catch { }
                            if ((toHub || fromHub) && !dreamIn && !dreamOut) return;
                        }
                    }
                }
                catch { }
                Vector3 dest = Vector3.zero;
                Quaternion rot = Quaternion.identity;
                bool got = false;
                try
                {
                    FieldInfo f = typeof(Event_GenericPlayerTeleport).GetField("genericTeleportBody", BindingFlags.NonPublic | BindingFlags.Instance);
                    if (!ReferenceEquals(f, null))
                    {
                        object body = f.GetValue(__instance);
                        if (!ReferenceEquals(body, null))
                        {
                            MethodInfo mPos = body.GetType().GetMethod("GetDestinationPos", BindingFlags.Public | BindingFlags.Instance);
                            MethodInfo mRot = body.GetType().GetMethod("GetDestinationRot", BindingFlags.Public | BindingFlags.Instance);
                            if (!ReferenceEquals(mPos, null)) { object v = mPos.Invoke(body, null); if (v is Vector3) { dest = (Vector3)v; got = true; } }
                            if (!ReferenceEquals(mRot, null)) { object r = mRot.Invoke(body, null); if (r is Quaternion) rot = (Quaternion)r; }
                        }
                    }
                }
                catch { got = false; }
                if (!got) return;
                // Dream to-hub resolve o marker via GameObject.Find — falha com o hub
                // ainda inativo (Find só vê ativos). Fallbacks: hubInitialPos do evento,
                // depois P1 vivo (este postfix roda depois do vanilla mover o P1).
                // Nunca espelha (0,0,0): isso largava o P2 no void sob o mundo.
                if (dest.sqrMagnitude < 0.01f && (dreamIn || dreamOut))
                {
                    try
                    {
                        FieldInfo fHub = typeof(Event_GenericPlayerTeleport).GetField("hubInitialPos", BindingFlags.NonPublic | BindingFlags.Instance);
                        if (!ReferenceEquals(fHub, null))
                        {
                            Vector3 hp = (Vector3)fHub.GetValue(__instance);
                            if (hp.sqrMagnitude >= 0.01f) dest = hp;
                        }
                    }
                    catch { }
                    if (dest.sqrMagnitude < 0.01f)
                    {
                        try
                        {
                            PlayerController p1f = null;
                            try { p1f = PlayerRegistry.P1; } catch { p1f = null; }
                            if (ReferenceEquals(p1f, null)) try { p1f = PlayerController.instance; } catch { p1f = null; }
                            if (!ReferenceEquals(p1f, null))
                            {
                                try { dest = p1f.GetPos(); } catch { try { dest = p1f.transform.position; } catch { } }
                                try { rot = p1f.GetRot(); } catch { }
                            }
                        }
                        catch { }
                    }
                }
                if (dest.sqrMagnitude < 0.01f) return;
                string reason = "GenericTeleport";
                try
                {
                    if (dreamIn) reason = "DreamToHub";
                    else if (dreamOut) reason = "DreamFromHub";
                }
                catch { }
                P2StoryFollow.TryMirror(dest, rot, reason);
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(Event_GameIntro_BoatScene), "SequenceStep0")]
    internal static class Patch_BoatScene_Step0
    {
        static void Postfix(Event_GameIntro_BoatScene __instance)
        {
            try
            {
                if (ReferenceEquals(__instance, null)) return;
                FieldInfo f = typeof(Event_GameIntro_BoatScene).GetField("PlayerSpawnPosition", BindingFlags.Public | BindingFlags.Instance);
                Transform t = null;
                if (!ReferenceEquals(f, null)) t = f.GetValue(__instance) as Transform;
                if (ReferenceEquals(t, null)) return;
                P2StoryFollow.TryMirror(t.position, t.rotation, "BoatScene0");
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(Event_GameIntro_BoatScene), "SequenceStep1")]
    internal static class Patch_BoatScene_Step1
    {
        static void Postfix(Event_GameIntro_BoatScene __instance)
        {
            try
            {
                if (ReferenceEquals(__instance, null)) return;
                FieldInfo f = typeof(Event_GameIntro_BoatScene).GetField("PlayerSpawnPosition", BindingFlags.Public | BindingFlags.Instance);
                Transform t = null;
                if (!ReferenceEquals(f, null)) t = f.GetValue(__instance) as Transform;
                if (ReferenceEquals(t, null)) return;
                P2StoryFollow.TryMirror(t.position, t.rotation, "BoatScene1");
            }
            catch { }
        }
    }

    // FerryRide is per-interactor (P2FerryRidePatch) — never auto-mirror.
    // This stub intentionally replaces the old Patch_FerryRide_Step1 postfix so
    // no build or scene keeps dragging the other player along on ferry rides.

    [HarmonyPatch(typeof(Event_GameIntro_WakeUpScene), "SequenceStep8")]
    internal static class Patch_WakeUpScene_Step8
    {
        static void Postfix(Event_GameIntro_WakeUpScene __instance)
        {
            try
            {
                if (ReferenceEquals(__instance, null)) return;
                FieldInfo fPos = typeof(Event_GameIntro_WakeUpScene).GetField("PlayerWakeupPos", BindingFlags.Public | BindingFlags.Instance);
                FieldInfo fRot = typeof(Event_GameIntro_WakeUpScene).GetField("PlayerWakeupRot", BindingFlags.Public | BindingFlags.Instance);
                Transform tp = null; Transform tr = null;
                if (!ReferenceEquals(fPos, null)) tp = fPos.GetValue(__instance) as Transform;
                if (!ReferenceEquals(fRot, null)) tr = fRot.GetValue(__instance) as Transform;
                if (ReferenceEquals(tp, null)) return;
                Quaternion rot = Quaternion.identity;
                if (!ReferenceEquals(tr, null)) rot = tr.rotation;
                else rot = tp.rotation;
                P2StoryFollow.TryMirror(tp.position, rot, "WakeUpScene8");
            }
            catch { }
        }
    }

}
