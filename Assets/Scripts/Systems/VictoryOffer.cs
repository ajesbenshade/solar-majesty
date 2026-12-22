using UnityEngine;
using UnityEngine.SceneManagement;

namespace SolarMajesty
{
    /// <summary>
    /// What the player sees when the three campaign gates are met.
    /// Earth, Luna, and the later bodies share one scene
    /// (<see cref="CampaignScenePath"/>). A missing build scene or a missing
    /// catalog profile means that body is not a level yet.
    /// </summary>
    public static class VictoryOffer
    {
        /// <summary>Only scene in the build. Bodies swap inside it via <c>BodySeed</c>.</summary>
        public const string CampaignScenePath = "Assets/Scenes/LunarOutpost_Sandbox.unity";

        public static string ContinueToLuna => Loc.S("Continue to Luna");
        public static string LunaComingSoon => Loc.S("Luna coming soon");
        public static string MainMenu => Loc.S("Main Menu");

        public readonly struct View
        {
            public readonly bool HoldSim;
            public readonly string Headline;
            public readonly string Body;
            public readonly string ContinueLabel;
            public readonly string ComingSoon;
            public readonly bool ShowMainMenu;

            public View(
                bool holdSim,
                string headline,
                string body,
                string continueLabel,
                string comingSoon,
                bool showMainMenu)
            {
                HoldSim = holdSim;
                Headline = headline ?? "";
                Body = body ?? "";
                ContinueLabel = continueLabel;
                ComingSoon = comingSoon;
                ShowMainMenu = showMainMenu;
            }

            public bool CanContinue => !string.IsNullOrEmpty(ContinueLabel);
        }

        /// <summary>
        /// The Earth demo used to swallow the hop. A victory depart ignores that flag.
        /// Other hops (title click, debug) still honor it.
        /// </summary>
        public static bool DemoBlocksDepart(bool firstHourDemo, bool fromVictory) =>
            firstHourDemo && !fromVictory;

        /// <summary>
        /// Loading a won save never re-holds the world: Continue on a won colony keeps playing.
        /// </summary>
        public static bool HoldOnRestore(bool won, bool endless) => false;

        /// <summary>
        /// The campaign panel shows only while the latch holds the world. A won save that was
        /// continued (no hold) plays on without the panel coming back.
        /// </summary>
        public static bool ShowPanel(bool won, bool held, bool endless, bool dismissed) =>
            won && held && !endless && !dismissed;

        public static bool NextIsBuilt(CelestialBodyId current)
        {
            var next = CampaignProgress.NextAfter(current);
            if (!next.HasValue) return false;
            return IsBuilt(next.Value);
        }

        /// <summary>True for one of the five Sol worlds. A registered or generated world is not a step of the campaign.</summary>
        public static bool InCampaign(CelestialBodyProfile world) =>
            world != null && !CelestialBodyCatalog.IsRegisteredKey(world.Key);

        /// <summary>As <see cref="NextIsBuilt(CelestialBodyId)"/>; nothing follows a world outside the campaign.</summary>
        public static bool NextIsBuilt(CelestialBodyProfile current) =>
            InCampaign(current) && NextIsBuilt(current.Id);

        public static bool IsBuilt(CelestialBodyId id) =>
            IsBuilt(id, SceneManager.sceneCountInBuildSettings);

        /// <summary>
        /// A spine body with a catalog profile, and at least one scene in the build.
        /// Luna is that profile inside <see cref="CampaignScenePath"/>, not a second scene.
        /// </summary>
        public static bool IsBuilt(CelestialBodyId id, int scenesInBuild)
        {
            if (scenesInBuild <= 0) return false;
            if (!CampaignProgress.IsOnSpine(id)) return false;
            if (!DemoBuild.BodyInDemo(id)) return false; // the Steam demo ends on Earth (DemoEndOffer)
            var profile = CelestialBodyCatalog.Get(id);
            return profile != null
                && profile.Id == id
                && !string.IsNullOrEmpty(profile.DisplayName);
        }

