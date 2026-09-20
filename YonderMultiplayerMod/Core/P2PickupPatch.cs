using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using HarmonyLib;

namespace YonderMultiplayerMod.Core
{
    internal static class P2PickupHelper
    {
        public static Vector3 GetEffectivePos()
        {
            try
            {
                PlayerController pc = P2ToolRequirementHelper.GetEffective();
                if (!ReferenceEquals(pc, null) && !ReferenceEquals(pc.transform, null)) return pc.transform.position;
                if (!ReferenceEquals(PlayerRegistry.P1, null) && !ReferenceEquals(PlayerRegistry.P1.transform, null)) return PlayerRegistry.P1.transform.position;
            }
            catch { }
            try { return PlayerController.instance.transform.position; } catch { return Vector3.zero; }
        }
    }

    [HarmonyPatch(typeof(PickupItemSpawner), "Spawn")]
    internal static class Patch_PickupItemSpawner_Spawn_Normalized
    {
        static bool Prefix(PickupItemSpawner __instance, Vector3 pos, Transform parent, float chanceMod)
        {
            try
            {
                bool isSplit = false;
                try { isSplit = PlayerRegistry.IsP2Active && !SplitScreen.IsCinematicNow(); } catch { isSplit = false; }
                if (!isSplit) return true;
                PlayerController pc = P2ToolRequirementHelper.GetEffective();
                if (ReferenceEquals(pc, null)) return true;
                // replicate Spawn with normalized away vector and effective pos
                List<Actor.ActorType> items = null;
                try { items = __instance.SpawnTypes.GetItems(chanceMod); } catch { return true; }
                if (ReferenceEquals(items, null)) return false;
                for (int i = 0; i < items.Count; i++)
                {
                    try
                    {
                        Vector3 vector = pos + __instance.offset;
                        GameObject go = null;
                        try { go = SpawnCollection.instance.SpawnAtPos(items[i], vector, Quaternion.identity, true); } catch { continue; }
                        if (ReferenceEquals(go, null)) continue;
                        Actor comp = null;
                        try { comp = go.GetComponent<Actor>(); if (!ReferenceEquals(comp, null)) comp.SetActorParent(parent, true); } catch { }
                        PickupItem pi = null;
                        try { pi = go.GetComponent<PickupItem>(); } catch { pi = null; }
                        Vector3 vector3 = Vector3.zero;
                        if (__instance.bAwayFromPlayer && !ReferenceEquals(pi, null))
                        {
                            try
                            {
                                Vector3 effPos = P2PickupHelper.GetEffectivePos();
                                Vector3 vector2 = pos - effPos;
                                if (vector2.sqrMagnitude < 0.001f) vector2 = Vector3.forward;
                                vector2.Normalize();
                                Quaternion q = Quaternion.Euler(0f, UnityEngine.Random.Range(-__instance.awayFromPlayerArcAngle / 2f, __instance.awayFromPlayerArcAngle / 2f), 0f);
                                vector2 = q * vector2;
                                vector3 = vector2 * pi.force;
                            }
                            catch { vector3 = Vector3.zero; }
                        }
                        float num = 0.016666668f;
                        Vector3 vector4 = Vector3.zero;
                        try
                        {
                            float f = 0f, fh = 0f;
                            try { f = pi.force; } catch { f = 100f; }
                            try { fh = pi.forceHeight; } catch { fh = 300f; }
                            vector4 = vector3 + new Vector3(UnityEngine.Random.Range(-f, f), UnityEngine.Random.Range(fh * 0.25f, fh), UnityEngine.Random.Range(-f, f));
                        }
                        catch { vector4 = vector3; }
                        Rigidbody rb = null;
                        try { rb = go.GetComponent<Rigidbody>(); } catch { rb = null; }
                        if (!ReferenceEquals(rb, null))
                        {
                            try { rb.AddForce(vector4 * num, ForceMode.Impulse); } catch { }
                            try
                            {
                                float ft = 5f;
                                try { ft = pi.forceTorque; } catch { }
                                Vector3 torque = new Vector3(UnityEngine.Random.Range(-ft, ft), UnityEngine.Random.Range(-ft, ft), UnityEngine.Random.Range(-ft, ft));
                                rb.AddTorque(torque * num, ForceMode.Impulse);
                            }
                            catch { }
                        }
                    }
                    catch { }
                }
                return false;
            }
            catch { return true; }
        }
    }

