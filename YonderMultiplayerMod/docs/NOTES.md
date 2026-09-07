# YonderMultiplayerMod — NOTES (WP0 Baseline)

## Versões descobertas (2026-09-06)

- **Jogo:** Yonder: The Cloud Catcher Chronicles (Steam AppID 580200, buildid 2825053)
- **Unity:** `5.6.5f` — evidência: `YonderCCC.exe` FileVersion `5.6.5.11926743` (ProductVersion `5.6.5.64727`). `UnityEngine.dll` sem FileVersion (0.0.0.0) mas Runtime `v2.0.50727` (.NET 3.5 / Mono legacy). `globalgamemanagers` binário contém strings `Joy1Axis` típicas Unity 5.x.
- **BepInEx:** `5.4.23.5` (`5.4.23.5+57f1fb859bd4d0264cd2a59074d0e96c6a492a33`) — `BepInEx.dll` em `BepInEx/core/`
- **Harmony:** `0Harmony.dll` presente em `BepInEx/core/` (BepInEx supre HarmonyXInterop também)
- **.NET Target:** `v3.5` (`net35`) no csproj — Unity 5.6 CLR2 / Mono legacy (sem interpolação, sem ?., sem Action/Func, sem LINQ)
- **Assembly-CSharp:** presente em `YonderCCC_Data/Managed/Assembly-CSharp.dll` — contém `PlayerController` com `public static PlayerController instance` (confirmado por reflexão)
- **Rewired:** `Rewired_Core.dll` v `1.0.0.0` (Guavaman Enterprises, © 2014) em `Managed/` + `Rewired_Windows_Lib.dll`. Tipo `Rewired.ReInput` confirmado por reflexão.
- **UnityEngine.UI:** `UnityEngine.UI.dll` presente em `Managed/`
- **InControl:** `InControl.dll` **AUSENTE** em `Managed/` — não adicionar referência (quebraria build)

## Referências no csproj

- **Base (já existiam):** `0Harmony`, `Assembly-CSharp`, `BepInEx`, `UnityEngine` — HintPath relativo `..\..\..\..\Program Files (x86)\Steam\...` que resolve para `C:\Program Files (x86)\Steam\...`
- **Adicionadas em WP0:**
  - `UnityEngine.UI` → `YonderCCC_Data/Managed/UnityEngine.UI.dll` (existe, verificado)
  - `Rewired_Core` → `YonderCCC_Data/Managed/Rewired_Core.dll` (existe, verificado)
- **Não adicionadas (documentado risco):**
  - `InControl` → não existe no disco; adicionar quebraria build. Se futuro precisar, verificar novamente o Managed folder.
  - `Rewired_Windows_Lib` → não necessário para compilação (só runtime nativo)
  - `UnityEngine.Networking` → presente mas não usado em WP0

## Riscos — HintPath absoluto / relativo frágil

