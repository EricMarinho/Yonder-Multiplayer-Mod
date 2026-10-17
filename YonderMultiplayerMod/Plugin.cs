using BepInEx;
using System;
using UnityEngine;
using YonderMultiplayerMod.Core;

[BepInPlugin("com.seuusuario.yondermultiplayer", "Yonder Multiplayer Mod", "1.0.0")]
public class Plugin : BaseUnityPlugin
{
    public static Plugin Instance { get; private set; }
    public static IInputSource P2SourceStatic { get; private set; }
    public static IInputSource P1SourceStatic { get; private set; }
    private float _nextDiagTime;
    private IInputSource _p1Source;
    private IInputSource _p2Source;
    private P2JoinWatcher _p2Watcher;
    private PlayerRegistry.P2JoinRequestHandler _p2JoinHandler;

    private void Awake()
    {
        try { Instance = this; } catch { }
        // Este método roda assim que o jogo inicia e carrega o mod
        Logger.LogInfo("O mod do Yonder foi carregado com sucesso!");

        try
        {
            string unityVer = Application.unityVersion;
            string pluginName = Info.Metadata.Name;
            string pluginVer = Info.Metadata.Version.ToString();
            string guid = Info.Metadata.GUID;
            Logger.LogInfo(string.Format("[YonderMultiplayerMod] Awake - {0} v{1} ({2}) | Unity {3}", pluginName, pluginVer, guid, unityVer));
        }
        catch (Exception ex)
        {
            Logger.LogInfo(string.Format("[YonderMultiplayerMod] Awake unityVersion log falhou: {0}: {1}", ex.GetType().Name, ex.Message));
        }

        try
        {
            string bepinRoot = BepInEx.Paths.BepInExRootPath;
            string pluginPath = BepInEx.Paths.PluginPath;
            string processName = BepInEx.Paths.ProcessName;
            Logger.LogInfo(string.Format("[YonderMultiplayerMod] BepInEx Paths - root={0} | plugins={1} | process={2}", bepinRoot, pluginPath, processName));
        }
        catch (Exception ex)
        {
            Logger.LogInfo(string.Format("[YonderMultiplayerMod] BepInEx Paths indisponivel: {0}: {1}", ex.GetType().Name, ex.Message));
        }

        try
        {
            _nextDiagTime = Time.realtimeSinceStartup + 10f;
        }
        catch
        {
            _nextDiagTime = 10f;
        }

        // WP1 wiring — abstração de input modular (sem spawn/câmera)
        try
        {
            _p1Source = new LocalInputSource(0);
            _p2Source = new LocalInputSource(1);
            try { P1SourceStatic = _p1Source; } catch { }
            try { P2SourceStatic = _p2Source; } catch { }
            try { YonderMultiplayerMod.Core.P2DialoguePatch.SetP2Source(_p2Source); } catch { }
            try { YonderMultiplayerMod.Core.P2PausePatch.SetP2Source(_p2Source); } catch { }
            _p2Watcher = new P2JoinWatcher(_p2Source, Logger);
            Logger.LogInfo("[YonderMultiplayerMod] WP1 Core wiring OK — P1Source(0) P2Source(1) P2JoinWatcher ready (F9 alternativo)");
        }
        catch (Exception ex)
        {
            Logger.LogInfo(string.Format("[YonderMultiplayerMod] WP1 wiring falhou: {0}: {1}", ex.GetType().Name, ex.Message));
        }

        // WP2.1 — SaveGuard + Spawn wiring (preserva WP1)
        try
        {
            SaveGuard.Init(Logger);
        }
        catch (Exception ex)
        {
            Logger.LogInfo(string.Format("[YonderMultiplayerMod] SaveGuard Init falhou: {0}: {1}", ex.GetType().Name, ex.Message));
        }

        try { P2StoryFollow.EnsurePatched(); Logger.LogInfo("[YonderMultiplayerMod] P2StoryFollow patched"); } catch { }

        try { GlobalUIRenderer.EnsureCreated(); } catch { }
        try { P2WorldIconManager.EnsureCreated(); } catch { }
        try { P2ToolHUDManager.EnsureCreated(); } catch { }
        try { P2GainNotifyManager.EnsureCreated(); } catch { }
        try { YonderMultiplayerMod.Core.P2MinimapManager.EnsureCreated(); } catch { }
        try { YonderMultiplayerMod.Core.P2MinimapManager.EnsurePatched(); Logger.LogInfo("[YonderMultiplayerMod] P2MinimapManager wired — per-player minimaps, P2 marker stays on P2 map"); } catch (Exception ex)
        {
            Logger.LogInfo(string.Format("[YonderMultiplayerMod] P2MinimapManager wiring falhou: {0}: {1}", ex.GetType().Name, ex.Message));
        }
        try { YonderMultiplayerMod.Core.P2FishingPatch.EnsurePatched(); Logger.LogInfo("[YonderMultiplayerMod] P2FishingPatch wired — P2 sequential fishing (one at a time)"); } catch (Exception ex)
        {
            Logger.LogInfo(string.Format("[YonderMultiplayerMod] P2FishingPatch wiring falhou: {0}: {1}", ex.GetType().Name, ex.Message));
        }
        try { YonderMultiplayerMod.Core.P2CompassPatch.EnsurePatched(); Logger.LogInfo("[YonderMultiplayerMod] P2CompassPatch wired — P2 DPad-Up opens compass, non-owner walks free"); } catch (Exception ex)
        {
            Logger.LogInfo(string.Format("[YonderMultiplayerMod] P2CompassPatch wiring falhou: {0}: {1}", ex.GetType().Name, ex.Message));
        }
        try { YonderMultiplayerMod.Core.P2MapPatch.EnsurePatched(); Logger.LogInfo("[YonderMultiplayerMod] P2MapPatch wired — P1 or P2 DPad-Down opens shared map, owner drives nav"); } catch (Exception ex)
        {
            Logger.LogInfo(string.Format("[YonderMultiplayerMod] P2MapPatch wiring falhou: {0}: {1}", ex.GetType().Name, ex.Message));
        }
        try { YonderMultiplayerMod.Core.P2InventoryPatch.EnsurePatched(); Logger.LogInfo("[YonderMultiplayerMod] P2InventoryPatch wired — P2 Triangle opens shared inventory (alt first), P1 leak blocked"); } catch (Exception ex)
        {
            Logger.LogInfo(string.Format("[YonderMultiplayerMod] P2InventoryPatch wiring falhou: {0}: {1}", ex.GetType().Name, ex.Message));
        }
        try { YonderMultiplayerMod.Core.P2CosmeticSync.EnsurePatched(); Logger.LogInfo("[YonderMultiplayerMod] P2CosmeticSync wired — P1 Wear/Clear/avatar mirrors live onto P2"); } catch (Exception ex)
        {
            Logger.LogInfo(string.Format("[YonderMultiplayerMod] P2CosmeticSync wiring falhou: {0}: {1}", ex.GetType().Name, ex.Message));
        }
        try { YonderMultiplayerMod.Core.P2DialoguePatch.EnsurePatched(); Logger.LogInfo("[YonderMultiplayerMod] P2DialoguePatch wired — P1 OR P2 South advances dialogue"); } catch (Exception ex)
        {
            Logger.LogInfo(string.Format("[YonderMultiplayerMod] P2DialoguePatch wiring falhou: {0}: {1}", ex.GetType().Name, ex.Message));
        }
        try { YonderMultiplayerMod.Core.P2PausePatch.EnsurePatched(); Logger.LogInfo("[YonderMultiplayerMod] P2PausePatch wired — P2 Start opens/closes pause + menu move"); } catch (Exception ex)
        {
            Logger.LogInfo(string.Format("[YonderMultiplayerMod] P2PausePatch wiring falhou: {0}: {1}", ex.GetType().Name, ex.Message));
        }
        try { YonderMultiplayerMod.Core.P2PlaceablePatch.EnsurePatched(); Logger.LogInfo("[YonderMultiplayerMod] P2PlaceablePatch wired — P2 trap/firework spawns at owner pos"); } catch (Exception ex)
        {
            Logger.LogInfo(string.Format("[YonderMultiplayerMod] P2PlaceablePatch wiring falhou: {0}: {1}", ex.GetType().Name, ex.Message));
        }
        try { YonderMultiplayerMod.Core.P2CritterPatch.EnsurePatched(); Logger.LogInfo("[YonderMultiplayerMod] P2CritterPatch wired — P2-tamed pets follow nearest player, per-owner follower/companion lists"); } catch (Exception ex)
        {
            Logger.LogInfo(string.Format("[YonderMultiplayerMod] P2CritterPatch wiring falhou: {0}: {1}", ex.GetType().Name, ex.Message));
        }
        try { YonderMultiplayerMod.Core.P2FarmBuildPatch.EnsurePatched(); Logger.LogInfo("[YonderMultiplayerMod] P2FarmBuildPatch wired — P2 farm build mode (any-opener shared session, anchor follows last actor)"); } catch (Exception ex)
        {
            Logger.LogInfo(string.Format("[YonderMultiplayerMod] P2FarmBuildPatch wiring falhou: {0}: {1}", ex.GetType().Name, ex.Message));
        }

        try
        {
            _p2JoinHandler = new PlayerRegistry.P2JoinRequestHandler(OnP2JoinRequested);
            PlayerRegistry.OnP2JoinRequest += _p2JoinHandler;
            Logger.LogInfo("[YonderMultiplayerMod] WP2.1 wiring OK — OnP2JoinRequest subscribed, SaveGuard applied");
        }
        catch (Exception ex)
        {
            Logger.LogInfo(string.Format("[YonderMultiplayerMod] WP2.1 wiring falhou: {0}: {1}", ex.GetType().Name, ex.Message));
        }

        try { ForceInControl.EnsurePatched(); Logger.LogInfo("[YonderMultiplayerMod] ForceInControl wired — IN_CONTROL travado (anti-pulo duplo)"); } catch (Exception ex) { Logger.LogInfo(string.Format("[YonderMultiplayerMod] ForceInControl wiring falhou: {0}: {1}", ex.GetType().Name, ex.Message)); }
        try { ForceInControl.TryEnforce("Awake"); } catch { }
    }

