using System;
using System.Reflection;
using UnityEngine;
using HarmonyLib;

namespace YonderMultiplayerMod.Core
{
    internal static class P2ToolRequirementHelper
    {
        public static PlayerController GetEffective()
        {
            try
            {
                bool isSplit = false;
                try { isSplit = PlayerRegistry.IsP2Active && !SplitScreen.IsCinematicNow(); } catch { isSplit = false; }
                if (!isSplit) return PlayerRegistry.P1;
                PlayerController cur = null;
                try { cur = P2WorldIconManager.GetCurrentInteractionPlayer(); } catch { cur = null; }
                if (!ReferenceEquals(cur, null)) return cur;
                return PlayerRegistry.P1;
            }
            catch { try { return PlayerRegistry.P1; } catch { return null; } }
        }

        public static PlayerController GetEffectiveFor(Actor target)
        {
            try
            {
                if (!ReferenceEquals(target, null) && target is PlayerController) return (PlayerController)target;
                return GetEffective();
            }
            catch { return GetEffective(); }
        }
    }

    // Ensure UpdateInteractionTarget / AttemptInteraction set context for ToolRequirementCheck stack
    [HarmonyPatch(typeof(PlayerController), "AttemptInteraction")]
    internal static class Patch_PlayerController_AttemptInteraction_Context
    {
        static void Prefix(PlayerController __instance) { try { P2WorldIconManager.SetCurrentInteractionPlayer(__instance); } catch { } }
        static void Postfix() { try { P2WorldIconManager.SetCurrentInteractionPlayer(null); } catch { } }
    }

    [HarmonyPatch(typeof(PlayerController), "AttemptAlternativeInteraction")]
    internal static class Patch_PlayerController_AttemptAlt_Context
    {
        static void Prefix(PlayerController __instance) { try { P2WorldIconManager.SetCurrentInteractionPlayer(__instance); } catch { } }
        static void Postfix() { try { P2WorldIconManager.SetCurrentInteractionPlayer(null); } catch { } }
    }

    [HarmonyPatch(typeof(PlayerController), "CanUseTool")]
    internal static class Patch_PlayerController_CanUseTool_Context
    {
        static void Prefix(PlayerController __instance) { try { P2WorldIconManager.SetCurrentInteractionPlayer(__instance); } catch { } }
        static void Postfix() { try { P2WorldIconManager.SetCurrentInteractionPlayer(null); } catch { } }
    }

    // OBJ_Harvest
    [HarmonyPatch(typeof(OBJ_Harvest), "ToolRequirementCheck")]
    internal static class Patch_OBJHarvest_ToolRequirementCheck
    {
        static bool Prefix(OBJ_Harvest __instance, ref bool __result)
        {
            try
            {
                bool isSplit = false; try { isSplit = PlayerRegistry.IsP2Active && !SplitScreen.IsCinematicNow(); } catch { isSplit = false; }
                if (!isSplit) return true;
                PlayerController pc = P2ToolRequirementHelper.GetEffective();
                if (ReferenceEquals(pc, null)) return true;
                // reflect private phaseIndex and public harvestPhases
                FieldInfo fIdx = typeof(OBJ_Harvest).GetField("phaseIndex", BindingFlags.NonPublic | BindingFlags.Instance);
                FieldInfo fPhases = typeof(OBJ_Harvest).GetField("harvestPhases", BindingFlags.Public | BindingFlags.Instance);
                if (ReferenceEquals(fIdx, null) || ReferenceEquals(fPhases, null)) return true;
                int idx = -1;
                try { idx = (int)fIdx.GetValue(__instance); } catch { return true; }
                if (idx < 0) { __result = true; return false; }
                object phasesObj = null;
                try { phasesObj = fPhases.GetValue(__instance); } catch { return true; }
                Array arr = phasesObj as Array;
                if (ReferenceEquals(arr, null) || idx >= arr.Length) return true;
                object phase = arr.GetValue(idx);
                if (ReferenceEquals(phase, null)) return true;
                FieldInfo fReq = phase.GetType().GetField("itemClassRequired", BindingFlags.Public | BindingFlags.Instance);
                if (ReferenceEquals(fReq, null)) return true;
                IngredientUsageClass req = (IngredientUsageClass)fReq.GetValue(phase);
                if (req == IngredientUsageClass.NONE) { __result = true; return false; }
                __result = pc.GetSelectedToolClass() == req;
                return false;
            }
            catch { return true; }
        }
    }

