using LmpCommon;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace LmpCommonTest
{
    // FORK: R4-30 (r4) -- the release order the server's version check uses
    [TestClass]
    public class ForkReleaseTests
    {
        [TestMethod]
        public void ReleasesAreOrdered()
        {
            Assert.IsTrue(ForkInfo.CompareReleases("r3-pre", "r3") < 0);
            Assert.IsTrue(ForkInfo.CompareReleases("r3", "r4-pre") < 0);
            Assert.IsTrue(ForkInfo.CompareReleases("r4", "r4-pre") > 0);
            Assert.IsTrue(ForkInfo.CompareReleases("r10", "r9") > 0);
            Assert.AreEqual(0, ForkInfo.CompareReleases("R4", " r4 "));
        }

        [TestMethod]
        public void NonReleasesAreNotCompared()
        {
            Assert.IsNull(ForkInfo.CompareReleases("", "r4"));
            Assert.IsNull(ForkInfo.CompareReleases(null, "r4"));
            Assert.IsNull(ForkInfo.CompareReleases("4", "r4"));
            Assert.IsNull(ForkInfo.CompareReleases("r", "r4"));
            Assert.IsNull(ForkInfo.CompareReleases("r-pre", "r4"));
            Assert.IsNull(ForkInfo.CompareReleases("rx", "r4"));
        }

        [TestMethod]
        public void CommitBaseDropsTheChangesMark()
        {
            Assert.AreEqual("1a2b3c4", ForkInfo.CommitBase("1a2b3c4+changes"));
            Assert.AreEqual("1a2b3c4", ForkInfo.CommitBase("1a2b3c4"));
            Assert.AreEqual(string.Empty, ForkInfo.CommitBase("unknown"));
            Assert.AreEqual(string.Empty, ForkInfo.CommitBase(null));
        }
    }
}