    private void OnP2JoinRequested()
    {
        try
        {
            try { if (!PadRouter.IsBound) PadRouter.BindAtJoin(); } catch { }
            try { Logger.LogInfo(string.Format("[YonderMultiplayerMod] PadRouter on-join {0}", PadRouter.Dump())); } catch { }
            CoopSpawner.TrySpawnP2(Logger, _p2Source);
        }
        catch (Exception ex)
        {
            Logger.LogInfo(string.Format("[YonderMultiplayerMod] OnP2JoinRequested falhou: {0}: {1}", ex.GetType().Name, ex.Message));
        }
    }

    private void OnDestroy()
    {
        try { Instance = null; } catch { }
        try { P2SourceStatic = null; } catch { }
        try { P1SourceStatic = null; } catch { }
        try
        {
            if (!ReferenceEquals(_p2JoinHandler, null)) PlayerRegistry.OnP2JoinRequest -= _p2JoinHandler;
        }
        catch { }
        try { YonderMultiplayerMod.Core.P2GlobalFix.Unhook(); } catch { }
        try { YonderMultiplayerMod.Core.P2GIDuplicate.DestroyClone(); } catch { }
        try { SplitScreen.DisableSplit(); } catch { }
        try { CoopSpawner.DespawnP2(); } catch { }
    }

