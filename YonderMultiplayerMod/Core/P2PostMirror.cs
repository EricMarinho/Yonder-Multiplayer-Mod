using System;
using System.Reflection;
using UnityEngine;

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

                // NUNCA copiar HBAO/PP_PostLighting/GIProxy CommandBuffers salvo flag false por padrao — manter RemoveAllCommandBuffers default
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
                        // nao precisa enumerar, RemoveAll ja limpou; mantido para compat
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
    }
}