    [HarmonyPatch(typeof(OBJ_HarvestSmashable), "Smash")]
    internal static class Patch_OBJHarvestSmashable_Smash_Effective
    {
        static bool Prefix(OBJ_HarvestSmashable __instance, ref bool __result)
        {
            try
            {
                bool isSplit = false;
                try { isSplit = PlayerRegistry.IsP2Active && !SplitScreen.IsCinematicNow(); } catch { isSplit = false; }
                if (!isSplit) return true;
                // use effective for explosion direction, but keep vanilla flow otherwise (vanilla already normalizes)
                // we let original run but temporarily swap instance transform? Instead replicate to ensure effective pos
                // Check if P2 is effective
                PlayerController pc = P2ToolRequirementHelper.GetEffective();
                if (ReferenceEquals(pc, null) || ReferenceEquals(PlayerRegistry.P1, pc)) return true;
                // for P2 effective, run custom smash with effective pos
                FieldInfo fCons = typeof(OBJ_HarvestSmashable).GetField("bConsumed", BindingFlags.NonPublic | BindingFlags.Instance);
                if (!ReferenceEquals(fCons, null))
                {
                    bool consumed = false;
                    try { consumed = (bool)fCons.GetValue(__instance); } catch { consumed = false; }
                    if (consumed) { __result = false; return false; }
                }
                // call original validation via reflection would still check ToolRequirementCheck which is patched to effective, so okay
                // we will let original Smash run but patch its GetPos usage via prefix on GetPos? Simpler: just let original run after swapping PlayerController.instance temporarily
                // swap instance
                PlayerController saved = null;
                try { saved = PlayerController.instance; } catch { saved = null; }
                bool swapped = false;
                try
                {
                    FieldInfo fInst = typeof(PlayerController).GetField("instance", BindingFlags.Public | BindingFlags.Static);
                    if (!ReferenceEquals(fInst, null) && !ReferenceEquals(pc, null))
                    {
                        fInst.SetValue(null, pc);
                        swapped = true;
                    }
                }
                catch { swapped = false; }
                bool res = false;
                try
                {
                    // invoke original via calling base method bypass? Instead just return true to run original with swapped instance
                    // we return true and restore in postfix; need postfix to restore
                    // store saved in static
                    P2PickupPatchState.SavedInstance = saved;
                    P2PickupPatchState.Swapped = swapped;
                    return true;
                }
                catch { return true; }
            }
            catch { return true; }
        }

        static void Postfix()
        {
            try
            {
                if (P2PickupPatchState.Swapped)
                {
                    FieldInfo fInst = typeof(PlayerController).GetField("instance", BindingFlags.Public | BindingFlags.Static);
                    if (!ReferenceEquals(fInst, null) && !ReferenceEquals(P2PickupPatchState.SavedInstance, null))
                    {
                        try { fInst.SetValue(null, P2PickupPatchState.SavedInstance); } catch { }
                    }
                }
            }
            catch { }
            try
            {
                // verificação: nunca sair daqui com o singleton apontando para o P2
                // (se o restore falhou ou o original trocou de cena no meio, cura aqui)
                PlayerController instNow = null;
                try { instNow = PlayerController.instance; } catch { instNow = null; }
                bool isP2 = false;
                try
                {
                    PlayerController p2 = null;
                    try { p2 = PlayerRegistry.P2; } catch { p2 = null; }
                    if (!ReferenceEquals(p2, null) && !ReferenceEquals(instNow, null) && ReferenceEquals(instNow, p2)) isP2 = true;
                }
                catch { }
                if (isP2)
                {
                    try { SaveGuard.AssertSingletonP1("PickupSmash"); } catch { }
                }
            }
            catch { }
            try { P2PickupPatchState.SavedInstance = null; P2PickupPatchState.Swapped = false; } catch { }
        }
    }

    internal static class P2PickupPatchState
    {
        public static PlayerController SavedInstance;
        public static bool Swapped;
    }
}
