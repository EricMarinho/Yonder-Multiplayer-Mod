using System;
using HarmonyLib;
using UnityEngine;

namespace YonderMultiplayerMod.Core
{
    /// <summary>
    /// Live P1 -> P2 cosmetic mirror. P2 is a snapshot clone of P1 at join time
    /// (CoopSpawner clones dollData once), so Wear/Clear/avatar changes P1 makes
    /// later never reached P2 until the next reload re-cloned P1. This mirrors
    /// them immediately via Harmony postfixes.
    /// Design mirror (shared wardrobe): menus always run as P1 identity and the
    /// save-load behavior already ends with P2 looking like P1, so live mirror
    /// matches the established outcome. No per-player outfits.
    /// Patched automatically via PatchCoordinator.EnsureAssemblyPatched (PatchAll).
    /// net35 Unity 5.6 CLR2 safe — try/catch + ReferenceEquals everywhere.
    /// </summary>
    public static class P2CosmeticSync
    {
        private static bool _patched = false;
        private static readonly object _lock = new object();
        private static bool _syncing = false;

        public static void EnsurePatched()
        {
            try
            {
                lock (_lock)
                {
                    if (_patched) return;
                    try
                    {
                        Harmony harmony = new Harmony("com.seuusuario.yondermultiplayer.p2cosmeticsync");
                        try { PatchCoordinator.EnsureAssemblyPatched(harmony); }
                        catch (Exception ex)
                        {
                            try { Debug.Log(string.Format("[YonderMultiplayerMod] P2CosmeticSync patch skipped PatchAll: {0}: {1}", ex.GetType().Name, ex.Message)); } catch { }
                            try { PatchCoordinator.EnsureAssemblyPatched(harmony); } catch { }
                        }
                        _patched = true;
                        try { Debug.Log("[YonderMultiplayerMod] P2CosmeticSync Harmony patches applied"); } catch { }
                    }
                    catch (Exception ex)
                    {
                        try { Debug.Log(string.Format("[YonderMultiplayerMod] P2CosmeticSync patch skipped EnsurePatched outer: {0}: {1}", ex.GetType().Name, ex.Message)); } catch { }
                    }
                }
            }
            catch { }
        }

        internal static void MirrorP1ToP2()
        {
            try
            {
                if (_syncing) return;
                try { if (CoopSpawner.isCloning > 0) return; } catch { }
                if (!PlayerRegistry.IsP2Active) return;
                PlayerController p1 = null;
                PlayerController p2 = null;
                try { p1 = PlayerRegistry.P1; } catch { p1 = null; }
                try { p2 = PlayerRegistry.P2; } catch { p2 = null; }
                if (ReferenceEquals(p1, null) || ReferenceEquals(p2, null)) return;
                if (ReferenceEquals(p1, p2)) return;
                PaperDollData src = null;
                PaperDollData dst = null;
                try { src = p1.GetPaperDoll(); } catch { src = null; }
                try { dst = p2.GetPaperDoll(); } catch { dst = null; }
                if (ReferenceEquals(src, null)) return;
                if (ReferenceEquals(dst, null)) return;
                if (ReferenceEquals(src, dst)) return;
                try { if (ReferenceEquals(p2.gameObject, null)) return; } catch { return; }

                _syncing = true;
                try
                {
                    try { dst.torsoClothing = src.torsoClothing; } catch { }
                    try { dst.legsClothing = src.legsClothing; } catch { }
                    try { dst.backPack = src.backPack; } catch { }
                    try { dst.hair = src.hair; } catch { }
                    try { dst.shampoo = src.shampoo; } catch { }
                    try { dst.accessory_FacialHair = src.accessory_FacialHair; } catch { }
                    try { dst.accessory_EyeWear = src.accessory_EyeWear; } catch { }
                    try { dst.accessory_Hat = src.accessory_Hat; } catch { }
                    try
                    {
                        if (!ReferenceEquals(src.accessory_Badges, null) && !ReferenceEquals(dst.accessory_Badges, null))
                        {
                            int n = src.accessory_Badges.Length;
                            try { if (dst.accessory_Badges.Length < n) n = dst.accessory_Badges.Length; } catch { }
                            for (int i = 0; i < n; i++)
                            {
                                try { dst.accessory_Badges[i] = src.accessory_Badges[i]; } catch { }
                            }
                        }
                    }
                    catch { }
                    try { dst.bIsMale = src.bIsMale; } catch { }
                    try { dst.bodyShape = src.bodyShape; } catch { }
                    try { dst.bodySize = src.bodySize; } catch { }
                    try { dst.skinCol = src.skinCol; } catch { }
                    try { dst.hairCol = src.hairCol; } catch { }
                    try { dst.irisColor = src.irisColor; } catch { }
                    try { dst.pupilColor = src.pupilColor; } catch { }
                    try { dst.scleraColor = src.scleraColor; } catch { }
                    try { dst.prefabHead = src.prefabHead; } catch { }
                    try { dst.prefabTorso = src.prefabTorso; } catch { }
                    try { dst.prefabLegs = src.prefabLegs; } catch { }

                    try { dst.ClearBuiltComponents(); } catch { }
                    try { p2.BuildOrUpdatePaperDoll(); } catch { }
                    try { p2.UpdateDollBodyMods(); } catch { }
                }
                finally
                {
                    try { _syncing = false; } catch { }
                }
            }
            catch { try { _syncing = false; } catch { } }
        }

