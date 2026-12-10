using LunaConfigNode.CfgNode;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Server.System.Scenario;
using System.Linq;

namespace ServerTest
{
    /// <summary>
    /// FORK: R4-112 (r4) -- an active contract's goal list may grow: a survey point that bounces is met and stock adds a
    /// goal for the next point. The server stores the longer list and never shrinks it (ScenarioContractGoals.cs).
    /// </summary>
    [TestClass]
    public class ScenarioContractGoalsTest
    {
        private static string Goal(string state, int bouncesLeft, string point, string name = "SurveyWaypointParameter") => $@"
    PARAM
    {{
        name = {name}
        state = {state}
        bouncesLeft = {bouncesLeft}
        wpName = {point}
    }}";

        private static ConfigNode Contract(params string[] goals)
        {
            var root = new ConfigNode("CONTRACT\n{\n    guid = 9a45bd5f\n    type = SurveyContract\n    state = Active\n" + string.Concat(goals) + "\n}\n");
            return root.GetNode("CONTRACT").Value;
        }

        private static string[] States(ConfigNode contract) =>
            contract.GetAllNodes().Where(n => n.Name == "PARAM").Select(n => n.GetValue("state").Value).ToArray();

        private static string[] Points(ConfigNode contract) =>
            contract.GetAllNodes().Where(n => n.Name == "PARAM").Select(n => n.GetValue("wpName").Value).ToArray();

        [TestMethod]
        public void TakeFinalGoals_ReceivedLongerList_IsStored()
        {
            var stored = Contract(Goal("Incomplete", 3, "Alpha"));
            var incoming = Contract(Goal("Complete", 3, "Alpha"), Goal("Incomplete", 2, "Beta"));

            var keep = ScenarioDataUpdater.TakeFinalGoals(stored, incoming, "9a45bd5f");

            Assert.AreSame(incoming, keep);
            CollectionAssert.AreEqual(new[] { "Complete", "Incomplete" }, States(keep));
            CollectionAssert.AreEqual(new[] { "Alpha", "Beta" }, Points(keep));
        }

        [TestMethod]
        public void TakeFinalGoals_ReceivedLongerList_KeepsTheServersFinalGoals()
        {
            var stored = Contract(Goal("Complete", 3, "Alpha"), Goal("Complete", 2, "Beta"));
            var incoming = Contract(Goal("Complete", 3, "Alpha"), Goal("Incomplete", 2, "Beta"), Goal("Incomplete", 1, "Gamma"));

            var keep = ScenarioDataUpdater.TakeFinalGoals(stored, incoming, "9a45bd5f");

            Assert.AreSame(incoming, keep);
            CollectionAssert.AreEqual(new[] { "Complete", "Complete", "Incomplete" }, States(keep));
        }

        [TestMethod]
        public void TakeFinalGoals_ReceivedShorterList_StoredKeptWithTheGoalsBothHave()
        {
            var stored = Contract(Goal("Complete", 3, "Alpha"), Goal("Incomplete", 2, "Beta"), Goal("Incomplete", 1, "Gamma"));
            var incoming = Contract(Goal("Complete", 3, "Alpha"), Goal("Complete", 2, "Beta"));

            var keep = ScenarioDataUpdater.TakeFinalGoals(stored, incoming, "9a45bd5f");

            Assert.AreSame(stored, keep);
            CollectionAssert.AreEqual(new[] { "Complete", "Complete", "Incomplete" }, States(keep));
        }

        [TestMethod]
        public void TakeFinalGoals_SameShape_TakesOnlyFinalGoals()
        {
            var stored = Contract(Goal("Incomplete", 3, "Alpha"), Goal("Complete", 3, "Other"));
            var incoming = Contract(Goal("Complete", 3, "Alpha"), Goal("Incomplete", 3, "Other"));

            var keep = ScenarioDataUpdater.TakeFinalGoals(stored, incoming, "9a45bd5f");

            Assert.AreSame(stored, keep);
            CollectionAssert.AreEqual(new[] { "Complete", "Complete" }, States(keep));
        }

        [TestMethod]
        public void TakeFinalGoals_DifferentGoals_StoredUnchanged()
        {
            var stored = Contract(Goal("Incomplete", 3, "Alpha"));
            var incoming = Contract(Goal("Complete", 3, "Alpha", "PartTestParameter"), Goal("Incomplete", 2, "Beta"));

            var keep = ScenarioDataUpdater.TakeFinalGoals(stored, incoming, "9a45bd5f");

            Assert.AreSame(stored, keep);
            CollectionAssert.AreEqual(new[] { "Incomplete" }, States(keep));
        }

        [TestMethod]
        public void KeepFinalGoals_GamesListShorter_StoredContractReplacesIt()
        {
            var stored = Contract(Goal("Complete", 3, "Alpha"), Goal("Incomplete", 2, "Beta"));
            var incoming = Contract(Goal("Incomplete", 3, "Alpha"));

            Assert.IsTrue(ScenarioDataUpdater.KeepFinalGoals(stored, incoming, "9a45bd5f"));
            CollectionAssert.AreEqual(new[] { "Complete", "Incomplete" }, States(stored));
        }

        [TestMethod]
        public void KeepFinalGoals_GamesListLonger_KeepsTheServersFinalGoalsOnIt()
        {
            var stored = Contract(Goal("Complete", 3, "Alpha"));
            var incoming = Contract(Goal("Incomplete", 3, "Alpha"), Goal("Incomplete", 2, "Beta"));

            Assert.IsFalse(ScenarioDataUpdater.KeepFinalGoals(stored, incoming, "9a45bd5f"));
            CollectionAssert.AreEqual(new[] { "Complete", "Incomplete" }, States(incoming));
        }

        [TestMethod]
        public void KeepFinalGoals_SameShape_AsBefore()
        {
            var stored = Contract(Goal("Complete", 3, "Alpha"));
            var incoming = Contract(Goal("Incomplete", 3, "Alpha"));

            Assert.IsFalse(ScenarioDataUpdater.KeepFinalGoals(stored, incoming, "9a45bd5f"));
            CollectionAssert.AreEqual(new[] { "Complete" }, States(incoming));
        }
    }
}
