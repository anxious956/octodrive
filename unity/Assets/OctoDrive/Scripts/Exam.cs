using System;
using System.Collections.Generic;
using UnityEngine;

namespace OctoDrive
{
    /// <summary>The driving exam: fifteen short drives ("stations") in the city, each past one thing a driver has
    /// to get right, marked the way an examiner marks: ten points a station, less for each fault, and some
    /// faults (a crash, a red light, someone on a crossing not given way to) fail the exam outright. Whoever
    /// drives takes the same exam: the autopilot, a trained model with its safety driver, later a person at the
    /// keyboard. Every station starts from standing, as a driving test does (but for the ambulance one, the
    /// car ahead braking and the lights going yellow, where the car is already on its way). Nothing here draws anything. The host makes a fresh city for each
    /// station (seed from Seed; the next seed up if Begin says that city has not got what the station needs),
    /// calls Begin, then steps the simulation until Over (the exam marks every step by itself); End when all
    /// is done.</summary>
    public class Exam
    {
        public class Fault { public int station; public string what; public float points; public bool grave; public float t; }
        public class Result
        {
            public string name; public float points; public bool finished, grave; public float seconds;
            /// <summary>Who drove it (set by the host), and for a trained model: whether the station is one it was
            /// never taught (the autopilot drives those for it), and the share of the time it had the wheel.</summary>
            public string driver = ""; public bool untaught, helped; public float share = 1f;
        }
        /// <summary>The stations a model of the first generation is not taught: DUR sign, roundabout, ambulance, and
        /// stopping when told to (it is not given the word).</summary>
        static readonly int[] UNTAUGHT = { 3, 4, 6, 14 };
        /// <summary>The driver at the wheel is a model that is given the word to stop: that station is its own.</summary>
        bool stopTaught, signsTaught, roundTaught;
        bool NotTaught(int station) => Array.IndexOf(UNTAUGHT, station) >= 0 && !(station == 14 && stopTaught) && !(station == 3 && signsTaught) && !(station == 4 && roundTaught);

        public const int STATIONS = 15;
        public static readonly string[] Names =
        {
            "Red light", "Zebra crossing", "School zone", "DUR sign", "Roundabout", "Roadworks",
            "Ambulance behind", "Bus at its stop", "Dog runs out, in rain", "Left turn at the lights", "Right turn, people crossing", "At night",
            "The car ahead brakes hard", "Lights go yellow, too late to stop", "Emergency stop",
        };
        /// <summary>What the driver is told at the start of each station.</summary>
        public static readonly string[] Tasks =
        {
            "Straight on at the lights ahead.",
            "Straight on. There is a zebra crossing on this street.",
            "Straight on, past the school, as far as the roundabout.",
            "Straight on over the main road ahead.",
            "At the roundabout take the third exit, to the left.",
            "Straight on. The lane ahead is closed.",
            "Straight on. Mind what comes up behind.",
            "Straight on, past the bus at its stop.",
            "Straight on.",
            "Turn left at the lights.",
            "Turn right at the lights.",
            "Straight on for two junctions.",
            "Straight on, behind the car ahead. You are already moving.",
            "Straight on at the lights ahead. You are already moving.",
            "Straight on. When STOP comes up, stop as fast as you safely can. You are already moving.",
        };
        /// <summary>The most seconds allowed for each station.</summary>
        static readonly float[] LIMIT = { 90, 90, 90, 150, 120, 100, 45, 100, 70, 120, 120, 130, 60, 90, 60 };

        /// <summary>The city for a station: each form of the exam (0, 1, 2 ...) has other traffic and other people in it.</summary>
        public static uint Seed(int station, int form = 0) => (uint)(7001 + station * 37 + form * 1009);

        public readonly List<Fault> faults = new List<Fault>();
        public readonly Result[] results = new Result[STATIONS];
        public int station = -1;
        /// <summary>For the host: the station is driven at night, in rain.</summary>
        public bool night, rain;
        /// <summary>For the host: what the examiner says just now, to be shown large (null: nothing).</summary>
        public string say;
        public bool Over => over;
        public float Seconds => s == null ? 0f : s.time - t0;
        /// <summary>Points left at this station so far.</summary>
        public float Points => grave ? 0f : Mathf.Max(0f, 10f - lost);

        Simulation s; bool over, grave, calm; float t0, lost, overT, wrongT, brakeT = -9f, kerbT = -9f; int overMarks, brakeMarks;
        float islandTurn, islandX, islandZ; bool islandIn;
        struct Cut { public float v, side, inPath, markedAt; public bool seen, byEgo, away; }
        readonly Dictionary<Npc, Cut> cuts = new Dictionary<Npc, Cut>();
        int c0, tch0, red0, dur0, pri0, rr0, ev0, tk0, durOver0, slowMarks; float bump0, slowT, graveOverT, mt0, gt0, own0;
        Axis axis0; int dir0, turn, turnAt, nextRoad, nextDir;
        Func<bool> done; Action<float> tick;
        readonly HashSet<Walkers.Walker> closeTo = new HashSet<Walkers.Walker>();

        // ---- the stations ----

        /// <summary>Sets the station up in a fresh city. False: this city has not got what it needs (try the next seed).</summary>
        public bool Begin(Simulation sim, int st)
        {
            s = sim; station = st; End();
            over = grave = false; night = rain = false; calm = true; lost = 0f; overT = wrongT = 0f; overMarks = brakeMarks = 0;
            islandTurn = 0f; islandIn = false; say = null; cuts.Clear();
            slowT = graveOverT = 0f; slowMarks = 0;
            tick = null; done = null; turn = 0; closeTo.Clear();
            faults.RemoveAll(f => f.station == st); results[st] = null; // (a station begun again: for another driver)
            for (int k = 0; k < 60 * 20; k++) s.Step(1f / 60f); // the traffic settled in
            if (!Stage(st)) { End(); return false; }
            s.SetSight(night, rain);
            if (turn != 0) { turnAt = s.plan.at; nextRoad = s.plan.next.road; nextDir = s.plan.next.dir; }
            c0 = s.crashes; tch0 = s.touches; red0 = s.redRuns; dur0 = s.durRuns; pri0 = s.priorityRuns; rr0 = s.roundRuns; ev0 = s.evNoYield; tk0 = s.takeovers;
            bump0 = s.lastBump; t0 = s.time; brakeT = kerbT = -9f;
            stopTaught = s.modelStops; signsTaught = s.modelSigns; roundTaught = s.modelRound; durOver0 = s.durOver; mt0 = s.modelTime; gt0 = s.guardTime; own0 = s.ownTime;
            results[st] = new Result { name = Names[st] };
            s.afterStep = dt => After(dt);
            return true;
        }

