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
                if (CoopSpawner.isCloning != 0) return false;
            }
            catch { }
            return true;
        }
    }

    [HarmonyPatch(typeof(Actor), "InitActor")]
    internal static class Patch_InitActor
    {
        static bool Prefix(Actor __instance)
        {
            try
            {
                if (ReferenceEquals(__instance, null)) return true;
                int id = 0;
                try { id = __instance.GetInstanceID(); } catch { id = 0; }
                if (id != 0)
                {
                    bool isPending = false;
                    try { isPending = CoopSpawner.pendingCloneIDs.Contains(id); } catch { isPending = false; }
                    if (isPending) return false;
                }
                try
                {
                    GameObject go = null;
                    try { go = __instance.gameObject; } catch { go = null; }
                    if (!ReferenceEquals(go, null))
                    {
                        int goId = 0;
                        try { goId = go.GetInstanceID(); } catch { goId = 0; }
                        if (goId != 0)
                        {
                            bool isPending2 = false;
                            try { isPending2 = CoopSpawner.pendingCloneIDs.Contains(goId); } catch { isPending2 = false; }
                            if (isPending2) return false;
                        }
                    }
                }
                catch { }
            }
            catch { }
            return true;
        }
    }

    [HarmonyPatch(typeof(Actor), "ActorStart")]
    internal static class Patch_ActorStart
    {
        static bool Prefix(Actor __instance)
        {
            try
            {
                if (ReferenceEquals(__instance, null)) return true;
                int id = 0;
                try { id = __instance.GetInstanceID(); } catch { id = 0; }
                if (id != 0)
                {
                    bool isPending = false;
                    try { isPending = CoopSpawner.pendingCloneIDs.Contains(id); } catch { isPending = false; }
                    if (isPending) return false;
                }
                try
                {
                    GameObject go = null;
                    try { go = __instance.gameObject; } catch { go = null; }
                    if (!ReferenceEquals(go, null))
                    {
                        int goId = 0;
                        try { goId = go.GetInstanceID(); } catch { goId = 0; }
                        if (goId != 0)
                        {
                            bool isPending2 = false;
                            try { isPending2 = CoopSpawner.pendingCloneIDs.Contains(goId); } catch { isPending2 = false; }
                            if (isPending2) return false;
                        }
                    }
                }
                catch { }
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