- **HintPath relativo para caminho absoluto:** o csproj usa `..\..\..\..\Program Files (x86)\...` que assume workspace em `C:\GameDev\Mods\Yonder Multiplayer\YonderMultiplayerMod\`. Se o repo for clonado em `D:\` ou em outra profundidade, todos os HintPaths quebram. Isso é esperado em mod local mas impede CI portátil.
- **Mitigação futura sugerida (não aplicada em WP0 para preservar escopo):**
  - Usar `$(YonderDir)` MSBuild property ou `Directory.Build.props` para parametrizar o caminho Steam
  - Ou copiar DLLs para `libs/` versionadas e referenciar relativo ao repo
  - Ou usar `BepInEx.PluginPath` resolving em runtime sem hardcode de HintPath
- **BepInEx / Unity acoplamento:** o build copia DLLs para `bin/Debug/` mas não valida se estão carregadas em runtime. Se usuário tiver BepInEx 6.x (BepInEx.NET), o path `BepInEx/core` muda para `BepInEx/core` + `BepInEx/plugins` — ainda compatível, mas testar.
- **Rewired ausente em runtime:** código WP0 usa `Type.GetType("Rewired.ReInput, Rewired_Core")` + reflection para não quebrar JIT se DLL faltar. Mesmo com referência de compilação, o acesso é 100% reflexivo + try/catch + null checks.
- **PlayerController.instance:** só é não-nulo após cena carregada. Diagnóstico loga `== null` até lá — não é erro.

## Diagnóstico WP0 (sem gameplay)

- **Awake:** loga `Application.unityVersion`, `Info.Metadata.Name/GUID/Version`, `BepInEx.Paths.BepInExRootPath / PluginPath / ProcessName` — tudo em try/catch com `Logger.LogInfo` apenas.
- **Update:** preserva `F1` log original. Acrescenta `F2` trigger manual + timer a cada 10s (`Time.realtimeSinceStartup`) que chama `LogDiagnostics()`.
- **LogDiagnostics:** `PlayerController.instance != null`, `ReInput.isReady / players.playerCount` (reflection), `Input.GetJoystickNames()` — cada bloco com try/catch + null check, outer try/catch também. Nenhum `Logger.LogWarning/Error`, nenhum `Harmony`, sem spawn/câmera/input P2.

## WP2.1 — Clone sanitizado + SaveGuard (fundação)

- **PlayerRegistry:** adicionados `P2`, `IsP2Active`, `SetP2(c)`, `ClearP2()` (lock + try/catch). `P2JoinRequested` preservado. Todos acessos P1/P2 via registry.
- **CoopSpawner:** `TrySpawnP2(ManualLogSource log, IInputSource p2source)` com guards `IsP1Available && !IsP2Active && P1!=null`; flag estática `isCloning` para Harmony skip; `Instantiate(P1.gameObject)` dentro de `isCloning=true/false`; `SetActive(false)` + sanitização: nome `Player(P2)`, tag `CoopP2`, `SetGUID(Guid.NewGuid())`, `type=PLAYER`, layer `Player` recursivo, `dollData.Clone()+SetLinkedSkeleton+BuildOrUpdatePaperDoll`, destruir `AudioListener`/`AkGameObj`, manter 1 par `InterpolatedTransform`/`Updater` + `ForgetPreviousTransforms`, `DestroySpriteCompanion`+`Companions.Reset`/`CritterFollowers.Reset`+`Detach*`+`RemoveAllMovement`+`SetPlayerPos(P1.pos+right*2)`; `SetP2` e log `P2 spawned`. `DespawnP2()` destrói GO e `ClearP2()`. Sem `CoopPlayer`/movimento (P2 parado OK neste WP).
- **SaveGuard:** Harmony patches `PreInitActor` (prefix skip quando `CoopSpawner.isCloning`) e `Serialize(bool)` + `Serialize(PersistentDataStore,bool)` (prefix skip quando `__instance == PlayerRegistry.P2`). Aplicado via `Harmony.CreateAndPatchAll` em `SaveGuard.Init(Logger)` chamado no `Plugin.Awake` com try/catch.
- **Plugin:** preserva 100% WP1 `F1/F2/diag/Tick`; adiciona `SaveGuard.Init`, subscribe `OnP2JoinRequest -> TrySpawnP2`, `OnDestroy` desinscreve e `DespawnP2`.
- **csproj:** `TargetFrameworkVersion v3.5` confirmado; `Compile Includes` para `CoopSpawner.cs` e `SaveGuard.cs`.
- **net35 guard:** sem `$"`, sem `?.`, sem `Action`/`Func`, sem LINQ; `string.Format` + `ReferenceEquals` + `delegate` custom.

## WP2.2 — Locomoção P2 independente (CoopPlayer drive direto, SEM Harmony em PollInput)

