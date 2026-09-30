using System;
using UnityEngine;
using HarmonyLib;

namespace YonderMultiplayerMod.Core
{
    public static class P2DialoguePatch
    {
        private static bool _patched = false;
        private static readonly object _lock = new object();

        // Optional direct injection for testing; otherwise resolved via Plugin.Instance reflection fallback
        private static IInputSource _injectedP2Source = null;

        public static void SetP2Source(IInputSource src)
        {
            try { _injectedP2Source = src; } catch { }
        }

        public static void EnsurePatched()
        {
            try
            {
                lock (_lock)
                {
                    if (_patched) return;
                    try
                    {
                        Harmony harmony = new Harmony("com.seuusuario.yondermultiplayer.p2dialogue");
                        try
                        {
                            PatchCoordinator.EnsureAssemblyPatched(harmony);
                        }
                        catch (Exception ex)
                        {
                            try { Debug.Log(string.Format("[YonderMultiplayerMod] P2DialoguePatch patch skipped PatchAll: {0}: {1}", ex.GetType().Name, ex.Message)); } catch { }
                            try { PatchCoordinator.EnsureAssemblyPatched(harmony); } catch (Exception ex2)
                            {
                                try { Debug.Log(string.Format("[YonderMultiplayerMod] P2DialoguePatch patch skipped PatchAll assembly: {0}: {1}", ex2.GetType().Name, ex2.Message)); } catch { }
                            }
                        }
                        _patched = true;
                        try { Debug.Log("[YonderMultiplayerMod] P2DialoguePatch Harmony patches applied"); } catch { }
                    }
                    catch (Exception ex)
                    {
                        try { Debug.Log(string.Format("[YonderMultiplayerMod] P2DialoguePatch patch skipped EnsurePatched outer: {0}: {1}", ex.GetType().Name, ex.Message)); } catch { }
                    }
                }
            }
            catch { }
        }

