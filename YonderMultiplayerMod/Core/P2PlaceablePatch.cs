using System;
using System.Reflection;
using UnityEngine;
using HarmonyLib;

namespace YonderMultiplayerMod.Core
{
    /// <summary>
    /// Placing trap and fireworks always on P1 even when pressed on P2.
    /// Vanilla OBJ_TrapBase.PlaceTrapActor() and OBJ_Fireworks.Spawn(IngredientTypes)
    /// use PlayerController.instance.GetPos()/GetForward()/GetRot() for raycast origin
    /// and PlayerController.instance.RemoveItem for shared inventory.
    /// CoopPlayer drives P2 via _p2.UseSelecedTool() (this=P2) but static placement still reads singleton P1.
    /// Fix: set interaction context for UseSelecedTool (GetEffective) and replicate
    /// placement using effective player position when P2 is effective.
    /// Shared inventory: removal delegated to P1 when effective is P2.
    /// net35 Unity 5.6 CLR2 — try/catch + ReferenceEquals everywhere.
    /// </summary>
    public static class P2PlaceablePatch
    {
        private static bool _patched = false;
        private static readonly object _lock = new object();

        public static void EnsurePatched()
        {
            try
            {
                lock (_lock)
                {
                    if (_patched) return;
                    try
                    {
                        Harmony harmony = new Harmony("com.seuusuario.yondermultiplayer.p2placeable");
                        try { PatchCoordinator.EnsureAssemblyPatched(harmony); } catch { try { PatchCoordinator.EnsureAssemblyPatched(harmony); } catch { } }
                        _patched = true;
                        try { Debug.Log("[YonderMultiplayerMod] P2PlaceablePatch Harmony patches applied"); } catch { }
                    }
                    catch (Exception ex)
                    {
                        try { Debug.Log(string.Format("[YonderMultiplayerMod] P2PlaceablePatch patch skipped: {0}: {1}", ex.GetType().Name, ex.Message)); } catch { }
                    }
                }
            }
            catch { }
        }
    }

    internal static class P2PlaceableHelper
    {
        internal static PlayerController GetEffective()
        {
            try { return P2ToolRequirementHelper.GetEffective(); } catch { try { return PlayerRegistry.P1; } catch { return null; } }
        }

        internal static bool ShouldUseEffective()
        {
            try
            {
                bool isSplit = false;
                try { isSplit = PlayerRegistry.IsP2Active && !SplitScreen.IsCinematicNow(); } catch { isSplit = false; }
                if (!isSplit) return false;
                PlayerController pc = null;
                try { pc = GetEffective(); } catch { pc = null; }
                if (ReferenceEquals(pc, null)) return false;
                PlayerController p1 = null;
                try { p1 = PlayerRegistry.P1; } catch { p1 = null; }
                if (ReferenceEquals(p1, null)) return false;
                if (ReferenceEquals(pc, p1)) return false;
                bool isP2 = false;
                try { isP2 = P2InputGuard.IsP2Instance(pc); } catch { isP2 = false; }
                if (!isP2)
                {
                    try
                    {
                        PlayerController p2 = null;
                        try { p2 = PlayerRegistry.P2; } catch { p2 = null; }
                        if (!ReferenceEquals(p2, null) && ReferenceEquals(pc, p2)) isP2 = true;
                    }
                    catch { }
                }
                return isP2;
            }
            catch { return false; }
        }
    }

    // Ensure UseSelecedTool sets context so GetEffective returns __instance when P2 drives tool use
    [HarmonyPatch(typeof(PlayerController), "UseSelecedTool")]
    internal static class Patch_PlayerController_UseSelecedTool_Context
    {
        static void Prefix(PlayerController __instance)
        {
            try { P2WorldIconManager.SetCurrentInteractionPlayer(__instance); } catch { }
        }
        static void Postfix()
        {
            try { P2WorldIconManager.SetCurrentInteractionPlayer(null); } catch { }
        }
    }