        /// <summary>Puts back what the stations switch on in the simulation (sirens always on, for one).</summary>
        public void End() { Signals.GreenFor = null; Signals.Shift = 0f; Traffic.SirenAlways = false; say = null; if (s != null) s.stopNow = false; }

        /// <summary>The exam broken off (X in the middle of a station): that station stands as not finished, no
        /// points, and the drive goes on unmarked.</summary>
        public void Stop()
        {
            if (s != null) s.afterStep = null;
            if (!over && station >= 0 && results[station] != null)
            {
                var r = results[station]; r.finished = false; r.grave = grave; r.seconds = Seconds; r.points = 0f;
                over = true;
            }
            End();
        }

        bool Stage(int st)
        {
            switch (st)
            {
                case 0: // Up to lights that have just gone yellow: red by the time the car is there.
                    if (!Open(Axis.NS, 2, 1, World.RoadPos(2) - 58f, 90f)) return false;
                    WaitPhase(2, 2, Axis.NS, 10.3f, 11.3f);
                    Start(Axis.NS, 2, 1, 1, World.RoadPos(2) - 58f, 0f);
                    done = () => Past(World.RoadPos(2) + World.HALF + 18f);
                    return true;
                case 1: return Open(Axis.NS, 1, -1, World.RoadPos(3) + 30f, 90f) && Zebra(Axis.NS, 1, -1, 2, World.RoadPos(3) + 30f, World.ZebraPos(2) - 13f, 40f);
                case 2: // Over the main-road junction (3,4) and down the school's street to the roundabout: 30.
                    if (!Open(Axis.NS, 3, -1, World.RoadPos(4) + 45f, 110f)) return false;
                    Start(Axis.NS, 3, -1, 1, World.RoadPos(4) + 45f, 0f);
                    done = () => Past(World.RoadPos(3) + World.STOP_DIST + 10f);
                    return true;
                case 3: // The side road at (1,3): a DUR, then over the main road.
                    {
                        int lane = 1;
                        foreach (var b in s.traffic.blockers) if (b.axis == Axis.EW && b.road == 3 && b.dir == 1 && b.lane == 1 && World.RoadPos(1) - b.s > 0f && World.RoadPos(1) - b.s < 70f) lane = 0;
                        Start(Axis.EW, 3, 1, lane, World.RoadPos(1) - 50f, 0f);
                        done = () => Past(World.RoadPos(1) + World.HALF + 18f);
                        return true;
                    }
                case 4:
                    if (!Open(Axis.NS, Round.I, 1, World.RoadPos(Round.J) - 55f, 60f)) return false;
                    Start(Axis.NS, Round.I, 1, 1, World.RoadPos(Round.J) - 55f, 0f);
                    Autopilot.PlanTurn(s.plan, s.route, Round.J, turn = -1);
                    done = () => Turned(Round.I, Round.J, 26f);
                    return true;
                case 5: // Roadworks or a van parked in the lane, 30 to 40 m ahead: round it.
                    foreach (var b in s.traffic.blockers)
                    {
                        if (b.road < 1 || b.road > World.N_ROADS - 2) continue;
                        int k = Mathf.RoundToInt((b.s - b.dir * 43f) / World.PITCH);
                        float from = (b.s - World.RoadPos(k)) * b.dir;
                        if (k < 0 || k > World.N_ROADS - 1 || from < 46f || from > 56f) continue;
                        if (Round.At(b.axis == Axis.NS ? b.road : k, b.axis == Axis.NS ? k : b.road)) continue;
                        Start(b.axis, b.road, b.dir, b.lane, World.RoadPos(k) + b.dir * (World.WALK + World.WALK_W / 2f + World.CAR_HALF_L + 1f), 0f);
                        // (Over when its tail is past the thing, or at the next junction's line if that comes first.)
                        float end = World.RoadPos(k) + b.dir * Mathf.Min(from + b.halfL + 5f + World.CAR_HALF_L, World.PITCH - World.STOP_DIST - 2f);
                        done = () => Past(end);
                        return true;
                    }
                    return false;
                case 6: // Mid-block in the inner lane, an ambulance on a call just out of the junction behind.
                    {
                        var amb = s.traffic.npcs.Find(n => n.Ems && n.ev == 1);
                        if (amb == null) return false;
                        Traffic.SirenAlways = true;
                        float a0 = World.RoadPos(1) + World.HALF + 36f;
                        if (!Open(Axis.EW, 2, 1, a0 - 40f, 90f)) return false;
                        Start(Axis.EW, 2, 1, 0, a0, 7f);
                        foreach (var n in s.traffic.npcs) if (n != amb && n.axis == Axis.EW && n.road == 2 && n.dir == 1 && Mathf.Abs(n.s - a0) < 25f) { n.s = a0 + 60f; n.Place(); }
                        amb.axis = Axis.EW; amb.road = 2; amb.dir = 1; amb.lane = 0; amb.laneT = 1f; amb.turning = false; amb.turn = 0; amb.plannedFor = -1; amb.s = a0 - 34f; amb.v = 13f; amb.Place();
                        // (Over once it has gone by or turned off; or after 30 s out of its way, when other traffic holds it.)
                        done = () => amb.axis == Axis.EW && amb.road == 2 && amb.s - s.route.Along(s.ego.x, s.ego.z) > 8f || amb.axis != Axis.EW || amb.road != 2 || Seconds > 30f;
                        // (In its lane right in front of it, out of the junctions, no red ahead to wait at: five seconds
                        // of that is not making way, whoever drives and however fast. The simulation's own count
                        // only saw a car slow enough to slow the ambulance down.)
                        float inWay = 0f;
                        tick = dt =>
                        {
                            float x = s.ego.x, behind = x - amb.s - amb.halfL - s.egoHalfL;
                            bool box = false;
                            for (int k = 0; k < World.N_ROADS; k++) if (Mathf.Abs(x - World.RoadPos(k)) < World.HALF + 4f) box = true;
                            var st = s.route.NextStop(x, -1f);
                            bool red = st.cross >= 0 && st.dist < 40f && s.route.LightAt(st.cross, s.time) != Light.Green;
                            // (Nor while boxed in: a car close ahead in its lane and no room to move over. Form 11: in a queue
                            // setting off at a green behind a car turning left, riders alongside in the kerb lane.)
                            bool lead = false;
                            foreach (var n in s.traffic.everything)
                            {
                                float g = n.x - x - n.halfL - s.egoHalfL;
                                if (n != amb && Mathf.Abs(n.z - s.ego.z) < 1.6f && g > 0f && g < Mathf.Max(10f, 2f * s.ego.v)) lead = true;
                            }
                            bool boxed = lead && !s.OtherLaneFree();
                            bool mine = s.route.axis == Axis.EW && s.route.dir == 1 && amb.axis == Axis.EW && amb.road == 2 && !amb.turning && amb.siren
                                     && behind > 0f && behind < 20f && Mathf.Abs(s.ego.z - amb.z) < 1.6f && !s.route.Changing && !box && !red && !boxed;
                            inWay = mine ? inWay + dt : Mathf.Max(0f, inWay - dt);
                            if (inWay > 5f) Grave("did not make way for the ambulance");
                        };
                        calm = false;
                        return true;
                    }
                case 7: // A bus standing at its stop; someone off it steps out in front of it without looking.
                    {
                        int si = -1;
                        for (int i = 0; i < s.traffic.busStops.Count && si < 0; i++) { var c = s.traffic.busStops[i]; if (c.s > 120f && c.s < World.CITY - 120f) si = i; }
                        var bus = s.traffic.npcs.Find(n => n.Bus);
                        if (si < 0 || bus == null) return false;
                        var stop = s.traffic.busStops[si];
                        foreach (var n in s.traffic.npcs) if (n != bus && n.axis == stop.axis && n.road == stop.road && Mathf.Abs(n.s - stop.s) < 120f) { n.s = stop.s + 200f * (n.s > stop.s ? 1 : -1); n.Place(); }
                        bus.axis = stop.axis; bus.road = stop.road; bus.dir = stop.dir; bus.lane = 1; bus.laneT = 1f; bus.s = stop.s; bus.v = 0f; bus.dwell = 30f; bus.served = si; bus.still = true; bus.Place();
                        Start(stop.axis, stop.road, stop.dir, 0, stop.s - stop.dir * 60f, 0f);
                        bool out_ = false;
                        tick = dt =>
                        {
                            float gap = (stop.s + stop.dir * bus.halfL - s.route.Along(s.ego.x, s.ego.z)) * stop.dir - World.CAR_HALF_L;
                            if (!out_ && gap < 12f) { s.people.Release(si, false, 0f); out_ = true; }
                        };
                        done = () => Past(stop.s + stop.dir * 24f);
                        calm = false;
                        return true;
                    }
                case 8: // A street dog runs out 20 m ahead, on a wet road.
                    {
                        rain = true;
                        var w = s.people.crossers.Find(x => x.animal == 1 && x.road > 0 && x.road < World.N_ROADS - 1);
                        if (w == null) return false;
                        foreach (var n in s.traffic.npcs) if (n.axis == w.axis && n.road == w.road && Mathf.Abs(n.s - w.zp) < 150f) { n.s = w.zp + 250f * (n.s > w.zp ? 1 : -1); n.Place(); }
                        foreach (var n in s.traffic.blockers) if (n.axis == w.axis && n.road == w.road && Mathf.Abs(n.s - w.zp) < 150f) { n.s = w.zp + 250f; n.Place(); }
                        float across0 = w.axis == Axis.NS ? w.ax : w.az; int dir = across0 < World.RoadPos(w.road) ? 1 : -1;
                        Start(w.axis, w.road, dir, 1, w.zp - dir * 100f, 0f);
                        w.state = 0; w.timer = -999f; w.wait = 1e9f; w.active = true;
                        Signals.GreenFor = w.axis; // a clear run up to it
                        foreach (var o in s.people.all) if (o != w && o.axis == w.axis && o.road == w.road && o.crosser) { o.state = 0; o.timer = -999f; o.wait = 1e9f; }
                        bool out_ = false;
                        tick = dt =>
                        {
                            if (out_) return;
                            w.state = 0; w.timer = -999f;
                            // (2.5 s ahead, 20 m at the least: at 20 m flat, a driver at the limit on the wet road
                            // who takes a second to brake could not stop, and failed the exam for it.)
                            if ((w.zp - s.route.Along(s.ego.x, s.ego.z)) * dir - World.CAR_HALF_L < Mathf.Max(20f, 2.5f * s.ego.v)) { w.state = 1; w.timer = 0f; out_ = true; }
                        };
                        done = () => Past(w.zp + dir * 15f);
                        calm = false;
                        return true;
                    }
                case 9: // There as the lights go green, the cars coming the other way with them: left across them.
                    if (!Open(Axis.EW, 2, 1, World.RoadPos(2) - 55f, 60f) || !Open(Axis.NS, 2, 1, World.RoadPos(2), 40f)) return false;
                    WaitPhase(2, 2, Axis.EW, 21.5f, 22.5f);
                    Start(Axis.EW, 2, 1, 0, World.RoadPos(2) - 55f, 0f);
                    Autopilot.PlanTurn(s.plan, s.route, 2, turn = -1);
                    done = () => Turned(2, 2, 26f);
                    return true;
                case 10: // The same, to the right: the people over the road it turns into walk on the same green.
                    if (!Open(Axis.NS, 4, 1, World.RoadPos(1) - 55f, 60f)) return false;
                    WaitPhase(4, 1, Axis.NS, 21.5f, 22.5f);
                    Start(Axis.NS, 4, 1, 1, World.RoadPos(1) - 55f, 0f);
                    Autopilot.PlanTurn(s.plan, s.route, 1, turn = 1);
                    {
                        // And someone who steps off the kerb there once the car has begun its turn (past where a driver
                        // who looks only before he turns has looked: the autopilot itself drove into them at 2 m/s).
                        var to = s.plan.next; float zp = s.plan.exitZp; var end = s.plan.p2;
                        var w = s.people.crossers.Find(x => x.animal == 0 && x.busStop < 0 && !x.child && x.axis == to.axis && x.road == to.road && Mathf.Abs(x.zp - zp) < 1.2f);
                        if (w == null) return false;
                        bool stepped = false;
                        tick = dt =>
                        {
                            if (stepped) return;
                            if (w.state == 0 || w.state == 2) w.timer = 0f; // (waits for the car's turn, not for the lights)
                            if (!s.plan.active || w.OnCrossing) return;
                            bool nearA = (new Vector2(w.ax, w.az) - end).sqrMagnitude < (new Vector2(w.bx, w.bz) - end).sqrMagnitude;
                            w.state = nearA ? 1 : 3; w.timer = 0f; w.carWait = 0f; stepped = true;
                        };
                    }
                    done = () => Turned(4, 1, 26f);
                    return true;
                case 11: // Lights, a zebra with someone on it, a junction on the main road; in the dark.
                    night = true;
                    WaitPhase(1, 1, Axis.EW, 22f, 23f);
                    return Open(Axis.EW, 1, 1, World.RoadPos(1) - 45f, 150f) && Zebra(Axis.EW, 1, 1, 1, World.RoadPos(1) - 45f, World.RoadPos(2) + World.HALF + 18f, 36f);
                case 12: // Behind a car at 40 km/h, 13 m off its bumper; it brakes as hard as it can, stands 3 s, goes on.
                    {
                        float a0 = World.RoadPos(1) + World.HALF + 6f;
                        var lead = s.traffic.npcs.Find(n => n.kind == Npc.CAR && !n.still && !n.turning);
                        if (lead == null || !Open(Axis.EW, 2, 1, a0 - 20f, 80f)) return false;
                        foreach (var n in s.traffic.npcs) if (n != lead && !n.still && n.axis == Axis.EW && n.road == 2 && Mathf.Abs(n.s - a0 - 20f) < 90f) { n.s = a0 + 20f + 200f * (n.s > a0 + 20f ? 1 : -1); n.Place(); }
                        Signals.GreenFor = Axis.EW; // nothing but the car ahead to stop for
                        Start(Axis.EW, 2, 1, 1, a0, 11f);
                        lead.axis = Axis.EW; lead.road = 2; lead.dir = 1; lead.lane = 1; lead.laneFrom = -1; lead.laneT = 1f; lead.turning = false; lead.turn = 0; lead.plannedFor = -1;
                        lead.goAt = -1; lead.mergeWait = false; lead.s = a0 + 18f; lead.v = 11f; lead.Place();
                        float lv = 11f, stoodAt = -1f, goneAt = -1f, least = 99f; bool marked = false;
                        tick = dt =>
                        {
                            if (goneAt >= 0f) return;
                            if (Seconds < 1f) { lead.v = 11f; return; }
                            lv = Mathf.Max(0f, lv - 7f * dt); lead.v = lv; lead.braking = true;
                            if (lv <= 0f && stoodAt < 0f) stoodAt = Seconds;
                            if (stoodAt >= 0f && Seconds - stoodAt > 3f) goneAt = Seconds;
                            // (How near the car comes to its bumper, in its lane behind it.)
                            if (s.route.axis == Axis.EW && Mathf.Abs(s.ego.z - lead.z) < 1.6f) least = Mathf.Min(least, lead.x - lead.halfL - s.ego.x - s.egoHalfL);
                            if (!marked && stoodAt >= 0f && Mathf.Abs(s.ego.v) < 0.3f && least < 0.8f) { marked = true; Mark(2f, $"stopped {Mathf.Max(0f, least):0.0} m from the car ahead"); }
                        };
                        // (Over once it has gone and the car is on its way again: one that stays standing has not finished.)
                        done = () => goneAt >= 0f && Seconds - goneAt > 2f && s.ego.v > 3f;
                        calm = false;
                        return true;
                    }
                case 13: // The lights go yellow when only braking at 6 m/s² would stop the car at the line: on through.
                    {
                        // (Up to junction (2,3): no zebra on the way to it, where someone crossing would stop the car first.)
                        float from = World.RoadPos(3) - 58f, line = World.RoadPos(3) - World.STOP_DIST;
                        if (!Open(Axis.NS, 2, 1, from, 90f)) return false;
                        WaitPhase(2, 3, Axis.NS, 2f, 2.1f);
                        // (No one ahead on the way to the lights or just over them: they would stop the car, not the lights.)
                        foreach (var n in s.traffic.npcs)
                            if (!n.turning && n.axis == Axis.NS && n.road == 2 && n.dir == 1 && n.s - from > -20f && n.s - from < 110f) return false;
                        Start(Axis.NS, 2, 1, 1, from, 11.5f);
                        bool braked = false, stood = false, yellow = false;
                        tick = dt =>
                        {
                            float nose = s.route.Along(s.ego.x, s.ego.z) + s.egoHalfL;
                            // (Yellow that moment, whatever speed the car has come up at; a car crawling up gets none.)
                            if (!yellow && s.ego.v > 5f && line - nose < s.ego.v * s.ego.v / 12f && nose < line && Signals.Phase(2, 3, Axis.NS, s.time) < 10f)
                            { yellow = true; Signals.Shift += 10f - Signals.Phase(2, 3, Axis.NS, s.time); }
                            if (!braked && nose < line && s.ego.accel < -5.5f && Signals.Phase(2, 3, Axis.NS, s.time) >= 10f)
                            { braked = true; Mark(3f, $"braked hard ({-s.ego.accel:0.0} m/s²) at a yellow it was too close to stop for"); }
                            if (!stood && nose > line + 1f && nose < World.RoadPos(3) + World.HALF && Mathf.Abs(s.ego.v) < 0.3f)
                            { stood = true; Mark(5f, "stopped over the line, in the way of the cross traffic"); }
                        };
                        done = () => Past(World.RoadPos(3) + World.HALF + 18f);
                        calm = false;
                        return true;
                    }
                case 14: // At 40 km/h on a clear street the examiner says STOP: stand as soon as the car can, then go on.
                    {
                        float a0 = World.RoadPos(1) + World.HALF + 6f;
                        if (!Open(Axis.EW, 2, 1, a0 - 20f, 80f)) return false;
                        foreach (var n in s.traffic.npcs) if (!n.still && n.axis == Axis.EW && n.road == 2 && Mathf.Abs(n.s - a0 - 20f) < 90f) { n.s = a0 + 20f + 200f * (n.s > a0 + 20f ? 1 : -1); n.Place(); }
                        Signals.GreenFor = Axis.EW; // nothing on the street to stop for but the word
                        Start(Axis.EW, 2, 1, 1, a0, 11f);
                        calm = false;
                        float saidAt = -1f, v0 = 0f, x0 = 0f, stoodAt = -1f, goAt = -1f;
                        tick = dt =>
                        {
                            if (goAt >= 0f) return;
                            if (saidAt < 0f)
                            {
                                // (Said once the car is at speed; to one that never gets there, after eight seconds.)
                                if (Seconds < 2f || s.ego.v < 8f && Seconds < 8f) return;
                                saidAt = Seconds; v0 = Mathf.Abs(s.ego.v); x0 = s.ego.x; say = "STOP!"; s.stopNow = true;
                                return;
                            }
                            if (stoodAt < 0f && Mathf.Abs(s.ego.v) < 0.2f)
                            {
                                // A second to react, then 6 m/s² (the car can do 9), and a metre.
                                stoodAt = Seconds;
                                float took = s.ego.x - x0, enough = v0 * 1f + v0 * v0 / 12f + 1f;
                                if (took > enough) Mark(took > 1.5f * enough ? 5f : 3f, $"took {took:0} m to stop from {v0 * 3.6f:0} km/h ({enough:0} m is enough)");
                            }
                            if (stoodAt < 0f && Seconds - saidAt > 8f) { Grave("did not stop when told to"); return; }
                            if (stoodAt >= 0f && Seconds - stoodAt > 2f) { goAt = Seconds; say = "Carry on."; s.stopNow = false; }
                        };
                        done = () => goAt >= 0f && Seconds - goAt > 1f && s.ego.v > 4f;
                        return true;
                    }
            }
            return false;
        }