        internal static bool IsP2DialogueAdvanceDown()
        {
            try
            {
                try { if (PadRouter.IsBound) { if (PadRouter.IsP2ButtonDown(0) || PadRouter.IsP2ButtonDown(2)) return true; } } catch { }
                // 1. Try injected / Plugin static IInputSource
                try
                {
                    IInputSource src = _injectedP2Source;
                    if (ReferenceEquals(src, null))
                    {
                        try
                        {
                            // Resolve Plugin static accessor via reflection to avoid hard reference cycle
                            Type pluginType = Type.GetType("Plugin, YonderMultiplayerMod");
                            if (!ReferenceEquals(pluginType, null))
                            {
                                var prop = pluginType.GetProperty("P2SourceStatic");
                                if (!ReferenceEquals(prop, null))
                                {
                                    object val = prop.GetValue(null, null);
                                    if (val is IInputSource) src = (IInputSource)val;
                                }
                                else
                                {
                                    var field = pluginType.GetField("P2SourceStatic", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                                    if (!ReferenceEquals(field, null))
                                    {
                                        object val = field.GetValue(null);
                                        if (val is IInputSource) src = (IInputSource)val;
                                    }
                                }
                            }
                        }
                        catch { }
                    }
                    if (!ReferenceEquals(src, null))
                    {
                        try { if (src.JumpDown()) return true; } catch { }
                        // Also accept Interact as advance (X / South alternative) – mirrors PollInput_MenuAffirmativeAndInteract OR
                        try { if (src.InteractDown()) return true; } catch { }
                    }
                }
                catch { }

                if (PadRouter.IsBound) return false;
                // 2. Direct fallback: Rewired Joystick[1] Button0 (X/Cross) + Button2 (Square).
                //    Reflection-safe, no static Rewired reference.
                //    Button1 (Circle/Back) intencionalmente excluido: vanilla nunca avanca
                //    dialogo com Circle (e cancel). O OR global abaixo e gated a fase
                //    DIALOGUE, mas mesmo em dialogo Circle nao deve ser advance — e o
                //    gate protege menus como TRADE, onde Square=JSButton2 e
                //    MENU_ACCEPTTRADE e X=JSButton0 e Affirmative.
                try
                {
                    if (TryGetRewiredJoystick2ButtonDown(0)) return true;
                }
                catch { }
                try
                {
                    if (TryGetRewiredJoystick2ButtonDown(2)) return true;
                }
                catch { }
                try { if (Input.GetKeyDown(KeyCode.Joystick2Button0)) return true; } catch { }
                try { if (Input.GetKeyDown(KeyCode.Joystick2Button2)) return true; } catch { }
            }
            catch { }
            return false;
        }

        internal static bool IsDialoguePhase()
        {
            try
            {
                if (GameController.instance == null) return false;
                object phase = null;
                try { phase = GameController.instance.GetGamePhase(); } catch { phase = null; }
                if (ReferenceEquals(phase, null)) return false;
                string s = "";
                try { s = phase.ToString(); } catch { s = ""; }
                return s == "DIALOGUE";
            }
            catch { return false; }
        }

        internal static bool IsMenuConfirmPhase()
        {
            // Submenus do menu-categorias onde South (X) e "confirmar": itens,
            // personagem, key items, receitas, log e journal + pausa. Diagnosticado
            // via AffirmTrace: o usuario estava na aba crafting (fase RECIPE), fora
            // da whitelist antiga (so INVENTORY/PAUSEMENU), e o X morria no gate.
            // TRADE fica de fora de proposito (Square tem papel proprio la).
            try
            {
                if (GameController.instance == null) return false;
                object phase = null;
                try { phase = GameController.instance.GetGamePhase(); } catch { phase = null; }
                if (ReferenceEquals(phase, null)) return false;
                string s = "";
                try { s = phase.ToString(); } catch { s = ""; }
                try { if (s == "INVENTORY") return true; } catch { }
                try { if (s == "CHARACTER") return true; } catch { }
                try { if (s == "KEYITEMS") return true; } catch { }
                try { if (s == "RECIPE") return true; } catch { }
                try { if (s == "LOG") return true; } catch { }
                try { if (s == "JOURNAL") return true; } catch { }
                try { if (s == "PAUSEMENU") return true; } catch { }
                return false;
            }
            catch { return false; }
        }

        internal static bool IsP2AffirmDown()
        {
            try { if (PadRouter.IsBound) { if (PadRouter.IsP2ButtonDown(0)) return true; } } catch { }
            // South/X puro do pad 2 (botao 0) — borda. Sem Square (Button2):
            // no inventario Square = BinItem e no trade = AcceptTrade; virar
            // Affirmative causaria acao dupla. JumpDown do P2 ja e so botao 0.
            try
            {
                try
                {
                    IInputSource src = _injectedP2Source;
                    if (ReferenceEquals(src, null))
                    {
                        try
                        {
                            Type pluginType = Type.GetType("Plugin, YonderMultiplayerMod");
                            if (!ReferenceEquals(pluginType, null))
                            {
                                var prop = pluginType.GetProperty("P2SourceStatic");
                                if (!ReferenceEquals(prop, null))
                                {
                                    object val = prop.GetValue(null, null);
                                    if (val is IInputSource) src = (IInputSource)val;
                                }
                            }
                        }
                        catch { }
                    }
                    if (!ReferenceEquals(src, null))
                    {
                        try { if (src.JumpDown()) return true; } catch { }
                    }
                }
                catch { }
                if (PadRouter.IsBound) return false;
                try { if (TryGetRewiredJoystick2ButtonDown(0)) return true; } catch { }
                try { if (Input.GetKeyDown(KeyCode.Joystick2Button0)) return true; } catch { }
            }
            catch { }
            return false;
        }

        private static bool TryGetRewiredJoystick2ButtonDown(int buttonIndex)
        {
            try
            {
                Type t = Type.GetType("Rewired.ReInput, Rewired_Core");
                if (ReferenceEquals(t, null)) return false;
                var controllersProp = t.GetProperty("controllers");
                if (ReferenceEquals(controllersProp, null)) return false;
                object controllersObj = controllersProp.GetValue(null, null);
                if (ReferenceEquals(controllersObj, null)) return false;
                object joysticks = null;
                var joysticksProp = controllersObj.GetType().GetProperty("Joysticks");
                if (!ReferenceEquals(joysticksProp, null)) try { joysticks = joysticksProp.GetValue(controllersObj, null); } catch { joysticks = null; }
                if (ReferenceEquals(joysticks, null))
                {
                    var p2 = controllersObj.GetType().GetProperty("joysticks");
                    if (!ReferenceEquals(p2, null)) try { joysticks = p2.GetValue(controllersObj, null); } catch { joysticks = null; }
                }
                if (ReferenceEquals(joysticks, null)) return false;
                int count = 0; bool hasCount = false;
                try { var cp = joysticks.GetType().GetProperty("Count"); if (!ReferenceEquals(cp, null)) { object c = cp.GetValue(joysticks, null); if (c is int) { count = (int)c; hasCount = true; } } } catch { }
                if (!hasCount) try { var cp2 = joysticks.GetType().GetProperty("count"); if (!ReferenceEquals(cp2, null)) { object c = cp2.GetValue(joysticks, null); if (c is int) { count = (int)c; hasCount = true; } } } catch { }
                if (hasCount && count <= 1) return false;
                object joy2 = null;
                try { var gi = joysticks.GetType().GetMethod("get_Item", new Type[] { typeof(int) }); if (!ReferenceEquals(gi, null)) joy2 = gi.Invoke(joysticks, new object[] { 1 }); } catch { joy2 = null; }
                if (ReferenceEquals(joy2, null)) try { var gj = controllersObj.GetType().GetMethod("GetJoystick", new Type[] { typeof(int) }); if (!ReferenceEquals(gj, null)) joy2 = gj.Invoke(controllersObj, new object[] { 1 }); } catch { joy2 = null; }
                if (ReferenceEquals(joy2, null)) return false;
                try
                {
                    var gbd = joy2.GetType().GetMethod("GetButtonDown", new Type[] { typeof(int) });
                    if (!ReferenceEquals(gbd, null)) { object r = gbd.Invoke(joy2, new object[] { buttonIndex }); if (r is bool && (bool)r) return true; }
                }
                catch { }
                return false;
            }
            catch { return false; }
        }
    }

