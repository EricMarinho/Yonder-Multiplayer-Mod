using System;
using System.Reflection;
using UnityEngine;

namespace YonderMultiplayerMod.Core
{
    /// <summary>
    /// Espelha pipeline visual da p1cam -> p2cam: PP_JDoF (bloom/exposure/tonemap) + PP_PostLighting (fog) + GIProxy_Deferred CB (GI).
    /// HBAO permanece off por default (CoopConfig.P2PostMirrorHBAO=false) para preservar perf split-screen.
    /// Nunca desabilita PP_JDoF; ao contrario da versao antiga que removia tudo. net35 Unity 5.6 CLR2 — sem interpolacao, sem ?., sem LINQ.
    /// Build RTX 4060 full PP (PP_JDoF+PostLighting+GI) com HBAO off, F6 diagnostico.
    /// </summary>
    public static class P2PostMirror
    {
        private static bool _logged;
        private static readonly object _lock = new object();

        public static void Mirror(Camera p1cam, Camera p2cam, GameObject p2go)
        {
            try
            {
                if (ReferenceEquals(p1cam, null))
                {
                    try { Debug.Log("[YonderMultiplayerMod] P2PostMirror skip p1cam null"); } catch { }
                    return;
                }
                if (ReferenceEquals(p2cam, null))
                {
                    try { Debug.Log("[YonderMultiplayerMod] P2PostMirror skip p2cam null"); } catch { }
                    return;
                }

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

                if (!cheap)
                {
                    try { Debug.Log("[YonderMultiplayerMod] P2PostMirror cheap=false skip"); } catch { }
                    return;
                }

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
                        try { p2cam.orthographicSize = p1cam.orthographicSize; } catch { }
                    }
                }
                catch { }
                try { p2cam.renderingPath = p1cam.renderingPath; } catch { }
                try { p2cam.useOcclusionCulling = p1cam.useOcclusionCulling; } catch { }
                try { p2cam.depthTextureMode = p1cam.depthTextureMode; } catch { }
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
                try
                {
                    int lyr = 0;
                    try { lyr = p1cam.gameObject.layer; } catch { lyr = 0; }
                    try { if (!ReferenceEquals(p2go, null)) p2go.layer = lyr; } catch { }
                    try { p2cam.gameObject.layer = lyr; } catch { }
                }
                catch { }
                try { p1cam.targetTexture = null; } catch { }
                try { p2cam.targetTexture = null; } catch { }

                // Reset CBs antes de clonar — limpa estado stale, depois re-adiciona os desejados
                try { p2cam.RemoveAllCommandBuffers(); } catch { }
                try
                {
                    MethodInfo rm = p2cam.GetType().GetMethod("RemoveAllCommandBuffers", BindingFlags.Public | BindingFlags.Instance);
                    if (!ReferenceEquals(rm, null)) rm.Invoke(p2cam, null);
                }
                catch { }

                // Clone full PP (RTX 4060): PP_JDoF + PP_PostLighting + GIProxy_Deferred CB. HBAO off por default.
                try { ClonePPJDoF(p1cam, p2cam, p2go); } catch (Exception ex) { try { Debug.Log(string.Format("[YonderMultiplayerMod] ClonePPJDoF falhou {0}:{1}", ex.GetType().Name, ex.Message)); } catch { } }
                try { ClonePPPostLighting(p1cam, p2cam, p2go); } catch (Exception ex) { try { Debug.Log(string.Format("[YonderMultiplayerMod] ClonePPPostLighting falhou {0}:{1}", ex.GetType().Name, ex.Message)); } catch { } }
                try { EnsureGIProxyCB(p2cam); } catch (Exception ex) { try { Debug.Log(string.Format("[YonderMultiplayerMod] EnsureGIProxyCB falhou {0}:{1}", ex.GetType().Name, ex.Message)); } catch { } }

                if (allowHBAO)
                {
                    try { CloneHBAO(p1cam, p2cam, p2go); } catch (Exception ex) { try { Debug.Log(string.Format("[YonderMultiplayerMod] CloneHBAO falhou {0}:{1}", ex.GetType().Name, ex.Message)); } catch { } }
                }
                else
                {
                    try { DisableHBAOOnP2(p2cam, p2go); } catch { }
                }