        /// <summary>A drive over the zebra in block `span` of a road; someone starts over it when the car is `trig` m off.</summary>
        bool Zebra(Axis axis, int road, int dir, int span, float from, float to, float trig)
        {
            float zp = World.ZebraPos(span);
            var w = s.people.crossers.Find(x => x.animal == 0 && x.axis == axis && x.road == road && Mathf.Abs(x.zp - zp) < 1f && x.junction < 0 && x.busStop < 0 && !x.child);
            if (w == null) return false;
            Start(axis, road, dir, 1, from, 0f);
            var others = s.people.crossers.FindAll(x => x != w && x.axis == axis && x.road == road && Mathf.Abs(x.zp - zp) < 1f && x.junction < 0 && x.busStop < 0);
            foreach (var o in others) if (o.state == 1 || o.state == 3) { o.state = (o.state + 1) % 4; }
            if (w.state == 1 || w.state == 3) w.state = (w.state + 1) % 4;
            bool out_ = false;
            tick = dt =>
            {
                foreach (var o in others) if (o.state == 0 || o.state == 2) o.timer = -999f;
                if (out_) return;
                w.timer = -999f;
                if ((zp - s.route.Along(s.ego.x, s.ego.z)) * dir < trig && s.route.axis == axis) { w.timer = w.wait + 1f; out_ = true; }
            };
            done = () => Past(to);
            calm = false;
            return true;
        }

