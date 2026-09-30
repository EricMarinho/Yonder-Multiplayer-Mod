using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace YonderMultiplayerMod.Core
{
    /// <summary>
    /// Mapa do P2 (sessao exclusiva compartilhada, um dono por vez) + P1 abre como antes.
    /// Vanilla: GameController.Action_Map poe gamePhase=MAP, pausa o tempo, trava inputs e
    /// mostra o singleton UIMenu_Map; MapController tem 1 mapCamera + 1 fullMapRTT, e
    /// ResetMapNav/UpdateMapPos/UpdatePathing leem PlayerController.instance (dono).
    /// Este patch segue o padrao P2CompassPatch: CurrentMapUser + swap de instance nos
    /// ticks do menu + roteamento dos polls de mapa para o dono (P2 = DPad-Down Joy2).
    /// Rewired usa so GetPlayer(0) (agrega os 2 pads): sem os prefixos abaixo, o DPad-Down
    /// do P2 vazava no poll vanilla e abria mapa centrado no P1 com inputs misturados.
    /// net35 Unity 5.6 CLR2 — try/catch + ReferenceEquals em tudo.
    /// </summary>
    public static class P2MapPatch
    {
        public static PlayerController CurrentMapUser = null;

        private static PlayerController _savedInstance = null;
        private static bool _patched = false;
        private static readonly object _lock = new object();
        private static FieldInfo _instanceField = null;

        // Latch de borda do trigger (MapDown e nivel; a borda e detectada aqui, que e
        // single-caller). Os polls ON_DOWN do mapa (affirm/waypoint/back) tem latches
        // proprios nas classes de patch, atualizados a cada poll mesmo fora do mapa.
        private static bool _prevTrigLevel = true;

        // Janela de sessao do mapa: ultimo frame com o menu ACTIVE. Cobre os ticks
        // de TRANSITION_OUT (fase ja NORMAL) em que o menu ainda processa polls —
        // e onde o B-close do P2 vazava como affirm via P2DialoguePatch.
        private static int _lastMapFrame = -1000;

        internal static void StampMapFrame()
        {
            try { _lastMapFrame = Time.frameCount; } catch { }
        }

        internal static bool IsMapSessionAlive()
        {
            try
            {
                if (IsMapActive()) return true;
                int f = 0;
                try { f = Time.frameCount; } catch { return false; }
                int last = -1000;
                try { last = _lastMapFrame; } catch { return false; }
                int dt = f - last;
                return dt >= 0 && dt <= 3;
            }
            catch { return false; }
        }

        public static void EnsurePatched()
        {
            try
            {
                lock (_lock)
                {
                    if (_patched) return;
                    try { _instanceField = typeof(PlayerController).GetField("instance", BindingFlags.Static | BindingFlags.Public); } catch { _instanceField = null; }
                    Harmony harmony = new Harmony("com.seuusuario.yondermultiplayer.p2map");
                    try { PatchCoordinator.EnsureAssemblyPatched(harmony); }
                    catch (Exception ex)
                    {
                        try { Debug.Log("[YonderMultiplayerMod] P2MapPatch PatchAll failed: " + ex.GetType().Name + ": " + ex.Message); } catch { }
                        try { PatchCoordinator.EnsureAssemblyPatched(harmony); } catch { }
                    }
                    _patched = true;
                    try { Debug.Log("[YonderMultiplayerMod] P2MapPatch Harmony patches applied"); } catch { }
                }
            }
            catch { }
        }

        internal static bool IsMapActive()
        {
            try
            {
                if (GameController.instance == null) return false;
                object phase = null;
                try { phase = GameController.instance.GetGamePhase(); } catch { phase = null; }
                if (ReferenceEquals(phase, null)) return false;
                string s = "";
                try { s = phase.ToString(); } catch { s = ""; }
                return s == "MAP";
            }
            catch { return false; }
        }

        internal static bool IsOwnerP2()
        {
            try
            {
                if ((object)CurrentMapUser == null) return false;
                return P2InputGuard.IsP2Instance(CurrentMapUser);
            }
            catch { return false; }
        }

        internal static void SetMapUser(PlayerController pc)
        {
            try { CurrentMapUser = pc; } catch { }
            try { _prevTrigLevel = true; } catch { }
            try { ResetMapEdgeLatches(); } catch { }
            try
            {
                string arg = "null";
                try { if ((object)pc != null && (object)pc.gameObject != null) arg = pc.gameObject.name; } catch { }
                Debug.Log(string.Format("[YonderMultiplayerMod] Map user set to {0} id={1}", arg, ((object)pc != null) ? pc.GetInstanceID() : 0));
            }
            catch { }
        }

        internal static void ResetMapEdgeLatches()
        {
            try { ResetPatchLatch(typeof(Patch_InputController_PollInput_MapWaypointAdd_P2)); } catch { }
            try { ResetPatchLatch(typeof(Patch_InputController_PollInput_MapWaypointRemove_P2)); } catch { }
            try { ResetPatchLatch(typeof(Patch_InputController_PollInput_MenuAffirmative_MapP2)); } catch { }
            try { ResetPatchLatch(typeof(Patch_InputController_PollInput_MenuBack_MapP2)); } catch { }
        }

        private static void ResetPatchLatch(Type t)
        {
            try
            {
                FieldInfo f = t.GetField("_prev", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
                if (!ReferenceEquals(f, null)) f.SetValue(null, false);
            }
            catch { }
        }

        internal static void ClearMapUser()
        {
            try
            {
                if ((object)CurrentMapUser != null) Debug.Log(string.Format("[YonderMultiplayerMod] Map user cleared was {0}", CurrentMapUser.GetInstanceID()));
            }
            catch { }
            try
            {
                // Devolve selecao do P2 ao log compartilhado (menu escreve no dono
                // durante o swap; isto cobre a trilha apos o fechamento).
                if ((object)CurrentMapUser != null && P2InputGuard.IsP2Instance(CurrentMapUser))
                {
                    PlayerController p1 = null;
                    try { p1 = ResolveP1(); } catch { p1 = null; }
                    if ((object)p1 != null && !ReferenceEquals(p1, CurrentMapUser))
                    {
                        // Flush final via SetSelectedQuest (historico + CheckSelectedQuest
                        // consistentes); WriteBackOwnerQuestToP1 ja mantem P1 atualizado
                        // a cada tick, isto so cobre escritas entre o ultimo tick e o close.
                        try
                        {
                            Quest ownerQuest = null;
                            try { ownerQuest = CurrentMapUser.selectedQuest; } catch { ownerQuest = null; }
                            Quest p1Quest = null;
                            try { p1Quest = p1.selectedQuest; } catch { p1Quest = null; }
                            if (!ReferenceEquals(ownerQuest, p1Quest)) p1.SetSelectedQuest(ownerQuest);
                        }
                        catch { }
                    }
                }
            }
            catch { }
            try { CurrentMapUser = null; } catch { }
            try { _savedInstance = null; } catch { }
            try { _prevTrigLevel = true; } catch { }
            try { ResetMapEdgeLatches(); } catch { }
            // Restaura singleton preso no P2 (self-heal).
            try { TrySwapOut(); } catch { }
        }

        /// <summary>
        /// True quando o P2 NAO deve dirigir polls de menu compartilhados:
        /// sessao de mapa ativa com dono conhecido que nao e o P2.
        /// </summary>
        internal static bool BlockP2MenuInput()
        {
            try
            {
                if (!IsMapActive()) return false;
                if ((object)CurrentMapUser == null) return false;
                bool ownerP2 = false;
                try { ownerP2 = IsOwnerP2(); } catch { ownerP2 = false; }
                return !ownerP2;
            }
            catch { return false; }
        }

        /// <summary>
        /// True quando os polls de mapa devem carregar SOMENTE o input do P2,
        /// descartando o do P1/vanilla: sessao de mapa com dono P2.
        /// </summary>
        internal static bool RouteMenuToP2Only()
        {
            try
            {
                if (!IsMapActive()) return false;
                if ((object)CurrentMapUser == null) return false;
                bool ownerP2 = false;
                try { ownerP2 = IsOwnerP2(); } catch { ownerP2 = false; }
                return ownerP2;
            }
            catch { return false; }
        }

        internal static void ShareQuestLog(PlayerController p2)
        {
            // O clone nao herda o array quests de forma confiavel;
            // compartilha a referencia do P1 (design de log compartilhado).
            try
            {
                if ((object)p2 == null) return;
                PlayerController p1 = null;
                try { p1 = ResolveP1(); } catch { p1 = null; }
                if ((object)p1 == null || ReferenceEquals(p1, p2)) return;
                int n = -1;
                try
                {
                    if (!ReferenceEquals(p1.quests, null)) { p2.quests = p1.quests; n = p1.quests.Length; }
                }
                catch { n = -1; }
                try { p2.selectedQuest = p1.selectedQuest; } catch { }
                try { Debug.Log(string.Format("[YonderMultiplayerMod] Map quest log shared to P2 quests={0}", n)); } catch { }
            }
            catch { }
        }

        internal static PlayerController ResolveP1()
        {
            // PlayerRegistry.P1 == PlayerController.instance, que durante o swap
            // aponta para o P2. Aqui resolve o P1 real: o que NAO e P2.
            try
            {
                PlayerController p2 = null;
                try { p2 = PlayerRegistry.P2; } catch { p2 = null; }
                PlayerController inst = null;
                try { inst = PlayerRegistry.P1; } catch { inst = null; }
                if ((object)inst != null)
                {
                    bool isP2 = false;
                    try
                    {
                        if (!ReferenceEquals(p2, null) && ReferenceEquals(inst, p2)) isP2 = true;
                        else isP2 = P2InputGuard.IsP2Instance(inst);
                    }
                    catch { isP2 = false; }
                    if (!isP2) return inst;
                }
                try
                {
                    UnityEngine.Object[] all = UnityEngine.Object.FindObjectsOfType(typeof(PlayerController));
                    if (!ReferenceEquals(all, null))
                    {
                        for (int i = 0; i < all.Length; i++)
                        {
                            PlayerController pc = null;
                            try { pc = all[i] as PlayerController; } catch { pc = null; }
                            if ((object)pc == null) continue;
                            bool isP2b = false;
                            try
                            {
                                if (!ReferenceEquals(p2, null) && ReferenceEquals(pc, p2)) isP2b = true;
                                else isP2b = P2InputGuard.IsP2Instance(pc);
                            }
                            catch { isP2b = false; }
                            if (!isP2b) return pc;
                        }
                    }
                }
                catch { }
            }
            catch { }
            return null;
        }

        internal static bool TrySwapIn()
        {
            try
            {
                if ((object)CurrentMapUser == null) return false;
                if (!IsMapActive()) { ClearMapUser(); return false; }
                // Direcao do sync e DONO -> P1 (write-back no TrySwapOut): o menu
                // escreve selectedQuest/SetPathingDestination no dono durante o swap,
                // entao nunca sobrescrever o dono com o valor antigo do P1 aqui.
                // O estado inicial do P2 ja foi semeado uma vez em ShareQuestLog().
                if (_instanceField == null)
                {
                    try { _instanceField = typeof(PlayerController).GetField("instance", BindingFlags.Static | BindingFlags.Public); } catch { _instanceField = null; }
                    if (_instanceField == null) return false;
                }
                PlayerController cur = null;
                try { cur = (PlayerController)_instanceField.GetValue(null); } catch { cur = null; }
                if ((object)cur == null) { try { cur = ResolveP1(); } catch { cur = null; } }
                try
                {
                    bool curIsP2 = false;
                    try { curIsP2 = (object)cur != null && P2InputGuard.IsP2Instance(cur); } catch { curIsP2 = false; }
                    if (curIsP2)
                    {
                        PlayerController healed = null;
                        try { healed = ResolveP1(); } catch { healed = null; }
                        if ((object)healed != null)
                        {
                            try { _instanceField.SetValue(null, healed); } catch { }
                            try { Debug.Log("[YonderMultiplayerMod] Map healed stuck P2 instance back to P1"); } catch { }
                            cur = healed;
                        }
                    }
                }
                catch { }
                if ((object)cur == CurrentMapUser) return false;
                try
                {
                    bool curIsP2b = false;
                    try { curIsP2b = (object)cur != null && P2InputGuard.IsP2Instance(cur); } catch { curIsP2b = false; }
                    if (curIsP2b) return false;
                }
                catch { }
                _savedInstance = cur;
                try { _instanceField.SetValue(null, CurrentMapUser); } catch { return false; }
                return true;
            }
            catch { return false; }
        }

        internal static void TrySwapOut()
        {
            try
            {
                if (_instanceField == null) return;
                PlayerController cur = null;
                try { cur = (PlayerController)_instanceField.GetValue(null); } catch { cur = null; }
                bool isOwner = false;
                try { isOwner = (object)cur != null && (object)cur == CurrentMapUser; } catch { isOwner = false; }
                bool isStuckP2 = false;
                try { isStuckP2 = (object)cur != null && P2InputGuard.IsP2Instance(cur) && !IsMapActive(); } catch { isStuckP2 = false; }
                if (!isOwner && !isStuckP2) { _savedInstance = null; return; }
                PlayerController restore = _savedInstance;
                try
                {
                    bool badRestore = false;
                    try { badRestore = (object)restore == null || P2InputGuard.IsP2Instance(restore); } catch { badRestore = false; }
                    if (badRestore) restore = ResolveP1();
                }
                catch { }
                if ((object)restore != null) { try { _instanceField.SetValue(null, restore); } catch { } }
                _savedInstance = null;
                // Write-back DONO -> P1 a cada tick: o menu (UpdatePathing) escreve
                // selectedQuest no dono (P2) durante o swap; propaga ao P1 para
                // minimapa/HUD/reabertura verem o destino (P2 escolhe, P2 vence).
                // Idempotente: SetSelectedQuest nao empurra historico se igual.
                try { WriteBackOwnerQuestToP1(); } catch { }
                try { if (!IsMapActive()) ClearMapUser(); } catch { }
            }
            catch { }
        }

        internal static void WriteBackOwnerQuestToP1()
        {
            try
            {
                if ((object)CurrentMapUser == null) return;
                bool ownerP2 = false;
                try { ownerP2 = P2InputGuard.IsP2Instance(CurrentMapUser); } catch { ownerP2 = false; }
                if (!ownerP2) return;
                PlayerController p1 = null;
                try { p1 = ResolveP1(); } catch { p1 = null; }
                if ((object)p1 == null || ReferenceEquals(p1, CurrentMapUser)) return;
                Quest ownerQuest = null;
                try { ownerQuest = CurrentMapUser.selectedQuest; } catch { ownerQuest = null; }
                Quest p1Quest = null;
                try { p1Quest = p1.selectedQuest; } catch { p1Quest = null; }
                if (ReferenceEquals(ownerQuest, p1Quest)) return;
                try { p1.SetSelectedQuest(ownerQuest); } catch { }
            }
            catch { }
        }

        private static bool IsGameNormalPhase()
        {
            try
            {
                if (GameController.instance == null) return false;
                object phase = null;
                try { phase = GameController.instance.GetGamePhase(); } catch { phase = null; }
                if (ReferenceEquals(phase, null)) return false;
                string s = "";
                try { s = phase.ToString(); } catch { s = ""; }
                if (s != "NORMAL") return false;
                object state = null;
                try { state = GameController.instance.GetGameState(); } catch { state = null; }
                if (ReferenceEquals(state, null)) return false;
                string gs = "";
                try { gs = state.ToString(); } catch { gs = ""; }
                return gs == "GAME";
            }
            catch { return false; }
        }

        /// <summary>Chamado de Plugin.Update: Joy2 DPad-Down abre o mapa como P2 (uma sessao por vez).</summary>
        public static void PollP2Trigger()
        {
            try
            {
                bool p2active = false;
                try { p2active = PlayerRegistry.IsP2Active; } catch { p2active = false; }
                if (!p2active) return;
                if (IsMapActive()) return;
                // Borda local: MapDown e nivel; o latch mora aqui (single-caller do trigger).
                bool level = false;
                try { if (Plugin.P2SourceStatic != null) level = Plugin.P2SourceStatic.MapDown(); } catch { level = false; }
                bool edge = false;
                try { edge = level && !_prevTrigLevel; } catch { edge = false; }
                try { _prevTrigLevel = level; } catch { }
                if (!edge) return;
                if (!IsGameNormalPhase()) return;
                try
                {
                    if (TimeController.instance != null && TimeController.instance.IsGamePaused()) return;
                }
                catch { }
                try
                {
                    if (InputController.instance != null && InputController.instance.AreControlsLocked()) return;
                }
                catch { }
                PlayerController p2 = null;
                try { p2 = PlayerRegistry.P2; } catch { p2 = null; }
                if ((object)p2 == null) return;
                try { SetMapUser(p2); } catch { }
                try { ShareQuestLog(p2); } catch { }
                bool swapped = false;
                try
                {
                    if (_instanceField == null) _instanceField = typeof(PlayerController).GetField("instance", BindingFlags.Static | BindingFlags.Public);
                    if (_instanceField != null)
                    {
                        object cur = null;
                        try { cur = _instanceField.GetValue(null); } catch { cur = null; }
                        if ((object)cur != (object)p2)
                        {
                            bool curIsP2 = false;
                            try { curIsP2 = (object)cur != null && P2InputGuard.IsP2Instance(cur as PlayerController); } catch { curIsP2 = false; }
                            if (curIsP2)
                            {
                                try
                                {
                                    PlayerController healed = ResolveP1();
                                    if ((object)healed != null)
                                    {
                                        _instanceField.SetValue(null, healed);
                                        cur = healed;
                                        try { Debug.Log("[YonderMultiplayerMod] Map healed stuck P2 instance before P2 open"); } catch { }
                                    }
                                }
                                catch { }
                            }
                            _savedInstance = cur as PlayerController;
                            try
                            {
                                bool badBase = false;
                                try { badBase = (object)_savedInstance == null || P2InputGuard.IsP2Instance(_savedInstance); } catch { badBase = false; }
                                if (badBase) _savedInstance = ResolveP1();
                            }
                            catch { }
                            _instanceField.SetValue(null, p2);
                            swapped = true;
                        }
                    }
                }
                catch { swapped = false; }
                try
                {
                    if ((object)GameController.instance != null) GameController.instance.Action_Map();
                }
                catch { }
                // Se recusou (gates do vanilla: HUD de mapa inativo etc), desfaz swap + dono.
                try
                {
                    if (!IsMapActive())
                    {
                        if (swapped && _instanceField != null)
                        {
                            try
                            {
                                PlayerController restore = _savedInstance;
                                try
                                {
                                    bool badR = false;
                                    try { badR = (object)restore == null || P2InputGuard.IsP2Instance(restore); } catch { badR = false; }
                                    if (badR) restore = ResolveP1();
                                }
                                catch { }
                                if ((object)restore != null) _instanceField.SetValue(null, restore);
                            }
                            catch { }
                        }
                        ClearMapUser();
                    }
                    else { try { Debug.Log("[YonderMultiplayerMod] P2 opened map"); } catch { } }
                }
                catch { }
            }
            catch { }
        }

        // ---------- Leitura de input P2 (navegacao) ----------

        internal static float GetP2MapMoveX()
        {
            try { return P2PausePatch.GetP2MenuMoveX(); }
            catch { return 0f; }
        }

        internal static float GetP2MapMoveY()
        {
            try { return P2PausePatch.GetP2MenuMoveY(); }
            catch { return 0f; }
        }

        internal static float GetP2MapZoom()
        {
            // Espelha os bindings do P1 (MenuActions): RightStickY + E(in)/Q(out).
            // P2: right stick Y da source + RB(in)/LB(out) held (bumpers nao fazem
            // nada na fase MAP, entao nao ha conflito com troca de ferramenta).
            try
            {
                float z = 0f;
                try { if (Plugin.P2SourceStatic != null) z += Plugin.P2SourceStatic.CameraY(); } catch { }
                bool rb = false;
                bool lb = false;
                try { if (PadRouter.IsBound) rb = PadRouter.IsP2ButtonHeld(5); else rb = RewiredBtnHeld(1, 5); } catch { rb = false; }
                try { if (!rb) rb = Input.GetKey(KeyCode.Joystick2Button5); } catch { }
                try { if (PadRouter.IsBound) lb = PadRouter.IsP2ButtonHeld(4); else lb = RewiredBtnHeld(1, 4); } catch { lb = false; }
                try { if (!lb) lb = Input.GetKey(KeyCode.Joystick2Button4); } catch { }
                if (rb) z += 1f;
                if (lb) z -= 1f;
                try { z = Mathf.Clamp(z, -2f, 2f); } catch { }
                return z;
            }
            catch { return 0f; }
        }

        internal static bool IsP2AffirmLevel()
        {
            try { if (PadRouter.IsBound) { if (PadRouter.IsP2ButtonHeld(0)) return true; return false; } } catch { }
            try { if (Plugin.P2SourceStatic != null && Plugin.P2SourceStatic.JumpDown()) return true; } catch { }
            try { if (RewiredBtnHeld(1, 0)) return true; } catch { }
            try { if (Input.GetKey(KeyCode.Joystick2Button0)) return true; } catch { }
            return false;
        }

        internal static bool IsP2WaypointAddLevel()
        {
            try { if (PadRouter.IsBound) { if (PadRouter.IsP2ButtonHeld(2)) return true; return false; } } catch { }
            try { if (Plugin.P2SourceStatic != null && Plugin.P2SourceStatic.InteractDown()) return true; } catch { }
            try { if (RewiredBtnHeld(1, 2)) return true; } catch { }
            try { if (Input.GetKey(KeyCode.Joystick2Button2)) return true; } catch { }
            return false;
        }

        internal static bool IsP2WaypointRemoveLevel()
        {
            try { if (PadRouter.IsBound) { if (PadRouter.IsP2ButtonHeld(3)) return true; return false; } } catch { }
            try { if (Plugin.P2SourceStatic != null && Plugin.P2SourceStatic.AltInteractDown()) return true; } catch { }
            try { if (RewiredBtnHeld(1, 3)) return true; } catch { }
            try { if (Input.GetKey(KeyCode.Joystick2Button3)) return true; } catch { }
            return false;
        }

        internal static bool IsP2BackLevel()
        {
            try { if (PadRouter.IsBound) { if (PadRouter.IsP2ButtonHeld(1)) return true; return false; } } catch { }
            try { if (RewiredBtnHeld(1, 1)) return true; } catch { }
            try { if (Input.GetKey(KeyCode.Joystick2Button1)) return true; } catch { }
            return false;
        }

        internal static bool IsP2MapLevel()
        {
            try { if (Plugin.P2SourceStatic != null && Plugin.P2SourceStatic.MapDown()) return true; } catch { }
            return false;
        }

        // ---------- Leitura de input P1 (supressao de leak) ----------

        internal static bool IsP1MapLevel()
        {
            try
            {
                if (PadRouter.IsBound)
                {
                    try { if (Input.GetKey(KeyCode.M)) return true; } catch { }
                    try { if (PadRouter.IsP1ButtonHeld(13)) return true; } catch { }
                    return false;
                }
            } catch { }
            try { if (Input.GetKey(KeyCode.M)) return true; } catch { }
            try { if (Input.GetKey(KeyCode.Joystick1Button13)) return true; } catch { }
            try { if (RewiredBtnHeld(0, 13)) return true; } catch { }
            return false;
        }

        internal static bool IsP1BackLevel()
        {
            try
            {
                if (PadRouter.IsBound)
                {
                    try { if (Input.GetKey(KeyCode.Escape)) return true; } catch { }
                    try { if (PadRouter.IsP1ButtonHeld(1)) return true; } catch { }
                    return false;
                }
            } catch { }
            try { if (Input.GetKey(KeyCode.Escape)) return true; } catch { }
            try { if (Input.GetKey(KeyCode.Joystick1Button1)) return true; } catch { }
            try { if (RewiredBtnHeld(0, 1)) return true; } catch { }
            return false;
        }

        internal static bool IsP1AffirmLevel()
        {
            try
            {
                if (PadRouter.IsBound)
                {
                    try { if (Input.GetKey(KeyCode.Return)) return true; } catch { }
                    try { if (Input.GetMouseButton(0)) return true; } catch { }
                    try { if (PadRouter.IsP1ButtonHeld(0)) return true; } catch { }
                    return false;
                }
            } catch { }
            try { if (Input.GetKey(KeyCode.Return)) return true; } catch { }
            try { if (Input.GetKey(KeyCode.Joystick1Button0)) return true; } catch { }
            try { if (Input.GetMouseButton(0)) return true; } catch { }
            try { if (RewiredBtnHeld(0, 0)) return true; } catch { }
            return false;
        }

        internal static bool IsP1WaypointAddLevel()
        {
            try
            {
                if (PadRouter.IsBound)
                {
                    try { if (Input.GetKey(KeyCode.F)) return true; } catch { }
                    try { if (PadRouter.IsP1ButtonHeld(2)) return true; } catch { }
                    return false;
                }
            } catch { }
            try { if (Input.GetKey(KeyCode.F)) return true; } catch { }
            try { if (Input.GetKey(KeyCode.Joystick1Button2)) return true; } catch { }
            try { if (RewiredBtnHeld(0, 2)) return true; } catch { }
            return false;
        }

        internal static bool IsP1WaypointRemoveLevel()
        {
            try
            {
                if (PadRouter.IsBound)
                {
                    try { if (Input.GetKey(KeyCode.G)) return true; } catch { }
                    try { if (PadRouter.IsP1ButtonHeld(3)) return true; } catch { }
                    return false;
                }
            } catch { }
            try { if (Input.GetKey(KeyCode.G)) return true; } catch { }
            try { if (Input.GetKey(KeyCode.Joystick1Button3)) return true; } catch { }
            try { if (RewiredBtnHeld(0, 3)) return true; } catch { }
            return false;
        }

        internal static float GetP1MapMoveX()
        {
            try { if (Plugin.P1SourceStatic != null) return Plugin.P1SourceStatic.MoveX(); } catch { }
            return 0f;
        }

        internal static float GetP1MapMoveY()
        {
            try { if (Plugin.P1SourceStatic != null) return Plugin.P1SourceStatic.MoveY(); } catch { }
            return 0f;
        }

        internal static bool IsP1ZoomLevel()
        {
            try
            {
                if (PadRouter.IsBound)
                {
                    try { if (Input.GetKey(KeyCode.Q)) return true; } catch { }
                    try { if (Input.GetKey(KeyCode.E)) return true; } catch { }
                    try
                    {
                        float ry = PadRouter.GetP1Axis(3);
                        if (!float.IsNaN(ry) && Math.Abs(ry) > 0.2f) return true;
                    } catch { }
                    return false;
                }
            } catch { }
            // Teclado Q/E + right stick Y do pad 1 (mesmo eixo que o zoom vanilla usa).
            try { if (Input.GetKey(KeyCode.Q)) return true; } catch { }
            try { if (Input.GetKey(KeyCode.E)) return true; } catch { }
            try
            {
                float ry = RewiredJoyAxis(0, 3);
                if (!float.IsNaN(ry) && Math.Abs(ry) > 0.2f) return true;
            }
            catch { }
            return false;
        }

        internal static float RewiredJoyAxis(int joyIdx, int axisIdx)
        {
            try
            {
                Type t = Type.GetType("Rewired.ReInput, Rewired_Core");
                if (ReferenceEquals(t, null)) return float.NaN;
                System.Reflection.PropertyInfo cp = t.GetProperty("controllers");
                if (ReferenceEquals(cp, null)) return float.NaN;
                object co = cp.GetValue(null, null);
                if (ReferenceEquals(co, null)) return float.NaN;
                object sticks = null;
                try
                {
                    System.Reflection.PropertyInfo jp = co.GetType().GetProperty("Joysticks");
                    if (!ReferenceEquals(jp, null)) sticks = jp.GetValue(co, null);
                }
                catch { sticks = null; }
                if (ReferenceEquals(sticks, null)) return float.NaN;
                int count = 0;
                bool hasCount = false;
                try
                {
                    System.Reflection.PropertyInfo pCount = sticks.GetType().GetProperty("Count");
                    if (!ReferenceEquals(pCount, null))
                    {
                        object c = pCount.GetValue(sticks, null);
                        if (c is int) { count = (int)c; hasCount = true; }
                    }
                }
                catch { }
                if (hasCount && joyIdx >= count) return float.NaN;
                object joy = null;
                try
                {
                    System.Reflection.MethodInfo gi = sticks.GetType().GetMethod("get_Item", new Type[] { typeof(int) });
                    if (!ReferenceEquals(gi, null)) joy = gi.Invoke(sticks, new object[] { joyIdx });
                }
                catch { joy = null; }
                if (ReferenceEquals(joy, null)) return float.NaN;
                try
                {
                    System.Reflection.MethodInfo ga = joy.GetType().GetMethod("GetAxis", new Type[] { typeof(int) });
                    if (!ReferenceEquals(ga, null))
                    {
                        object r = ga.Invoke(joy, new object[] { axisIdx });
                        if (r is float) return (float)r;
                    }
                }
                catch { }
                return float.NaN;
            }
            catch { return float.NaN; }
        }

        // ---------- Helpers Rewired (reflexao, sem referencia estatica) ----------

        internal static bool RewiredBtnDown(int joyIdx, int btn)
        {
            try
            {
                Type t = Type.GetType("Rewired.ReInput, Rewired_Core");
                if (ReferenceEquals(t, null)) return false;
                System.Reflection.PropertyInfo cp = t.GetProperty("controllers");
                if (ReferenceEquals(cp, null)) return false;
                object co = cp.GetValue(null, null);
                if (ReferenceEquals(co, null)) return false;
                object sticks = null;
                try
                {
                    System.Reflection.PropertyInfo jp = co.GetType().GetProperty("Joysticks");
                    if (!ReferenceEquals(jp, null)) sticks = jp.GetValue(co, null);
                }
                catch { sticks = null; }
                if (ReferenceEquals(sticks, null)) return false;
                int count = 0;
                bool hasCount = false;
                try
                {
                    System.Reflection.PropertyInfo pCount = sticks.GetType().GetProperty("Count");
                    if (!ReferenceEquals(pCount, null))
                    {
                        object c = pCount.GetValue(sticks, null);
                        if (c is int) { count = (int)c; hasCount = true; }
                    }
                }
                catch { }
                if (hasCount && joyIdx >= count) return false;
                object joy = null;
                try
                {
                    System.Reflection.MethodInfo gi = sticks.GetType().GetMethod("get_Item", new Type[] { typeof(int) });
                    if (!ReferenceEquals(gi, null)) joy = gi.Invoke(sticks, new object[] { joyIdx });
                }
                catch { joy = null; }
                if (ReferenceEquals(joy, null)) return false;
                try
                {
                    System.Reflection.MethodInfo gbd = joy.GetType().GetMethod("GetButtonDown", new Type[] { typeof(int) });
                    if (!ReferenceEquals(gbd, null))
                    {
                        object r = gbd.Invoke(joy, new object[] { btn });
                        if (r is bool && (bool)r) return true;
                    }
                }
                catch { }
                return false;
            }
            catch { return false; }
        }

        internal static bool RewiredBtnHeld(int joyIdx, int btn)
        {
            try
            {
                Type t = Type.GetType("Rewired.ReInput, Rewired_Core");
                if (ReferenceEquals(t, null)) return false;
                System.Reflection.PropertyInfo cp = t.GetProperty("controllers");
                if (ReferenceEquals(cp, null)) return false;
                object co = cp.GetValue(null, null);
                if (ReferenceEquals(co, null)) return false;
                object sticks = null;
                try
                {
                    System.Reflection.PropertyInfo jp = co.GetType().GetProperty("Joysticks");
                    if (!ReferenceEquals(jp, null)) sticks = jp.GetValue(co, null);
                }
                catch { sticks = null; }
                if (ReferenceEquals(sticks, null)) return false;
                int count = 0;
                bool hasCount = false;
                try
                {
                    System.Reflection.PropertyInfo pCount = sticks.GetType().GetProperty("Count");
                    if (!ReferenceEquals(pCount, null))
                    {
                        object c = pCount.GetValue(sticks, null);
                        if (c is int) { count = (int)c; hasCount = true; }
                    }
                }
                catch { }
                if (hasCount && joyIdx >= count) return false;
                object joy = null;
                try
                {
                    System.Reflection.MethodInfo gi = sticks.GetType().GetMethod("get_Item", new Type[] { typeof(int) });
                    if (!ReferenceEquals(gi, null)) joy = gi.Invoke(sticks, new object[] { joyIdx });
                }
                catch { joy = null; }
                if (ReferenceEquals(joy, null)) return false;
                try
                {
                    System.Reflection.MethodInfo gb = joy.GetType().GetMethod("GetButton", new Type[] { typeof(int) });
                    if (!ReferenceEquals(gb, null))
                    {
                        object r = gb.Invoke(joy, new object[] { btn });
                        if (r is bool && (bool)r) return true;
                    }
                }
                catch { }
                return false;
            }
            catch { return false; }
        }
    }

    // Marca o dono P1 quando o vanilla abre (trigger do P2 pre-marca o P2 antes).
    [HarmonyPatch(typeof(GameController), "Action_Map")]
    internal static class Patch_GameController_Action_Map_Owner
    {
        static void Postfix()
        {
            try
            {
                if ((object)P2MapPatch.CurrentMapUser != null) return;
                bool mapPhase = false;
                try
                {
                    if ((object)GameController.instance != null)
                    {
                        object ph = GameController.instance.GetGamePhase();
                        if (!ReferenceEquals(ph, null)) mapPhase = ph.ToString() == "MAP";
                    }
                }
                catch { mapPhase = false; }
                if (!mapPhase) return;
                PlayerController p1 = null;
                try { p1 = PlayerRegistry.P1; } catch { p1 = null; }
                if ((object)p1 == null) return;
                P2MapPatch.SetMapUser(p1);
            }
            catch { }
        }
    }

    // Swap de instance em volta dos ticks do menu (centro, selecao, selectedQuest).
    [HarmonyPatch(typeof(UIMenu_Map), "InitMenu")]
    internal static class Patch_UIMenu_Map_InitMenu_Swap
    {
        static void Prefix()
        {
            try { P2MapPatch.TrySwapIn(); } catch { }
        }
        static void Postfix()
        {
            try { P2MapPatch.TrySwapOut(); } catch { }
        }
    }

    // Path/waypoint so com menu ACTIVE: durante TRANSITION_OUT (fase ja NORMAL)
    // o menu ainda recebe ticks, e o B-close do P2 era relido como affirm pelo
    // postfix de dialogo — deletando o destino recem-criado no frame do close.
    // So vale com P2 ativo; vanilla puro segue intocado.
    [HarmonyPatch(typeof(UIMenu_Map), "UpdatePathing")]
    internal static class Patch_UIMenu_Map_UpdatePathing_ActiveOnly
    {
        static bool Prefix(UIMenu_Map __instance)
        {
            try
            {
                if (ReferenceEquals(__instance, null)) return false;
                bool active = false;
                try { active = PlayerRegistry.IsP2Active; } catch { active = false; }
                if (!active) return true;
                if (__instance.transitionState != MenuTemplate.TransitionStates.ACTIVE) return false;
                try { P2MapPatch.StampMapFrame(); } catch { }
            }
            catch { }
            return true;
        }
    }

    [HarmonyPatch(typeof(UIMenu_Map), "UpdateWaypoints")]
    internal static class Patch_UIMenu_Map_UpdateWaypoints_ActiveOnly
    {
        static bool Prefix(UIMenu_Map __instance)
        {
            try
            {
                if (ReferenceEquals(__instance, null)) return false;
                bool active = false;
                try { active = PlayerRegistry.IsP2Active; } catch { active = false; }
                if (!active) return true;
                if (__instance.transitionState != MenuTemplate.TransitionStates.ACTIVE) return false;
                try { P2MapPatch.StampMapFrame(); } catch { }
            }
            catch { }
            return true;
        }
    }

    [HarmonyPatch(typeof(UIMenu_Map), "MenuTick")]
    internal static class Patch_UIMenu_Map_MenuTick_Swap
    {
        static void Prefix()
        {
            try { P2MapPatch.TrySwapIn(); } catch { }
        }
        static void Postfix()
        {
            try { P2MapPatch.TrySwapOut(); } catch { }
        }
    }

    // Camera do mapa + seta de quest seguem o dono.
    [HarmonyPatch(typeof(MapController), "UpdateMapPos")]
    internal static class Patch_MapController_UpdateMapPos_Swap
    {
        static void Prefix()
        {
            try { P2MapPatch.TrySwapIn(); } catch { }
        }
        static void Postfix()
        {
            try { P2MapPatch.TrySwapOut(); } catch { }
        }
    }

    [HarmonyPatch(typeof(MapController), "ResetMapNav")]
    internal static class Patch_MapController_ResetMapNav_Swap
    {
        static void Prefix()
        {
            try { P2MapPatch.TrySwapIn(); } catch { }
        }
        static void Postfix()
        {
            try { P2MapPatch.TrySwapOut(); } catch { }
        }
    }

    // Limpeza do dono ao fechar (DestroyMenu sempre roda ao sair do mapa).
    [HarmonyPatch(typeof(UIMenu_Map), "DestroyMenu")]
    internal static class Patch_UIMenu_Map_DestroyMenu_Clear
    {
        static void Postfix()
        {
            try { P2MapPatch.ClearMapUser(); } catch { }
        }
    }

    // Rede de seguranca: qualquer cancel que tire da fase MAP limpa dono orfao.
    [HarmonyPatch(typeof(GameController), "Action_OnCancelAction")]
    internal static class Patch_GameController_Action_OnCancelAction_MapClear
    {
        static void Postfix()
        {
            try
            {
                if ((object)P2MapPatch.CurrentMapUser == null) return;
                bool stillMap = false;
                try { stillMap = P2MapPatch.IsMapActive(); } catch { stillMap = true; }
                if (!stillMap) P2MapPatch.ClearMapUser();
            }
            catch { }
        }
    }

    // Abertura: bloqueia o leak do DPad-Down do P2 no poll agregado vanilla
    // (Rewired player 0 agrega os dois pads). P2 abre via PollP2Trigger (Update).
    [HarmonyPatch(typeof(InputController), "PollInput_Map")]
    internal static class Patch_InputController_PollInput_Map_P2
    {
        static bool Prefix(InputController __instance, ref bool __result)
        {
            try
            {
                if (ReferenceEquals(__instance, null)) return true;
                bool active = false;
                try { active = PlayerRegistry.IsP2Active; } catch { active = false; }
                if (!active) return true;
                bool route = false;
                try { route = P2MapPatch.RouteMenuToP2Only(); } catch { route = false; }
                if (route)
                {
                    bool p2 = false;
                    try { p2 = P2MapPatch.IsP2MapLevel(); } catch { p2 = false; }
                    __result = p2;
                    return false;
                }
                bool inMap = false;
                try { inMap = P2MapPatch.IsMapActive(); } catch { inMap = false; }
                if (inMap) return true;
                bool p1 = false;
                bool p2b = false;
                try { p1 = P2MapPatch.IsP1MapLevel(); } catch { p1 = false; }
                try { p2b = P2MapPatch.IsP2MapLevel(); } catch { p2b = false; }
                if (p2b && !p1)
                {
                    __result = false;
                    return false;
                }
                return true;
            }
            catch { return true; }
        }
    }

    // Navegacao: floats somados no vanilla; dono P2 assume, nao-dono e suprimido.
    [HarmonyPatch(typeof(InputController), "PollInput_MapMoveX")]
    internal static class Patch_InputController_PollInput_MapMoveX_P2
    {
        static bool Prefix(InputController __instance, ref float __result)
        {
            try
            {
                if (ReferenceEquals(__instance, null)) return true;
                bool active = false;
                try { active = PlayerRegistry.IsP2Active; } catch { active = false; }
                if (!active) return true;
                bool route = false;
                try { route = P2MapPatch.RouteMenuToP2Only(); } catch { route = false; }
                if (route)
                {
                    float p2 = 0f;
                    try { p2 = P2MapPatch.GetP2MapMoveX(); } catch { p2 = 0f; }
                    __result = p2;
                    return false;
                }
                bool block = false;
                try { block = P2MapPatch.BlockP2MenuInput(); } catch { block = false; }
                if (block)
                {
                    float p2 = 0f;
                    float p1 = 0f;
                    try { p2 = P2MapPatch.GetP2MapMoveX(); } catch { p2 = 0f; }
                    try { p1 = P2MapPatch.GetP1MapMoveX(); } catch { p1 = 0f; }
                    if (Math.Abs(p2) > 0.05f && Math.Abs(p1) <= 0.05f)
                    {
                        __result = 0f;
                        return false;
                    }
                }
                return true;
            }
            catch { return true; }
        }
    }

    [HarmonyPatch(typeof(InputController), "PollInput_MapMoveY")]
    internal static class Patch_InputController_PollInput_MapMoveY_P2
    {
        static bool Prefix(InputController __instance, ref float __result)
        {
            try
            {
                if (ReferenceEquals(__instance, null)) return true;
                bool active = false;
                try { active = PlayerRegistry.IsP2Active; } catch { active = false; }
                if (!active) return true;
                bool route = false;
                try { route = P2MapPatch.RouteMenuToP2Only(); } catch { route = false; }
                if (route)
                {
                    float p2 = 0f;
                    try { p2 = P2MapPatch.GetP2MapMoveY(); } catch { p2 = 0f; }
                    __result = p2;
                    return false;
                }
                bool block = false;
                try { block = P2MapPatch.BlockP2MenuInput(); } catch { block = false; }
                if (block)
                {
                    float p2 = 0f;
                    float p1 = 0f;
                    try { p2 = P2MapPatch.GetP2MapMoveY(); } catch { p2 = 0f; }
                    try { p1 = P2MapPatch.GetP1MapMoveY(); } catch { p1 = 0f; }
                    if (Math.Abs(p2) > 0.05f && Math.Abs(p1) <= 0.05f)
                    {
                        __result = 0f;
                        return false;
                    }
                }
                return true;
            }
            catch { return true; }
        }
    }

    [HarmonyPatch(typeof(InputController), "PollInput_MapZoom")]
    internal static class Patch_InputController_PollInput_MapZoom_P2
    {
        static bool Prefix(InputController __instance, ref float __result)
        {
            try
            {
                if (ReferenceEquals(__instance, null)) return true;
                bool active = false;
                try { active = PlayerRegistry.IsP2Active; } catch { active = false; }
                if (!active) return true;
                bool route = false;
                try { route = P2MapPatch.RouteMenuToP2Only(); } catch { route = false; }
                if (route)
                {
                    float p2 = 0f;
                    try { p2 = P2MapPatch.GetP2MapZoom(); } catch { p2 = 0f; }
                    __result = p2;
                    return false;
                }
                bool block = false;
                try { block = P2MapPatch.BlockP2MenuInput(); } catch { block = false; }
                if (block)
                {
                    float p2 = 0f;
                    try { p2 = P2MapPatch.GetP2MapZoom(); } catch { p2 = 0f; }
                    bool p1z = false;
                    try { p1z = P2MapPatch.IsP1ZoomLevel(); } catch { p1z = false; }
                    if (Math.Abs(p2) > 0.05f && !p1z)
                    {
                        __result = 0f;
                        return false;
                    }
                }
                return true;
            }
            catch { return true; }
        }
    }

    // Botoes ON_DOWN do mapa: takeover com borda propria (vanilla agrega os 2 pads).
    [HarmonyPatch(typeof(InputController), "PollInput_MapWaypointAdd")]
    internal static class Patch_InputController_PollInput_MapWaypointAdd_P2
    {
        static bool _prev;
        static bool Prefix(InputController __instance, ref bool __result)
        {
            try
            {
                bool lvl = false;
                try { lvl = P2MapPatch.IsP2WaypointAddLevel(); } catch { lvl = false; }
                bool edge = false;
                try { edge = lvl && !_prev; } catch { edge = false; }
                try { _prev = lvl; } catch { }
                if (ReferenceEquals(__instance, null)) return true;
                bool active = false;
                try { active = PlayerRegistry.IsP2Active; } catch { active = false; }
                if (!active) return true;
                bool inMap = false;
                try { inMap = P2MapPatch.IsMapActive(); } catch { inMap = false; }
                if (!inMap) return true;
                bool route = false;
                try { route = P2MapPatch.RouteMenuToP2Only(); } catch { route = false; }
                if (route)
                {
                    __result = edge;
                    return false;
                }
                bool block = false;
                try { block = P2MapPatch.BlockP2MenuInput(); } catch { block = false; }
                if (block)
                {
                    bool p1 = false;
                    try { p1 = P2MapPatch.IsP1WaypointAddLevel(); } catch { p1 = false; }
                    if (edge && !p1)
                    {
                        __result = false;
                        return false;
                    }
                }
                return true;
            }
            catch { return true; }
        }
    }

    [HarmonyPatch(typeof(InputController), "PollInput_MapWaypointRemove")]
    internal static class Patch_InputController_PollInput_MapWaypointRemove_P2
    {
        static bool _prev;
        static bool Prefix(InputController __instance, ref bool __result)
        {
            try
            {
                bool lvl = false;
                try { lvl = P2MapPatch.IsP2WaypointRemoveLevel(); } catch { lvl = false; }
                bool edge = false;
                try { edge = lvl && !_prev; } catch { edge = false; }
                try { _prev = lvl; } catch { }
                if (ReferenceEquals(__instance, null)) return true;
                bool active = false;
                try { active = PlayerRegistry.IsP2Active; } catch { active = false; }
                if (!active) return true;
                bool inMap = false;
                try { inMap = P2MapPatch.IsMapActive(); } catch { inMap = false; }
                if (!inMap) return true;
                bool route = false;
                try { route = P2MapPatch.RouteMenuToP2Only(); } catch { route = false; }
                if (route)
                {
                    __result = edge;
                    return false;
                }
                bool block = false;
                try { block = P2MapPatch.BlockP2MenuInput(); } catch { block = false; }
                if (block)
                {
                    bool p1 = false;
                    try { p1 = P2MapPatch.IsP1WaypointRemoveLevel(); } catch { p1 = false; }
                    if (edge && !p1)
                    {
                        __result = false;
                        return false;
                    }
                }
                return true;
            }
            catch { return true; }
        }
    }

    // Affirm e compartilhado com todos os menus: so intervem com mapa ativo.
    [HarmonyPatch(typeof(InputController), "PollInput_MenuAffirmative")]
    internal static class Patch_InputController_PollInput_MenuAffirmative_MapP2
    {
        static bool _prev;
        static bool Prefix(InputController __instance, ref bool __result)
        {
            try
            {
                bool lvl = false;
                try { lvl = P2MapPatch.IsP2AffirmLevel(); } catch { lvl = false; }
                bool edge = false;
                try { edge = lvl && !_prev; } catch { edge = false; }
                try { _prev = lvl; } catch { }
                if (ReferenceEquals(__instance, null)) return true;
                bool active = false;
                try { active = PlayerRegistry.IsP2Active; } catch { active = false; }
                if (!active) return true;
                bool inMap = false;
                try { inMap = P2MapPatch.IsMapActive(); } catch { inMap = false; }
                if (!inMap) return true;
                bool route = false;
                try { route = P2MapPatch.RouteMenuToP2Only(); } catch { route = false; }
                if (route)
                {
                    __result = edge;
                    return false;
                }
                bool block = false;
                try { block = P2MapPatch.BlockP2MenuInput(); } catch { block = false; }
                if (block)
                {
                    bool p1 = false;
                    try { p1 = P2MapPatch.IsP1AffirmLevel(); } catch { p1 = false; }
                    if (edge && !p1)
                    {
                        __result = false;
                        return false;
                    }
                }
                return true;
            }
            catch { return true; }
        }
    }

    // Back fecha o mapa: dono P2 usa so o proprio B; com dono P1 o B solo do P2 e suprimido.
    [HarmonyPatch(typeof(InputController), "PollInput_MenuBack")]
    internal static class Patch_InputController_PollInput_MenuBack_MapP2
    {
        static bool _prev;
        static bool Prefix(InputController __instance, ref bool __result)
        {
            try
            {
                bool lvl = false;
                try { lvl = P2MapPatch.IsP2BackLevel(); } catch { lvl = false; }
                bool edge = false;
                try { edge = lvl && !_prev; } catch { edge = false; }
                try { _prev = lvl; } catch { }
                if (ReferenceEquals(__instance, null)) return true;
                bool active = false;
                try { active = PlayerRegistry.IsP2Active; } catch { active = false; }
                if (!active) return true;
                bool inMap = false;
                try { inMap = P2MapPatch.IsMapActive(); } catch { inMap = false; }
                if (!inMap) return true;
                bool route = false;
                try { route = P2MapPatch.RouteMenuToP2Only(); } catch { route = false; }
                if (route)
                {
                    __result = edge;
                    return false;
                }
                bool block = false;
                try { block = P2MapPatch.BlockP2MenuInput(); } catch { block = false; }
                if (block)
                {
                    bool p1 = false;
                    try { p1 = P2MapPatch.IsP1BackLevel(); } catch { p1 = false; }
                    if (edge && !p1)
                    {
                        __result = false;
                        return false;
                    }
                }
                return true;
            }
            catch { return true; }
        }
    }
}