- **CoopPlayer (Core/CoopPlayer.cs — novo):** `MonoBehaviour` com `Init(IInputSource source)` (cached `PlayerController p2 = GetComponent`), `FixedUpdate`: se `_source`/`p2` nulos ou `PlayerRegistry.P1/P2` nulos ou `GameController.instance.GetGameState()!=GAME` (via reflexao `GetGameState()` + fallback `TimeController.IsGamePaused()`, se reflexao falhar assume drive sempre) => `RemoveAllMovement` (p2.RemoveAllMovement + loco.RemoveAllMovement + zera cached via reflexao) e return; senão lê `source.MoveX/MoveY/JumpDown/InteractDown`, clamp, aplica `p2.Action_SetHorVertAxis(mx,my)` (fallback reflexao `cachedHorInput/Vert`), `p2.loco.QueueJump()` (fallback reflexao `loco.QueueJump`), debounce `InteractDown` 0.2s via `Time.realtimeSinceStartup` (neste WP sem pickup, só não quebra P1). Nunca toca P1 nem `InputController`. Drive via `cachedHorInput/Vert` + `Locomote` nativo garante colisão CharacterController (não atravessa chão). P2 parado com input zero.
- **CoopSpawner (edit):** após `SanitizeClone` + `PlayerRegistry.SetP2(p2)`, adiciona `cloneGO.AddComponent<CoopPlayer>().Init(p2source)` (try/catch + log). Resto intocado; layer Player + type PLAYER já garantidos; sem Harmony novo.
- **LocalInputSource (edit SÓ eixo P2):** P1 preservado (WASD/setas + Horizontal/Vertical + rewired Move Horizontal/Vertical). P2 isolado: `TryGetRewiredJoystick2Axis(0/1)` via `ReInput.controllers.Joysticks[1]` por reflexao (`Joysticks` prop, `Count`, `get_Item(1)` ou `GetJoystick(1)`, valida `name` contém `Wireless` (case-insensitive) ou `axisCount>0` ou `Count>=2`, lê `GetAxis(int)`/`GetAxisRaw`/`axes[].value`); se valor presente retorna com `deadzone 0.2` + `Mathf.Clamp(-1,1)` e se joystick válido mas dentro deadzone retorna 0 (não cai para fallback que pegaria P1). Fallback Unity: `Input.GetAxis("Joystick 2 Axis X/Y")` → `Horizontal2/Vertical2` → `Horizontal_P2/Vertical_P2` → `Joystick2 Axis X/Y` (tudo try/catch, `IsAxisConfigured` para decidir se zero é intencional); **nunca** eixo genérico `Horizontal` para P2. `JumpDown`/`InteractDown` apenas `Joystick2Button0/1`, `AnyButtonDown` apenas `Joystick2Button0-19`. `ApplyDeadzoneClamp` e `TryGetRewiredJoystick2Axis` 100% reflexivo + try/catch.
- **csproj:** adicionado `Compile Include="Core\CoopPlayer.cs"`.
- **net35 guard:** sem `$"`, sem `?.`, sem `Action`/`Func`/`LINQ`; `string.Format` + `ReferenceEquals` + `Mathf.Clamp`.
- **Descoberta drive loco:** `PlayerController.Action_SetHorVertAxis(hor,vert)` escreve `cachedHorInput/Vert`; `FixedTick` chama `EvaluatePlayerInput` (usa cached) → `loco.Locomote(vector,speed,horAngle,delta,scaler)` → `CCLocomote` com `CharacterController.Move`; `loco.QueueJump()` enfileira pulo; `RemoveAllMovement` zera `currentVel` + `SimpleMove(Vector3.zero)` + `cachedHorInput/Vert=0`. Input vanilla via `InputController.PlayerInput_Movement()` → `PlayerController.instance.Action_SetHorVertAxis(PollInput_MoveX/Y)`; CoopPlayer replica sem tocar `InputController`.

## Próximos passos (para WP3 — split/câmera/online)

- Câmera follow/split sem quebrar `CameraController`
- Pickup/interação P2 (`AttemptInteraction` isolado) pós debounce
- Inventário separado e sync online (WP3)

## Verificação WP0

