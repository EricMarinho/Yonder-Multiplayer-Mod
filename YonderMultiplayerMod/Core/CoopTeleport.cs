using System;
using System.Reflection;
using UnityEngine;

namespace YonderMultiplayerMod.Core
{
    /// <summary>
    /// Servico estatico de teleporte simetrico P1<->P2 (R2). Reusa warp seguro de CoopSpawner
    /// (GetSpawnPosWithRaycast + raycast fallback + CC Move + SyncTransforms + ForgetPreviousTransforms).
    /// Simetrico: qualquer requester vai ate o outro. Bloqueia durante cinematic/pausa/loading.
    /// Net35 Unity 5.6 CLR2 — sem ?. sem interpolacao sem LINQ.
    /// </summary>
    public static class CoopTeleport
    {
        private static float _nextAllowedTime = 0f;
        private static int _lastTeleportFrame = -999;
        private static float _lastTeleportTime = -999f;
        private static string _lastTeleportInfo = "never";

        public static bool TryTeleportToOther(PlayerController requester)
        {
            try
            {
                bool enabled = true;
                try { enabled = CoopConfig.TeleportEnabled; } catch { enabled = true; }
                if (!enabled) return false;

                float cd = 1f;
                try { cd = CoopConfig.TeleportCooldownSec; } catch { cd = 1f; }
                if (cd < 0f) cd = 0f;

                float now = 0f;
                try { now = Time.realtimeSinceStartup; } catch { try { now = Time.time; } catch { now = 0f; } }
                if (now < _nextAllowedTime) return false;
                try
                {
                    int cf = 0;
                    try { cf = Time.frameCount; } catch { cf = -1; }
                    if (cf == _lastTeleportFrame) return false;
                }
                catch { }

                if (ReferenceEquals(requester, null)) return false;
                if (ReferenceEquals(requester.gameObject, null)) return false;

                // bloqueia durante cinematic / pausa / loading / join-in-menus fechado
                try
                {
                    if (SplitScreen.IsCinematicNow()) return false;
                }
                catch { }
                try
                {
                    if (!GameplayGate.IsGameplayReady()) return false;
                }
                catch { }
                // gate extra: se nao ha P2 ativo, nada a fazer
                try
                {
                    if (!PlayerRegistry.IsP2Active) return false;
                }
                catch { return false; }

                PlayerController p1 = null;
                PlayerController p2 = null;
                try { p1 = PlayerRegistry.P1; } catch { p1 = null; }
                try { p2 = PlayerRegistry.P2; } catch { p2 = null; }
                if (ReferenceEquals(p1, null) || ReferenceEquals(p2, null)) return false;
                if (ReferenceEquals(p1.gameObject, null) || ReferenceEquals(p2.gameObject, null)) return false;

                PlayerController other = null;
                string dir = "";
                try
                {
                    if (ReferenceEquals(requester, p1)) { other = p2; dir = "P1->P2"; }
                    else if (ReferenceEquals(requester, p2)) { other = p1; dir = "P2->P1"; }
                    else
                    {
                        // fallback: se requester nao e P1 nem P2 (ex: PlayerRegistry desatualizado), usa distancia
                        // decide pelo mais proximo? Mantem P1 como other para P2 desconhecido
                        other = p1;
                        dir = "other->P1";
                    }
                }
                catch { other = null; }

                if (ReferenceEquals(other, null)) return false;
                if (ReferenceEquals(other.gameObject, null)) return false;

                Vector3 target = Vector3.zero;
                bool gotTarget = false;
                try
                {
                    // tenta GetPos() primeiro, fallback transform.position
                    try { target = other.GetPos(); gotTarget = true; } catch { gotTarget = false; }
                    if (!gotTarget)
                    {
                        try { target = other.transform.position; gotTarget = true; } catch { gotTarget = false; }
                    }
                }
                catch { gotTarget = false; }
                if (!gotTarget) return false;

                // offset leve para nao spawnar exatamente sobreposto (1m na direita do alvo)
                Vector3 offset = Vector3.zero;
                try
                {
                    Vector3 right = other.transform.right;
                    if (right.sqrMagnitude < 0.01f) right = Vector3.right;
                    right.y = 0f;
                    if (right.sqrMagnitude > 0.001f) right.Normalize();
                    else right = Vector3.right;
                    offset = right * 1.2f;
                }
                catch { offset = new Vector3(1.2f, 0f, 0f); }

                Vector3 dest = target + offset;

                // grounded: GetSpawnPosWithRaycast + raycast fallback identico CoopSpawner
                Vector3 grounded = dest;
                try { grounded = requester.GetSpawnPosWithRaycast(dest, false); } catch { grounded = dest; }
                try
                {
                    bool same = false;
                    try { same = (grounded - dest).sqrMagnitude < 0.0001f; } catch { same = false; }
                    if (same)
                    {
                        RaycastHit hit;
                        Vector3 from = dest + Vector3.up * 32f;
                        try { if (Physics.Raycast(from, Vector3.down, out hit, 64f)) grounded = hit.point + Vector3.up * 0.12f; } catch { }
                    }
                    else
                    {
                        try { grounded = grounded + Vector3.up * 0.12f; } catch { }
                    }
                }
                catch { }
                try
                {
                    RaycastHit hitChk;
                    bool hasNear = false;
                    try { hasNear = Physics.Raycast(grounded + Vector3.up * 1.5f, Vector3.down, out hitChk, 3f); } catch { hasNear = false; }
                    if (!hasNear)
                    {
                        RaycastHit hit2;
                        Vector3 from2 = dest + Vector3.up * 32f;
                        try { if (Physics.Raycast(from2, Vector3.down, out hit2, 64f)) grounded = hit2.point + Vector3.up * 0.12f; } catch { }
                    }
                }
                catch { }

                // warp seguro: RemoveAllMovement + stasis false + CC warp + Move + Forget
                try { requester.RemoveAllMovement(); } catch { }
                try
                {
                    if (!ReferenceEquals(requester.loco, null))
                    {
                        try { ((Behaviour)requester.loco).enabled = true; requester.loco.enabled = true; } catch { }
                        try { requester.loco.bGravity = true; } catch { }
                    }
                }
                catch { }
                try { ((Behaviour)requester).enabled = true; requester.enabled = true; } catch { }
                try { requester.SetStasis(false); } catch { }
                try
                {
                    Type at = typeof(Actor);
                    FieldInfo fb = at.GetField("bStasis", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    if (!ReferenceEquals(fb, null)) try { fb.SetValue(requester, false); } catch { }
                    fb = at.GetField("bAutoStasis", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    if (!ReferenceEquals(fb, null)) try { fb.SetValue(requester, false); } catch { }
                    FieldInfo fa = at.GetField("bActorActive", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    if (!ReferenceEquals(fa, null)) try { fa.SetValue(requester, true); } catch { }
                    FieldInfo fp = at.GetField("bPostInit", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    if (!ReferenceEquals(fp, null)) try { fp.SetValue(requester, true); } catch { }
                }
                catch { }

                CharacterController cc = null;
                try { cc = requester.GetComponent<CharacterController>(); } catch { cc = null; }
                if (ReferenceEquals(cc, null) && !ReferenceEquals(requester.loco, null))
                {
                    try { cc = requester.loco.cc; } catch { cc = null; }
                }
                // rewiring CC se necessario
                try
                {
                    if (!ReferenceEquals(requester.loco, null) && !ReferenceEquals(cc, null))
                    {
                        FieldInfo ccF = requester.loco.GetType().GetField("cc", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                        if (!ReferenceEquals(ccF, null))
                        {
                            object cur = null;
                            try { cur = ccF.GetValue(requester.loco); } catch { cur = null; }
                            if (ReferenceEquals(cur, null)) try { ccF.SetValue(requester.loco, cc); } catch { }
                        }
                    }
                }
                catch { }
                try { if (!ReferenceEquals(cc, null)) cc.enabled = true; } catch { }

                // pos direta
                try { requester.gameObject.transform.position = grounded; } catch { }
                try { requester.transform.position = grounded; } catch { }
                try { MethodInfo mi = typeof(Physics).GetMethod("SyncTransforms", BindingFlags.Public | BindingFlags.Static); if (!ReferenceEquals(mi, null)) mi.Invoke(null, null); } catch { }
                bool didMove = false;
                if (!ReferenceEquals(cc, null) && cc.enabled)
                {
                    try { cc.Move(Vector3.down * 0.35f); didMove = true; } catch { }
                    try { MethodInfo mi2 = typeof(Physics).GetMethod("SyncTransforms", BindingFlags.Public | BindingFlags.Static); if (!ReferenceEquals(mi2, null)) mi2.Invoke(null, null); } catch { }
                }
                // cachedPos / interpolated
                try
                {
                    FieldInfo fCache = requester.GetType().GetField("cachedPos", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    if (!ReferenceEquals(fCache, null)) try { fCache.SetValue(requester, grounded); } catch { }
                    FieldInfo fTrans = requester.GetType().GetField("cachedTransform", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    if (!ReferenceEquals(fTrans, null)) try { fTrans.SetValue(requester, requester.transform); } catch { }
                    if (!ReferenceEquals(requester.interpolatedTransform, null)) try { requester.interpolatedTransform.ForgetPreviousTransforms(); } catch { }
                    try
                    {
                        InterpolatedTransform it = requester.gameObject.GetComponentInChildren<InterpolatedTransform>();
                        if (!ReferenceEquals(it, null)) try { it.ForgetPreviousTransforms(); } catch { }
                    }
                    catch { }
                }
                catch { }

                try { requester.RemoveAllMovement(); } catch { }

                // cooldown + log
                try { _nextAllowedTime = now + cd; } catch { _nextAllowedTime = now + 1f; }
                try { _lastTeleportTime = now; } catch { }
                try { _lastTeleportFrame = Time.frameCount; } catch { }
                string groundedStr = "";
                try { groundedStr = string.Format("{0:F1},{1:F1},{2:F1}", grounded.x, grounded.y, grounded.z); } catch { groundedStr = grounded.ToString(); }
                string reqName = "";
                try { reqName = requester.gameObject.name; } catch { reqName = "unknown"; }
                try { _lastTeleportInfo = string.Format("{0} {1} -> {2} didMove={3}", dir, reqName, groundedStr, didMove); } catch { _lastTeleportInfo = dir; }
                try { Debug.Log(string.Format("[YonderMultiplayerMod] teleport {0} to {1} didMove={2}", dir, groundedStr, didMove)); } catch { }

                return true;
            }
            catch (Exception ex)
            {
                try { Debug.Log(string.Format("[YonderMultiplayerMod] teleport failed {0}: {1}", ex.GetType().Name, ex.Message)); } catch { }
                return false;
            }
        }

        public static string GetLastInfo()
        {
            try { return _lastTeleportInfo; } catch { return "unknown"; }
        }

        public static float GetNextAllowed()
        {
            try { return _nextAllowedTime; } catch { return 0f; }
        }

        // Auto-follow de historia: leva P2 até dest do P1 (+offset leve), bypassa gate cinematic.
        // Reusa DoWarp interno. Sem distancia minima — user pediu para manter dispersao livre.
        public static bool MirrorP2To(Vector3 dest, Quaternion rot)
        {
            try
            {
                PlayerController p2 = null;
                PlayerController p1 = null;
                try { p2 = PlayerRegistry.P2; } catch { p2 = null; }
                try { p1 = PlayerRegistry.P1; } catch { p1 = null; }
                if (ReferenceEquals(p2, null) || ReferenceEquals(p1, null)) return false;
                if (ReferenceEquals(p2.gameObject, null)) return false;
                if (ReferenceEquals(p1.gameObject, null)) return false;
                // nao mirror se P2 ja é o requester (evita loop) — aqui sempre P2 é alvo
                Vector3 offset = Vector3.zero;
                try
                {
                    Vector3 right = p1.transform.right;
                    if (right.sqrMagnitude < 0.01f) right = Vector3.right;
                    right.y = 0f;
                    if (right.sqrMagnitude > 0.001f) right.Normalize(); else right = Vector3.right;
                    offset = right * 1.2f;
                }
                catch { offset = new Vector3(1.2f, 0f, 0f); }
                Vector3 destOff = dest + offset;
                return DoWarp(p2, destOff, dest, rot, "story");
            }
            catch { return false; }
        }

        // Anti-void: existe chao (collider) embaixo deste ponto?
        public static bool HasGroundAt(Vector3 pos)
        {
            try
            {
                RaycastHit hit;
                try { if (Physics.Raycast(pos + Vector3.up * 1.5f, Vector3.down, out hit, 3f)) return true; } catch { return false; }
            }
            catch { }
            return false;
        }

        private static Vector3 ResolveGrounded(PlayerController pc, Vector3 dest)
        {
            Vector3 grounded = dest;
            try { grounded = pc.GetSpawnPosWithRaycast(dest, false); } catch { grounded = dest; }
            try
            {
                bool same = false;
                try { same = (grounded - dest).sqrMagnitude < 0.0001f; } catch { same = false; }
                if (same)
                {
                    RaycastHit hit;
                    Vector3 from = dest + Vector3.up * 32f;
                    try { if (Physics.Raycast(from, Vector3.down, out hit, 64f)) grounded = hit.point + Vector3.up * 0.12f; } catch { }
                }
                else
                {
                    try { grounded = grounded + Vector3.up * 0.12f; } catch { }
                }
            }
            catch { }
            try
            {
                RaycastHit hitChk; bool hasNear = false;
                try { hasNear = Physics.Raycast(grounded + Vector3.up * 1.5f, Vector3.down, out hitChk, 3f); } catch { hasNear = false; }
                if (!hasNear)
                {
                    RaycastHit hit2; Vector3 from2 = dest + Vector3.up * 32f;
                    try { if (Physics.Raycast(from2, Vector3.down, out hit2, 64f)) grounded = hit2.point + Vector3.up * 0.12f; } catch { }
                }
            }
            catch { }
            return grounded;
        }

        private static void SealSafeRespawn(PlayerController pc, Vector3 pos)
        {
            try
            {
                if (ReferenceEquals(pc, null)) return;
                if (pos.sqrMagnitude < 0.01f) return;
                FieldInfo fSafe = typeof(PlayerController).GetField("safeRespawnPos", BindingFlags.NonPublic | BindingFlags.Instance);
                if (!ReferenceEquals(fSafe, null))
                {
                    Vector3[] arr = null;
                    try { arr = fSafe.GetValue(pc) as Vector3[]; } catch { arr = null; }
                    if (!ReferenceEquals(arr, null))
                    {
                        for (int si = 0; si < arr.Length; si++) arr[si] = pos;
                    }
                }
                FieldInfo fCand = typeof(PlayerController).GetField("safeRespawnPosCandidate", BindingFlags.NonPublic | BindingFlags.Instance);
                if (!ReferenceEquals(fCand, null)) try { fCand.SetValue(pc, pos); } catch { }
            }
            catch { }
        }

        private static bool DoWarp(PlayerController pc, Vector3 destOff, Vector3 destRaw, Quaternion rot, string reason)
        {
            try
            {
                if (ReferenceEquals(pc, null)) return false;
                if (ReferenceEquals(pc.gameObject, null)) return false;
                // Anti-void (intro/hub ainda streamando): tenta com offset, depois dest
                // cru; se nenhum tem chao embaixo, NAO commita — retorna false para
                // o caller agendar retry em vez de largar o P2 no vazio.
                Vector3 grounded = Vector3.zero;
                bool haveGround = false;
                string picked = "none";
                try
                {
                    Vector3 gOff = ResolveGrounded(pc, destOff);
                    if (HasGroundAt(gOff)) { grounded = gOff; haveGround = true; picked = "offset"; }
                }
                catch { }
                if (!haveGround)
                {
                    try
                    {
                        Vector3 gRaw = ResolveGrounded(pc, destRaw);
                        if (HasGroundAt(gRaw)) { grounded = gRaw; haveGround = true; picked = "raw"; }
                    }
                    catch { }
                }
                if (!haveGround)
                {
                    try
                    {
                        string ds = "";
                        try { ds = string.Format("{0:F1},{1:F1},{2:F1}", destRaw.x, destRaw.y, destRaw.z); } catch { ds = destRaw.ToString(); }
                        Debug.Log(string.Format("[YonderMultiplayerMod] {0} P2 warp refused (no ground yet) dest={1}", reason, ds));
                    }
                    catch { }
                    return false;
                }
                try { pc.RemoveAllMovement(); } catch { }
                try { if (!ReferenceEquals(pc.loco, null)) { try { ((Behaviour)pc.loco).enabled = true; pc.loco.enabled = true; } catch { } try { pc.loco.bGravity = true; } catch { } } } catch { }
                try { ((Behaviour)pc).enabled = true; pc.enabled = true; } catch { }
                try { pc.SetStasis(false); } catch { }
                try
                {
                    Type at = typeof(Actor);
                    FieldInfo fb = at.GetField("bStasis", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    if (!ReferenceEquals(fb, null)) try { fb.SetValue(pc, false); } catch { }
                    fb = at.GetField("bAutoStasis", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    if (!ReferenceEquals(fb, null)) try { fb.SetValue(pc, false); } catch { }
                    FieldInfo fa = at.GetField("bActorActive", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    if (!ReferenceEquals(fa, null)) try { fa.SetValue(pc, true); } catch { }
                    FieldInfo fp = at.GetField("bPostInit", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    if (!ReferenceEquals(fp, null)) try { fp.SetValue(pc, true); } catch { }
                }
                catch { }
                CharacterController cc = null;
                try { cc = pc.GetComponent<CharacterController>(); } catch { cc = null; }
                if (ReferenceEquals(cc, null) && !ReferenceEquals(pc.loco, null)) try { cc = pc.loco.cc; } catch { cc = null; }
                try
                {
                    if (!ReferenceEquals(pc.loco, null) && !ReferenceEquals(cc, null))
                    {
                        FieldInfo ccF = pc.loco.GetType().GetField("cc", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                        if (!ReferenceEquals(ccF, null)) { object cur = null; try { cur = ccF.GetValue(pc.loco); } catch { cur = null; } if (ReferenceEquals(cur, null)) try { ccF.SetValue(pc.loco, cc); } catch { } }
                    }
                }
                catch { }
                try { if (!ReferenceEquals(cc, null)) cc.enabled = true; } catch { }
                try { pc.gameObject.transform.position = grounded; } catch { }
                try { pc.transform.position = grounded; } catch { }
                try { if (!ReferenceEquals(rot, null) && rot != Quaternion.identity) pc.SetPlayerRot(rot); } catch { }
                try { MethodInfo mi = typeof(Physics).GetMethod("SyncTransforms", BindingFlags.Public | BindingFlags.Static); if (!ReferenceEquals(mi, null)) mi.Invoke(null, null); } catch { }
                bool didMove = false;
                if (!ReferenceEquals(cc, null) && cc.enabled) { try { cc.Move(Vector3.down * 0.35f); didMove = true; } catch { } try { MethodInfo mi2 = typeof(Physics).GetMethod("SyncTransforms", BindingFlags.Public | BindingFlags.Static); if (!ReferenceEquals(mi2, null)) mi2.Invoke(null, null); } catch { } }
                try
                {
                    FieldInfo fCache = pc.GetType().GetField("cachedPos", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    if (!ReferenceEquals(fCache, null)) try { fCache.SetValue(pc, grounded); } catch { }
                    FieldInfo fTrans = pc.GetType().GetField("cachedTransform", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    if (!ReferenceEquals(fTrans, null)) try { fTrans.SetValue(pc, pc.transform); } catch { }
                    if (!ReferenceEquals(pc.interpolatedTransform, null)) try { pc.interpolatedTransform.ForgetPreviousTransforms(); } catch { }
                    try { InterpolatedTransform it = pc.gameObject.GetComponentInChildren<InterpolatedTransform>(); if (!ReferenceEquals(it, null)) try { it.ForgetPreviousTransforms(); } catch { } } catch { }
                }
                catch { }
                try { pc.RemoveAllMovement(); } catch { }
                try { SealSafeRespawn(pc, grounded); } catch { }
                string groundedStr = "";
                try { groundedStr = string.Format("{0:F1},{1:F1},{2:F1}", grounded.x, grounded.y, grounded.z); } catch { groundedStr = grounded.ToString(); }
                try { Debug.Log(string.Format("[YonderMultiplayerMod] {0} P2 to {1} picked={2} didMove={3}", reason, groundedStr, picked, didMove)); } catch { }
                return true;
            }
            catch (Exception ex) { try { Debug.Log(string.Format("[YonderMultiplayerMod] MirrorP2 failed {0}:{1}", ex.GetType().Name, ex.Message)); } catch { } return false; }
        }
    }
}
