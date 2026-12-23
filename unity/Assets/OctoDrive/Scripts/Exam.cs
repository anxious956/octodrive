using System;
using System.Collections.Generic;
using UnityEngine;

namespace OctoDrive
{
    /// <summary>The driving exam: twelve short drives ("stations") in the city, each past one thing a driver has
    /// to get right, marked the way an examiner marks: ten points a station, less for each fault, and some
    /// faults (a crash, a red light, someone on a crossing not given way to) fail the exam outright. Whoever
    /// drives takes the same exam: the autopilot, a trained model with its safety driver, later a person at the
    /// keyboard. Every station starts from standing, as a driving test does (but for the ambulance one, where
    /// the car is already on its way). Nothing here draws anything. The host makes a fresh city for each
    /// station (seed from Seed; the next seed up if Begin says that city has not got what the station needs),
    /// calls Begin, then steps the simulation until Over (the exam marks every step by itself); End when all
    /// is done.</summary>
    public class Exam
    {
        public class Fault { public int station; public string what; public float points; public bool grave; public float t; }
        public class Result { public string name; public float points; public bool finished, grave; public float seconds; }

        public const int STATIONS = 12;
        public static readonly string[] Names =
        {
            "Red light", "Zebra crossing", "School zone", "DUR sign", "Roundabout", "Roadworks",
            "Ambulance behind", "Bus at its stop", "Dog runs out, in rain", "Left turn at the lights", "Right turn, people crossing", "At night",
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
        };
        /// <summary>Seconds a careful driver takes when nothing holds the car up (the autopilot's usual time over ten
        /// forms), and the most allowed.</summary>
        static readonly float[] PAR = { 26, 16, 16, 26, 16, 12, 10, 36, 24, 15, 14, 18 };
        static readonly float[] LIMIT = { 90, 90, 90, 150, 120, 100, 45, 100, 70, 120, 120, 130 };

        /// <summary>The city for a station: each form of the exam (0, 1, 2 ...) has other traffic and other people in it.</summary>
        public static uint Seed(int station, int form = 0) => (uint)(7001 + station * 37 + form * 1009);

        public readonly List<Fault> faults = new List<Fault>();
        public readonly Result[] results = new Result[STATIONS];
        public int station = -1;
        /// <summary>For the host: the station is driven at night, in rain.</summary>
        public bool night, rain;
        public bool Over => over;
        public float Seconds => s == null ? 0f : s.time - t0;
        /// <summary>Points left at this station so far.</summary>
        public float Points => grave ? 0f : Mathf.Max(0f, 10f - lost);

        Simulation s; bool over, grave, calm; float t0, lost, overT, wrongT, brakeT = -9f, kerbT = -9f; int overMarks, brakeMarks;
        int c0, tch0, red0, dur0, pri0, rr0, ev0, tk0; float bump0;
        Axis axis0; int dir0, turn, turnAt, nextRoad, nextDir;
        Func<bool> done; Action<float> tick;
        readonly HashSet<Walkers.Walker> closeTo = new HashSet<Walkers.Walker>();

        // ---- the stations ----

        /// <summary>Sets the station up in a fresh city. False: this city has not got what it needs (try the next seed).</summary>
        public bool Begin(Simulation sim, int st)
        {
            s = sim; station = st; End();
            over = grave = false; night = rain = false; calm = true; lost = 0f; overT = wrongT = 0f; overMarks = brakeMarks = 0;
            tick = null; done = null; turn = 0; closeTo.Clear();
            for (int k = 0; k < 60 * 20; k++) s.Step(1f / 60f); // the traffic settled in
            if (!Stage(st)) { End(); return false; }
            s.SetSight(night, rain);
            if (turn != 0) { turnAt = s.plan.at; nextRoad = s.plan.next.road; nextDir = s.plan.next.dir; }
            c0 = s.crashes; tch0 = s.touches; red0 = s.redRuns; dur0 = s.durRuns; pri0 = s.priorityRuns; rr0 = s.roundRuns; ev0 = s.evNoYield; tk0 = s.takeovers;
            bump0 = s.lastBump; t0 = s.time; brakeT = kerbT = -9f;
            results[st] = new Result { name = Names[st] };
            s.afterStep = dt => After(dt);
            return true;
        }

