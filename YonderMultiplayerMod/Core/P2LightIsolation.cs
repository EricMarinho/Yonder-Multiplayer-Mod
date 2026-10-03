using System;
using HarmonyLib;
using UnityEngine;

namespace YonderMultiplayerMod.Core
{
    /// <summary>
    /// Isola fade de luzes por camera (uniao conservadora P1|P2).
    /// Vanilla: LightBehaviours.LB_DistFadeManage e LB_ShadowManage medem distancia ate
    /// CameraController.instance.GetViewCameraPos() (so P1) — lamparina perto do P2 mas longe
    /// do P1 apaga no P2, e sombra full do P1 vaza para o P2.
    /// Este fix usa min(dist P1, dist P2): luz fica acesa se perto de QUALQUER camera.
    /// Com P2 inativo/ausente/cinematic, roda o original vanilla (byte-identico, sem divergencia).
    /// Flag: CoopConfig.P2LightIsolationEnabled (default true).
    /// Patched automaticamente via PatchCoordinator.EnsureAssemblyPatched (PatchAll).
    /// net35 Unity 5.6 CLR2 — sem ?. , sem interpolacao, sem LINQ.
    /// </summary>
    public static class P2LightIsolation
    {
        internal static bool IsEnabled()
        {
            try { return CoopConfig.P2LightIsolationEnabled; } catch { return true; }
        }

        // Retorna true se deve usar o caminho uniao (P2 ativo com camera valida fora de cinematic).
        // Fora disso, o chamador deve rodar o original vanilla.
        internal static bool ShouldUnite(out Vector3 p1ViewPos, out Vector3 p2ViewPos)
        {
            p1ViewPos = Vector3.zero;
            p2ViewPos = Vector3.zero;
            try
            {
                if (!IsEnabled()) return false;
                bool p2Active = false;
                try { p2Active = PlayerRegistry.IsP2Active; } catch { p2Active = false; }
                if (!p2Active) return false;
                try { if (SplitScreen.IsCinematicNow()) return false; } catch { }
                Camera p2cam = null;
                try { p2cam = SplitScreen.GetP2Camera(); } catch { p2cam = null; }
                if (ReferenceEquals(p2cam, null)) return false;
                try { p2ViewPos = p2cam.transform.position; } catch { return false; }
                try
                {
                    if (!ReferenceEquals(CameraController.instance, null))
                        p1ViewPos = CameraController.instance.GetViewCameraPos();
                    else return false;
                }
                catch { return false; }
                return true;
            }
            catch { return false; }
        }

        internal static float MinDistToCameras(Vector3 lightPos, Vector3 p1ViewPos, Vector3 p2ViewPos)
        {
            float d1 = 0f;
            float d2 = 0f;
            try { d1 = (lightPos - p1ViewPos).magnitude; } catch { d1 = 0f; }
            try { d2 = (lightPos - p2ViewPos).magnitude; } catch { d2 = float.MaxValue; }
            return d1 < d2 ? d1 : d2;
        }
    }

    // LB_DistFadeManage: modVals.intensity *= fade(dist). Uniao usa min(dist P1, dist P2).
    [HarmonyPatch(typeof(LightBehaviours.LB_DistFadeManage), "Evaluate")]
    internal static class Patch_LB_DistFadeManage_P2Union
    {
        static bool Prefix(LightBehaviours LB)
        {
            try
            {
                if (ReferenceEquals(LB, null)) return true;
                Vector3 p1pos = Vector3.zero;
                Vector3 p2pos = Vector3.zero;
                bool unite = false;
                try { unite = P2LightIsolation.ShouldUnite(out p1pos, out p2pos); } catch { unite = false; }
                if (!unite) return true;
                Vector3 lp = Vector3.zero;
                try { lp = LB.transform.position; } catch { return true; }
                float magnitude = P2LightIsolation.MinDistToCameras(lp, p1pos, p2pos);
                float start = 30f;
                float end = 40f;
                try { start = LB.lightFadeStartDistance; } catch { start = 30f; }
                try { end = LB.lightFadeEndDistance; } catch { end = 40f; }
                float num = 1f;
                try { num = Mathf.Clamp01((magnitude - end) / (start - end)); } catch { num = 1f; }
                try
                {
                    LightBehaviours.ModVals mv = LB.modVals;
                    mv.intensity = mv.intensity * num;
                    LB.modVals = mv;
                }
                catch { return true; }
                return false;
            }
            catch { return true; }
        }
    }

    // LB_ShadowManage: modVals.shadowWeight *= fade(dist). Uniao usa min(dist P1, dist P2).
    [HarmonyPatch(typeof(LightBehaviours.LB_ShadowManage), "Evaluate")]
    internal static class Patch_LB_ShadowManage_P2Union
    {
        static bool Prefix(LightBehaviours LB)
        {
            try
            {
                if (ReferenceEquals(LB, null)) return true;
                Vector3 p1pos = Vector3.zero;
                Vector3 p2pos = Vector3.zero;
                bool unite = false;
                try { unite = P2LightIsolation.ShouldUnite(out p1pos, out p2pos); } catch { unite = false; }
                if (!unite) return true;
                Vector3 lp = Vector3.zero;
                try { lp = LB.transform.position; } catch { return true; }
                float magnitude = P2LightIsolation.MinDistToCameras(lp, p1pos, p2pos);
                float start = 25f;
                float end = 35f;
                try { start = LB.shadowFadeStartDistance; } catch { start = 25f; }
                try { end = LB.shadowFadeEndDistance; } catch { end = 35f; }
                float num = 1f;
                try { num = Mathf.Clamp01((magnitude - end) / (start - end)); } catch { num = 1f; }
                try
                {
                    LightBehaviours.ModVals mv = LB.modVals;
                    mv.shadowWeight = mv.shadowWeight * num;
                    LB.modVals = mv;
                }
                catch { return true; }
                return false;
            }
            catch { return true; }
        }
    }
}