- Comando: `msbuild "C:\GameDev\Mods\Yonder Multiplayer\YonderMultiplayerMod\YonderMultiplayerMod.csproj" /p:Configuration=Debug` (fallback `dotnet build`)
- Resultado esperado: Build limpo Debug, sem warnings de referência ausente
- Arquivos permitidos tocados: `Plugin.cs`, `YonderMultiplayerMod.csproj`, `docs/NOTES.md` (criado), `README_MOD.md` (criado se útil)
- Nenhum arquivo fora de `C:\GameDev\Mods\Yonder Multiplayer\` tocado — `C:\GameDev\Mods\Yonder The Cloud Catcher Chronicles\` somente leitura

## Verificação WP2.1

- Comando: `dotnet build -c Release` (net35, Unity 5.6 CLR2)
- Resultado esperado: Build Release limpo, 0 warnings de `$"`/`?.`/LINQ/`Action` (grep deve retornar vazio para `\$"|event Action|\?\.` no mod source); `isCloning|SaveGuard|CoopSpawner|PlayerRegistry.P2` presente
- Arquivos permitidos: `Core/CoopSpawner.cs` (novo), `Core/SaveGuard.cs` (novo), `Core/PlayerRegistry.cs` (P2/IsP2Active/SetP2/ClearP2), `Plugin.cs` (subscribe OnP2JoinRequest->spawn), `YonderMultiplayerMod.csproj` (Compile Includes), `docs/NOTES.md` (corrigido net35)
- Proibido tocar: `P2JoinWatcher.cs`, `LocalInputSource.cs`, `IInputSource.cs`, `CoopConfig.cs` (salvo build), criar `CoopPlayer`/`Camera` (são WP2.2+)

## Verificação WP2.2

- Comando: `dotnet build -c Release` (net35, Unity 5.6 CLR2)
- Resultado esperado: Build Release limpo, 0 patch `PollInput` no mod, sem Harmony novo, `grep "PollInput|Harmony|GetPlayer\(1\)"` reporta apenas sondagem legada ou vazio, `CoopPlayer`/`LocalInputSource`/`CoopSpawner` presentes
- Arquivos permitidos: `Core/CoopPlayer.cs` (novo), `Core/CoopSpawner.cs` (AddComponent Init), `Core/LocalInputSource.cs` (SÓ P2 eixo), `YonderMultiplayerMod.csproj` (Compile Include), `docs/NOTES.md`
- Proibido: `PlayerRegistry`, `Plugin`, `P2JoinWatcher`, `SaveGuard`, `IInputSource`, `CoopConfig`, Harmony novo

## WP3.1 — Split-screen vertical (P1 topo / P2 baixo, ultrawide 2560x1080)

- **Core/SplitScreen.cs (novo, static):** `EnableSplit()`: `p1cam = CameraController.instance.viewCamera` (try/catch + fallback `Camera.main` + `FindObjectsOfType<Camera>`), `p1cam.rect=(0,0.5,1,0.5)` (P1 topo), cria `p2camGO "CoopP2Camera"` + `Camera` (`CopyFrom(p1cam)` + copia `cullingMask/depth/near/far/fov/clearFlags/backgroundColor/orthographic/size`), `rect=(0,0,1,0.5)` (P2 baixo), `targetTexture=null`; destrói `AudioListener/AkGameObj/AkAudioListener/AkBank` no ramo P2; garante só 1 `AudioListener` enabled (P1) via `FindObjectsOfType<AudioListener>` + destroy/disable no P2 + enable P1. `_defaultOffset` copiado de `CameraController.defaultGameCameraTargetPos` via reflexão (fallback `Vector3.up*2`). `DisableSplit()`: destrói `p2camGO`, restaura `p1cam.rect=(0,0,1,1)`, `AudioListener` P1 on. `Tick()`: se `!CoopConfig.SplitEnabled` ou `!PlayerRegistry.IsP2Active` ou `GameController.GetGameState()!=GAME` (reflexão) => `DisableSplit`; se `cinematicCameraRig` ativo (reflexão `CameraController.instance` fields `cinematicCameraRig/cinematicCamera/cutsceneRig` + `activeInHierarchy`) => `DisableSplit` temporário single-P1; senão garante split ativo (`EnableSplit` se necessário) e enforce `rect` top/bottom, `follow P2 = P2.GetBodyPos()/GetPos()/transform.position + offset` posicionando `p2cam` como espelho do follow P1 (`delta = p1cam.pos - (P1pos+offset)`, `p2cam.pos = P2pos+offset+delta`, `rotation = p1cam.rotation`), sem escrever em `CameraController.viewCamera`; enforce single `AudioListener`. Tudo `try/catch`, `ReferenceEquals`, `string.Format`, sem `$"`/`?.`/`Action`/`Func`/`LINQ`.
- **CoopConfig (edit mínimo):** adicionados `SplitEnabled=true` (master) + `SplitVertical=true` (stacked topo/baixo default ultrawide; false reserva lado-a-lado futuro), preserva `EnableJoinInMenus/JoinKeyAlternativo/VerboseInputLog`.
- **CoopSpawner (edit mínimo):** após `P2 spawned` chama `SplitScreen.EnableSplit()`; `DespawnP2()` chama `SplitScreen.DisableSplit()` antes de destruir GO — resto intocado.
- **Plugin (edit mínimo):** `Update` -> `SplitScreen.Tick()` após `P2Watcher.Tick`; `OnP2JoinRequested` -> `SplitScreen.EnableSplit()` se `IsP2Active` após `TrySpawnP2`; `OnDestroy` -> `SplitScreen.DisableSplit()` antes de `DespawnP2`; preserva 100% WP1 `F1/F2/diag` + WP2 `SaveGuard/OnP2JoinRequest` wiring.
- **csproj:** adicionado `Compile Include="Core\SplitScreen.cs"`.
- **net35 guard:** sem `$"`, sem `?.`, sem `Action`/`Func`/`LINQ`; `string.Format` + `ReferenceEquals` + `Vector3/Rect`.
- **Descoberta câmera:** `CameraController.instance.viewCamera` (singleton + CameraRig escreve viewCamera.transform todo frame) + `SceneController gameCameraGO/VO` + `GameController.GetGameState()` para gate GAME vs pausa/cutscene. `p2cam` espelha rotação e delta de `p1cam` sem tocar `CameraController`.

## Verificação WP3.1

- Comando: `dotnet build -c Release` (net35, Unity 5.6 CLR2)
- Resultado esperado: Build Release limpo, `grep "SplitScreen|AudioListener|camera.rect"` reporta hits em `SplitScreen.cs/CoopSpawner/Plugin`, `grep "\$\"|event Action|\?\."` vazio (net35 guard), 1 AudioListener em split, cutscene/pausa/menu => single-P1
- Arquivos permitidos: `Core/SplitScreen.cs` (novo), `Plugin.cs` (Tick/Enable/Disable), `Core/CoopConfig.cs` (SplitEnabled/SplitVertical), `Core/CoopSpawner.cs` (Enable/Disable), `YonderMultiplayerMod.csproj`, `docs/NOTES.md`
- Proibido tocar: `PlayerRegistry/P2JoinWatcher/LocalInputSource/CoopPlayer/SaveGuard/IInputSource`