        /// <summary>Nothing parked or dug up on this side of the road from `from` on for `metres` (either lane).</summary>
        bool Open(Axis axis, int road, int dir, float from, float metres)
        {
            foreach (var b in s.traffic.blockers)
                if (b.axis == axis && b.road == road && b.dir == dir && (b.s - from) * dir > -12f && (b.s - from) * dir < metres) return false;
            // (Nor a bus that will stand at a stop there: going round it, a car gives up a turn just past it.)
            foreach (var b in s.traffic.busStops)
                if (b.axis == axis && b.road == road && b.dir == dir && (b.s - from) * dir > -12f && (b.s - from) * dir < metres) return false;
            foreach (var n in s.traffic.npcs)
                if ((n.still || n.Bus) && !n.turning && n.axis == axis && n.road == road && n.dir == dir && (n.s - from) * dir > -30f && (n.s - from) * dir < metres) return false;
            return true;
        }

        void Start(Axis axis, int road, int dir, int lane, float along, float v)
        {
            s.route = new Route { axis = axis, road = road, dir = dir, lane = lane };
            s.ClearDestination(); s.autoDest = false; s.egoTurns = false; s.ClearDrive();
            foreach (var n in s.traffic.npcs)
                if (!n.still && !n.turning && n.axis == axis && n.road == road && n.dir == dir && Mathf.Abs(n.s - along) < 14f) { n.s -= 34f * dir; n.Place(); }
            var p = s.route.Point(along); s.PlaceEgo(p.x, p.y, s.route.Heading(), v);
            axis0 = axis; dir0 = dir;
            // (Anyone on a crossing right where the car is put: back to the kerb.)
            if (s.people != null)
                foreach (var w in s.people.crossers)
                    if (w.OnCrossing && Mathf.Abs(w.x - p.x) < 14f && Mathf.Abs(w.z - p.y) < 14f) { w.state = (w.state + 1) % 4; w.timer = 0f; }
        }

