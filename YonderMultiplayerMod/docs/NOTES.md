# YonderMultiplayerMod — NOTES (WP0 Baseline)

## Versões descobertas (2026-09-06)

- **Jogo:** Yonder: The Cloud Catcher Chronicles (Steam AppID 580200, buildid 2825053)
- **Unity:** `5.6.5f` — evidência: `YonderCCC.exe` FileVersion `5.6.5.11926743` (ProductVersion `5.6.5.64727`). `UnityEngine.dll` sem FileVersion (0.0.0.0) mas Runtime `v2.0.50727` (.NET 3.5 / Mono legacy). `globalgamemanagers` binário contém strings `Joy1Axis` típicas Unity 5.x.
- **BepInEx:** `5.4.23.5` (`5.4.23.5+57f1fb859bd4d0264cd2a59074d0e96c6a492a33`) — `BepInEx.dll` em `BepInEx/core/`
- **Harmony:** `0Harmony.dll` presente em `BepInEx/core/` (BepInEx supre HarmonyXInterop também)
- **.NET Target:** `v4.7.2` (`net472`) no csproj — compatível com Unity Mono + BepInEx.NET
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

## Próximos passos (para WP1 input)

- Validar `ReInput.players.GetPlayer(0)` e `ReInput.controllers` após Rewired init
- Checar se `PlayerController` usa `Rewired` ou `UnityEngine.Input` diretamente
- Mapear qual joystick corresponde a P2 quando segundo controle conecta (joystickNames muda dinamicamente)
- Não introduzir Harmony em WP1 se possível; manter diagnóstico incremental

## Verificação WP0

- Comando: `msbuild "C:\GameDev\Mods\Yonder Multiplayer\YonderMultiplayerMod\YonderMultiplayerMod.csproj" /p:Configuration=Debug` (fallback `dotnet build`)
- Resultado esperado: Build limpo Debug, sem warnings de referência ausente
- Arquivos permitidos tocados: `Plugin.cs`, `YonderMultiplayerMod.csproj`, `docs/NOTES.md` (criado), `README_MOD.md` (criado se útil)
- Nenhum arquivo fora de `C:\GameDev\Mods\Yonder Multiplayer\` tocado — `C:\GameDev\Mods\Yonder The Cloud Catcher Chronicles\` somente leitura
