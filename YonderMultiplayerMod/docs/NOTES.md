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

## PKG-1 + PKG-2 — Gate de gameplay + spawn saudável (fix NRE menu/FRONTEND/LOAD + Tag + clone seguro)

- **Sintomas anteriores:** join antes do save => `P2 spawned` no menu + `NullReferenceException SetPlayerPos<-Reset<-InitActor<-ActorStart` + `Tag: C is not defined.`; mesmo NRE em gameplay. `IsP1Available=True` até no menu, então gate insuficiente.
- **Core/GameplayGate.cs (novo):** `IsGameplayReady()` = `GameController.GetGameState().ToString()=="GAME"` via reflection (`Type.GetType("GameController, Assembly-CSharp")` + `instance` field/property + `GetGameState` Invoke, padrão SplitScreen.cs:102-139) + `!cine` (IsCinematicActive via `CameraController.instance` fields `cinematicCameraRig/cinematicRig/...` + `activeInHierarchy`, se trivial) + `IsP1Available`; `GameController.instance` nulo => `false`. Try/catch total, sem `$"`/`?.`/`LINQ`.
- **Core/P2JoinWatcher.cs (edit):** early-return se `!GameplayGate.IsGameplayReady()` com log `[YonderMultiplayerMod] gate fechado`, respeita `CoopConfig.EnableJoinInMenus==true` como bypass (bypass mantém comportamento de testes em menu). Mantém 100% da lógica `AnyButtonDown`/`F9`/`VerboseInputLog` existente; gate verifica após `p1Available` e antes de `RequestP2Join`, loga apenas quando há tentativa de join (`anyButton||F9`).
- **Core/CoopSpawner.cs (edit):** gate em `TrySpawnP2:15` (checa `GameplayGate.IsGameplayReady()` salvo bypass antes de qualquer spawn); `isCloning bool` -> `int` counter + `HashSet<int> pendingCloneIDs`; set pending antes de `Instantiate` (incrementa `isCloning`, após `Instantiate` adiciona `cloneGO.GetInstanceID()` + `p2.GetInstanceID()` ao set), clear após `SetActive(true)+log` (remove ambos IDs); `RemoveAllMovement` guardado; tag `CoopP2` removida -> `Untagged` direto (`cloneGO.tag="Untagged"`); init manual mínimo sem `SetPlayerPos`: `cachedTransform=transform`, `cachedPos` (ou `m_cachedPos`) via reflection `=target`, `safeRespawnPos` array via reflection `safeRespawnNum` (ou `m_safeRespawnNum`) índice = num clampado `arr[idx]=target`, `ForgetPreviousTransforms` em `p2.interpolatedTransform` + `GetComponentInChildren`, `position` direto `cloneGO.transform.position=p2.transform.position=target`; `RemoveAllMovement` guardado antes/depois. Preserva `SetGUID/type/layer/dollData/SanitizeInterpolated/RemoveAudio`.
- **Core/SaveGuard.cs (edit):** adiciona Prefix `InitActor` + `ActorStart` (em `Actor`) que retorna `false` (skip) quando `instanceID` (`__instance.GetInstanceID()` ou `gameObject.GetInstanceID()`) em `pendingCloneIDs`; mantém `PreInitActor` (agora `isCloning!=0`) + `Serialize(bool)` (skip quando `__instance==P2`). `PatchAll` continua capturando todos; `Init` com try/catch + log. Evita `NRE Reset<-InitActor<-ActorStart` durante clone pending.
- **Core/CoopConfig.cs (edit doc):** só documenta `EnableJoinInMenus` (bypass do gate); sem flags novas, preserva `JoinKeyAlternativo/VerboseInputLog/SplitEnabled/SplitVertical`.
- **Plugin.cs (mínimo):** preservado 100% WP1/WP2/WP3.1 wiring; sem lógica nova (gate já em watcher/spawner). `SaveGuard.Init` + `OnP2JoinRequest` intactos.
- **csproj:** adiciona `Compile Include="Core\GameplayGate.cs"`.
- **net35 guard:** sem `$"`, sem `?.`, sem `Action`/`Func`/`LINQ`; `string.Format` + `ReferenceEquals` + `try/catch` + reflection `Type.GetType`.
- **Descoberta gate:** `GameController.GetGameState()` enum `GAME` vs `FRONTEND/LOAD/PAUSED` + `CameraController cinematicCameraRig.activeInHierarchy` + `PlayerRegistry.IsP1Available`; `IsGameplayReady` retorna `false` se `instance` nulo (cena não carregada), impedindo spawn no menu mesmo com `IsP1Available` legado true.