    [HarmonyPatch(typeof(OBJ_TrapBase), "PlaceTrapActor", new Type[] { })]
    internal static class Patch_OBJTrapBase_PlaceTrapActor_Effective
    {
        static bool Prefix(ref Actor __result)
        {
            try
            {
                if (!P2PlaceableHelper.ShouldUseEffective()) return true;
                PlayerController pc = null;
                try { pc = P2PlaceableHelper.GetEffective(); } catch { pc = null; }
                if (ReferenceEquals(pc, null)) return true;
                if (ReferenceEquals(pc.transform, null)) return true;

                int maskIn = 0;
                int mask = 0;
                try
                {
                    maskIn = LayerHelper.CreateBitmask(StringLibrary.Layer_Player, StringLibrary.Layer_NPC, StringLibrary.Layer_Water, StringLibrary.Layer_TriggerVolume);
                    maskIn = LayerHelper.InvertBitmask(maskIn);
                    mask = LayerHelper.CreateBitmask(StringLibrary.Layer_HarvestItem);
                }
                catch { return true; }

                Vector3 origin = Vector3.zero;
                try { origin = pc.GetPos() + pc.GetForward() * 0.75f + Vector3.up * 0.5f; } catch { try { origin = pc.transform.position + pc.transform.forward * 0.75f + Vector3.up * 0.5f; } catch { return true; } }

                Actor actor = null;
                RaycastHit hitInfo;
                bool hit = false;
                try { hit = Physics.Raycast(origin, Vector3.down, out hitInfo, 1f, maskIn); } catch { hit = false; hitInfo = new RaycastHit(); }
                if (hit)
                {
                    bool valid = false;
                    try
                    {
                        bool isHarvest = false;
                        try { isHarvest = LayerHelper.IsInLayerMask(hitInfo.transform.gameObject, mask); } catch { isHarvest = false; }
                        float dot = 0f;
                        try { dot = Vector3.Dot(hitInfo.normal, Vector3.up); } catch { dot = 0f; }
                        bool blocked = false;
                        try { blocked = Physics.CheckSphere(hitInfo.point + hitInfo.normal * 0.05f + Vector3.up * 0.4f, 0.4f, maskIn); } catch { blocked = false; }
                        if (!isHarvest && dot > 0.25f && !blocked) valid = true;
                    }
                    catch { valid = false; }
                    if (valid)
                    {
                        Vector3 point = Vector3.zero;
                        Quaternion rot = Quaternion.identity;
                        try { point = hitInfo.point; } catch { point = Vector3.zero; }
                        try { rot = Quaternion.FromToRotation(Vector3.up, hitInfo.normal); } catch { rot = Quaternion.identity; }
                        float y = 0f;
                        try { y = pc.GetRot().eulerAngles.y; } catch { try { y = pc.transform.rotation.eulerAngles.y; } catch { y = 0f; } }
                        try { rot *= Quaternion.Euler(0f, y, 0f); } catch { }
                        try { actor = OBJ_TrapBase.PlaceTrapActor(point, rot); } catch { actor = null; }
                        if (!ReferenceEquals(actor, null))
                        {
                            OBJ_TrapBase component = null;
                            try { component = actor.GetComponent<OBJ_TrapBase>(); } catch { component = null; }
                            if (!ReferenceEquals(component, null))
                            {
                                double gameTime = 0;
                                try { gameTime = TimeController.instance.GetGameTime(); } catch { gameTime = 0; }
                                string text = "";
                                try { text = BitConverter.ToString(BitConverter.GetBytes(gameTime)); } catch { text = ""; }
                                try { actor.GUID += text; } catch { }
                                try { actor.ActorAwake(); } catch { }
                                try { actor.ActorStart(); } catch { }
                                try
                                {
                                    var traps = Singleton<PlacedTraps>.instance;
                                    if (!ReferenceEquals(traps, null))
                                    {
                                        try { traps.AddTrap(component.GetComponent<OBJ_TrapBase>()); } catch { }
                                    }
                                }
                                catch { }
                                // shared inventory: remove from P1 when effective is P2
                                try
                                {
                                    PlayerController p1 = null;
                                    try { p1 = PlayerRegistry.P1; } catch { p1 = null; }
                                    PlayerController remover = pc;
                                    try
                                    {
                                        if (!ReferenceEquals(p1, null) && P2InputGuard.IsP2Instance(pc))
                                        {
                                            remover = p1;
                                        }
                                    }
                                    catch { remover = pc; }
                                    try { remover.RemoveItem(component.thisItemType); } catch { try { pc.RemoveItem(component.thisItemType); } catch { } }
                                    try { P2ToolSync.MirrorTools(); } catch { }
                                }
                                catch { }
                                try { SoundController.instance.PlayGlobalSoundEffect(SoundController.Sounds.Tool_TrapOpen); } catch { }
                                try { GlobalFlagsController.instance.SetGlobalFlag(FlagLibrary.GoTrapping, bstate: true); } catch { }
                                try { Debug.Log(string.Format("[YonderMultiplayerMod] P2 trap placed at {0} by {1}", point, pc.gameObject.name)); } catch { }
                            }
                        }
                    }
                }
                __result = actor;
                return false;
            }
            catch { return true; }
        }
    }

