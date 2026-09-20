using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using HarmonyLib;

namespace YonderMultiplayerMod.Core
{
    /// <summary>
    /// Live P1 -> P2 tool resync. P2 is a snapshot clone of P1 at join time, so tools
    /// P1 earns later (axe, pickaxe, fishing pole, mallet, sickle, seeds, fertiliser...)
    /// never reached P2 until the next reload re-cloned P1. This mirrors them immediately.
    /// Additive-only (union): P2 gains anything P1 has, never loses P2-only entries.
    ///
    /// CRITICAL: mirrors DERIVED state (toolList/toolListNum/usageClassTypes/discovered)
    /// directly P1 -> P2. It must NEVER call AddItem/HasItem/UpdateFastLookups/
    /// SafetyCheckToolSelection on P2: P2's Inventory objects (plain non-serializable
    /// references) do not survive Instantiate, so any rebuild from P2 inventories wipes
    /// P2.toolList to [NONE] (UI disappears) and zeroes usageClassTypes (tools dead).
    /// Patched automatically via SaveGuard.PatchAll. net35 Unity 5.6 CLR2 safe.
    /// </summary>
    internal static class P2ToolSync
    {
        private static bool _syncing;
        private static float _nextPollTime;
        private static FieldInfo _fUsageClasses;
        private static bool _censusLogged;

        private static FieldInfo UsageField()
        {
            try
            {
                if (ReferenceEquals(_fUsageClasses, null))
                {
                    try { _fUsageClasses = typeof(PlayerController).GetField("usageClassTypes", BindingFlags.NonPublic | BindingFlags.Instance); }
                    catch { _fUsageClasses = null; }
                }
                return _fUsageClasses;
            }
            catch { return null; }
        }

        /// <summary>
        /// 1Hz safety-net diff for tool paths that bypass AddItem (quest/trade/direct
        /// inventory writes). Pure toolList-vs-toolList compare: never reads P2
        /// inventories. Called from P2ToolHUDManager.Update (throttled internally).
        /// </summary>
        public static void Tick()
        {
            try
            {
                float now = 0f;
                bool got = false;
                try { now = Time.realtimeSinceStartup; got = true; }
                catch { try { now = Time.time; got = true; } catch { got = false; now = 0f; } }
                if (got && now < _nextPollTime) return;
                try { _nextPollTime = now + 1f; } catch { try { _nextPollTime = Time.time + 1f; } catch { } }
                if (_syncing) return;
                if (!PlayerRegistry.IsP2Active) return;
                PlayerController p1 = null, p2 = null;
                try { p1 = PlayerRegistry.P1; } catch { p1 = null; }
                try { p2 = PlayerRegistry.P2; } catch { p2 = null; }
                if (ReferenceEquals(p1, null) || ReferenceEquals(p2, null)) return;
                if (ReferenceEquals(p1, p2)) return;
                IngredientTypes[] p1Tools = null;
                try
                {
                    List<IngredientTypes> src = p1.toolList;
                    if (!ReferenceEquals(src, null)) p1Tools = src.ToArray();
                }
                catch { p1Tools = null; }
                if (ReferenceEquals(p1Tools, null) || p1Tools.Length == 0) return;
                List<IngredientTypes> p2Tools = null;
                try { p2Tools = p2.toolList; } catch { p2Tools = null; }
                if (ReferenceEquals(p2Tools, null)) { MirrorTools(); return; }
                bool missing = false;
                try
                {
                    for (int i = 0; i < p1Tools.Length; i++)
                    {
                        IngredientTypes t = p1Tools[i];
                        if (t == IngredientTypes.NONE) continue;
                        bool has = false;
                        try { has = p2Tools.Contains(t); } catch { has = true; }
                        if (!has) { missing = true; break; }
                    }
                }
                catch { missing = false; }
                if (missing) MirrorTools();
            }
            catch { }
        }

