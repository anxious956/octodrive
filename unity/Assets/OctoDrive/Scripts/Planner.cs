// The second kind of learner: a model that drives from what the car perceives as a list of numbers (the road
// ahead as the map gives it, the car in front, the lights, people near its way), not from the camera picture.
// It is the "planner" half of a self-driving stack; the camera model is the end-to-end one. It needs no
// rendering, so it can be taught and tested without Unity (tools/headless), and it runs in Play as well.
//
// What it is given is prepared with the autopilot's own rules of thumb: not only what a sensor would report
// (a car 20 m ahead closing at 3 m/s) but also what the autopilot makes of it (how hard a stop there would be,
// whether there is room past the junction, who of two left turners goes first). The route, the lane changes
// and the moment a turn may begin are the autopilot's too; the model carries them out. What it learns is how
// much wheel and pedal the whole of it calls for.
// It drives everything but making way for a siren behind (it has no input for that): lights, signs, the
// roundabout, crossings, turns, stopping when told to.
using System.Collections.Generic;
using UnityEngine;

namespace OctoDrive
{
    public static class Scene
    {
        /// <summary>How far ahead along its way the car looks for the bend of the road (metres).</summary>
        static readonly float[] LOOK = { 5f, 7f, 10f, 13f, 16f };
        public const int N = 81;
        /// <summary>Seconds between the model's answers.</summary>
        public const float EVERY = 0.2f;
        public static readonly string[] NAMES =
        {
            "bend 5 m", "bend 7 m", "bend 10 m", "bend 13 m", "bend 16 m", "speed", "speed allowed", "in a turn", "turn side",
            "to the turn", "car ahead: gap", "car ahead: its speed", "car ahead: closing", "person in the way: gap",
            "person near the way: gap", "to the stop line", "red", "yellow", "green", "sign", "crossing: gap",
            "junction busy", "no room past the junction", "to the roundabout", "oncoming: seconds away", "no room after the turn",
            "someone on the turn's crossing", "how far it sees", "told: left", "told: straight", "told: right", "told: lane left", "told: lane right", "to where it is going",
            "standing", "over the speed allowed", "brake for the car ahead", "too close to the car ahead", "brake for the person",
            "brake for the red light", "brake for the yellow light", "brake for the crossing", "brake for where it is going",
            "too fast for the turn", "too fast for the roundabout", "brake for the line",
            "at the car ahead", "at the person", "at the line, not green", "at the crossing", "at where it is going", "brake for the turn's crossing",
            "brake for the turn's start", "at the turn's start", "at the turn's crossing",
            "brake to keep a crossing clear", "at a crossing to keep clear", "a short swing: its pace", "brake for what is dead ahead", "close dead ahead", "seconds waited to turn", "a left turner opposite goes first",
            "told to stop", "over the line, light not green",
            "sign: rolling up to look", "sign: pace to roll at", "sign: at its mark", "DUR sign", "stood its second at the sign",
            "brake for what its path sweeps", "at what its path sweeps", "touching what its path sweeps", "in a turn: its body would meet a car", "yellow: too late to stop",
            "to its lane's end", "brake for its lane's end", "at its lane's end", "to what will not move off",
            "from the side: metres to its way", "from the side: seconds till it is here", "from the side: braking it needs",
        };

        /// <summary>Rolling up to a mark at a walk: the pace wanted there against its own, and whether it is at the mark.</summary>
        static void Roll(float[] f, float v, float want) { f[64] = 1f; f[65] = Mathf.Clamp(want - v, -1f, 1f); f[66] = want <= 0f ? 1f : 0f; }

        /// <summary>Where the car's way is `d` metres on from the point of it nearest the car, and which way it heads
        /// there: the lane (or the S of a lane change) on a straight road, the curve and then the new road in a turn.</summary>
        public static void Way(Simulation s, float d, out float x, out float z, out float heading)
        {
            var e = s.ego; var r = s.route; var plan = s.plan;
            if (plan != null && plan.active)
            {
                var pos = new Vector2(e.x, e.z);
                int best = 0; float bestD = float.MaxValue;
                for (int i = 0; i <= 64; i++) { float q = (Bez(plan, i / 64f) - pos).sqrMagnitude; if (q < bestD) { bestD = q; best = i; } }
                var prev = Bez(plan, best / 64f); float went = 0f;
                for (int i = best + 1; i <= 64; i++)
                {
                    var q = Bez(plan, i / 64f); float step = (q - prev).magnitude;
                    if (went + step >= d) { var at = Vector2.Lerp(prev, q, (d - went) / Mathf.Max(1e-4f, step)); x = at.x; z = at.y; heading = Mathf.Atan2(q.x - prev.x, q.y - prev.y); return; }
                    went += step; prev = q;
                }
                var nr = plan.next; var end = nr.Point(nr.Along(plan.p2.x, plan.p2.y) + nr.dir * (d - went));
                x = end.x; z = end.y; heading = nr.Heading(); return;
            }
            float s0 = r.Along(e.x, e.z);
            var p = r.Point(s0 + r.dir * d);
            x = p.x; z = p.y; heading = r.Heading();
        }
        static Vector2 Bez(TurnPlan q, float u) => (1 - u) * (1 - u) * q.p0 + 2 * u * (1 - u) * q.pc + u * u * q.p2;

