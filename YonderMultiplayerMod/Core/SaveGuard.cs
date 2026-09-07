using System;
using HarmonyLib;
using UnityEngine;

namespace YonderMultiplayerMod.Core
{
    public static class SaveGuard
    {
        public static void Init(BepInEx.Logging.ManualLogSource log)
        {
            try
            {
                Harmony harmony = new Harmony("com.seuusuario.yondermultiplayer.saveguard");
                try { harmony.PatchAll(); } catch { try { harmony.PatchAll(typeof(SaveGuard).Assembly); } catch { } }
                try
                {
                    if (!ReferenceEquals(log, null)) log.LogInfo("[YonderMultiplayerMod] SaveGuard Harmony patches applied");
                }
                catch { }
            }
            catch (Exception ex)
            {
                try
                {
                    if (!ReferenceEquals(log, null)) log.LogInfo(string.Format("[YonderMultiplayerMod] SaveGuard Init falhou: {0}: {1}", ex.GetType().Name, ex.Message));
                }
                catch { }
            }
        }
    }

    [HarmonyPatch(typeof(PlayerController), "PreInitActor")]
    internal static class Patch_PreInitActor
    {
        static bool Prefix()
        {
            try
            {
                if (CoopSpawner.isCloning) return false;
            }
            catch { }
            return true;
        }
    }

    [HarmonyPatch(typeof(PlayerController), "Serialize", new Type[] { typeof(bool) })]
    internal static class Patch_SerializeBool
    {
        static bool Prefix(PlayerController __instance, bool read)
        {
            try
            {
                if (ReferenceEquals(__instance, null)) return true;
                PlayerController p2 = null;
                try { p2 = PlayerRegistry.P2; } catch { p2 = null; }
                if (!ReferenceEquals(p2, null) && ReferenceEquals(__instance, p2)) return false;
            }
            catch { }
            return true;
        }
    }

    // Nota: serialize secundario de Actor não é patchado separadamente — PlayerController.Serialize(bool) é o único ponto de save do player (GetDataStore "player").
    // Mantido comentário para documentar cobertura; patch único acima é suficiente e evita erro de assinatura inexistente em PlayerController.
}