## Verificação PKG-1+2

- Comando: `dotnet build -c Release` (net35, Unity 5.6 CLR2) — exit 0, 0 warnings relevantes
- Resultado esperado: `grep "GameplayGate|gate fechado|pendingClone|Untagged"` reporta hits em `GameplayGate.cs/P2JoinWatcher/CoopSpawner/SaveGuard`; `grep "\$\"|event Action|\?\\."` vazio (net35 guard); `isCloning` agora `int` + `pendingCloneIDs` visível; tag `CoopP2` removida
- Arquivos permitidos: `Core/GameplayGate.cs` (novo), `Core/P2JoinWatcher.cs` (gate early-return + log), `Core/CoopSpawner.cs` (gate+counter+pending+Untagged+init manual), `Core/SaveGuard.cs` (InitActor+ActorStart pending skip), `Core/CoopConfig.cs` (doc EnableJoinInMenus), `Plugin.cs` (mínimo), `YonderMultiplayerMod.csproj` (Include), `docs/NOTES.md`
- Proibido tocar: `CoopPlayer/LocalInputSource/SplitScreen/PlayerRegistry/IInputSource` — intocados

## PKG-3+4+5 — Throttle log drive 1/s + ApplyRects vertical/horizontal + P2PostMirror

- **Core/CoopPlayer.cs (PKG-3):** adiciona throttle 1/s em FixedUpdate com `MoveX/Y` + `cachedHor/Vert` via reflection `cachedHorInput/Vert` + `loco velocity` (`currentVel/velocity` via reflection) + `position delta` via `_lastPos/Vector3.Distance`; `JumpDown->QueueJump` já ok preservado; log quando pausa via `MaybeLogPause()` com `state` via `GameController.GetGameState()` + throttle 1/s (`Debug.Log "[YonderMultiplayerMod] CoopPlayer paused state=..."`); `MaybeLogDrive` loga `"[YonderMultiplayerMod] CoopPlayer drive mx=.. my=.. cachedHor=.. cachedVert=.. vel=.. dPos=.. pos=.."` provando `mx->cached->pos`; sem Harmony PollInput, só drive direto FixedUpdate. Campos `_nextLogTime/_lastPos/_hasLastPos`.

- **Core/SplitScreen.cs (PKG-4):** extrai `ApplyRects()` lendo `CoopConfig.SplitVertical` — stacked `P1(0,0.5,1,0.5)/P2(0,0,1,0.5)` vs side-by-side `P1(0,0,0.5,1)/P2(0.5,0,0.5,1)` com `Mathf.Clamp` 0..1; `EnableSplit()` e `Tick()` chamam `ApplyRects()`; toggle sem Destroy na troca (só atualiza `rect`, não recria `p2camGO`). Preserva `CopyFrom` + `cullingMask/depth/...`.

- **Plugin.cs (PKG-4):** toggle `F7` em `Update` + `Joy1Start+Joy2Start (Button7 ambos no mesmo frame -> Joystick1Button7 && Joystick2Button7 com GetKeyDown)` flipa `CoopConfig.SplitVertical = !cur` + `SplitScreen.ApplyRects()` + `Logger.LogInfo "split H/V toggled -> V/H"` (contém literal `split H/V` para grep); preserva tudo (`F1/F2/diag/Tick/P2Watcher`).

- **Core/P2PostMirror.cs (PKG-5 NOVO) + 1 call em SplitScreen após CopyFrom:** copiar barato seguro `depthTextureMode/renderingPath/useOcclusionCulling/hdr/allowHDR/allowMSAA` p1->p2; logar 1x nomes dos Components na p1cam (`p1cam.GetComponents<Component>()` -> `Debug.Log "P2PostMirror p1cam comps: ..."`); copiar barato e desabilitar caro: `PP_JDoF` disabled por padrão (via `enabled=false` + `Behaviour.enabled` + shader unsupported check `shader.isSupported==false -> disabled`); NUNCA copiar `HBAO/PP_PostLighting/GIProxy` CommandBuffers salvo flag `P2PostMirrorHBAO=false` default (faz `RemoveAllCommandBuffers()` + `enabled=false` nos comps HBAO/PostLighting/GIProxy); se shader unsupported deixa disabled; respeita `CoopConfig.P2PostMirrorCheap=true` e `P2PostMirrorHBAO=false`.