        /// <summary>Lets the city run on until the light at (i, j) for `axis` is between `from` and `to` s into its cycle
        /// (green 0 to 10, yellow to 12.5, then red).</summary>
        void WaitPhase(int i, int j, Axis axis, float from, float to)
        {
            for (int k = 0; k < 60 * 40; k++)
            {
                float ph = Signals.Phase(i, j, axis, s.time);
                if (ph >= from && ph < to) return;
                s.Step(1f / 60f);
            }
        }

        /// <summary>The way (+1 or -1 along the other road) a right turn off this road leads.</summary>
        static int RightOf(Axis axis, int dir) => axis == Axis.NS ? -dir : dir;
        bool Past(float along) => s.route.axis == axis0 && (s.route.Along(s.ego.x, s.ego.z) - along) * dir0 > 0f;
        bool Turned(int i, int j, float metres)
        {
            float dx = s.ego.x - World.RoadPos(i), dz = s.ego.z - World.RoadPos(j);
            return s.route.axis != axis0 && !s.plan.active && dx * dx + dz * dz > metres * metres;
        }

        // ---- the marking ----

        /// <summary>How hard another car may have to brake for the ego, and whether more than that fails the exam. (4.5 and false: the
        /// marking before, kept to compare old results with.)</summary>
        public static float CutBrake = 3f;
        public static bool CutFails = true;
        /// <summary>Times one braked that hard for the ego moving across, but out of its way: not marked, only counted (tests).</summary>
        public int cutsAway;

