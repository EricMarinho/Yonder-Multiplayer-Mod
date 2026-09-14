using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
#pragma warning disable 0618

namespace YonderMultiplayerMod.Core
{
    /// <summary>
    /// Fix chuva só no P1: WeatherController.EnviroFX spawna particulas só em CameraController.instance.GetActiveCameraObject() (P1).
    /// Clona particulas para P2 camera (SplitScreen.GetP2CameraTransform) e replica emissão/posição por tick.
    /// Net35 Unity 5.6 — sem ?. , sem interpolacao, sem LINQ.
    /// </summary>
    public static class P2WeatherFix
    {
        private static bool _cacheInited = false;
        private static FieldInfo f_psys_GO = null;
        private static FieldInfo f_psys_ambient = null;
        private static FieldInfo f_emissionRates = null;
        private static FieldInfo f_currentCurvedIntensity = null;
        private static FieldInfo f_currentLinearIntensity = null;
        private static FieldInfo f_bActive = null;
        private static FieldInfo f_weatherBodyRef = null;
        private static FieldInfo f_particleCameraOffset = null;

        private static readonly Dictionary<object, P2Data> s_map = new Dictionary<object, P2Data>();
        private static readonly object s_lock = new object();

        private class P2Data
        {
            public GameObject go = null;
            public ParticleSystem[] psys = null;
            public float[] rates = null;
        }

        internal static bool IsEnabled()
        {
            try { return CoopConfig.P2WeatherFixEnabled; } catch { return true; }
        }

        internal static void EnsureCache()
        {
            try
            {
                if (_cacheInited) return;
                Type t = null;
                try { t = typeof(WeatherController.EnviroFX); } catch { t = null; }
                if (ReferenceEquals(t, null))
                {
                    try { t = Type.GetType("WeatherController+EnviroFX, Assembly-CSharp"); } catch { t = null; }
                }
                if (ReferenceEquals(t, null)) { _cacheInited = true; return; }
                try { f_psys_GO = t.GetField("psys_GO", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance); } catch { f_psys_GO = null; }
                try { f_psys_ambient = t.GetField("psys_ambient", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance); } catch { f_psys_ambient = null; }
                try { f_emissionRates = t.GetField("emissionRates", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance); } catch { f_emissionRates = null; }
                try { f_currentCurvedIntensity = t.GetField("currentCurvedIntensity", BindingFlags.NonPublic | BindingFlags.Instance); } catch { f_currentCurvedIntensity = null; }
                try { f_currentLinearIntensity = t.GetField("currentLinearIntensity", BindingFlags.NonPublic | BindingFlags.Instance); } catch { f_currentLinearIntensity = null; }
                try { f_bActive = t.GetField("bActive", BindingFlags.NonPublic | BindingFlags.Instance); } catch { f_bActive = null; }
                try { f_weatherBodyRef = t.GetField("weatherBodyRef", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance); } catch { f_weatherBodyRef = null; }
                Type wbType = null;
                try { wbType = typeof(WeatherEventBody); } catch { wbType = null; }
                if (ReferenceEquals(wbType, null)) try { wbType = Type.GetType("WeatherEventBody, Assembly-CSharp"); } catch { }
                if (!ReferenceEquals(wbType, null))
                {
                    try { f_particleCameraOffset = wbType.GetField("particleCameraOffset", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance); } catch { f_particleCameraOffset = null; }
                }
                _cacheInited = true;
            }
            catch { _cacheInited = true; }
        }

        private static bool ShouldMirror()
        {
            try
            {
                if (!IsEnabled()) return false;
                bool active = false;
                try { active = PlayerRegistry.IsP2Active; } catch { active = false; }
                if (!active) return false;
                try { if (SplitScreen.IsCinematicNow()) return false; } catch { }
                return true;
            }
            catch { return false; }
        }

        private static Transform GetP2Transform()
        {
            try
            {
                Transform t = null;
                try { t = SplitScreen.GetP2CameraTransform(); } catch { t = null; }
                if (!ReferenceEquals(t, null)) return t;
                Camera c = null;
                try { c = SplitScreen.GetP2Camera(); } catch { c = null; }
                if (!ReferenceEquals(c, null) && !ReferenceEquals(c.transform, null)) return c.transform;
            }
            catch { }
            return null;
        }

