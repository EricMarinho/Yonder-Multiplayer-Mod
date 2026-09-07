using BepInEx;
using UnityEngine;

[BepInPlugin("com.seuusuario.yondermultiplayer", "Yonder Multiplayer Mod", "1.0.0")]
public class Plugin : BaseUnityPlugin
{
    private void Awake()
    {
        // Este método roda assim que o jogo inicia e carrega o mod
        Logger.LogInfo("O mod do Yonder foi carregado com sucesso!");
    }

    private void Update()
    {
        // Exemplo: Se você apertar a tecla F1 no teclado dentro do jogo, ele avisa no console
        if (Input.GetKeyDown(KeyCode.F1))
        {
            Logger.LogInfo("A tecla F1 foi pressionada!");
        }
    }
}