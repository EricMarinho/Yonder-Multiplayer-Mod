using System;
using System.Reflection;
using System.Text;
using UnityEngine;

namespace YonderMultiplayerMod.Core
{
    /// <summary>
    /// Diagnostico da agua (somente-agua, mesmo bioma). Teclas temporarias reversiveis:
    /// F4 = liga/desliga PP_PostLighting nas DUAS cameras (teste fog real, diferente de P2FullBloomFog=false).
    /// F5 = cicla oceano: normal -> escondido -> opaco -> normal.
    /// F6 estendido = despeja oceanMat (shader, queue, passes, keywords, _OceanScroll, alpha) + renderers + depthTextureMode.
    /// Tudo logado, nada permanente. net35 Unity 5.6 CLR2 — sem ?. , sem interpolacao, sem LINQ.
    /// </summary>
    public static class P2WaterDiag
    {
        private static bool _fogOff = false;
        private static int _oceanState = 0;
        private static bool _oceanRendererWasEnabled = true;
        private static int _oceanOrigQueue = -1;
        private static string _oceanOrigKeywords = null;
        private static Color _oceanOrigColor = Color.white;
        private static bool _oceanHasColorProp = false;

        public static void ToggleFogBoth(BepInEx.Logging.ManualLogSource logger)
        {
            try
            {
                _fogOff = !_fogOff;
                int changed = 0;
                int total = 0;
                Type t = P2PostMirror.FindType("PP_PostLighting");
                Camera[] cams = new Camera[2];
                try { cams[0] = ResolveP1Camera(); } catch { cams[0] = null; }
                try { cams[1] = SplitScreen.GetP2Camera(); } catch { cams[1] = null; }
                for (int i = 0; i < 2; i++)
                {
                    try
                    {
                        Camera cam = cams[i];
                        if (ReferenceEquals(cam, null)) continue;
                        GameObject go = null;
                        try { go = cam.gameObject; } catch { go = null; }
                        if (ReferenceEquals(go, null)) continue;
                        Component[] comps = null;
                        try { comps = go.GetComponentsInChildren<Component>(true); } catch { comps = null; }
                        if (ReferenceEquals(comps, null)) continue;
                        for (int j = 0; j < comps.Length; j++)
                        {
                            try
                            {
                                Component c = comps[j];
                                if (ReferenceEquals(c, null)) continue;
                                bool match = false;
                                try
                                {
                                    if (!ReferenceEquals(t, null) && t.IsInstanceOfType(c)) match = true;
                                    else if (c.GetType().Name.IndexOf("PostLighting") >= 0) match = true;
                                }
                                catch { match = false; }
                                if (!match) continue;
                                total++;
                                Behaviour b = c as Behaviour;
                                if (!ReferenceEquals(b, null))
                                {
                                    b.enabled = _fogOff ? false : true;
                                    changed++;
                                }
                            }
                            catch { }
                        }
                    }
                    catch { }
                }
                try
                {
                    string msg = string.Format("[YonderMultiplayerMod] F4 fog both -> {0} (matched={1} changed={2})", _fogOff ? "OFF" : "ON", total, changed);
                    if (!ReferenceEquals(logger, null)) logger.LogInfo(msg);
                    try { Debug.Log(msg); } catch { }
                }
                catch { }
            }
            catch { }
        }