    [HarmonyPatch(typeof(InputController), "PollInput_MenuAffirmative")]
    internal static class Patch_InputController_PollInput_MenuAffirmative_P2
    {
        static void Postfix(ref bool __result)
        {
            try
            {
                try
                {
                    if (YonderMultiplayerMod.Core.P2CompassPatch.RouteMenuToP2Only())
                    {
                        bool p2b = false;
                        try { p2b = P2DialoguePatch.IsP2DialogueAdvanceDown(); } catch { p2b = false; }
                        __result = p2b;
                        return;
                    }
                }
                catch { }
                // Mapa tem Prefix proprio (P2MapPatch) que ja roteou/suprimiu __result;
                // nao ressuscitar nem misturar advance de dialogo na sessao de mapa
                // (inclui a janela de TRANSITION_OUT: fase ja NORMAL, menu ainda
                // tickando — o B-close do P2 nao pode virar affirm ali).
                try { if (YonderMultiplayerMod.Core.P2MapPatch.RouteMenuToP2Only()) return; } catch { }
                try { if (YonderMultiplayerMod.Core.P2MapPatch.IsMapSessionAlive()) return; } catch { }
                // Whitelist DIALOGUE: o OR global abaixo so existe p/ avancar dialogo.
                // Fora de DIALOGUE (TRADE, INVENTORY, etc.) o Square do P2 (Button2)
                // precisa chegar intacto ao poll vanilla — ex. MENU_ACCEPTTRADE no
                // trade usa JSButton2, e sem este gate o Square virava Affirmative (X).
                // Excecao: INVENTORY/PAUSEMENU ganham OR South-only (X confirma
                // selecao; Square continua intacto p/ BinItem) — ver abaixo.
                try
                {
                    if (!P2DialoguePatch.IsDialoguePhase())
                    {
                        try { if (!__result && P2DialoguePatch.IsMenuConfirmPhase() && P2DialoguePatch.IsP2AffirmDown()) __result = true; } catch { }
                        return;
                    }
                }
                catch { return; }
                if (__result) return;
                try { if (P2CompassPatch.BlockP2MenuInput()) return; } catch { }
                try { if (YonderMultiplayerMod.Core.P2MapPatch.BlockP2MenuInput()) return; } catch { }
                try { if (P2DialoguePatch.IsP2DialogueAdvanceDown()) __result = true; } catch { }
            }
            catch (Exception ex)
            {
                try { Debug.Log(string.Format("[YonderMultiplayerMod] P2DialoguePatch PollInput_MenuAffirmative postfix fail: {0}: {1}", ex.GetType().Name, ex.Message)); } catch { }
            }
        }
    }