        /// <summary>
        /// Additive union mirror: P2.toolList becomes P1.tools + any P2-only entries.
        /// Copies P1's counts/usage flags/discovery; ORs (never clears) P2-only state.
        /// Preserves P2's current selection via the same SelectToolByType path that
        /// P2 tool scrolling already uses.
        /// </summary>
        /// <returns>Number of tool types newly granted to P2.</returns>
        public static int MirrorTools()
        {
            if (_syncing) return 0;
            try
            {
                if (!PlayerRegistry.IsP2Active) return 0;
                PlayerController p1 = null, p2 = null;
                try { p1 = PlayerRegistry.P1; } catch { p1 = null; }
                try { p2 = PlayerRegistry.P2; } catch { p2 = null; }
                if (ReferenceEquals(p1, null) || ReferenceEquals(p2, null)) return 0;
                if (ReferenceEquals(p1, p2)) return 0;

                try { LogCensusOnce(p2); } catch { }

                IngredientTypes[] p1Tools = null;
                int[] p1Nums = null;
                bool[] p1Usage = null;
                bool[] p1Disc = null;
                IngredientTypes[] p2OldTools = null;
                int[] p2OldNums = null;
                try
                {
                    List<IngredientTypes> src = p1.toolList;
                    if (!ReferenceEquals(src, null)) p1Tools = src.ToArray();
                }
                catch { p1Tools = null; }
                if (ReferenceEquals(p1Tools, null) || p1Tools.Length == 0) return 0;
                try
                {
                    List<int> nl = p1.toolListNum;
                    if (!ReferenceEquals(nl, null)) p1Nums = nl.ToArray();
                }
                catch { p1Nums = null; }
                try
                {
                    FieldInfo f = UsageField();
                    if (!ReferenceEquals(f, null)) p1Usage = f.GetValue(p1) as bool[];
                }
                catch { p1Usage = null; }
                try { p1Disc = p1.discoveredIngredientArray; } catch { p1Disc = null; }
                try
                {
                    List<IngredientTypes> ot = p2.toolList;
                    if (!ReferenceEquals(ot, null)) p2OldTools = ot.ToArray();
                }
                catch { p2OldTools = null; }
                try
                {
                    List<int> onl = p2.toolListNum;
                    if (!ReferenceEquals(onl, null)) p2OldNums = onl.ToArray();
                }
                catch { p2OldNums = null; }

                int savedIdx = 0;
                IngredientTypes savedType = IngredientTypes.NONE;
                try { savedIdx = p2.selectedToolIndex; } catch { savedIdx = 0; }
                try { savedType = p2.selectedCachedToolType; } catch { savedType = IngredientTypes.NONE; }

                // union: P1 tools first verbatim (NONE/hands included, vanilla keeps
                // it at index 0), then P2-only carry-over (old counts)
                List<IngredientTypes> newTools = new List<IngredientTypes>(p1Tools.Length + 2);
                List<int> newNums = new List<int>(p1Tools.Length + 2);
                List<IngredientTypes> added = null;
                try
                {
                    for (int i = 0; i < p1Tools.Length; i++)
                    {
                        IngredientTypes t = p1Tools[i];
                        if (newTools.Contains(t)) continue;
                        newTools.Add(t);
                        int num = 1;
                        try { if (!ReferenceEquals(p1Nums, null) && i < p1Nums.Length) num = p1Nums[i]; }
                        catch { num = 1; }
                        newNums.Add(num);
                    }
                    if (!ReferenceEquals(p2OldTools, null))
                    {
                        for (int i = 0; i < p2OldTools.Length; i++)
                        {
                            IngredientTypes t = p2OldTools[i];
                            if (t == IngredientTypes.NONE) continue;
                            if (newTools.Contains(t)) continue;
                            newTools.Add(t);
                            int num = 1;
                            try { if (!ReferenceEquals(p2OldNums, null) && i < p2OldNums.Length) num = p2OldNums[i]; }
                            catch { num = 1; }
                            newNums.Add(num);
                        }
                    }
                    // safety: vanilla always carries NONE (hands) at index 0
                    try
                    {
                        if (!newTools.Contains(IngredientTypes.NONE))
                        {
                            newTools.Insert(0, IngredientTypes.NONE);
                            newNums.Insert(0, 0);
                        }
                    }
                    catch { }
                    // newly granted = in newTools but not in old P2 list
                    if (!ReferenceEquals(p1Tools, null))
                    {
                        for (int i = 0; i < p1Tools.Length; i++)
                        {
                            IngredientTypes t = p1Tools[i];
                            if (t == IngredientTypes.NONE) continue;
                            bool had = false;
                            try
                            {
                                if (!ReferenceEquals(p2OldTools, null))
                                {
                                    for (int j = 0; j < p2OldTools.Length; j++)
                                    {
                                        if (p2OldTools[j] == t) { had = true; break; }
                                    }
                                }
                            }
                            catch { had = true; }
                            if (!had)
                            {
                                try
                                {
                                    if (ReferenceEquals(added, null)) added = new List<IngredientTypes>();
                                    if (!added.Contains(t)) added.Add(t);
                                }
                                catch { }
                            }
                        }
                    }
                }
                catch { }
                if (newTools.Count == 0) return 0;

                _syncing = true;
                try
                {
                    // assign fresh list references (never Clear in place: safe even if
                    // a list instance were ever shared with P1)
                    try { p2.toolList = newTools; } catch { }
                    try { p2.toolListNum = newNums; } catch { }
                    // usage flags: set P1 trues, never clear P2 trues
                    try
                    {
                        FieldInfo f = UsageField();
                        if (!ReferenceEquals(f, null) && !ReferenceEquals(p1Usage, null))
                        {
                            bool[] p2u = f.GetValue(p2) as bool[];
                            if (!ReferenceEquals(p2u, null))
                            {
                                int len = p1Usage.Length;
                                try { if (p2u.Length < len) len = p2u.Length; } catch { }
                                for (int i = 0; i < len; i++)
                                {
                                    try { if (p1Usage[i]) p2u[i] = true; } catch { }
                                }
                            }
                        }
                    }
                    catch { }
                    // discovery flags: OR-copy (range-guarded)
                    try
                    {
                        bool[] p2d = p2.discoveredIngredientArray;
                        if (!ReferenceEquals(p2d, null) && !ReferenceEquals(p1Disc, null))
                        {
                            int len = p1Disc.Length;
                            try { if (p2d.Length < len) len = p2d.Length; } catch { }
                            for (int i = 0; i < len; i++)
                            {
                                try { if (p1Disc[i]) p2d[i] = true; } catch { }
                            }
                        }
                    }
                    catch { }
                    // restore P2 selection via scroll-safe path
                    try
                    {
                        bool hasSaved = false;
                        try { hasSaved = newTools.Contains(savedType); }
                        catch { hasSaved = false; }
                        if (hasSaved)
                        {
                            try { p2.SelectToolByType(savedType); } catch { }
                        }
                        else
                        {
                            int idx = savedIdx;
                            try
                            {
                                if (idx < 0) idx = 0;
                                if (idx >= newTools.Count) idx = newTools.Count - 1;
                            }
                            catch { idx = 0; }
                            IngredientTypes pick = IngredientTypes.NONE;
                            try { pick = newTools[idx]; } catch { pick = IngredientTypes.NONE; }
                            try { p2.SelectToolByType(pick); } catch { }
                        }
                    }
                    catch { }
                }
                finally { try { _syncing = false; } catch { _syncing = false; } }

                int n = 0;
                try { if (!ReferenceEquals(added, null)) n = added.Count; } catch { n = 0; }
                if (n > 0)
                {
                    try
                    {
                        string names = "";
                        try
                        {
                            for (int i = 0; i < added.Count; i++)
                            {
                                try
                                {
                                    if (names.Length > 0) names = names + ",";
                                    names = names + added[i].ToString();
                                }
                                catch { }
                            }
                        }
                        catch { names = "?"; }
                        Debug.Log(string.Format("[YonderMultiplayerMod] P2 tools synced +{0} [{1}]", n, names));
                    }
                    catch { }
                }
                return n;
            }
            catch { try { _syncing = false; } catch { } return 0; }
        }