    [HarmonyPatch(typeof(OBJ_Harvest), "HasToolCheck")]
    internal static class Patch_OBJHarvest_HasToolCheck
    {
        static bool Prefix(OBJ_Harvest __instance, ref bool __result)
        {
            try
            {
                bool isSplit = false; try { isSplit = PlayerRegistry.IsP2Active && !SplitScreen.IsCinematicNow(); } catch { isSplit = false; }
                if (!isSplit) return true;
                PlayerController pc = P2ToolRequirementHelper.GetEffective();
                if (ReferenceEquals(pc, null)) return true;
                FieldInfo fIdx = typeof(OBJ_Harvest).GetField("phaseIndex", BindingFlags.NonPublic | BindingFlags.Instance);
                FieldInfo fPhases = typeof(OBJ_Harvest).GetField("harvestPhases", BindingFlags.Public | BindingFlags.Instance);
                if (ReferenceEquals(fIdx, null) || ReferenceEquals(fPhases, null)) return true;
                int idx = -1;
                try { idx = (int)fIdx.GetValue(__instance); } catch { return true; }
                if (idx < 0) { __result = true; return false; }
                Array arr = fPhases.GetValue(__instance) as Array;
                if (ReferenceEquals(arr, null) || idx >= arr.Length) return true;
                object phase = arr.GetValue(idx);
                FieldInfo fReq = phase.GetType().GetField("itemClassRequired", BindingFlags.Public | BindingFlags.Instance);
                IngredientUsageClass req = (IngredientUsageClass)fReq.GetValue(phase);
                if (req == IngredientUsageClass.NONE) { __result = true; return false; }
                __result = pc.HasToolType(req);
                return false;
            }
            catch { return true; }
        }
    }

    // OBJ_HarvestSmashable
    [HarmonyPatch(typeof(OBJ_HarvestSmashable), "ToolRequirementCheck")]
    internal static class Patch_OBJHarvestSmashable_ToolRequirementCheck
    {
        static bool Prefix(OBJ_HarvestSmashable __instance, ref bool __result)
        {
            try
            {
                bool isSplit = false; try { isSplit = PlayerRegistry.IsP2Active && !SplitScreen.IsCinematicNow(); } catch { isSplit = false; }
                if (!isSplit) return true;
                PlayerController pc = P2ToolRequirementHelper.GetEffective();
                if (ReferenceEquals(pc, null)) return true;
                FieldInfo fPhase = typeof(OBJ_HarvestSmashable).GetField("harvestPhase", BindingFlags.Public | BindingFlags.Instance);
                if (ReferenceEquals(fPhase, null)) return true;
                object phase = fPhase.GetValue(__instance);
                if (ReferenceEquals(phase, null)) { __result = true; return false; }
                FieldInfo fReq = phase.GetType().GetField("itemClassRequired", BindingFlags.Public | BindingFlags.Instance);
                IngredientUsageClass req = (IngredientUsageClass)fReq.GetValue(phase);
                if (req == IngredientUsageClass.NONE) { __result = true; return false; }
                __result = pc.GetSelectedToolClass() == req;
                return false;
            }
            catch { return true; }
        }
    }

    // OBJ_HarvestChest
    [HarmonyPatch(typeof(OBJ_HarvestChest), "ToolRequirementCheck")]
    internal static class Patch_OBJHarvestChest_ToolRequirementCheck
    {
        static bool Prefix(OBJ_HarvestChest __instance, ref bool __result)
        {
            try
            {
                bool isSplit = false; try { isSplit = PlayerRegistry.IsP2Active && !SplitScreen.IsCinematicNow(); } catch { isSplit = false; }
                if (!isSplit) return true;
                PlayerController pc = P2ToolRequirementHelper.GetEffective();
                if (ReferenceEquals(pc, null)) return true;
                FieldInfo fPhase = typeof(OBJ_HarvestChest).GetField("harvestPhase", BindingFlags.Public | BindingFlags.Instance);
                if (ReferenceEquals(fPhase, null)) return true;
                object phase = fPhase.GetValue(__instance);
                if (ReferenceEquals(phase, null)) { __result = true; return false; }
                FieldInfo fReq = phase.GetType().GetField("itemClassRequired", BindingFlags.Public | BindingFlags.Instance);
                IngredientUsageClass req = (IngredientUsageClass)fReq.GetValue(phase);
                if (req == IngredientUsageClass.NONE) { __result = true; return false; }
                __result = pc.GetSelectedToolClass() == req;
                return false;
            }
            catch { return true; }
        }
    }

