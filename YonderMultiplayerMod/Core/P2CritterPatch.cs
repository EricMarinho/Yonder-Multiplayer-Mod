using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace YonderMultiplayerMod.Core
{
    /// <summary>
    /// Pets adestrados pelo P2 (adestrar + companheiro Y/journey).
    /// Vanilla: Critter resolve tudo via PlayerController.instance (sempre P1) — quem
    /// da o item (Interact), quem vira companion (InteractAlternative) e quem o pet
    /// segue/teleporta no Tick. Resultado: pet do P2 cai na lista do P1 e segue o P1.
    /// Design aqui (SEM swap de singleton, como no resto do mod):
    /// - Interact/Alternative roteados ao jogador que interagiu (listas proprias por jogador).
    /// - Tick segue o jogador MAIS PROXIMO via redirect de leitura (GetPos /
    ///   GetSafeFollowPosition / GetPlayerEyeTarget do P1 viram os do P2 enquanto o
    ///   Critter.Tick roda e o P2 for o mais proximo). Inventario continua
    ///   compartilhado (P2 delega ao P1), entao HasItem/RemoveItem nao bifurcam.
    /// net35 Unity 5.6 CLR2 — try/catch + ReferenceEquals em tudo.
    /// </summary>
    public static class P2CritterPatch
    {
        private static bool _patched = false;
        private static readonly object _lock = new object();

        // Contexto do Tick: set no Prefix de Critter.Tick, limpo no Postfix.
        // Guarda de frame: se o Tick lancar exception e o Postfix nao rodar, o
        // redirect morre no proximo frame (fail-safe = comportamento vanilla).
        private static Critter _tickCritter = null;
        private static int _tickFrame = -1;

        // Dono pendente: os popups (Dar item / Companion) chamam o callback sem
        // targetActor, entao o Prompt registra quem interagiu e o Give consome.
        private static readonly Dictionary<int, PlayerController> _pendingTamer =
            new Dictionary<int, PlayerController>();
        private static readonly Dictionary<int, PlayerController> _pendingCompanion =
            new Dictionary<int, PlayerController>();

        // Reflexao cacheada (privados de Critter).
        private static MethodInfo _mSetRotateTarget = null;
        private static MethodInfo _mPromptGive = null;
        private static MethodInfo _mPromptCompanion = null;
        private static FieldInfo _fCaredForTime = null;
        private static FieldInfo _fEnamouredTime = null;
        private static FieldInfo _fEnamouredExtent = null;
        private static FieldInfo _fEnamouredFlag = null;
        private static FieldInfo _fAnimalCompanion = null;
        private static FieldInfo _fOwnerGUID = null;

        public static void EnsurePatched()
        {
            try
            {
                lock (_lock)
                {
                    if (_patched) return;
                    try { CacheReflection(); } catch { }
                    Harmony harmony = new Harmony("com.seuusuario.yondermultiplayer.p2critter");
                    try { PatchCoordinator.EnsureAssemblyPatched(harmony); }
                    catch (Exception ex)
                    {
                        try { Debug.Log("[YonderMultiplayerMod] P2CritterPatch PatchAll failed: " + ex.GetType().Name + ": " + ex.Message); } catch { }
                        try { PatchCoordinator.EnsureAssemblyPatched(harmony); } catch { }
                    }
                    _patched = true;
                    try { Debug.Log("[YonderMultiplayerMod] P2CritterPatch Harmony patches applied"); } catch { }
                }
            }
            catch { }
        }

        private static void CacheReflection()
        {
            try
            {
                Type t = typeof(Critter);
                try { _mSetRotateTarget = t.GetMethod("SetRotateTarget", BindingFlags.NonPublic | BindingFlags.Instance); } catch { _mSetRotateTarget = null; }
                try { _mPromptGive = t.GetMethod("PromptPlayerToGiveFollowItem", BindingFlags.NonPublic | BindingFlags.Instance); } catch { _mPromptGive = null; }
                try { _mPromptCompanion = t.GetMethod("PromptPlayerAssignAsAnimalCompanion", BindingFlags.NonPublic | BindingFlags.Instance); } catch { _mPromptCompanion = null; }
                try { _fCaredForTime = t.GetField("caredForTime", BindingFlags.NonPublic | BindingFlags.Instance); } catch { _fCaredForTime = null; }
                try { _fEnamouredTime = t.GetField("enamouredTime", BindingFlags.NonPublic | BindingFlags.Instance); } catch { _fEnamouredTime = null; }
                try { _fEnamouredExtent = t.GetField("enamouredTimeExtent", BindingFlags.NonPublic | BindingFlags.Instance); } catch { _fEnamouredExtent = null; }
                try { _fEnamouredFlag = t.GetField("bEnamouredByPlayer", BindingFlags.NonPublic | BindingFlags.Instance); } catch { _fEnamouredFlag = null; }
                try { _fAnimalCompanion = t.GetField("bAnimalCompanion", BindingFlags.NonPublic | BindingFlags.Instance); } catch { _fAnimalCompanion = null; }
                try { _fOwnerGUID = t.GetField("ownerGUID", BindingFlags.NonPublic | BindingFlags.Instance); } catch { _fOwnerGUID = null; }
            }
            catch { }
        }

        internal static void SetTick(Critter c)
        {
            try
            {
                _tickCritter = c;
                try { _tickFrame = Time.frameCount; } catch { _tickFrame = -1; }
            }
            catch { }
        }

        internal static void ClearTick()
        {
            try { _tickCritter = null; } catch { }
        }

        internal static bool IsP2(PlayerController pc)
        {
            try
            {
                if (ReferenceEquals(pc, null)) return false;
                return P2InputGuard.IsP2Instance(pc);
            }
            catch { return false; }
        }

        /// <summary>
        /// Redirect de leitura durante Critter.Tick: se o pedido e do P1 mas o P2
        /// esta ativo e mais proximo do critter, retorna o P2 para o chamador usar.
        /// Leituras do proprio P2 nunca sao tocadas (sem recursao).
        /// </summary>
        internal static bool TryGetFollowRedirect(PlayerController requester, out PlayerController follow)
        {
            follow = null;
            try
            {
                Critter c = _tickCritter;
                if (ReferenceEquals(c, null)) return false;
                int f = -1;
                try { f = Time.frameCount; } catch { return false; }
                if (f != _tickFrame) return false;
                if (ReferenceEquals(requester, null)) return false;
                PlayerController p1 = null;
                try { p1 = PlayerRegistry.P1; } catch { p1 = null; }
                if (ReferenceEquals(p1, null)) return false;
                if (!ReferenceEquals(requester, p1)) return false;
                bool p2active = false;
                try { p2active = PlayerRegistry.IsP2Active; } catch { p2active = false; }
                if (!p2active) return false;
                PlayerController p2 = null;
                try { p2 = PlayerRegistry.P2; } catch { p2 = null; }
                if (ReferenceEquals(p2, null)) return false;
                Vector3 cp = Vector3.zero;
                Vector3 p1p = Vector3.zero;
                Vector3 p2p = Vector3.zero;
                try
                {
                    if (ReferenceEquals(c.gameObject, null)) return false;
                    if (ReferenceEquals(p1.gameObject, null)) return false;
                    if (ReferenceEquals(p2.gameObject, null)) return false;
                    cp = c.transform.position;
                    p1p = p1.transform.position;
                    p2p = p2.transform.position;
                }
                catch { return false; }
                float d1 = 0f;
                float d2 = 0f;
                try
                {
                    d1 = (cp - p1p).sqrMagnitude;
                    d2 = (cp - p2p).sqrMagnitude;
                }
                catch { return false; }
                if (d2 < d1)
                {
                    follow = p2;
                    return true;
                }
                return false;
            }
            catch { follow = null; return false; }
        }

        internal static bool ListContains(CritterCompanions list, Critter c)
        {
            try
            {
                if (ReferenceEquals(list, null)) return false;
                if (ReferenceEquals(c, null)) return false;
                if (ReferenceEquals(list.animalCompanion, null)) return false;
                for (int i = 0; i < list.animalCompanion.Count; i++)
                {
                    Critter e = null;
                    try { e = list.animalCompanion[i]; } catch { e = null; }
                    if (ReferenceEquals(e, null)) continue;
                    try { if (ReferenceEquals(e, c)) return true; } catch { }
                    try { if (e.GUID == c.GUID) return true; } catch { }
                }
            }
            catch { }
            return false;
        }

        internal static PlayerController FindCompanionOwner(Critter c)
        {
            try
            {
                PlayerController p2 = null;
                try { if (PlayerRegistry.IsP2Active) p2 = PlayerRegistry.P2; } catch { p2 = null; }
                if (!ReferenceEquals(p2, null))
                {
                    bool has = false;
                    try { has = ListContains(p2.Companions, c); } catch { has = false; }
                    if (has) return p2;
                }
                PlayerController p1 = null;
                try { p1 = PlayerRegistry.P1; } catch { p1 = null; }
                if (!ReferenceEquals(p1, null))
                {
                    bool has1 = false;
                    try { has1 = ListContains(p1.Companions, c); } catch { has1 = false; }
                    if (has1) return p1;
                }
            }
            catch { }
            return null;
        }

        internal static void SetPendingTamer(Critter c, PlayerController owner)
        {
            try
            {
                if (ReferenceEquals(c, null)) return;
                lock (_lock)
                {
                    int id = 0;
                    try { id = c.GetInstanceID(); } catch { return; }
                    try { PruneLocked(); } catch { }
                    try
                    {
                        if (ReferenceEquals(owner, null)) _pendingTamer.Remove(id);
                        else _pendingTamer[id] = owner;
                    }
                    catch { }
                }
            }
            catch { }
        }

        internal static PlayerController ConsumePendingTamer(Critter c)
        {
            try
            {
                if (ReferenceEquals(c, null)) return null;
                lock (_lock)
                {
                    int id = 0;
                    try { id = c.GetInstanceID(); } catch { return null; }
                    PlayerController owner = null;
                    try
                    {
                        if (_pendingTamer.TryGetValue(id, out owner)) _pendingTamer.Remove(id);
                    }
                    catch { owner = null; }
                    return owner;
                }
            }
            catch { return null; }
        }

        internal static void SetPendingCompanion(Critter c, PlayerController owner)
        {
            try
            {
                if (ReferenceEquals(c, null)) return;
                lock (_lock)
                {
                    int id = 0;
                    try { id = c.GetInstanceID(); } catch { return; }
                    try { PruneLocked(); } catch { }
                    try
                    {
                        if (ReferenceEquals(owner, null)) _pendingCompanion.Remove(id);
                        else _pendingCompanion[id] = owner;
                    }
                    catch { }
                }
            }
            catch { }
        }

        internal static PlayerController ConsumePendingCompanion(Critter c)
        {
            try
            {
                if (ReferenceEquals(c, null)) return null;
                lock (_lock)
                {
                    int id = 0;
                    try { id = c.GetInstanceID(); } catch { return null; }
                    PlayerController owner = null;
                    try
                    {
                        if (_pendingCompanion.TryGetValue(id, out owner)) _pendingCompanion.Remove(id);
                    }
                    catch { owner = null; }
                    return owner;
                }
            }
            catch { return null; }
        }

        private static void PruneLocked()
        {
            try
            {
                if (_pendingTamer.Count > 32) _pendingTamer.Clear();
                if (_pendingCompanion.Count > 32) _pendingCompanion.Clear();
            }
            catch { }
        }

        /// <summary>Replica Critter.CareFor mirando o dono que interagiu.</summary>
        internal static void DoCareForOwner(Critter c, PlayerController owner)
        {
            try
            {
                if (ReferenceEquals(c, null)) return;
                if (ReferenceEquals(owner, null)) return;
                try
                {
                    if (!ReferenceEquals(ParticlePool.instance, null) && !ReferenceEquals(c.HeadTransform, null))
                        ParticlePool.instance.PlayOnceOffParticleEffect(ParticlePool.ParticleType.FX_Love, c.HeadTransform.position, false, false, c.HeadTransform);
                }
                catch { }
                try { c.PlayAnimation_CaredFor(); } catch { }
                try { c.PlaySoundHappy(); } catch { }
                try
                {
                    if (!ReferenceEquals(_mSetRotateTarget, null) && !ReferenceEquals(owner.transform, null))
                        _mSetRotateTarget.Invoke(c, new object[] { owner.transform, 0.45f });
                }
                catch { }
                try
                {
                    if (ReferenceEquals(_fCaredForTime, null)) return;
                    double prev = 0.0;
                    try { prev = (double)_fCaredForTime.GetValue(c); } catch { prev = 0.0; }
                    double extent = 0.0;
                    try { extent = SingletonSubController<FarmAnalyticsController>.instance.GetCritterCareForTime(); } catch { extent = 0.0; }
                    double now = 0.0;
                    try { now = TimeController.instance.GetClockTimeInSeconds() + extent; } catch { return; }
                    try { _fCaredForTime.SetValue(c, now); } catch { }
                    double delta = now - prev;
                    if (delta > extent) delta = extent;
                    if (delta > 0.0)
                    {
                        try { SingletonSubController<FarmAnalyticsController>.instance.AddCaredFor(BiomeVolumeController.instance.GetEncompassingBiomeType(c.transform.position), delta); } catch { }
                    }
                }
                catch { }
            }
            catch { }
        }

        /// <summary>Replica Critter.PlayerGiveFollowItem registrando na lista do tamer.</summary>
        internal static void GiveFollowItemAs(Critter c, PlayerController tamer)
        {
            try
            {
                if (ReferenceEquals(c, null)) return;
                if (ReferenceEquals(tamer, null)) return;
                if (ReferenceEquals(tamer.CritterFollowers, null)) return;
                int num = -1;
                try { num = tamer.CritterFollowers.AddCritter(c); } catch { num = -1; }
                if (num >= 0)
                {
                    try { SoundController.instance.PlayGlobalSoundEffect(SoundController.Sounds.Sting_Animal_Happy); } catch { }
                    try { tamer.RemoveItem(c.FollowItem); } catch { }
                    try
                    {
                        float extent = 0f;
                        try { extent = (float)_fEnamouredExtent.GetValue(c); } catch { extent = 0f; }
                        double until = 0.0;
                        try { until = TimeController.instance.GetClockTimeInSeconds() + (double)extent; } catch { }
                        try { _fEnamouredTime.SetValue(c, until); } catch { }
                    }
                    catch { }
                    bool enam = true;
                    try { enam = (bool)_fEnamouredFlag.GetValue(c); } catch { enam = true; }
                    if (!enam)
                    {
                        try { _fEnamouredFlag.SetValue(c, true); } catch { }
                        try { c.ActorReleaseFromMapContainer(); } catch { }
                        try { c.preEnamouredGUID = c.GUID; } catch { }
                        try { c.GUID = "enamoured" + num; } catch { }
                    }
                    try
                    {
                        if (!ReferenceEquals(ParticlePool.instance, null) && !ReferenceEquals(c.HeadTransform, null))
                            ParticlePool.instance.PlayOnceOffParticleEffect(ParticlePool.ParticleType.FX_Love, c.HeadTransform.position, false, false, c.HeadTransform);
                    }
                    catch { }
                }
                try { GameController.instance.Action_InGame(); } catch { }
            }
            catch { }
        }

        /// <summary>Replica Critter.RemoveAsCompanion devolvendo a lista do dono.</summary>
        internal static void RemoveCompanionAs(Critter c, PlayerController owner)
        {
            try
            {
                if (ReferenceEquals(c, null)) return;
                if (ReferenceEquals(owner, null)) return;
                bool isComp = false;
                try { isComp = c.IsCompanion; } catch { return; }
                if (!isComp) return;
                try { _fAnimalCompanion.SetValue(c, false); } catch { }
                try { c.SaveActorData(); } catch { }
                string og = null;
                try { og = (string)_fOwnerGUID.GetValue(c); } catch { og = null; }
                OBJ_OwnedBuilding building = null;
                try { building = OBJ_OwnedBuilding.GetBuilding(og); } catch { building = null; }
                if (!ReferenceEquals(building, null))
                {
                    try { building.AddCritter(c); } catch { }
                }
                else
                {
                    try
                    {
                        if (!ReferenceEquals(owner.Companions, null)) owner.Companions.StoreCritter(c);
                    }
                    catch { }
                }
            }
            catch { }
        }

        internal static void InvokePromptGive(Critter c)
        {
            try
            {
                if (ReferenceEquals(c, null)) return;
                if (!ReferenceEquals(_mPromptGive, null)) _mPromptGive.Invoke(c, null);
            }
            catch { }
        }

        internal static void InvokePromptCompanion(Critter c)
        {
            try
            {
                if (ReferenceEquals(c, null)) return;
                if (!ReferenceEquals(_mPromptCompanion, null)) _mPromptCompanion.Invoke(c, null);
            }
            catch { }
        }
    }

    // Contexto do Tick: marca qual critter esta rodando para os redirects valerem
    // so dentro da janela do Critter.Tick (single-thread, sem aninhamento).
    [HarmonyPatch(typeof(Critter), "Tick")]
    internal static class Patch_Critter_Tick_Context
    {
        static void Prefix(Critter __instance)
        {
            try
            {
                if (ReferenceEquals(__instance, null)) return;
                bool active = false;
                try { active = PlayerRegistry.IsP2Active; } catch { active = false; }
                if (!active)
                {
                    try { P2CritterPatch.ClearTick(); } catch { }
                    return;
                }
                P2CritterPatch.SetTick(__instance);
            }
            catch { }
        }

        static void Postfix()
        {
            try { P2CritterPatch.ClearTick(); } catch { }
        }
    }

    [HarmonyPatch(typeof(PlayerController), "GetPos")]
    internal static class Patch_PlayerController_GetPos_CritterFollow
    {
        static bool Prefix(PlayerController __instance, ref Vector3 __result)
        {
            try
            {
                PlayerController follow = null;
                if (P2CritterPatch.TryGetFollowRedirect(__instance, out follow) && !ReferenceEquals(follow, null))
                {
                    try { __result = follow.GetPos(); return false; }
                    catch { return true; }
                }
            }
            catch { }
            return true;
        }
    }

    [HarmonyPatch(typeof(PlayerController), "GetSafeFollowPosition")]
    internal static class Patch_PlayerController_GetSafeFollow_CritterFollow
    {
        static bool Prefix(PlayerController __instance, ref Vector3 __result)
        {
            try
            {
                PlayerController follow = null;
                if (P2CritterPatch.TryGetFollowRedirect(__instance, out follow) && !ReferenceEquals(follow, null))
                {
                    try { __result = follow.GetSafeFollowPosition(); return false; }
                    catch { return true; }
                }
            }
            catch { }
            return true;
        }
    }

    [HarmonyPatch(typeof(PlayerController), "GetPlayerEyeTarget")]
    internal static class Patch_PlayerController_GetEyeTarget_CritterFollow
    {
        static bool Prefix(PlayerController __instance, ref Transform __result)
        {
            try
            {
                PlayerController follow = null;
                if (P2CritterPatch.TryGetFollowRedirect(__instance, out follow) && !ReferenceEquals(follow, null))
                {
                    try { __result = follow.GetPlayerEyeTarget(); return false; }
                    catch { return true; }
                }
            }
            catch { }
            return true;
        }
    }

    // Anti-duplicata de spawn: CanSpawn vanilla so olha CritterFollowers do P1.
    // Pet adestrado pelo P2 mora na lista do P2 — sem isto o spawn-point original
    // respawnaria um clone do pet do P2.
    [HarmonyPatch(typeof(OBJ_CritterSpawn), "CanSpawn")]
    internal static class Patch_OBJ_CritterSpawn_CanSpawn_P2
    {
        static bool Prefix(OBJ_CritterSpawn __instance, int i, ref bool __result)
        {
            try
            {
                if (ReferenceEquals(__instance, null)) return true;
                bool p2active = false;
                try { p2active = PlayerRegistry.IsP2Active; } catch { p2active = false; }
                if (!p2active) return true;
                PlayerController p2 = null;
                try { p2 = PlayerRegistry.P2; } catch { p2 = null; }
                if (ReferenceEquals(p2, null)) return true;
                if (ReferenceEquals(p2.CritterFollowers, null)) return true;
                if (ReferenceEquals(p2.CritterFollowers.animalCompanion, null)) return true;
                string spawnChildGUID = "";
                try { spawnChildGUID = __instance.GUID + "_SC_" + i.ToString(); } catch { return true; }
                for (int j = 0; j < p2.CritterFollowers.animalCompanion.Count; j++)
                {
                    Critter cr = null;
                    try { cr = p2.CritterFollowers.animalCompanion[j]; } catch { cr = null; }
                    if (ReferenceEquals(cr, null)) continue;
                    bool match = false;
                    try { match = cr.preEnamouredGUID == spawnChildGUID; } catch { match = false; }
                    if (match)
                    {
                        __result = false;
                        return false;
                    }
                }
            }
            catch { }
            return true;
        }
    }

    // Adestrar (dar item / cuidar): roteia ao jogador que interagiu em vez do
    // PlayerController.instance. P1 segue vanilla; P2 espelha com suas listas.
    [HarmonyPatch(typeof(Critter), "Interact")]
    internal static class Patch_Critter_Interact_P2Tamer
    {
        static bool Prefix(Critter __instance, Actor targetActor, ref bool __result)
        {
            try
            {
                if (ReferenceEquals(__instance, null)) return true;
                if (ReferenceEquals(targetActor, null)) return true;
                bool isPlayer = false;
                try { isPlayer = targetActor.type == Actor.ActorType.PLAYER; } catch { isPlayer = false; }
                if (!isPlayer) return true;
                PlayerController pc = null;
                try { pc = targetActor as PlayerController; } catch { pc = null; }
                if (ReferenceEquals(pc, null)) return true;
                if (!P2CritterPatch.IsP2(pc)) return true;
                bool cared = false;
                try { cared = __instance.CanBeCaredFor; } catch { cared = false; }
                if (cared)
                {
                    bool playing = false;
                    try { playing = __instance.IsPlayingCareForAnim(); } catch { playing = false; }
                    if (!playing)
                    {
                        P2CritterPatch.DoCareForOwner(__instance, pc);
                        try { pc.Action_CareForAnimal(); } catch { }
                        __result = true;
                        return false;
                    }
                    __result = false;
                    return false;
                }
                bool hasItem = false;
                try { hasItem = __instance.FollowItem != IngredientTypes.NONE && pc.HasItem(__instance.FollowItem); } catch { hasItem = false; }
                if (hasItem)
                {
                    P2CritterPatch.SetPendingTamer(__instance, pc);
                    P2CritterPatch.InvokePromptGive(__instance);
                    __result = true;
                    return false;
                }
                __result = false;
                return false;
            }
            catch { return true; }
        }
    }

    // Callback do popup "dar item": sem targetActor, consome o tamer pendente.
    [HarmonyPatch(typeof(Critter), "PlayerGiveFollowItem")]
    internal static class Patch_Critter_PlayerGiveFollowItem_P2Tamer
    {
        static bool Prefix(Critter __instance)
        {
            try
            {
                if (ReferenceEquals(__instance, null)) return true;
                PlayerController tamer = P2CritterPatch.ConsumePendingTamer(__instance);
                if (ReferenceEquals(tamer, null)) return true;
                if (!P2CritterPatch.IsP2(tamer)) return true;
                P2CritterPatch.GiveFollowItemAs(__instance, tamer);
                try { Debug.Log("[YonderMultiplayerMod] P2 tamed follower registered on P2 list"); } catch { }
                return false;
            }
            catch { return true; }
        }
    }

    // Companheiro (Y/journey): registra no Companions de quem interagiu.
    [HarmonyPatch(typeof(Critter), "InteractAlternative")]
    internal static class Patch_Critter_InteractAlternative_P2Owner
    {
        static bool Prefix(Critter __instance, Actor targetActor, ref bool __result)
        {
            try
            {
                if (ReferenceEquals(__instance, null)) return true;
                if (ReferenceEquals(targetActor, null)) return true;
                bool isPlayer = false;
                try { isPlayer = targetActor.type == Actor.ActorType.PLAYER; } catch { isPlayer = false; }
                if (!isPlayer) return true;
                PlayerController pc = null;
                try { pc = targetActor as PlayerController; } catch { pc = null; }
                if (ReferenceEquals(pc, null)) return true;
                if (!P2CritterPatch.IsP2(pc)) return true;
                bool domesticated = false;
                try { domesticated = __instance.bDomesticated; } catch { domesticated = false; }
                if (!domesticated)
                {
                    __result = false;
                    return false;
                }
                bool isComp = false;
                try { isComp = __instance.IsCompanion; } catch { isComp = false; }
                if (!isComp)
                {
                    P2CritterPatch.SetPendingCompanion(__instance, pc);
                    P2CritterPatch.InvokePromptCompanion(__instance);
                    __result = true;
                    return false;
                }
                P2CritterPatch.RemoveCompanionAs(__instance, pc);
                __result = true;
                return false;
            }
            catch { return true; }
        }
    }

    // Callback do popup "journey": consome o dono pendente.
    [HarmonyPatch(typeof(Critter), "AssignAsAnimalCompanion")]
    internal static class Patch_Critter_AssignAsAnimalCompanion_P2Owner
    {
        static bool Prefix(Critter __instance)
        {
            try
            {
                if (ReferenceEquals(__instance, null)) return true;
                PlayerController owner = P2CritterPatch.ConsumePendingCompanion(__instance);
                if (ReferenceEquals(owner, null)) return true;
                if (!P2CritterPatch.IsP2(owner)) return true;
                if (ReferenceEquals(owner.Companions, null)) return true;
                Critter occupant = null;
                try { occupant = owner.Companions.GetCritter(0); } catch { occupant = null; }
                if (!ReferenceEquals(occupant, null) && !ReferenceEquals(occupant, __instance))
                {
                    P2CritterPatch.RemoveCompanionAs(occupant, owner);
                }
                if (!ReferenceEquals(occupant, __instance))
                {
                    try { owner.Companions.AddCritter(__instance, 0); } catch { }
                }
                try { __instance.ActorReleaseFromMapContainer(); } catch { }
                try
                {
                    FieldInfo f = typeof(Critter).GetField("bAnimalCompanion", BindingFlags.NonPublic | BindingFlags.Instance);
                    if (!ReferenceEquals(f, null)) f.SetValue(__instance, true);
                }
                catch { }
                try { GameController.instance.Action_InGame(); } catch { }
                try { Debug.Log("[YonderMultiplayerMod] P2 companion assigned on P2 slot"); } catch { }
                return false;
            }
            catch { return true; }
        }
    }

    // Devolucao do companion: resolve de qual lista (P1 ou P2) ele esta.
    [HarmonyPatch(typeof(Critter), "RemoveAsCompanion")]
    internal static class Patch_Critter_RemoveAsCompanion_P2Owner
    {
        static bool Prefix(Critter __instance)
        {
            try
            {
                if (ReferenceEquals(__instance, null)) return true;
                PlayerController owner = P2CritterPatch.FindCompanionOwner(__instance);
                if (ReferenceEquals(owner, null)) return true;
                if (!P2CritterPatch.IsP2(owner)) return true;
                P2CritterPatch.RemoveCompanionAs(__instance, owner);
                return false;
            }
            catch { return true; }
        }
    }
}