- **Core/CoopConfig.cs (PKG-5):** adiciona `P2PostMirrorCheap=true`, `P2PostMirrorHBAO=false` + documenta `SplitVertical` (stacked vs side-by-side com clamp + ApplyRects); preserva `EnableJoinInMenus/JoinKeyAlternativo/VerboseInputLog/SplitEnabled`.

- **csproj + NOTES.md:** csproj adiciona `Compile Include="Core\P2PostMirror.cs"`; NOTES documenta PKG-3/4/5.

- **net35 guard:** sem `$"`, sem `?.`, sem `Action/Func/LINQ`; `string.Format` + `ReferenceEquals` + `try/catch` + `Type.GetType` + `Mathf.Clamp`.

- **Descoberta P2PostMirror:** `Camera depthTextureMode/renderingPath/useOcclusionCulling/hdr/allowMSAA` baratos; `PP_JDoF` caro desabilitado evita invalid pass e rosa/preto bottom; HBAO off mantém custo ~igual.

## Verificação PKG-3+4+5

- Comando: `dotnet build -c Release` (net35, Unity 5.6 CLR2) — exit 0
- Resultado esperado: `grep "ApplyRects|split H/V|P2PostMirror|CoopPlayer drive"` reporta hits em `CoopPlayer.cs/SplitScreen.cs/Plugin.cs/P2PostMirror.cs`; `grep "\$\"|event Action|\?\\."` vazio (net35 guard); `F7` alterna sem recriar câmera (ApplyRects sem Destroy); bottom sem rosa/preto e sem novo "invalid pass" com HBAO off.
- Arquivos permitidos: `Core/CoopPlayer.cs` (throttle log), `Core/SplitScreen.cs` (ApplyRects + P2PostMirror call), `Plugin.cs` (F7 + Joy7+7 flip), `Core/P2PostMirror.cs` (novo), `Core/CoopConfig.cs` (2 flags + doc), `YonderMultiplayerMod.csproj` + `docs/NOTES.md`.
- Proibido tocar: `P2JoinWatcher/GameplayGate/CoopSpawner/SaveGuard/PlayerRegistry/LocalInputSource/IInputSource` — intocados.

## PKG-6 — 3 bloqueadores do review (Fix P2 anda + rejoin + IDs)

- **B1 P2InputGuard (Core/P2InputGuard.cs):** removidos Prefixes `FixedTick` e `EvaluatePlayerInput` que pulavam P2 inteiro (`return false`) — deixam vanilla rodar e preservar `loco.Locomote/QueueJump`; mantido SÓ `Action_SetHorVertAxis` com guarda `if (_coopDriveActive) return true` (drive CoopPlayer passa) senão `IsP2Instance` => `Debug.Log "[YonderMultiplayerMod] P2InputGuard drive-override id=... hor=... vert=..."` + `return false` (bloqueia P1 input contaminar P2; P2 anda via CoopPlayer drive). Log contém literal `drive-override` para grep. `IsP2Instance` já prefere `ReferenceEquals(Registry.P2)` primário e HashSet secundário. Adicionados `UnregisterP2(p2)` e `UnregisterAll()` que `lock _p2Ids.Clear/Remove` + `Debug.Log "[YonderMultiplayerMod] P2InputGuard unregistered"`. Nenhum `$"`/`?.`/`Action`/`Func`/`LINQ`.

- **B2 Rejoin (Core/PlayerRegistry.cs):** `ClearP2()` agora `lock { _p2=null; _p2JoinRequested=false; }` + `Debug.Log "[YonderMultiplayerMod] join reset"` + `P2InputGuard.UnregisterAll()` sob try/catch; adicionado `ResetJoin()` mesmo padrão (`join reset` log sob lock) para reset explícito; mantém disparo único enquanto `IsP2Active` (checks em `RequestP2Join` intactos). `DespawnP2` limpa P2 mas agora também reseta join, permitindo despawn=>rejoin.