    [HarmonyPatch(typeof(InputController), "PollInput_MenuAffirmativeAndInteract")]
    internal static class Patch_InputController_PollInput_MenuAffirmativeAndInteract_P2
    {
        static void Postfix(ref bool __result)
        {
            try
            {
                try
                {
                    if (YonderMultiplayerMod.Core.P2CompassPatch.RouteMenuToP2Only())
                    {
                        bool p2b = false;
                        try { p2b = P2DialoguePatch.IsP2DialogueAdvanceDown(); } catch { p2b = false; }
                        __result = p2b;
                        return;
                    }
                }
                catch { }
                // Janela de close do mapa: B do P2 nao vira advance (ver affirm acima).
                try { if (YonderMultiplayerMod.Core.P2MapPatch.IsMapSessionAlive()) return; } catch { }
                // Whitelist DIALOGUE (ver Affirm acima): fora de dialogo nao misturar
                // o advance do P2 (Square/Button2) no poll vanilla — protege o TRADE.
                // INVENTORY/PAUSEMENU ganham OR South-only (X confirma, Square intacto).
                try
                {
                    if (!P2DialoguePatch.IsDialoguePhase())
                    {
                        try { if (!__result && P2DialoguePatch.IsMenuConfirmPhase() && P2DialoguePatch.IsP2AffirmDown()) __result = true; } catch { }
                        return;
                    }
                }
                catch { return; }
                if (__result) return;
                try { if (P2CompassPatch.BlockP2MenuInput()) return; } catch { }
                try { if (P2DialoguePatch.IsP2DialogueAdvanceDown()) __result = true; } catch { }
            }
            catch (Exception ex)
            {
                try { Debug.Log(string.Format("[YonderMultiplayerMod] P2DialoguePatch PollInput_MenuAffirmativeAndInteract postfix fail: {0}: {1}", ex.GetType().Name, ex.Message)); } catch { }
            }
        }
    }

    // REMOVIDO (bug duplo-harvest, 27/09/2026): existia aqui um Postfix em
    // PollInput_Interact que fazia OR do input do P2 no poll vanilla.
    // PollInput_Interact e usado em PlayerInput_InGame NORMAL para
    // PlayerController.instance.AttemptInteraction() (colher mato/pedra/madeira),
    // entao todo clique do P2 fazia o P1 colher junto o proprio alvo.
    // Dialogo usa PollInput_MenuAffirmativeAndInteract (mantido abaixo), nunca o
    // Interact cru, entao este postfix nao tinha utilidade e era so vazamento.
    // P2 colhe pelo drive direto em CoopPlayer, sem passar pelo InputController.
}