        private static Vector3 GetParticleOffset(object envInstance)
        {
            try
            {
                EnsureCache();
                object wb = null;
                try { if (!ReferenceEquals(f_weatherBodyRef, null)) wb = f_weatherBodyRef.GetValue(envInstance); } catch { wb = null; }
                if (ReferenceEquals(wb, null)) return new Vector3(0f, 10f, 8f);
                // try direct cast
                try
                {
                    WeatherEventBody wbb = wb as WeatherEventBody;
                    if (!ReferenceEquals(wbb, null)) return wbb.particleCameraOffset;
                }
                catch { }
                try
                {
                    if (!ReferenceEquals(f_particleCameraOffset, null))
                    {
                        object v = f_particleCameraOffset.GetValue(wb);
                        if (v is Vector3) return (Vector3)v;
                    }
                }
                catch { }
            }
            catch { }
            return new Vector3(0f, 10f, 8f);
        }

        private static void CloneForInstance(object envInstance)
        {
            try
            {
                if (ReferenceEquals(envInstance, null)) return;
                EnsureCache();
                lock (s_lock)
                {
                    if (s_map.ContainsKey(envInstance)) return;
                }
                GameObject srcGO = null;
                try { if (!ReferenceEquals(f_psys_GO, null)) srcGO = f_psys_GO.GetValue(envInstance) as GameObject; } catch { srcGO = null; }
                if (ReferenceEquals(srcGO, null)) return;
                GameObject clone = null;
                try { clone = UnityEngine.Object.Instantiate<GameObject>(srcGO); } catch { clone = null; }
                if (ReferenceEquals(clone, null)) return;
                try { clone.name = srcGO.name + "_P2"; } catch { }
                // ensure same layer as src
                try { clone.layer = srcGO.layer; } catch { }
                // also set all children layers
                try
                {
                    Transform[] all = clone.GetComponentsInChildren<Transform>(true);
                    if (!ReferenceEquals(all, null))
                    {
                        for (int i = 0; i < all.Length; i++)
                        {
                            try { if (!ReferenceEquals(all[i], null)) all[i].gameObject.layer = srcGO.layer; } catch { }
                        }
                    }
                }
                catch { }
                // posiciona clone inicial no P2 se já ativo, evita 1 frame em P1
                try
                {
                    Transform p2TrInit = GetP2Transform();
                    if (!ReferenceEquals(p2TrInit, null))
                    {
                        Vector3 offInit = GetParticleOffset(envInstance);
                        try { clone.transform.position = p2TrInit.position + p2TrInit.rotation * offInit; } catch { }
                    }
                }
                catch { }
                ParticleSystem[] psysP2 = null;
                try { psysP2 = clone.GetComponentsInChildren<ParticleSystem>(true); } catch { psysP2 = null; }
                float[] ratesP2 = null;
                try
                {
                    object oRates = null;
                    if (!ReferenceEquals(f_emissionRates, null)) oRates = f_emissionRates.GetValue(envInstance);
                    float[] srcRates = oRates as float[];
                    ParticleSystem[] srcPsys = null;
                    try { if (!ReferenceEquals(f_psys_ambient, null)) srcPsys = f_psys_ambient.GetValue(envInstance) as ParticleSystem[]; } catch { srcPsys = null; }
                    if (!ReferenceEquals(srcRates, null) && !ReferenceEquals(psysP2, null))
                    {
                        ratesP2 = new float[psysP2.Length];
                        for (int i = 0; i < psysP2.Length; i++)
                        {
                            float r = 0f;
                            try
                            {
                                if (i < srcRates.Length) r = srcRates[i];
                                else if (!ReferenceEquals(srcPsys, null) && i < srcPsys.Length && !ReferenceEquals(srcPsys[i], null))
                                {
                                    try { r = srcPsys[i].emission.rateOverTime.constant; } catch { r = 0f; }
                                }
                            }
                            catch { r = 0f; }
                            ratesP2[i] = r;
                        }
                    }
                    else if (!ReferenceEquals(psysP2, null))
                    {
                        ratesP2 = new float[psysP2.Length];
                        for (int i = 0; i < psysP2.Length; i++)
                        {
                            try { ratesP2[i] = psysP2[i].emission.rateOverTime.constant; } catch { ratesP2[i] = 0f; }
                        }
                    }
                }
                catch { ratesP2 = null; }
                // Stop initially igual vanilla (ctor stops), Activate vai Play
                try
                {
                    if (!ReferenceEquals(psysP2, null))
                    {
                        for (int i = 0; i < psysP2.Length; i++)
                        {
                            try { if (!ReferenceEquals(psysP2[i], null)) psysP2[i].Stop(false); } catch { }
                        }
                    }
                }
                catch { }
                // Play se bActive true (vanilla ctor chama Activate)
                try
                {
                    bool bActive = true;
                    try { if (!ReferenceEquals(f_bActive, null)) bActive = (bool)f_bActive.GetValue(envInstance); } catch { bActive = true; }
                    if (bActive && !ReferenceEquals(psysP2, null))
                    {
                        for (int i = 0; i < psysP2.Length; i++)
                        {
                            try { if (!ReferenceEquals(psysP2[i], null)) psysP2[i].Play(false); } catch { }
                        }
                    }
                }
                catch { }
                P2Data data = new P2Data();
                data.go = clone;
                data.psys = psysP2;
                data.rates = ratesP2;
                lock (s_lock)
                {
                    try { if (!s_map.ContainsKey(envInstance)) s_map.Add(envInstance, data); } catch { }
                }
                try { Debug.Log(string.Format("[YonderMultiplayerMod] P2WeatherFix cloned EnviroFX {0} -> {1} psys={2}", envInstance.GetHashCode(), clone.GetInstanceID(), psysP2 != null ? psysP2.Length.ToString() : "null")); } catch { }
            }
            catch { }
        }