- **B3 IDs (Core/P2InputGuard.cs + CoopSpawner.cs + PlayerRegistry.cs):** `_p2Ids` nunca limpo fix: `CoopSpawner.DespawnP2()` chama `P2InputGuard.UnregisterP2(p2)` antes de Destroy + `UnregisterAll()` antes de `ClearP2`; `PlayerRegistry.ClearP2()` também `UnregisterAll()` (path duplo garante limpeza mesmo se Despawn não chamado). Evita ID reciclado congelar P1 (P1 nunca é false-positivo P2). Log `unregistered` em ambos.

- **CoopPlayer (Core/CoopPlayer.cs):** re-assert pós-vanilla para ordem: armazena `_lastMx/_lastMy/_hasLastDrive` em `FixedUpdate` após drive; novo `Update()` re-aplica `_p2.Action_SetHorVertAxis(_lastMx,_lastMy)` dentro de `BeginCoopDrive/EndCoopDrive` (fallback reflexão `cachedHorInput/Vert`) — garante que mesmo se vanilla `FixedTick` rodou antes, o cached P2 persiste; `Awake/Init` inicializam `_hasLastDrive`. Nunca pula `FixedTick/Evaluate`.

- **csproj:** sem mudança (net35); `docs/NOTES.md` atualizado.

- **net35 guard:** sem `$"`/`?.`/`Action`/`Func`/`LINQ`; `string.Format` + `ReferenceEquals` + `try/catch`.

## Verificação PKG-6

- Comando: `dotnet build -c Release` — exit 0, 0 errors, 3 warnings obsoletos `Camera.hdr` apenas.
- `grep "FixedTick|EvaluatePlayerInput"` vazio (prefix removido); `grep "drive-override|join reset|unregistered|ResetJoin"` hits em `P2InputGuard.cs/PlayerRegistry.cs/CoopSpawner.cs/CoopPlayer.cs`; `grep "\$\"|\\?\\.|System\\.Action|System\\.Func|LINQ"` vazio; `grep proibido` em `Plugin.cs/LocalInputSource.cs/etc` vazio.
- Arquivos permitidos tocados: `Core/P2InputGuard.cs`, `Core/CoopPlayer.cs`, `Core/PlayerRegistry.cs`, `Core/CoopSpawner.cs`, `YonderMultiplayerMod.csproj` (intocado), `docs/NOTES.md`.
- Proibido intocado: `Plugin.cs`, `P2JoinWatcher.cs`, `LocalInputSource.cs`, `IInputSource.cs`, `GameplayGate.cs`, `SaveGuard.cs`, `SplitScreen.cs`, `P2PostMirror.cs`, `CoopConfig.cs`.

## PKG-7 — Fix p2 light leak (global fog/ambient + bloom isolation) + F6 harness

- **Sintoma:** Ao mover camera P1, luz/fog/ambient em P2 mudava junto (bloom também). Causa: `WorldFXController.UpdateDependantSystems()` em `WorldFXController.cs:369` + `CameraController.UpdateCameraShaderGlobals()` em `CameraController.cs:581` setam `Shader.SetGlobalMatrix` (`gViewProj` / `gViewProjInv` / `gClipToWorld` / `_ViewProjInv` / `fogMappingParams` / `DirLight*` / `Ambient*` / `FogGlobals*`) sempre a partir de `CameraController.instance.GetActiveCameraObject().camera` (P1). `PP_PostLighting.SetGIComposite/SetAOComposite` em `PP_PostLighting.cs:84,98` fazem `Shader.EnableKeyword("ENABLE_GI"/"ENABLE_AO")` global por camera — corrida P1 vs P2. `GIProxy_Deferred.m_LightBuffer` `GIProxy_Deferred.cs:82` singleton `Screen.width` e `PP_JDoF.downsampleChain` `PP_JDoF.cs:80` screen-size + `Shader.SetGlobalTexture("_Prev*BlurTexture")` `PP_JDoF.cs:171` global — ultimo a renderizar vence em ambas viewports.

- **Core/P2GlobalFix.cs (novo):** Isola `gViewProj` / `gViewProjInv` / `gClipToWorld` / `_ViewProjInv` + keywords `ENABLE_AO` / `ENABLE_GI`. Hooka `Camera.onPreCull` + `Camera.onPreRender` (net35 delegate) em `SplitScreen.EnableSplit()` `SplitScreen.cs:632` e deshook em `DisableSplit()` `SplitScreen.cs:642` + `Plugin.OnDestroy()` `Plugin.cs:111`. Antes de cada camera renderizar, `OnPreCull` chama `PushMatrices(cam)` (reconstrói `gpuProj*worldToCameraMatrix` com OpenGL fix paridade `WorldFXController.cs:392`), `OnPreRender` chama `PushKeywordsP1/P2` (`ENABLE_AO` forcado OFF para P2 quando `CoopConfig.P2PostMirrorHBAO=false` para não samplear `m_LightBuffer` preto HBAO P1-only, `ENABLE_GI` espelha singleton `GIProxy.IsGISystemEnabled()`) e repush matrices. Try/catch total, `ReferenceEquals` + `GetInstanceID()` para identificar P1/P2, `IsCinematicNow()` gate. `GetHookState()` para F6.