        public static void CycleOcean(BepInEx.Logging.ManualLogSource logger)
        {
            try
            {
                _oceanState = (_oceanState + 1) % 3;
                object wfx = GetWfx();
                GameObject ocean = GetOceanGO(wfx);
                if (ReferenceEquals(ocean, null))
                {
                    string m0 = "[YonderMultiplayerMod] F5 ocean -> oceanRef null, sem efeito";
                    try { if (!ReferenceEquals(logger, null)) logger.LogInfo(m0); } catch { }
                    try { Debug.Log(m0); } catch { }
                    _oceanState = 0;
                    return;
                }
                Renderer r = null;
                try { r = ocean.GetComponent<Renderer>(); } catch { r = null; }
                if (ReferenceEquals(r, null))
                {
                    try { r = ocean.GetComponentInChildren<Renderer>(); } catch { r = null; }
                }
                Material mat = GetOceanMat(wfx);
                if (_oceanState == 1)
                {
                    // escondido
                    try
                    {
                        if (!ReferenceEquals(r, null))
                        {
                            _oceanRendererWasEnabled = r.enabled;
                            r.enabled = false;
                        }
                    }
                    catch { }
                }
                else if (_oceanState == 2)
                {
                    // opaco: reexibe e forca alpha=1 + queue opaca, guardando originais
                    try
                    {
                        if (!ReferenceEquals(r, null)) r.enabled = true;
                    }
                    catch { }
                    try
                    {
                        if (!ReferenceEquals(mat, null))
                        {
                            try { _oceanOrigQueue = mat.renderQueue; } catch { _oceanOrigQueue = -1; }
                            try { _oceanOrigKeywords = string.Join(",", mat.shaderKeywords); } catch { _oceanOrigKeywords = null; }
                            if (mat.HasProperty("_Color"))
                            {
                                try
                                {
                                    _oceanOrigColor = mat.GetColor("_Color");
                                    _oceanHasColorProp = true;
                                    Color c = _oceanOrigColor;
                                    c.a = 1f;
                                    mat.SetColor("_Color", c);
                                }
                                catch { _oceanHasColorProp = false; }
                            }
                            else _oceanHasColorProp = false;
                            try { mat.renderQueue = 2000; } catch { }
                        }
                    }
                    catch { }
                }
                else
                {
                    // restaura normal
                    try
                    {
                        if (!ReferenceEquals(r, null)) r.enabled = _oceanRendererWasEnabled;
                    }
                    catch { }
                    try
                    {
                        if (!ReferenceEquals(mat, null))
                        {
                            if (_oceanOrigQueue >= 0)
                            {
                                try { mat.renderQueue = _oceanOrigQueue; } catch { }
                            }
                            if (_oceanHasColorProp)
                            {
                                try { mat.SetColor("_Color", _oceanOrigColor); } catch { }
                            }
                        }
                    }
                    catch { }
                }
                string[] names = new string[] { "NORMAL", "HIDDEN", "OPAQUE" };
                string st = names[_oceanState];
                string extra = "";
                try
                {
                    if (_oceanState == 2 && !_oceanHasColorProp) extra = " (sem prop _Color: so queue 2000)";
                }
                catch { }
                string msg = string.Format("[YonderMultiplayerMod] F5 ocean -> {0}{1}", st, extra);
                try { if (!ReferenceEquals(logger, null)) logger.LogInfo(msg); } catch { }
                try { Debug.Log(msg); } catch { }
            }
            catch { }
        }