        private static void DestroyForInstance(object envInstance)
        {
            try
            {
                if (ReferenceEquals(envInstance, null)) return;
                P2Data data = null;
                lock (s_lock)
                {
                    try { if (s_map.ContainsKey(envInstance)) { data = s_map[envInstance]; s_map.Remove(envInstance); } } catch { data = null; }
                }
                if (ReferenceEquals(data, null)) return;
                try
                {
                    if (!ReferenceEquals(data.go, null)) UnityEngine.Object.Destroy(data.go);
                }
                catch { }
                data.go = null;
                data.psys = null;
                data.rates = null;
            }
            catch { }
        }

        private static void UpdateP2ForInstance(object envInstance)
        {
            try
            {
                if (ReferenceEquals(envInstance, null)) return;
                P2Data data = null;
                lock (s_lock)
                {
                    try { if (s_map.ContainsKey(envInstance)) data = s_map[envInstance]; } catch { data = null; }
                }
                if (ReferenceEquals(data, null) || ReferenceEquals(data.go, null) || ReferenceEquals(data.psys, null)) return;
                if (!ShouldMirror())
                {
                    // hide emission (rate 0) and optionally disable renderer
                    try
                    {
                        for (int i = 0; i < data.psys.Length; i++)
                        {
                            try
                            {
                                if (ReferenceEquals(data.psys[i], null)) continue;
                                // set rate 0 to hide
                                ParticleSystem ps = data.psys[i];
                                try
                                {
                                    ParticleSystem.EmissionModule em = ps.emission;
                                    try { em.rateOverTime = 0f; } catch { try { em.rate = 0f; } catch { } }
                                }
                                catch { }
                            }
                            catch { }
                        }
                    }
                    catch { }
                    return;
                }
                Transform p2Tr = GetP2Transform();
                if (ReferenceEquals(p2Tr, null)) return;
                Vector3 offset = GetParticleOffset(envInstance);
                Vector3 pos = p2Tr.position + p2Tr.rotation * offset;
                try { data.go.transform.position = pos; } catch { }
                // also match rotation? vanilla just positions, not rotates
                float curved = 0f;
                try { if (!ReferenceEquals(f_currentCurvedIntensity, null)) curved = (float)f_currentCurvedIntensity.GetValue(envInstance); } catch { curved = 0f; }
                float windMag = 0f;
                try
                {
                    if (!ReferenceEquals(WeatherController.instance, null))
                    {
                        Vector3 w = WeatherController.instance.GetWindForceXYZ();
                        windMag = w.magnitude;
                    }
                }
                catch { windMag = 1f; }
                float amb = 1f;
                try { if (!ReferenceEquals(WeatherController.instance, null)) amb = WeatherController.instance.AmbientEmissionValue(); } catch { amb = 1f; }
                float factor = Mathf.Clamp01(windMag * curved * amb);
                for (int i = 0; i < data.psys.Length; i++)
                {
                    try
                    {
                        if (ReferenceEquals(data.psys[i], null)) continue;
                        float baseRate = 0f;
                        try { if (!ReferenceEquals(data.rates, null) && i < data.rates.Length) baseRate = data.rates[i]; } catch { baseRate = 0f; }
                        float rate = baseRate * factor;
                        ParticleSystem ps = data.psys[i];
                        ParticleSystem.EmissionModule em = ps.emission;
                        try { em.rateOverTime = rate; } catch { try { em.rate = rate; } catch { } }
                    }
                    catch { }
                }
            }
            catch { }
        }