- **Core/P2BloomFix.cs (novo, harmonia mínima):** Placeholder observability para bloom singleton: patcha `PP_JDoF.OnRenderImage` `PP_JDoF.cs:106` postfix (nota P2 chain size) e `PP_JDoF.CreateOrUpdateResources` `PP_JDoF.cs:54` prefix (hook point para futuro viewport-size). Mantém chain per-instance já existente, globals `_PrevPrim/SubBlurTexture` ainda última-escrita-vence mas F6 `RT info` expõe tamanho screen vs viewport. Não realoca RT neste incremento para manter reversível e sem custo VRAM; próximo incremento pode alocar `pixelRect`-size se leak bloom persistir.

- **Core/P2PostMirror.cs (edit F6 harness Task1):** Estende `LogComparisonInternal()` `P2PostMirror.cs:400` com 3 baselines: `BuildGlobalKeywordString()` (`ENABLE_GI/AO/GI_HALFRES/GI_SAMPLE_*` via `Shader.IsKeywordEnabled`), `BuildGlobalMatrixInfo(p1cam,p2cam)` (`worldToCameraMatrix` per cam vs `Shader.GetGlobalMatrix("gViewProj"/"gViewProjInv"/"_ViewProjInv")` + `Screen.width/height` + `cam.rect`), `BuildRenderTextureInfo()` (`GIProxy_Deferred.m_LightBuffer` width/height/halfRes + `PP_JDoF.downsampleChain[0]` + `Shader.GetGlobalTexture("_Prev*BlurTexture")`). Loga também `P2GlobalFix.GetHookState()`. Prova screen-size vs viewport leak antes e validação após push.

- **Core/SplitScreen.cs (edit harness):** `EnableSplit()` `SplitScreen.cs:632` chama `P2GlobalFix.Hook(p1cam,_p2cam)` após `P2PostMirror.Mirror`; `DisableSplit()` `SplitScreen.cs:642` chama `P2GlobalFix.Unhook()` primeiro. Preserva `ApplyRects` + `CopyFrom`.

- **Plugin.cs (edit):** `OnDestroy()` `Plugin.cs:111` chama `P2GlobalFix.Unhook()` antes de `DisableSplit`. `F6` já existente reaproveita `LogNow` (agora com keywords/matrices/RT). Nenhum outro wiring alterado.

- **csproj:** adiciona `Compile Include="Core\P2GlobalFix.cs"` e `Core\P2BloomFix.cs` (net35).

- **net35 guard:** sem `$"`, sem `?.`, sem `Action`/`Func`/`LINQ`; `string.Format` + `ReferenceEquals` + `try/catch` + `Shader.*` string overloads.

- **Descoberta fix:** `WorldFXController.cs:389` `activeCameraObject` sempre P1 — fix deve sobrescrever imediatamente antes de P2 cull. `Camera.onPreCull` existe em Unity 5.6 (`CameraCallback`), patch `PatchAll` via `SaveGuard.Init()` cobre `P2BloomFix` automaticamente. Perf: +0 blits, só `SetGlobalMatrix` por camera.

## Verificação PKG-7

