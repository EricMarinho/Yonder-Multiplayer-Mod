using System;
using System.Reflection;
using UnityEngine;

namespace YonderMultiplayerMod.Core
{
    /// <summary>
    /// Espelha settings baratos da p1cam -> p2cam e desabilita caros (PP_JDoF) mantendo bottom sem rosa/preto.
    /// Nunca copia HBAO/PP_PostLighting/GIProxy CommandBuffers salvo flag P2PostMirrorHBAO=true. Se shader unsupported, deixa disabled.
    /// Loga 1x nomes dos Components na p1cam. net35 Unity 5.6 CLR2 — sem interpolacao string, sem null-conditional, sem delegates genericos/LINQ.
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

                // logar 1x nomes dos Components na p1cam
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
                        // também tenta InChildren para cobrir rig filhos
                        try
                        {
                            Component[] more = p1cam.GetComponentsInChildren<Component>(true);
                            if (!ReferenceEquals(more, null) && more.Length > p1comps.Length)
                            {
                                string extra = "";
                                for (int i = 0; i < more.Length; i++)
                                {
                                    try
                                    {
                                        Component c = more[i];
                                        if (ReferenceEquals(c, null)) continue;
                                        string tn = "";
                                        try { tn = c.GetType().FullName; } catch { tn = ""; }
                                        if (tn == null) tn = "";
                                        // apenas loga nomes já coletados evita spam
                                    }
                                    catch { }
                                }
                            }
                        }
                        catch { }
                        try { Debug.Log(string.Format("[YonderMultiplayerMod] P2PostMirror p1cam comps: {0}", names)); } catch { }
                    }
                    catch { }
                }

                if (!cheap) return;

                // copiar barato seguro
                try { p2cam.depthTextureMode = p1cam.depthTextureMode; } catch { }
                try { p2cam.renderingPath = p1cam.renderingPath; } catch { }
                try { p2cam.useOcclusionCulling = p1cam.useOcclusionCulling; } catch { }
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
                // fallback renderingPath via reflection if needed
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

                // NUNCA copiar HBAO/PP_PostLighting/GIProxy CommandBuffers salvo flag false por padrão
                if (!allowHBAO)
                {
                    try { p2cam.RemoveAllCommandBuffers(); } catch { }
                    try
                    {
                        MethodInfo rm = p2cam.GetType().GetMethod("RemoveAllCommandBuffers", BindingFlags.Public | BindingFlags.Instance);
                        if (!ReferenceEquals(rm, null)) rm.Invoke(p2cam, null);
                    }
                    catch { }
                    // remover buffers que contenham HBAO/PostLighting/GIProxy no nome
                    try
                    {
                        MethodInfo getCBCount = p2cam.GetType().GetMethod("GetCommandBuffers", BindingFlags.Public | BindingFlags.Instance);
                        // não precisa enumerar, RemoveAll já limpou; mantido para compat
                    }
                    catch { }
                }

                // desabilitar caro: PP_JDoF disabled por padrão; NUNCA copiar HBAO etc se flag false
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
                                    // se shader unsupported, manter disabled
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
                                    // se shader unsupported, deixar disabled (já feito)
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
                                    // não destruir imediatamente, apenas desabilitar para custo ~igual com HBAO off
                                }
                                else if (allowHBAO && (isHBAO || isPostLighting || isGIProxy))
                                {
                                    // se flag true, permitir mas ainda checar shader unsupported -> deixar disabled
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
    }
}