        public const int LEFT = 0, STRAIGHT = 1, RIGHT = 2, LANE_LEFT = 3, LANE_RIGHT = 4;
        /// <summary>What the route asks of the driver now: turn left or right at the junction coming up (from 45 m
        /// before it), move a lane to the left or right (while the route's lane change is under way), else
        /// straight on. Both kinds of model are told this, in Play exactly as they were taught.</summary>
        public static int Told(Simulation s)
        {
            if (s.plan.at >= 0 && s.plan.turn != 0)
            {
                float toTurn = (World.RoadPos(s.plan.at) - s.route.Along(s.ego.x, s.ego.z)) * s.route.dir;
                if (s.plan.active || (toTurn > 0f && toTurn < 45f)) return s.plan.turn < 0 ? LEFT : RIGHT;
            }
            if (s.route.Changing) return s.route.lane == 0 ? LANE_LEFT : LANE_RIGHT;
            return STRAIGHT;
        }

        /// <summary>How hard the car at speed v would have to brake to stop `d` metres on with the autopilot's metre
        /// and a half to spare: 0 to 1.5 (9 m/s²).</summary>
        /// <summary>How much to the side of its way a thing `d` metres on still counts as in it: a hand's width close
        /// by, half a metre further on (a motorbike riding the lane line ahead is in the way; one alongside is not).</summary>
        static float Spare(float d) => Mathf.Clamp(0.15f + 0.1f * (d - 3.4f), 0.15f, 0.5f);
        static float At(float d) => Mathf.Clamp01(1f - (d - 1.5f) / 1.5f);
        static float Need(float v, float d) => Mathf.Clamp(v * v / (2f * Mathf.Max(d - 1.5f, 0.05f)), 0f, 9f) / 6f;

        /// <summary>In a turn: the first one whose lane the rest of the turn crosses, coming the other way (left turns) or along the road
        /// the turn ends in (its light is red then, and it should be stopping), as it can be seen: metres
        /// to where they would meet, seconds until it is there (gathering speed as traffic does, unless it is seen to be slowing), and
        /// how hard it would have to brake to stop at its line (m/s²; over it, short of this car's way). No judgement of who will stop.</summary>
        static bool AcrossTheTurn(Simulation s, out float metres, out float seconds, out float itsNeed)
        {
            metres = seconds = itsNeed = 0f; bool any = false; var e = s.ego; var r = s.route;
            foreach (var o in s.traffic.npcs)
            {
                bool cross = o.axis != r.axis;
                if (o.still || o.turning || !cross && (s.plan.turn > 0 || o.road != r.road || o.dir != -r.dir || o.turn != 0 && o.plannedFor == s.plan.at)) continue;
                IPose n = o; if (Autopilot.View != null) { n = Autopilot.View(o); if (n == null) continue; }
                if (cross && !Autopilot.OnTheRoadAcross(s.plan, o, n)) continue;
                float nv = Mathf.Abs(n.V), ox = n.X - e.x, oz = n.Z - e.z, ns = Mathf.Sin(n.Heading), nc = Mathf.Cos(n.Heading);
                if (nv < 0.3f || ox * ox + oz * oz > 45f * 45f) continue;
                for (float d = 0f; d <= 16f; d += 0.75f)
                {
                    float x = e.x, z = e.z, h = e.heading; if (d > 0f) Way(s, d, out x, out z, out h);
                    float rel = h - n.Heading, sr = Mathf.Abs(Mathf.Sin(rel)), cr = Mathf.Abs(Mathf.Cos(rel)), on = (x - n.X) * ns + (z - n.Z) * nc, side = (x - n.X) * nc - (z - n.Z) * ns;
                    if (Mathf.Abs(side) > o.halfW + 0.3f + World.CAR_HALF_L * sr + World.CAR_HALF_W * cr) continue; // clear of its lane there
                    float half = World.CAR_HALF_L * cr + World.CAR_HALF_W * sr;
                    if (on + half < -o.halfL) continue; // it has gone by
                    float gap = Mathf.Max(0f, on - half - o.halfL), t = nv < 9f && !o.SlowingDown && !cross ? (-nv + Mathf.Sqrt(nv * nv + 4.4f * gap)) / 2.2f : gap / nv;
                    if (t > 3f || any && t >= seconds) break;
                    float J = World.RoadPos(s.plan.at), toLine = cross ? Autopilot.CrossLine(s.plan, o, n) : (J - o.dir * World.STOP_DIST - (o.axis == Axis.NS ? n.Z : n.X)) * o.dir - o.halfL;
                    any = true; seconds = t; metres = d; itsNeed = nv * nv / (2f * Mathf.Max(0.3f, toLine > 0f ? toLine : gap));
                    break;
                }
            }
            return any;
        }

