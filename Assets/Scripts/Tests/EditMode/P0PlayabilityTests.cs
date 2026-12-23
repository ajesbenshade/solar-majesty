using NUnit.Framework;
using UnityEngine;

namespace SolarMajesty.Tests
{
    /// <summary>
    /// P0 playability: the hold key, the lesson price, what a bot decided, and which bot a click means.
    /// </summary>
    public class P0PlayabilityTests
    {
        [Test]
        public void HoldKey_ClosesAStoryCard_AndDoesNotAlsoFreezeTheWorld()
        {
            Assert.AreEqual(SessionHotkeys.HoldKeyAction.DismissCard, SessionHotkeys.OnHoldKey(false, true));
            Assert.AreEqual(SessionHotkeys.HoldKeyAction.ToggleHold, SessionHotkeys.OnHoldKey(false, false));
            Assert.AreEqual(SessionHotkeys.HoldKeyAction.Ignore, SessionHotkeys.OnHoldKey(true, true));
            Assert.AreEqual(SessionHotkeys.HoldKeyAction.Ignore, SessionHotkeys.OnHoldKey(true, false));
            StringAssert.Contains("resumes", SessionHotkeys.SpeedLine(true, "1×"));
            StringAssert.Contains("1×", SessionHotkeys.SpeedLine(false, "1×"));
        }

        [Test]
        public void LessonPrice_IsFourHundred_AndANewBuildFlagStillOpensAtSevenHundred()
        {
            Assert.AreEqual(400, FirstHourTutorial.LessonBounty);
            Assert.AreEqual(700, MajestyEconomy.FlagDefaultBounty(FlagType.Build));
            Assert.AreEqual(400f, FirstHourTutorial.OpeningBounty(true, true, FirstHourTutorial.CheapBuildStep, FlagType.Build, 700f));
            Assert.AreEqual(400f, FirstHourTutorial.OpeningBounty(true, false, FirstHourTutorial.CampaignFlagStep, FlagType.Build, 700f));
            Assert.AreEqual(700f, FirstHourTutorial.OpeningBounty(false, true, FirstHourTutorial.CheapBuildStep, FlagType.Build, 700f));
            Assert.AreEqual(700f, FirstHourTutorial.OpeningBounty(true, true, FirstHourTutorial.CheapBuildStep, FlagType.DefendArea, 700f));
            StringAssert.Contains("400", FirstHourTutorial.Beat(1, false));
            StringAssert.Contains("400", FirstHourTutorial.CampaignBeat(FirstHourTutorial.CampaignFlagStep, CivModifiers.For(CivId.None)));
            StringAssert.DoesNotContain("700", FirstHourTutorial.Beat(1, false));
        }

        [Test]
        public void RefusedBuild_AsksForTheLessonPrice_OnlyOnACheapBuild()
        {
            Assert.AreEqual(JexBeat.GreedAsk, JexAdvisor.RefusedFlagBeat(true, FlagType.Build, 400f));
            Assert.AreEqual(JexBeat.Refusal, JexAdvisor.RefusedFlagBeat(true, FlagType.Build, 700f));
            Assert.AreEqual(JexBeat.Refusal, JexAdvisor.RefusedFlagBeat(true, FlagType.DefendArea, 400f));
            Assert.AreEqual(JexBeat.Refusal, JexAdvisor.RefusedFlagBeat(false, FlagType.Build, 400f));
        }

        [Test]
        public void FlagHereTip_ShowsTheEscrowThePostWillHold()
        {
            var tip = HudTips.FlagHere("Build", 400);
            StringAssert.Contains("400", tip.Body);
            StringAssert.Contains("Build", tip.Body);
            StringAssert.DoesNotContain("700", tip.Body);
        }

        [Test]
        public void ScoutClaim_NamesTheFlagAndTheEuHeldOnIt()
        {
            string line = SpecialistFlavor.ClaimLine("Pip", SpecialistClass.ScoutDrone, FlagType.Explore, 400);
            StringAssert.Contains("400", line);
            StringAssert.DoesNotContain("Forty", line);
        }