        /// <summary>
        /// One-shot diagnostic: are P2's Inventory objects usable? Uses only public
        /// getters, never mutates. Explains the pre-fix wipe either way.
        /// </summary>
        private static void LogCensusOnce(PlayerController p2)
        {
            try
            {
                if (_censusLogged) return;
                _censusLogged = true;
                string itemNull = "?";
                string itemSlots = "?";
                string keyNull = "?";
                string keySlots = "?";
                string toolCount = "?";
                try
                {
                    Inventory inv = null;
                    try { inv = p2.GetItemInventory(); } catch { inv = null; }
                    itemNull = ReferenceEquals(inv, null) ? "True" : "False";
                    try { if (!ReferenceEquals(inv, null)) itemSlots = inv.inventorySlots.ToString(); }
                    catch (Exception ex) { itemSlots = "err:" + ex.GetType().Name; }
                }
                catch { itemNull = "err"; }
                try
                {
                    Inventory kinv = null;
                    try { kinv = p2.GetKeyItemInventory(); } catch { kinv = null; }
                    keyNull = ReferenceEquals(kinv, null) ? "True" : "False";
                    try { if (!ReferenceEquals(kinv, null)) keySlots = kinv.inventorySlots.ToString(); }
                    catch (Exception ex) { keySlots = "err:" + ex.GetType().Name; }
                }
                catch { keyNull = "err"; }
                try
                {
                    List<IngredientTypes> tl = p2.toolList;
                    toolCount = ReferenceEquals(tl, null) ? "null" : tl.Count.ToString();
                }
                catch { toolCount = "err"; }
                try { Debug.Log(string.Format("[YonderMultiplayerMod] P2ToolSync census: itemInvNull={0} slots={1} keyInvNull={2} slots={3} toolListCount={4}", itemNull, itemSlots, keyNull, keySlots, toolCount)); }
                catch { }
            }
            catch { }
        }