    [HarmonyPatch(typeof(OBJ_Fireworks), "Spawn", new Type[] { typeof(IngredientTypes) })]
    internal static class Patch_OBJFireworks_Spawn_Effective
    {
        static bool Prefix(IngredientTypes fireworkType, ref Actor __result)
        {
            try
            {
                if (!P2PlaceableHelper.ShouldUseEffective()) return true;
                PlayerController pc = null;
                try { pc = P2PlaceableHelper.GetEffective(); } catch { pc = null; }
                if (ReferenceEquals(pc, null)) return true;
                if (ReferenceEquals(pc.transform, null)) return true;

                int maskIn = 0;
                int mask = 0;
                try
                {
                    maskIn = LayerHelper.CreateBitmask(StringLibrary.Layer_Player, StringLibrary.Layer_NPC, StringLibrary.Layer_Water, StringLibrary.Layer_TriggerVolume);
                    maskIn = LayerHelper.InvertBitmask(maskIn);
                    mask = LayerHelper.CreateBitmask(StringLibrary.Layer_HarvestItem);
                }
                catch { return true; }

                Vector3 origin = Vector3.zero;
                try { origin = pc.GetPos() + pc.GetForward() * 0.75f + Vector3.up * 0.5f; } catch { try { origin = pc.transform.position + pc.transform.forward * 0.75f + Vector3.up * 0.5f; } catch { return true; } }

                OBJ_Fireworks found = null;
                RaycastHit hitInfo;
                bool hit = false;
                try { hit = Physics.Raycast(origin, Vector3.down, out hitInfo, 1f, maskIn); } catch { hit = false; hitInfo = new RaycastHit(); }
                if (hit)
                {
                    bool valid = false;
                    try
                    {
                        bool isHarvest = false;
                        try { isHarvest = LayerHelper.IsInLayerMask(hitInfo.transform.gameObject, mask); } catch { isHarvest = false; }
                        float dot = 0f;
                        try { dot = Vector3.Dot(hitInfo.normal, Vector3.up); } catch { dot = 0f; }
                        bool blocked = false;
                        try { blocked = Physics.CheckSphere(hitInfo.point + hitInfo.normal * 0.05f + Vector3.up * 0.4f, 0.4f, maskIn); } catch { blocked = false; }
                        if (!isHarvest && dot > 0.25f && !blocked) valid = true;
                    }
                    catch { valid = false; }
                    if (valid)
                    {
                        Vector3 point = Vector3.zero;
                        Quaternion rot = Quaternion.identity;
                        try { point = hitInfo.point; } catch { point = Vector3.zero; }
                        try { rot = Quaternion.FromToRotation(Vector3.up, hitInfo.normal); } catch { rot = Quaternion.identity; }
                        float y = 0f;
                        try { y = pc.GetRot().eulerAngles.y; } catch { try { y = pc.transform.rotation.eulerAngles.y; } catch { y = 0f; } }
                        try { rot *= Quaternion.Euler(0f, y, 0f); } catch { }
                        try { found = OBJ_Fireworks.SpawnAt(point, rot, fireworkType); } catch { found = null; }
                        if (!ReferenceEquals(found, null))
                        {
                            try
                            {
                                PlayerController p1 = null;
                                try { p1 = PlayerRegistry.P1; } catch { p1 = null; }
                                PlayerController remover = pc;
                                try
                                {
                                    if (!ReferenceEquals(p1, null) && P2InputGuard.IsP2Instance(pc))
                                    {
                                        remover = p1;
                                    }
                                }
                                catch { remover = pc; }
                                try { remover.RemoveItem(fireworkType); } catch { try { pc.RemoveItem(fireworkType); } catch { } }
                                try { P2ToolSync.MirrorTools(); } catch { }
                            }
                            catch { }
                            try { Debug.Log(string.Format("[YonderMultiplayerMod] P2 firework {0} placed at {1} by {2}", fireworkType, point, pc.gameObject.name)); } catch { }
                        }
                    }
                }
                __result = found;
                return false;
            }
            catch { return true; }
        }
    }
}
