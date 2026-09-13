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

        /// <summary>Intervalo mínimo entre logs verbosos (segundos). Default 1.0f.</summary>
        public static float VerboseThrottleSec = 1.0f;

        /// <summary>Se false, split-screen desabilitado (single-P1).</summary>
        public static bool SplitEnabled = true;

        /// <summary>True = stacked vertical (P1 topo 0,0.5,1,0.5 / P2 baixo 0,0,1,0.5) — padrão ultrawide 2560x1080; false = lado-a-lado P1(0,0,0.5,1)/P2(0.5,0,0.5,1). Lido por SplitScreen.ApplyRects() com clamp 0..1.</summary>
        public static bool SplitVertical = true;

        /// <summary>Sensibilidade da orbita da camera P2 (graus por segundo por unidade de eixo).
        /// Vanilla cadeia: 1.5*8*86*33*0.8 ~= 27244 de ganho bruto (rotateSumRate 0.8 * rotateMaxRateX 86 * 33fps * 1.5 * 8 do Input),
        /// com dt 1/33 resulta ~825°/s bruto mas com dampen 6.5 + clamp resulta ~400°/s percebido; P2 usa base 30 * ganho x8 = 240°/s
        /// com dampen dt*6.5 espelhando vanilla (damp 6.5) para controle fino; 360° em ~1.5s de stick (antes 1440°/s pião com base 180).</summary>
        public static float P2CamSens = 30f;

        /// <summary>Se true, inverte eixo Y da orbita da camera P2.</summary>
        public static bool P2CamInvertY = false;

        /// <summary>Pitch minimo da camera P2 (clamp ±80).</summary>
        public static float P2CamMinPitch = -80f;

        /// <summary>Pitch maximo da camera P2 (clamp ±80).</summary>
        public static float P2CamMaxPitch = 80f;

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

        // =========================
        // Post Processing P2 - Ghosting Diagnostic
        // Todas false = P2 sem post (zero ghosting). Ligue 1-a-1 para achar o culpado.
        // Requer reload ao mudar P2FoliagePoolMultiplier; demais toggles aplicam no próximo EnableSplit (F7 ou reconectar P2).
        // =========================

        /// <summary>Se false, remove todo post-processing do P2 (master kill para diagnóstico). Default false para teste 1-a-1.</summary>
        public static bool P2PostProcessingEnabled = true;

        /// <summary>Se true, P2PostMirror copia barato seguro p1->p2 (depthTextureMode/renderingPath/useOcclusionCulling/HDR/allowMSAA). Default false.</summary>
        public static bool P2PostMirrorCheap = true;

        /// <summary>Se true, permite copiar HBAO CommandBuffer para P2 (custo alto, risco invalid pass). Default false.</summary>
        public static bool P2PostMirrorHBAO = true;

        /// <summary>[DEPRECATED] Ignorado — use P2Bloom/P2Fog separados. Mantido só para compatibilidade com saves antigos. Default false.</summary>
        public static bool P2FullBloomFog = false;

        /// <summary>Se true, clona fog/GI composite (PP_PostLighting) para P2. Default false (separado de P2FullBloomFog).</summary>
        public static bool P2Fog = false;

        /// <summary>Se true, habilita GIProxy lightBuffer para P2 (screen-size, risco ghost). Default false.</summary>
        public static bool P2GI = true;

        /// <summary>Se true, habilita HBAO dedicado para P2 (ENABLE_AO per-camera). Default false.</summary>
        public static bool P2HBAO = true;

        /// <summary>Se true, P2 usa FXAA sem Motion Blur (zero ghosting). Se false, tenta TAA isolado. Default false (junto com P2PostProcessingEnabled=false, TAA fica off).</summary>
        public static bool P2OptimizedAntiAliasing = true;

        /// <summary>Se true (quando P2PostProcessingEnabled=true), habilita TAA temporal por camera (reprojectionBuffer). Default false.</summary>
        public static bool P2TAA = true;

        /// <summary>Se true, habilita MotionBlur temporal para P2 (useMotionBlur). Default false.</summary>
        public static bool P2MotionBlur = true;

        /// <summary>Se true, habilita VelocityBuffer por camera para P2 (tileMax/velocity). Default false.</summary>
        public static bool P2Velocity = true;

        /// <summary>Se true, habilita Bloom dedicado para P2 (PP_JDoF bloom chain). Default false.</summary>
        public static bool P2Bloom = true;
    }
}