    private void LateUpdate()
    {
        // PKG-1: LateTickP2 espelhado de EvaluateOrbitCamera (LateTick) - preserva Update/Tick/F7, NUNCA escrever em CameraController.instance
        try { SplitScreen.LateTickP2(); } catch { }
        // Ordered post-camera pipeline: world-following P2 UI projects with the
        // finalized camera, then the global UI draw bakes those rects. Explicit
        // call order (not Unity's arbitrary LateUpdate order) kills desync judder.
        try { YonderMultiplayerMod.Core.P2GainNotifyManager.LateTickAfterCamera(); } catch { }
        try { YonderMultiplayerMod.Core.P2WorldIconManager.LateTickAfterCamera(); } catch { }
        try { YonderMultiplayerMod.Core.GlobalUIRenderer.DrawAfterLateTicks(); } catch { }
    }

    private void Update()
    {
        try { ForceInControl.TryEnforce("Update"); } catch { }
        // WP1 — tick do P2JoinWatcher (isolado, não afeta P1 vanilla). Preserva 100% da lógica WP0 abaixo.
        try
        {
            if (_p2Watcher != null) _p2Watcher.Tick();
        }
        catch (Exception ex)
        {
            Logger.LogInfo(string.Format("[YonderMultiplayerMod] P2Watcher Tick outer falhou: {0}: {1}", ex.GetType().Name, ex.Message));
        }

        // WP3.1 — split-screen tick (segue P2, corta em pausa/cutscene/menu/despawn) - mantem rect/AudioListener, follow vai em LateTickP2
        try { SplitScreen.Tick(); } catch { }
        try { P2StoryFollow.Tick(); } catch { }

        // PKG-4 — toggle F7 + Joy1Start+Joy2Start (Button7 ambos no mesmo frame) + Share/Back (Button6 qualquer controle) flipa SplitVertical + ApplyRects + log "split H/V" sem Destroy
        try
        {
            bool toggle = false;
            string toggleSrc = "";
            try
            {
                if (Input.GetKeyDown(KeyCode.F7)) { toggle = true; toggleSrc = "F7"; }
            }
            catch { }
            try
            {
                bool j1 = false;
                bool j2 = false;
                try { j1 = Input.GetKeyDown(KeyCode.Joystick1Button7); } catch { j1 = false; }
                try { j2 = Input.GetKeyDown(KeyCode.Joystick2Button7); } catch { j2 = false; }
                if (j1 && j2) { toggle = true; toggleSrc = "Start"; }
            }
            catch { }
            try
            {
                bool s1 = false;
                bool s2 = false;
                if (PadRouter.IsBound)
                {
                    try { s1 = PadRouter.IsP1ButtonDown(6); } catch { s1 = false; }
                    try { s2 = PadRouter.IsP2ButtonDown(6); } catch { s2 = false; }
                }
                else
                {
                    try { s1 = Input.GetKeyDown(KeyCode.Joystick1Button6); } catch { s1 = false; }
                    try { s2 = Input.GetKeyDown(KeyCode.Joystick2Button6); } catch { s2 = false; }
                    try { if (!s1 && TryRewiredSplitToggleButtonDown(0)) s1 = true; } catch { }
                    try { if (!s2 && TryRewiredSplitToggleButtonDown(1)) s2 = true; } catch { }
                }
                // swap context: ambos Shares segurados -> deixa só swap, não split
                bool bothHeld = false;
                try
                {
                    if (PadRouter.IsBound) bothHeld = PadRouter.IsP1ButtonHeld(6) && PadRouter.IsP2ButtonHeld(6);
                    else bothHeld = Input.GetKey(KeyCode.Joystick1Button6) && Input.GetKey(KeyCode.Joystick2Button6);
                } catch { bothHeld = false; }
                if (bothHeld) { s1 = false; s2 = false; }
                if (s1 || s2) { toggle = true; toggleSrc = "Share"; }
            }
            catch { }
            if (toggle)
            {
                try
                {
                    bool cur = true;
                    try { cur = CoopConfig.SplitVertical; } catch { cur = true; }
                    try { CoopConfig.SplitVertical = !cur; } catch { }
                    try { SplitScreen.ApplyRects(); } catch { }
                    try { YonderMultiplayerMod.Core.P2ToolHUDManager.OnSplitModeChanged(); } catch { }
                    try { YonderMultiplayerMod.Core.P2WorldIconManager.OnSplitModeChanged(); } catch { }
                    string mode = "";
                    try { mode = CoopConfig.SplitVertical ? "V" : "H"; } catch { mode = "unknown"; }
                    try { Logger.LogInfo(string.Format("[YonderMultiplayerMod] split H/V toggled -> {0} (SplitVertical={1}) via {2}", mode, CoopConfig.SplitVertical, toggleSrc)); } catch { }
                }
                catch { }
            }
        }
        catch { }

        // F12 - swap P1/P2 pads (correcao rapida se Steam embaralhou slots) - log PadRouter dump
        try
        {
            if (Input.GetKeyDown(KeyCode.F12))
            {
                try { PadRouter.Swap(); } catch { }
                try { string dump = PadRouter.Dump(); Logger.LogInfo(string.Format("[YonderMultiplayerMod] F12 pads swapped -> {0}", dump)); Debug.Log(string.Format("[YonderMultiplayerMod] pads swapped {0}", dump)); } catch { }
                try { if (!ReferenceEquals(_p1Source, null)) ((LocalInputSource)_p1Source).LogButtonDump(); } catch { }
                try { if (!ReferenceEquals(_p2Source, null)) ((LocalInputSource)_p2Source).LogButtonDump(); } catch { }
            }
        }
        catch { }
        // Also swap via Start held both pads + Share any (secundario sem teclado)
        try
        {
            bool swapPad = false;
            try
            {
                bool s1 = false; bool s2 = false;
                try { s1 = PadRouter.IsBound ? PadRouter.IsP1ButtonHeld(6) : Input.GetKey(KeyCode.Joystick1Button6); } catch { s1 = false; }
                try { s2 = PadRouter.IsBound ? PadRouter.IsP2ButtonHeld(6) : Input.GetKey(KeyCode.Joystick2Button6); } catch { s2 = false; }
                // Require both shares held + any button press edge -> use GetKeyDown for share but held already, simplify: hold both shares 1 sec then press F12 alternative, here detect both shares down simultaneously as toggle
                // Duplicate detection for convenience: Share held on both pads + Start pressed on either
                bool st1 = false;
                try { st1 = Input.GetKeyDown(KeyCode.Joystick1Button7) || Input.GetKeyDown(KeyCode.Joystick2Button7); } catch { }
                try { if (PadRouter.IsBound) { if (PadRouter.IsP1ButtonDown(7) || PadRouter.IsP2ButtonDown(7)) st1 = true; } } catch { }
                if (s1 && s2 && st1) swapPad = true;
            } catch { }
            if (swapPad)
            {
                try { PadRouter.Swap(); } catch { }
                try { string dump2 = PadRouter.Dump(); Logger.LogInfo(string.Format("[YonderMultiplayerMod] Share+Start pads swapped -> {0}", dump2)); Debug.Log(string.Format("[YonderMultiplayerMod] pads swapped via Share+Start {0}", dump2)); } catch { }
            }
        }
        catch { }

        // F8 - dump diagnostico de trigger R2 (logga todos eixos 0..9 para achar R2 correto JP_X360) + PadRouter
        try
        {
            if (Input.GetKeyDown(KeyCode.F8))
            {
                try { string pr = PadRouter.Dump(); Logger.LogInfo(string.Format("[YonderMultiplayerMod] PadRouter {0}", pr)); Debug.Log(string.Format("[YonderMultiplayerMod] PadRouter {0}", pr)); } catch { }
                try { if (!ReferenceEquals(_p1Source, null)) ((LocalInputSource)_p1Source).LogTriggerDump(); } catch { }
                try { if (!ReferenceEquals(_p2Source, null)) ((LocalInputSource)_p2Source).LogTriggerDump(); } catch { }
                try { if (!ReferenceEquals(_p1Source, null)) ((LocalInputSource)_p1Source).LogButtonDump(); } catch { }
                try { if (!ReferenceEquals(_p2Source, null)) ((LocalInputSource)_p2Source).LogButtonDump(); } catch { }
                try { Logger.LogInfo("[YonderMultiplayerMod] F8 TriggerDump triggered"); } catch { }
            }
        }
        catch { }

        // Bussola P2 (Joy2 DPad-Up) + P1 anda livre durante bussola do P2
        try { YonderMultiplayerMod.Core.P2CompassPatch.PollP2Trigger(); } catch { }
        try { YonderMultiplayerMod.Core.P2CompassPatch.TickP1Drive(); } catch { }

        // Mapa P2 (Joy2 DPad-Down) — sessao exclusiva compartilhada, mundo pausado
        try { YonderMultiplayerMod.Core.P2MapPatch.PollP2Trigger(); } catch { }

        // Inventario P2 (Joy2 Triangle) — sessao exclusiva compartilhada, mundo pausado
        try { YonderMultiplayerMod.Core.P2InventoryPatch.PollP2Trigger(); } catch { }

        // Pesca: camera livre do pescador (orbita P1) + nao-pescador anda livre
        try { YonderMultiplayerMod.Core.P2FishingPatch.TickFisherCamera(); } catch { }
        try { YonderMultiplayerMod.Core.P2FishingPatch.TickP1DriveWhileP2Fishing(); } catch { }

        // Teleporte simetrico R2 (P1->P2) + T fallback — bloqueia durante cinematic/menu
        try
        {
            bool tp = false;
            try { if (!ReferenceEquals(_p1Source, null) && _p1Source.TeleportDown()) tp = true; } catch { }
            if (tp)
            {
                try
                {
                    PlayerController p1 = null;
                    try { p1 = PlayerRegistry.P1; } catch { p1 = null; }
                    if (!ReferenceEquals(p1, null)) CoopTeleport.TryTeleportToOther(p1);
                }
                catch { }
            }
        }
        catch { }

        // F6 - diagnostico P2PostMirror sob demanda (sempre loga p1 vs p2 comps/CB/PP)
        try
        {
            if (Input.GetKeyDown(KeyCode.F6))
            {
                Camera p1c = null;
                Camera p2c = null;
                GameObject p2go = null;
                try { p1c = Camera.main; } catch { p1c = null; }
                try { p2c = SplitScreen.GetP2Camera(); } catch { p2c = null; }
                try
                {
                    Transform t = SplitScreen.GetP2CameraTransform();
                    if (!ReferenceEquals(t, null)) p2go = t.gameObject;
                    else if (!ReferenceEquals(p2c, null) && !ReferenceEquals(p2c.gameObject, null)) p2go = p2c.gameObject;
                }
                catch { p2go = null; }
                // fallback p1 via CameraController se Camera.main nulo
                if (ReferenceEquals(p1c, null))
                {
                    try
                    {
                        CameraController cc = CameraController.instance;
                        if (!ReferenceEquals(cc, null))
                        {
                            System.Reflection.MethodInfo gm = cc.GetType().GetMethod("GetViewCamera", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
                            if (!ReferenceEquals(gm, null))
                            {
                                object v = gm.Invoke(cc, null);
                                if (v is Camera) p1c = (Camera)v;
                            }
                        }
                    }
                    catch { }
                }
                try { P2PostMirror.LogNow(p1c, p2c, p2go); } catch { try { P2PostMirror.LogNow(p1c, p2c); } catch { } }
                try { Logger.LogInfo("[YonderMultiplayerMod] F6 P2PostMirror LogNow triggered"); } catch { }
                try { Logger.LogInfo("[YonderMultiplayerMod] F6 " + YonderMultiplayerMod.Core.P2WaterDiag.DumpOcean()); } catch { }
            }
        }
        catch { }

        // F4 - diagnostico agua: liga/desliga fog nas DUAS cameras (responde "e fog?" de verdade)
        try
        {
            if (Input.GetKeyDown(KeyCode.F4))
            {
                try { YonderMultiplayerMod.Core.P2WaterDiag.ToggleFogBoth(Logger); } catch { }
            }
        }
        catch { }

        // F5 - diagnostico agua: cicla oceano NORMAL -> HIDDEN -> OPAQUE -> NORMAL
        try
        {
            if (Input.GetKeyDown(KeyCode.F5))
            {
                try { YonderMultiplayerMod.Core.P2WaterDiag.CycleOcean(Logger); } catch { }
            }
        }
        catch { }

        // F3 - diagnostico luz: GI lightBuffer, fog P1/P2, lights, lanterna (somente leitura)
        try
        {
            if (Input.GetKeyDown(KeyCode.F3))
            {
                try { YonderMultiplayerMod.Core.P2LightDiag.Dump(Logger); } catch { }
            }
        }
        catch { }

        // F10 - forca chuva (reservado): F10=RAINING, Shift+F10=STORM, F11=limpa lock -> AMBIENT
        try
        {
            if (Input.GetKeyDown(KeyCode.F10))
            {
                bool shift = false;
                try { shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift); } catch { shift = false; }
                WeatherEventType w = shift ? WeatherEventType.STORM : WeatherEventType.RAINING;
                try
                {
                    if (!ReferenceEquals(WeatherController.instance, null))
                    {
                        WeatherController.instance.SetWeather(w);
                        WeatherController.instance.LockWeatherState(true);
                    }
                }
                catch { }
                try { Logger.LogInfo(string.Format("[YonderMultiplayerMod] F10 Forced weather {0} (locked)", w)); } catch { }
                try { Debug.Log(string.Format("[YonderMultiplayerMod] F10 Forced weather {0}", w)); } catch { }
            }
            if (Input.GetKeyDown(KeyCode.F11))
            {
                try
                {
                    if (!ReferenceEquals(WeatherController.instance, null))
                    {
                        WeatherController.instance.LockWeatherState(false);
                        WeatherController.instance.SetWeather(WeatherEventType.NORMAL_AMBIENT);
                    }
                }
                catch { }
                try { Logger.LogInfo("[YonderMultiplayerMod] F11 Weather lock cleared -> AMBIENT"); } catch { }
                try { Debug.Log("[YonderMultiplayerMod] F11 Weather cleared"); } catch { }
            }
        }
        catch { }

        // Exemplo: Se você apertar a tecla F1 no teclado dentro do jogo, ele avisa no console
        if (Input.GetKeyDown(KeyCode.F1))
        {
            Logger.LogInfo("A tecla F1 foi pressionada!");
        }

        bool doDiag = false;
        try
        {
            if (Input.GetKeyDown(KeyCode.F2))
            {
                doDiag = true;
            }
            else if (Time.realtimeSinceStartup >= _nextDiagTime)
            {
                doDiag = true;
            }
        }
        catch (Exception ex)
        {
            Logger.LogInfo(string.Format("[YonderMultiplayerMod] Update diag trigger falhou: {0}: {1}", ex.GetType().Name, ex.Message));
        }

        if (doDiag)
        {
            try
            {
                _nextDiagTime = Time.realtimeSinceStartup + 10f;
            }
            catch
            {
                _nextDiagTime += 10f;
            }
            LogDiagnostics();
        }
    }

