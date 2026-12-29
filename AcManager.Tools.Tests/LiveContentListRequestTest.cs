using System.Linq;
using AcManager.Tools.Helpers;
using NUnit.Framework;

namespace AcManager.Tools.Tests {
    [TestFixture]
    public class LiveContentListRequestTest {
        [Test]
        public void PlainListUsesExactIds() {
            var request = LiveContentListRequest.Parse("car", @"[""gt_1"",""gt-2.r""]", false, null);
            Assert.IsFalse(request.Tracks);
            Assert.IsFalse(request.Select);
            Assert.AreEqual("id:'gt_1' | id:'gt-2.r'", request.Filter);
            Assert.IsFalse(request.MatchesAction("BatchAction_Delete"));
        }

        [Test]
        public void OnlyTheEntireRequestedSetCanBeSelected() {
            var request = LiveContentListRequest.Parse("car", @"[""a"",""b""]", true, null);
            Assert.IsTrue(request.MatchesSelection(new[] { "B", "a" }));
            Assert.IsFalse(request.MatchesSelection(new[] { "a" }));
            Assert.IsFalse(request.MatchesSelection(new[] { "a", "a" }));
            Assert.IsFalse(request.MatchesSelection(new[] { "a", "b", "b" }));
            Assert.IsFalse(request.MatchesSelection(new[] { "a", "b_extra" }));
        }

        [TestCase("remove", "BatchAction_Delete")]
        [TestCase("Remove", "BatchAction_Delete")]
        [TestCase("disable", "BatchAction_Disable")]
        [TestCase("BatchAction_SetRating", "BatchAction_SetRating")]
        public void ResolvesOnlyTheNamedAction(string name, string expected) {
            var request = LiveContentListRequest.Parse("track", @"[""circuit""]", true, name);
            Assert.IsTrue(request.Tracks);
            Assert.IsTrue(request.MatchesAction(expected));
            Assert.IsFalse(request.MatchesAction("BatchAction_RemoveFromFavourites"));
            Assert.IsFalse(request.MatchesAction(expected + "Extra"));
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("[]")]
        [TestCase("[null]")]
        [TestCase("[1]")]
        [TestCase("[[]]")]
        [TestCase("[\"abc\"")]
        [TestCase("[\"a\"][]")]
        [TestCase("[\"a\",\"A\"]")]
        [TestCase("[\"a' | id:'b\"]")]
        [TestCase("[\"a\\n\"]")]
        [TestCase("[\"circuit/layout\"]")]
        [TestCase("[\"..\\\\folder\"]")]
        [TestCase("[\"*\"]")]
        public void RejectsInvalidInput(string json) {
            Assert.IsNull(LiveContentListRequest.Parse("track", json, true, "remove"));
        }

        [Test]
        public void RejectsUnknownKindConflictingOptionsAndOversizedLists() {
            const string ids = @"[""car_a""]";
            Assert.IsNull(LiveContentListRequest.Parse("file", ids, true, "remove"));
            Assert.IsNull(LiveContentListRequest.Parse("car", ids, false, "remove"));
            Assert.IsNull(LiveContentListRequest.Parse("car", ids, true, ""));
            Assert.IsNull(LiveContentListRequest.Parse("car", ids.PadRight(16385), true, null));
            var many = Enumerable.Range(1, 97).Select(x => "\"item" + x + "\"");
            Assert.IsNotNull(LiveContentListRequest.Parse("car", "[" + string.Join(",", many.Take(96)) + "]", true, null));
            Assert.IsNull(LiveContentListRequest.Parse("car", "[" + string.Join(",", many) + "]", true, null));
        }

        [TestCase("https://league.example/r", "https://league.example:443/s", true)]
        [TestCase("https://league.example", "https://sub.league.example", false)]
        [TestCase("https://league.example", "https://league.example:8443", false)]
        [TestCase("https://league.example", "http://league.example", false)]
        [TestCase("http://league.example", "http://league.example", false)]
        [TestCase("http://127.0.0.1:8000", "http://127.0.0.1:8000/r", true)]
        [TestCase("file:///example", "file:///example", false)]
        [TestCase(null, null, false)]
        public void ChecksLiveOrigin(string start, string current, bool expected) {
            Assert.AreEqual(expected, LiveContentListRequest.IsSameOrigin(start, current));
        }
    }
}