        private static void SyncPlayState(object envInstance, bool play)
        {
            try
            {
                P2Data data = null;
                lock (s_lock) { try { if (s_map.ContainsKey(envInstance)) data = s_map[envInstance]; } catch { } }
                if (ReferenceEquals(data, null) || ReferenceEquals(data.psys, null)) return;
                for (int i = 0; i < data.psys.Length; i++)
                {
                    try
                    {
                        ParticleSystem ps = data.psys[i];
                        if (ReferenceEquals(ps, null)) continue;
                        if (play) ps.Play(false);
                        else ps.Stop(false);
                    }
                    catch { }
                }
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(WeatherController.EnviroFX), MethodType.Constructor, new Type[] { typeof(BiomeType), typeof(WeatherEventType) })]
    internal static class Patch_EnviroFX_Ctor
    {
        static void Postfix(WeatherController.EnviroFX __instance, BiomeType biomeType, WeatherEventType eventType)
        {
            try
            {
                P2WeatherFix.EnsureCache();
                if (!P2WeatherFix.IsEnabled()) return;
                // Só clona se prefab existe (psys_GO != null)
                FieldInfo f = null;
                try { f = typeof(WeatherController.EnviroFX).GetField("psys_GO", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance); } catch { f = null; }
                GameObject go = null;
                try { if (!ReferenceEquals(f, null)) go = f.GetValue(__instance) as GameObject; } catch { go = null; }
                if (ReferenceEquals(go, null)) return;
                // Defer clone creation? faz agora
                MethodInfo mi = typeof(P2WeatherFix).GetMethod("CloneForInstance", BindingFlags.NonPublic | BindingFlags.Static);
                if (!ReferenceEquals(mi, null)) mi.Invoke(null, new object[] { __instance });
                else
                {
                    // fallback direto via reflection internal
                    try
                    {
                        Type t = typeof(P2WeatherFix);
                        MethodInfo m = t.GetMethod("CloneForInstance", BindingFlags.NonPublic | BindingFlags.Static);
                        if (!ReferenceEquals(m, null)) m.Invoke(null, new object[] { __instance });
                    }
                    catch { }
                }
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(WeatherController.EnviroFX), "Tick")]
    internal static class Patch_EnviroFX_Tick
    {
        static void Postfix(WeatherController.EnviroFX __instance, bool bForceReset)
        {
            try
            {
                // Se mapa vazio, garante clone existe (caso tenha sido criado antes de split)
                try
                {
                    FieldInfo f = typeof(WeatherController.EnviroFX).GetField("psys_GO", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    GameObject go = null;
                    try { if (!ReferenceEquals(f, null)) go = f.GetValue(__instance) as GameObject; } catch { }
                    if (!ReferenceEquals(go, null))
                    {
                        bool has = false;
                        try
                        {
                            FieldInfo fm = typeof(P2WeatherFix).GetField("s_map", BindingFlags.NonPublic | BindingFlags.Static);
                            if (!ReferenceEquals(fm, null))
                            {
                                object mapObj = fm.GetValue(null);
                                System.Collections.IDictionary dict = mapObj as System.Collections.IDictionary;
                                if (!ReferenceEquals(dict, null)) has = dict.Contains(__instance);
                            }
                        }
                        catch { has = false; }
                        if (!has)
                        {
                            MethodInfo mi = typeof(P2WeatherFix).GetMethod("CloneForInstance", BindingFlags.NonPublic | BindingFlags.Static);
                            if (!ReferenceEquals(mi, null)) mi.Invoke(null, new object[] { __instance });
                        }
                    }
                }
                catch { }
                MethodInfo upd = typeof(P2WeatherFix).GetMethod("UpdateP2ForInstance", BindingFlags.NonPublic | BindingFlags.Static);
                if (!ReferenceEquals(upd, null)) upd.Invoke(null, new object[] { __instance });
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(WeatherController.EnviroFX), "Destroy")]
    internal static class Patch_EnviroFX_Destroy
    {
        static void Prefix(WeatherController.EnviroFX __instance)
        {
            try
            {
                MethodInfo mi = typeof(P2WeatherFix).GetMethod("DestroyForInstance", BindingFlags.NonPublic | BindingFlags.Static);
                if (!ReferenceEquals(mi, null)) mi.Invoke(null, new object[] { __instance });
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(WeatherController.EnviroFX), "Activate")]
    internal static class Patch_EnviroFX_Activate
    {
        static void Postfix(WeatherController.EnviroFX __instance)
        {
            try
            {
                MethodInfo mi = typeof(P2WeatherFix).GetMethod("SyncPlayState", BindingFlags.NonPublic | BindingFlags.Static);
                if (!ReferenceEquals(mi, null)) mi.Invoke(null, new object[] { __instance, true });
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(WeatherController.EnviroFX), "Deactivate")]
    internal static class Patch_EnviroFX_Deactivate
    {
        static void Postfix(WeatherController.EnviroFX __instance)
        {
            // não para imediatamente — Deactivate só marca bActive false, Tick lida com fade. Mas garante não ficar órfão se intensidade cair rápido
            try { } catch { }
        }
    }
}