        /// <summary>What the car observes now, as N numbers of about the size of one.</summary>
        public static void Features(Simulation s, float[] f)
        {
            System.Array.Clear(f, 0, N);
            var e = s.ego; var r = s.route; var plan = s.plan; var all = s.traffic.everything; var people = s.people;
            float v = Mathf.Max(0f, e.v), along = r.Along(e.x, e.z);
            float sin = Mathf.Sin(e.heading), cos = Mathf.Cos(e.heading);
            for (int i = 0; i < LOOK.Length; i++)
            {
                Way(s, LOOK[i], out float px, out float pz, out _);
                float dx = px - e.x, dz = pz - e.z;
                f[i] = Mathf.Atan2(dx * cos - dz * sin, dx * sin + dz * cos);
            }
            f[5] = v / 10f;
            bool turning = plan != null && plan.active;
            float allowed = Autopilot.Cruise(r, along, v);
            allowed = Mathf.Min(allowed, Autopilot.SightSpeed(Autopilot.SightReach));
            if (Autopilot.Caution != null && !turning) allowed = Mathf.Min(allowed, Autopilot.Caution(r, along).cap);
            f[6] = Mathf.Min(allowed, 20f) / 15f;
            f[7] = turning ? 1f : 0f;
            bool toTurn = plan != null && plan.at >= 0 && plan.turn != 0;
            f[8] = toTurn ? plan.turn : 0f;
            float entry = toTurn && !turning ? (r.Along(plan.p0.x, plan.p0.y) - along) * r.dir : float.PositiveInfinity;
            f[9] = turning ? 0f : Mathf.Clamp(entry / 45f, 0f, 2f);

            // Along its way, a car's width wide: the first car (or anything standing) in it, the first person in
            // it, and the first person within 3 m of it.
            float carGap = float.PositiveInfinity, carV = 0f, manGap = float.PositiveInfinity, nearGap = float.PositiveInfinity;
            for (float d = 1.5f; d <= 60f && (float.IsInfinity(carGap) || float.IsInfinity(manGap) && d < 40f); d += 0.75f)
            {
                Way(s, d, out float px, out float pz, out float ph);
                if (float.IsInfinity(carGap))
                    foreach (var n in all)
                    {
                        if (Mathf.Abs(n.X - px) > 9f || Mathf.Abs(n.Z - pz) > 9f) continue;
                        if (!World.Overlap(px, pz, ph, 1f, World.CAR_HALF_W + Spare(d), n.X, n.Z, n.Heading, n.halfL, n.halfW)) continue;
                        // (Where its near side is, to 15 cm: the steps are 75.)
                        float d0 = d - 0.75f;
                        for (; d0 < d; d0 += 0.15f) { Way(s, d0, out float qx, out float qz, out float qh); if (World.Overlap(qx, qz, qh, 1f, World.CAR_HALF_W + Spare(d), n.X, n.Z, n.Heading, n.halfL, n.halfW)) break; }
                        carGap = d0; carV = Mathf.Max(0f, n.V * Mathf.Cos(n.Heading - ph)); break;
                    }
                if (people != null && d < 40f && float.IsInfinity(manGap))
                    foreach (var w in people.all)
                    {
                        // (How far first, and only then whether it can be seen: that is a look past every wall in town, and asked for all
                        // 350 people at each of 50 places it took nine tenths of the time of a whole step.)
                        float q = (w.x - px) * (w.x - px) + (w.z - pz) * (w.z - pz);
                        if (q >= 9f || !w.active || Autopilot.Seen != null && !Autopilot.Seen(w)) continue;
                        if (float.IsInfinity(nearGap)) nearGap = d;
                        float half = World.CAR_HALF_W + (w.stopped ? 0.4f : 0.9f);
                        if (q < half * half && float.IsInfinity(manGap)) manGap = d;
                    }
            }
            f[10] = Mathf.Min(carGap, 60f) / 40f;
            f[11] = float.IsInfinity(carGap) ? 0f : carV / 10f;
            f[12] = float.IsInfinity(carGap) ? 0f : (v - carV) / 10f;
            f[13] = Mathf.Min(manGap, 60f) / 30f;
            f[14] = Mathf.Min(nearGap, 60f) / 30f;

            var stop = r.NextStop(along);
            bool line = stop.cross >= 0 && stop.dist < 90f;
            float lineDist = stop.dist;
            f[15] = line ? Mathf.Clamp(stop.dist / 45f, 0f, 2f) : 2f;
            if (line)
            {
                var light = r.LightAt(stop.cross, s.time);
                f[16] = light == Light.Red ? 1f : 0f; f[17] = light == Light.Yellow ? 1f : 0f; f[18] = light == Light.Green ? 1f : 0f;
                bool side = Signals.SideRoad(r.axis, r.road, stop.cross, out bool dur);
                f[19] = side || Round.On(r.axis, r.road, stop.cross) ? 1f : 0f;
                // A side road's line (DUR, YOL VER) while it has not been let go: the car stops with its nose 0.8 m
                // from the line, and once it has stood there (a full second at DUR) rolls up at a walk to 0.3 m, or
                // past the line when something hides the main road, to look along it.
                if (side)
                {
                    f[67] = dur ? 1f : 0f; f[68] = Autopilot.SideLineReady ? 1f : 0f;
                    if (light == Light.Red)
                    {
                        float mark = Autopilot.SideLineReady ? (Autopilot.SideCreep > 0f ? -Autopilot.SideCreep : 0.3f) : 0.8f;
                        lineDist = stop.dist + 1.5f - mark;
                        if (stop.dist < 3f && v < 1f) Roll(f, v, stop.dist > mark + 0.05f ? Mathf.Min(0.8f, 0.9f * Mathf.Sqrt(stop.dist - mark)) : 0f);
                    }
                }
                if (stop.dist < 15f)
                {
                    float cx = r.axis == Axis.NS ? World.RoadPos(r.road) : World.RoadPos(stop.cross), cz = r.axis == Axis.NS ? World.RoadPos(stop.cross) : World.RoadPos(r.road);
                    float h = r.Heading();
                    foreach (var o in all)
                        if (!o.still && Mathf.Abs(o.X - cx) < World.HALF && Mathf.Abs(o.Z - cz) < World.HALF && Mathf.Abs(Mathf.Sin(o.Heading - h)) > 0.35f) { f[21] = 1f; break; }
                }
                if (stop.dist < 25f && !Autopilot.BoxFree(r, stop.cross, all)) f[22] = 1f;
            }
            float zebra = Autopilot.ZebraStop(r.axis, r.road, r.dir, along, people, World.CAR_HALF_L, true);
            f[20] = Mathf.Clamp(zebra, -3f, 60f) / 30f;
            float toRound = Round.Along(r.axis, r.road, r.dir, along);
            f[23] = float.IsNaN(toRound) || toRound < -World.HALF ? 2f : Mathf.Min(toRound, 120f) / 60f;
            f[24] = 1f;
            if (toTurn)
            {
                if (plan.turn < 0 && !plan.round)
                {
                    // Turning left across the cars coming the other way: how many seconds until the nearest that is
                    // coming through is past the junction, pulling away as hard as a city driver does (3.5 m/s²). One
                    // that will stop at its own red light, waits at a side road's line or signals right is not coming;
                    // one standing in the junction is there now. And of two left turners face to face one goes
                    // first: the one in the junction, else the one that has waited longer.
                    float J = World.RoadPos(plan.at), least = 8f; bool egoIn = Mathf.Abs(along - J) < World.HALF, first = false;
                    foreach (var o in all)
                    {
                        if (o.axis != r.axis || o.road != r.road || o.dir != -r.dir) continue;
                        float os = o.s, ov = o.v;
                        if (Autopilot.View != null) { var c = Autopilot.View(o); if (c == null) continue; os = r.axis == Axis.NS ? c.Z : c.X; ov = Mathf.Abs(c.V); }
                        if (o.turn < 0 && o.plannedFor == plan.at)
                        {
                            bool oIn = Mathf.Abs(os - J) < World.HALF;
                            if (o.turning || (oIn && !egoIn) || (oIn == egoIn && o.turnWait > plan.waited + 0.05f)) first = true;
                            continue;
                        }
                        if (o.turning) continue;
                        float d = (J - os) * o.dir;
                        if (d < -(World.HALF + World.CAR_HALF_L)) continue;
                        if (o.goAt != plan.at && ov < 0.5f && Signals.SideRoad(o.axis, o.road, plan.at, out _) && d > World.HALF + o.halfL) continue;
                        if (Traffic.StopsShort(o, plan.at, J, Signals.Now)) continue;
                        if (d < World.HALF + 1f && ov < 3f) { least = 0f; continue; }
                        if (o.turn > 0 && o.plannedFor == plan.at) continue;
                        float dd = d + World.HALF;
                        if (dd > 0f) least = Mathf.Min(least, (-ov + Mathf.Sqrt(ov * ov + 7f * dd)) / 3.5f);
                    }
                    f[24] = least / 8f; f[61] = first ? 1f : 0f;
                }
                if (plan.next.road >= 0 && !Autopilot.ExitRoom(plan, all)) f[25] = 1f;
                if (Autopilot.SomeoneOn(plan.next.axis, plan.next.road, plan.exitZp, people, true)) f[26] = 1f;
            }
            f[27] = Mathf.Min(Autopilot.SightReach, 100f) / 100f;
            f[28 + Told(s)] = 1f;
            f[33] = 2f;
            if (s.hasDest && !turning && r.axis == s.destAxis && r.road == s.destRoad)
            {
                float ahead = (s.destS - along) * r.dir - World.CAR_HALF_L;
                if (ahead > -6f && ahead < 70f) { f[33] = Mathf.Clamp(ahead / 35f, 0f, 2f); f[42] = Need(v, ahead + 1.5f); }
            }
            // The same things as the driver feels them: how hard the car would have to brake to stop before each
            // (v²/2d, in sixths of a g and a bit), and how much over a speed it is. Still what is observed, not
            // what the autopilot answered: whether to brake for any of them is the model's to learn.
            f[34] = v < 0.3f ? 1f : 0f;
            // Told to stop there and then (the exam's "STOP!").
            f[62] = s.stopNow ? 1f : 0f;
            // Its nose over a stop line but not yet in the junction, slow, and the light there not green (it crept
            // over behind a car, or stopped late): the line is behind it and no longer its next stop, but it is not
            // through.
            if (v <= 2f)
                for (int k = 0; k < World.N_ROADS; k++)
                {
                    float d = (World.RoadPos(k) - r.dir * World.STOP_DIST - along) * r.dir - World.CAR_HALF_L;
                    bool atEdge = Autopilot.SideLineReady && Autopilot.SideCreep > 1.3f && d > -Autopilot.SideCreep - Autopilot.PastMark;
                    if (d > -0.3f || d < -(World.STOP_DIST - World.HALF) && !atEdge || r.LightAt(k, s.time) == Light.Green) continue;
                    // (Rolling on past a side road's line to see round what hides the main road: to its mark, at a walk.)
                    if (Autopilot.SideLineReady && Autopilot.SideCreep > 0f && d > -Autopilot.SideCreep - Autopilot.PastMark && Signals.SideRoad(r.axis, r.road, k, out _))
                    { Roll(f, v, d > -Autopilot.SideCreep + 0.05f ? Mathf.Min(0.8f, 0.9f * Mathf.Sqrt(d + Autopilot.SideCreep)) : 0f); continue; }
                    if (d < -(World.STOP_DIST - World.HALF) || plan != null && plan.turn != 0 && plan.at == k) continue; // turning there: the turn's own inputs
                    f[63] = 1f;
                }
            float edge = 0f; // (faster than that, and held back from the main road after all: as for a red light, at the main road's edge)
            if (v > 2f)
                for (int k = 0; k < World.N_ROADS; k++)
                {
                    float d = (World.RoadPos(k) - r.dir * World.STOP_DIST - along) * r.dir - World.CAR_HALF_L;
                    if (d <= -0.3f && Autopilot.HeldAtEdge(r, k, d, v, s.time, out float pull)) edge = -pull / 6f;
                }
            f[35] = Mathf.Clamp((v - allowed) / 5f, -2f, 2f);
            if (!float.IsInfinity(carGap))
            {
                float gap = Mathf.Max(0.1f, carGap + 1f - World.CAR_HALF_L);
                f[36] = Need(v, gap);
                float wanted = Idm.MIN_GAP + Mathf.Max(0f, v * 1.3f + v * (v - carV) / 5.14f);
                f[37] = Mathf.Min(wanted * wanted / (gap * gap), 4f) / 2f;
            }
            if (!float.IsInfinity(manGap)) f[38] = Need(v, manGap - World.CAR_HALF_L);
            // (In a turn its body, too, not only its way: at full lock it runs wide of the curve. As the autopilot brakes for it.)
            float bodyIn = turning && Autopilot.BodyMeets(e, plan, v, people, out float until) ? until : float.PositiveInfinity;
            if (bodyIn < 9f)
            { float hard = v / (2f * Mathf.Max(bodyIn, 0.05f)); f[38] = Mathf.Max(f[38], v < 0.3f ? 0f : hard > 3.5f ? 1.5f : hard / 6f); }
            if (line && f[64] == 0f)
            {
                float need = Need(v, lineDist); f[39] = need * f[16]; f[40] = need * f[17]; f[45] = need;
                // On yellow the autopilot stops only if 3 m/s² will do it (a little more once it has begun to), and
                // goes on otherwise. Without being told which side of that it is on, the model braked a little and
                // then went, and reached the line on red.
                if (f[17] > 0f && !Autopilot.YellowStops(need * 6f, r.IntoYellow(stop.cross, s.time)) && Autopilot.YellowLate(v, stop.dist, r.IntoYellow(stop.cross, s.time)) <= 0f) f[73] = 1f;
            }
            if (edge > 0f) { f[39] = Mathf.Max(f[39], edge); f[45] = Mathf.Max(f[45], edge); }
            if (zebra < 60f) f[41] = Need(v, Mathf.Max(0f, zebra));
            if (toTurn && !turning && entry < 70f) { float turnV = plan.turn > 0 ? 4f : 6f; f[43] = Mathf.Clamp((v - Mathf.Sqrt(turnV * turnV + 3f * Mathf.Max(0f, entry - 6f))) / 5f, -2f, 2f); }
            // In the turn: over its pace (4 m/s to the right, 6 to the left, 2 with someone on the crossing it ends
            // over). Before, this fell to 0 as the turn began: a model entered one at 5 m/s, sped up to 7.4 with
            // someone on that crossing, ran wide and hit a post. (train_planner.py works it out for older recordings.)
            if (turning) f[43] = Mathf.Clamp((v - (f[26] > 0f ? 2f : plan.turn > 0 ? 4f : 6f)) / 5f, -2f, 2f);
            if (!float.IsNaN(toRound) && !turning && toRound > -World.HALF - World.CAR_HALF_L && toRound < 60f)
                f[44] = Mathf.Clamp((v - Mathf.Sqrt(Round.SPEED * Round.SPEED + 3f * Mathf.Max(0f, toRound - 10f))) / 5f, -2f, 2f);
            // Right at something (within 3 m of it, 1 when the bumper is 1.5 m off): what a standing car is held by.
            if (!float.IsInfinity(carGap)) f[46] = At(carGap + 1f - World.CAR_HALF_L);
            if (!float.IsInfinity(manGap)) f[47] = At(manGap - World.CAR_HALF_L);
            if (bodyIn < 9f) f[47] = Mathf.Max(f[47], 1f - bodyIn / 2f); // (standing, too: it must not set off into them)
            if (line && f[64] == 0f) f[48] = At(lineDist) * (1f - f[18]);
            // Two things it was never told, so it drove on over the one and up to the other as to a car at a red light:
            // how far on its own lane ends (the inner one, before the roundabout), and how far on something stands in it
            // that will not move off (roadworks, a parked van). What is seen, not what the autopilot does about it (it
            // stops 6 m short of the second, to have room to pull out round it): that is the model's to learn.
            f[74] = 2f; f[77] = 2f;
            if (!turning && r.lane == 0 && !r.Changing && !float.IsNaN(toRound) && toRound > World.HALF + 3f && toRound < 150f)
            {
                float end = Mathf.Max(0f, toRound - Round.LANE_END - World.CAR_HALF_L);
                f[74] = Mathf.Min(end / 45f, 2f); f[75] = Need(v, end); f[76] = At(end);
            }
            f[78] = f[79] = 2f;
            // (In a turn the one coming the other way or along the road it turns into, also when it should be stopping at its red: the
            // seconds to the turn, above, leave that one out, and one that ran its red was something the model was never told.)
            float acrossM, acrossT, acrossNeed;
            if (turning ? !plan.round && AcrossTheTurn(s, out acrossM, out acrossT, out acrossNeed) : Autopilot.FromTheSide(s.ego, r, s.traffic.everything, out acrossM, out acrossT, out acrossNeed))
            { f[78] = Mathf.Min(acrossM / 20f, 2f); f[79] = acrossT / 1.5f; f[80] = Mathf.Min(acrossNeed / 5f, 2f); }
            if (s.StandingAhead(out float room)) f[77] = Mathf.Clamp(room / 20f, 0f, 2f);
            if (zebra < 60f) f[49] = At(zebra);
            if (f[33] < 2f) f[50] = At(f[33] * 35f + 1.5f);
            if (f[26] > 0f)
            {
                // Someone on the crossing the turn ends over: how far along its way that crossing is.
                float gap;
                if (turning)
                {
                    // Measured as the driver it learns from measures it, to where he stops for them, and "at it" from where
                    // he stands. (It used to come on only within 3 m of the crossing itself; he stands further back, so
                    // "someone on the crossing, two metres to go: wait" and "twelve metres to go: drive on" were the same
                    // numbers, and a model stood at the start of a turn for eight seconds and then pulled out too late.)
                    gap = Autopilot.ToExitCrossing(plan, e.x, e.z);
                    if (gap > -1f) { f[51] = Need(v, Mathf.Max(0f, gap)); f[54] = Mathf.Clamp01(3.5f - gap); }
                }
                else
                {
                    gap = Mathf.Max(0f, entry) + (plan.turn > 0 ? 6f : 14f) - World.CAR_HALF_L;
                    // (Turning right it waits at the line for them, for 6 s; with people coming one after another it
                    // then edges up to the curve, as drivers do.)
                    if (stop.cross == plan.at && stop.dist > 0.3f && plan.turn > 0 && plan.waited < 6f) gap = Mathf.Min(gap, stop.dist);
                    f[51] = Need(v, Mathf.Max(0f, gap)); f[54] = At(gap);
                }
            }
            if (!turning)
            {
                // A crossing ahead with no room past it (a slow car standing just beyond): the car waits before it,
                // not on it. The crossings either side of every junction, and the ones between junctions.
                float keep = float.PositiveInfinity;
                void Keep(float c, float w)
                {
                    float dn = (c - r.dir * w / 2f - along) * r.dir - World.CAR_HALF_L;
                    if (dn < 0.3f || dn > 30f) return;
                    float far = c + r.dir * w / 2f;
                    foreach (var n in all)
                    {
                        if (n.v > 6f) continue;
                        float na = r.Along(n.X, n.Z);
                        if (Mathf.Abs(r.Across(n.X, n.Z) - r.CentreAt(na)) > 1.9f) continue;
                        float past = (na - r.dir * n.halfL - far) * r.dir + (n.v > 2f ? n.v * n.v / 6f : 0f);
                        if (past > -0.5f && past < 2f * World.CAR_HALF_L + Idm.MIN_GAP) { keep = Mathf.Min(keep, dn - 0.5f); return; }
                    }
                }
                for (int k = 0; k < World.N_ROADS; k++) { Keep(World.RoadPos(k) + r.dir * World.WALK, World.WALK_W); Keep(World.RoadPos(k) - r.dir * World.WALK, World.WALK_W); }
                for (int sp = 0; sp < World.N_ROADS - 1; sp++) if (World.MidZebra(r.axis, r.road, sp)) Keep(World.ZebraPos(sp), World.ZEBRA_W);
                if (!float.IsInfinity(keep)) { f[55] = Need(v, Mathf.Max(0f, keep)); f[56] = At(keep); }
                // Moving over a lane in a short swing (round something standing): it is driven at the pace it was laid out for.
                if (r.Changing && r.changeLen < 12f) f[57] = 1f + Mathf.Clamp((v - r.changeLen / 2.5f) / 5f, -1f, 1f);
            }
            {
                // Dead ahead as the car is pointing now (not along its way): the nearest thing its nose would meet.
                float least = float.PositiveInfinity;
                foreach (var n in all)
                {
                    float ox = n.X - e.x, oz = n.Z - e.z, ah = ox * sin + oz * cos;
                    if (ah <= 0f || ah > 22f) continue;
                    float rl = n.Heading - e.heading, sd = -ox * cos + oz * sin;
                    float across = n.halfL * Mathf.Abs(Mathf.Sin(rl)) + n.halfW * Mathf.Abs(Mathf.Cos(rl));
                    if (Mathf.Abs(sd) > World.CAR_HALF_W + across + 0.25f || turning && Autopilot.ComesBy(e, plan, n)) continue;
                    least = Mathf.Min(least, ah - World.CAR_HALF_L - (n.halfL * Mathf.Abs(Mathf.Cos(rl)) + n.halfW * Mathf.Abs(Mathf.Sin(rl))));
                }
                if (!float.IsInfinity(least)) { f[58] = Need(v, Mathf.Max(0f, least) + 0.4f); f[59] = Mathf.Clamp01(1f - least / 6f); }
            }
            // Where the car itself will go, not where its lane goes: its box swept along the arc it steers at its way,
            // as far as it needs to stop. Off its way (a wide turn, a swing round something) the lane ahead is clear
            // while its corner is about to clip a tail; alone, it drove into a van and a standing car that way.
            if (!turning)
            {
                float reach = Mathf.Clamp(5f + 0.7f * v, 6f, 16f);
                float shift = Autopilot.Caution != null ? Autopilot.Caution(r, along).shift : 0f;
                Vector2 target = r.Point(along + r.dir * reach, shift);
                float dx = target.x - e.x, dz = target.y - e.z;
                float steer = Mathf.Clamp(Mathf.Atan(2f * 2.9f * Mathf.Sin(Mathf.Atan2(dx * cos - dz * sin, dx * sin + dz * cos)) / reach), -0.5f, 0.5f);
                float k = Mathf.Tan(steer) / 2.9f, sweep = Mathf.Min(18f, v * v / 8f + 4f), least = float.PositiveInfinity;
                foreach (var n in all)
                {
                    float ox = n.X - e.x, oz = n.Z - e.z;
                    if (ox * ox + oz * oz > (sweep + 9f) * (sweep + 9f) || ox * sin + oz * cos < -2f) continue;
                    float hx = e.x, hz = e.z, hh = e.heading;
                    for (float d = 0f; d <= sweep; d += 0.75f)
                    {
                        if (World.Overlap(hx, hz, hh, 2.5f + 0.1f, World.CAR_HALF_W + 0.12f, n.X, n.Z, n.Heading, n.halfL, n.halfW) || Autopilot.TailIn(n, hx, hz, hh, d, v))
                        {
                            if (d < 0.01f) f[71] = 1f; else least = Mathf.Min(least, d);
                            break;
                        }
                        hh += k * 0.75f; hx += Mathf.Sin(hh) * 0.75f; hz += Mathf.Cos(hh) * 0.75f;
                    }
                }
                least = Mathf.Min(least, Autopilot.BackSweep(e, r, v, all));
                if (!float.IsInfinity(least)) { f[69] = Need(v, least + 1.1f); f[70] = At(least + 1.1f); }
            }
            else
            {
                // In a turn too, along the arc it really drives there: right it swings half into the inner lane, where a queue may stand.
                float least = Autopilot.TurnSweep(e, plan, v, all);
                if (!float.IsInfinity(least)) { f[69] = Need(v, least + 1.1f); f[70] = At(least + 1.1f); }
                // Where its body will be a moment on along the curve, not into the side of a car beside it.
                Autopilot.BodySoon(plan, new Vector2(e.x, e.z), v, out var soon, out float ph); float px = soon.x, pz = soon.y;
                foreach (var n in all)
                {
                    if (Mathf.Abs(n.x - e.x) > 12f || Mathf.Abs(n.z - e.z) > 12f) continue;
                    if (World.Overlap(e.x, e.z, e.heading, World.CAR_HALF_L + 0.1f, World.CAR_HALF_W + 0.15f, n.x, n.z, n.heading, n.halfL, n.halfW)) continue;
                    if (World.Overlap(px, pz, ph, World.CAR_HALF_L + 0.1f, World.CAR_HALF_W + 0.15f, n.x, n.z, n.heading, n.halfL, n.halfW)) { f[72] = 1f; break; }
                }
            }
            if (toTurn) f[60] = Mathf.Min(plan.waited, 20f) / 10f;
            // Where the turn begins: the place to wait for a gap in the cars coming the other way, or for room after it.
            if (toTurn && !turning && entry < 70f) { f[52] = Need(v, Mathf.Max(0f, entry - 0.3f)); f[53] = At(entry - 0.3f); }
        }
    }

