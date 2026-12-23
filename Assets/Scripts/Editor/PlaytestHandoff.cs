#if UNITY_EDITOR
using System.IO;
using UnityEngine;

namespace SolarMajesty.EditorTools
{
    /// <summary>
    /// Shared first-hour handoff notes for Windows and macOS player zips.
    /// Friends get this file only — not DEMO.md.
    /// </summary>
    public static class PlaytestHandoff
    {
        public const string FileName = "PLAYTEST.txt";

        public static string SessionNotes =>
            "What to try (Earth, 10–20 minutes)\n" +
            "----------------------------------\n" +
            "Title is a solar-system orrery. Click Earth. Meadow drop, no starter robots.\n" +
            "The Colony Commons and one charging station are already standing.\n" +
            "Press B, then 1, and place the Engineer workshop anywhere on open ground.\n" +
            "Wait until the robot is standing. You never click-to-move units.\n" +
            $"Press G, then F3 (Build), click open ground, leave the bounty at {FirstHourTutorial.LessonBounty}. Watch the Engineer.\n" +
            "If ignored, click the Build pole to select it and press + until tempted. If accepted, continue.\n" +
            "A soil creeper shows up. Press G, F5 Defend, and post it on the bug.\n" +
            "If no bot takes it, build a Defense workshop (key 2) and post F5 again.\n" +
            "Keep mobs away: bots build charging stations and solar farms only while the yard is safe.\n" +
            "Mines go only at ore deposits (an amber light column marks each, far out): farther\n" +
            "from the Commons pays more energy, but Haul must walk it home and mobs\n" +
            "ambush them on the way. Landing pads and temples also need their marked zones.\n" +
            "SKIP dismisses the tutorial bar. Esc cancels a placement ghost; Esc again opens pause.\n" +
            "From there, Title → Continue brings the yard back.\n" +
            "Stop whenever you get bored. That moment is the useful data.\n" +
            "\n" +
            "Controls\n" +
            "--------\n" +
            "Esc          While placing a building or flag: cancel that ghost. Otherwise pause\n" +
            "             (Resume / Save / Load / Settings / Title / Quit)\n" +
            "WASD         Pan camera     Q / E zoom out / in (mouse does not pan or zoom)\n" +
            "Space        Hold / resume the world. The clock's speed buttons do the same\n" +
            ", / .        Slower / faster. The − / + beside the speed readout do the same\n" +
            "B            Build catalog  G flag catalog     Tab cycle     T research     N orbital\n" +
            "1-9 / 0      Pick a building while Build is open\n" +
            "F1 Explore   F2 Clear Threat   F3 Build   F4 Extract   F5 Defend\n" +
            "LMB          Place / inspect. Shift-click keeps placing. Click a flag pole to select it\n" +
            "RMB          On a flag: cancel + refund EU\n" +
            "+ / -        Raise / lower the selected flag's bounty (numpad too). These are not speed.\n" +
            "             The panel's − / + do the same. Nothing selected: no change. Flag tool\n" +
            "             open with no pole: they set the next post, labeled on the panel.\n" +
            "P            Form a squad (max 4)     [ disband\n" +
            "\n" +
            "Telemetry (please zip this folder back)\n" +
            "---------------------------------------\n" +
            "macOS:   ~/Library/Application Support/SolarMajesty/Solar Majesty/Playtest/\n" +
            "Windows: %USERPROFILE%\\AppData\\LocalLow\\SolarMajesty\\Solar Majesty\\Playtest/\n" +
            "Linux:   ~/.config/unity3d/SolarMajesty/Solar Majesty/Playtest/\n" +
            "One JSON-lines file per session (session-*.jsonl). Nothing leaves the machine on its own.\n" +
            "\n" +
            "Notes\n" +
            "-----\n" +
            "- Energy units (EU) are the only currency. Buildings fill their batteries; Courier\n" +
            "  bots carry the energy to the Commons or a Watchtower. Flags escrow EU.\n" +
            "- Continue restores the yard + till + research + open flags + fauna + specialist HP.\n" +
            "- If the Engineer ignores a cheap Build, raise its bounty. If already accepted, continue.\n" +
            "- This build is Earth only. Dens, sustain, and launch stay on the HUD. You do not have to finish Earth.\n" +
            "- Settings → Full campaign shows the other worlds. Leave it off for this session.\n" +
            "- Buildings rise in stages (site, frame, shell) instead of popping in finished.\n" +
            "  Please note crashes, unreadable UI, and \"I didn't know what to do\".\n";

        public static string WindowsReadme =>
            "Solar Majesty — Windows playtest\n" +
            "================================\n" +
            "Early Core colony demo (not a finished game). No Unity install needed.\n" +
            "\n" +
            "How to run\n" +
            "----------\n" +
            "1. Unzip the whole folder. Do not run the .exe from inside the zip.\n" +
            "2. Double-click SolarMajesty.exe. Keep it next to SolarMajesty_Data.\n" +
            "3. Windows SmartScreen may warn (unsigned build). More info → Run anyway.\n" +
            "4. Alt+Enter toggles fullscreen.\n" +
            "\n" +
            LocalAiNotes +
            SessionNotes;

        /// <summary>The bundled local AI (LocalAiHost) is Windows only: the ai folder next to the exe.</summary>
        public static string LocalAiNotes =>
            "Local AI (the ai folder, when your package has one)\n" +
            "---------------------------------------------------\n" +
            "Settings → BOT LINES lets the bots write their own lines and talk with you; SPOKEN reads\n" +
            "them aloud. Both are off until you turn them on. The models in the ai folder then start by\n" +
            "themselves; there is nothing to install. Everything runs on this PC; nothing is sent anywhere.\n" +
            "- The first minute after turning them on the models load from disk. Until they answer,\n" +
            "  bots use their written lines, then switch to live ones. That is normal.\n" +
            "- Memory: talking needs about 12 GB of RAM; with 8 GB you get live lines and voices only;\n" +
            "  below 6 GB the game runs without the models.\n" +
            "- The models run at low priority so the game stays smooth. To keep them off whatever the\n" +
            "  settings say, start SolarMajesty.exe with -noai (or delete the ai folder).\n" +
            "- If lines or voices never arrive, please send the files in\n" +
            "  %USERPROFILE%\\AppData\\LocalLow\\SolarMajesty\\Solar Majesty\\ai\\ along with the telemetry.\n" +
            "\n";

        public static string MacReadme =>
            "Solar Majesty — macOS playtest\n" +
            "==============================\n" +
            "Early Core colony demo (not a finished game). No Unity install needed.\n" +
            "\n" +
            "How to run\n" +
            "----------\n" +
            "1. Unzip the folder. Open SolarMajesty.app (right-click → Open if Gatekeeper warns).\n" +
            "2. Keep the .app next to any _Data / plugins that shipped with it.\n" +
            "\n" +
            SessionNotes;

        public static void WriteWindows(string directory)
        {
            Write(directory, WindowsReadme);
        }

        public static void WriteMac(string directory)
        {
            Write(directory, MacReadme);
        }

        private static void Write(string directory, string text)
        {
            if (string.IsNullOrEmpty(directory)) return;
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, FileName), text.Replace("\n", "\r\n"));
            Debug.Log("[Playtest] Wrote " + Path.Combine(directory, FileName));
        }
    }
}
#endif