    private static bool TryRewiredSplitToggleButtonDown(int joystickIndex)
    {
        try
        {
            Type t = Type.GetType("Rewired.ReInput, Rewired_Core");
            if (ReferenceEquals(t, null)) return false;
            System.Reflection.PropertyInfo controllersProp = t.GetProperty("controllers");
            if (ReferenceEquals(controllersProp, null)) return false;
            object controllersObj = controllersProp.GetValue(null, null);
            if (ReferenceEquals(controllersObj, null)) return false;
            object joysticks = null;
            try
            {
                System.Reflection.PropertyInfo joysticksProp = controllersObj.GetType().GetProperty("Joysticks");
                if (!ReferenceEquals(joysticksProp, null)) joysticks = joysticksProp.GetValue(controllersObj, null);
            }
            catch { joysticks = null; }
            if (ReferenceEquals(joysticks, null)) return false;
            int count = 0;
            bool hasCount = false;
            try
            {
                System.Reflection.PropertyInfo countProp = joysticks.GetType().GetProperty("Count");
                if (!ReferenceEquals(countProp, null))
                {
                    object c = countProp.GetValue(joysticks, null);
                    if (c is int) { count = (int)c; hasCount = true; }
                }
            }
            catch { }
            if (hasCount && joystickIndex >= count) return false;
            object joy = null;
            try
            {
                System.Reflection.MethodInfo getItem = joysticks.GetType().GetMethod("get_Item", new Type[] { typeof(int) });
                if (!ReferenceEquals(getItem, null)) joy = getItem.Invoke(joysticks, new object[] { joystickIndex });
            }
            catch { joy = null; }
            if (ReferenceEquals(joy, null)) return false;
            int[] buttons = new int[] { 6, 8 };
            for (int bi = 0; bi < buttons.Length; bi++)
            {
                try
                {
                    System.Reflection.MethodInfo getBtnDown = joy.GetType().GetMethod("GetButtonDown", new Type[] { typeof(int) });
                    if (!ReferenceEquals(getBtnDown, null))
                    {
                        object r = getBtnDown.Invoke(joy, new object[] { buttons[bi] });
                        if (r is bool && (bool)r) return true;
                    }
                }
                catch { }
            }
            return false;
        }
        catch { return false; }
    }

