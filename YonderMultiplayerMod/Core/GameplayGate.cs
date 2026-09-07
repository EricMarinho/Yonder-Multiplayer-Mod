using System;
using System.Reflection;
using UnityEngine;

namespace YonderMultiplayerMod.Core
{
    public static class GameplayGate
    {
        public static bool IsGameplayReady()
        {
            try
            {
                bool p1Avail = false;
                try { p1Avail = PlayerRegistry.IsP1Available; } catch { p1Avail = false; }
                if (!p1Avail) return false;

                Type gcType = Type.GetType("GameController, Assembly-CSharp");
                if (ReferenceEquals(gcType, null)) return false;

                object inst = null;
                try
                {
                    FieldInfo instField = gcType.GetField("instance", BindingFlags.Public | BindingFlags.Static);
                    if (!ReferenceEquals(instField, null)) inst = instField.GetValue(null);
                    else
                    {
                        PropertyInfo instProp = gcType.GetProperty("instance", BindingFlags.Public | BindingFlags.Static);
                        if (!ReferenceEquals(instProp, null)) inst = instProp.GetValue(null, null);
                    }
                }
                catch { inst = null; }

                if (ReferenceEquals(inst, null))
                {
                    try { inst = GameController.instance; } catch { inst = null; }
                }

                if (ReferenceEquals(inst, null)) return false;

                MethodInfo getState = gcType.GetMethod("GetGameState", BindingFlags.Public | BindingFlags.Instance);
                if (ReferenceEquals(getState, null)) return false;

                object state = null;
                try { state = getState.Invoke(inst, null); } catch { state = null; }
                if (ReferenceEquals(state, null)) return false;

                string s = "";
                try { s = state.ToString(); } catch { s = ""; }
                if (s != "GAME") return false;

                bool cine = false;
                try { cine = IsCinematicActive(); } catch { cine = false; }
                if (cine) return false;

                return true;
            }
            catch
            {
                return false;
            }
        }

        private static bool IsCinematicActive()
        {
            try
            {
                Type ccType = Type.GetType("CameraController, Assembly-CSharp");
                if (ReferenceEquals(ccType, null)) return false;
                object ccInst = null;
                try
                {
                    FieldInfo fInst = ccType.GetField("instance", BindingFlags.Public | BindingFlags.Static);
                    if (!ReferenceEquals(fInst, null)) ccInst = fInst.GetValue(null);
                    else
                    {
                        PropertyInfo instProp = ccType.GetProperty("instance", BindingFlags.Public | BindingFlags.Static);
                        if (!ReferenceEquals(instProp, null)) ccInst = instProp.GetValue(null, null);
                    }
                }
                catch { ccInst = null; }
                if (ReferenceEquals(ccInst, null))
                {
                    try { ccInst = CameraController.instance; } catch { ccInst = null; }
                }
                if (ReferenceEquals(ccInst, null)) return false;

                string[] fieldNames = new string[] { "cinematicCameraRig", "cinematicRig", "cinematicCamera", "cutsceneRig", "cutsceneCameraRig", "CinematicCameraRig" };
                for (int i = 0; i < fieldNames.Length; i++)
                {
                    try
                    {
                        FieldInfo f = ccType.GetField(fieldNames[i], BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                        if (ReferenceEquals(f, null)) continue;
                        object rig = f.GetValue(ccInst);
                        if (ReferenceEquals(rig, null)) continue;
                        GameObject go = null;
                        if (rig is GameObject)
                        {
                            go = (GameObject)rig;
                        }
                        else if (rig is Component)
                        {
                            Component c = (Component)rig;
                            try { go = c.gameObject; } catch { go = null; }
                            try
                            {
                                PropertyInfo enProp = c.GetType().GetProperty("enabled");
                                if (!ReferenceEquals(enProp, null))
                                {
                                    object v = enProp.GetValue(c, null);
                                    if (v is bool)
                                    {
                                        bool en = (bool)v;
                                        if (!en) continue;
                                    }
                                }
                            }
                            catch { }
                        }
                        else if (rig is Transform)
                        {
                            Transform t = (Transform)rig;
                            try { go = t.gameObject; } catch { go = null; }
                        }
                        if (!ReferenceEquals(go, null))
                        {
                            bool active = false;
                            try { active = go.activeInHierarchy; } catch { active = false; }
                            if (active) return true;
                        }
                    }
                    catch { }
                }
                for (int i = 0; i < fieldNames.Length; i++)
                {
                    try
                    {
                        PropertyInfo p = ccType.GetProperty(fieldNames[i], BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                        if (ReferenceEquals(p, null)) continue;
                        object rig = p.GetValue(ccInst, null);
                        if (ReferenceEquals(rig, null)) continue;
                        GameObject go = null;
                        if (rig is GameObject) go = (GameObject)rig;
                        else if (rig is Component) { Component c = (Component)rig; try { go = c.gameObject; } catch { go = null; } }
                        else if (rig is Transform) { Transform t = (Transform)rig; try { go = t.gameObject; } catch { go = null; } }
                        if (!ReferenceEquals(go, null))
                        {
                            bool active = false;
                            try { active = go.activeInHierarchy; } catch { active = false; }
                            if (active) return true;
                        }
                    }
                    catch { }
                }
            }
            catch { }
            return false;
        }
    }
}
