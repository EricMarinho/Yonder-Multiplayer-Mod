using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace YonderMultiplayerMod.Core
{
    /// <summary>
    /// Garante UMA lanterna acesa no P2 (dedupe).
    /// Vanilla: PlayerController.AnimUpdate -> UpdateLantern -> SetLantern -> UpdateLanternSubAttachment
    /// -> CreateLanternObject() instancia ToolPrefab_Lantern com suas Lights e reatribui LanternLights.
    /// O P2 clonado herda a LanternVis do P1 e depois cria a sua propria -> 2 tochas co-localizadas
    /// (F3 lista a mesma "Player Torch" 2x; census mostra LanternVis 2x): area do P2 duplamente iluminada.
    /// Este fix mantem UM holder (preferindo o referenciado por p2.LanternLights = o atual do vanilla)
    /// e destroi os orfaos. Roda oneshot pos-spawn (CoopSpawner) + postfix em CreateLanternObject (toggles futuros).
    /// P1 nunca tocado. Flag: CoopConfig.P2LightIsolationEnabled (familia light).
    /// Patched automaticamente via PatchCoordinator.EnsureAssemblyPatched (PatchAll).
    /// net35 Unity 5.6 CLR2 — sem ?. , sem interpolacao, sem LINQ.
    /// </summary>
    public static class P2LanternDedupe
    {
        internal static bool IsEnabled()
        {
            try { return CoopConfig.P2LightIsolationEnabled; } catch { return true; }
        }

        internal static bool IsP2(PlayerController pc)
        {
            try
            {
                if (ReferenceEquals(pc, null)) return false;
                try { if (P2InputGuard.IsP2Instance(pc)) return true; } catch { }
                try
                {
                    PlayerController p2 = PlayerRegistry.P2;
                    if (!ReferenceEquals(p2, null) && ReferenceEquals(pc, p2)) return true;
                }
                catch { }
            }
            catch { }
            return false;
        }

        public static void EnsureSingleLantern(PlayerController p2)
        {
            try
            {
                if (!IsEnabled()) return;
                if (ReferenceEquals(p2, null)) return;
                if (!IsP2(p2)) return;
                GameObject root = null;
                try { root = p2.gameObject; } catch { root = null; }
                if (ReferenceEquals(root, null)) return;

                Light[] lights = null;
                try { lights = root.GetComponentsInChildren<Light>(true); } catch { lights = null; }
                if (ReferenceEquals(lights, null) || lights.Length <= 1) return;

                // Agrupa por holder (ancestral "lantern" mais alto dentro do P2; senao o proprio GO da Light).
                Dictionary<int, GameObject> holders = new Dictionary<int, GameObject>();
                try
                {
                    for (int i = 0; i < lights.Length; i++)
                    {
                        try
                        {
                            Light l = lights[i];
                            if (ReferenceEquals(l, null)) continue;
                            GameObject holder = FindHolder(l.gameObject, root);
                            if (ReferenceEquals(holder, null)) continue;
                            int id = 0;
                            try { id = holder.GetInstanceID(); } catch { continue; }
                            if (!holders.ContainsKey(id)) holders.Add(id, holder);
                        }
                        catch { }
                    }
                }
                catch { }
                if (holders.Count <= 1) return;

                // Prefere o holder referenciado por LanternLights (atual do vanilla).
                GameObject keep = null;
                try
                {
                    Light[] cur = p2.LanternLights;
                    if (!ReferenceEquals(cur, null))
                    {
                        for (int i = 0; i < cur.Length && ReferenceEquals(keep, null); i++)
                        {
                            try
                            {
                                if (ReferenceEquals(cur[i], null)) continue;
                                GameObject h = FindHolder(cur[i].gameObject, root);
                                if (ReferenceEquals(h, null)) continue;
                                int hid = h.GetInstanceID();
                                if (holders.ContainsKey(hid)) keep = holders[hid];
                            }
                            catch { }
                        }
                    }
                }
                catch { keep = null; }
                if (ReferenceEquals(keep, null))
                {
                    try
                    {
                        Dictionary<int, GameObject>.Enumerator e = holders.GetEnumerator();
                        if (e.MoveNext()) keep = e.Current.Value;
                    }
                    catch { }
                }

                int destroyed = 0;
                try
                {
                    foreach (KeyValuePair<int, GameObject> kv in holders)
                    {
                        try
                        {
                            GameObject h = kv.Value;
                            if (ReferenceEquals(h, null)) continue;
                            if (!ReferenceEquals(keep, null) && ReferenceEquals(h, keep)) continue;
                            try { UnityEngine.Object.Destroy(h); destroyed++; } catch { }
                        }
                        catch { }
                    }
                }
                catch { }
                try
                {
                    if (destroyed > 0) Debug.Log(string.Format("[YonderMultiplayerMod] P2LanternDedupe holders={0} keep={1} destroyed={2}", holders.Count, ReferenceEquals(keep, null) ? "null" : keep.name, destroyed));
                }
                catch { }
            }
            catch { }
        }

        private static GameObject FindHolder(GameObject from, GameObject root)
        {
            try
            {
                if (ReferenceEquals(from, null)) return null;
                GameObject best = from;
                GameObject cur = from;
                int guard = 0;
                while (!ReferenceEquals(cur, null) && guard < 32)
                {
                    guard++;
                    try
                    {
                        string n = cur.name;
                        if (!string.IsNullOrEmpty(n))
                        {
                            string lower = n.ToLower();
                            try { if (lower.Contains("lantern")) best = cur; } catch { }
                        }
                    }
                    catch { }
                    try
                    {
                        if (ReferenceEquals(cur, root)) break;
                        Transform t = cur.transform;
                        if (ReferenceEquals(t, null)) break;
                        Transform p = t.parent;
                        if (ReferenceEquals(p, null)) break;
                        cur = p.gameObject;
                    }
                    catch { break; }
                }
                return best;
            }
            catch { return from; }
        }
    }

    // Guarda toggles futuros: P2 criou lanterna nova -> remove orfas antigas na hora.
    [HarmonyPatch(typeof(PlayerController), "CreateLanternObject")]
    internal static class Patch_PlayerController_CreateLanternObject_P2Dedupe
    {
        static void Postfix(PlayerController __instance, GameObject __result)
        {
            try
            {
                if (ReferenceEquals(__instance, null)) return;
                if (ReferenceEquals(__result, null)) return;
                if (!P2LanternDedupe.IsP2(__instance)) return;
                try { P2LanternDedupe.EnsureSingleLantern(__instance); } catch { }
            }
            catch { }
        }
    }
}

