using System;
using System.Reflection;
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

        /// <summary>
        /// Verifica se PlayerController.instance aponta para o P2 e, se sim, restaura para o P1.
        /// PlayerRegistry.P1 é o próprio instance, então a detecção é feita contra Registry.P2/P2InputGuard;
        /// o P1 é localizado via FindObjectsOfType (primeiro PlayerController que não seja o P2).
        /// </summary>
        internal static void AssertSingletonP1(string where)
        {
            try
            {
                PlayerController inst = null;
                try { inst = PlayerController.instance; } catch { inst = null; }
                if (ReferenceEquals(inst, null)) return;
                bool isP2 = false;
                try
                {
                    PlayerController p2 = null;
                    try { p2 = PlayerRegistry.P2; } catch { p2 = null; }
                    if (!ReferenceEquals(p2, null) && ReferenceEquals(inst, p2)) isP2 = true;
                }
                catch { }
                if (!isP2)
                {
                    try { isP2 = P2InputGuard.IsP2Instance(inst); } catch { isP2 = false; }
                }
                if (!isP2) return;
                PlayerController p1 = null;
                try
                {
                    PlayerController[] pcs = UnityEngine.Object.FindObjectsOfType(typeof(PlayerController)) as PlayerController[];
                    if (!ReferenceEquals(pcs, null))
                    {
                        for (int i = 0; i < pcs.Length; i++)
                        {
                            try
                            {
                                if (ReferenceEquals(pcs[i], null)) continue;
                                if (ReferenceEquals(pcs[i], inst)) continue;
                                p1 = pcs[i];
                                break;
                            }
                            catch { }
                        }
                    }
                }
                catch { }
                if (!ReferenceEquals(p1, null))
                {
                    try
                    {
                        FieldInfo f = typeof(PlayerController).GetField("instance", BindingFlags.Public | BindingFlags.Static);
                        if (!ReferenceEquals(f, null)) f.SetValue(null, p1);
                    }
                    catch { }
                    try { Debug.Log(string.Format("[YonderMultiplayerMod] SaveGuard singleton restored to P1 at {0}", where)); } catch { }
                }
                else
                {
                    try { Debug.Log(string.Format("[YonderMultiplayerMod] SaveGuard singleton is P2 and no P1 found at {0}", where)); } catch { }
                }
            }
            catch { }
        }

        /// <summary>
        /// Censo de diagnóstico: quem é o instance + quantas quests cada player tem. Só loga com VerboseSingletonLog.
        /// </summary>
        internal static void LogQuestCensus(string where)
        {
            try
            {
                bool verbose = false;
                try { verbose = CoopConfig.VerboseSingletonLog; } catch { verbose = false; }
                if (!verbose) return;
                PlayerController inst = null;
                try { inst = PlayerController.instance; } catch { inst = null; }
                string instName = "?";
                int instQuests = -1;
                bool instIsP2 = false;
                try
                {
                    if (!ReferenceEquals(inst, null))
                    {
                        try { instName = inst.gameObject.name; } catch { instName = "?"; }
                        try { instQuests = inst.NumQuests; } catch { instQuests = -1; }
                        PlayerController p2 = null;
                        try { p2 = PlayerRegistry.P2; } catch { p2 = null; }
                        if (!ReferenceEquals(p2, null) && ReferenceEquals(inst, p2)) instIsP2 = true;
                        if (!instIsP2)
                        {
                            try { instIsP2 = P2InputGuard.IsP2Instance(inst); } catch { }
                        }
                    }
                }
                catch { }
                int p2Quests = -1;
                try
                {
                    PlayerController p2b = null;
                    try { p2b = PlayerRegistry.P2; } catch { p2b = null; }
                    if (!ReferenceEquals(p2b, null))
                    {
                        try { p2Quests = p2b.NumQuests; } catch { p2Quests = -1; }
                    }
                }
                catch { }
                try { Debug.Log(string.Format("[YonderMultiplayerMod] QuestCensus {0}: instance={1} isP2={2} quests={3} p2quests={4}", where, instName, instIsP2, instQuests, p2Quests)); } catch { }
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
                try { PatchCoordinator.EnsureAssemblyPatched(harmony); } catch { }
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

    /// <summary>
    /// Garante que os patches Harmony do assembly sejam aplicados EXATAMENTE uma vez.
    /// Vários EnsurePatched chamavam PatchAll() no assembly inteiro (cada um com um Harmony ID
    /// diferente), o que empilhava todos os prefixos/postfixes N vezes (logs 5x, trabalho 5x,
    /// e risco real em patches não-idempotentes).
    /// </summary>
    internal static class PatchCoordinator
    {
        private static bool _assemblyPatched = false;
        private static readonly object _lock = new object();

        internal static void EnsureAssemblyPatched(Harmony harmony)
        {
            try
            {
                lock (_lock)
                {
                    if (_assemblyPatched) return;
                    try { harmony.PatchAll(); }
                    catch { try { harmony.PatchAll(typeof(PatchCoordinator).Assembly); } catch { } }
                    _assemblyPatched = true;
                    try { Debug.Log("[YonderMultiplayerMod] assembly patches applied once"); } catch { }
                }
            }
            catch { }
        }
    }

    // NOTE: no Awake/OnEnable patch needed here. Actor.Awake funnels through
    // ActorAwake() -> PreInitActor(), and the singleton assignment
    // (PlayerController.instance = this) lives in PlayerController.PreInitActor,
    // which Patch_PreInitActor below already blocks while isCloning != 0.
    // Patching PlayerController.Awake/OnEnable would target methods the class
    // doesn't declare and risk breaking PatchAll for the whole assembly.
    [HarmonyPatch(typeof(PlayerController), "PreInitActor")]
    internal static class Patch_PreInitActor
    {
        static bool Prefix(PlayerController __instance)
        {
            try
            {
                if (CoopSpawner.isCloning != 0) return false;
            }
            catch { }
            // guard persistente: P2 nunca pode reivindicar o singleton, mesmo fora da janela de clone
            // (re-enable, re-spawn, recriação em troca de cena)
            try
            {
                if (ReferenceEquals(__instance, null)) return true;
                PlayerController p2 = null;
                try { p2 = PlayerRegistry.P2; } catch { p2 = null; }
                if (!ReferenceEquals(p2, null) && ReferenceEquals(__instance, p2)) return false;
            }
            catch { }
            try
            {
                bool isP2 = false;
                try { isP2 = P2InputGuard.IsP2Instance(__instance); } catch { isP2 = false; }
                if (isP2) return false;
            }
            catch { }
            try
            {
                int id = 0;
                try { id = __instance.GetInstanceID(); } catch { id = 0; }
                if (id != 0)
                {
                    bool isPending = false;
                    try { isPending = CoopSpawner.pendingCloneIDs.Contains(id); } catch { isPending = false; }
                    if (isPending) return false;
                }
            }
            catch { }
            return true;
        }

        static void Postfix(PlayerController __instance)
        {
            // self-heal: se o singleton acabou apontando para o P2, restaura o P1
            try { SaveGuard.AssertSingletonP1("PreInitActor"); } catch { }
            try { SaveGuard.LogQuestCensus("PreInitActor"); } catch { }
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

    [HarmonyPatch(typeof(PlayerController), "SerializeQuests", new Type[] { typeof(bool), typeof(PersistentDataStore) })]
    internal static class Patch_SerializeQuests
    {
        static bool Prefix(PlayerController __instance, bool read)
        {
            try
            {
                // cura o singleton antes de salvar: se estiver no P2, restaura o P1 primeiro
                if (!read)
                {
                    try { SaveGuard.AssertSingletonP1("SerializeQuests"); } catch { }
                }
                try { SaveGuard.LogQuestCensus(read ? "LoadQuests" : "SaveQuests"); } catch { }
                if (!read)
                {
                    // conta quantas flags Quest_* vão verdadeiras neste save (sempre loga: saves são raros)
                    int trueCount = 0;
                    string trueList = "";
                    try
                    {
                        if (!ReferenceEquals(__instance, null))
                        {
                            for (int j = 0; j < 111; j++)
                            {
                                bool has = false;
                                try { has = __instance.HasQuestInQuestLog((QuestType)j); } catch { has = false; }
                                if (has)
                                {
                                    trueCount++;
                                    trueList = trueList + j.ToString() + ",";
                                }
                            }
                        }
                    }
                    catch { }
                    try { Debug.Log(string.Format("[YonderMultiplayerMod] SaveQuests write: {0} flags true [{1}] on {2}", trueCount, trueList, QuestLogWatcher.OwnerOf(__instance))); } catch { }
                }
                if (ReferenceEquals(__instance, null)) return true;
                PlayerController p2 = null;
                try { p2 = PlayerRegistry.P2; } catch { p2 = null; }
                if (!ReferenceEquals(p2, null) && ReferenceEquals(__instance, p2))
                {
                    try { SaveGuard.LogSkipInitActor(); } catch { }
                    try { Debug.Log("[YonderMultiplayerMod] SaveGuard skip SerializeQuests P2 persist"); } catch { }
                    return false;
                }
                bool isP2 = false;
                try { isP2 = P2InputGuard.IsP2Instance(__instance); } catch { isP2 = false; }
                if (isP2)
                {
                    try { Debug.Log("[YonderMultiplayerMod] SaveGuard skip SerializeQuests P2 persist"); } catch { }
                    return false;
                }
            }
            catch { }
            return true;
        }

        static void Postfix(PlayerController __instance, bool read)
        {
            try
            {
                if (!read) return;
                // loga quantas quests o load reconstruiu (sempre: loads são raros)
                int n = -1;
                try { if (!ReferenceEquals(__instance, null)) n = __instance.NumQuests; } catch { n = -1; }
                try { Debug.Log(string.Format("[YonderMultiplayerMod] LoadQuests done: log={0} on {1}", n, QuestLogWatcher.OwnerOf(__instance))); } catch { }
            }
            catch { }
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

        static void Postfix(PlayerController __instance)
        {
            try
            {
                if (!QuestLogWatcher.Verbose()) return;
                try { Debug.Log(string.Format("[YonderMultiplayerMod] Reset ran on {0}", QuestLogWatcher.OwnerOf(__instance))); } catch { }
            }
            catch { }
        }
    }

    // Nota: serialize secundario de Actor não é patchado separadamente — PlayerController.Serialize(bool) é o único ponto de save do player (GetDataStore "player").
    // Mantido comentário para documentar cobertura; patch único acima é suficiente e evita erro de assinatura inexistente em PlayerController.

    internal static class SaveFileTracker
    {
        internal static string LastFile = "?";
    }

    internal static class QuestLogWatcher
    {
        internal static string OwnerOf(PlayerController pc)
        {
            try
            {
                if (ReferenceEquals(pc, null)) return "?";
                PlayerController p2 = null;
                try { p2 = PlayerRegistry.P2; } catch { p2 = null; }
                if (!ReferenceEquals(p2, null) && ReferenceEquals(pc, p2)) return "P2";
                bool isP2 = false;
                try { isP2 = P2InputGuard.IsP2Instance(pc); } catch { isP2 = false; }
                if (isP2) return "P2?";
            }
            catch { }
            return "P1";
        }

        internal static int LogCount(PlayerController pc)
        {
            try
            {
                if (ReferenceEquals(pc, null)) return -1;
                return pc.NumQuests;
            }
            catch { return -1; }
        }

        internal static bool Verbose()
        {
            try { return CoopConfig.VerboseSingletonLog; } catch { return false; }
        }
    }

    [HarmonyPatch(typeof(PlayerController), "AddQuest", new Type[] { typeof(QuestType) })]
    internal static class Patch_AddQuestByType
    {
        static void Postfix(PlayerController __instance, QuestType questType)
        {
            try
            {
                if (!QuestLogWatcher.Verbose()) return;
                try { Debug.Log(string.Format("[YonderMultiplayerMod] AddQuest {0} on {1} log={2}", questType, QuestLogWatcher.OwnerOf(__instance), QuestLogWatcher.LogCount(__instance))); } catch { }
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(PlayerController), "AddQuest", new Type[] { typeof(Quest) })]
    internal static class Patch_AddQuestByObj
    {
        static void Postfix(PlayerController __instance, Quest questToAdd)
        {
            try
            {
                if (!QuestLogWatcher.Verbose()) return;
                string t = "?";
                try { t = questToAdd.Type.ToString(); } catch { t = "?"; }
                try { Debug.Log(string.Format("[YonderMultiplayerMod] AddQuest {0} on {1} log={2}", t, QuestLogWatcher.OwnerOf(__instance), QuestLogWatcher.LogCount(__instance))); } catch { }
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(PlayerController), "RemoveQuest", new Type[] { typeof(QuestType) })]
    internal static class Patch_RemoveQuest
    {
        static void Postfix(PlayerController __instance, QuestType questType)
        {
            try
            {
                if (!QuestLogWatcher.Verbose()) return;
                try { Debug.Log(string.Format("[YonderMultiplayerMod] RemoveQuest {0} on {1} log={2}", questType, QuestLogWatcher.OwnerOf(__instance), QuestLogWatcher.LogCount(__instance))); } catch { }
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(PlayerController), "ClearQuests")]
    internal static class Patch_ClearQuests
    {
        static void Postfix(PlayerController __instance)
        {
            try
            {
                if (!QuestLogWatcher.Verbose()) return;
                try { Debug.Log(string.Format("[YonderMultiplayerMod] ClearQuests on {0}", QuestLogWatcher.OwnerOf(__instance))); } catch { }
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(SaveLoadController), "SaveGame", new Type[] { typeof(string) })]
    internal static class Patch_SaveGameFile
    {
        static void Prefix(string fileSaveName)
        {
            try
            {
                try { if (!string.IsNullOrEmpty(fileSaveName)) SaveFileTracker.LastFile = fileSaveName; } catch { }
                if (!QuestLogWatcher.Verbose()) return;
                try { Debug.Log(string.Format("[YonderMultiplayerMod] SaveGame begin file={0}", fileSaveName)); } catch { }
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(SaveLoadController), "AutoSaveGame")]
    internal static class Patch_AutoSaveGameBegin
    {
        static void Prefix()
        {
            try
            {
                if (!QuestLogWatcher.Verbose()) return;
                try { Debug.Log("[YonderMultiplayerMod] AutoSaveGame begin"); } catch { }
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(SaveLoadController), "GetNextAutoSaveFileName")]
    internal static class Patch_NextAutoSaveFile
    {
        static void Postfix(string __result)
        {
            try
            {
                try { if (!string.IsNullOrEmpty(__result)) SaveFileTracker.LastFile = __result; } catch { }
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(SaveLoadController), "ThreadAutoSaveInternal")]
    internal static class Patch_ThreadAutoSaveBegin
    {
        static void Prefix(object obj)
        {
            try
            {
                if (!QuestLogWatcher.Verbose()) return;
                int tid = -1;
                try { tid = System.Threading.Thread.CurrentThread.ManagedThreadId; } catch { tid = -1; }
                string f = "?";
                try { f = SaveFileTracker.LastFile; } catch { f = "?"; }
                try { Debug.Log(string.Format("[YonderMultiplayerMod] autosave thread begin file={0} tid={1}", f, tid)); } catch { }
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(SaveLoadController), "OnSaved")]
    internal static class Patch_OnSavedOk
    {
        static void Postfix()
        {
            try
            {
                string f = "?";
                try { f = SaveFileTracker.LastFile; } catch { f = "?"; }
                try { Debug.Log(string.Format("[YonderMultiplayerMod] OnSaved file={0}", f)); } catch { }
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(SaveLoadController), "OnSaveFailed")]
    internal static class Patch_OnSaveFailedVisible
    {
        static void Postfix(string message)
        {
            try
            {
                string f = "?";
                try { f = SaveFileTracker.LastFile; } catch { f = "?"; }
                try { Debug.Log(string.Format("[YonderMultiplayerMod] OnSaveFailed file={0} msg={1}", f, message)); } catch { }
            }
            catch { }
        }
    }
}
