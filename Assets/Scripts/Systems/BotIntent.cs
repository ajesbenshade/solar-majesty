namespace SolarMajesty
{
    /// <summary>
    /// Words for what a bot has decided, kept apart from what it only likes the price of.
    ///
    /// "Tempted" means the bot would accept the flag at today's bounty. It is not a promise: the
    /// bot may be hunting, recharging or on another flag. Only a claim says a bot chose this flag.
    /// The pole, the flag log, the bot card and the roster all take their words from here, so they
    /// cannot disagree. Reads decisions; never makes them.
    /// </summary>
    public static class BotIntent
    {
        /// <summary>
        /// The pole's state, or null when nobody wants it (the caller then explains the refusal).
        /// </summary>
        /// <param name="takenBy">Classes that chose this flag, or empty.</param>
        /// <param name="tempted">Bots that would accept it but have not chosen it.</param>
        /// <param name="temptedElsewhere">How many of those are already on another flag.</param>
        public static string FlagLine(string takenBy, int tempted, string temptedNames, int temptedElsewhere)
        {
            if (!string.IsNullOrEmpty(takenBy))
                return tempted > 0
                    ? Loc.F("taken by {0} · {1} more tempted", takenBy, tempted)
                    : Loc.F("taken by {0}", takenBy);
            if (tempted <= 0) return null;
            return temptedElsewhere >= tempted
                ? Loc.F("{0} tempted, busy on another flag · {1}", tempted, temptedNames)
                : Loc.F("{0} tempted · {1}", tempted, temptedNames);
        }

        /// <summary>Colony log line right after a post or a price change: which flag, then its state.</summary>
        public static string FlagLogLine(string flagName, string state) =>
            string.IsNullOrEmpty(state) ? null
            : string.IsNullOrEmpty(flagName) ? state
            : $"{flagName} — {state}";

        /// <summary>
        /// The bot card's decision line. A bot on a flag names that flag and the EU held on it; any
        /// other bot says what it is doing instead.
        /// </summary>
        /// <param name="flagName">The claimed flag's shown name. Only read for PursueFlag.</param>
        /// <param name="atWork">True once the bot is working the pole, false while it travels.</param>
        /// <param name="reason">The brain's reason id (<see cref="BrainDecision.Reason"/>).</param>
        public static string Decision(SpecialistAction action, string flagName, int bounty, bool atWork, string reason)
        {
            switch (action)
            {
                case SpecialistAction.PursueFlag:
                    if (string.IsNullOrEmpty(flagName)) return Loc.S("No flag taken");
                    return atWork
                        ? Loc.F("Working {0} · {1:N0} EU", flagName, bounty)
                        : Loc.F("Going to {0} · {1:N0} EU", flagName, bounty);
                case SpecialistAction.Hunt: return Loc.S("Hunting fauna · no flag taken");
                case SpecialistAction.Repair: return Loc.S("Repairing · no flag taken");
                case SpecialistAction.Rest: return Loc.S("Recharging · no flag taken");
                case SpecialistAction.Flee: return Loc.S("Retreating · no flag taken");
            }

            if (Has(reason, "party_")) return Loc.S("Following the squad leader");
            if (Has(reason, "pay_duty")) return Loc.S("Walking its tax home");
            if (Has(reason, "levy_")) return Loc.S("Hauling EU home");
            if (Has(reason, "triage")) return Loc.S("Tending the wounded · no flag taken");
            return Loc.S("No flag taken");
        }

        /// <summary>The card's second line: a flag the bot would accept but has not chosen, or null.</summary>
        public static string Tempted(string flagName, int bounty) =>
            string.IsNullOrEmpty(flagName) ? null : Loc.F("Tempted by {0} · {1:N0} EU", flagName, bounty);

        /// <summary>The five-letter tag on the bot card, the chat header and the roster.</summary>
        public static string Tag(SpecialistAction action, bool atWork)
        {
            switch (action)
            {
                case SpecialistAction.PursueFlag: return atWork ? Loc.S("WORK") : Loc.S("GOING");
                case SpecialistAction.Rest: return Loc.S("REST");
                case SpecialistAction.Hunt: return Loc.S("HUNT");
                case SpecialistAction.Flee: return Loc.S("FLEE");
                case SpecialistAction.Repair: return Loc.S("FIX");
                default: return Loc.S("IDLE");
            }
        }

        /// <summary>
        /// True once a bot is on the job. <paramref name="status"/> is the agent's status id: every
        /// flag reports "working_*" at the pole, and Clear Threat reports "engaging" while it fights.
        /// </summary>
        public static bool AtWork(SpecialistAction action, string status) =>
            action == SpecialistAction.PursueFlag && status != null &&
            (status.StartsWith("working", System.StringComparison.Ordinal) || status == "engaging");

        private static bool Has(string reason, string id) =>
            reason != null && reason.IndexOf(id, System.StringComparison.Ordinal) >= 0;
    }
}