        [Test]
        public void BotIntent_SeparatesATakenFlagFromOneThatOnlyTempts()
        {
            Assert.AreEqual("taken by Anvil", BotIntent.FlagLine("Anvil", 0, "", 0));
            Assert.AreEqual("taken by Anvil · 1 more tempted", BotIntent.FlagLine("Anvil", 1, "Horizon", 0));
            Assert.AreEqual("1 tempted · Horizon", BotIntent.FlagLine("", 1, "Horizon", 0));
            Assert.AreEqual("1 tempted, busy on another flag · Horizon", BotIntent.FlagLine("", 1, "Horizon", 1));
            Assert.IsNull(BotIntent.FlagLine("", 0, "", 0));
            Assert.AreEqual("Build — taken by Anvil", BotIntent.FlagLogLine("Build", "taken by Anvil"));

            Assert.AreEqual("Going to Build · 400 EU",
                BotIntent.Decision(SpecialistAction.PursueFlag, "Build", 400, false, "flag"));
            Assert.AreEqual("Working Build · 900 EU",
                BotIntent.Decision(SpecialistAction.PursueFlag, "Build", 900, true, "flag"));
            Assert.AreEqual("Hunting fauna · no flag taken",
                BotIntent.Decision(SpecialistAction.Hunt, null, 0, false, "hunt"));
            Assert.AreEqual("Tempted by Build · 400 EU", BotIntent.Tempted("Build", 400));
            Assert.IsNull(BotIntent.Tempted(null, 400));
            Assert.IsTrue(BotIntent.AtWork(SpecialistAction.PursueFlag, "working_build"));
            Assert.IsTrue(BotIntent.AtWork(SpecialistAction.PursueFlag, "engaging"));
            Assert.IsFalse(BotIntent.AtWork(SpecialistAction.PursueFlag, "travel"));
            Assert.AreEqual("GOING", BotIntent.Tag(SpecialistAction.PursueFlag, false));
            Assert.AreEqual("WORK", BotIntent.Tag(SpecialistAction.PursueFlag, true));
        }

        [Test]
        public void UnitPick_PrefersTheBodyUnderTheCursor_ThenTheNearerBot()
        {
            var bodies = new[]
            {
                Body(100f, 100f, 10f, 20f),
                Body(140f, 100f, 10f, 8f)
            };
            int hit = UnitPick.Nearest(bodies, new Vector2(100f, 100f), 0f, out bool direct);
            Assert.AreEqual(0, hit);
            Assert.IsTrue(direct);

            hit = UnitPick.Nearest(bodies, new Vector2(128f, 100f), 20f, out direct);
            Assert.AreEqual(1, hit, "the nearer bot wins when both are only beside the cursor");
            Assert.IsFalse(direct);

            Assert.AreEqual(-1, UnitPick.Nearest(bodies, new Vector2(200f, 200f), 20f, out _));
        }

        [Test]
        public void UnitPick_APoleInFrontBeatsTheBody_PropsDoNot()
        {
            Assert.IsTrue(UnitPick.Wins(true, 10f, 12f, UnitPick.Nothing), "on the body, a pole behind it loses");
            Assert.IsFalse(UnitPick.Wins(true, 10f, 8f, UnitPick.Nothing), "on the body, a pole in front wins");
            Assert.IsFalse(UnitPick.Wins(false, 10f, 14f, UnitPick.Nothing), "beside the body, any pole wins");
            Assert.IsFalse(UnitPick.Wins(false, 10f, UnitPick.Nothing, 8f), "beside the body, a building in front wins");
            Assert.IsTrue(UnitPick.Wins(false, 10f, UnitPick.Nothing, 12f), "a building behind the bot does not steal the click");
            Assert.IsTrue(UnitPick.Wins(false, 10f, UnitPick.Nothing, UnitPick.Nothing), "ground and props leave the bot selected");
        }

        [Test]
        public void UnitPick_AStillClickKeepsTheBotThatWasUnderThePress()
        {
            Assert.IsTrue(UnitPick.SameSpot(new Vector2(40f, 40f), new Vector2(44f, 40f), 1080));
            Assert.IsFalse(UnitPick.SameSpot(new Vector2(40f, 40f), new Vector2(80f, 40f), 1080));
            Assert.Greater(UnitPick.Slack(1080), 0f);
        }

        private static UnitPick.Body Body(float x, float y, float radius, float depth) => new UnitPick.Body
        {
            Low = new Vector2(x, y - 8f),
            High = new Vector2(x, y + 8f),
            Radius = radius,
            Depth = depth
        };
    }
}
