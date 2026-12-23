using NUnit.Framework;

namespace SolarMajesty.Tests
{
    /// <summary>
    /// Status and defeat copy names the civ's castle. Neutral Commons, the guided tutorial, and a
    /// pre-civ save (v7 and earlier load as None) keep saying Colony Commons.
    /// </summary>
    public class CivHomeCopyTests
    {
        [Test]
        public void NeutralAndOldSaves_SayColonyCommons()
        {
            Assert.AreEqual("Colony Commons", CivHomeCopy.HomeName(null));
            Assert.AreEqual("Colony Commons", CivHomeCopy.HomeName(CivModifiers.For(CivId.None)));
            Assert.AreEqual("Colony Commons", CivHomeCopy.HomeName(CivModifiers.For(CivCatalog.FromSaved(0))));
            Assert.AreEqual("Colony Commons", CivHomeCopy.HomeName(new CivModifiers(null)));

            // The guided Earth start plays as None, including the continue that carries it to Luna.
            var guided = CivModifiers.For(CivChoice.ForNewGame(CivId.LumenConcord, CelestialBodyId.Earth, guidedStart: true));
            Assert.AreEqual("Colony Commons", CivHomeCopy.HomeName(guided));

            const string placed = "Colony Commons is down — build workshops, towers and shops anywhere nearby.";
            const string brief = "Colony Commons is down. Build anywhere on open ground.";
            const string fell = "The Colony Commons fell and the till with it. Retry this body, or New Game.";
            Assert.AreEqual(placed, CivHomeCopy.Placed(null));
            Assert.AreEqual(placed, CivHomeCopy.Placed(guided));
            Assert.AreEqual(brief, CivHomeCopy.PlacedBrief(CivModifiers.For(CivId.None)));
            Assert.AreEqual(fell, CivHomeCopy.Fell(CivModifiers.For(CivCatalog.FromSaved(0))));
        }

        [TestCase(CivId.LumenConcord, "Ziggurat Keep")]
        [TestCase(CivId.TetherExchange, "Ring Citadel")]
        [TestCase(CivId.BastionMandate, "Dome Bunker")]
        [TestCase(CivId.PathfinderAccord, "Stilt Arcology")]
        public void NamedCiv_StatusAndDefeat_NameTheCastle(CivId id, string home)
        {
            var civ = CivModifiers.For(id);
            Assert.AreEqual(home, civ.HomeName);
            Assert.AreEqual(home, CivHomeCopy.HomeName(civ));
            Assert.IsFalse(CivHomeCopy.UsesNeutralHome(civ));

            string placed = CivHomeCopy.Placed(civ);
            string brief = CivHomeCopy.PlacedBrief(civ);
            string fell = CivHomeCopy.Fell(civ);
            StringAssert.StartsWith(home + " is down — ", placed);
            StringAssert.Contains("build workshops, towers and shops anywhere nearby.", placed);
            StringAssert.StartsWith(home + " is down. ", brief);
            StringAssert.Contains("Build anywhere on open ground.", brief);
            StringAssert.StartsWith("The " + home + " fell", fell);
            StringAssert.Contains("Retry this body, or New Game.", fell);
            StringAssert.DoesNotContain("Colony Commons", placed);
            StringAssert.DoesNotContain("Colony Commons", brief);
            StringAssert.DoesNotContain("Colony Commons", fell);
        }

        [Test]
        public void SkippedGuidedStart_PathfinderHome_IsTheStiltArcology()
        {
            var picked = CivChoice.ForNewGame(CivId.PathfinderAccord, CelestialBodyId.Earth, guidedStart: false);
            var civ = CivModifiers.For(picked);
            string line = CivHomeCopy.Placed(civ);
            StringAssert.Contains("Stilt Arcology is down", line);
            StringAssert.DoesNotContain("Colony Commons", line);
            StringAssert.Contains("Stilt Arcology", CivHomeCopy.Fell(civ));
        }

