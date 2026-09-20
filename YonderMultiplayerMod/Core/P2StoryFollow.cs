using System;
using System.Reflection;
using UnityEngine;
using HarmonyLib;

namespace YonderMultiplayerMod.Core
{
    /// <summary>
    /// Auto-follow de historia: quando P1 teleporta via qualquer evento (GenericTeleport/fast-travel,
    /// TeleportKnot, FerryRide, intro barco/caverna), P2 é levado junto (+1.2m offset).
    /// Unica excecao: revive (SetPlayerPos[..., bIsRespawn=true]) nunca entra — cada jogador respawna sozinho.
    /// Whitelist ampla por pedido: tudo menos revive. Bypass cinematic.
    /// </summary>
    public static class P2StoryFollow
    {
        private static bool _isMirroring = false;
        private static Vector3 _pendingDest = Vector3.zero;
        private static Quaternion _pendingRot = Quaternion.identity;
        private static float _nextRetryTime = 0f;
        private static bool _hasPending = false;
        private static Vector3 _lastMirroredDest = new Vector3(9999f, 9999f, 9999f);
        private static float _lastMirrorTime = -999f;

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
                        _pendingDest = dest;
                        _pendingRot = rot;
                        float rt = 0f;
                        try { rt = Time.realtimeSinceStartup; } catch { try { rt = Time.time; } catch { rt = 0f; } }
                        _nextRetryTime = rt + 0.5f;
                        _hasPending = true;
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
                    try { _lastMirrorTime = Time.realtimeSinceStartup; } catch { try { _lastMirrorTime = Time.time; } catch { } }
                    try { Debug.Log(string.Format("[YonderMultiplayerMod] P2StoryFollow {0} to {1}", reason, dest)); } catch { }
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
                float now = 0f;
                try { now = Time.realtimeSinceStartup; } catch { try { now = Time.time; } catch { now = 0f; } }
                if (now < _nextRetryTime) return;
                // timeout 5s
                if (now - _nextRetryTime > 5f) { _hasPending = false; return; }
                bool worldReady = true;
                bool near = true;
                try { worldReady = StreamingController.instance.IsWorldReady(); } catch { worldReady = true; }
                try { var node = StreamingController.instance.GetEnclosedMapNode(_pendingDest); if (!ReferenceEquals(node, null)) near = node.IsActiveNear(); } catch { near = true; }
                if (!worldReady || !near)
                {
                    _nextRetryTime = now + 0.5f;
                    return;
                }
                _hasPending = false;
                TryMirror(_pendingDest, _pendingRot, "retry");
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
                // Hub travel is also per-player even without a recorded interactor.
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
                            bool toHub = false;
                            bool fromHub = false;
                            try { object r = !ReferenceEquals(mToHub, null) ? mToHub.Invoke(hb, null) : null; if (r is bool) toHub = (bool)r; } catch { }
                            try { object r2 = !ReferenceEquals(mFromHub, null) ? mFromHub.Invoke(hb, null) : null; if (r2 is bool) fromHub = (bool)r2; } catch { }
                            if (toHub || fromHub) return;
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
                if (dest.sqrMagnitude < 0.01f) return;
                P2StoryFollow.TryMirror(dest, rot, "GenericTeleport");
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

    [HarmonyPatch(typeof(Event_032_FerryRide), "SequenceStep1")]
    internal static class Patch_FerryRide_Step1
    {
        static void Postfix(Event_032_FerryRide __instance)
        {
            try
            {
                if (ReferenceEquals(__instance, null)) return;
                FieldInfo f = typeof(Event_032_FerryRide).GetField("playerDestination", BindingFlags.Public | BindingFlags.Instance);
                Transform t = null;
                if (!ReferenceEquals(f, null)) t = f.GetValue(__instance) as Transform;
                if (ReferenceEquals(t, null)) return;
                P2StoryFollow.TryMirror(t.position, t.rotation, "FerryRide1");
            }
            catch { }
        }
    }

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
