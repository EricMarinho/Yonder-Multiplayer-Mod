using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace YonderMultiplayerMod.Core
{
    /// <summary>
    /// Vanilla NPCController.StasisTick wakes/sleeps NPCs purely on P1's camera
    /// (CameraController active rig IsInRoughView). An NPC visible only on P2's
    /// split-screen half counts as out-of-view, so ~1.5s after any split it goes
    /// to stasis -> Actor.CanInteract() (== !bStasis) is false -> P2's
    /// UpdateInteractionTarget overlap scan skips it while GetInteractionPromptType
    /// still yields the icon: world icon shows, "Press X to talk" never appears.
    /// This prefix keeps NPCs near P2 awake (mirror of the P1 behaviour).
    /// Net35 Unity 5.6 CLR2 - no ?. no interpolation no LINQ.
    /// </summary>
    public static class P2NPCStasisPatch
    {
        private static FieldInfo s_fTimeToStasis;
        private static FieldInfo s_fStasisDelay;
        private static FieldInfo s_fCryoDistSq;
        private static bool s_fieldsResolved = false;

        private static void ResolveFields()
        {
            try
            {
                if (s_fieldsResolved) return;
                s_fieldsResolved = true;
                try { s_fTimeToStasis = typeof(NPCController).GetField("timeToStasis", BindingFlags.NonPublic | BindingFlags.Instance); } catch { s_fTimeToStasis = null; }
                try { s_fStasisDelay = typeof(NPCController).GetField("stasisDelay", BindingFlags.NonPublic | BindingFlags.Instance); } catch { s_fStasisDelay = null; }
                try { s_fCryoDistSq = typeof(NPCController).GetField("cryoDistSq", BindingFlags.NonPublic | BindingFlags.Static); } catch { s_fCryoDistSq = null; }
            }
            catch { }
        }

        internal static float WakeRadiusSq()
        {
            try
            {
                ResolveFields();
                float cryoSq = 0f;
                bool got = false;
                try
                {
                    if (!ReferenceEquals(s_fCryoDistSq, null))
                    {
                        object v = s_fCryoDistSq.GetValue(null);
                        if (v is float) { cryoSq = (float)v; got = true; }
                    }
                }
                catch { got = false; }
                if (got && cryoSq > 1f)
                {
                    // Same distance family vanilla uses, capped so only genuinely
                    // nearby NPCs are kept awake (perf: mirrors P1-side cost).
                    try { if (cryoSq > 2500f) cryoSq = 2500f; } catch { }
                    return cryoSq;
                }
            }
            catch { }
            return 2500f;
        }

        public static void EnsurePatched()
        {
            try
            {
                Harmony harmony = new Harmony("com.seuusuario.yondermultiplayer.p2npcstasis");
                try { PatchCoordinator.EnsureAssemblyPatched(harmony); } catch { }
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(NPCController), "StasisTick")]
    internal static class Patch_NPCController_StasisTick_P2
    {
        static bool Prefix(NPCController __instance)
        {
            try
            {
                if (ReferenceEquals(__instance, null)) return true;
                bool p2Active = false;
                try { p2Active = PlayerRegistry.IsP2Active; } catch { p2Active = false; }
                if (!p2Active) return true;
                PlayerController p2 = null;
                try { p2 = PlayerRegistry.P2; } catch { p2 = null; }
                if (ReferenceEquals(p2, null)) return true;
                if (ReferenceEquals(p2.gameObject, null)) return true;
                Vector3 npcPos = Vector3.zero;
                Vector3 p2Pos = Vector3.zero;
                try { npcPos = __instance.GetPos(); } catch { return true; }
                try { p2Pos = p2.GetPos(); } catch { try { p2Pos = p2.transform.position; } catch { return true; } }
                float wakeSq = 2500f;
                try { wakeSq = P2NPCStasisPatch.WakeRadiusSq(); } catch { wakeSq = 2500f; }
                bool nearP2 = false;
                try { nearP2 = (npcPos - p2Pos).sqrMagnitude < wakeSq; } catch { nearP2 = false; }
                if (!nearP2) return true;

                // P2-near: stay awake regardless of P1's camera. Skip vanilla so
                // it cannot re-sleep the NPC on the next tick for the same reason.
                bool wasStasis = false;
                try { wasStasis = __instance.GetStasis(); } catch { wasStasis = false; }
                try { __instance.SetStasis(false); } catch { }
                try
                {
                    FieldInfo fT = null;
                    FieldInfo fD = null;
                    try
                    {
                        // Resolve via the patch helper's cached fields through reflection-free path:
                        // re-fetch here to avoid cross-class field visibility issues.
                        fT = typeof(NPCController).GetField("timeToStasis", BindingFlags.NonPublic | BindingFlags.Instance);
                    }
                    catch { fT = null; }
                    try { fD = typeof(NPCController).GetField("stasisDelay", BindingFlags.NonPublic | BindingFlags.Instance); } catch { fD = null; }
                    if (!ReferenceEquals(fT, null) && !ReferenceEquals(fD, null))
                    {
                        object d = null;
                        try { d = fD.GetValue(__instance); } catch { d = null; }
                        if (d is float) try { fT.SetValue(__instance, (float)d); } catch { }
                    }
                }
                catch { }
                if (wasStasis)
                {
                    try
                    {
                        string n = "?";
                        try { n = __instance.gameObject.name; } catch { n = "?"; }
                        Debug.Log(string.Format("[YonderMultiplayerMod] npc wake for P2 {0}", n));
                    }
                    catch { }
                }
                return false;
            }
            catch { return true; }
        }
    }
}