        [HarmonyPatch(typeof(Actor_PaperDollCharacter), "WearItem")]
        internal static class Patch_WearItem
        {
            static void Postfix(Actor_PaperDollCharacter __instance)
            {
                try
                {
                    if (ReferenceEquals(__instance, null)) return;
                    PlayerController p1 = null;
                    try { p1 = PlayerRegistry.P1; } catch { p1 = null; }
                    if (ReferenceEquals(p1, null)) return;
                    if (!ReferenceEquals(__instance, p1)) return;
                    MirrorP1ToP2();
                }
                catch { }
            }
        }

        [HarmonyPatch(typeof(Actor_PaperDollCharacter), "ClearItem")]
        internal static class Patch_ClearItem
        {
            static void Postfix(Actor_PaperDollCharacter __instance)
            {
                try
                {
                    if (ReferenceEquals(__instance, null)) return;
                    PlayerController p1 = null;
                    try { p1 = PlayerRegistry.P1; } catch { p1 = null; }
                    if (ReferenceEquals(p1, null)) return;
                    if (!ReferenceEquals(__instance, p1)) return;
                    MirrorP1ToP2();
                }
                catch { }
            }
        }

        [HarmonyPatch(typeof(PlayerController), "UpdateAvatarInfo")]
        internal static class Patch_UpdateAvatarInfo
        {
            static void Postfix(PlayerController __instance)
            {
                try
                {
                    if (ReferenceEquals(__instance, null)) return;
                    PlayerController p1 = null;
                    try { p1 = PlayerRegistry.P1; } catch { p1 = null; }
                    if (ReferenceEquals(p1, null)) return;
                    if (!ReferenceEquals(__instance, p1)) return;
                    MirrorP1ToP2();
                }
                catch { }
            }
        }

        [HarmonyPatch(typeof(PlayerController), "SetAvatarInfo")]
        internal static class Patch_SetAvatarInfo
        {
            static void Postfix(PlayerController __instance)
            {
                try
                {
                    if (ReferenceEquals(__instance, null)) return;
                    PlayerController p1 = null;
                    try { p1 = PlayerRegistry.P1; } catch { p1 = null; }
                    if (ReferenceEquals(p1, null)) return;
                    if (!ReferenceEquals(__instance, p1)) return;
                    MirrorP1ToP2();
                }
                catch { }
            }
        }
    }
}
