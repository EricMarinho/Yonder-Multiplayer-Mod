using System;
using System.Reflection;
using System.Text;
using UnityEngine;

namespace YonderMultiplayerMod.Core
{
    /// <summary>
    /// Diagnostico do vazamento de iluminacao P1->P2 (somente leitura, nada permanente).
    /// F3 = despeja: GI lightBuffer singleton (tamanho vs viewport), qual textura _GIProxyLighting
    /// cada fog (P1/P2) amostra (mesma instancia = caminho do leak), _VPMatrixSet por camera,
    /// keywords ENABLE_GI/AO, lista de Lights com distancia ate P1cam e P2cam, e LanternLights do P1.
    /// Tudo logado, nada permanente. net35 Unity 5.6 CLR2 — sem ?. , sem interpolacao, sem LINQ.
    /// </summary>
    public static class P2LightDiag
    {
        public static string Dump(BepInEx.Logging.ManualLogSource logger)
        {
            StringBuilder sb = new StringBuilder();
            try
            {
                sb.Append("lightDiag:");
                bool p2Active = false;
                try { p2Active = PlayerRegistry.IsP2Active; } catch { p2Active = false; }
                sb.Append(string.Format(" p2Active={0}", p2Active));

                Camera p1 = ResolveP1Camera();
                Camera p2 = null;
                try { p2 = SplitScreen.GetP2Camera(); } catch { p2 = null; }
                sb.Append(string.Format(" p1={0} p2={1}",
                    ReferenceEquals(p1, null) ? "null" : p1.GetInstanceID().ToString(),
                    ReferenceEquals(p2, null) ? "null" : p2.GetInstanceID().ToString()));
                try
                {
                    if (!ReferenceEquals(p1, null))
                    {
                        Vector3 pp = p1.transform.position;
                        Rect pr = p1.pixelRect;
                        sb.Append(string.Format(" p1pos={0:F1},{1:F1},{2:F1} p1px={3:F0}x{4:F0}", pp.x, pp.y, pp.z, pr.width, pr.height));
                    }
                }
                catch { }
                try
                {
                    if (!ReferenceEquals(p2, null))
                    {
                        Vector3 pp2 = p2.transform.position;
                        Rect pr2 = p2.pixelRect;
                        sb.Append(string.Format(" p2pos={0:F1},{1:F1},{2:F1} p2px={3:F0}x{4:F0}", pp2.x, pp2.y, pp2.z, pr2.width, pr2.height));
                    }
                }
                catch { }
                try { sb.Append(string.Format(" screen={0}x{1}", Screen.width, Screen.height)); } catch { }

                sb.Append(DumpGIBuffer());
                sb.Append(DumpFog(p1, p2));
                sb.Append(DumpKeywords());
                sb.Append(DumpLights(p1, p2));
                sb.Append(DumpLantern());
            }
            catch { try { sb.Append(" err"); } catch { } }
            string out_ = sb.ToString();
            try { if (!ReferenceEquals(logger, null)) logger.LogInfo("[YonderMultiplayerMod] F3 " + out_); } catch { }
            try { Debug.Log("[YonderMultiplayerMod] F3 " + out_); } catch { }
            return out_;
        }

