using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace YonderMultiplayerMod.Core
{
    /// <summary>
    /// Fix foliage/grama + pool + bend/push conservative para P1+P2.
    /// - Pool: aumenta MaxPoolSizePerGroup de 8192 para 8192*muliplier (default 3 => 24576) antes de PostInit.
    /// - FoliageSystem.UpdateAll: uniao de frustum P1|P2 (aloca tudo que qualquer camera ve).
    /// - Bend/Push hints: distancia minima P1/P2 + visibilidade OR.
    /// Net35 sem ?. .
    /// </summary>
    public static class P2FoliageFix
    {
        internal static bool _poolPatched = false;

        internal static int GetDesiredPoolSize()
        {
            try
            {
                int mult = 3;
                try { mult = CoopConfig.P2FoliagePoolMultiplier; } catch { mult = 3; }
                if (mult < 1) mult = 1;
                if (mult > 4) mult = 4;
                return 8192 * mult;
            }
            catch { return 24576; }
        }

        internal static bool ShouldUseConservative()
        {
            try
            {
                bool v = true;
                try { v = CoopConfig.P2ConservativeLOD; } catch { v = true; }
                if (!v) return false;
                try { if (!CoopConfig.P2FoliageConservative) return false; } catch { }
                bool active = false;
                try { active = PlayerRegistry.IsP2Active; } catch { active = false; }
                return active;
            }
            catch { return false; }
        }

        internal static Vector3 GetP2ViewPos()
        {
            try
            {
                PlayerController p2 = null;
                try { p2 = PlayerRegistry.P2; } catch { p2 = null; }
                if (!ReferenceEquals(p2, null) && !ReferenceEquals(p2.gameObject, null))
                {
                    try { return p2.transform.position; } catch { }
                }
            }
            catch { }
            try
            {
                Transform t = null;
                try { t = SplitScreen.GetP2CameraTransform(); } catch { t = null; }
                if (!ReferenceEquals(t, null)) return t.position;
                Camera c = null;
                try { c = SplitScreen.GetP2Camera(); } catch { c = null; }
                if (!ReferenceEquals(c, null) && !ReferenceEquals(c.transform, null)) return c.transform.position;
            }
            catch { }
            return Vector3.zero;
        }

        internal static CameraRig GetP2Rig()
        {
            // Não há CameraRig para P2 — usa P1 rig como fallback para IsVisible test não necessário;
            // para foliage vamos usar visibilidade via frustum da camera direta (GeometryUtility) como fallback.
            return null;
        }

        internal static bool IsP2Visible(Bounds b)
        {
            try
            {
                Camera p2cam = null;
                try { p2cam = SplitScreen.GetP2Camera(); } catch { p2cam = null; }
                if (!ReferenceEquals(p2cam, null))
                {
                    try
                    {
                        Plane[] planes = GeometryUtility.CalculateFrustumPlanes(p2cam);
                        return GeometryUtility.TestPlanesAABB(planes, b);
                    }
                    catch { }
                }
            }
            catch { }
            // Sem camera, assume visivel para garantir conservador (evita culling falso)
            return true;
        }
    }

    // Aumenta pool antes de DetailMeshController.PostInit criar foliageSystem
    [HarmonyPatch(typeof(DetailMeshController), "PostInit")]
    internal static class Patch_DetailMeshController_PostInit
    {
        static void Prefix()
        {
            try
            {
                if (P2FoliageFix._poolPatched) return;
                bool flagsOn = false;
                try { flagsOn = CoopConfig.P2ConservativeLOD && CoopConfig.P2FoliageConservative; } catch { flagsOn = false; }
                if (!flagsOn)
                {
                    P2FoliageFix._poolPatched = true;
                    try { Debug.Log("[YonderMultiplayerMod] P2FoliageFix pool skipped (flags-off, staying 8192)"); } catch { }
                    return;
                }
                int desired = P2FoliageFix.GetDesiredPoolSize();
                if (desired <= 8192) { P2FoliageFix._poolPatched = true; return; }
                try
                {
                    Type t = typeof(DetailMeshController);
                    FieldInfo f = t.GetField("MaxPoolSizePerGroup", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
                    if (!ReferenceEquals(f, null))
                    {
                        int cur = 0;
                        try { cur = (int)f.GetValue(null); } catch { cur = 8192; }
                        if (cur < desired)
                        {
                            f.SetValue(null, desired);
                            try { Debug.Log(string.Format("[YonderMultiplayerMod] P2FoliageFix pool {0} -> {1} (x{2})", cur, desired, desired / 8192)); } catch { }
                        }
                    }
                }
                catch { }
                P2FoliageFix._poolPatched = true;
            }
            catch { P2FoliageFix._poolPatched = true; }
        }
    }

    internal static class P2FoliageCache
    {
        internal static readonly FieldInfo fPoolSize;
        internal static readonly FieldInfo fObjectPool;
        internal static readonly FieldInfo fProbeBounds;
        internal static readonly FieldInfo fFrameCount;
        internal static readonly FieldInfo fOffsetX;
        internal static readonly FieldInfo fOffsetY;
        internal static readonly MethodInfo mUnpool;
        internal static readonly MethodInfo mPool;
        internal static readonly FieldInfo fPushLinkedObj;
        internal static readonly int[] offXDefault = new int[] { -4, -3, -2, -1, 0, 1, 2, 3, 4 };
        internal static readonly int[] offYDefault = new int[] { -4, -3, -2, -1, 0, 1, 2, 3, 4 };
        static P2FoliageCache()
        {
            try
            {
                Type fs = typeof(DetailMeshController.FoliageSystem);
                fPoolSize = fs.GetField("poolSize", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                fObjectPool = fs.GetField("objectPool", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                fProbeBounds = fs.GetField("probeBounds", BindingFlags.NonPublic | BindingFlags.Instance);
                fFrameCount = fs.GetField("frameCount", BindingFlags.NonPublic | BindingFlags.Instance);
                fOffsetX = fs.GetField("offsetX", BindingFlags.NonPublic | BindingFlags.Instance);
                fOffsetY = fs.GetField("offsetY", BindingFlags.NonPublic | BindingFlags.Instance);
                mUnpool = fs.GetMethod("UnpoolObject", BindingFlags.NonPublic | BindingFlags.Instance);
                mPool = fs.GetMethod("PoolObject", BindingFlags.NonPublic | BindingFlags.Instance);
                Type push = typeof(DetailMeshController.DetailPushHint);
                fPushLinkedObj = push.GetField("linkedObj", BindingFlags.NonPublic | BindingFlags.Instance);
            }
            catch { }
        }
    }

    // FoliageSystem.UpdateAll — união P1|P2. Prefix retorna false (substitui vanilla) quando conservador.
    [HarmonyPatch(typeof(DetailMeshController.FoliageSystem), "UpdateAll")]
    internal static class Patch_FoliageSystem_UpdateAll
    {
        static bool Prefix(DetailMeshController.FoliageSystem __instance)
        {
            try
            {
                if (!P2FoliageFix.ShouldUseConservative()) return true; // deixa vanilla
                if (ReferenceEquals(__instance, null)) return true;

                FieldInfo fPoolSize = P2FoliageCache.fPoolSize;
                FieldInfo fObjectPool = P2FoliageCache.fObjectPool;
                FieldInfo fProbeBounds = P2FoliageCache.fProbeBounds;
                FieldInfo fFrameCount = P2FoliageCache.fFrameCount;
                FieldInfo fOffsetX = P2FoliageCache.fOffsetX;
                FieldInfo fOffsetY = P2FoliageCache.fOffsetY;

                int poolSize = 0;
                try { poolSize = (int)fPoolSize.GetValue(__instance); } catch { poolSize = 0; }
                DetailMeshController.FoliageSystem.FoliagePoolObj[] poolArr = null;
                try
                {
                    object o = fObjectPool.GetValue(__instance);
                    if (o is DetailMeshController.FoliageSystem.FoliagePoolObj[]) poolArr = (DetailMeshController.FoliageSystem.FoliagePoolObj[])o;
                    else if (o is Array) { Array a = (Array)o; poolArr = new DetailMeshController.FoliageSystem.FoliagePoolObj[a.Length]; for (int i = 0; i < a.Length; i++) try { poolArr[i] = a.GetValue(i) as DetailMeshController.FoliageSystem.FoliagePoolObj; } catch { } }
                }
                catch { poolArr = null; }
                if (poolArr == null || poolSize == 0) return true;

                int frameCount = 0;
                try { frameCount = (int)fFrameCount.GetValue(__instance); } catch { frameCount = 0; }
                Bounds probeBounds = new Bounds();
                try { probeBounds = (Bounds)fProbeBounds.GetValue(__instance); } catch { probeBounds = new Bounds(Vector3.zero, new Vector3(50f, 100f, 50f)); }
                int[] offX = null; int[] offY = null;
                try { offX = fOffsetX.GetValue(__instance) as int[]; } catch { offX = null; }
                try { offY = fOffsetY.GetValue(__instance) as int[]; } catch { offY = null; }
                if (ReferenceEquals(offX, null)) offX = P2FoliageCache.offXDefault;
                if (ReferenceEquals(offY, null)) offY = P2FoliageCache.offYDefault;

                // Helpers para alocar
                CameraRig activeCamP1 = null;
                Vector3 viewPosP1 = Vector3.zero;
                try { activeCamP1 = CameraController.instance.GetActiveCameraObject(); } catch { activeCamP1 = null; }
                try { viewPosP1 = CameraController.instance.GetViewCameraPos(); } catch { viewPosP1 = Vector3.zero; }
                Vector3 viewPosP2 = P2FoliageFix.GetP2ViewPos();
                bool hasP2 = false;
                try { hasP2 = viewPosP2.sqrMagnitude > 0.01f || !ReferenceEquals(SplitScreen.GetP2Camera(), null); } catch { hasP2 = false; }

                MethodInfo mUnpool = P2FoliageCache.mUnpool;
                MethodInfo mPool = P2FoliageCache.mPool;
                // cache P2 planes uma vez (evita 81x CalculateFrustumPlanes)
                Plane[] p2Planes = null;
                if (hasP2)
                {
                    try
                    {
                        Camera p2c = SplitScreen.GetP2Camera();
                        if (!ReferenceEquals(p2c, null)) p2Planes = GeometryUtility.CalculateFrustumPlanes(p2c);
                    }
                    catch { p2Planes = null; }
                }
                int vpCount = hasP2 ? 2 : 1;
                for (int vpIdx = 0; vpIdx < vpCount; vpIdx++)
                {
                    Vector3 vp = (vpIdx == 0) ? viewPosP1 : viewPosP2;
                    bool isP1 = (vpIdx == 0);
                    ProbeData closest = null;
                    try { closest = StreamingController.instance.GetClosestProbe(vp); } catch { closest = null; }
                    if (ReferenceEquals(closest, null)) continue;
                    if (ReferenceEquals(closest.foliagePoints, null) && isP1) { /* P1 pode estar sem probe ainda — tenta P2 */ }
                    for (int i = 0; i < 9; i++)
                    {
                        for (int j = 0; j < 9; j++)
                        {
                            ProbeData rel = null;
                            try { rel = closest.GetRelativeNeighbour(offX[i], offY[j]); } catch { rel = null; }
                            if (ReferenceEquals(rel, null) || ReferenceEquals(rel.foliagePoints, null)) continue;
                            // probeBounds.center = rel.worldPos
                            try { probeBounds.center = rel.worldPos; } catch { }
                            bool visible = false;
                            if (isP1)
                            {
                                try { visible = !ReferenceEquals(activeCamP1, null) && activeCamP1.IsVisible(probeBounds); } catch { visible = false; }
                            }
                            else
                            {
                                try
                                {
                                    if (!ReferenceEquals(p2Planes, null)) visible = GeometryUtility.TestPlanesAABB(p2Planes, probeBounds);
                                    else visible = P2FoliageFix.IsP2Visible(probeBounds);
                                }
                                catch { visible = true; }
                            }
                            if (!visible) continue;
                            Biome biome = null;
                            try { biome = ResourceCollection.instance.GetBiome(rel.biomeType); } catch { biome = null; }
                            if (ReferenceEquals(biome, null)) continue;
                            for (int k = 0; k < rel.foliagePoints.Length; k++)
                            {
                                try
                                {
                                    if (!rel.foliagePoints[k].bFoliageAllocated)
                                    {
                                        DetailFoliageBody body = null;
                                        try { body = biome.detailFoliageRef[(int)rel.foliagePoints[k].matType]; } catch { body = null; }
                                        if (ReferenceEquals(body, null)) continue;
                                        Vector3 upQuat = Quaternion.identity * Vector3.up;
                                        // upQuat do FoliageSystem é privado — usa Vector3.up direto (threshold 0.5)
                                        float dot = 0f;
                                        try { dot = Vector3.Dot(rel.foliagePoints[k].FoliageRot * Vector3.up, upQuat); } catch { dot = 1f; }
                                        if (dot <= 0.5f) continue;
                                        DetailMeshController.FoliageSystem.FoliagePoolObj obj = null;
                                        try
                                        {
                                            if (!ReferenceEquals(mUnpool, null))
                                                obj = mUnpool.Invoke(__instance, new object[] { rel, k, body }) as DetailMeshController.FoliageSystem.FoliagePoolObj;
                                        }
                                        catch { obj = null; }
                                        if (!ReferenceEquals(obj, null))
                                        {
                                            try { rel.foliagePoints[k].foliagePoolObj = obj; } catch { }
                                            try { obj.lastUpdatedFrameCount = frameCount; } catch { }
                                            try { rel.foliagePoints[k].bFoliageAllocated = true; } catch { }
                                        }
                                    }
                                    else
                                    {
                                        try { rel.foliagePoints[k].foliagePoolObj.lastUpdatedFrameCount = frameCount; } catch { }
                                    }
                                }
                                catch { }
                            }
                        }
                    }
                }

                // Pooling: só desativa objetos não atualizados neste frame (considera P1 e P2)
                try
                {
                    for (int l = 0; l < poolSize; l++)
                    {
                        try
                        {
                            DetailMeshController.FoliageSystem.FoliagePoolObj p = null;
                            try { p = poolArr[l]; } catch { p = null; }
                            if (ReferenceEquals(p, null)) continue;
                            bool active = false;
                            try { active = p.activeFlag; } catch { active = false; }
                            if (active)
                            {
                                int last = -2;
                                try { last = p.lastUpdatedFrameCount; } catch { last = -2; }
                                if (last != frameCount)
                                {
                                    try
                                    {
                                        if (!ReferenceEquals(mPool, null)) mPool.Invoke(__instance, new object[] { p });
                                        else { p.SetInactive(); }
                                    }
                                    catch { try { p.SetInactive(); } catch { } }
                                }
                            }
                        }
                        catch { }
                    }
                }
                catch { }

                try { fFrameCount.SetValue(__instance, frameCount + 1); } catch { }
                // Salva probeBounds de volta (center foi modificado mas tamanho igual — opcional)
                try { fProbeBounds.SetValue(__instance, probeBounds); } catch { }

                return false; // skip vanilla
            }
            catch
            {
                return true; // fallback vanilla em erro
            }
        }
    }

    // DetailBendHint conservador: dist = min(P1,P2) + visibilidade OR
    [HarmonyPatch(typeof(DetailMeshController.DetailBendHint), "TickAndReturnIfDead")]
    internal static class Patch_DetailBendHint
    {
        static void Postfix(DetailMeshController.DetailBendHint __instance, float deltaT, CameraRig cam, ref bool __result)
        {
            try
            {
                if (!P2FoliageFix.ShouldUseConservative()) return;
                if (ReferenceEquals(__instance, null)) return;
                // Recalcula dist conservadora
                Vector3 pos = Vector3.zero;
                try { pos = new Vector3(__instance.packedPosForce.x, __instance.packedPosForce.y, __instance.packedPosForce.z); } catch { return; }
                float dP1 = float.PositiveInfinity;
                bool visP1 = false;
                try
                {
                    visP1 = !ReferenceEquals(cam, null) && cam.IsInRoughView(__instance.packedPosForce);
                    if (visP1) dP1 = (CameraController.instance.GetViewCameraPos() - pos).sqrMagnitude;
                }
                catch { }
                float dP2 = float.PositiveInfinity;
                bool visP2 = false;
                try
                {
                    Vector3 p2pos = P2FoliageFix.GetP2ViewPos();
                    // Para bend, usa IsInRoughView-like via distance + P2 camera frustum aproximado (usa P2 camera posição)
                    Camera p2cam = null;
                    try { p2cam = SplitScreen.GetP2Camera(); } catch { p2cam = null; }
                    if (!ReferenceEquals(p2cam, null))
                    {
                        // Aproxima IsInRoughView como distancia < MaxViewDistance+4 + frustum simples (assume visível se perto)
                        float sqr = (p2pos - pos).sqrMagnitude;
                        if (sqr < (DetailMeshController.MaxViewDistance + 24f) * (DetailMeshController.MaxViewDistance + 24f))
                        {
                            // Checa frustum P2 se tiver camera
                            Bounds b = new Bounds(pos, Vector3.one * 2f);
                            visP2 = P2FoliageFix.IsP2Visible(b);
                            if (visP2) dP2 = sqr;
                        }
                    }
                    else
                    {
                        // Sem camera P2, só distancia
                        float sqr2 = (p2pos - pos).sqrMagnitude;
                        if (sqr2 < (DetailMeshController.MaxViewDistance + 24f) * (DetailMeshController.MaxViewDistance + 24f)) { visP2 = true; dP2 = sqr2; }
                    }
                }
                catch { }
                float best = Mathf.Min(dP1, dP2);
                bool anyVis = visP1 || visP2;
                try { __instance.dist = anyVis ? best : float.PositiveInfinity; } catch { }
            }
            catch { }
        }
    }

    // DetailPushHint conservador: LazyTick + Tick
    [HarmonyPatch(typeof(DetailMeshController.DetailPushHint), "LazyTickAndReturnIfActive")]
    internal static class Patch_DetailPushHint_Lazy
    {
        static void Postfix(DetailMeshController.DetailPushHint __instance, ref bool __result)
        {
            try
            {
                if (!P2FoliageFix.ShouldUseConservative()) return;
                if (ReferenceEquals(__instance, null)) return;
                if (__result) return; // já ativo (true = vai ativar)
                Vector3 p2pos = P2FoliageFix.GetP2ViewPos();
                Transform linked = null;
                try
                {
                    FieldInfo f = P2FoliageCache.fPushLinkedObj;
                    if (!ReferenceEquals(f, null)) linked = f.GetValue(__instance) as Transform;
                }
                catch { linked = null; }
                if (ReferenceEquals(linked, null)) return;
                float dP2 = (p2pos - linked.position).sqrMagnitude;
                float thresh = (DetailMeshController.MaxViewDistance + 4f) * (DetailMeshController.MaxViewDistance + 4f);
                if (dP2 < thresh)
                {
                    try { __instance.dist = Mathf.Min(__instance.dist, dP2); } catch { }
                    __result = true;
                }
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(DetailMeshController.DetailPushHint), "TickAndReturnIfDead")]
    internal static class Patch_DetailPushHint_Tick
    {
        static void Postfix(DetailMeshController.DetailPushHint __instance, float deltaT, CameraRig cam, ref bool bLazy, ref bool __result)
        {
            try
            {
                if (!P2FoliageFix.ShouldUseConservative()) return;
                if (ReferenceEquals(__instance, null)) return;
                if (bLazy)
                {
                    Vector3 p2pos = P2FoliageFix.GetP2ViewPos();
                    Transform linked = null;
                    try
                    {
                        FieldInfo f = P2FoliageCache.fPushLinkedObj;
                        if (!ReferenceEquals(f, null)) linked = f.GetValue(__instance) as Transform;
                        // se linked nulo, usa packedPosForce
                        if (ReferenceEquals(linked, null))
                        {
                            Vector3 packed = Vector3.zero;
                            try { packed = new Vector3(__instance.packedPosForce.x, __instance.packedPosForce.y, __instance.packedPosForce.z); } catch { }
                            float dP2p = (p2pos - packed).sqrMagnitude;
                            float thresh = (DetailMeshController.MaxViewDistance + 4f) * (DetailMeshController.MaxViewDistance + 4f);
                            if (dP2p < thresh)
                            {
                                bLazy = false;
                                try { __instance.dist = Mathf.Min(__instance.dist, dP2p); } catch { }
                            }
                            return;
                        }
                    }
                    catch { linked = null; }
                    if (!ReferenceEquals(linked, null))
                    {
                        float dP2 = (p2pos - linked.position).sqrMagnitude;
                        float thresh = (DetailMeshController.MaxViewDistance + 4f) * (DetailMeshController.MaxViewDistance + 4f);
                        if (dP2 < thresh)
                        {
                            bLazy = false;
                            try { __instance.dist = Mathf.Min(__instance.dist, dP2); } catch { }
                        }
                    }
                }
                else
                {
                    try
                    {
                        Vector3 p2pos2 = P2FoliageFix.GetP2ViewPos();
                        Transform linked2 = null;
                        try
                        {
                            FieldInfo f2 = P2FoliageCache.fPushLinkedObj;
                            if (!ReferenceEquals(f2, null)) linked2 = f2.GetValue(__instance) as Transform;
                        }
                        catch { linked2 = null; }
                        if (!ReferenceEquals(linked2, null))
                        {
                            float dP2b = (p2pos2 - linked2.position).sqrMagnitude;
                            try { if (dP2b < __instance.dist) __instance.dist = dP2b; } catch { }
                        }
                    }
                    catch { }
                }
            }
            catch { }
        }
    }
}
