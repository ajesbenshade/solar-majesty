namespace SolarMajesty
{
    /// <summary>
    /// What Esc and the hold key do. Placement eats Esc so the pause menu does not open on top of a
    /// ghost; a story card eats the hold key so closing it does not also freeze the world.
    /// </summary>
    public static class SessionHotkeys
    {
        public enum EscapeAction
        {
            Ignore = 0,
            CloseSettings = 1,
            CancelPlacement = 2,
            TogglePause = 3,
            CloseResearch = 4
        }

        public static EscapeAction OnEscape(
            bool settingsOpen, bool onTitle, bool playing, bool placementArmed, bool researchOpen = false)
        {
            if (settingsOpen) return EscapeAction.CloseSettings;
            if (onTitle) return EscapeAction.Ignore;
            if (playing && researchOpen) return EscapeAction.CloseResearch;
            if (playing && placementArmed) return EscapeAction.CancelPlacement;
            return EscapeAction.TogglePause;
        }

        public enum HoldKeyAction
        {
            Ignore = 0,
            DismissCard = 1,
            ToggleHold = 2
        }

        /// <summary>
        /// Space, or X on a controller. A story card prints this key on its CONTINUE button, so the
        /// press belongs to the card and to nothing else.
        /// </summary>
        public static HoldKeyAction OnHoldKey(bool victoryHeld, bool cardUp)
        {
            if (victoryHeld) return HoldKeyAction.Ignore;
            return cardUp ? HoldKeyAction.DismissCard : HoldKeyAction.ToggleHold;
        }

        /// <summary>What the log says after a speed change. Entering the hold always names the way out.</summary>
        public static string SpeedLine(bool held, string speedLabel) => held
            ? KeyHints.Fill(Loc.S("World held. {TogglePause} resumes."))
            : Loc.F("Speed {0}.", speedLabel);
    }
}
