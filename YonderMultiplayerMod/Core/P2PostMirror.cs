using System;
using System.Reflection;
using UnityEngine;
using HarmonyLib;

namespace YonderMultiplayerMod.Core
{
    /// <summary>
    /// Espelha settings baratos da p1cam -> p2cam e desabilita caros (PP_JDoF) mantendo bottom sem rosa/preto.
    /// Nunca copia HBAO/PP_PostLighting/GIProxy CommandBuffers salvo flag P2PostMirrorHBAO=true. Se shader unsupported, deixa disabled.
    /// Loga 1x nomes dos Components na p1cam/p2cam + comparativo das duas cameras. net35 Unity 5.6 CLR2 — sem interpolacao string, sem null-conditional, sem delegates genericos/LINQ.
    /// </summary>
    public static class P2PostMirror
    {
        private static bool _logged;
        private static readonly object _lock = new object();

        public static void Mirror(Camera p1cam, Camera p2cam, GameObject p2go)
        {
            try
            {
                if (ReferenceEquals(p1cam, null) || ReferenceEquals(p2cam, null)) return;

                bool cheap = true;
                bool allowHBAO = false;
                try { cheap = CoopConfig.P2PostMirrorCheap; } catch { cheap = true; }
                try { allowHBAO = CoopConfig.P2PostMirrorHBAO; } catch { allowHBAO = false; }

                bool shouldLog = false;
                try
                {
                    lock (_lock)
                    {
                        if (!_logged) { shouldLog = true; _logged = true; }
                    }
                }
                catch { shouldLog = !_logged; _logged = true; }

                if (shouldLog)
                {
                    try { LogComparisonInternal(p1cam, p2cam, p2go); } catch { }
                }

                if (!cheap) return;

                // copiar 1:1 seguro: cullingMask, clearFlags, bg, fov, near/far, ortho/size, renderingPath, hdr, MSAA, occlusion, depthTextureMode, layer; targetTexture=null nos dois
                try { p2cam.cullingMask = p1cam.cullingMask; } catch { }
                try { p2cam.clearFlags = p1cam.clearFlags; } catch { }
                try { p2cam.backgroundColor = p1cam.backgroundColor; } catch { }
                try { p2cam.fieldOfView = p1cam.fieldOfView; } catch { }
                try { p2cam.nearClipPlane = p1cam.nearClipPlane; } catch { }
                try { p2cam.farClipPlane = p1cam.farClipPlane; } catch { }
                try { p2cam.orthographic = p1cam.orthographic; } catch { }
                try
                {
                    if (p1cam.orthographic) p2cam.orthographicSize = p1cam.orthographicSize;
                    else
                    {
                        // mesmo quando nao ortho, manter size igual para paridade se P1 mudar depois
                        try { p2cam.orthographicSize = p1cam.orthographicSize; } catch { }
                    }
                }
                catch { }
                try { p2cam.renderingPath = p1cam.renderingPath; } catch { }
                try { p2cam.useOcclusionCulling = p1cam.useOcclusionCulling; } catch { }
                try { p2cam.depthTextureMode = p1cam.depthTextureMode; } catch { }
                // HDR - Unity 5.6 Camera.hdr
                try { p2cam.hdr = p1cam.hdr; } catch { }
                try
                {
                    PropertyInfo h1 = p1cam.GetType().GetProperty("allowHDR");
                    PropertyInfo h2 = p2cam.GetType().GetProperty("allowHDR");
                    if (!ReferenceEquals(h1, null) && !ReferenceEquals(h2, null))
                    {
                        object v = h1.GetValue(p1cam, null);
                        h2.SetValue(p2cam, v, null);
                    }
                }
                catch { }
                try { p2cam.allowMSAA = p1cam.allowMSAA; } catch { }
                try
                {
                    FieldInfo f = p1cam.GetType().GetField("allowMSAA");
                    if (!ReferenceEquals(f, null))
                    {
                        object v = f.GetValue(p1cam);
                        f.SetValue(p2cam, v);
                    }
                }
                catch { }
                // layer
                try
                {
                    int lyr = 0;
                    try { lyr = p1cam.gameObject.layer; } catch { lyr = 0; }
                    try { if (!ReferenceEquals(p2go, null)) p2go.layer = lyr; } catch { }
                    try { p2cam.gameObject.layer = lyr; } catch { }
                }
                catch { }
                // targetTexture=null nos dois
                try { p1cam.targetTexture = null; } catch { }
                try { p2cam.targetTexture = null; } catch { }

                // NUNCA copiar HBAO/GIProxy CommandBuffers salvo flag P2PostMirrorHBAO=true — manter RemoveAllCommandBuffers default
                // Bloom/Fog path: limpa CBs antes de clonar bloom/fog quando P2FullBloomFog=true, mas mantem GlobalUI suprimindo DrawWithCB (UI continua via Global depth10)
                bool fullBloomFog = true;
                try { fullBloomFog = CoopConfig.P2FullBloomFog; } catch { fullBloomFog = true; }

                if (fullBloomFog)
                {
                    // limpa antes de clonar — evita stale, depois re-adiciona fog CB via Start()
                    try { p2cam.RemoveAllCommandBuffers(); } catch { }
                    try
                    {
                        MethodInfo rm = p2cam.GetType().GetMethod("RemoveAllCommandBuffers", BindingFlags.Public | BindingFlags.Instance);
                        if (!ReferenceEquals(rm, null)) rm.Invoke(p2cam, null);
                    }
                    catch { }

                    // bloom/fog clones — HBAO permanece off, GI nao clonado (singleton screen-size RT)
                    try { ClonePPJDoF(p1cam, p2cam, p2go); } catch (Exception ex) { try { Debug.Log(string.Format("[YonderMultiplayerMod] ClonePPJDoF falhou {0}:{1}", ex.GetType().Name, ex.Message)); } catch { } }
                    try { ClonePPPostLighting(p1cam, p2cam, p2go); } catch (Exception ex) { try { Debug.Log(string.Format("[YonderMultiplayerMod] ClonePPPostLighting falhou {0}:{1}", ex.GetType().Name, ex.Message)); } catch { } }

                    if (!allowHBAO) { try { DisableHBAOOnP2(p2cam, p2go); } catch { } }

                    try { EnsureDepthMode(p2cam, p2go); } catch { }
                    try { Debug.Log("[YonderMultiplayerMod] P2PostMirror applied bloom+fog HBAO=" + allowHBAO.ToString()); } catch { }
                    try { LogComparisonInternal(p1cam, p2cam, p2go); } catch { }
                }
                else
                {
                    if (!allowHBAO)
                    {
                        try { p2cam.RemoveAllCommandBuffers(); } catch { }
                        try
                        {
                            MethodInfo rm = p2cam.GetType().GetMethod("RemoveAllCommandBuffers", BindingFlags.Public | BindingFlags.Instance);
                            if (!ReferenceEquals(rm, null)) rm.Invoke(p2cam, null);
                        }
                        catch { }
                        try
                        {
                            MethodInfo getCBCount = p2cam.GetType().GetMethod("GetCommandBuffers", BindingFlags.Public | BindingFlags.Instance);
                            if (!ReferenceEquals(getCBCount, null)) { }
                        }
                        catch { }
                    }

                    try { Debug.Log("[YonderMultiplayerMod] P2PostMirror applied culling/hdr/msaa/dtm"); } catch { }

                    // whitelist PP barato so PP_JDoF disabled; nunca HBAO salvo flag
                    try
                    {
                        Component[] comps = null;
                        try
                        {
                            if (!ReferenceEquals(p2go, null)) comps = p2go.GetComponentsInChildren<Component>(true);
                            else comps = p2cam.GetComponents<Component>();
                        }
                        catch { comps = null; }
                        if (!ReferenceEquals(comps, null))
                        {
                            for (int i = 0; i < comps.Length; i++)
                            {
                                try
                                {
                                    Component c = comps[i];
                                    if (ReferenceEquals(c, null)) continue;
                                    string tn = "";
                                    try { tn = c.GetType().Name; } catch { tn = ""; }
                                    string full = "";
                                    try { full = c.GetType().FullName; } catch { full = ""; }
                                    bool isJDoF = false;
                                    bool isHBAO = false;
                                    bool isPostLighting = false;
                                    bool isGIProxy = false;
                                    try
                                    {
                                        if (tn == "PP_JDoF") isJDoF = true;
                                        if (tn.IndexOf("JDoF") >= 0) isJDoF = true;
                                        if (tn.IndexOf("DepthOfField") >= 0) isJDoF = true;
                                        if (tn.IndexOf("HBAO") >= 0) isHBAO = true;
                                        if (tn.IndexOf("PostLighting") >= 0) isPostLighting = true;
                                        if (tn.IndexOf("GIProxy") >= 0) isGIProxy = true;
                                        if (!isPostLighting && full != null && full.IndexOf("PostLighting") >= 0) isPostLighting = true;
                                        if (!isGIProxy && full != null && full.IndexOf("GIProxy") >= 0) isGIProxy = true;
                                    }
                                    catch { }

                                    if (isJDoF)
                                    {
                                        try
                                        {
                                            PropertyInfo en = c.GetType().GetProperty("enabled", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                                            if (!ReferenceEquals(en, null)) en.SetValue(c, false, null);
                                        }
                                        catch { }
                                        try
                                        {
                                            Behaviour b = c as Behaviour;
                                            if (!ReferenceEquals(b, null)) b.enabled = false;
                                        }
                                        catch { }
                                        try
                                        {
                                            PropertyInfo shaderProp = c.GetType().GetProperty("shader", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                                            object shaderObj = null;
                                            if (!ReferenceEquals(shaderProp, null)) shaderObj = shaderProp.GetValue(c, null);
                                            else
                                            {
                                                FieldInfo shaderField = c.GetType().GetField("shader", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                                                if (!ReferenceEquals(shaderField, null)) shaderObj = shaderField.GetValue(c);
                                            }
                                            if (!ReferenceEquals(shaderObj, null))
                                            {
                                                PropertyInfo sup = shaderObj.GetType().GetProperty("isSupported", BindingFlags.Public | BindingFlags.Instance);
                                                if (!ReferenceEquals(sup, null))
                                                {
                                                    object supVal = sup.GetValue(shaderObj, null);
                                                    if (supVal is bool && !(bool)supVal)
                                                    {
                                                        try
                                                        {
                                                            PropertyInfo en2 = c.GetType().GetProperty("enabled", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                                                            if (!ReferenceEquals(en2, null)) en2.SetValue(c, false, null);
                                                        }
                                                        catch { }
                                                    }
                                                }
                                            }
                                        }
                                        catch { }
                                    }

                                    if (!allowHBAO && (isHBAO || isPostLighting || isGIProxy))
                                    {
                                        try
                                        {
                                            PropertyInfo en = c.GetType().GetProperty("enabled", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                                            if (!ReferenceEquals(en, null)) en.SetValue(c, false, null);
                                        }
                                        catch { }
                                        try
                                        {
                                            Behaviour b = c as Behaviour;
                                            if (!ReferenceEquals(b, null)) b.enabled = false;
                                        }
                                        catch { }
                                        try
                                        {
                                            PropertyInfo shaderProp = c.GetType().GetProperty("shader", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                                            object shaderObj = null;
                                            if (!ReferenceEquals(shaderProp, null)) shaderObj = shaderProp.GetValue(c, null);
                                            if (!ReferenceEquals(shaderObj, null))
                                            {
                                                PropertyInfo sup = shaderObj.GetType().GetProperty("isSupported", BindingFlags.Public | BindingFlags.Instance);
                                                if (!ReferenceEquals(sup, null))
                                                {
                                                    object supVal = sup.GetValue(shaderObj, null);
                                                    if (supVal is bool && !(bool)supVal)
                                                    {
                                                        try
                                                        {
                                                            PropertyInfo en2 = c.GetType().GetProperty("enabled", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                                                            if (!ReferenceEquals(en2, null)) en2.SetValue(c, false, null);
                                                        }
                                                        catch { }
                                                    }
                                                }
                                            }
                                        }
                                        catch { }
                                    }
                                    else if (allowHBAO && (isHBAO || isPostLighting || isGIProxy))
                                    {
                                        try
                                        {
                                            PropertyInfo shaderProp = c.GetType().GetProperty("shader", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                                            object shaderObj = null;
                                            if (!ReferenceEquals(shaderProp, null)) shaderObj = shaderProp.GetValue(c, null);
                                            if (!ReferenceEquals(shaderObj, null))
                                            {
                                                PropertyInfo sup = shaderObj.GetType().GetProperty("isSupported", BindingFlags.Public | BindingFlags.Instance);
                                                if (!ReferenceEquals(sup, null))
                                                {
                                                    object supVal = sup.GetValue(shaderObj, null);
                                                    if (supVal is bool && !(bool)supVal)
                                                    {
                                                        try
                                                        {
                                                            PropertyInfo en2 = c.GetType().GetProperty("enabled", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                                                            if (!ReferenceEquals(en2, null)) en2.SetValue(c, false, null);
                                                        }
                                                        catch { }
                                                        try
                                                        {
                                                            Behaviour b = c as Behaviour;
                                                            if (!ReferenceEquals(b, null)) b.enabled = false;
                                                        }
                                                        catch { }
                                                    }
                                                }
                                            }
                                        }
                                        catch { }
                                    }
                                }
                                catch { }
                            }
                        }
                    }
                    catch { }
                }
            }
            catch { }
        }

        /// <summary>
        /// Log sob demanda comparativo das duas cameras. Pode ser chamado a qualquer momento.
        /// </summary>
        public static void LogNow(Camera p1cam, Camera p2cam, GameObject p2go)
        {
            try { LogComparisonInternal(p1cam, p2cam, p2go); } catch { }
        }

        public static void LogNow(Camera p1cam, Camera p2cam)
        {
            try { LogComparisonInternal(p1cam, p2cam, null); } catch { }
        }

        private static void LogComparisonInternal(Camera p1cam, Camera p2cam, GameObject p2go)
        {
            try
            {
                // p1cam comps (mantido para compat grep)
                try
                {
                    Component[] p1comps = null;
                    try { p1comps = p1cam.GetComponents<Component>(); } catch { p1comps = null; }
                    if (ReferenceEquals(p1comps, null))
                    {
                        try { p1comps = p1cam.gameObject.GetComponents<Component>(); } catch { p1comps = null; }
                    }
                    string names = "";
                    if (!ReferenceEquals(p1comps, null))
                    {
                        for (int i = 0; i < p1comps.Length; i++)
                        {
                            try
                            {
                                Component c = p1comps[i];
                                if (ReferenceEquals(c, null)) continue;
                                string tn = "";
                                try { tn = c.GetType().Name; } catch { tn = "unknown"; }
                                if (names.Length > 0) names = names + ", ";
                                names = names + tn;
                            }
                            catch { }
                        }
                    }
                    try { Debug.Log(string.Format("[YonderMultiplayerMod] P2PostMirror p1cam comps: {0}", names)); } catch { }
                }
                catch { }

                // p2cam comps
                try
                {
                    Component[] p2comps = null;
                    try
                    {
                        if (!ReferenceEquals(p2go, null)) p2comps = p2go.GetComponents<Component>();
                        else if (!ReferenceEquals(p2cam, null)) p2comps = p2cam.GetComponents<Component>();
                    }
                    catch { p2comps = null; }
                    if (ReferenceEquals(p2comps, null) && !ReferenceEquals(p2cam, null))
                    {
                        try { p2comps = p2cam.gameObject.GetComponents<Component>(); } catch { p2comps = null; }
                    }
                    string names2 = "";
                    if (!ReferenceEquals(p2comps, null))
                    {
                        for (int i = 0; i < p2comps.Length; i++)
                        {
                            try
                            {
                                Component c = p2comps[i];
                                if (ReferenceEquals(c, null)) continue;
                                string tn = "";
                                try { tn = c.GetType().Name; } catch { tn = "unknown"; }
                                if (names2.Length > 0) names2 = names2 + ", ";
                                names2 = names2 + tn;
                            }
                            catch { }
                        }
                    }
                    try { Debug.Log(string.Format("[YonderMultiplayerMod] P2PostMirror p2cam comps: {0}", names2)); } catch { }
                }
                catch { }

                // comparativo settings + CommandBuffer count + Behaviour list
                try
                {
                    string p1Settings = BuildSettingsString(p1cam);
                    string p2Settings = BuildSettingsString(p2cam);
                    string p1Behaviours = BuildBehavioursString(p1cam, null);
                    string p2Behaviours = BuildBehavioursString(p2cam, p2go);
                    int p1CB = GetCommandBufferCount(p1cam);
                    int p2CB = GetCommandBufferCount(p2cam);
                    try { Debug.Log(string.Format("[YonderMultiplayerMod] P2PostMirror p1 settings: {0} | CB={1} | Behaviours=[{2}]", p1Settings, p1CB, p1Behaviours)); } catch { }
                    try { Debug.Log(string.Format("[YonderMultiplayerMod] P2PostMirror p2 settings: {0} | CB={1} | Behaviours=[{2}]", p2Settings, p2CB, p2Behaviours)); } catch { }
                    // diff hint
                    try
                    {
                        string diff = "";
                        if (p1Settings == p2Settings) diff = "settings equal except rect/PP";
                        else diff = "settings diff see above";
                        Debug.Log(string.Format("[YonderMultiplayerMod] P2PostMirror compare p1 vs p2: {0}", diff));
                    }
                    catch { }
                }
                catch { }
            }
            catch { }
        }

        private static string BuildSettingsString(Camera cam)
        {
            string cullingMask = "err";
            string clearFlags = "err";
            string bg = "err";
            string fov = "err";
            string near = "err";
            string far = "err";
            string ortho = "err";
            string orthoSize = "err";
            string renderingPath = "err";
            string hdr = "err";
            string msaa = "err";
            string occlusion = "err";
            string dtm = "err";
            string targetTexture = "err";
            string rect = "err";
            string depth = "err";
            string layer = "err";
            try { cullingMask = cam.cullingMask.ToString(); } catch { }
            try { clearFlags = cam.clearFlags.ToString(); } catch { }
            try
            {
                Color c = cam.backgroundColor;
                bg = string.Format("{0:F2},{1:F2},{2:F2},{3:F2}", c.r, c.g, c.b, c.a);
            }
            catch { }
            try { fov = cam.fieldOfView.ToString("F2"); } catch { }
            try { near = cam.nearClipPlane.ToString("F3"); } catch { }
            try { far = cam.farClipPlane.ToString("F1"); } catch { }
            try { ortho = cam.orthographic.ToString(); } catch { }
            try { orthoSize = cam.orthographicSize.ToString("F2"); } catch { }
            try { renderingPath = cam.renderingPath.ToString(); } catch { }
            try { hdr = cam.hdr.ToString(); } catch { }
            // allowHDR extra if exists
            try
            {
                PropertyInfo pi = cam.GetType().GetProperty("allowHDR");
                if (!ReferenceEquals(pi, null))
                {
                    object v = pi.GetValue(cam, null);
                    string a = "";
                    try { a = v.ToString(); } catch { a = "err"; }
                    hdr = hdr + "/" + a;
                }
            }
            catch { }
            try { msaa = cam.allowMSAA.ToString(); } catch { }
            try { occlusion = cam.useOcclusionCulling.ToString(); } catch { }
            try { dtm = cam.depthTextureMode.ToString(); } catch { }
            try
            {
                RenderTexture rt = cam.targetTexture;
                if (ReferenceEquals(rt, null)) targetTexture = "null";
                else
                {
                    try { targetTexture = rt.name; } catch { targetTexture = "not-null"; }
                    if (targetTexture == null || targetTexture.Length == 0) targetTexture = "not-null";
                }
            }
            catch { }
            try
            {
                Rect r = cam.rect;
                rect = string.Format("{0:F2},{1:F2},{2:F2},{3:F2}", r.x, r.y, r.width, r.height);
            }
            catch { }
            try { depth = cam.depth.ToString("F1"); } catch { }
            try { layer = cam.gameObject.layer.ToString(); } catch { }
            string result = "";
            try
            {
                result = string.Format("cullingMask={0} clearFlags={1} bg={2} fov={3} near={4} far={5} ortho={6} orthoSize={7} renderingPath={8} hdr={9} msaa={10} occlusion={11} dtm={12} targetTexture={13} rect={14} depth={15} layer={16}",
                    cullingMask, clearFlags, bg, fov, near, far, ortho, orthoSize, renderingPath, hdr, msaa, occlusion, dtm, targetTexture, rect, depth, layer);
            }
            catch { result = "build err"; }
            return result;
        }

        private static string BuildBehavioursString(Camera cam, GameObject go)
        {
            string list = "";
            try
            {
                Component[] comps = null;
                try
                {
                    if (!ReferenceEquals(go, null)) comps = go.GetComponentsInChildren<Component>(true);
                    else if (!ReferenceEquals(cam, null)) comps = cam.GetComponentsInChildren<Component>(true);
                }
                catch { comps = null; }
                if (ReferenceEquals(comps, null) && !ReferenceEquals(cam, null))
                {
                    try { comps = cam.GetComponents<Component>(); } catch { comps = null; }
                }
                if (!ReferenceEquals(comps, null))
                {
                    for (int i = 0; i < comps.Length; i++)
                    {
                        try
                        {
                            Component c = comps[i];
                            if (ReferenceEquals(c, null)) continue;
                            Behaviour b = c as Behaviour;
                            if (ReferenceEquals(b, null)) continue;
                            string tn = "";
                            try { tn = c.GetType().Name; } catch { tn = "unknown"; }
                            string en = "";
                            try { en = b.enabled.ToString(); } catch { en = "?"; }
                            string entry = string.Format("{0}({1})", tn, en);
                            if (list.Length > 0) list = list + ", ";
                            list = list + entry;
                        }
                        catch { }
                    }
                }
            }
            catch { }
            return list;
        }

        private static int GetCommandBufferCount(Camera cam)
        {
            int total = 0;
            try
            {
                if (ReferenceEquals(cam, null)) return 0;
                Type ceType = null;
                try { ceType = Type.GetType("UnityEngine.Rendering.CameraEvent, UnityEngine"); } catch { ceType = null; }
                if (ReferenceEquals(ceType, null))
                {
                    try { ceType = Type.GetType("UnityEngine.CameraEvent, UnityEngine"); } catch { ceType = null; }
                }
                if (ReferenceEquals(ceType, null))
                {
                    try
                    {
                        Assembly ueAsm = typeof(Camera).Assembly;
                        if (!ReferenceEquals(ueAsm, null)) ceType = ueAsm.GetType("UnityEngine.Rendering.CameraEvent");
                    }
                    catch { ceType = null; }
                }
                if (ReferenceEquals(ceType, null))
                {
                    try
                    {
                        Assembly ueAsm2 = typeof(Camera).Assembly;
                        if (!ReferenceEquals(ueAsm2, null)) ceType = ueAsm2.GetType("UnityEngine.CameraEvent");
                    }
                    catch { ceType = null; }
                }
                if (ReferenceEquals(ceType, null)) return 0;
                Array values = null;
                try { values = Enum.GetValues(ceType); } catch { values = null; }
                if (!ReferenceEquals(values, null))
                {
                    for (int i = 0; i < values.Length; i++)
                    {
                        try
                        {
                            object ev = values.GetValue(i);
                            MethodInfo mi = cam.GetType().GetMethod("GetCommandBuffers", new Type[] { ceType });
                            if (ReferenceEquals(mi, null)) continue;
                            object arr = mi.Invoke(cam, new object[] { ev });
                            if (ReferenceEquals(arr, null)) continue;
                            Array a = arr as Array;
                            if (!ReferenceEquals(a, null)) total = total + a.Length;
                        }
                        catch { }
                    }
                }
                else
                {
                    for (int e = 0; e < 20; e++)
                    {
                        try
                        {
                            MethodInfo mi = cam.GetType().GetMethod("GetCommandBuffers", new Type[] { ceType });
                            if (ReferenceEquals(mi, null)) break;
                            object ev = Enum.ToObject(ceType, e);
                            object arr = mi.Invoke(cam, new object[] { ev });
                            Array a = arr as Array;
                            if (!ReferenceEquals(a, null)) total = total + a.Length;
                        }
                        catch { }
                    }
                }
            }
            catch { }
            return total;
        }

        internal static Type FindType(string name)
        {
            try
            {
                Type t = Type.GetType(name + ", Assembly-CSharp");
                if (!ReferenceEquals(t, null)) return t;
            }
            catch { }
            try
            {
                Type t2 = Type.GetType(name);
                if (!ReferenceEquals(t2, null)) return t2;
            }
            catch { }
            try
            {
                Assembly[] asm = AppDomain.CurrentDomain.GetAssemblies();
                if (!ReferenceEquals(asm, null))
                {
                    for (int i = 0; i < asm.Length; i++)
                    {
                        try
                        {
                            Assembly a = asm[i];
                            if (ReferenceEquals(a, null)) continue;
                            Type tt = null;
                            try { tt = a.GetType(name); } catch { tt = null; }
                            if (!ReferenceEquals(tt, null)) return tt;
                        }
                        catch { }
                    }
                    for (int i = 0; i < asm.Length; i++)
                    {
                        try
                        {
                            Assembly a = asm[i];
                            if (ReferenceEquals(a, null)) continue;
                            Type[] types = null;
                            try { types = a.GetTypes(); } catch { types = null; }
                            if (ReferenceEquals(types, null)) continue;
                            for (int j = 0; j < types.Length; j++)
                            {
                                try
                                {
                                    Type tj = types[j];
                                    if (ReferenceEquals(tj, null)) continue;
                                    string tn = "";
                                    try { tn = tj.Name; } catch { tn = ""; }
                                    if (tn == name) return tj;
                                }
                                catch { }
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }
            return null;
        }

        private static Component GetComponentByType(Component camComp, Type t)
        {
            try
            {
                if (ReferenceEquals(camComp, null) || ReferenceEquals(t, null)) return null;
                try
                {
                    MethodInfo mi = typeof(Component).GetMethod("GetComponent", new Type[] { typeof(Type) });
                    if (!ReferenceEquals(mi, null))
                    {
                        object v = mi.Invoke(camComp, new object[] { t });
                        if (v is Component) return (Component)v;
                    }
                }
                catch { }
                try
                {
                    GameObject go = null;
                    try { go = camComp.gameObject; } catch { go = null; }
                    if (!ReferenceEquals(go, null))
                    {
                        MethodInfo mi2 = typeof(GameObject).GetMethod("GetComponent", new Type[] { typeof(Type) });
                        if (!ReferenceEquals(mi2, null))
                        {
                            object v2 = mi2.Invoke(go, new object[] { t });
                            if (v2 is Component) return (Component)v2;
                        }
                    }
                }
                catch { }
                try
                {
                    Component[] all = null;
                    try { all = camComp.GetComponents<Component>(); } catch { all = null; }
                    if (!ReferenceEquals(all, null))
                    {
                        for (int i = 0; i < all.Length; i++)
                        {
                            try
                            {
                                Component c = all[i];
                                if (ReferenceEquals(c, null)) continue;
                                string tn = "";
                                try { tn = c.GetType().Name; } catch { tn = ""; }
                                if (tn == t.Name) return c;
                            }
                            catch { }
                        }
                    }
                }
                catch { }
            }
            catch { }
            return null;
        }

        private static void ClonePPJDoF(Camera p1cam, Camera p2cam, GameObject p2go)
        {
            try
            {
                if (ReferenceEquals(p1cam, null) || ReferenceEquals(p2cam, null) || ReferenceEquals(p2go, null)) return;
                Type t = FindType("PP_JDoF");
                if (ReferenceEquals(t, null)) { try { Debug.Log("[YonderMultiplayerMod] ClonePPJDoF type not found"); } catch { } return; }
                Component src = null;
                try { src = GetComponentByType(p1cam, t); } catch { src = null; }
                if (ReferenceEquals(src, null))
                {
                    try { src = p1cam.gameObject.GetComponent(t) as Component; } catch { src = null; }
                }
                if (ReferenceEquals(src, null))
                {
                    try
                    {
                        Component[] comps = p1cam.GetComponents<Component>();
                        if (!ReferenceEquals(comps, null))
                        {
                            for (int i = 0; i < comps.Length; i++)
                            {
                                try
                                {
                                    Component c = comps[i];
                                    if (ReferenceEquals(c, null)) continue;
                                    if (c.GetType().Name == "PP_JDoF") { src = c; break; }
                                }
                                catch { }
                            }
                        }
                    }
                    catch { }
                }
                if (ReferenceEquals(src, null))
                {
                    try { Debug.Log("[YonderMultiplayerMod] ClonePPJDoF src null on p1cam"); } catch { }
                    return;
                }
                Component existing = null;
                try { existing = p2go.GetComponent(t) as Component; } catch { existing = null; }
                if (!ReferenceEquals(existing, null))
                {
                    try
                    {
                        Behaviour b = existing as Behaviour;
                        if (!ReferenceEquals(b, null)) b.enabled = true;
                    }
                    catch { }
                    try { Debug.Log("[YonderMultiplayerMod] ClonePPJDoF already exists on p2"); } catch { }
                    return;
                }
                object savedInstance = null;
                FieldInfo fInst = null;
                try
                {
                    fInst = t.GetField("instance", BindingFlags.Public | BindingFlags.Static);
                    if (!ReferenceEquals(fInst, null)) savedInstance = fInst.GetValue(null);
                }
                catch { savedInstance = null; fInst = null; }
                Component added = null;
                try
                {
                    MethodInfo addMi = typeof(GameObject).GetMethod("AddComponent", new Type[] { typeof(Type) });
                    if (!ReferenceEquals(addMi, null)) added = addMi.Invoke(p2go, new object[] { t }) as Component;
                    else added = p2go.AddComponent(t) as Component;
                }
                catch { try { added = p2go.AddComponent(t) as Component; } catch { added = null; } }
                if (ReferenceEquals(added, null))
                {
                    try { Debug.Log("[YonderMultiplayerMod] ClonePPJDoF AddComponent failed"); } catch { }
                    try { if (!ReferenceEquals(fInst, null) && !ReferenceEquals(savedInstance, null)) fInst.SetValue(null, savedInstance); } catch { }
                    return;
                }
                try
                {
                    FieldInfo fShader = t.GetField("CustomShader", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    if (ReferenceEquals(fShader, null)) fShader = t.GetField("CustomShader", BindingFlags.Public | BindingFlags.Instance);
                    if (!ReferenceEquals(fShader, null))
                    {
                        object shaderVal = null;
                        try { shaderVal = fShader.GetValue(src); } catch { shaderVal = null; }
                        try { fShader.SetValue(added, shaderVal); } catch { }
                    }
                }
                catch { }
                try
                {
                    if (!ReferenceEquals(fInst, null))
                    {
                        if (!ReferenceEquals(savedInstance, null)) fInst.SetValue(null, savedInstance);
                        else try { fInst.SetValue(null, src); } catch { }
                    }
                }
                catch { }
                // Ensure curMaterial is created synchronously to avoid NRE if OnRenderImage fires before Start
                try
                {
                    FieldInfo fMat = t.GetField("curMaterial", BindingFlags.NonPublic | BindingFlags.Instance);
                    if (!ReferenceEquals(fMat, null))
                    {
                        object curMat = null;
                        try { curMat = fMat.GetValue(added); } catch { curMat = null; }
                        if (ReferenceEquals(curMat, null))
                        {
                            // Try invoke Start to create material (checks supportsImageEffects)
                            try
                            {
                                MethodInfo startMi = t.GetMethod("Start", BindingFlags.NonPublic | BindingFlags.Instance);
                                if (!ReferenceEquals(startMi, null)) startMi.Invoke(added, null);
                            }
                            catch { }
                            try { curMat = fMat.GetValue(added); } catch { curMat = null; }
                            if (ReferenceEquals(curMat, null))
                            {
                                try
                                {
                                    FieldInfo fShader2 = t.GetField("CustomShader", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                                    if (!ReferenceEquals(fShader2, null))
                                    {
                                        object shaderVal2 = fShader2.GetValue(added);
                                        Shader s = shaderVal2 as Shader;
                                        if (!ReferenceEquals(s, null))
                                        {
                                            Material m = new Material(s);
                                            m.hideFlags = HideFlags.HideAndDontSave;
                                            fMat.SetValue(added, m);
                                        }
                                    }
                                }
                                catch { }
                            }
                        }
                    }
                }
                catch { }
                try
                {
                    Behaviour b = added as Behaviour;
                    if (!ReferenceEquals(b, null)) b.enabled = true;
                }
                catch { }
                try { p2cam.depthTextureMode |= DepthTextureMode.Depth; } catch { }
                try { Debug.Log("[YonderMultiplayerMod] ClonePPJDoF added to p2 (bloom)"); } catch { }
            }
            catch (Exception ex)
            {
                try { Debug.Log(string.Format("[YonderMultiplayerMod] ClonePPJDoF ex {0}:{1}", ex.GetType().Name, ex.Message)); } catch { }
            }
        }

        private static void ClonePPPostLighting(Camera p1cam, Camera p2cam, GameObject p2go)
        {
            try
            {
                if (ReferenceEquals(p1cam, null) || ReferenceEquals(p2cam, null) || ReferenceEquals(p2go, null)) return;
                Type t = FindType("PP_PostLighting");
                if (ReferenceEquals(t, null)) { try { Debug.Log("[YonderMultiplayerMod] ClonePPPostLighting type not found"); } catch { } return; }
                Component src = null;
                try { src = GetComponentByType(p1cam, t); } catch { src = null; }
                if (ReferenceEquals(src, null))
                {
                    try
                    {
                        Component[] comps = p1cam.GetComponents<Component>();
                        if (!ReferenceEquals(comps, null))
                        {
                            for (int i = 0; i < comps.Length; i++)
                            {
                                try { if (!ReferenceEquals(comps[i], null) && comps[i].GetType().Name.IndexOf("PostLighting") >= 0) { src = comps[i]; break; } } catch { }
                            }
                        }
                    }
                    catch { }
                }
                if (ReferenceEquals(src, null))
                {
                    try { Debug.Log("[YonderMultiplayerMod] ClonePPPostLighting src null"); } catch { }
                    return;
                }
                Component existing = null;
                try { existing = p2go.GetComponent(t) as Component; } catch { existing = null; }
                if (!ReferenceEquals(existing, null))
                {
                    try { Behaviour b = existing as Behaviour; if (!ReferenceEquals(b, null)) b.enabled = true; } catch { }
                    try { Debug.Log("[YonderMultiplayerMod] ClonePPPostLighting already exists"); } catch { }
                    return;
                }
                Component added = null;
                try
                {
                    MethodInfo addMi = typeof(GameObject).GetMethod("AddComponent", new Type[] { typeof(Type) });
                    if (!ReferenceEquals(addMi, null)) added = addMi.Invoke(p2go, new object[] { t }) as Component;
                    else added = p2go.AddComponent(t) as Component;
                }
                catch { try { added = p2go.AddComponent(t) as Component; } catch { added = null; } }
                if (ReferenceEquals(added, null)) { try { Debug.Log("[YonderMultiplayerMod] ClonePPPostLighting AddComponent failed"); } catch { } return; }
                try
                {
                    FieldInfo fFog = t.GetField("fogMaterial", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    if (ReferenceEquals(fFog, null)) fFog = t.GetField("fogMaterial", BindingFlags.Public | BindingFlags.Instance);
                    if (!ReferenceEquals(fFog, null))
                    {
                        object mat = null;
                        try { mat = fFog.GetValue(src); } catch { mat = null; }
                        try { fFog.SetValue(added, mat); } catch { }
                    }
                }
                catch { }
                try
                {
                    FieldInfo fCam = t.GetField("cameraRef", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    if (!ReferenceEquals(fCam, null)) try { fCam.SetValue(added, p2cam); } catch { }
                }
                catch { }
                try
                {
                    PropertyInfo supProp = t.GetProperty("isSupported", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    if (!ReferenceEquals(supProp, null))
                    {
                        object supVal = supProp.GetValue(added, null);
                        if (supVal is bool && !(bool)supVal)
                        {
                            try { Behaviour b = added as Behaviour; if (!ReferenceEquals(b, null)) b.enabled = false; } catch { }
                            try { Debug.Log("[YonderMultiplayerMod] ClonePPPostLighting unsupported disabled"); } catch { }
                            return;
                        }
                    }
                }
                catch { }
                // Force HBAO-related AO keyword off for P2 when HBAO disabled (global keyword would otherwise stay ENABLE_AO and fog samples black AO)
                try
                {
                    FieldInfo fAO = t.GetField("bAOCompSet", BindingFlags.NonPublic | BindingFlags.Instance);
                    if (!ReferenceEquals(fAO, null)) try { fAO.SetValue(added, false); } catch { }
                    MethodInfo setAO = t.GetMethod("SetAOComposite", BindingFlags.NonPublic | BindingFlags.Instance);
                    if (!ReferenceEquals(setAO, null)) try { setAO.Invoke(added, new object[] { false }); } catch { }
                    else try { Shader.DisableKeyword("ENABLE_AO"); } catch { }
                    // Also ensure GI keyword matches singleton state — disable if GIProxy not enabled to avoid sampling black m_LightBuffer
                    try
                    {
                        Type giProxyType = FindType("GIProxy");
                        bool giEnabled = false;
                        if (!ReferenceEquals(giProxyType, null))
                        {
                            try
                            {
                                FieldInfo fInstGI = giProxyType.GetField("instance", BindingFlags.Public | BindingFlags.Static);
                                if (ReferenceEquals(fInstGI, null)) fInstGI = giProxyType.GetField("instance", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                                object giInst = null;
                                if (!ReferenceEquals(fInstGI, null)) giInst = fInstGI.GetValue(null);
                                if (!ReferenceEquals(giInst, null))
                                {
                                    MethodInfo isEnabled = giProxyType.GetMethod("IsGISystemEnabled", BindingFlags.Public | BindingFlags.Instance);
                                    if (!ReferenceEquals(isEnabled, null))
                                    {
                                        object v = isEnabled.Invoke(giInst, null);
                                        if (v is bool) giEnabled = (bool)v;
                                    }
                                }
                            }
                            catch { giEnabled = false; }
                        }
                        FieldInfo fGI = t.GetField("bGICompSet", BindingFlags.NonPublic | BindingFlags.Instance);
                        if (!ReferenceEquals(fGI, null)) try { fGI.SetValue(added, giEnabled); } catch { }
                        MethodInfo setGI = t.GetMethod("SetGIComposite", BindingFlags.NonPublic | BindingFlags.Instance);
                        if (!ReferenceEquals(setGI, null)) try { setGI.Invoke(added, new object[] { giEnabled }); } catch { }
                        if (!giEnabled) try { Shader.DisableKeyword("ENABLE_GI"); } catch { }
                    }
                    catch { }
                    // Ensure fogMaterialInst created via SetResources if fogMaterial was just set
                    try
                    {
                        MethodInfo setRes = t.GetMethod("SetResources", BindingFlags.NonPublic | BindingFlags.Instance);
                        if (!ReferenceEquals(setRes, null)) try { setRes.Invoke(added, null); } catch { }
                    }
                    catch { }
                }
                catch { }
                try
                {
                    Behaviour b = added as Behaviour;
                    if (!ReferenceEquals(b, null)) b.enabled = true;
                }
                catch { }
                try { p2cam.depthTextureMode |= DepthTextureMode.Depth; } catch { }
                try { Debug.Log("[YonderMultiplayerMod] ClonePPPostLighting added to p2 (fog)"); } catch { }
            }
            catch (Exception ex)
            {
                try { Debug.Log(string.Format("[YonderMultiplayerMod] ClonePPPostLighting ex {0}:{1}", ex.GetType().Name, ex.Message)); } catch { }
            }
        }

        private static void DisableHBAOOnP2(Camera p2cam, GameObject p2go)
        {
            try
            {
                if (ReferenceEquals(p2go, null) && ReferenceEquals(p2cam, null)) return;
                Type t = FindType("HBAO");
                if (ReferenceEquals(t, null)) return;
                Component comp = null;
                try
                {
                    if (!ReferenceEquals(p2go, null)) comp = p2go.GetComponent(t) as Component;
                    if (ReferenceEquals(comp, null) && !ReferenceEquals(p2cam, null)) comp = GetComponentByType(p2cam, t);
                }
                catch { comp = null; }
                if (ReferenceEquals(comp, null)) return;
                try
                {
                    Behaviour b = comp as Behaviour;
                    if (!ReferenceEquals(b, null)) b.enabled = false;
                }
                catch { }
                try
                {
                    PropertyInfo en = comp.GetType().GetProperty("enabled", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    if (!ReferenceEquals(en, null)) en.SetValue(comp, false, null);
                }
                catch { }
            }
            catch { }
        }

        private static void EnsureDepthMode(Camera cam, GameObject go)
        {
            try
            {
                if (ReferenceEquals(cam, null)) return;
                bool needDepth = false;
                try
                {
                    Type ppType = FindType("PP_JDoF");
                    if (!ReferenceEquals(ppType, null) && !ReferenceEquals(go, null))
                    {
                        Component c = null;
                        try { c = go.GetComponent(ppType) as Component; } catch { c = null; }
                        if (!ReferenceEquals(c, null))
                        {
                            Behaviour b = c as Behaviour;
                            if (!ReferenceEquals(b, null) && b.enabled) needDepth = true;
                        }
                    }
                }
                catch { }
                try
                {
                    Type ppPostType = FindType("PP_PostLighting");
                    if (!ReferenceEquals(ppPostType, null) && !ReferenceEquals(go, null))
                    {
                        Component c3 = null;
                        try { c3 = go.GetComponent(ppPostType) as Component; } catch { c3 = null; }
                        if (!ReferenceEquals(c3, null))
                        {
                            Behaviour b3 = c3 as Behaviour;
                            if (!ReferenceEquals(b3, null) && b3.enabled) needDepth = true;
                        }
                    }
                }
                catch { }
                if (needDepth)
                {
                    try { cam.depthTextureMode |= DepthTextureMode.Depth; } catch { }
                }
            }
            catch { }
        }

        internal static bool IsP2PostComponent(Component comp)
        {
            try
            {
                if (ReferenceEquals(comp, null)) return false;
                GameObject go = null;
                try { go = comp.gameObject; } catch { go = null; }
                if (ReferenceEquals(go, null)) return false;
                try
                {
                    GameObject p2go = null;
                    Transform t = SplitScreen.GetP2CameraTransform();
                    if (!ReferenceEquals(t, null)) p2go = t.gameObject;
                    if (ReferenceEquals(p2go, null))
                    {
                        Camera p2c = SplitScreen.GetP2Camera();
                        if (!ReferenceEquals(p2c, null)) p2go = p2c.gameObject;
                    }
                    if (!ReferenceEquals(p2go, null) && ReferenceEquals(go, p2go)) return true;
                }
                catch { }
            }
            catch { }
            return false;
        }

        // Suppress ManualDraw when called from PP_JDoF OnRenderImage while Global owns UI — prevents consume-and-clear wipe before UICam depth10 renders
        internal static bool _suppressManualDraw = false;
    }

    [HarmonyPatch]
    internal static class Patch_PP_JDoF_OnRenderImage_SuppressManualDraw
    {
        static System.Reflection.MethodBase TargetMethod()
        {
            try
            {
                Type t = Type.GetType("PP_JDoF, Assembly-CSharp");
                if (ReferenceEquals(t, null)) t = P2PostMirror.FindType("PP_JDoF");
                if (!ReferenceEquals(t, null)) return t.GetMethod("OnRenderImage", BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Public);
            }
            catch { }
            return null;
        }
        static void Prefix()
        {
            try
            {
                bool shouldSuppress = false;
                try { shouldSuppress = PlayerRegistry.IsP2Active && !SplitScreen.IsCinematicNow(); } catch { shouldSuppress = false; }
                if (shouldSuppress) P2PostMirror._suppressManualDraw = true;
            }
            catch { }
        }
        static void Postfix()
        {
            try { P2PostMirror._suppressManualDraw = false; } catch { }
        }
    }

    [HarmonyPatch]
    internal static class Patch_DynamicTextController_ManualDraw_SuppressWhenP2PP
    {
        static System.Reflection.MethodBase TargetMethod()
        {
            try
            {
                Type t = Type.GetType("DynamicTextController, Assembly-CSharp");
                if (ReferenceEquals(t, null)) t = P2PostMirror.FindType("DynamicTextController");
                if (!ReferenceEquals(t, null)) return t.GetMethod("ManualDraw", BindingFlags.Public | BindingFlags.Instance);
            }
            catch { }
            return null;
        }
        static bool Prefix()
        {
            try
            {
                if (P2PostMirror._suppressManualDraw) return false;
            }
            catch { }
            return true;
        }
    }

    [HarmonyPatch]
    internal static class Patch_PP_PostLighting_OnPreRender_P2
    {
        static System.Reflection.MethodBase TargetMethod()
        {
            try
            {
                Type t = Type.GetType("PP_PostLighting, Assembly-CSharp");
                if (ReferenceEquals(t, null)) t = P2PostMirror.FindType("PP_PostLighting");
                if (!ReferenceEquals(t, null)) return t.GetMethod("OnPreRender", BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Public);
            }
            catch { }
            return null;
        }
        static void Postfix(object __instance)
        {
            try
            {
                if (ReferenceEquals(__instance, null)) return;
                bool isP2 = false;
                try
                {
                    Component comp = __instance as Component;
                    if (!ReferenceEquals(comp, null)) isP2 = P2PostMirror.IsP2PostComponent(comp);
                }
                catch { isP2 = false; }
                if (!isP2) return;
                // Force HBAO off for P2 — global ENABLE_AO would sample black AO when HBAO instance is P1-only
                bool allowHBAO = false;
                try { allowHBAO = CoopConfig.P2PostMirrorHBAO; } catch { allowHBAO = false; }
                if (!allowHBAO)
                {
                    try
                    {
                        Type t = __instance.GetType();
                        FieldInfo fAO = t.GetField("bAOCompSet", BindingFlags.NonPublic | BindingFlags.Instance);
                        if (!ReferenceEquals(fAO, null)) fAO.SetValue(__instance, false);
                        MethodInfo setAO = t.GetMethod("SetAOComposite", BindingFlags.NonPublic | BindingFlags.Instance);
                        if (!ReferenceEquals(setAO, null)) setAO.Invoke(__instance, new object[] { false });
                        else Shader.DisableKeyword("ENABLE_AO");
                    }
                    catch { try { Shader.DisableKeyword("ENABLE_AO"); } catch { } }
                }
            }
            catch { }
        }
    }
}