    // OBJ_ArcadiaBell
    [HarmonyPatch(typeof(OBJ_ArcadiaBell), "ToolRequirementCheck")]
    internal static class Patch_OBJArcadiaBell_ToolRequirementCheck
    {
        static bool Prefix(ref bool __result)
        {
            try
            {
                bool isSplit = false; try { isSplit = PlayerRegistry.IsP2Active && !SplitScreen.IsCinematicNow(); } catch { isSplit = false; }
                if (!isSplit) return true;
                PlayerController pc = P2ToolRequirementHelper.GetEffective();
                if (ReferenceEquals(pc, null)) return true;
                __result = pc.GetSelectedToolClass() == IngredientUsageClass.MALLET;
                return false;
            }
            catch { return true; }
        }
    }

    // OBJ_WaterBody
    [HarmonyPatch(typeof(OBJ_WaterBody), "ToolRequirementCheck")]
    internal static class Patch_OBJWaterBody_ToolRequirementCheck
    {
        static bool Prefix(ref bool __result)
        {
            try
            {
                bool isSplit = false; try { isSplit = PlayerRegistry.IsP2Active && !SplitScreen.IsCinematicNow(); } catch { isSplit = false; }
                if (!isSplit) return true;
                PlayerController pc = P2ToolRequirementHelper.GetEffective();
                if (ReferenceEquals(pc, null)) return true;
                __result = pc.GetSelectedToolClass() == IngredientUsageClass.FISHINGPOLE;
                return false;
            }
            catch { return true; }
        }
    }

    [HarmonyPatch(typeof(OBJ_WaterBody), "GetInteractionPromptType")]
    internal static class Patch_OBJWaterBody_GetInteractionPromptType
    {
        static bool Prefix(ref UIMenu_InGameHUD.WorldIconType __result)
        {
            try
            {
                bool isSplit = false; try { isSplit = PlayerRegistry.IsP2Active && !SplitScreen.IsCinematicNow(); } catch { isSplit = false; }
                if (!isSplit) return true;
                PlayerController pc = P2ToolRequirementHelper.GetEffective();
                if (ReferenceEquals(pc, null)) return true;
                if (pc.HasToolType(IngredientUsageClass.FISHINGPOLE)) { __result = UIMenu_InGameHUD.WorldIconType.PROMPT_FISH; return false; }
                __result = UIMenu_InGameHUD.WorldIconType.NONE;
                return false;
            }
            catch { return true; }
        }
    }

    // OBJ_HarvestPlotBase
    [HarmonyPatch(typeof(OBJ_HarvestPlotBase), "CanInteract")]
    internal static class Patch_OBJHarvestPlotBase_CanInteract
    {
        static bool Prefix(OBJ_HarvestPlotBase __instance, ref bool __result)
        {
            try
            {
                bool isSplit = false; try { isSplit = PlayerRegistry.IsP2Active && !SplitScreen.IsCinematicNow(); } catch { isSplit = false; }
                if (!isSplit) return true;
                PlayerController pc = P2ToolRequirementHelper.GetEffective();
                if (ReferenceEquals(pc, null)) return true;
                FieldInfo fGrown = typeof(OBJ_HarvestPlotBase).GetField("bGrown", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                FieldInfo fRes = typeof(OBJ_HarvestPlotBase).GetField("currentResource", BindingFlags.NonPublic | BindingFlags.Instance);
                FieldInfo fPlot = typeof(OBJ_HarvestPlotBase).GetField("plotTypeUsageClass", BindingFlags.Public | BindingFlags.Instance);
                if (ReferenceEquals(fGrown, null) || ReferenceEquals(fRes, null) || ReferenceEquals(fPlot, null)) return true;
                bool bGrown = (bool)fGrown.GetValue(__instance);
                object curRes = fRes.GetValue(__instance);
                IngredientUsageClass plotClass = (IngredientUsageClass)fPlot.GetValue(__instance);
                bool isEmpty;
                try { isEmpty = (Actor.ActorType)curRes == Actor.ActorType.NONE; }
                catch { isEmpty = curRes != null && curRes.ToString() == "NONE"; }
                bool can = !bGrown && isEmpty && pc.GetSelectedToolClass() == plotClass;
                // fallback to original logic for owned/actor active checks: if our quick check false, let original run for proper base.CanInteract
                if (!can)
                {
                    // need to still check base.CanInteract and other conditions; simplest: compute full original with pc
                    // approximate: base.CanInteract is type != Stasis; assume true, let original handle? Return false to indicate no interact for plant
                    __result = false;
                    return false;
                }
                // if can, also require non-stasis. NOTE: do NOT call __instance.CanInteract()
                // here — this Prefix patches that exact method, so it would infinitely
                // recurse and hard-crash (StackOverflow) as soon as a plot is in range.
                // Actor.CanInteract() is just !bStasis.
                bool notStasis = true;
                try { notStasis = !__instance.GetStasis(); } catch { notStasis = true; }
                __result = can && notStasis;
                return false;
            }
            catch { return true; }
        }
    }

