namespace SolarMajesty
{
    /// <summary>
    /// Every line that names the colony's home: status, inspector, placement, lesson and defeat. A named civ says its castle
    /// (Stilt Arcology, Ziggurat Keep, Ring Citadel, Dome Bunker). The neutral civ — the guided
    /// tutorial, a save from before civs, and a continue of that campaign onto Luna — keeps the
    /// Colony Commons sentences, so their existing translations stay.
    /// </summary>
    public static class CivHomeCopy
    {
        public const string NeutralHome = CivCatalog.NeutralHomeName;

        public static string HomeName(CivModifiers civ) =>
            civ == null || string.IsNullOrEmpty(civ.HomeName) ? NeutralHome : civ.HomeName;

        /// <summary>True when this colony's home is still the neutral Commons, not a civ castle.</summary>
        public static bool UsesNeutralHome(CivModifiers civ) =>
            civ == null || civ.Id == CivId.None || HomeName(civ) == NeutralHome;

        /// <summary>
        /// The name to show for a building. Assets, saves and lookups keep the Commons' stored name
        /// ("Colony Commons"); every other building already shows the name it is stored under.
        /// </summary>
        public static string BuildingName(BuildingCategory category, string storedName, CivModifiers civ) =>
            category == BuildingCategory.Commons ? HomeName(civ) : storedName;

        /// <summary>
        /// Fills {Home} in a story-card line that is already translated: "Commons" for the neutral
        /// home, which those cards never called by its full name, or the civ's castle.
        /// </summary>
        public static string FillHome(string translated, CivModifiers civ) =>
            string.IsNullOrEmpty(translated)
                ? translated
                : translated.Replace("{Home}", UsesNeutralHome(civ) ? Loc.S("Commons") : Loc.S(HomeName(civ)));

        /// <summary>
        /// Colony log when the home is placed. It lists only what the build menu offers: worker bots
        /// raise the charging stations and solar farms themselves (<see cref="DemoSlice.MenuRank"/>).
        /// </summary>
        public static string Placed(CivModifiers civ)
        {
            if (UsesNeutralHome(civ))
                return Loc.S("Colony Commons is down — build workshops, towers and shops anywhere nearby.");
            return Loc.F("{0} is down — build workshops, towers and shops anywhere nearby.", Loc.S(HomeName(civ)));
        }

        /// <summary>Short status toast used when a world has no briefing of its own.</summary>
        public static string PlacedBrief(CivModifiers civ)
        {
            if (UsesNeutralHome(civ))
                return Loc.S("Colony Commons is down. Build anywhere on open ground.");
            return Loc.F("{0} is down. Build anywhere on open ground.", Loc.S(HomeName(civ)));
        }

        /// <summary>Defeat line when the home itself has fallen.</summary>
        public static string Fell(CivModifiers civ)
        {
            if (UsesNeutralHome(civ))
                return Loc.S("The Colony Commons fell and the till with it. Retry this body, or New Game.");
            return Loc.F("The {0} fell and the till with it. Retry this body, or New Game.", Loc.S(HomeName(civ)));
        }

        // ---- placement ------------------------------------------------------------------------------

        public static string AlreadyStanding(CivModifiers civ) => UsesNeutralHome(civ)
            ? Loc.S("Colony Commons is already standing.")
            : Loc.F("{0} is already standing.", Loc.S(HomeName(civ)));

        public static string PlaceOnSite(CivModifiers civ) => UsesNeutralHome(civ)
            ? Loc.S("Place Colony Commons on the landing site.")
            : Loc.F("Place the {0} on the landing site.", Loc.S(HomeName(civ)));

        public static string RaiseFirst(CivModifiers civ) => UsesNeutralHome(civ)
            ? Loc.S("Raise Colony Commons first.")
            : Loc.F("Raise the {0} first.", Loc.S(HomeName(civ)));

        /// <summary><see cref="RaiseFirst"/> as the lower-case sustain hint in the objectives panel.</summary>
        public static string RaiseFirstHint(CivModifiers civ) => UsesNeutralHome(civ)
            ? Loc.S("raise Colony Commons first")
            : Loc.F("raise the {0} first", Loc.S(HomeName(civ)));

        // ---- lesson bar, inspector and log ----------------------------------------------------------

        /// <summary>First beat of the campaign lesson. Settings can replay it on a civ's colony.</summary>
        public static string LessonBeat(CivModifiers civ) => UsesNeutralHome(civ)
            ? Loc.S("1/6  COMMONS — Colony Commons is already on the claim. It holds the till.")
            : Loc.F("1/6  HOME — the {0} is already on the claim. It holds the till.", Loc.S(HomeName(civ)));

        public static string ManifestHint(CivModifiers civ) => UsesNeutralHome(civ)
            ? Loc.S("COMMONS first, then workshops anywhere on open ground.")
            : Loc.F("{0} first, then workshops anywhere on open ground.", Loc.S(HomeName(civ)));

        /// <summary>Charging-station card: where the EU in its battery goes.</summary>
        public static string BatteryRoute(CivModifiers civ, int purse) => UsesNeutralHome(civ)
            ? Loc.F("{0:N0} EU — bots carry it to Commons.", purse)
            : Loc.F("{0:N0} EU — bots carry it to the {1}.", purse, Loc.S(HomeName(civ)));

        /// <summary>Watchtower card while a guard is posted.</summary>
        public static string GuardPosted(CivModifiers civ) => UsesNeutralHome(civ)
            ? Loc.S("Guard posted. Haul can drop EU here when Commons is far.")
            : Loc.F("Guard posted. Haul can drop EU here when the {0} is far.", Loc.S(HomeName(civ)));

        public static string NextHaul(CivModifiers civ, int seconds) => UsesNeutralHome(civ)
            ? Loc.F("The Commons sends another Haul in {0} s.", seconds)
            : Loc.F("The {0} sends another Haul in {1} s.", Loc.S(HomeName(civ)), seconds);

        public static string DustHoppers(CivModifiers civ) => UsesNeutralHome(civ)
            ? Loc.S("Dust hoppers at the Commons — post Clear Threat.")
            : Loc.F("Dust hoppers at the {0} — post Clear Threat.", Loc.S(HomeName(civ)));

        public static string Radiation(CivModifiers civ) => UsesNeutralHome(civ)
            ? Loc.S("Radiation outside the Commons — robots take damage far from campus.")
            : Loc.F("Radiation outside the {0} — robots take damage far from campus.", Loc.S(HomeName(civ)));
    }
}
