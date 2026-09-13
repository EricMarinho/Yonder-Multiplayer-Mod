using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace YonderMultiplayerMod.Core
{
    /// <summary>
    /// SkinnedMeshRendererLOD conservador: usa distancia minima entre P1cam e P2cam.
    /// Evita que P2 longe do P1 caia para Bone1 (baixa qualidade).
    /// </summary>
    internal static class P2SkinCache
    {
        internal static readonly FieldInfo fHash;
        internal static readonly FieldInfo fId;
        internal static readonly FieldInfo fCache;
        internal static readonly FieldInfo fSmr;
        internal static readonly FieldInfo fBone1;
        internal static readonly FieldInfo fBone2;
        static P2SkinCache()
        {
            try
            {
                Type t = typeof(SkinnedMeshRendererLODGroup);
                fHash = t.GetField("timeSliceHash", BindingFlags.NonPublic | BindingFlags.Instance);
                fId = t.GetField("timeSliceID", BindingFlags.NonPublic | BindingFlags.Instance);
                fCache = t.GetField("transformCache", BindingFlags.NonPublic | BindingFlags.Instance);
                fSmr = t.GetField("skinnedMeshRenderer", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                fBone1 = t.GetField("Bone1Distance", BindingFlags.Public | BindingFlags.Instance);
                fBone2 = t.GetField("Bone2Distance", BindingFlags.Public | BindingFlags.Instance);
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(SkinnedMeshRendererLODGroup), "OnUpdate")]
    internal static class Patch_SkinnedMeshRendererLODGroup
    {
        static void Postfix(SkinnedMeshRendererLODGroup __instance)
        {
            bool use = true;
            try { use = CoopConfig.P2ConservativeSkinLOD; } catch { use = true; }
            if (!use) return;
            bool active = false;
            try { active = PlayerRegistry.IsP2Active; } catch { active = false; }
            if (!active) return;
            try
            {
                if (ReferenceEquals(__instance, null)) return;

                SkinnedMeshRenderer smr = null;
                try { smr = P2SkinCache.fSmr.GetValue(__instance) as SkinnedMeshRenderer; } catch { smr = null; }
                if (ReferenceEquals(smr, null)) return;

                Transform tr = null;
                try { tr = P2SkinCache.fCache.GetValue(__instance) as Transform; } catch { tr = null; }
                if (ReferenceEquals(tr, null)) return;

                float b1 = 50f; float b2 = 30f;
                try { b1 = (float)P2SkinCache.fBone1.GetValue(__instance); } catch { }
                try { b2 = (float)P2SkinCache.fBone2.GetValue(__instance); } catch { }

                Vector3 p1CamPos = Vector3.zero;
                try { p1CamPos = CameraController.instance.GetViewCameraPos(); } catch { p1CamPos = tr.position; }
                Vector3 p2CamPos = p1CamPos;
                try
                {
                    Transform p2t = SplitScreen.GetP2CameraTransform();
                    if (!ReferenceEquals(p2t, null)) p2CamPos = p2t.position;
                    else
                    {
                        Camera c = SplitScreen.GetP2Camera();
                        if (!ReferenceEquals(c, null) && !ReferenceEquals(c.transform, null)) p2CamPos = c.transform.position;
                    }
                }
                catch { p2CamPos = p1CamPos; }

                float d1 = (tr.position - p1CamPos).sqrMagnitude;
                float d2 = (tr.position - p2CamPos).sqrMagnitude;
                float d = Mathf.Min(d1, d2);

                try
                {
                    if (d >= b1 * b1) smr.quality = SkinQuality.Bone1;
                    else if (d >= b2 * b2) smr.quality = SkinQuality.Bone2;
                    else smr.quality = SkinQuality.Bone4;
                }
                catch { }
            }
            catch { }
        }
    }
}
