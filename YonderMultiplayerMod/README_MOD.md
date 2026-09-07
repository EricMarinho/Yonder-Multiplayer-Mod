# YonderMultiplayerMod — WP0 Baseline

Mod BepInEx para Yonder: The Cloud Catcher Chronicles — baseline de build e diagnóstico (sem gameplay).

## Build

```powershell
msbuild "C:\GameDev\Mods\Yonder Multiplayer\YonderMultiplayerMod\YonderMultiplayerMod.csproj" /p:Configuration=Debug
# fallback
dotnet build "C:\GameDev\Mods\Yonder Multiplayer\YonderMultiplayerMod\YonderMultiplayerMod.csproj" -c Debug
```

Requisitos: BepInEx 5.4.23, Unity 5.6.5, .NET 4.7.2. HintPaths apontam para instalação Steam padrão em `C:\Program Files (x86)\Steam\steamapps\common\Yonder The Cloud Catcher Chronicles\`.

## Diagnóstico em jogo

- **Awake:** loga Unity version, plugin Name/Version/GUID, BepInEx Paths
- **F1:** mantém log original `A tecla F1 foi pressionada!`
- **F2 ou a cada 10s:** loga `PlayerController.instance != null`, `ReInput.isReady / playerCount`, `joystickNames`

Tudo via `Logger.LogInfo` com try/catch + null checks — sem crash se Rewired ausente.

Nenhum Harmony, spawn, câmera ou input P2 neste WP. Inventário/quests/câmera intactos.

Ver `docs/NOTES.md` para versões, refs e riscos de HintPath.