    /// <summary>A small network of plain layers (weights from train/train_planner.py): N numbers in, the wheel and
    /// the pedal out (the pedal as the least of several answers). The file: "OPL1", the number of layers, then for each its inputs, outputs, weights by row,
    /// and biases; all but the last layer are followed by max(0, x).</summary>
    public class PlannerNet
    {
        readonly List<(int n, int m, float[] w, float[] b)> layers = new List<(int, int, float[], float[])>();
        float[] a = new float[0], c = new float[0];
        readonly float[] feat = new float[Scene.N];
        public int Inputs => panel != null ? panel[0].Inputs : layers.Count > 0 ? layers[0].n : 0;

        /// <summary>A panel: several models taught alike but for their luck (tools/plan_panel.py), and the car does the middle of what
        /// they answer. Each goes wrong now and then in places of its own, where the others do not.</summary>
        PlannerNet[] panel; float[] wheels, pedals;
        public int Members => panel == null ? 1 : panel.Length;

        public static PlannerNet Load(byte[] bytes)
        {
            if (bytes != null && bytes.Length > 8 && bytes[0] == 'O' && bytes[1] == 'P' && bytes[2] == 'L' && bytes[3] == '2')
            {
                int from = 8, members = System.BitConverter.ToInt32(bytes, 4); if (members < 1 || members > 16) return null;
                var all = new PlannerNet { panel = new PlannerNet[members], wheels = new float[members], pedals = new float[members] };
                for (int k = 0; k < members; k++)
                {
                    int size = System.BitConverter.ToInt32(bytes, from); from += 4; if (size < 8 || from + size > bytes.Length) return null;
                    var one = new byte[size]; System.Buffer.BlockCopy(bytes, from, one, 0, size); from += size;
                    if ((all.panel[k] = Load(one)) == null) return null;
                }
                return all;
            }
            if (bytes == null || bytes.Length < 8 || bytes[0] != 'O' || bytes[1] != 'P' || bytes[2] != 'L' || bytes[3] != '1') return null;
            var net = new PlannerNet(); int at = 4;
            int count = System.BitConverter.ToInt32(bytes, at); at += 4;
            for (int l = 0; l < count; l++)
            {
                int n = System.BitConverter.ToInt32(bytes, at), m = System.BitConverter.ToInt32(bytes, at + 4); at += 8;
                var w = new float[n * m]; var b = new float[m];
                System.Buffer.BlockCopy(bytes, at, w, 0, 4 * n * m); at += 4 * n * m;
                System.Buffer.BlockCopy(bytes, at, b, 0, 4 * m); at += 4 * m;
                net.layers.Add((n, m, w, b));
            }
            // (New inputs are added at the end: a model from before the last four of them still drives, on the first 74.)
            return net.Inputs >= 74 && net.Inputs <= Scene.N ? net : null;
        }

