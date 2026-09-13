using System;
using HarmonyLib;
using UnityEngine;

namespace YonderMultiplayerMod.Core
{
    public static class SaveGuard
    {
        private static float _nextLogInitActor = 0f;
        private static float _nextLogActorStart = 0f;
        private static float _nextLogReset = 0f;

        internal static void LogSkipInitActor()
        {
            try
            {
                float now = 0f;
                bool got = false;
                try { now = Time.realtimeSinceStartup; got = true; } catch { try { now = Time.time; got = true; } catch { got = false; now = 0f; } }
                if (got && now < _nextLogInitActor) return;
                try { _nextLogInitActor = now + 1f; } catch { }
                try { Debug.Log("[YonderMultiplayerMod] SaveGuard skip InitActor/ActorStart P2 persist"); } catch { }
            }
            catch { }
        }

        internal static void LogSkipActorStart()
        {
            try
            {
                float now = 0f;
                bool got = false;
                try { now = Time.realtimeSinceStartup; got = true; } catch { try { now = Time.time; got = true; } catch { got = false; now = 0f; } }
                if (got && now < _nextLogActorStart) return;
                try { _nextLogActorStart = now + 1f; } catch { }
                try { Debug.Log("[YonderMultiplayerMod] SaveGuard skip InitActor/ActorStart P2 persist"); } catch { }
            }
            catch { }
        }

        internal static void LogSkipReset()
        {
            try
            {
                float now = 0f;
                bool got = false;
                try { now = Time.realtimeSinceStartup; got = true; } catch { try { now = Time.time; got = true; } catch { got = false; now = 0f; } }
                if (got && now < _nextLogReset) return;
                try { _nextLogReset = now + 1f; } catch { }
                try { Debug.Log("[YonderMultiplayerMod] SaveGuard skip Reset P2 persist"); } catch { }
            }
            catch { }
        }

        public static void Init(BepInEx.Logging.ManualLogSource log)
        {
            try
            {
                // verificar assinatura Reset antes de patch — se não achar, log patch skipped Reset e não cria (Harmony cobre via atributo, mas log defensivo)
                try
                {
                    Type pcType = typeof(PlayerController);
                    System.Reflection.MethodInfo mi = null;
                    try { mi = pcType.GetMethod("Reset", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance); } catch { mi = null; }
                    if (ReferenceEquals(mi, null))
                    {
                        try { if (!ReferenceEquals(log, null)) log.LogInfo("[YonderMultiplayerMod] patch skipped Reset"); } catch { }
                        try { Debug.Log("[YonderMultiplayerMod] patch skipped Reset"); } catch { }
                    }
                }
                catch { }

                Harmony harmony = new Harmony("com.seuusuario.yondermultiplayer.saveguard");
                try { harmony.PatchAll(); } catch { try { harmony.PatchAll(typeof(SaveGuard).Assembly); } catch { } }
                try
                {
                    if (!ReferenceEquals(log, null)) log.LogInfo("[YonderMultiplayerMod] SaveGuard Harmony patches applied");
                }
                catch { }
                try
                {
                    bool lod = false;
                    bool foliageCons = false;
                    bool gfix = false;
                    int pool = 8192;
                    try { lod = CoopConfig.P2ConservativeLOD; } catch { lod = false; }
                    try { foliageCons = CoopConfig.P2FoliageConservative; } catch { foliageCons = false; }
                    try { gfix = CoopConfig.P2GlobalFixEnabled; } catch { gfix = false; }
                    try
                    {
                        System.Type t = typeof(DetailMeshController);
                        System.Reflection.FieldInfo f = t.GetField("MaxPoolSizePerGroup", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
                        if (!ReferenceEquals(f, null))
                        {
                            object v = f.GetValue(null);
                            if (v is int) pool = (int)v;
                        }
                    }
                    catch { pool = 8192; }
                    string msg = string.Format("[YonderMultiplayerMod] LOD patches installed but idle check: P2ConservativeLOD={0} P2FoliageConservative={1} pool={2} P2GlobalFix={3}", lod, foliageCons, pool, gfix);
                    try { Debug.Log(msg); } catch { }
                    try { if (!ReferenceEquals(log, null)) log.LogInfo(msg); } catch { }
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
                // persist guard ANTES do check pending: P2 via PlayerRegistry + P2InputGuard, cada em try/catch
                try
                {
                    PlayerController p2 = null;
                    try { p2 = PlayerRegistry.P2; } catch { p2 = null; }
                    if (!ReferenceEquals(p2, null) && ReferenceEquals(__instance, p2))
                    {
                        try { SaveGuard.LogSkipInitActor(); } catch { }
                        return false;
                    }
                }
                catch { }
                try
                {
                    PlayerController pc = null;
                    try { pc = __instance as PlayerController; } catch { pc = null; }
                    if (!ReferenceEquals(pc, null))
                    {
                        bool isP2 = false;
                        try { isP2 = P2InputGuard.IsP2Instance(pc); } catch { isP2 = false; }
                        if (isP2)
                        {
                            try { SaveGuard.LogSkipInitActor(); } catch { }
                            return false;
                        }
                    }
                }
                catch { }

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
                // persist guard ANTES do check pending: P2 via PlayerRegistry + P2InputGuard, cada em try/catch
                try
                {
                    PlayerController p2 = null;
                    try { p2 = PlayerRegistry.P2; } catch { p2 = null; }
                    if (!ReferenceEquals(p2, null) && ReferenceEquals(__instance, p2))
                    {
                        try { SaveGuard.LogSkipActorStart(); } catch { }
                        return false;
                    }
                }
                catch { }
                try
                {
                    PlayerController pc = null;
                    try { pc = __instance as PlayerController; } catch { pc = null; }
                    if (!ReferenceEquals(pc, null))
                    {
                        bool isP2 = false;
                        try { isP2 = P2InputGuard.IsP2Instance(pc); } catch { isP2 = false; }
                        if (isP2)
                        {
                            try { SaveGuard.LogSkipActorStart(); } catch { }
                            return false;
                        }
                    }
                }
                catch { }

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

    [HarmonyPatch(typeof(PlayerController), "Reset")]
    internal static class Patch_Reset
    {
        static bool Prefix(PlayerController __instance)
        {
            try
            {
                if (ReferenceEquals(__instance, null)) return true;
                try
                {
                    PlayerController p2 = null;
                    try { p2 = PlayerRegistry.P2; } catch { p2 = null; }
                    if (!ReferenceEquals(p2, null) && ReferenceEquals(__instance, p2))
                    {
                        try { SaveGuard.LogSkipReset(); } catch { }
                        return false;
                    }
                }
                catch { }
                try
                {
                    bool isP2 = false;
                    try { isP2 = P2InputGuard.IsP2Instance(__instance); } catch { isP2 = false; }
                    if (isP2)
                    {
                        try { SaveGuard.LogSkipReset(); } catch { }
                        return false;
                    }
                }
                catch { }
            }
            catch { }
            return true;
        }
    }

    // Nota: serialize secundario de Actor não é patchado separadamente — PlayerController.Serialize(bool) é o único ponto de save do player (GetDataStore "player").
    // Mantido comentário para documentar cobertura; patch único acima é suficiente e evita erro de assinatura inexistente em PlayerController.
}