        [Test]
        public void NamedCiv_PlacementLessonAndCards_NameTheCastle()
        {
            var civ = CivModifiers.For(CivId.PathfinderAccord);
            string[] lines =
            {
                CivHomeCopy.AlreadyStanding(civ),
                CivHomeCopy.PlaceOnSite(civ),
                CivHomeCopy.RaiseFirst(civ),
                CivHomeCopy.RaiseFirstHint(civ),
                CivHomeCopy.LessonBeat(civ),
                CivHomeCopy.ManifestHint(civ),
                CivHomeCopy.BatteryRoute(civ, 40),
                CivHomeCopy.GuardPosted(civ),
                CivHomeCopy.NextHaul(civ, 12),
                CivHomeCopy.DustHoppers(civ),
                CivHomeCopy.Radiation(civ),
                FirstHourTutorial.CampaignBeat(0, civ)
            };
            for (int i = 0; i < lines.Length; i++)
            {
                StringAssert.Contains("Stilt Arcology", lines[i], lines[i]);
                StringAssert.DoesNotContain("Commons", lines[i], lines[i]);
            }

            Assert.AreEqual("Stilt Arcology", CivHomeCopy.BuildingName(BuildingCategory.Commons, "Colony Commons", civ));
            Assert.AreEqual("Engineer Workshop", CivHomeCopy.BuildingName(BuildingCategory.EngineerWorkshop, "Engineer Workshop", civ));
        }

        [Test]
        public void NeutralHome_KeepsColonyCommons_AndStoryCardsSayCommons()
        {
            var guided = CivModifiers.For(CivId.None);
            Assert.AreEqual("Colony Commons", CivHomeCopy.BuildingName(BuildingCategory.Commons, "Colony Commons", guided));
            StringAssert.Contains("Colony Commons", CivHomeCopy.LessonBeat(guided));
            Assert.AreEqual("The Commons already stands on it.",
                CivHomeCopy.FillHome("The {Home} already stands on it.", guided));
            Assert.AreEqual("The Stilt Arcology already stands on it.",
                CivHomeCopy.FillHome("The {Home} already stands on it.", CivModifiers.For(CivId.PathfinderAccord)));
        }

        [Test]
        public void AdvisorArrival_NamesTheHomeThatAlreadyStands()
        {
            Assert.IsTrue(AdvisorToastCatalog.TryGetTravel(AdvisorToastCatalog.TravelLunaArrival, out var luna));
            Assert.IsTrue(AdvisorToastCatalog.TryGetTravel(AdvisorToastCatalog.TravelMarsArrival, out var mars));
            Assert.IsTrue(AdvisorToastCatalog.TryGetTravel(AdvisorToastCatalog.TravelEarthEmptyDrop, out var earth));

            var stilt = CivModifiers.For(CivId.PathfinderAccord);
            StringAssert.Contains("Stilt Arcology", luna.LineFor(stilt));
            StringAssert.Contains("Stilt Arcology", mars.LineFor(stilt));
            StringAssert.Contains("Stilt Arcology", earth.LineFor(stilt));
            StringAssert.DoesNotContain("Commons", luna.LineFor(stilt));
            StringAssert.DoesNotContain("Commons", mars.LineFor(stilt));
            StringAssert.DoesNotContain("Raise a Commons", luna.LineFor(CivModifiers.For(CivId.None)));
            StringAssert.Contains("Commons", luna.LineFor(CivModifiers.For(CivId.None)));
        }

        [Test]
        public void JexDrop_ShownLine_NamesANamedHome_VoiceKeyStaysEnglish()
        {
            Assert.AreEqual("New rock, same rules. Raise a Commons before anything else.", JexCatalog.Line(JexBeat.Drop));
            Assert.AreEqual(JexCatalog.Line(JexBeat.Drop), JexCatalog.DropShown(CivModifiers.For(CivId.None)));
            string shown = JexCatalog.DropShown(CivModifiers.For(CivId.PathfinderAccord));
            StringAssert.Contains("Stilt Arcology", shown);
            StringAssert.DoesNotContain("Commons", shown);
        }
    }
}