        public static View For(CelestialBodyId current, bool nextBuilt, bool endless)
        {
            if (endless)
            {
                return new View(
                    false,
                    Loc.S("KEEP COLONIZING"),
                    Loc.S("Gates are met. Worker bots stay on this claim. The till keeps filling with EU."),
                    null,
                    null,
                    false);
            }

            string headline = HeadlineFor(current);
            string body = SecuredBody;

            var next = CampaignProgress.NextAfter(current);
            if (!next.HasValue || !nextBuilt)
            {
                string soon = null;
                if (next.HasValue && !nextBuilt)
                {
                    soon = next.Value == CelestialBodyId.Luna
                        ? LunaComingSoon
                        : Loc.F("{0} coming soon", NameOf(next.Value));
                }
                return new View(true, headline, body, null, soon, true);
            }

            string label = next.Value == CelestialBodyId.Luna
                ? ContinueToLuna
                : Loc.F("Continue to {0}", NameOf(next.Value));
            return new View(true, headline, body, label, null, true);
        }

        /// <summary>
        /// The offer for any world. One of the five Sol worlds gets the campaign offer above. A
        /// world outside the campaign is secured under its own name and offers only the main
        /// menu: there is no next planet to continue to.
        /// </summary>
        public static View For(CelestialBodyProfile current, bool nextBuilt, bool endless)
        {
            if (endless || current == null || InCampaign(current))
                return For(current != null ? current.Id : CelestialBodyId.Earth, nextBuilt, endless);

            string name = current.DisplayNameText;
            string headline = string.IsNullOrEmpty(name)
                ? Loc.S("CLAIM SECURED")
                : Loc.F("{0} SECURED", name.ToUpperInvariant());
            return new View(true, headline, SecuredBody, null, null, true);
        }

        private static string SecuredBody => Loc.S(
            "Worker bots secured this claim. Dens are quiet, the till holds its EU, and the craft is on the pad.");

        /// <summary>
        /// Virtual HUD rect. Callers pass width/height already divided by the UI Scale,
        /// the same space <c>OverseerHud</c> draws in.
        /// </summary>
        public static Rect PanelRect(float viewW, float viewH)
        {
            // Grows with the player's TEXT SIZE (identical at 100 %).
            float preferredW = HudTextScale.Width(520f);
            float preferredH = HudTextScale.Line(248f);
            float width = Mathf.Min(preferredW, Mathf.Max(280f, viewW - 32f));
            float height = Mathf.Min(preferredH, Mathf.Max(180f, viewH - 32f));
            float x = Mathf.Clamp((viewW - width) * 0.5f, 8f, Mathf.Max(8f, viewW - width - 8f));
            float y = Mathf.Clamp(viewH * 0.2f, 8f, Mathf.Max(8f, viewH - height - 8f));
            if (x + width > viewW) width = Mathf.Max(32f, viewW - x);
            if (y + height > viewH) height = Mathf.Max(32f, viewH - y);
            return new Rect(x, y, width, height);
        }

        /// <summary>Screen pixels and the applied UI Scale (1 = 100%).</summary>
        public static Rect PanelRectForScreen(int screenW, int screenH, float hudScale)
        {
            float s = hudScale < 0.05f ? 1f : hudScale;
            return PanelRect(screenW / s, screenH / s);
        }

        /// <summary>
        /// Conquered body raises <see cref="CampaignProgress.MaxKey"/> through the existing unlock.
        /// Does not invent a new preference name.
        /// </summary>
        public static void RecordProgress(CelestialBodyId conquered)
        {
            CampaignProgress.UnlockNextFrom(conquered);
        }

        /// <summary>First time every gate is met. A loss or a second call does not re-fire.</summary>
        public static bool ShouldLatch(bool alreadyWon, bool alreadyLost, bool allGatesMet, bool alreadyLatched)
        {
            if (alreadyWon || alreadyLost || alreadyLatched) return false;
            return allGatesMet;
        }

        private static string HeadlineFor(CelestialBodyId id)
        {
            string name = NameOf(id);
            return string.IsNullOrEmpty(name) ? Loc.S("CLAIM SECURED") : Loc.F("{0} SECURED", name.ToUpperInvariant());
        }

        private static string NameOf(CelestialBodyId id)
        {
            var profile = CelestialBodyCatalog.Get(id);
            if (profile == null || profile.Id != id) return "";
            return profile.DisplayNameText ?? "";
        }
    }
}