    private void LogDiagnostics()
    {
        try
        {
            string pcStatus = "unknown";
            try
            {
                var inst = PlayerController.instance;
                pcStatus = (inst != null) ? "PlayerController.instance != null (carregado)" : "PlayerController.instance == null (ainda nao carregado)";
            }
            catch (Exception ex)
            {
                pcStatus = string.Format("PlayerController check falhou: {0}: {1}", ex.GetType().Name, ex.Message);
            }

            string joystickInfo = "unknown";
            try
            {
                var names = Input.GetJoystickNames();
                if (names == null)
                {
                    joystickInfo = "joystickNames == null";
                }
                else if (names.Length == 0)
                {
                    joystickInfo = "joystickNames=[] (nenhum joystick)";
                }
                else
                {
                    joystickInfo = string.Format("joystickNames=[{0}] ({1})", string.Join(", ", names), names.Length);
                }
            }
            catch (Exception ex)
            {
                joystickInfo = string.Format("joystickNames falhou: {0}: {1}", ex.GetType().Name, ex.Message);
            }

            string rewiredInfo = "unknown";
            try
            {
                // Uso de reflection para nao quebrar JIT se Rewired_Core.dll ausente em runtime
                var reInputType = Type.GetType("Rewired.ReInput, Rewired_Core");
                if (ReferenceEquals(reInputType, null))
                {
                    rewiredInfo = "Rewired.ReInput type nao encontrado (DLL ausente ou nao carregada)";
                }
                else
                {
                    string isReadyStr = "unknown";
                    try
                    {
                        var isReadyProp = reInputType.GetProperty("isReady");
                        if (!ReferenceEquals(isReadyProp, null))
                        {
                            var val = isReadyProp.GetValue(null, null);
                            isReadyStr = !ReferenceEquals(val, null) ? val.ToString() : "null";
                        }
                    }
                    catch (Exception ex2)
                    {
                        isReadyStr = string.Format("isReady falhou: {0}", ex2.GetType().Name);
                    }

                    string countStr = "unknown";
                    string playersStr = "null";
                    try
                    {
                        var playersProp = reInputType.GetProperty("players");
                        if (!ReferenceEquals(playersProp, null))
                        {
                            var playersObj = playersProp.GetValue(null, null);
                            if (!ReferenceEquals(playersObj, null))
                            {
                                playersStr = playersObj.ToString();
                                var pcProp = playersObj.GetType().GetProperty("playerCount");
                                if (!ReferenceEquals(pcProp, null))
                                {
                                    var c = pcProp.GetValue(playersObj, null);
                                    countStr = !ReferenceEquals(c, null) ? c.ToString() : "null";
                                }
                            }
                        }
                    }
                    catch (Exception ex2)
                    {
                        countStr = string.Format("playerCount falhou: {0}", ex2.GetType().Name);
                    }

                    rewiredInfo = string.Format("ReInput.isReady={0} | players.playerCount={1} | players={2}", isReadyStr, countStr, playersStr);
                }
            }
            catch (Exception ex)
            {
                rewiredInfo = string.Format("Rewired check falhou: {0}: {1}", ex.GetType().Name, ex.Message);
            }

            string isP1AvailableStr = "unknown";
            try
            {
                bool v = PlayerRegistry.IsP1Available;
                isP1AvailableStr = v.ToString();
            }
            catch (Exception ex)
            {
                isP1AvailableStr = string.Format("falhou:{0}", ex.GetType().Name);
            }

            string p2JoinRequestedStr = "unknown";
            try
            {
                bool v = PlayerRegistry.P2JoinRequested;
                p2JoinRequestedStr = v.ToString();
            }
            catch (Exception ex)
            {
                p2JoinRequestedStr = string.Format("falhou:{0}", ex.GetType().Name);
            }

            string joinKeyStr = "unknown";
            try
            {
                KeyCode kc = CoopConfig.JoinKeyAlternativo;
                joinKeyStr = kc.ToString();
            }
            catch (Exception ex)
            {
                joinKeyStr = string.Format("falhou:{0}", ex.GetType().Name);
            }

            string verboseStr = "unknown";
            try
            {
                bool v = CoopConfig.VerboseInputLog;
                verboseStr = v.ToString();
            }
            catch (Exception ex)
            {
                verboseStr = string.Format("falhou:{0}", ex.GetType().Name);
            }

            string anyKeyDownStr = "unknown";
            try
            {
                bool v = Input.anyKeyDown;
                anyKeyDownStr = v.ToString();
            }
            catch (Exception ex)
            {
                anyKeyDownStr = string.Format("falhou:{0}", ex.GetType().Name);
            }

            string joystickCountStr = "unknown";
            try
            {
                var names2 = Input.GetJoystickNames();
                if (ReferenceEquals(names2, null)) joystickCountStr = "0 (null)";
                else joystickCountStr = names2.Length.ToString();
            }
            catch (Exception ex)
            {
                joystickCountStr = string.Format("falhou:{0}", ex.GetType().Name);
            }

            Logger.LogInfo(string.Format("[YonderMultiplayerMod] Diag | IsP1Available={0} | P2JoinRequested={1} | JoinKeyAlternativo={2} | VerboseInputLog={3} | Input.anyKeyDown={4} | joystick count={5} | {6} | {7} | {8}", isP1AvailableStr, p2JoinRequestedStr, joinKeyStr, verboseStr, anyKeyDownStr, joystickCountStr, pcStatus, rewiredInfo, joystickInfo));
        }
        catch (Exception ex)
        {
            Logger.LogInfo(string.Format("[YonderMultiplayerMod] Diag outer exception: {0}: {1}", ex.GetType().Name, ex.Message));
        }
    }
}