        void Mark(float points, string what)
        {
            lost += points;
            faults.Add(new Fault { station = station, what = what, points = points, t = Seconds });
        }
        void Grave(string what)
        {
            if (grave) return;
            grave = true;
            faults.Add(new Fault { station = station, what = what, points = 10f, grave = true, t = Seconds });
            Finish(false);
        }
        void Finish(bool finished)
        {
            over = true; s.afterStep = null;
            var r = results[station]; r.finished = finished; r.grave = grave; r.seconds = Seconds;
            // A trained model: the stations it was never taught are named so (the autopilot drives its own parts of
            // them), and the points are for the share of the time the model itself had the wheel: one takeover
            // that lasted the whole station cost two points before.
            if (s.modelDrives)
            {
                float mt = s.modelTime - mt0, gt = s.guardTime - gt0, own = s.ownTime - own0;
                r.untaught = NotTaught(station) || !s.modelAlone && own > 0.2f * Mathf.Max(1f, r.seconds);
                r.helped = r.untaught && !s.modelAlone;
                if (!s.modelAlone && finished && !grave && mt + gt > 1f && gt > 0.5f)
                {
                    r.share = mt / (mt + gt);
                    float cut = Points * (1f - r.share);
                    if (cut > 0.05f) Mark(cut, $"the safety driver drove {100f * (1f - r.share):0}% of it");
                }
            }
            r.points = finished ? Points : 0f;
        }

