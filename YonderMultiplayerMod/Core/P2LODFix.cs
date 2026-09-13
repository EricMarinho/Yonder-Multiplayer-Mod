using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace YonderMultiplayerMod.Core
{
    /// <summary>
    /// Abordagem A conservadora: LOD do mapa usa uniao minima P1/P2 (pos + camera).
    /// Se qualquer jogador/camera precisa HIGH, tile fica HIGH para ambos. Garante qualidade
    /// mesmo com P1 e P2 em extremos opostos do mapa. Memória limitada: uniao de 2 clusters
    /// (raio ~320m unload) = ~2x vanilla, não mapa inteiro HIGH (tiles entre clusters permanecem LOD2/3).
    /// Net35 Unity 5.6 — sem ?. , sem interpolação.
    /// </summary>
    public static class P2LODFix
    {
        public static void EnsureHooks()
        {
            // Harmony patches são aplicadas via SaveGuard.PatchAll — este método só força log e valida.
            try { Debug.Log("[YonderMultiplayerMod] P2LODFix conservative LOD active (P1+P2 min)"); } catch { }
        }

        internal static bool ShouldUseConservative()
        {
            bool v = true;
            try { v = CoopConfig.P2ConservativeLOD; } catch { v = true; }
            if (!v) return false;
            try
            {
                bool active = false;
                try { active = PlayerRegistry.IsP2Active; } catch { active = false; }
                if (!active) return false;
                return true;
            }
            catch { return false; }
        }

        // Calcula target para um basis (Vector2 delta container) — replica lógica vanilla CheckMapDist
        internal static LODState ComputeTargetForBasis(Vector2 basis)
        {
            try
            {
                float bx = basis.x * basis.x;
                float by = basis.y * basis.y;
                // CheckMapDist(basisSq, targetSq) => basis.x > target || basis.y > target (target já é Sq)
                bool isLOD3 = false;
                try
                {
                    float lod3Sq = SceneController.GetMapLOD3DistSq();
                    if (bx > lod3Sq || by > lod3Sq) isLOD3 = true;
                }
                catch { }
                if (isLOD3)
                {
                    bool dbg = true;
                    try { dbg = StreamingController.instance.DebugLOD3Visible; } catch { dbg = true; }
                    if (dbg) return LODState.LOD3;
                }
                bool isLOD2 = false;
                try
                {
                    float lod2Sq = SceneController.GetMapLOD2DistSq();
                    if (bx > lod2Sq || by > lod2Sq) isLOD2 = true;
                }
                catch { }
                // IsMapCulled check omitted for P2 path — treat as false (não basta culled para upgrade se P2 não vê)
                if (isLOD2) return LODState.LOD2;
                bool isLOD1 = false;
                try
                {
                    float lod1Sq = SceneController.GetMapLOD1DistSq();
                    if (bx > lod1Sq || by > lod1Sq) isLOD1 = true;
                }
                catch { }
                if (isLOD1) return LODState.LOD1;
                return LODState.HIGH;
            }
            catch { return LODState.HIGH; }
        }

        internal static Vector2 GetContainerPos(object node)
        {
            try
            {
                Type t = node.GetType();
                FieldInfo f = t.GetField("containerPos", BindingFlags.NonPublic | BindingFlags.Instance);
                if (!ReferenceEquals(f, null))
                {
                    object v = f.GetValue(node);
                    if (v is Vector2) return (Vector2)v;
                }
            }
            catch { }
            return Vector2.zero;
        }

        internal static Vector2 GetP2Basis(Vector2 containerPos)
        {
            Vector2 best = new Vector2(float.MaxValue, float.MaxValue);
            bool has = false;
            // P2 posição
            try
            {
                PlayerController p2 = null;
                try { p2 = PlayerRegistry.P2; } catch { p2 = null; }
                if (!ReferenceEquals(p2, null) && !ReferenceEquals(p2.gameObject, null))
                {
                    Vector3 p = Vector3.zero;
                    try { p = p2.transform.position; } catch { }
                    if (p.sqrMagnitude < 1e8f)
                    {
                        Vector2 v = new Vector2(p.x, p.z) - containerPos;
                        if (!has || v.sqrMagnitude < best.sqrMagnitude) { best = v; has = true; }
                    }
                }
            }
            catch { }
            // P2 camera
            try
            {
                Transform t = null;
                try { t = SplitScreen.GetP2CameraTransform(); } catch { t = null; }
                if (!ReferenceEquals(t, null))
                {
                    Vector3 cp = t.position;
                    Vector2 v = new Vector2(cp.x, cp.z) - containerPos;
                    if (!has || v.sqrMagnitude < best.sqrMagnitude) { best = v; has = true; }
                }
                else
                {
                    Camera c = null;
                    try { c = SplitScreen.GetP2Camera(); } catch { c = null; }
                    if (!ReferenceEquals(c, null) && !ReferenceEquals(c.transform, null))
                    {
                        Vector3 cp2 = c.transform.position;
                        Vector2 v2 = new Vector2(cp2.x, cp2.z) - containerPos;
                        if (!has || v2.sqrMagnitude < best.sqrMagnitude) { best = v2; has = true; }
                    }
                }
            }
            catch { }
            if (!has) return new Vector2(float.MaxValue, float.MaxValue);
            return best;
        }

        internal static bool IsP2BasisValid(Vector2 v)
        {
            try { return v.x != float.MaxValue && v.y != float.MaxValue; } catch { return false; }
        }
    }

    internal static class P2LODCache
    {
        internal static readonly FieldInfo fContainerPos;
        internal static readonly FieldInfo fTarget;
        internal static readonly FieldInfo fCurrent;
        internal static readonly FieldInfo fPending;
        internal static readonly FieldInfo fUnload;
        internal static readonly FieldInfo fL1;
        internal static readonly FieldInfo fL2;
        static P2LODCache()
        {
            try
            {
                Type t = typeof(StreamingController.GameMapNode);
                fContainerPos = t.GetField("containerPos", BindingFlags.NonPublic | BindingFlags.Instance);
                fTarget = t.GetField("targetLODState", BindingFlags.NonPublic | BindingFlags.Instance);
                fCurrent = t.GetField("currentLODState", BindingFlags.NonPublic | BindingFlags.Instance);
                fPending = t.GetField("bPendingVisualChange", BindingFlags.NonPublic | BindingFlags.Instance);
                fUnload = t.GetField("bUnloadNearMap", BindingFlags.NonPublic | BindingFlags.Instance);
                fL1 = t.GetField("l1DistCache", BindingFlags.NonPublic | BindingFlags.Instance);
                fL2 = t.GetField("l2DistCache", BindingFlags.NonPublic | BindingFlags.Instance);
            }
            catch { }
        }
    }

    // Postfix em UpdateLODState — upgrades target para união conservadora + cache + unload
    [HarmonyPatch(typeof(StreamingController.GameMapNode), "UpdateLODState")]
    internal static class Patch_GameMapNode_UpdateLODState
    {
        static void Postfix(StreamingController.GameMapNode __instance, bool bEmergencyNodeCandidate, bool bForceUpdateVisual)
        {
            try
            {
                if (!P2LODFix.ShouldUseConservative()) return;
                if (ReferenceEquals(__instance, null)) return;

                FieldInfo fContainerPos = P2LODCache.fContainerPos;
                FieldInfo fTarget = P2LODCache.fTarget;
                FieldInfo fCurrent = P2LODCache.fCurrent;
                FieldInfo fPending = P2LODCache.fPending;
                FieldInfo fUnload = P2LODCache.fUnload;
                FieldInfo fL1 = P2LODCache.fL1;
                FieldInfo fL2 = P2LODCache.fL2;

                if (ReferenceEquals(fContainerPos, null) || ReferenceEquals(fTarget, null)) return;

                Vector2 containerPos = Vector2.zero;
                try
                {
                    object v = fContainerPos.GetValue(__instance);
                    if (v is Vector2) containerPos = (Vector2)v;
                }
                catch { return; }

                Vector2 p2Basis = P2LODFix.GetP2Basis(containerPos);
                if (!P2LODFix.IsP2BasisValid(p2Basis)) return;

                LODState p1Target = LODState.HIGH;
                try { object tv = fTarget.GetValue(__instance); if (tv is LODState) p1Target = (LODState)tv; } catch { }

                LODState p2Target = LODState.HIGH;
                try
                {
                    // p2 basis already min of P2 pos + P2 cam — compute target sem IsMapCulled
                    Vector2 basisSq = new Vector2(p2Basis.x * p2Basis.x, p2Basis.y * p2Basis.y);
                    // replicar lógica mas sem IsMapCulled para p2 (queremos conservador só por distância)
                    bool isLOD3 = false;
                    try
                    {
                        float lod3Sq = SceneController.GetMapLOD3DistSq();
                        if (basisSq.x > lod3Sq || basisSq.y > lod3Sq) isLOD3 = true;
                    }
                    catch { }
                    if (isLOD3)
                    {
                        bool dbg = true;
                        try { dbg = StreamingController.instance.DebugLOD3Visible; } catch { dbg = true; }
                        if (dbg && !bEmergencyNodeCandidate) p2Target = LODState.LOD3;
                        else if (isLOD3 && !dbg) p2Target = LODState.LOD2; // fallback se debug off
                    }
                    if (p2Target == LODState.HIGH)
                    {
                        bool isLOD2 = false;
                        try
                        {
                            float lod2Sq = SceneController.GetMapLOD2DistSq();
                            if (basisSq.x > lod2Sq || basisSq.y > lod2Sq) isLOD2 = true;
                        }
                        catch { }
                        if (isLOD2 && !bEmergencyNodeCandidate) p2Target = LODState.LOD2;
                    }
                    if (p2Target == LODState.HIGH)
                    {
                        bool isLOD1 = false;
                        try
                        {
                            float lod1Sq = SceneController.GetMapLOD1DistSq();
                            if (basisSq.x > lod1Sq || basisSq.y > lod1Sq) isLOD1 = true;
                        }
                        catch { }
                        if (isLOD1 && !bEmergencyNodeCandidate) p2Target = LODState.LOD1;
                    }
                }
                catch { p2Target = LODState.HIGH; }

                // União conservadora: menor enum = mais detalhado (HIGH=1 < LOD1=2 < LOD2=3 < LOD3=4)
                LODState finalTarget = p1Target;
                try
                {
                    if ((int)p2Target < (int)p1Target) finalTarget = p2Target;
                }
                catch { }

                if ((int)finalTarget < (int)p1Target)
                {
                    try { fTarget.SetValue(__instance, finalTarget); } catch { }
                    // Marca pending se mudou vs current
                    try
                    {
                        LODState cur = LODState.HIGH;
                        if (!ReferenceEquals(fCurrent, null))
                        {
                            object cv = fCurrent.GetValue(__instance);
                            if (cv is LODState) cur = (LODState)cv;
                        }
                        if (cur != finalTarget && !ReferenceEquals(fPending, null))
                        {
                            fPending.SetValue(__instance, true);
                        }
                    }
                    catch { }
                }

                // l1/l2 cache conservador: min dos dois
                try
                {
                    if (!ReferenceEquals(fL1, null) && !ReferenceEquals(fL2, null))
                    {
                        float p2l1 = Mathf.Min(Mathf.Abs(SceneController.GetMapLOD1Dist() - p2Basis.x), Mathf.Abs(SceneController.GetMapLOD1Dist() - p2Basis.y));
                        float p2l2 = Mathf.Min(Mathf.Abs(SceneController.GetMapLOD2Dist() - p2Basis.x), Mathf.Abs(SceneController.GetMapLOD2Dist() - p2Basis.y));
                        float curL1 = 0f; float curL2 = 0f;
                        try { curL1 = (float)fL1.GetValue(__instance); } catch { curL1 = float.MaxValue; }
                        try { curL2 = (float)fL2.GetValue(__instance); } catch { curL2 = float.MaxValue; }
                        float newL1 = Mathf.Min(curL1, p2l1);
                        float newL2 = Mathf.Min(curL2, p2l2);
                        try { fL1.SetValue(__instance, newL1); } catch { }
                        try { fL2.SetValue(__instance, newL2); } catch { }
                    }
                }
                catch { }

                // Unload conservador: só pode descarregar se AMBOS além do fuzzy
                try
                {
                    if (!ReferenceEquals(fUnload, null))
                    {
                        bool curUnload = false;
                        try { curUnload = (bool)fUnload.GetValue(__instance); } catch { curUnload = false; }
                        if (curUnload)
                        {
                            // Se P2 ainda dentro da area fuzzy, cancela unload (mantém HIGH vivo para P2)
                            Vector2 p2Sq = new Vector2(p2Basis.x * p2Basis.x, p2Basis.y * p2Basis.y);
                            float fuzzySq = 0f;
                            try { fuzzySq = SceneController.GetMapUnloadFuzzyDistSq(); } catch { fuzzySq = 0f; }
                            bool p2Far = (p2Sq.x > fuzzySq || p2Sq.y > fuzzySq);
                            if (!p2Far)
                            {
                                try { fUnload.SetValue(__instance, false); } catch { }
                            }
                        }
                    }
                }
                catch { }

                // Se finalTarget foi rebaixado para mais detalhado e bForceUpdateVisual false, precisa garantir visual pending será processado no próximo TickLODUpdate (bPendingVisualChange já true)
            }
            catch { }
        }
    }
}