- Comando: `dotnet build -c Release` (net35, Unity 5.6 CLR2) — exit 0, 0 warnings relevantes (5x `Camera.hdr` obsoleto apenas, filtrado para 0 no verify).
- Resultado esperado: `grep "P2GlobalFix|P2BloomFix|BuildGlobalKeywordString|BuildGlobalMatrixInfo|BuildRenderTextureInfo|GetHookState"` hits em `P2GlobalFix.cs/P2BloomFix.cs/P2PostMirror.cs/SplitScreen.cs/Plugin.cs`; `grep "gViewProj|ENABLE_AO|CreateOrUpdateResources"` hits em `P2GlobalFix.cs/P2PostMirror.cs`; `grep "\$\"|\\?\\."` vazio (net35 guard); F6 loga `globals keywords: ENABLE_GI=ON ENABLE_AO=OFF ...` + `globals matrices: p1pos=... p2pos=... gViewProj=... [cam w2c DIFF]` + `RT info: GI lightBuf ... | p1 JDoF chain ... | global PrevPrim=...` + `P2GlobalFix state: hooked=True p1=... p2=...`; mover P1 360° com P2 parado não altera `gViewProj` visto por P2 (validado via F6 antes/depois).
- Arquivos permitidos: `Core/P2GlobalFix.cs` (novo), `Core/P2BloomFix.cs` (novo), `Core/P2PostMirror.cs` (F6 harness), `Core/SplitScreen.cs` (Hook/Unhook), `Plugin.cs` (OnDestroy), `YonderMultiplayerMod.csproj`, `docs/NOTES.md`.
- Proibido tocar: `CoopPlayer/LocalInputSource/P2InputGuard/PlayerRegistry/GameplayGate/SaveGuard/CoopSpawner/CoopConfig` — intocados exceto leitura.

## Quest wipe / entrega impossivel (20/09/2026) � CAUSA RAIZ
- **Sintoma:** quests visiveis na bussola/journal mas impossivel entregar (P1 e P2) + log esvazia apos reload; save grava 0 flags Quest_* mesmo com quests ativas.
- **Causa:** guards HasCompletedQuest/HasQuestInQuestLog/HasActiveQuestType em Core/P2FishingPatch.cs usavam GetField("quests", Instance|NonPublic), mas o campo e PUBLIC (PlayerController.cs:4129 "public Quest[] quests") � GetField retornava sempre null e os Prefixes respondiam false PARA TODO MUNDO, sempre.
- **Por que so quests quebravam:** journal/bussola/NumQuests leem o array .quests direto (sem patch); entrega (gates HasActive/HasQuestInQuestLog), oferta-async e flags de save passam pelos metodos patchados. QuestCompleted_* persistiam (Quest.Serialize le o campo direto). Ofertas funcionavam (!HasCompleted && !HasActive com tudo-false = true).
- **Achado colateral no caminho:** 5x PatchAll() no assembly inteiro (SaveGuard/P2InputGuard/P2DialoguePatch/P2StoryFollow/P2FishingPatch, cada um com Harmony ID diferente) empilhava todos os prefixos 5x � criado PatchCoordinator (1 aplicacao total). Falha de save era invisivel (OnSaveFailed sem log) � adicionado log de arquivo/flags/resultado.
- **Fix:** 3 Prefixes reescritos sem reflection � P2 responde pelo log do P1 (log compartilhado), P1 roda o original. Verificacao: pegar quest -> entregar com itens -> save manual -> sair -> voltar -> journal intacto.

## World icons vazando entre halves do split (18/10/2026) - FIX
- **Sintoma:** marcadores !/trade e prompts de interacao desenhavam na metade errada do split quando o alvo do P2 estava dentro do alcance de fade mas fora do viewport do P2 (e vice-versa para icones do P1).
- **Causa:** UI de mundo renderiza fullscreen pela GUI camera (GlobalUIRenderer liga UICameraRender.UIcam fullscreen + CBUpdate); a projecao em UIElement_WorldIconElement.TickMe (UIElement_WorldIconElement.cs:81) e em P2WorldIconManager.UpdateSpriteOne so checam vector.z >= 0 - nenhum caminho limita o sprite ao pixelRect da camera que o projetou.
- **Fix:** novo Core/WorldIconViewportMask.cs - TryGetViewportDrawRect (cam.pixelRect -> GUIController.ScreenPosToUIPos -> flip Y para draw-space) + ApplyClipToSprite (rect + UV proporcionalmente recortados via Sprite.UpdateDrawRect(Rect,Rect) - Sprite.cs:219; totalmente fora -> Hide; angle != 0 -> fallback sem recorte parcial). Postfix em UIElement_WorldIconElement.TickMe cobre os icones vanilla do P1 (gated em CoopConfig.WorldIconViewportMask + PlayerRegistry.IsP2Active, reflection mainSprite/texCoords/rotationAngle/drawRect_DCache); UpdateSpriteOne chama o helper com p2cam (fallback UpdateDrawRect simples com toggle off) e passa o tex completo todo frame para UVs se auto-corrigirem. Cinematicos restauram rect (0,0,1,1) -> no-op; single-player no-op; split vertical/horizontal coberto pelo pixelRect. Toggle: CoopConfig.WorldIconViewportMask default true. csproj: Compile Include Core\WorldIconViewportMask.cs.
- **Verificacao:** build `rtk dotnet build YonderMultiplayerMod.slnx --nologo -v q` -> 0 errors (7 warnings pre-existentes). In-game: P2 anda com marker em direcao a linha do split -> icone recorta na linha e nao cruza; idem markers do P1 no lado do P2; single-player e cinematicos inalterados; split horizontal idem.