        public static string DumpOcean()
        {
            StringBuilder sb = new StringBuilder();
            try
            {
                sb.Append("oceanDiag:");
                object wfx = GetWfx();
                if (ReferenceEquals(wfx, null)) { sb.Append(" wfx-null"); return sb.ToString(); }
                GameObject ocean = GetOceanGO(wfx);
                if (ReferenceEquals(ocean, null)) { sb.Append(" ocean-null"); return sb.ToString(); }
                try { Vector3 p = ocean.transform.position; sb.Append(string.Format(" pos={0:F1},{1:F1},{2:F1}", p.x, p.y, p.z)); } catch { }
                Renderer r = null;
                try { r = ocean.GetComponent<Renderer>(); } catch { r = null; }
                if (ReferenceEquals(r, null))
                {
                    try { r = ocean.GetComponentInChildren<Renderer>(); } catch { r = null; }
                }
                try { sb.Append(string.Format(" renderer={0}", ReferenceEquals(r, null) ? "null" : r.enabled.ToString())); } catch { }
                try
                {
                    if (!ReferenceEquals(r, null))
                    {
                        Bounds b = r.bounds;
                        sb.Append(string.Format(" bounds={0:F0},{1:F0},{2:F0}", b.size.x, b.size.y, b.size.z));
                    }
                }
                catch { }
                Material mat = GetOceanMat(wfx);
                if (ReferenceEquals(mat, null)) { sb.Append(" mat-null"); }
                else
                {
                    try
                    {
                        string sh = "null";
                        try { if (!ReferenceEquals(mat.shader, null)) sh = mat.shader.name; } catch { sh = "err"; }
                        sb.Append(string.Format(" shader={0}", sh));
                    }
                    catch { }
                    try { sb.Append(string.Format(" queue={0}", mat.renderQueue)); } catch { }
                    try { sb.Append(string.Format(" passes={0}", mat.passCount)); } catch { }
                    try
                    {
                        string kw = string.Join(",", mat.shaderKeywords);
                        if (kw == null) kw = "";
                        if (kw.Length > 160) kw = kw.Substring(0, 160);
                        sb.Append(string.Format(" kw=[{0}]", kw));
                    }
                    catch { }
                    try
                    {
                        Vector2 sc = (Vector2)GetWfxField(wfx, "oceanScrollRate", typeof(Vector2));
                        sb.Append(string.Format(" scroll={0:F3},{1:F3}", sc.x, sc.y));
                    }
                    catch { sb.Append(" scroll=err"); }
                    try
                    {
                        if (mat.HasProperty("_Color"))
                        {
                            Color c = mat.GetColor("_Color");
                            sb.Append(string.Format(" color={0:F2},{1:F2},{2:F2},{3:F2}", c.r, c.g, c.b, c.a));
                        }
                        else sb.Append(" no-_Color");
                    }
                    catch { sb.Append(" color=err"); }
                }
                try
                {
                    Camera p1 = ResolveP1Camera();
                    Camera p2 = null;
                    try { p2 = SplitScreen.GetP2Camera(); } catch { p2 = null; }
                    string d1 = ReferenceEquals(p1, null) ? "null" : p1.depthTextureMode.ToString();
                    string d2 = ReferenceEquals(p2, null) ? "null" : p2.depthTextureMode.ToString();
                    sb.Append(string.Format(" dtmP1={0} dtmP2={1}", d1, d2));
                }
                catch { }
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

        private static object GetWfx()
        {
            try
            {
                Type t = Type.GetType("WorldFXController, Assembly-CSharp");
                if (ReferenceEquals(t, null))
                {
                    try { t = P2PostMirror.FindType("WorldFXController"); } catch { t = null; }
                }
                if (ReferenceEquals(t, null)) return null;
                try
                {
                    FieldInfo f = t.GetField("instance", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                    if (!ReferenceEquals(f, null))
                    {
                        object v = f.GetValue(null);
                        if (!ReferenceEquals(v, null)) return v;
                    }
                }
                catch { }
                try
                {
                    PropertyInfo p = t.GetProperty("instance", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                    if (!ReferenceEquals(p, null)) return p.GetValue(null, null);
                }
                catch { }
            }
            catch { }
            return null;
        }

        private static GameObject GetOceanGO(object wfx)
        {
            try
            {
                if (ReferenceEquals(wfx, null)) return null;
                FieldInfo f = wfx.GetType().GetField("oceanRef", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance);
                if (ReferenceEquals(f, null)) return null;
                return f.GetValue(wfx) as GameObject;
            }
            catch { return null; }
        }

        private static Material GetOceanMat(object wfx)
        {
            try
            {
                if (ReferenceEquals(wfx, null)) return null;
                FieldInfo f = wfx.GetType().GetField("oceanMat", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance);
                if (ReferenceEquals(f, null)) return null;
                return f.GetValue(wfx) as Material;
            }
            catch { return null; }
        }

        private static object GetWfxField(object wfx, string name, Type expect)
        {
            try
            {
                if (ReferenceEquals(wfx, null)) return null;
                FieldInfo f = wfx.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance);
                if (ReferenceEquals(f, null)) return null;
                return f.GetValue(wfx);
            }
            catch { return null; }
        }
    }
}