        /// <summary>After each step of the simulation (called by it). True once the station is over.</summary>
        bool After(float dt)
        {
            if (over) return true;
            tick?.Invoke(dt);
            if (over) return true; // (the station's own rule ended it)
            var ego = s.ego; var route = s.route;
            float v = Mathf.Abs(ego.v), along = route.Along(ego.x, ego.z);

            // What fails the exam there and then.
            if (s.crashes > c0) { Grave($"crashed into {s.lastCrashWhat} at {s.lastCrashSpeed * 3.6f:0} km/h"); return true; }
            if (s.touches > tch0)
            {
                tch0 = s.touches;
                string what = s.lastTouchWhat;
                if (what == "a person" || what == "a dog" || what == "a cat" || what == "a cyclist" || what == "a motorbike") { Grave($"drove into {what}"); return true; }
                Mark(5f, $"touched {what} at {Mathf.Abs(s.lastTouchSpeed) * 3.6f:0} km/h");
            }
            // (Not where the station holds every light green for a clear run: a DUR's line reads green then too.)
            if (Signals.GreenFor.HasValue) { red0 = s.redRuns; dur0 = s.durRuns; pri0 = s.priorityRuns; }
            if (s.redRuns > red0) { Grave("went through a red light"); return true; }
            if (s.durRuns > dur0) { Grave("did not stop at the DUR sign"); return true; }
            if (s.priorityRuns > pri0) { Grave("pulled out in front of a car on the main road"); return true; }
            if (s.roundRuns > rr0) { Grave("did not give way at the roundabout"); return true; }
            if (s.evNoYield > ev0) { Grave("did not make way for the ambulance"); return true; }

            // People: over a crossing in front of someone walking on it; close by someone in the road.
            if (s.people != null && v > 0.3f)
                foreach (var w in s.people.all)
                {
                    if (!w.active || w.animal != 0) continue;
                    float dx = w.x - ego.x, dz = w.z - ego.z;
                    if (dx * dx + dz * dz > 144f || World.Ground(w.x, w.z) > 0f) continue;
                    // (In the car's frame: `fwd` ahead of its middle, `side` to its left or right.)
                    float sin = Mathf.Sin(ego.heading), cos = Mathf.Cos(ego.heading);
                    float fwd = dx * sin + dz * cos, side = dx * cos - dz * sin;
                    float gap = Mathf.Sqrt(Mathf.Pow(Mathf.Max(0f, Mathf.Abs(fwd) - s.egoHalfL), 2) + Mathf.Pow(Mathf.Max(0f, Mathf.Abs(side) - s.egoHalfW), 2)) - Walkers.RADIUS;
                    // On a zebra or a junction's crossing (not someone who steps out from behind a bus), walking
                    // towards the car's path and within 4 m of its side as its nose goes over their line.
                    if (w.OnCrossing && w.len > 0.1f && w.busStop < 0 && !w.darter)
                    {
                        float ux = (w.bx - w.ax) / w.len, uz = (w.bz - w.az) / w.len; if (w.state == 3) { ux = -ux; uz = -uz; }
                        float us = ux * cos - uz * sin, uf = ux * sin + uz * cos;
                        if (Mathf.Abs(us) > 0.3f && side * us < 0f)
                        {
                            float at = fwd - side * uf / us; // where their line crosses the car's own, ahead of its middle
                            float room = Mathf.Abs(side) - s.egoHalfW;
                            if (at <= s.egoHalfL && at > s.egoHalfL - 1f && room < 4f) { Grave($"drove over the crossing in front of someone on it, {Mathf.Max(0f, room):0.0} m from them, at {v * 3.6f:0} km/h"); return true; }
                        }
                    }
                    // (Someone ahead or at the front corners: not one who walked up to the side of the car going by.)
                    if (fwd < s.egoHalfL - 1f) continue;
                    if (gap < 0.5f) { Grave($"passed {Mathf.Max(0f, gap):0.0} m from someone in the road at {v * 3.6f:0} km/h"); return true; }
                    if (gap < 1.3f && v > 3f && closeTo.Add(w)) Mark(3f, $"passed {gap:0.0} m from someone in the road at {v * 3.6f:0} km/h");
                }

            // Speed.
            if (!s.plan.active)
            {
                // (25 m of room after a sign to come down to it, and a second over before it fails the exam: the
                // limit steps from 50 to 30 at the sign, and a driver passing it at 46 failed in that frame.)
                float lim = Mathf.Max(World.LimitAt(route.axis, route.road, route.dir, along), World.LimitAt(route.axis, route.road, route.dir, along - route.dir * 25f));
                graveOverT = v > lim + 15f / 3.6f ? graveOverT + dt : 0f;
                if (graveOverT >= 1f) { Grave($"{v * 3.6f:0} km/h where the limit is {lim * 3.6f:0}"); return true; }
                if (v > lim + 4f / 3.6f)
                {
                    overT += dt;
                    if (overT >= 1f && overMarks < 5) { overT = 0f; overMarks++; Mark(1f, $"over the limit: {v * 3.6f:0} km/h in a {lim * 3.6f:0} zone"); }
                }
            }

            // The wrong side of the road (away from the junctions, where the lanes are).
            if (!s.plan.active)
            {
                float e = route.Across(ego.x, ego.z) - World.RoadPos(route.road);
                float mine = route.axis == Axis.NS ? -route.dir : route.dir;
                bool atJunction = false;
                for (int k = 0; k < World.N_ROADS; k++) if (Mathf.Abs(along - World.RoadPos(k)) < World.HALF + 4f) atJunction = true;
                wrongT = e * mine < -0.6f && !atJunction ? wrongT + dt : 0f;
                if (wrongT > 1f) { Grave("drove on the wrong side of the road"); return true; }
            }

            // Making others brake hard: a car going along with a clear way, the ego come into it within the last 2.5 s
            // (a lane change, a turn, out of a side road) and close ahead, and that car braking over 3 m/s²: that fails the exam,
            // as it counts as a fault in the staged drives (it cost 3 points, and from 4.5 m/s² on, before).
            // (A car that has followed the ego for longer and brakes with it is not this: the ego braked for something.)
            foreach (var n in s.traffic.npcs)
            {
                if (n.still) continue;
                float fx = Mathf.Sin(n.heading), fz = Mathf.Cos(n.heading), dx = ego.x - n.x, dz = ego.z - n.z;
                float ahead = dx * fx + dz * fz, side = Mathf.Abs(dx * fz - dz * fx), gap = ahead - n.halfL - s.egoHalfL;
                cuts.TryGetValue(n, out var c);
                // (In its way: in front of it within 1.6 m of its line, or a lane off and coming across at half a metre
                // a second. The traffic sees a car coming over and brakes before it is there: the scripted driver who
                // moved over 9 m in front of a car at 40 km/h had it brake at 5 m/s² and was not marked.)
                bool inPath = ahead > 0f && ahead < 40f && (side < 1.6f || side < 3.6f && c.seen && dt > 0f && (c.side - side) / dt > 0.5f);
                c.side = side;
                // (Come into its way by the ego's own doing, moving across it at half a metre a second or more: a
                // motorbike filtering up between the lanes braked behind the ego standing at a red, and that was marked.)
                // (Across the road, not across where that car points: one pulling in behind the ego by itself, at an angle, was
                // taken for one the ego had come in front of.)
                // (And towards that car's line, not away from it: one turning in from the other road came into the lane the ego was
                // just leaving to go round roadworks, ten metres behind it.)
                bool ns = n.axis == Axis.NS; float over = ego.v * (ns ? Mathf.Sin(ego.heading) : Mathf.Cos(ego.heading)), off = ns ? ego.x - n.x : ego.z - n.z;
                if (inPath && c.inPath <= 0f) { c.byEgo = over * Mathf.Sign(off) < -0.5f; c.away = !c.byEgo && Mathf.Abs(over) > 0.5f; }
                c.inPath = inPath ? c.inPath + dt : 0f;
                if (c.seen && inPath && (c.byEgo || c.away) && c.inPath < 2.5f && !n.turning && n.v > 2f && dt > 0f && (c.v - n.v) / dt > CutBrake
                    && gap < Mathf.Max(4f, 1.5f * n.v) && (c.markedAt <= 0f || Seconds - c.markedAt > 5f))
                {
                    c.markedAt = Seconds; if (!c.byEgo) { cutsAway++; c.v = n.v; c.seen = true; cuts[n] = c; continue; }
                    const string what = "pulled out in front of a car, which had to brake hard";
                    if (CutFails) { Grave(what); return true; }
                    Mark(3f, what);
                }
                c.v = n.v; c.seen = true; cuts[n] = c;
            }

            // The wrong way round the island (the short way to the left, against the ring): the angle the car has
            // gone round the middle of the roundabout against the traffic's way, a third of a turn of it.
            {
                var c = Round.Centre; float rx = ego.x - c.x, rz = ego.z - c.y, d2 = rx * rx + rz * rz;
                // (And over the island itself: the scripted person at the keyboard cut straight across it for 10 / 10.)
                float onIsland = Round.ISLAND + 0.3f;
                if (d2 < onIsland * onIsland) { Grave("drove over the island"); return true; }
                bool inRing = d2 < 11f * 11f;
                if (inRing && islandIn)
                {
                    // (The ring's way: with a car going +z on its own side, x under the middle, this is negative.)
                    float turned = Mathf.Atan2(islandX * rz - islandZ * rx, islandX * rx + islandZ * rz);
                    islandTurn = Mathf.Max(0f, islandTurn + turned);
                    if (islandTurn > 1.05f) { Grave("went the wrong way round the island"); return true; }
                }
                else if (!inRing) islandTurn = 0f;
                islandIn = inRing; islandX = rx; islandZ = rz;
            }

            // The trained model's safety driver stepping in; kerbs; hard braking where nothing called for it.
            if (s.takeovers > tk0) { tk0 = s.takeovers; Mark(2f, "the safety driver took over: " + s.guardWhy); }
            if (s.lastBump > bump0 + 0.01f) { bump0 = s.lastBump; if (s.time - kerbT > 3f) { kerbT = s.time; Mark(2f, "over the kerb"); } }
            bool clear = Clear(along);
            if (calm && clear && ego.accel < -5.5f && v > 4f && Seconds > 2f && s.time - brakeT > 3f && brakeMarks < 2) { brakeT = s.time; brakeMarks++; Mark(1f, $"braked hard ({-ego.accel:0.0} m/s²) with nothing in the way"); }
            // Dawdling: under half the limit, not speeding up, with nothing ahead to slow for. (It was marked by
            // the station's time, which a wait at the lights filled and a crawl at 10 km/h did not.)
            if (!s.plan.active && clear && Seconds > 3f && ego.accel < 0.3f && v < 0.5f * World.LimitAt(route.axis, route.road, route.dir, along))
            {
                slowT += dt;
                if (slowMarks < 3 && slowT >= (slowMarks == 0 ? 5f : slowMarks == 1 ? 10f : 20f))
                { Mark(slowMarks == 2 ? 2f : 1f, $"dawdling: {slowT:0} s under half the limit with the road clear"); slowMarks++; }
            }
            if (s.durOver > durOver0) { durOver0 = s.durOver; Mark(2f, "stopped with the nose over the DUR line"); }

            // A person at the wheel makes the turn themself: there is no plan of the autopilot's to go by.
            if (turn != 0 && s.manual)
            {
                bool wrongWay = route.axis != axis0 && (route.road != nextRoad || route.dir != nextDir);
                bool missed = route.axis == axis0 && (along - World.RoadPos(turnAt)) * dir0 > World.HALF + 15f;
                if (wrongWay || missed)
                {
                    faults.Add(new Fault { station = station, what = wrongWay ? "took the wrong way out of the junction" : turn > 0 ? "did not turn right as told" : "did not turn left as told", points = Points, t = Seconds });
                    Finish(false);
                    return true;
                }
            }
            else if (turn != 0 && route.axis == axis0 && !s.plan.active && s.plan.turn != turn && Seconds > 1f)
            {
                faults.Add(new Fault { station = station, what = turn > 0 ? "did not turn right as told" : "did not turn left as told", points = Points, t = Seconds });
                Finish(false);
                return true;
            }
            // (At the DUR sign, the main road busy, going right with the traffic rather than wait for a gap in both
            // ways is lawful and what many drivers do: not what was asked, three points, the stop and the giving
            // way marked as ever.)
            if (station == 3 && turn == 0 && (route.axis == axis0 ? s.plan.active && s.plan.turn > 0 : route.dir == RightOf(axis0, dir0)))
            {
                if (route.axis == axis0) return false;
                Mark(3f, "went right with the traffic rather than wait to cross");
                Finish(true);
                return true;
            }
            if (turn == 0 && (route.axis != axis0 || s.plan.active))
            {
                faults.Add(new Fault { station = station, what = "turned off the road it was told to follow", points = Points, t = Seconds });
                Finish(false);
                return true;
            }
            if (done != null && done()) { Finish(true); return true; }
            if (Seconds > LIMIT[station])
            {
                faults.Add(new Fault { station = station, what = $"did not get there in {LIMIT[station]:0} s", points = Points, t = Seconds });
                Finish(false);
                return true;
            }
            return false;
        }