## P2 UI atrasava a camera (18/10/2026) - FIX
- **Sintoma:** UI de mundo do P2 (marcadores, prompts de interacao, tag do player) e os popups de ganho seguiam a camera com atraso elastico ao andar/orbitar, enquanto o P1 era imediato.
- **Causa:** dois smoothings de screen-space com a mesma receita (rate 15/s ~66ms de lag, snap so em saltos > 400px): SmoothIconCenter no P2WorldIconManager (aplicado em UpdateSpriteOne) e o bloco em P2GainNotifyManager.Reposition. Justificativa original ("anchor bob + sub-frame judder") ficou obsoleta: a ordem explicita do Plugin.LateUpdate (LateTickP2 -> gain late tick -> icon late tick -> GlobalUIRenderer.DrawAfterLateTicks) ja garante projecao com a camera finalizada; vanilla P1 e rigido por design (UIElement_WorldIconElement.TickMe seta currentRect.center direto).
- **Fix (paridade com P1, sem lag):** removidos os dois smoothings: P2WorldIconManager - metodo SmoothIconCenter, chamada em UpdateSpriteOne, consts IconSmoothRate/IconSnapDistSqr, campo _smCenters (+clear/remove); P2GainNotifyManager - bloco de smoothing em Reposition, campos smC/smInit do GainSlot, consts SmoothRate/SnapDistSqr, reset smInit no Spawn (AppDelta mantido, usado em outro ponto). Minimap e tool HUD nao afetados (cam do minimap reposicionada direto por frame; lerps do tool HUD sao transicoes).
- **Verificacao:** build `rtk dotnet build YonderMultiplayerMod.slnx --nologo -v q` -> 0 errors (7 warnings pre-existentes). In-game: P2 anda/orbita -> markers/prompts/tag e popups de ganho colados no mundo como o P1; mask do split continua recortando na linha; single-player e cinematicos inalterados.

## Icones de mundo gigantes colado no NPC (18/10/2026) - FIX
- **Sintoma:** quest/trade markers ficavam enormes ao chegar perto do NPC, nos dois halves.
- **Causa:** comportamento vanilla, reproduzido fielmente nos dois lados: quest (fade 35m) e trade/upcycle (fade 22m) usam SetWorldScaling(true) (UIMenu_InGameHUD.cs:969-983) e TickMe redimensiona como size = base/dist*8 sem teto proximo (UIElement_WorldIconElement.cs:117-137); o fade so esconde icones LONGINQUOS. A ~2m (distancia de conversa) o icone chega a ~4x o tamanho base; no split o mesmo px ocupa o dobro da fracao da metade. P2 espelhava a formula em UpdateSpriteOne. Nao foi causado pelo mask nem pela remocao do smoothing.
- **Fix:** teto de proximidade nos dois caminhos, projecao/fade intactos na distancia real. CoopConfig: WorldIconNearSizeCap (default true) + WorldIconMinScaleDist (default 5m -> max ~147px). P2: UpdateSpriteOne usa max(magnitude, minD) no size (substitui o snap >500->base, que discordava do P1 ultra-perto). P1: Postfix do TickMe encolhe uniformemente em direcao ao centro antes do clip do viewport (base lida de __instance.currentRect, publica na base UIElement_AnimElement; UVs cheias mantidas, clip continua coerente). So atua em split; single-player vanilla intacto.
- **Verificacao:** build `rtk dotnet build YonderMultiplayerMod.slnx --nologo -v q` -> 0 errors (7 warnings pre-existentes). In-game: colar num NPC com ! -> marker estaciona no teto nos dois halves (paridade P1/P2); longe continua crescendo/diminuindo normal; fade 35m/22m intacto; toggle off restaura vanilla.
