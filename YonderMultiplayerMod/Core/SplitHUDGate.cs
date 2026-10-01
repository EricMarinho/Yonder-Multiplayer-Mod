using System;
using UnityEngine;

namespace YonderMultiplayerMod.Core
{
    /// <summary>
    /// Visibility gate for split-screen clone UI (tool HUD, world icons/markers).
    /// Clones are created standalone (no owning MenuTemplate), so no menu ever hides
    /// them, and GlobalUIRenderer draws their sprites every frame while split is on.
    /// Without this gate they render on top of the fullscreen map, pause, inventory,
    /// dialogue and even the main menu. Show only during pure gameplay; hide fully
    /// everywhere else and restore when gameplay resumes (mirrors vanilla InGameHUD,
    /// which transitions out under covering menus).
    /// </summary>
    public static class SplitHUDGate
    {
        public static bool ShouldShowSplitHUD()
        {
            try
            {
                bool split = false;
                try { split = PlayerRegistry.IsP2Active && !SplitScreen.IsCinematicNow(); } catch { split = false; }
                if (!split) return false;

                GameController gc = null;
                try { gc = GameController.instance; } catch { gc = null; }
                if (ReferenceEquals(gc, null)) return false;

                // Only pure gameplay: pause / dialogue / frontend all leave GAME state.
                // (Fullscreen map intentionally keeps GAME, handled below via menu checks.)
                try
                {
                    string s = "";
                    try { s = gc.GetGameState().ToString(); } catch { s = ""; }
                    if (s != "GAME") return false;
                }
                catch { return false; }

                // InGameHUD must be the live menu. IsMenuActive() alone is not enough:
                // it stays true while TRANSITION_OUT, i.e. while a covering menu takes over.
                UIMenu_InGameHUD hud = null;
                try { hud = gc.menuInGameHUD; } catch { hud = null; }
                if (ReferenceEquals(hud, null)) return false;
                try
                {
                    if (!hud.IsMenuActive()) return false;
                    MenuTemplate.TransitionStates st = hud.transitionState;
                    if (st != MenuTemplate.TransitionStates.ACTIVE && st != MenuTemplate.TransitionStates.TRANSITION_IN) return false;
                }
                catch { return false; }

                if (AnyCoveringMenuActive(gc)) return false;
                return true;
            }
            catch { return false; }
        }

        private static bool IsActive(MenuTemplate m)
        {
            try { return !ReferenceEquals(m, null) && m.IsMenuActive(); } catch { return false; }
        }

        // Each menu isolated in its own try/catch: a renamed/removed field must only
        // skip that one menu (fail-open for it), never break the whole gate.
        private static bool AnyCoveringMenuActive(GameController gc)
        {
            try
            {
                try { if (IsActive(gc.menuMap)) return true; } catch { }
                try { if (IsActive(gc.menuPause)) return true; } catch { }
                try { if (IsActive(gc.menuDialogue)) return true; } catch { }
                try { if (IsActive(gc.menuCategories)) return true; } catch { }
                try { if (IsActive(gc.menuPlayerTrade)) return true; } catch { }
                try { if (IsActive(gc.menuPhotoMode)) return true; } catch { }
                try { if (IsActive(gc.menuPopup)) return true; } catch { }
                try { if (IsActive(gc.menuFarmEditMode)) return true; } catch { }
                try { if (IsActive(gc.menuUpcycle)) return true; } catch { }
                try { if (IsActive(gc.menuSharedInventory)) return true; } catch { }
                try { if (IsActive(gc.menuSave)) return true; } catch { }
                try { if (IsActive(gc.menuLoadSave)) return true; } catch { }
                try { if (IsActive(gc.menuTutorial)) return true; } catch { }
                // NOTE: menuFarmHappiness is intentionally NOT a covering menu. It is a
                // passive widget shown the whole time a player stands inside a farm,
                // and vanilla keeps interaction prompts (chest/book/plot/NPC) visible
                // alongside it. Treating it as covering hid every split prompt for
                // both players whenever anyone was inside a farm.
                try { if (IsActive(gc.menuButtonListPopup)) return true; } catch { }
                try { if (IsActive(gc.menuFrontEnd)) return true; } catch { }
                try { if (IsActive(gc.menuStartup)) return true; } catch { }
            }
            catch { }
            return false;
        }
    }
}