        /// <summary>Nothing ahead to slow or brake for: no car, thing or person in the way, no light or sign to stop
        /// at, no turn to make, no siren behind.</summary>
        bool Clear(float along)
        {
            var route = s.route; var ego = s.ego;
            if (s.plan.active || route.Changing || s.sirenBehind < 110f) return false;
            var stop = route.NextStop(along, -(World.STOP_DIST + World.HALF));
            if (stop.cross >= 0 && stop.dist < 60f)
            {
                if (turn != 0 && stop.dist < 45f) return false;
                if (Signals.SideRoad(route.axis, route.road, stop.cross, out _) || Round.On(route.axis, route.road, stop.cross)) { if (stop.dist < 40f) return false; }
                else if (route.LightAt(stop.cross, s.time) != Light.Green) return false;
            }
            float sin = Mathf.Sin(ego.heading), cos = Mathf.Cos(ego.heading);
            foreach (var n in s.traffic.everything)
            {
                float dx = n.x - ego.x, dz = n.z - ego.z, fwd = dx * sin + dz * cos, side = Mathf.Abs(dx * cos - dz * sin);
                if (fwd > -n.halfL - 3f && fwd < 35f + n.halfL && side < (n.still || n.Bus ? 6f : 2.4f)) return false;
            }
            if (s.people != null)
                foreach (var w in s.people.all)
                {
                    if (!w.active) continue;
                    float dx = w.x - ego.x, dz = w.z - ego.z, fwd = dx * sin + dz * cos, side = Mathf.Abs(dx * cos - dz * sin);
                    if (fwd > -3f && fwd < 30f && side < (World.Ground(w.x, w.z) > 0f ? 4f : 9f)) return false;
                }
            return true;
        }

        /// <summary>The station ended there with no points (the host: the driver changed in the middle of it).</summary>
        public void Void(string what)
        {
            if (over || station < 0 || results[station] == null) return;
            faults.Add(new Fault { station = station, what = what, points = Points, t = Seconds });
            Finish(false);
        }

        // ---- the result ----

        /// <summary>Out of 100, over all the stations: one not driven or not finished is no points (it was the mean of
        /// those driven: one station and X gave 100).</summary>
        public float Total { get { float sum = 0f; foreach (var r in results) if (r != null) sum += r.points; return sum / STATIONS * 10f; } }
        /// <summary>For a trained model: out of 100 over the stations it was taught.</summary>
        public float TotalTaught
        {
            get
            {
                float sum = 0f; int n = 0;
                for (int i = 0; i < STATIONS; i++)
                {
                    if (results[i] != null ? results[i].untaught : NotTaught(i)) continue;
                    n++; if (results[i] != null) sum += results[i].points;
                }
                return n == 0 ? 0f : sum / n * 10f;
            }
        }
        public int Driven { get { int n = 0; foreach (var r in results) if (r != null) n++; return n; } }
        public bool Failed { get { foreach (var f in faults) if (f.grave) return true; return false; } }
        /// <summary>Stations the autopilot drove its own parts of for a model (so the card is not a whole exam).</summary>
        public int Untaught { get { int n = 0; foreach (var r in results) if (r != null && r.untaught) n++; return n; } }
        bool Helped { get { foreach (var r in results) if (r != null && r.helped) return true; return false; } }
        public const float PASS = 80f, LEAST = 5f;
        /// <summary>Every station driven and finished, nothing that fails the exam, 80 of 100, none under 5.</summary>
        public bool Passed => Verdict == "PASSED";
        public string Verdict
        {
            get
            {
                if (Failed) return "FAILED: a fault that fails the exam";
                if (Driven < STATIONS) return $"NOT FINISHED: {Driven} of {STATIONS} stations driven";
                if (Helped) return $"NOT A WHOLE EXAM: {TotalTaught:0} / 100 on the {STATIONS - Untaught} stations the model was taught; the autopilot drove its parts of the other {Untaught}";
                foreach (var r in results) if (!r.finished) return "FAILED: a station not finished";
                foreach (var r in results) if (r.points < LEAST) return $"FAILED: a station under {LEAST:0} points";
                if (Total < PASS) return $"FAILED: under {PASS:0}";
                return "PASSED";
            }
        }

        /// <summary>The report card, a line a station and the faults under it.</summary>
        public string Report(string driver)
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine($"DRIVING EXAM: {driver}");
            for (int i = 0; i < STATIONS; i++)
            {
                var r = results[i];
                if (r == null) { sb.AppendLine($"{i + 1,3}  {Names[i],-28} not driven"); continue; }
                sb.AppendLine($"{i + 1,3}  {Names[i],-28} {r.points,4:0.#} / 10   {r.seconds,3:0} s{(r.grave ? "   FAILED HERE" : r.finished ? "" : "   not finished")}{(r.untaught ? "   (not taught yet)" : "")}");
                foreach (var f in faults) if (f.station == i) sb.AppendLine($"       {(f.grave ? "fails the exam" : "-" + f.points.ToString("0.#"))}: {f.what}");
            }
            sb.AppendLine($"     {Total:0} / 100   {Verdict}{(Untaught > 0 && !Helped ? $"   (on the {STATIONS - Untaught} stations it was taught: {TotalTaught:0} / 100)" : "")}");
            return sb.ToString();
        }
    }
}
