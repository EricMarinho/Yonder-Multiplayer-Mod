using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace YonderMultiplayerMod.Core
{
    /// <summary>
    /// Forca total IN_CONTROL para evitar o bug de agregacao do Rewired (P2 vaza no P1).
    /// Vanilla: playerCount=1, Player 0 agrega os 2 pads. Em IN_CONTROL cada pad
    /// é um InControl Device separado (ActiveDevice/Devices[i]).
    /// Trava em 4 pontos + enforcer em Plugin.Update.
    /// net35 Unity 5.6, sem referencia estatica a Rewired/InControl.
    /// </summary>
    public static class ForceInControl
    {
        private static bool _patched = false;
        private static readonly object _lock = new object();
        private const int IN_CONTROL = 1;
        private const string PrefsKey = "controllerSupportMode";
        private static bool _loggedForce = false;

        public static void EnsurePatched()
        {
            try
            {
                lock (_lock)
                {
                    if (_patched) return;
                    Harmony harmony = new Harmony("com.seuusuario.yondermultiplayer.forceincontrol");
                    try
                    {
                        PatchCoordinator.EnsureAssemblyPatched(harmony);
                    }
                    catch (Exception ex)
                    {
                        try { Debug.Log(string.Format("[YonderMultiplayerMod] ForceInControl PatchAll falhou: {0}: {1}", ex.GetType().Name, ex.Message)); } catch { }
                        try { PatchCoordinator.EnsureAssemblyPatched(harmony); } catch { }
                    }
                    _patched = true;
                    try { Debug.Log("[YonderMultiplayerMod] ForceInControl Harmony patches applied"); } catch { }
                    // garante PlayerPrefs já travado mesmo antes do primeiro InputController existir
                    try { PlayerPrefs.SetInt(PrefsKey, IN_CONTROL); PlayerPrefs.Save(); } catch { }
                }
            }
            catch { }
        }

        // Chamado de Plugin.Update (retry até InputController.instance existir)
        internal static void TryEnforce(string ctx)
        {
            try
            {
                bool need = false;
                int curMode = -1;
                bool useRewired = true;
                try
                {
                    var inst = InputController.instance;
                    if (ReferenceEquals(inst, null)) return;
                    try { curMode = (int)inst.GetControllerMode(); } catch { curMode = -1; }
                    try
                    {
                        FieldInfo f = typeof(InputController).GetField("bUseRewired", BindingFlags.Instance | BindingFlags.NonPublic);
                        if (!ReferenceEquals(f, null)) { object v = f.GetValue(inst); if (v is bool) useRewired = (bool)v; }
                    } catch { }
                    if (curMode != IN_CONTROL || useRewired) need = true;
                } catch { return; }
                if (!need) return;
                try
                {
                    var inst2 = InputController.instance;
                    if (!ReferenceEquals(inst2, null))
                    {
                        try { inst2.SetControllerMode((InputController.ControllerMode)IN_CONTROL); } catch { }
                        try
                        {
                            FieldInfo f2 = typeof(InputController).GetField("bUseRewired", BindingFlags.Instance | BindingFlags.NonPublic);
                            if (!ReferenceEquals(f2, null)) f2.SetValue(inst2, false);
                        } catch { }
                        try
                        {
                            FieldInfo fm = typeof(InputController).GetField("controllerMode", BindingFlags.Instance | BindingFlags.NonPublic);
                            if (!ReferenceEquals(fm, null)) fm.SetValue(inst2, (InputController.ControllerMode)IN_CONTROL);
                        } catch { }
                    }
                } catch { }
                try { PlayerPrefs.SetInt(PrefsKey, IN_CONTROL); PlayerPrefs.Save(); } catch { }
                try
                {
                    if (!_loggedForce) { _loggedForce = true; Debug.Log("[YonderMultiplayerMod] ForceInControl applied (" + ctx + ") -> IN_CONTROL"); }
                } catch { }
            } catch { }
        }
    }

    [HarmonyPatch(typeof(InputController), "InitInputs")]
    internal static class Patch_InputController_InitInputs_ForceInControl
    {
        static void Postfix(InputController __instance)
        {
            try
            {
                if (ReferenceEquals(__instance, null)) return;
                try { __instance.SetControllerMode((InputController.ControllerMode)1); } catch { }
                try
                {
                    FieldInfo f = typeof(InputController).GetField("bUseRewired", BindingFlags.Instance | BindingFlags.NonPublic);
                    if (!ReferenceEquals(f, null)) f.SetValue(__instance, false);
                } catch { }
                try
                {
                    FieldInfo fm = typeof(InputController).GetField("controllerMode", BindingFlags.Instance | BindingFlags.NonPublic);
                    if (!ReferenceEquals(fm, null)) fm.SetValue(__instance, (InputController.ControllerMode)1);
                } catch { }
                try { PlayerPrefs.SetInt("controllerSupportMode", 1); } catch { }
                try { Debug.Log("[YonderMultiplayerMod] ForceInControl InitInputs -> IN_CONTROL"); } catch { }
            } catch { }
        }
    }

    [HarmonyPatch(typeof(InputController), "SetControllerMode")]
    internal static class Patch_InputController_SetControllerMode_ForceInControl
    {
        static void Prefix(ref InputController.ControllerMode s)
        {
            try { s = (InputController.ControllerMode)1; } catch { }
        }
        static void Postfix(InputController __instance)
        {
            try
            {
                if (ReferenceEquals(__instance, null)) return;
                try
                {
                    FieldInfo f = typeof(InputController).GetField("bUseRewired", BindingFlags.Instance | BindingFlags.NonPublic);
                    if (!ReferenceEquals(f, null) && (bool)f.GetValue(__instance))
                        f.SetValue(__instance, false);
                } catch { }
                try
                {
                    FieldInfo fm = typeof(InputController).GetField("controllerMode", BindingFlags.Instance | BindingFlags.NonPublic);
                    if (!ReferenceEquals(fm, null))
                    {
                        object v = fm.GetValue(__instance);
                        if ((int)v != 1) fm.SetValue(__instance, (InputController.ControllerMode)1);
                    }
                } catch { }
            } catch { }
        }
    }

    [HarmonyPatch(typeof(OptionsController), "get_ControllerMode")]
    internal static class Patch_OptionsController_GetMode_ForceInControl
    {
        static void Postfix(ref InputController.ControllerMode __result)
        {
            try { __result = (InputController.ControllerMode)1; } catch { }
        }
    }

    [HarmonyPatch(typeof(OptionsController), "set_ControllerMode")]
    internal static class Patch_OptionsController_SetMode_ForceInControl
    {
        static bool Prefix(InputController.ControllerMode value)
        {
            try
            {
                try { PlayerPrefs.SetInt("controllerSupportMode", 1); PlayerPrefs.Save(); } catch { }
                try
                {
                    var inst = InputController.instance;
                    if (!ReferenceEquals(inst, null)) inst.SetControllerMode((InputController.ControllerMode)1);
                } catch { }
                try { Debug.Log("[YonderMultiplayerMod] ForceInControl OptionsController.ControllerMode locked to IN_CONTROL (tentativa " + value + " bloqueada)"); } catch { }
            } catch { }
            return false;
        }
    }

    [HarmonyPatch(typeof(UIMenu_OptionsControls), "OnControllerMode")]
    internal static class Patch_UIMenu_OptionsControls_OnControllerMode_Block
    {
        static bool Prefix()
        {
            try { Debug.Log("[YonderMultiplayerMod] ForceInControl slider OnControllerMode bloqueado (IN_CONTROL travado)"); } catch { }
            return false;
        }
    }

    [HarmonyPatch(typeof(UIMenu_OptionsControls), "InitMenu")]
    internal static class Patch_UIMenu_OptionsControls_InitMenu_ForceText
    {
        static void Postfix(UIMenu_OptionsControls __instance)
        {
            try
            {
                if (ReferenceEquals(__instance, null)) return;
                // O slider foi criado em InitMenu com GetControllerMode() (já postfixado para 1),
                // mas garante texto correto caso o vanilla tenha cacheado.
                try { PlayerPrefs.SetInt("controllerSupportMode", 1); } catch { }
                // Força o texto via reflexão no slider recém-criado: chama UpdateControllerModeText
                try
                {
                    MethodInfo m = typeof(UIMenu_OptionsControls).GetMethod("UpdateControllerModeText", BindingFlags.Instance | BindingFlags.NonPublic);
                    if (!ReferenceEquals(m, null)) m.Invoke(__instance, new object[] { null });
                } catch { }
            } catch { }
        }
    }
}
