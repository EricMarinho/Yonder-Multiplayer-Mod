using UnityEngine;

namespace YonderMultiplayerMod.Core
{
    /// <summary>
    /// Configuração estática do coop. Centraliza toggles para testes e futuro online.
    /// Disabled-means-disabled: quando P2ConservativeLOD=false, P2FoliageConservative=false, P2ConservativeSkinLOD=false e P2GlobalFixEnabled=false,
    /// o mod fica idle — pool permanece 8192, patches Harmony ficam instalados mas fazem early-return (idle), P2GlobalFix permanece unhooked.
    /// Pool resize (P2FoliagePoolMultiplier) só é aplicado em DetailMeshController.PostInit (uma única vez por load) — requer reload para ter efeito.
    /// </summary>
    public static class CoopConfig
    {
        // Intent: all-false means idle (pool stays 8192, patches installed but idle, P2GlobalFix unhooked) and pool resize requires reload (PostInit once).

        /// <summary>Se false, join só é permitido quando P1 existe em cena e gameplay pronto (gate mínimo WP1).
    /// GameplayGate.IsGameplayReady() exige GameController.GetGameState()=="GAME" + !cine + IsP1Available; GameController.instance nulo => false.
    /// EnableJoinInMenus==true bypassa o gate (útil para testes em menu/FRONTEND/LOAD). Padrão false mantém jogo vanilla sem P2 em menus.</summary>
        public static bool EnableJoinInMenus = false;

        /// <summary>Tecla alternativa para testar join sem 2º controle (F9).</summary>
        public static KeyCode JoinKeyAlternativo = KeyCode.F9;

        /// <summary>Log verboso opcional para diagnóstico de input. Default false para evitar spam; habilitar manualmente para debug de P2 join.</summary>
        public static bool VerboseInputLog = false;

        /// <summary>Log de diagnóstico do singleton (quem é o instance + contagem de quests). Default false; habilitar para investigar quests sumindo.</summary>
        public static bool VerboseSingletonLog = false;

        /// <summary>Intervalo mínimo entre logs verbosos (segundos). Default 1.0f.</summary>
        public static float VerboseThrottleSec = 1.0f;

        /// <summary>Se false, split-screen desabilitado (single-P1).</summary>
        public static bool SplitEnabled = true;

        /// <summary>True = stacked vertical (P1 topo 0,0.5,1,0.5 / P2 baixo 0,0,1,0.5) — padrão ultrawide 2560x1080; false = lado-a-lado P1(0,0,0.5,1)/P2(0.5,0,0.5,1). Lido por SplitScreen.ApplyRects() com clamp 0..1.</summary>
        public static bool SplitVertical = true;

        /// <summary>Se true, P2PostMirror copia barato seguro p1->p2 (depthTextureMode/renderingPath/useOcclusionCulling/HDR/allowMSAA) e desabilita caro (PP_JDoF disabled por padrão). Default true — mantém bottom sem rosa/preto e sem "invalid pass".</summary>
        public static bool P2PostMirrorCheap = true;

        /// <summary>Se true, permite clonar HBAO para P2 (AO per-camera, melhor visual). Default true — P2 ganha oclusao propria separada de P1. False = comportamento antigo (HBAO off no P2, AO forcado off, mais barato).</summary>
        public static bool P2PostMirrorHBAO = true;

        /// <summary>Se true, clona PP_JDoF bloom/exposure + PP_PostLighting fog para P2 (RTX 4060 ~2x blit). Mantem GlobalUI como dono da UI (DrawWithCB suprimido). False = kill-switch: P2 sem bloom/fog (flat, sem leak). Default true.</summary>
        public static bool P2FullBloomFog = true;

        /// <summary>Se true, PP_JDoF dimensiona downsampleChain/internalDestination pelo viewport (pixelRect) por camera. Default true — evita bleed screen-size P1↔P2. False = tamanho vanilla screen-size (fallback barato).</summary>
        public static bool P2ViewportBloom = true;

        /// <summary>Se true, isola _PrevPrim/_PrevSubBlurTexture por camera (push antes + save depois do OnRenderImage). Default true — evita P1 amostrar blur de P2 no frame seguinte e vice-versa. Barato, desligar so para diagnostico.</summary>
        public static bool P2BloomPrevIsolate = true;

        /// <summary>Multiplicador da cadeia orbital da camera P2 sobre o vanilla (1.0 = vanilla exato:
        /// InputController.PlayerInput_Movement x8 quando non-smooth + CameraController.EvaluateOrbitCamera
        /// com rotateSumRate 0.8, rotateMaxRateX 86 / Y 120, dampenRotate 6.5, CurveInOut e num2 polar).
        /// Valores legados &gt;5 (ex. default antigo 30) sao normalizados /30 no SplitScreen para preservar a sensacao anterior.</summary>
        public static float P2CamSens = 1f;

        /// <summary>Se true, inverte eixo Y da orbita da camera P2.</summary>
        public static bool P2CamInvertY = false;

        /// <summary>Pitch minimo da camera P2 (vanilla clampa ±90).</summary>
        public static float P2CamMinPitch = -90f;

        /// <summary>Pitch maximo da camera P2 (vanilla clampa ±90).</summary>
        public static float P2CamMaxPitch = 90f;

        /// <summary>Se true, LOD conservador considera P1 e P2 (uniao minima) — evita baixa resolucao do P2 longe do P1. Default true.</summary>
        public static bool P2ConservativeLOD = true;

        /// <summary>Multiplicador do pool de foliage (8192 base). Dobro=16384, triplo=24576. Default 3 para liberdade ilimitada P1-P2.</summary>
        public static int P2FoliagePoolMultiplier = 3;

        /// <summary>Se true, SkinnedMeshRendererLOD avalia distancia minima entre P1cam e P2cam (mantem qualidade osso perto de qualquer jogador).</summary>
        public static bool P2ConservativeSkinLOD = true;

        /// <summary>Se true, folhagem/grama usa uniao P1|P2 (sem buraco para P2 longe). Desligar isola se P2FoliageFix for causa do jitter. Default true.</summary>
        public static bool P2FoliageConservative = true;

        /// <summary>Se true, P2GlobalFix empurra matrizes/keywords por camera (gViewProj etc) com snapshot/restore. Desligar testa se jitter vem do state leak. Default true.</summary>
        public static bool P2GlobalFixEnabled = true;

        /// <summary>Se true, teleporte R2 habilitado (P1->P2 e P2->P1 simetrico). Default true.</summary>
        public static bool TeleportEnabled = true;

        /// <summary>Cooldown entre teleportes em segundos. Default 1.0f.</summary>
        public static float TeleportCooldownSec = 1.0f;

        /// <summary>Se true, tecla T tambem teleporta (fallback teclado).</summary>
        public static bool TeleportKeyboardFallback = true;

        /// <summary>Se true, P2 auto-segue teleporte de historia (fast-travel, intro barco/caverna, ferry). Revive (bIsRespawn) nunca segue.</summary>
        public static bool P2AutoFollowStoryTeleport = true;

        /// <summary>Se true, clona particulas de clima (chuva/neve) para P2 viewport. Default true — corrige chuva só no P1.</summary>
        public static bool P2WeatherFixEnabled = true;

        /// <summary>Se true, minimapa duplicado por player (P1 centrado no P1, P2 centrado no P2). Default true — corrige marker do P2 sumindo longe do P1.</summary>
        public static bool DualMinimap = true;
    }
}