                // garante Depth se PP ativo (PP_JDoF e HBAO exigem Depth)
                try { EnsureDepthMode(p2cam, p2go); } catch { }

                try { Debug.Log("[YonderMultiplayerMod] P2PostMirror applied full PP_JDoF+PostLighting+GI HBAO=" + allowHBAO.ToString()); } catch { }

                // log apos aplicado para diagnostico completo (p2 agora com comps)
                try { LogComparisonInternal(p1cam, p2cam, p2go); } catch { }
            }
            catch { }
        }

        private static Type FindType(string name)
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
                            // search by short name across types (costly but fallback)
                        }
                        catch { }
                    }
                    // second pass short name scan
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
                // Try Component.GetComponent(Type) via reflection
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
                // Fallback via GameObject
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
                // Last resort scan all comps by name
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
                    // try FindObjects path: scan p1cam gameObject components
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
                // check if p2 already has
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
                // guard instance singleton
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
                    // GameObject.AddComponent(Type)
                    MethodInfo addMi = typeof(GameObject).GetMethod("AddComponent", new Type[] { typeof(Type) });
                    if (!ReferenceEquals(addMi, null)) added = addMi.Invoke(p2go, new object[] { t }) as Component;
                    else added = p2go.AddComponent(t) as Component;
                }
                catch { try { added = p2go.AddComponent(t) as Component; } catch { added = null; } }
                if (ReferenceEquals(added, null))
                {
                    try { Debug.Log("[YonderMultiplayerMod] ClonePPJDoF AddComponent failed"); } catch { }
                    // restore instance even on fail
                    try { if (!ReferenceEquals(fInst, null) && !ReferenceEquals(savedInstance, null)) fInst.SetValue(null, savedInstance); } catch { }
                    return;
                }
                // copy CustomShader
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
                // restore instance
                try
                {
                    if (!ReferenceEquals(fInst, null))
                    {
                        if (!ReferenceEquals(savedInstance, null)) fInst.SetValue(null, savedInstance);
                        else
                        {
                            // if saved was null and added overwrote, keep saved null? Actually Awake already set instance to added, we restore to null or saved
                            // Try to keep p1's instance: if saved was null but src was instance, restore src's owner?
                            // We use saved; if saved null, we set to src's instance owner via src Type field?
                            // Simpler: if saved null, set to src's instance? src instance is p1's component, so set to src
                            try { fInst.SetValue(null, src); } catch { }
                        }
                    }
                }
                catch { }
                // ensure enabled and depth
                try
                {
                    Behaviour b = added as Behaviour;
                    if (!ReferenceEquals(b, null)) b.enabled = true;
                }
                catch { }
                try { p2cam.depthTextureMode |= DepthTextureMode.Depth; } catch { }
                try { Debug.Log("[YonderMultiplayerMod] ClonePPJDoF added to p2"); } catch { }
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
                // copy fogMaterial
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
                // set cameraRef to p2cam (field private Camera cameraRef)
                try
                {
                    FieldInfo fCam = t.GetField("cameraRef", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    if (!ReferenceEquals(fCam, null))
                    {
                        try { fCam.SetValue(added, p2cam); } catch { }
                    }
                }
                catch { }
                // check supported: PostEffectsBaseCustom.isSupported?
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
                try
                {
                    Behaviour b = added as Behaviour;
                    if (!ReferenceEquals(b, null)) b.enabled = true;
                }
                catch { }
                try { p2cam.depthTextureMode |= DepthTextureMode.Depth; } catch { }
                try { Debug.Log("[YonderMultiplayerMod] ClonePPPostLighting added to p2"); } catch { }
                // Do not invoke Start manually; Unity will call Start next frame and add CommandBuffer.
                // Immediate depth already set; GI CB added separately for frame1 lighting.
            }
            catch (Exception ex)
            {
                try { Debug.Log(string.Format("[YonderMultiplayerMod] ClonePPPostLighting ex {0}:{1}", ex.GetType().Name, ex.Message)); } catch { }
            }
        }

        private static void EnsureGIProxyCB(Camera p2cam)
        {
            try
            {
                if (ReferenceEquals(p2cam, null)) return;
                Type giDefType = FindType("GIProxy_Deferred");
                if (ReferenceEquals(giDefType, null)) { try { Debug.Log("[YonderMultiplayerMod] GIProxy_Deferred type not found"); } catch { } return; }
                // GIProxy_Deferred.instance
                FieldInfo fInst = giDefType.GetField("instance", BindingFlags.Public | BindingFlags.Static);
                if (ReferenceEquals(fInst, null)) fInst = giDefType.GetField("instance", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                object inst = null;
                try { if (!ReferenceEquals(fInst, null)) inst = fInst.GetValue(null); } catch { inst = null; }
                if (ReferenceEquals(inst, null)) { try { Debug.Log("[YonderMultiplayerMod] GIProxy_Deferred instance null"); } catch { } return; }
                MethodInfo getCB = giDefType.GetMethod("GetCB", BindingFlags.Public | BindingFlags.Instance);
                if (ReferenceEquals(getCB, null)) { try { Debug.Log("[YonderMultiplayerMod] GIProxy_Deferred GetCB not found"); } catch { } return; }
                object cbObj = null;
                try { cbObj = getCB.Invoke(inst, null); } catch { cbObj = null; }
                if (ReferenceEquals(cbObj, null)) { try { Debug.Log("[YonderMultiplayerMod] GIProxy_Deferred CB null"); } catch { } return; }
                // check already added to avoid duplicate
                try
                {
                    int countBefore = GetCommandBufferCount(p2cam);
                    // attempt to query specific event BeforeLighting presence via reflection to avoid dup
                    bool already = false;
                    try
                    {
                        Type ceType = null;
                        try { ceType = Type.GetType("UnityEngine.Rendering.CameraEvent, UnityEngine"); } catch { ceType = null; }
                        if (ReferenceEquals(ceType, null))
                        {
                            try { ceType = typeof(Camera).Assembly.GetType("UnityEngine.Rendering.CameraEvent"); } catch { ceType = null; }
                        }
                        if (!ReferenceEquals(ceType, null))
                        {
                            object ev = Enum.Parse(ceType, "BeforeLighting");
                            MethodInfo getCBs = p2cam.GetType().GetMethod("GetCommandBuffers", new Type[] { ceType });
                            if (!ReferenceEquals(getCBs, null))
                            {
                                object arr = getCBs.Invoke(p2cam, new object[] { ev });
                                Array a = arr as Array;
                                if (!ReferenceEquals(a, null) && a.Length > 0)
                                {
                                    for (int i = 0; i < a.Length; i++)
                                    {
                                        try
                                        {
                                            object existingCB = a.GetValue(i);
                                            if (ReferenceEquals(existingCB, cbObj)) { already = true; break; }
                                            // also compare name
                                            try
                                            {
                                                PropertyInfo nameProp = existingCB.GetType().GetProperty("name");
                                                PropertyInfo cbNameProp = cbObj.GetType().GetProperty("name");
                                                if (!ReferenceEquals(nameProp, null) && !ReferenceEquals(cbNameProp, null))
                                                {
                                                    string n1 = nameProp.GetValue(existingCB, null) as string;
                                                    string n2 = cbNameProp.GetValue(cbObj, null) as string;
                                                    if (n1 == n2 && n1 == "CB_GIPROXY_PostLightDraw") { already = true; break; }
                                                }
                                            }
                                            catch { }
                                        }
                                        catch { }
                                    }
                                }
                            }
                        }
                    }
                    catch { already = false; }
                    if (already)
                    {
                        try { Debug.Log("[YonderMultiplayerMod] GIProxy_Deferred CB already on p2"); } catch { }
                        return;
                    }
                }
                catch { }
                // AddCommandBuffer(CameraEvent.BeforeLighting, cb)
                try
                {
                    Type ceType2 = null;
                    try { ceType2 = Type.GetType("UnityEngine.Rendering.CameraEvent, UnityEngine"); } catch { ceType2 = null; }
                    if (ReferenceEquals(ceType2, null))
                    {
                        try { ceType2 = typeof(Camera).Assembly.GetType("UnityEngine.Rendering.CameraEvent"); } catch { ceType2 = null; }
                    }
                    if (!ReferenceEquals(ceType2, null))
                    {
                        object ev2 = Enum.Parse(ceType2, "BeforeLighting");
                        MethodInfo addCB = p2cam.GetType().GetMethod("AddCommandBuffer", new Type[] { ceType2, cbObj.GetType() });
                        if (ReferenceEquals(addCB, null))
                        {
                            // fallback via base type CommandBuffer
                            Type cbBaseType = null;
                            try { cbBaseType = Type.GetType("UnityEngine.Rendering.CommandBuffer, UnityEngine"); } catch { cbBaseType = null; }
                            if (ReferenceEquals(cbBaseType, null)) cbBaseType = cbObj.GetType().BaseType;
                            if (!ReferenceEquals(cbBaseType, null)) addCB = p2cam.GetType().GetMethod("AddCommandBuffer", new Type[] { ceType2, cbBaseType });
                            if (ReferenceEquals(addCB, null)) addCB = typeof(Camera).GetMethod("AddCommandBuffer", new Type[] { ceType2, typeof(UnityEngine.Rendering.CommandBuffer) });
                        }
                        if (!ReferenceEquals(addCB, null))
                        {
                            addCB.Invoke(p2cam, new object[] { ev2, cbObj });
                            try { Debug.Log("[YonderMultiplayerMod] GIProxy_Deferred CB added to p2 BeforeLighting"); } catch { }
                        }
                        else
                        {
                            // last resort: p2cam.AddCommandBuffer with object cast
                            try
                            {
                                MethodInfo addMi2 = typeof(Camera).GetMethod("AddCommandBuffer");
                                if (!ReferenceEquals(addMi2, null))
                                {
                                    // Try via dynamic invoke with enum int + CommandBuffer
                                    // Use reflection to find overload with int
                                }
                            }
                            catch { }
                            try { Debug.Log("[YonderMultiplayerMod] GIProxy_Deferred AddCommandBuffer method not found"); } catch { }
                        }
                    }
                    else
                    {
                        try { Debug.Log("[YonderMultiplayerMod] CameraEvent type not found for GI"); } catch { }
                    }
                }
                catch (Exception ex2)
                {
                    try { Debug.Log(string.Format("[YonderMultiplayerMod] EnsureGIProxyCB add fail {0}:{1}", ex2.GetType().Name, ex2.Message)); } catch { }
                }
            }
            catch (Exception ex)
            {
                try { Debug.Log(string.Format("[YonderMultiplayerMod] EnsureGIProxyCB ex {0}:{1}", ex.GetType().Name, ex.Message)); } catch { }
            }
        }

        private static void CloneHBAO(Camera p1cam, Camera p2cam, GameObject p2go)
        {
            try
            {
                if (ReferenceEquals(p1cam, null) || ReferenceEquals(p2cam, null) || ReferenceEquals(p2go, null)) return;
                Type t = FindType("HBAO");
                if (ReferenceEquals(t, null)) { try { Debug.Log("[YonderMultiplayerMod] HBAO type not found"); } catch { } return; }
                Component src = GetComponentByType(p1cam, t);
                if (ReferenceEquals(src, null)) { try { Debug.Log("[YonderMultiplayerMod] HBAO src null"); } catch { } return; }
                Component existing = null;
                try { existing = p2go.GetComponent(t) as Component; } catch { existing = null; }
                if (!ReferenceEquals(existing, null))
                {
                    try { Behaviour b = existing as Behaviour; if (!ReferenceEquals(b, null)) b.enabled = true; } catch { }
                    return;
                }
                // check shader supported before cloning
                try
                {
                    FieldInfo fShader = t.GetField("hbaoShader", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    if (!ReferenceEquals(fShader, null))
                    {
                        object shaderObj = fShader.GetValue(src);
                        if (!ReferenceEquals(shaderObj, null))
                        {
                            PropertyInfo sup = shaderObj.GetType().GetProperty("isSupported", BindingFlags.Public | BindingFlags.Instance);
                            if (!ReferenceEquals(sup, null))
                            {
                                object supVal = sup.GetValue(shaderObj, null);
                                if (supVal is bool && !(bool)supVal)
                                {
                                    try { Debug.Log("[YonderMultiplayerMod] HBAO shader unsupported skip"); } catch { }
                                    return;
                                }
                            }
                        }
                    }
                }
                catch { }
                Component added = null;
                try
                {
                    MethodInfo addMi = typeof(GameObject).GetMethod("AddComponent", new Type[] { typeof(Type) });
                    if (!ReferenceEquals(addMi, null)) added = addMi.Invoke(p2go, new object[] { t }) as Component;
                    else added = p2go.AddComponent(t) as Component;
                }
                catch { try { added = p2go.AddComponent(t) as Component; } catch { added = null; } }
                if (ReferenceEquals(added, null)) return;
                // copy settings structs via field copy (4 serialized fields)
                string[] fields = new string[] { "m_GeneralSettings", "m_AOSettings", "m_ColorBleedingSettings", "m_BlurSettings", "hbaoShader" };
                for (int i = 0; i < fields.Length; i++)
                {
                    try
                    {
                        FieldInfo f = t.GetField(fields[i], BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                        if (ReferenceEquals(f, null)) continue;
                        object v = f.GetValue(src);
                        f.SetValue(added, v);
                    }
                    catch { }
                }
                try
                {
                    Behaviour b = added as Behaviour;
                    if (!ReferenceEquals(b, null)) b.enabled = true;
                }
                catch { }
                try { p2cam.depthTextureMode |= DepthTextureMode.Depth; } catch { }
                try { Debug.Log("[YonderMultiplayerMod] CloneHBAO added to p2"); } catch { }
            }
            catch (Exception ex)
            {
                try { Debug.Log(string.Format("[YonderMultiplayerMod] CloneHBAO ex {0}:{1}", ex.GetType().Name, ex.Message)); } catch { }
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
                    Type hbaoType = FindType("HBAO");
                    if (!ReferenceEquals(hbaoType, null) && !ReferenceEquals(go, null))
                    {
                        Component c2 = null;
                        try { c2 = go.GetComponent(hbaoType) as Component; } catch { c2 = null; }
                        if (!ReferenceEquals(c2, null))
                        {
                            Behaviour b2 = c2 as Behaviour;
                            if (!ReferenceEquals(b2, null) && b2.enabled) needDepth = true;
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

        public static bool HasP2PostProcess(Camera p2cam, GameObject p2go)
        {
            try
            {
                if (ReferenceEquals(p2cam, null) && ReferenceEquals(p2go, null)) return false;
                Type t = FindType("PP_JDoF");
                if (ReferenceEquals(t, null)) return false;
                Component c = null;
                try
                {
                    if (!ReferenceEquals(p2go, null)) c = p2go.GetComponent(t) as Component;
                    if (ReferenceEquals(c, null) && !ReferenceEquals(p2cam, null)) c = GetComponentByType(p2cam, t);
                }
                catch { c = null; }
                if (ReferenceEquals(c, null)) return false;
                Behaviour b = c as Behaviour;
                if (ReferenceEquals(b, null)) return false;
                try { return b.enabled; } catch { return false; }
            }
            catch { return false; }
        }

        public static bool HasP2PostProcess(Camera p2cam)
        {
            try
            {
                if (ReferenceEquals(p2cam, null)) return false;
                GameObject go = null;
                try { go = p2cam.gameObject; } catch { go = null; }
                return HasP2PostProcess(p2cam, go);
            }
            catch { return false; }
        }

        public static int GetCommandBufferCountForTest(Camera cam)
        {
            try { return GetCommandBufferCount(cam); } catch { return -1; }
        }

        public static void EnsureGIProxyCBForSync(Camera p2cam)
        {
            try { EnsureGIProxyCB(p2cam); } catch { }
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
            try
            {
                GameObject go = null;
                try { if (!ReferenceEquals(p2cam, null) && !ReferenceEquals(p2cam.gameObject, null)) go = p2cam.gameObject; } catch { go = null; }
                LogComparisonInternal(p1cam, p2cam, go);
            }
            catch { }
        }

        private static void LogComparisonInternal(Camera p1cam, Camera p2cam, GameObject p2go)
        {
            try
            {
                // p1cam comps (mantido para compat grep)
                try
                {
                    Component[] p1comps = null;
                    if (ReferenceEquals(p1cam, null))
                    {
                        try { Debug.Log("[YonderMultiplayerMod] P2PostMirror p1cam comps: null"); } catch { }
                    }
                    else
                    {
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
                        if (names.Length == 0) names = "(none)";
                        try { Debug.Log(string.Format("[YonderMultiplayerMod] P2PostMirror p1cam comps: {0}", names)); } catch { }
                    }
                }
                catch { }

                // p2cam comps
                try
                {
                    if (ReferenceEquals(p2cam, null) && ReferenceEquals(p2go, null))
                    {
                        try { Debug.Log("[YonderMultiplayerMod] P2PostMirror p2cam comps: null"); } catch { }
                    }
                    else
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
                        if (names2.Length == 0) names2 = "(none)";
                        try { Debug.Log(string.Format("[YonderMultiplayerMod] P2PostMirror p2cam comps: {0}", names2)); } catch { }
                    }
                }
                catch { }

                // comparativo settings + CommandBuffer count + Behaviour list
                try
                {
                    string p1Settings = "null";
                    string p2Settings = "null";
                    string p1Behaviours = "null";
                    string p2Behaviours = "null";
                    int p1CB = -1;
                    int p2CB = -1;
                    try { if (!ReferenceEquals(p1cam, null)) p1Settings = BuildSettingsString(p1cam); } catch { p1Settings = "err"; }
                    try { if (!ReferenceEquals(p2cam, null)) p2Settings = BuildSettingsString(p2cam); } catch { p2Settings = "err"; }
                    try { p1Behaviours = BuildBehavioursString(p1cam, null); } catch { p1Behaviours = "err"; }
                    try { p2Behaviours = BuildBehavioursString(p2cam, p2go); } catch { p2Behaviours = "err"; }
                    try { p1CB = GetCommandBufferCount(p1cam); } catch { p1CB = -1; }
                    try { p2CB = GetCommandBufferCount(p2cam); } catch { p2CB = -1; }
                    try { Debug.Log(string.Format("[YonderMultiplayerMod] P2PostMirror p1 settings: {0} | CB={1} | Behaviours=[{2}]", p1Settings, p1CB, p1Behaviours)); } catch { }
                    try { Debug.Log(string.Format("[YonderMultiplayerMod] P2PostMirror p2 settings: {0} | CB={1} | Behaviours=[{2}]", p2Settings, p2CB, p2Behaviours)); } catch { }
                    // diff hint
                    try
                    {
                        string diff = "";
                        if (ReferenceEquals(p1cam, null) || ReferenceEquals(p2cam, null)) diff = "one cam null";
                        else if (p1Settings == p2Settings) diff = "settings equal except rect/PP";
                        else diff = "settings diff see above";
                        Debug.Log(string.Format("[YonderMultiplayerMod] P2PostMirror compare p1 vs p2: {0}", diff));
                    }
                    catch { }
                    // extra PP presence quick grep
                    try
                    {
                        string pp1 = "PP_JDoF=" + HasPP(p1cam, "PP_JDoF").ToString() + " PP_PostLighting=" + HasPP(p1cam, "PP_PostLighting").ToString() + " HBAO=" + HasPP(p1cam, "HBAO").ToString();
                        string pp2 = "PP_JDoF=" + HasPP(p2cam, "PP_JDoF").ToString() + " PP_PostLighting=" + HasPP(p2cam, "PP_PostLighting").ToString() + " HBAO=" + HasPP(p2cam, "HBAO").ToString();
                        Debug.Log(string.Format("[YonderMultiplayerMod] P2PostMirror PP presence p1:[{0}] p2:[{1}]", pp1, pp2));
                    }
                    catch { }
                }
                catch { }
            }
            catch { }
        }

        private static bool HasPP(Camera cam, string typeName)
        {
            try
            {
                if (ReferenceEquals(cam, null)) return false;
                Type t = FindType(typeName);
                if (ReferenceEquals(t, null)) return false;
                Component c = GetComponentByType(cam, t);
                if (ReferenceEquals(c, null)) return false;
                Behaviour b = c as Behaviour;
                if (ReferenceEquals(b, null)) return true;
                try { return b.enabled; } catch { return true; }
            }
            catch { return false; }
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