        /// <summary>The middle one; of an even number, halfway between the two in the middle.</summary>
        static float Middle(float[] v) { System.Array.Sort(v); int h = v.Length / 2; return v.Length % 2 == 1 ? v[h] : (v[h - 1] + v[h]) / 2f; }

        public Command Run(float[] x)
        {
            if (panel != null)
            {
                for (int k = 0; k < panel.Length; k++) { var one = panel[k].Run(x); wheels[k] = one.steer; pedals[k] = one.accel; }
                return new Command { steer = Middle(wheels), accel = Middle(pedals) };
            }
            float[] cur = x;
            for (int l = 0; l < layers.Count; l++)
            {
                var (n, m, w, b) = layers[l];
                var o = l % 2 == 0 ? (a.Length >= m ? a : a = new float[m]) : (c.Length >= m ? c : c = new float[m]);
                for (int j = 0; j < m; j++)
                {
                    float sum = b[j]; int row = j * n;
                    for (int i = 0; i < n; i++) sum += w[row + i] * cur[i];
                    o[j] = l < layers.Count - 1 && sum < 0f ? 0f : sum;
                }
                cur = o;
            }
            // The pedal is the least of the last layer's answers after the first: each learns one reason to hold
            // back (the car ahead, a red light, someone crossing), and the car does what the most pressing one asks.
            int outs = layers[layers.Count - 1].m; float pedal = cur[1];
            for (int j = 2; j < outs; j++) pedal = Mathf.Min(pedal, cur[j]);
            return new Command { steer = Mathf.Clamp(cur[0], -0.5f, 0.5f), accel = Mathf.Clamp(pedal * 4f, -9f, 2.5f) };
        }

