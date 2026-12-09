using LmpClient.Extensions;
using LmpClient.Systems.SettingsSys;
using LmpClient.Systems.VesselPositionSys;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace LmpClient.Diagnostics
{
    // FORK: R4-41 (r4) -- a physics trace for a craft thrown off the ground at an EVA boarding (r3: a landed Mk1 pod
    // reached 281 m/s in one frame when its kerbal boarded; the logs could not say what moved it)
    /// <summary>
    /// Keeps the last <see cref="BufferFrames"/> physics frames of the active vessel and of every loaded vessel within
    /// <see cref="RangeM"/> of it, and writes them to KSP.log ("[LMP][PhysTrace]") when something worth explaining
    /// happens: a kerbal goes on EVA or boards, the active vessel changes, or a vessel jumps (its surface speed rises by
    /// <see cref="JumpMs"/> or more in one frame, or it pulls more than <see cref="JumpG"/> g, starting from rest or from
    /// the ground). After such a moment every frame is written for <see cref="FollowFrames"/> more frames.
    ///
    /// One line per vessel per frame: physics frame, game time, vessel, packed/landed/situation, immortal, whether LMP
    /// holds a position interpolation for it (posq: it would move it), height and position, surface and vertical
    /// speed, g, the root part's rigidbody speed and kinematic flag, its ground contacts, whether its collision
    /// enhancer and PQS collider run, the part count, and Krakensbane's frame velocity.
    ///
    /// Gated on <see cref="SettingStructure.PhysicsTraceEnabled"/> (default on in r4 test builds). Never throws into
    /// the physics loop: an error disables the trace for the session with one warning.
    /// </summary>
    public static class PhysicsJumpTrace
    {
        private const int BufferFrames = 25;
        private const int FollowFrames = 100;
        private const int MaxVessels = 6;
        private const double RangeM = 300;
        private const double JumpMs = 30;
        private const double JumpG = 20;
        private const double RestMs = 5;

        private struct Sample
        {
            public long Frame;
            public double Ut;
            public double Srf;
            public double G;
            public bool LandedOrSlow;
            public string Line;
        }

        private static readonly Dictionary<Guid, Queue<Sample>> Buffers = new Dictionary<Guid, Queue<Sample>>();
        private static readonly Dictionary<Guid, Sample> Last = new Dictionary<Guid, Sample>();
        private static readonly List<Vessel> InRange = new List<Vessel>();
        private static readonly HashSet<Guid> Seen = new HashSet<Guid>();
        private static readonly StringBuilder Sb = new StringBuilder(256);
        private static long _frame;
        private static int _followLeft;
        private static bool _started;
        private static bool _broken;

        private static bool Enabled
        {
            get
            {
                if (_broken) return false;
                try { return SettingsSystem.CurrentSettings.PhysicsTraceEnabled; }
                catch { return false; }
            }
        }

        public static void Start()
        {
            if (_started) return;
            _started = true;
            Buffers.Clear();
            Last.Clear();
            _followLeft = 0;
            TimingManager.FixedUpdateAdd(TimingManager.TimingStage.Earlyish, Sample_FixedUpdate);
            GameEvents.onCrewOnEva.Add(Hook.Eva);
            GameEvents.onCrewBoardVessel.Add(Hook.Board);
            GameEvents.onVesselSwitching.Add(Hook.Switching);
        }

        public static void Stop()
        {
            if (!_started) return;
            _started = false;
            TimingManager.FixedUpdateRemove(TimingManager.TimingStage.Earlyish, Sample_FixedUpdate);
            GameEvents.onCrewOnEva.Remove(Hook.Eva);
            GameEvents.onCrewBoardVessel.Remove(Hook.Board);
            GameEvents.onVesselSwitching.Remove(Hook.Switching);
            Buffers.Clear();
            Last.Clear();
        }

        /// <summary>Writes the buffered frames and follows the next ones, with why. Also called from other systems
        /// (an immortal change of a loaded vessel near the active one).</summary>
        public static void Mark(string why)
        {
            if (!_started || !Enabled) return;
            try
            {
                LunaLog.Log($"[LMP][PhysTrace] MARK frame={_frame} ut={Planetarium.GetUniversalTime():F2} {why}");
                if (_followLeft == 0) DumpBuffers();
                _followLeft = FollowFrames;
            }
            catch (Exception e) { Break(e); }
        }

        // FORK: R4-41 (r4) -- KSP's EventData.Add reads the handler's Target, which a static method lacks (a
        //   NullReferenceException at Start): the game-event handlers are instance methods of one Hooks object
        private sealed class Hooks
        {
            public void Eva(GameEvents.FromToAction<Part, Part> data) => OnCrewOnEva(data);
            public void Board(GameEvents.FromToAction<Part, Part> data) => OnCrewBoard(data);
            public void Switching(Vessel from, Vessel to) => OnVesselSwitching(from, to);
        }

        private static readonly Hooks Hook = new Hooks();

        private static void OnCrewOnEva(GameEvents.FromToAction<Part, Part> data) =>
            Mark($"EVA: {Name(data.to?.vessel)} out of {Name(data.from?.vessel)}");

        private static void OnCrewBoard(GameEvents.FromToAction<Part, Part> data) =>
            Mark($"BOARD: {Name(data.from?.vessel)} into {Name(data.to?.vessel)} (part {data.to?.partInfo?.name})");

        private static void OnVesselSwitching(Vessel from, Vessel to) =>
            Mark($"SWITCH: {Name(from)} -> {Name(to)}");

        private static void Sample_FixedUpdate()
        {
            if (!Enabled || HighLogic.LoadedScene != GameScenes.FLIGHT || !FlightGlobals.ready) return;
            try
            {
                _frame++;
                var active = FlightGlobals.ActiveVessel;
                if (active == null) return;

                InRange.Clear();
                InRange.Add(active);
                var activePos = active.GetWorldPos3D();
                var loaded = FlightGlobals.VesselsLoaded;
                for (var i = 0; i < loaded.Count && InRange.Count < MaxVessels; i++)
                {
                    var v = loaded[i];
                    if (v == null || v == active || v.state == Vessel.State.DEAD) continue;
                    if ((v.GetWorldPos3D() - activePos).sqrMagnitude <= RangeM * RangeM) InRange.Add(v);
                }

                string jump = null;
                Seen.Clear();
                for (var i = 0; i < InRange.Count; i++)
                {
                    var v = InRange[i];
                    Seen.Add(v.id);
                    var s = Take(v);
                    if (Last.TryGetValue(v.id, out var before) && before.Frame == _frame - 1 && before.LandedOrSlow &&
                        (s.Srf - before.Srf >= JumpMs || s.G >= JumpG))
                        jump = $"JUMP: {Name(v)} srf {before.Srf:F1} -> {s.Srf:F1} m/s, {s.G:F1} g";
                    Last[v.id] = s;

                    if (!Buffers.TryGetValue(v.id, out var buffer)) Buffers[v.id] = buffer = new Queue<Sample>(BufferFrames + 1);
                    buffer.Enqueue(s);
                    while (buffer.Count > BufferFrames) buffer.Dequeue();

                    if (_followLeft > 0) LunaLog.Log(s.Line);
                }

                //Forget vessels out of range (their buffers would show stale frames at the next dump)
                if (Buffers.Count > Seen.Count)
                {
                    var gone = new List<Guid>();
                    foreach (var id in Buffers.Keys) if (!Seen.Contains(id)) gone.Add(id);
                    foreach (var id in gone) { Buffers.Remove(id); Last.Remove(id); }
                }

                if (jump != null) Mark(jump);
                else if (_followLeft > 0) _followLeft--;
            }
            catch (Exception e) { Break(e); }
        }

        private static Sample Take(Vessel v)
        {
            var root = v.rootPart;
            var rb = root != null ? root.rb : null;
            var ce = root != null ? root.GetComponent<CollisionEnhancer>() : null;
            var pqs = root != null ? root.GetComponent<PQS_PartCollider>() : null;
            var srf = v.srfSpeed;
            var g = v.geeForce;

            Sb.Length = 0;
            Sb.Append("[LMP][PhysTrace] f=").Append(_frame)
              .Append(" ut=").Append(Planetarium.GetUniversalTime().ToString("F2", CultureInfo.InvariantCulture))
              .Append(" v=").Append(v.id.ToString().Substring(0, 8)).Append(v == FlightGlobals.ActiveVessel ? "*" : "")
              .Append(" '").Append(v.vesselName).Append("'")
              .Append(" packed=").Append(v.packed ? 1 : 0)
              .Append(" landed=").Append(v.Landed ? 1 : 0)
              .Append(" sit=").Append(v.situation)
              .Append(" imm=").Append(v.IsImmortal() ? 1 : 0)
              .Append(" posq=").Append(VesselPositionSystem.CurrentVesselUpdate.ContainsKey(v.id) ? 1 : 0)
              .Append(" hgt=").Append(F(v.heightFromTerrain, 2))
              .Append(" alt=").Append(F(v.altitude, 2))
              .Append(" lat=").Append(F(v.latitude, 6))
              .Append(" lon=").Append(F(v.longitude, 6))
              .Append(" srf=").Append(F(srf, 2))
              .Append(" vs=").Append(F(v.verticalSpeed, 2))
              .Append(" g=").Append(F(g, 2))
              .Append(" rbv=").Append(rb != null ? F(rb.velocity.magnitude, 2) : "-")
              .Append(" kin=").Append(rb != null ? (rb.isKinematic ? "1" : "0") : "-")
              .Append(" contacts=").Append(root != null && root.currentCollisions != null ? root.currentCollisions.Count.ToString(CultureInfo.InvariantCulture) : "-")
              .Append(" ce=").Append(ce != null ? (ce.enabled ? "1" : "0") : "-")
              .Append(" pqs=").Append(pqs != null ? (pqs.enabled ? "1" : "0") : "-")
              .Append(" parts=").Append(v.parts != null ? v.parts.Count : 0)
              .Append(" kb=").Append(F(Krakensbane.GetFrameVelocity().magnitude, 2));

            return new Sample
            {
                Frame = _frame,
                Ut = Planetarium.GetUniversalTime(),
                Srf = srf,
                G = g,
                LandedOrSlow = v.LandedOrSplashed || srf < RestMs,
                Line = Sb.ToString()
            };
        }

        private static void DumpBuffers()
        {
            foreach (var buffer in Buffers.Values)
                foreach (var s in buffer)
                    LunaLog.Log(s.Line + " (before)");
        }

        private static string F(double value, int decimals) => value.ToString("F" + decimals, CultureInfo.InvariantCulture);

        private static string Name(Vessel v) => v == null ? "(none)" : $"'{v.vesselName}' {v.id.ToString().Substring(0, 8)}";

        private static void Break(Exception e)
        {
            _broken = true;
            LunaLog.LogWarning($"[LMP][PhysTrace] disabled for this session after an error: {e.Message}");
        }
    }
}