    // OBJ_ResourcePointFertiliseable
    [HarmonyPatch(typeof(OBJ_ResourcePointFertiliseable), "CanDirectInteract")]
    internal static class Patch_OBJResourcePointFertiliseable_CanDirectInteract
    {
        static bool Prefix(OBJ_ResourcePointFertiliseable __instance, ref bool __result)
        {
            try
            {
                bool isSplit = false; try { isSplit = PlayerRegistry.IsP2Active && !SplitScreen.IsCinematicNow(); } catch { isSplit = false; }
                if (!isSplit) return true;
                PlayerController pc = P2ToolRequirementHelper.GetEffective();
                if (ReferenceEquals(pc, null)) return true;
                FieldInfo fUsage = typeof(OBJ_ResourcePointFertiliseable).GetField("usageClass", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                // usageClass is from base OBJ_ResourcePointBase? Try to get via type hierarchy
                if (ReferenceEquals(fUsage, null))
                {
                    Type t = __instance.GetType();
                    while (!ReferenceEquals(t, null) && ReferenceEquals(fUsage, null))
                    {
                        fUsage = t.GetField("usageClass", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                        t = t.BaseType;
                    }
                }
                if (ReferenceEquals(fUsage, null)) return true;
                IngredientUsageClass uc = (IngredientUsageClass)fUsage.GetValue(__instance);
                bool flag = (uc == IngredientUsageClass.NONE || pc.GetSelectedToolClass() == uc);
                if (!flag) { __result = false; return false; }
                // for remaining logic (resourceSlots check) let original run? But flag true we still need slots check; call original logic for slots?
                // We'll let original handle slots by returning true and let original run? Instead replicate slots check with original but using flag.
                // Simplest: return true to let original evaluate slots with P1? No, we need to evaluate slots independent of player.
                // So we compute slots check ourselves.
                FieldInfo fSlots = null;
                Type ts = __instance.GetType();
                while (!ReferenceEquals(ts, null) && ReferenceEquals(fSlots, null))
                {
                    fSlots = ts.GetField("resourceSlots", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    ts = ts.BaseType;
                }
                if (ReferenceEquals(fSlots, null)) return true;
                object slotsObj = fSlots.GetValue(__instance);
                Array slots = slotsObj as Array;
                if (ReferenceEquals(slots, null) || slots.Length == 0) { __result = false; return false; }
                bool found = false;
                for (int i = 0; i < slots.Length; i++)
                {
                    object slot = slots.GetValue(i);
                    if (ReferenceEquals(slot, null)) continue;
                    MethodInfo m = slot.GetType().GetMethod("GetActorRef", BindingFlags.Public | BindingFlags.Instance);
                    if (ReferenceEquals(m, null)) continue;
                    Actor a = m.Invoke(slot, null) as Actor;
                    if (!ReferenceEquals(a, null) && a.CanAddProductionMultiplier()) { found = true; break; }
                }
                __result = found && flag;
                return false;
            }
            catch { return true; }
        }
    }

    [HarmonyPatch(typeof(OBJ_ResourcePointFertiliseable), "DirectInteract")]
    internal static class Patch_OBJResourcePointFertiliseable_DirectInteract
    {
        static bool Prefix(OBJ_ResourcePointFertiliseable __instance, ref bool __result)
        {
            try
            {
                bool isSplit = false; try { isSplit = PlayerRegistry.IsP2Active && !SplitScreen.IsCinematicNow(); } catch { isSplit = false; }
                if (!isSplit) return true;
                PlayerController pc = P2ToolRequirementHelper.GetEffective();
                if (ReferenceEquals(pc, null)) return true;
                FieldInfo fUsage = null;
                Type t = __instance.GetType();
                while (!ReferenceEquals(t, null) && ReferenceEquals(fUsage, null))
                {
                    fUsage = t.GetField("usageClass", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    t = t.BaseType;
                }
                if (ReferenceEquals(fUsage, null)) return true;
                IngredientUsageClass uc = (IngredientUsageClass)fUsage.GetValue(__instance);
                IngredientTypes sel = pc.GetSelectedToolType();
                if (IngredientsCollection.instance.GetUsageClassFromType(sel) != uc) { __result = false; return false; }
                if (!pc.RemoveItem(sel)) { __result = false; return false; }
                // replicate remaining: add production multiplier to slots
                FieldInfo fSlots = null;
                Type ts = __instance.GetType();
                while (!ReferenceEquals(ts, null) && ReferenceEquals(fSlots, null))
                {
                    fSlots = ts.GetField("resourceSlots", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    ts = ts.BaseType;
                }
                if (!ReferenceEquals(fSlots, null))
                {
                    object slotsObj = fSlots.GetValue(__instance);
                    Array slots = slotsObj as Array;
                    if (!ReferenceEquals(slots, null))
                    {
                        SoundController.instance.PlayLocationalSoundEffect(__instance.gameObject, SoundController.Sounds.Fetilizer);
                        for (int i = 0; i < slots.Length; i++)
                        {
                            object slot = slots.GetValue(i);
                            if (ReferenceEquals(slot, null)) continue;
                            MethodInfo m = slot.GetType().GetMethod("GetActorRef", BindingFlags.Public | BindingFlags.Instance);
                            if (ReferenceEquals(m, null)) continue;
                            Actor a = m.Invoke(slot, null) as Actor;
                            OBJ_HarvestPlotBase hb = a as OBJ_HarvestPlotBase;
                            if (!ReferenceEquals(hb, null))
                            {
                                hb.AddProductionMultiplier(0.5f, 2f);
                            }
                        }
                    }
                }
                __result = true;
                return false;
            }
            catch { return true; }
        }
    }

    // Ensure planting uses correct player's seed
    [HarmonyPatch(typeof(OBJ_HarvestPlotBase), "Interact")]
    internal static class Patch_OBJHarvestPlotBase_Interact
    {
        static bool Prefix(OBJ_HarvestPlotBase __instance, Actor targetActor, ref bool __result)
        {
            try
            {
                bool isSplit = false; try { isSplit = PlayerRegistry.IsP2Active && !SplitScreen.IsCinematicNow(); } catch { isSplit = false; }
                if (!isSplit) return true;
                PlayerController pc = P2ToolRequirementHelper.GetEffectiveFor(targetActor);
                if (ReferenceEquals(pc, null)) return true;
                if (ReferenceEquals(targetActor, null) || targetActor.type != Actor.ActorType.PLAYER) { __result = false; return false; }
                // P1 path: vanilla is already correct (uses singleton == P1), run it.
                PlayerController p1 = null;
                try { p1 = PlayerRegistry.P1; } catch { p1 = null; }
                if (ReferenceEquals(pc, p1)) return true;
                IngredientTypes seed = IngredientTypes.NONE;
                try { seed = pc.selectedCachedToolType; } catch { seed = IngredientTypes.NONE; }
                if (seed == IngredientTypes.NONE) { __result = false; return false; }
                try
                {
                    if (!ReferenceEquals(SoundController.instance, null))
                        SoundController.instance.PlayLocationalSoundEffect(__instance.gameObject, SoundController.Sounds.Tool_PlantSeed);
                }
                catch { }
                __instance.NotifyPlanting(seed);
                // NotifyPlanting removes the seed from PlayerController.instance (P1).
                // Refund P1 and consume from the actual planter (P2) instead.
                try
                {
                    if (!ReferenceEquals(p1, null)) p1.AddItem(seed, 1, false);
                }
                catch { }
                try { pc.RemoveItem(seed); } catch { }
                __result = true;
                return false;
            }
            catch { return true; }
        }
    }
}