        /// <summary>The model's answer for the car as it is now.</summary>
        public Command Drive(Simulation s) { Scene.Features(s, feat); return Run(feat); }

        /// <summary>Seconds between two answers, and under what speed it is a fifth of a second again: at 20 a second the
        /// model went back and forth between gas and brake at 0.3 m/s, twenty times a second, in the last centimetres
        /// before a crossing, and never quite stood.</summary>
        public static float Every = 0.05f;
        public static float WALK = 1.5f;
        public static float EveryAt(float v) => Mathf.Abs(v) < WALK ? Mathf.Max(Every, Scene.EVERY) : Every;
        float nextAt = -1f; bool wasTurning, wasTold;
        /// <summary>Is it time for another answer? Twenty a second, five at walking pace, and at once when its turn
        /// begins: a right turn is driven at full lock, and a fifth of a second late into one is a metre and a half
        /// wide of it by its end, with the model steering exactly as the autopilot would. And at once when it is
        /// told to stop.</summary>
        public bool Due(Simulation s) => Due(s.time, s.plan != null && s.plan.active, s.stopNow, s.ego.v);
        public bool Due(float time, bool turning, bool told, float v)
        {
            bool due = time >= nextAt - 1e-4f || time < nextAt - 1f || (turning && !wasTurning) || (told && !wasTold);
            wasTurning = turning; wasTold = told;
            if (due) nextAt = time + EveryAt(v);
            return due;
        }
    }
}