        /// <summary>Puts back what the stations switch on in the simulation (sirens always on, for one).</summary>
        public void End() { Signals.GreenFor = null; Traffic.SirenAlways = false; }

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
                            if ((w.zp - s.route.Along(s.ego.x, s.ego.z)) * dir - World.CAR_HALF_L < 20f) { w.state = 1; w.timer = 0f; out_ = true; }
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
                    done = () => Turned(4, 1, 26f);
                    return true;
                case 11: // Lights, a zebra with someone on it, a junction on the main road; in the dark.
                    night = true;
                    WaitPhase(1, 1, Axis.EW, 22f, 23f);
                    return Open(Axis.EW, 1, 1, World.RoadPos(1) - 45f, 150f) && Zebra(Axis.EW, 1, 1, 1, World.RoadPos(1) - 45f, World.RoadPos(2) + World.HALF + 18f, 36f);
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
            if (finished)
            {
                // (Half a minute over: a whole turn of the lights waited out is no fault, dawdling is.)
                if (r.seconds > PAR[station] + 60f) Mark(2f, $"slow: {r.seconds:0} s (a careful driver: about {PAR[station]:0} s)");
                else if (r.seconds > PAR[station] + 30f) Mark(1f, $"rather slow: {r.seconds:0} s (a careful driver: about {PAR[station]:0} s)");
            }
            r.points = finished ? Points : 0f;
        }

        /// <summary>After each step of the simulation (called by it). True once the station is over.</summary>
        bool After(float dt)
        {
            if (over) return true;
            tick?.Invoke(dt);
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
            if (s.people != null && v > 1.5f)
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
                float lim = World.LimitAt(route.axis, route.road, route.dir, along);
                if (v > lim + 15f / 3.6f) { Grave($"{v * 3.6f:0} km/h where the limit is {lim * 3.6f:0}"); return true; }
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

            // The trained model's safety driver stepping in; kerbs; hard braking where nothing called for it.
            if (s.takeovers > tk0) { tk0 = s.takeovers; Mark(2f, "the safety driver took over: " + s.guardWhy); }
            if (s.lastBump > bump0 + 0.01f) { bump0 = s.lastBump; if (s.time - kerbT > 3f) { kerbT = s.time; Mark(2f, "over the kerb"); } }
            if (calm && ego.accel < -5.5f && v > 4f && Seconds > 2f && s.time - brakeT > 3f && brakeMarks < 2) { brakeT = s.time; brakeMarks++; Mark(1f, $"braked hard ({-ego.accel:0.0} m/s²) with nothing in the way"); }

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

        // ---- the result ----

        public float Total { get { float sum = 0f; int n = 0; foreach (var r in results) if (r != null) { sum += r.points; n++; } return n == 0 ? 0f : sum / n * 10f; } }
        public bool Failed { get { foreach (var f in faults) if (f.grave) return true; return false; } }
        public bool Passed => !Failed && Total >= 70f;

        /// <summary>The report card, a line a station and the faults under it.</summary>
        public string Report(string driver)
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine($"DRIVING EXAM: {driver}");
            for (int i = 0; i < STATIONS; i++)
            {
                var r = results[i];
                if (r == null) { sb.AppendLine($"{i + 1,3}  {Names[i],-28} not driven"); continue; }
                sb.AppendLine($"{i + 1,3}  {Names[i],-28} {r.points,4:0.#} / 10   {r.seconds,3:0} s{(r.grave ? "   FAILED HERE" : r.finished ? "" : "   not finished")}");
                foreach (var f in faults) if (f.station == i) sb.AppendLine($"       {(f.grave ? "fails the exam" : "-" + f.points.ToString("0.#"))}: {f.what}");
            }
            sb.AppendLine($"     {Total:0} / 100   {(Passed ? "PASSED" : Failed ? "FAILED (a fault that fails the exam)" : "FAILED (under 70)")}");
            return sb.ToString();
        }
    }
}
