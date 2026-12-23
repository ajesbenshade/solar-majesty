namespace SolarMajesty
{
    /// <summary>
    /// Earth demo beats. The Engineer has to be alive before a cheap Build
    /// flag counts, and a refused Build flag opens the price lesson.
    /// An already attractive Build flag completes that lesson without forcing a repost.
    /// </summary>
    public static class FirstHourTutorial
    {
        public const int Goal = 4;
        public const int PestStep = 3;
        public const int CheapBuildStep = 1;

        /// <summary>The campaign lesson's "post a flag" beat (0-based), which teaches the same price.</summary>
        public const int CampaignFlagStep = 4;

        /// <summary>
        /// The bounty the lesson asks for. An Engineer asks for more, so the flag is refused and the
        /// price lesson opens. Every line that names the number reads it from here, and
        /// <see cref="OpeningBounty"/> puts it on the flag panel. Jex's baked clip says "400".
        /// </summary>
        public const int LessonBounty = 400;

        /// <summary>
        /// What the flag panel should hold after a flag kind is picked. The next-post bounty carries
        /// over from flag to flag, so an earlier + or − would leave the panel on a number the lesson
        /// does not name; picking Build during that beat puts it back. Otherwise it is untouched.
        /// </summary>
        public static float OpeningBounty(bool lessonActive, bool guided, int step, FlagType picked, float carried)
        {
            bool asksForBuild = lessonActive && picked == FlagType.Build &&
                                step == (guided ? CheapBuildStep : CampaignFlagStep);
            return asksForBuild ? LessonBounty : carried;
        }

        /// <summary>
        /// Fill {Bounty} and the key tokens in a line that is already translated. The number goes in
        /// here because a line with key tokens cannot be a <see cref="Loc.F"/> format.
        /// </summary>
        internal static string FillLesson(string translated) =>
            KeyHints.Fill(translated.Replace("{Bounty}", LessonBounty.ToString()));

        // Key names come from the live bindings: {GameAction} tokens are filled by KeyHints.
        public static string WorkshopBeat => KeyHints.Fill(Loc.S(WorkshopBeatText));
        public static string CheapBuildBeat => FillLesson(Loc.S(CheapBuildBeatText));
        public static string RaisePriceBeat => KeyHints.Fill(Loc.S(RaisePriceBeatText));
        public static string PestBeat => KeyHints.Fill(Loc.S(PestBeatText));

        private const string WorkshopBeatText =
            "1/4  WORKSHOP — press {ToolBuild}, then {BuildSlot1}. Place the Engineer workshop anywhere near the Commons. Wait until the robot is standing.";
        private const string CheapBuildBeatText =
            "2/4  Press {ToolFlag}, then {FlagBuild} (Build), and click open ground. Leave the bounty at {Bounty}. If the Engineer ignores it, raise the bounty.";
        public const string CancelHighBeat =
            "2/4  That Build flag has attracted an Engineer. The colony is ready for the next lesson.";
        private const string RaisePriceBeatText =
            "3/4  Click that Build pole to select it, then press {BountyUp} until the pole says tempted.";
        private const string PestBeatText =
            "4/4  A soil creeper is on the yard. Press {ToolFlag}, {FlagDefend} Defend, and post it on the bug. If no bot takes it, build a Defense workshop (key {BuildSlot2}).";

        /// <summary>
        /// The full campaign's six-beat lesson bar. Beat 1 names the home (<see cref="CivHomeCopy.LessonBeat"/>).
        /// </summary>
        public static string CampaignBeat(int step, CivModifiers civ)
        {
            switch (step)
            {
                case 0: return CivHomeCopy.LessonBeat(civ);
                case 1: return Loc.S("2/6  Courier bots haul each building's EU to the till.");
                case 2: return Loc.S("3/6  Keep the yard clear of mobs. Worker bots raise charging stations and solar farms on their own — they pay EU.");
                case 3: return Loc.S("4/6  Workshop — build Scout / Engineer / Defense. A robot fabricates when it finishes.");
                case CampaignFlagStep:
                    return FillLesson(Loc.S("5/6  Press {ToolFlag}, then {FlagBuild} (Build), and click open ground. Leave the bounty at {Bounty}. Watch the Engineer."));
                default:
                    return KeyHints.Fill(Loc.S("6/6  They named a price. Click the flag to select it, then press {BountyUp} until the pole says tempted."));
            }
        }

        public static int Advance(
            int step,
            bool engineerAlive,
            bool refusedBuild,
            bool temptedBuild,
            bool defendPosted)
        {
            if (step < 0) step = 0;
            if (step >= Goal) return Goal;

            if (step == 0)
                return engineerAlive ? 1 : 0;

            if (step == 1)
                return temptedBuild ? PestStep : (refusedBuild ? 2 : 1);

            if (step == 2)
            {
                if (!refusedBuild && !temptedBuild) return 1;
                if (temptedBuild) return PestStep;
                return 2;
            }

            if (step == PestStep)
                return defendPosted ? Goal : PestStep;

            return step;
        }

        public static string Beat(int step, bool highBuildAlready)
        {
            // The consts stay English (tests and key-token checks read them); the beat shown is translated
            // (the *Beat properties translate before filling the key tokens).
            if (step <= 0) return WorkshopBeat;
            if (step == 1) return highBuildAlready ? Loc.S(CancelHighBeat) : CheapBuildBeat;
            if (step == 2) return RaisePriceBeat;
            return PestBeat;
        }
    }
}