        private static string DumpGIBuffer()
        {
            StringBuilder sb = new StringBuilder();
            try
            {
                sb.Append(" | gi:");
                Type t = P2PostMirror.FindType("GIProxy_Deferred");
                if (ReferenceEquals(t, null)) { sb.Append(" type-null"); return sb.ToString(); }
                FieldInfo fInst = t.GetField("instance", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                object inst = null;
                try { if (!ReferenceEquals(fInst, null)) inst = fInst.GetValue(null); } catch { inst = null; }
                if (ReferenceEquals(inst, null)) { sb.Append(" instance-null"); return sb.ToString(); }
                try
                {
                    FieldInfo fBuf = t.GetField("m_LightBuffer", BindingFlags.NonPublic | BindingFlags.Instance);
                    object buf = null;
                    try { if (!ReferenceEquals(fBuf, null)) buf = fBuf.GetValue(inst); } catch { buf = null; }
                    RenderTexture rt = buf as RenderTexture;
                    if (ReferenceEquals(rt, null)) sb.Append(" lightBuf=null");
                    else sb.Append(string.Format(" lightBuf={0}x{1} fmt={2} id={3}", rt.width, rt.height, rt.format, rt.GetInstanceID()));
                }
                catch { sb.Append(" lightBuf=err"); }
                try
                {
                    FieldInfo fHalf = t.GetField("m_halfRes", BindingFlags.NonPublic | BindingFlags.Instance);
                    if (!ReferenceEquals(fHalf, null)) sb.Append(string.Format(" halfRes={0}", fHalf.GetValue(inst)));
                }
                catch { }
                try
                {
                    FieldInfo fSample = t.GetField("m_sampleIndex", BindingFlags.NonPublic | BindingFlags.Instance);
                    if (!ReferenceEquals(fSample, null)) sb.Append(string.Format(" sample={0}", fSample.GetValue(inst)));
                }
                catch { }
                // GIProxy (nao-deferred) ligado?
                try
                {
                    Type gi = P2PostMirror.FindType("GIProxy");
                    if (!ReferenceEquals(gi, null))
                    {
                        FieldInfo fg = gi.GetField("instance", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                        object ginst = null;
                        try { if (!ReferenceEquals(fg, null)) ginst = fg.GetValue(null); } catch { ginst = null; }
                        if (ReferenceEquals(ginst, null)) sb.Append(" gi=null");
                        else
                        {
                            MethodInfo mi = gi.GetMethod("IsGISystemEnabled", BindingFlags.Public | BindingFlags.Instance);
                            object v = null;
                            try { if (!ReferenceEquals(mi, null)) v = mi.Invoke(ginst, null); } catch { v = null; }
                            sb.Append(string.Format(" giEnabled={0}", v is bool ? ((bool)v).ToString() : "?"));
                        }
                    }
                }
                catch { }
            }
            catch { try { sb.Append(" err"); } catch { } }
            return sb.ToString();
        }

        private static string DumpFog(Camera p1, Camera p2)
        {
            StringBuilder sb = new StringBuilder();
            try
            {
                sb.Append(" | fog:");
                sb.Append(DumpOneFog(p1, "P1"));
                sb.Append(DumpOneFog(p2, "P2"));
            }
            catch { try { sb.Append(" err"); } catch { } }
            return sb.ToString();
        }

        private static string DumpOneFog(Camera cam, string who)
        {
            StringBuilder sb = new StringBuilder();
            try
            {
                if (ReferenceEquals(cam, null)) { sb.Append(string.Format(" {0}=null", who)); return sb.ToString(); }
                Component fog = FindPostLighting(cam);
                if (ReferenceEquals(fog, null)) { sb.Append(string.Format(" {0}=no-fog", who)); return sb.ToString(); }
                Type t = fog.GetType();
                sb.Append(string.Format(" {0}=fog", who));
                try
                {
                    Behaviour b = fog as Behaviour;
                    if (!ReferenceEquals(b, null)) sb.Append(string.Format(" en={0}", b.enabled));
                }
                catch { }
                try
                {
                    FieldInfo fGI = t.GetField("bGICompSet", BindingFlags.NonPublic | BindingFlags.Instance);
                    if (!ReferenceEquals(fGI, null)) sb.Append(string.Format(" gi={0}", fGI.GetValue(fog)));
                    FieldInfo fAO = t.GetField("bAOCompSet", BindingFlags.NonPublic | BindingFlags.Instance);
                    if (!ReferenceEquals(fAO, null)) sb.Append(string.Format(" ao={0}", fAO.GetValue(fog)));
                }
                catch { }
                try
                {
                    FieldInfo fMat = t.GetField("fogMaterialInst", BindingFlags.NonPublic | BindingFlags.Instance);
                    object m = null;
                    try { if (!ReferenceEquals(fMat, null)) m = fMat.GetValue(fog); } catch { m = null; }
                    Material mat = m as Material;
                    if (ReferenceEquals(mat, null)) sb.Append(" mat=null");
                    else
                    {
                        sb.Append(string.Format(" matId={0}", mat.GetInstanceID()));
                        try
                        {
                            Texture gt = mat.GetTexture("_GIProxyLighting");
                            sb.Append(string.Format(" giTex={0}", ReferenceEquals(gt, null) ? "null" : string.Format("{0}x{1} id={2}", gt.width, gt.height, gt.GetInstanceID())));
                        }
                        catch { sb.Append(" giTex=err"); }
                        try
                        {
                            Matrix4x4 vp = mat.GetMatrix("_VPMatrixSet");
                            sb.Append(string.Format(" vp=({0:F1},{1:F1},{2:F1})", vp.m03, vp.m13, vp.m23));
                        }
                        catch { sb.Append(" vp=err"); }
                    }
                }
                catch { sb.Append(" mat=err"); }
            }
            catch { try { sb.Append(string.Format(" {0}=err", who)); } catch { } }
            return sb.ToString();
        }

        private static Component FindPostLighting(Camera cam)
        {
            try
            {
                if (ReferenceEquals(cam, null)) return null;
                Type t = P2PostMirror.FindType("PP_PostLighting");
                Component[] comps = null;
                try { comps = cam.gameObject.GetComponentsInChildren<Component>(true); } catch { comps = null; }
                if (ReferenceEquals(comps, null)) return null;
                for (int i = 0; i < comps.Length; i++)
                {
                    try
                    {
                        Component c = comps[i];
                        if (ReferenceEquals(c, null)) continue;
                        if (!ReferenceEquals(t, null) && t.IsInstanceOfType(c)) return c;
                        try { if (c.GetType().Name.IndexOf("PostLighting") >= 0) return c; } catch { }
                    }
                    catch { }
                }
            }
            catch { }
            return null;
        }

        private static string DumpKeywords()
        {
            StringBuilder sb = new StringBuilder();
            try
            {
                sb.Append(" | kw:");
                string[] keys = new string[] { "ENABLE_GI", "ENABLE_AO" };
                for (int i = 0; i < keys.Length; i++)
                {
                    try { sb.Append(string.Format(" {0}={1}", keys[i], Shader.IsKeywordEnabled(keys[i]) ? "ON" : "OFF")); } catch { }
                }
            }
            catch { }
            return sb.ToString();
        }

        private static string DumpLights(Camera p1, Camera p2)
        {
            StringBuilder sb = new StringBuilder();
            try
            {
                sb.Append(" | lights:");
                Light[] all = null;
                try { all = UnityEngine.Object.FindObjectsOfType(typeof(Light)) as Light[]; } catch { all = null; }
                if (ReferenceEquals(all, null)) { sb.Append(" null"); return sb.ToString(); }
                int enabled = 0;
                for (int i = 0; i < all.Length; i++)
                {
                    try { if (!ReferenceEquals(all[i], null) && all[i].enabled) enabled++; } catch { }
                }
                sb.Append(string.Format(" total={0} enabled={1}", all.Length, enabled));
                Vector3 p1pos = Vector3.zero;
                Vector3 p2pos = Vector3.zero;
                bool hasP1 = false;
                bool hasP2 = false;
                try { if (!ReferenceEquals(p1, null)) { p1pos = p1.transform.position; hasP1 = true; } } catch { }
                try { if (!ReferenceEquals(p2, null)) { p2pos = p2.transform.position; hasP2 = true; } } catch { }
                // 5 mais proximas do P2 (ou do P1 se P2 ausente)
                Vector3 anchor = hasP2 ? p2pos : p1pos;
                bool hasAnchor = hasP2 || hasP1;
                if (hasAnchor)
                {
                    // selecao simples O(n*5) sem LINQ/ordenacao
                    for (int k = 0; k < 5; k++)
                    {
                        Light best = null;
                        float bestD = float.MaxValue;
                        for (int i = 0; i < all.Length; i++)
                        {
                            try
                            {
                                Light l = all[i];
                                if (ReferenceEquals(l, null) || !l.enabled) continue;
                                if (IsAlreadyListed(l, k)) continue;
                                float d = (l.transform.position - anchor).sqrMagnitude;
                                if (d < bestD) { bestD = d; best = l; }
                            }
                            catch { }
                        }
                        if (ReferenceEquals(best, null)) break;
                        try
                        {
                            Vector3 lp = best.transform.position;
                            string d1 = hasP1 ? ((lp - p1pos).magnitude).ToString("F1") : "?";
                            string d2 = hasP2 ? ((lp - p2pos).magnitude).ToString("F1") : "?";
                            string nm = best.gameObject.name;
                            if (nm != null && nm.Length > 24) nm = nm.Substring(0, 24);
                            string holder = "?";
                            try { holder = HolderPath(best.gameObject); } catch { holder = "?"; }
                            sb.Append(string.Format(" [{0} {1} @{2} dP1={3} dP2={4} i={5:F2} r={6:F0}]", nm, best.type, holder, d1, d2, best.intensity, best.range));
                            NoteListed(best);
                        }
                        catch { }
                    }
                    ClearListed();
                }
            }
            catch { try { sb.Append(" err"); } catch { } }
            return sb.ToString();
        }

        private static readonly System.Collections.Generic.List<int> s_listed = new System.Collections.Generic.List<int>();

        private static bool IsAlreadyListed(Light l, int k)
        {
            try
            {
                if (k <= 0) return false;
                int id = l.GetInstanceID();
                return s_listed.Contains(id);
            }
            catch { return false; }
        }

        private static void NoteListed(Light l)
        {
            try { s_listed.Add(l.GetInstanceID()); } catch { }
        }

        private static void ClearListed()
        {
            try { s_listed.Clear(); } catch { }
        }

        // Caminho curto do holder (ate 3 niveis) para identificar duplicatas fantasmas.
        private static string HolderPath(GameObject go)
        {
            try
            {
                if (ReferenceEquals(go, null)) return "?";
                string path = "";
                try
                {
                    string n0 = go.name;
                    if (n0 != null && n0.Length > 28) n0 = n0.Substring(0, 28);
                    path = n0;
                }
                catch { path = "?"; }
                try
                {
                    Transform t = go.transform;
                    for (int i = 0; i < 2; i++)
                    {
                        if (ReferenceEquals(t, null)) break;
                        Transform p = t.parent;
                        if (ReferenceEquals(p, null)) break;
                        string pn = p.gameObject.name;
                        if (pn != null && pn.Length > 28) pn = pn.Substring(0, 28);
                        path = pn + "/" + path;
                        t = p;
                    }
                }
                catch { }
                return path;
            }
            catch { return "?"; }
        }

        private static string DumpLantern()
        {
            StringBuilder sb = new StringBuilder();
            try
            {
                sb.Append(" | lantern:");
                PlayerController pc = null;
                try { pc = PlayerController.instance; } catch { pc = null; }
                if (ReferenceEquals(pc, null)) { sb.Append(" p1-null"); return sb.ToString(); }
                try
                {
                    Light[] lan = pc.LanternLights;
                    if (ReferenceEquals(lan, null)) sb.Append(" null");
                    else
                    {
                        sb.Append(string.Format(" n={0}", lan.Length));
                        for (int i = 0; i < lan.Length && i < 3; i++)
                        {
                            try
                            {
                                if (ReferenceEquals(lan[i], null)) sb.Append(" [null]");
                                else sb.Append(string.Format(" [en={0} i={1:F2} r={2:F0}]", lan[i].enabled, lan[i].intensity, lan[i].range));
                            }
                            catch { }
                        }
                    }
                }
                catch { sb.Append(" err"); }
                try { sb.Append(string.Format(" holding={0}", pc.IsHoldingLantern())); } catch { }
            }
            catch { try { sb.Append(" err"); } catch { } }
            return sb.ToString();
        }

        private static Camera ResolveP1Camera()
        {
            Camera cam = null;
            try
            {
                try
                {
                    CameraController cc = CameraController.instance;
                    if (!ReferenceEquals(cc, null))
                    {
                        MethodInfo gm = cc.GetType().GetMethod("GetViewCamera", BindingFlags.Public | BindingFlags.Instance);
                        if (!ReferenceEquals(gm, null))
                        {
                            object v = gm.Invoke(cc, null);
                            if (v is Camera) cam = (Camera)v;
                        }
                    }
                }
                catch { cam = null; }
                if (ReferenceEquals(cam, null))
                {
                    try { cam = Camera.main; } catch { cam = null; }
                }
            }
            catch { cam = null; }
            return cam;
        }
    }
}