        private static bool ShouldSyncFor(PlayerController instance)
        {
            try
            {
                if (_syncing) return false;
                if (ReferenceEquals(instance, null)) return false;
                if (!PlayerRegistry.IsP2Active) return false;
                PlayerController p2 = null;
                try { p2 = PlayerRegistry.P2; } catch { p2 = null; }
                if (!ReferenceEquals(p2, null) && ReferenceEquals(instance, p2)) return false;
                PlayerController p1 = null;
                try { p1 = PlayerRegistry.P1; } catch { p1 = null; }
                if (ReferenceEquals(p1, null)) return false;
                if (!ReferenceEquals(instance, p1)) return false;
                return true;
            }
            catch { return false; }
        }

        [HarmonyPatch(typeof(PlayerController), "AddItem", new Type[] { typeof(IngredientTypes), typeof(int), typeof(bool) })]
        internal static class Patch_AddItem_ToolSync
        {
            static void Postfix(PlayerController __instance, bool __result)
            {
                try
                {
                    if (!__result) return;
                    if (!ShouldSyncFor(__instance)) return;
                    MirrorTools();
                }
                catch { }
            }
        }

        [HarmonyPatch(typeof(PlayerController), "AddItem", new Type[] { typeof(IngredientTypeList), typeof(bool) })]
        internal static class Patch_AddItemList_ToolSync
        {
            static void Postfix(PlayerController __instance, bool __result)
            {
                try
                {
                    if (!__result) return;
                    if (!ShouldSyncFor(__instance)) return;
                    MirrorTools();
                }
                catch { }
            }
        }

        [HarmonyPatch(typeof(PlayerController), "AddItemSilent", new Type[] { typeof(IngredientTypes), typeof(int) })]
        internal static class Patch_AddItemSilent_ToolSync
        {
            static void Postfix(PlayerController __instance, bool __result)
            {
                try
                {
                    if (!__result) return;
                    if (!ShouldSyncFor(__instance)) return;
                    MirrorTools();
                }
                catch { }
            }
        }

        [HarmonyPatch(typeof(PlayerController), "SafetyCheckToolSelection")]
        internal static class Patch_SafetyCheck_ToolSync
        {
            static void Postfix(PlayerController __instance)
            {
                try
                {
                    if (!ShouldSyncFor(__instance)) return;
                    MirrorTools();
                }
                catch { }
            }
        }
    }
}
