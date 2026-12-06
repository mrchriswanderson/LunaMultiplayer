using LmpCommon.Enums;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Server.Command.Command;
using Server.Context;
using Server.Settings.Structures;
using Server.System;
using Server.System.Vessel.Classes;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace ServerTest
{
    // FORK: lmp-cs09 -- which debris a sweep removes, in what order, and the keep list (a new file)
    //   (see the Fork Change Notes at the end of this file)
    [TestClass]
    public class DekesslerCommandTest
    {
        private static readonly string VesselFile = Path.Combine(Directory.GetCurrentDirectory(), "XmlExampleFiles", "Vessel.txt");

        /// <summary>
        /// The example vessel with its type, situation, body, orbit and launch time replaced; its charge emptied unless asked
        /// </summary>
        private static Vessel MakeVessel(string type, string situation, string body = "Kerbin", double sma = 300817.454735856,
            double ecc = 0.99479856841076, bool landed = false, bool splashed = false, bool charge = false, bool dock = false,
            bool naming = false, double lct = 59.2600000000011, double inc = 0.0490477880183808, double lan = 109.778811965175)
        {
            var text = File.ReadAllText(VesselFile).Replace("\r\n", "\n")
                .Replace("type = Plane\n", $"type = {type}\n")
                .Replace("sit = LANDED\n", $"sit = {situation}\n")
                .Replace("landed = True\n", $"landed = {landed}\n")
                .Replace("splashed = False\n", $"splashed = {splashed}\n")
                .Replace("lct = 59.2600000000011\n", $"lct = {lct.ToString("R", CultureInfo.InvariantCulture)}\n")
                .Replace("\tSMA = 300817.454735856\n", $"\tSMA = {sma.ToString("R", CultureInfo.InvariantCulture)}\n")
                .Replace("\tECC = 0.99479856841076\n", $"\tECC = {ecc.ToString("R", CultureInfo.InvariantCulture)}\n")
                .Replace("\tINC = 0.0490477880183808\n", $"\tINC = {inc.ToString("R", CultureInfo.InvariantCulture)}\n")
                .Replace("\tLAN = 109.778811965175\n", $"\tLAN = {lan.ToString("R", CultureInfo.InvariantCulture)}\n")
                .Replace("\tREF = 1\n", $"\tREF = 1\n\tIDENT = Squad/{body}\n");
            if (!charge)
                text = text.Replace("amount = 49.484804101665212\n", "amount = 0\n").Replace("amount = 0.03853171791437901\n", "amount = 0\n");
            if (dock)
                text = text.Replace("\tname = Mark1Cockpit\n", "\tname = Mark1Cockpit\n\tMODULE\n\t{\n\t\tname = ModuleDockingNode\n\t}\n");
            if (naming)
                text = text.Replace("\tname = Mark1Cockpit\n", "\tname = Mark1Cockpit\n\tVESSELNAMING\n\t{\n\t\tname = Tank for the tug\n\t\ttype = Debris\n\t\tpriority = 0\n\t}\n");
            return new Vessel(text);
        }

        /// <summary>
        /// A Kerbin orbit by its periapsis and apoapsis above the surface, in metres
        /// </summary>
        private static Vessel MakeOrbiting(double pe, double ap, string body = "Kerbin", double lct = 100, double inc = 0.05,
            double lan = 0, string type = "Debris")
        {
            double rp = 600000 + pe, ra = 600000 + ap;
            return MakeVessel(type, "ORBITING", body, (rp + ra) / 2, (ra - rp) / (ra + rp), lct: lct, inc: inc, lan: lan);
        }

        /// <summary>
        /// The example vessel keeping only its first parts
        /// </summary>
        private static Vessel WithParts(Vessel vessel, int count)
        {
            foreach (var key in vessel.Parts.GetAllKeys().Skip(count).ToList())
                vessel.Parts.Remove(key);
            return vessel;
        }

        [TestMethod]
        public void TestOrbitingDebrisKeptBySurfaceOnly()
        {
            var vessel = MakeOrbiting(78500, 80000);
            Assert.IsTrue(DekesslerCommand.IsDebris(vessel));
            Assert.IsFalse(DekesslerCommand.IsOnSurface(vessel));
            Assert.IsFalse(DekesslerCommand.IsComingDown(vessel));
            Assert.IsTrue(DekesslerCommand.IsSwept(vessel, DekesslerMode.All));
            Assert.IsFalse(DekesslerCommand.IsSwept(vessel, DekesslerMode.SurfaceOnly));

            var text = DekesslerCommand.Describe(vessel);
            StringAssert.Contains(text, "\"Aeris 3A\", ORBITING at Kerbin");
            StringAssert.Contains(text, "Pe 78.5 km");
            StringAssert.Contains(text, "Ap 80.0 km");
            StringAssert.EndsWith(text, "stays up until removed");
        }

        [TestMethod]
        public void TestSurfaceDebrisRemovedInBothModes()
        {
            var landed = MakeVessel("Debris", "LANDED", landed: true);
            var splashed = MakeVessel("Debris", "SPLASHED", splashed: true);
            var prelaunch = MakeVessel("debris", "PRELAUNCH");
            foreach (var vessel in new[] { landed, splashed, prelaunch })
            {
                Assert.IsTrue(DekesslerCommand.IsOnSurface(vessel));
                Assert.IsTrue(DekesslerCommand.IsSwept(vessel, DekesslerMode.All));
                Assert.IsTrue(DekesslerCommand.IsSwept(vessel, DekesslerMode.SurfaceOnly));
                StringAssert.EndsWith(DekesslerCommand.Describe(vessel), ", on the surface");
            }
        }

        [TestMethod]
        public void TestFallingDebrisKeptBySurfaceOnly()
        {
            foreach (var situation in new[] { "SUB_ORBITAL", "FLYING" })
            {
                var vessel = MakeVessel("Debris", situation, sma: 400000, ecc: 0.6);
                Assert.IsFalse(DekesslerCommand.IsSwept(vessel, DekesslerMode.SurfaceOnly));
                Assert.IsTrue(DekesslerCommand.IsSwept(vessel, DekesslerMode.All));
                Assert.IsTrue(DekesslerCommand.IsComingDown(vessel));
                var text = DekesslerCommand.Describe(vessel);
                StringAssert.Contains(text, ", Ap ");
                Assert.IsFalse(text.Contains(", Pe "));
                StringAssert.EndsWith(text, ", coming down");
            }
        }

        [TestMethod]
        public void TestOtherTypesNeverSwept()
        {
            var plane = MakeVessel("Plane", "LANDED", landed: true);
            var probe = MakeOrbiting(90000, 100000);
            probe.Fields.Update("type", "Probe");
            foreach (var vessel in new[] { plane, probe })
            {
                Assert.IsFalse(DekesslerCommand.IsDebris(vessel));
                Assert.IsFalse(DekesslerCommand.IsSwept(vessel, DekesslerMode.All));
                Assert.IsFalse(DekesslerCommand.IsSwept(vessel, DekesslerMode.SurfaceOnly));
            }
        }

        [TestMethod]
        public void TestDescribeOrbits()
        {
            StringAssert.EndsWith(DekesslerCommand.Describe(MakeOrbiting(50000, 120000)), "Pe inside the atmosphere");
            Assert.IsTrue(DekesslerCommand.IsComingDown(MakeOrbiting(50000, 120000)));
            StringAssert.EndsWith(DekesslerCommand.Describe(MakeOrbiting(-20000, 90000)), "Pe below the surface");

            var mun = MakeVessel("Debris", "ORBITING", "Mun", 200000 + 15000, 0);
            StringAssert.Contains(DekesslerCommand.Describe(mun), "Pe 15.0 km, Ap 15.0 km, stays up until removed");

            var modded = MakeOrbiting(78500, 80000, "Sarnus");
            Assert.AreEqual($"\"Aeris 3A\", ORBITING at Sarnus, {modded.Parts.Count()} part(s)", DekesslerCommand.Describe(modded));
            Assert.IsFalse(DekesslerCommand.IsComingDown(modded));

            var escaping = MakeVessel("Debris", "ESCAPING", sma: -2000000, ecc: 1.4);
            var text = DekesslerCommand.Describe(escaping);
            StringAssert.Contains(text, "Pe 200.0 km");
            Assert.IsFalse(text.Contains("Ap "));
            StringAssert.EndsWith(text, ", escaping");
        }

        [TestMethod]
        public void TestExemptFromMaxDebris()
        {
            Assert.IsNull(DekesslerCommand.ExemptReason(MakeVessel("Debris", "ORBITING")));
            Assert.AreEqual("stored charge", DekesslerCommand.ExemptReason(MakeVessel("Debris", "ORBITING", charge: true)));
            Assert.AreEqual("a docking port", DekesslerCommand.ExemptReason(MakeVessel("Debris", "ORBITING", dock: true)));
            Assert.AreEqual("Vessel Naming", DekesslerCommand.ExemptReason(MakeVessel("Debris", "ORBITING", naming: true)));
        }

        [TestMethod]
        public void TestMaxDebrisOrder()
        {
            var bigFalling = new KeyValuePair<Guid, Vessel>(Guid.NewGuid(), MakeVessel("Debris", "SUB_ORBITAL", sma: 400000, ecc: 0.6));
            var smallNew = new KeyValuePair<Guid, Vessel>(Guid.NewGuid(), WithParts(MakeOrbiting(90000, 100000, lct: 500), 1));
            var smallOld = new KeyValuePair<Guid, Vessel>(Guid.NewGuid(), WithParts(MakeOrbiting(90000, 100000, lct: 200), 1));
            var mid = new KeyValuePair<Guid, Vessel>(Guid.NewGuid(), WithParts(MakeOrbiting(90000, 100000, lct: 100), 3));

            var order = DekesslerCommand.CapOrder(new[] { mid, smallNew, bigFalling, smallOld }).Select(v => v.Key).ToArray();
            CollectionAssert.AreEqual(new[] { bigFalling.Key, smallOld.Key, smallNew.Key, mid.Key }, order);
        }

        [TestMethod]
        public void TestNearestStation()
        {
            var station = MakeOrbiting(98000, 101000, type: "Station");
            var stations = new[] { station };

            var gap = DekesslerCommand.NearestStation(MakeOrbiting(102000, 110000), stations);
            Assert.AreEqual(1000, gap.GapMetres, 1);
            Assert.AreEqual(0, gap.TiltDeg, 0.01);
            Assert.AreEqual(1.6, gap.MetresPerSecond.Value, 0.1, "about 1.6 m/s per km at 100 km");
            Assert.IsTrue(DekesslerCommand.IsNear(gap, 25));

            var tilted = DekesslerCommand.NearestStation(MakeOrbiting(98000, 101000, inc: 1.05), stations);
            Assert.AreEqual(1, tilted.TiltDeg, 0.01);
            Assert.AreEqual(39, tilted.MetresPerSecond.Value, 1, "about 39 m/s per degree");

            //The same inclination on another node is a different plane
            var otherPlane = DekesslerCommand.NearestStation(MakeOrbiting(98000, 101000, inc: 20, lan: 90), new[] { MakeOrbiting(98000, 101000, inc: 20, lan: 0, type: "Station") });
            Assert.AreEqual(28, otherPlane.TiltDeg, 0.5);
            Assert.IsFalse(DekesslerCommand.IsNear(otherPlane, 25));

            Assert.IsFalse(DekesslerCommand.IsNear(DekesslerCommand.NearestStation(MakeOrbiting(130000, 140000), stations), 25));
            Assert.IsNull(DekesslerCommand.NearestStation(MakeVessel("Debris", "ORBITING", "Mun", 215000, 0), stations), "no station around the Mun");
        }

        [TestMethod]
        public void TestNearRuleOrder()
        {
            var stations = new[] { MakeOrbiting(98000, 101000, type: "Station") };
            KeyValuePair<Guid, Vessel> Piece(Vessel v) => new KeyValuePair<Guid, Vessel>(Guid.NewGuid(), v);
            var falling = Piece(MakeVessel("Debris", "SUB_ORBITAL", sma: 400000, ecc: 0.6));
            var farHigh = Piece(WithParts(MakeOrbiting(900000, 950000), 4));
            var farTilted = Piece(WithParts(MakeOrbiting(98000, 101000, inc: 15), 1));
            var farLittle = Piece(WithParts(MakeOrbiting(130000, 135000), 1));
            var mun = Piece(WithParts(MakeVessel("Debris", "ORBITING", "Mun", 215000, 0), 6));
            var nearPanel = Piece(WithParts(MakeOrbiting(99000, 100000, lct: 300), 1));
            var nearBig = Piece(WithParts(MakeOrbiting(97000, 103000, lct: 100), 3));
            var nearOld = Piece(WithParts(MakeOrbiting(99000, 100000, lct: 200), 1));
            var all = new[] { nearBig, farLittle, nearPanel, mun, farTilted, falling, nearOld, farHigh };

            //Coming down; no station around the Mun; then the costliest to fetch (799 km above the station, then 15 degrees off its plane, then 29 km); then near: fewest parts, oldest
            var order = DekesslerCommand.CapOrder(all, stations, 25).Select(v => v.Key).ToArray();
            CollectionAssert.AreEqual(new[] { falling.Key, mun.Key, farHigh.Key, farTilted.Key, farLittle.Key, nearOld.Key, nearPanel.Key, nearBig.Key }, order);

            //Off (0): the fewest parts, then the oldest
            var off = DekesslerCommand.CapOrder(all, stations, 0).Select(v => v.Key).ToArray();
            Assert.AreEqual(falling.Key, off[0]);
            Assert.AreEqual(mun.Key, off.Last());
        }

        [TestMethod]
        public void TestKeepListAndCappedSweep()
        {
            var settings = GeneralSettings.SettingsStore;
            var data = Path.Combine(Path.GetTempPath(), "LMPTestData_" + Guid.NewGuid());
            ServerContext.DataDirectory = data;
            VesselStoreSystem.VesselsPath = Path.Combine(ServerContext.UniverseDirectory, "Vessels");
            Directory.CreateDirectory(VesselStoreSystem.VesselsPath);
            VesselStoreSystem.CurrentVessels.Clear();
            DekesslerCommand.ReloadKeepList();
            try
            {
                var landed = Guid.Parse("11110000-0000-0000-0000-000000000001");
                var small = Guid.Parse("22220000-0000-0000-0000-000000000002");
                var big = Guid.Parse("33330000-0000-0000-0000-000000000003");
                var charged = Guid.Parse("44440000-0000-0000-0000-000000000004");
                var tugPayload = Guid.Parse("55550000-0000-0000-0000-000000000005");
                var plane = Guid.Parse("66660000-0000-0000-0000-000000000006");
                VesselStoreSystem.CurrentVessels.TryAdd(landed, MakeVessel("Debris", "LANDED", landed: true));
                VesselStoreSystem.CurrentVessels.TryAdd(small, WithParts(MakeOrbiting(90000, 100000), 1));
                VesselStoreSystem.CurrentVessels.TryAdd(big, WithParts(MakeOrbiting(90000, 100000), 4));
                VesselStoreSystem.CurrentVessels.TryAdd(charged, MakeVessel("Debris", "ORBITING", charge: true));
                VesselStoreSystem.CurrentVessels.TryAdd(tugPayload, WithParts(MakeOrbiting(90000, 100000), 1));
                VesselStoreSystem.CurrentVessels.TryAdd(plane, MakeVessel("Plane", "LANDED", landed: true));

                var command = new DekesslerCommand();
                Assert.IsTrue(command.Execute("keep 5555"));
                Assert.IsFalse(command.Execute("keep 6666"), "a plane cannot be kept");
                Assert.IsFalse(command.Execute("5555"), "a kept piece is not removed by its id");
                StringAssert.Contains(File.ReadAllText(Path.Combine(ServerContext.UniverseDirectory, "DekesslerKeep.txt")), tugPayload.ToString());
                DekesslerCommand.ReloadKeepList();
                Assert.IsTrue(DekesslerCommand.KeptIds(false).Contains(tugPayload), "the keep list is read back from its file");

                settings.DekesslerMode = DekesslerMode.SurfaceOnly;
                settings.MaxDebris = 2;
                Assert.IsTrue(command.Execute(""));
                //In space: small, big, charged (exempt), tugPayload (kept) = 4, over 2 by 2: small then big go; landed goes as on the surface
                CollectionAssert.AreEquivalent(new[] { charged, tugPayload, plane }, VesselStoreSystem.CurrentVessels.Keys.ToArray());

                Assert.IsTrue(command.Execute("unkeep 5555"));
                Assert.IsFalse(DekesslerCommand.KeptIds(false).Contains(tugPayload));
                settings.MaxDebris = 1;
                Assert.IsTrue(command.Execute(""));
                CollectionAssert.AreEquivalent(new[] { charged, plane }, VesselStoreSystem.CurrentVessels.Keys.ToArray());
            }
            finally
            {
                settings.DekesslerMode = DekesslerMode.All;
                settings.MaxDebris = 0;
                VesselStoreSystem.CurrentVessels.Clear();
                DekesslerCommand.ReloadKeepList();
                if (Directory.Exists(data)) Directory.Delete(data, true);
            }
        }
    }
}
//=====================================================================================\
// Fork Change Notes (oldest first; add new entries at the end)
//   Fork: mrchriswanderson/LunaMultiplayer, from LunaMultiplayer/LunaMultiplayer
//   master 8550d29a. Each change is marked in the code with a "FORK: lmp-csNN (n)"
//   comment; what it does, why, and how it was tested are here. Each change set's
//   full write-up is in CustomCodeDoc/change-sets/lmp-csNN-<slug>.md.
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-04 - lmp-cs09: /dekessler can keep the debris that is still in space. The
//              full entry is at the end of Server/Command/Command/DekesslerCommand.cs.
//              This file's part:
//   Write-up: CustomCodeDoc/change-sets/lmp-cs09-dekessler-surface.md
//   A new file: tests of IsDebris, IsOnSurface, IsSwept, IsComingDown, Describe (in
//   orbit, the atmosphere, below the surface, the Mun, a body from a mod, escaping,
//   falling, on the surface), ExemptReason (charge, docking port, Vessel Naming),
//   CapOrder (coming down, then fewest parts, then oldest; with DebrisNearKm, far
//   pieces by their cost to fetch, then near ones), NearestStation (gap, the angle
//   between planes, m/s), and the keep list with a sweep under MaxDebris, from the
//   example vessel XmlExampleFiles/Vessel.txt with its lines replaced. The last test
//   sets the shared settings and vessel store and puts them back.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
