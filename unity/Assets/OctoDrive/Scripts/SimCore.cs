// The driving simulation, ported from the web simulator (src/*.ts) so both behave the same.
// It works in the web simulator's coordinates: metres, roads on the X-Z plane, heading 0 faces +Z
// and grows when turning left. World.ToUnity converts to Unity's left-handed space for drawing.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace OctoDrive
{
    public enum Axis { NS, EW }
    public enum Light { Green, Yellow, Red }

    public static class World
    {
        public const int N_ROADS = 6;
        public const float BLOCK = 60f;
        public const float ROAD_W = 14f;
        public const float HALF = ROAD_W / 2f;
        public const float PITCH = BLOCK + ROAD_W;
        public const float CITY = (N_ROADS - 1) * PITCH;
        public const float EXT = 260f;
        public static readonly float[] LANE_OFFSETS = { 1.75f, 5.25f };
        public const float STOP_DIST = HALF + 4.2f;
        public const float CAR_HALF_L = 2.25f;
        public const float CAR_HALF_W = 0.95f;
        public const float LO = -EXT + 10f;
        public const float HI = CITY + EXT - 10f;

        public static float RoadPos(int k) => k * PITCH;

        /// <summary>Junction crossings: centre this far from the junction centre, this wide. A left turner waits
        /// with its centre LEFT_WAIT from the junction centre, its back clear of the crossing.</summary>
        public const float WALK = HALF + 2.2f, WALK_W = 2.8f, LEFT_WAIT = 4.6f;

        /// <summary>Parking bays cut into the pavement along the kerb, BAY_D deep, over these stretches of each
        /// block side (metres from the block's low corner): clear of the lamp posts (12, 36), and at least 5 m
        /// from the junction crossings (which reach 3.6 m into the side) as Turkish rules ask. On a side with a
        /// mid-block zebra (24) the two bays beside it go too.</summary>
        public const float BAY_D = 2.2f;
        public static readonly float[] BAYS = { 14f, 21f, 27f, 33.5f, 38.5f, 51f };
        public static bool BayAlong(float o, bool zebra)
        {
            for (int k = zebra ? 4 : 0; k < BAYS.Length; k += 2) if (o >= BAYS[k] && o <= BAYS[k + 1]) return true;
            return false;
        }
        /// <summary>Block (i, j)'s side: 0 south (on EW road j), 1 north (EW road j+1), 2 west (NS road i),
        /// 3 east (NS road i+1). Does it have a mid-block zebra?</summary>
        public static bool SideZebra(int i, int j, int side) => side switch
        {
            0 => MidZebra(Axis.EW, j, i), 1 => MidZebra(Axis.EW, j + 1, i),
            2 => MidZebra(Axis.NS, i, j), _ => MidZebra(Axis.NS, i + 1, j),
        };
        /// <summary>Is (x, z) in a parking bay (road level, though inside a block)?</summary>
        public static bool InBay(float x, float z)
        {
            int i = Mathf.FloorToInt((x - HALF) / PITCH), j = Mathf.FloorToInt((z - HALF) / PITCH);
            if (i < 0 || j < 0 || i > N_ROADS - 2 || j > N_ROADS - 2) return false;
            float lx = x - (RoadPos(i) + HALF), lz = z - (RoadPos(j) + HALF);
            if (lx < 0f || lz < 0f || lx > BLOCK || lz > BLOCK) return false;
            if (lx < BAY_D && BayAlong(lz, SideZebra(i, j, 2))) return true;
            if (lx > BLOCK - BAY_D && BayAlong(lz, SideZebra(i, j, 3))) return true;
            if (lz < BAY_D && BayAlong(lx, SideZebra(i, j, 0))) return true;
            if (lz > BLOCK - BAY_D && BayAlong(lx, SideZebra(i, j, 1))) return true;
            return false;
        }

        /// <summary>Zebra crossings in the middle of some blocks, with no lights: cars give way to anyone on them.
        /// `span` is the block between road `span` and `span + 1` along the road.</summary>
        public const float ZEBRA_AT = HALF + 24f, ZEBRA_W = 3f;
        public static bool MidZebra(Axis axis, int road, int span) =>
            span >= 0 && span < N_ROADS - 1 && (road + span + (axis == Axis.NS ? 0 : 1)) % 3 == 0;
        public static float ZebraPos(int span) => RoadPos(span) + ZEBRA_AT;

        /// <summary>Height of the ground: the pavement of a city block is a kerb's height above the road.</summary>
        public const float KERB = 0.17f;
        public static float Ground(float x, float z)
        {
            // The city's blocks and the ring of low blocks round its edge (from -1).
            for (int i = -1; i < N_ROADS; i++)
            {
                if (Mathf.Abs(x - (RoadPos(i) + HALF + BLOCK / 2)) >= BLOCK / 2) continue;
                for (int j = -1; j < N_ROADS; j++)
                    if (Mathf.Abs(z - (RoadPos(j) + HALF + BLOCK / 2)) < BLOCK / 2) return InBay(x, z) ? 0f : KERB;
            }
            return 0f;
        }

        /// <summary>Do two cars (centre, heading, half length, half width) overlap? Separating-axis test.</summary>
        public static bool Overlap(float ax, float az, float ah, float al, float aw, float bx, float bz, float bh, float bl, float bw)
        {
            Vector2 d = new Vector2(bx - ax, bz - az);
            Vector2 af = new Vector2(Mathf.Sin(ah), Mathf.Cos(ah)), ar = new Vector2(af.y, -af.x);
            Vector2 bf = new Vector2(Mathf.Sin(bh), Mathf.Cos(bh)), br = new Vector2(bf.y, -bf.x);
            foreach (var axis in new[] { af, ar, bf, br })
            {
                float ra = al * Mathf.Abs(Vector2.Dot(af, axis)) + aw * Mathf.Abs(Vector2.Dot(ar, axis));
                float rb = bl * Mathf.Abs(Vector2.Dot(bf, axis)) + bw * Mathf.Abs(Vector2.Dot(br, axis));
                if (Mathf.Abs(Vector2.Dot(d, axis)) > ra + rb) return false;
            }
            return true;
        }

        /// <summary>Simulator (x, z) to a Unity position. Unity is left-handed, so x is mirrored.</summary>
        public static Vector3 ToUnity(float x, float y, float z) => new Vector3(-x, y, z);

        /// <summary>Simulator heading to a Unity rotation.</summary>
        public static Quaternion Yaw(float heading) => Quaternion.Euler(0f, -heading * Mathf.Rad2Deg, 0f);

        /// <summary>A direction in simulator space, as a Unity rotation that faces it.</summary>
        public static Quaternion Facing(float dx, float dz) => Quaternion.LookRotation(new Vector3(-dx, 0f, dz), Vector3.up);
    }

    /// <summary>Seeded random numbers (mulberry32), identical to the web simulator's.</summary>
    public class Rng
    {
        uint a;
        public Rng(uint seed) { a = seed; }
        public float Next()
        {
            unchecked
            {
                a += 0x6d2b79f5;
                uint t = a;
                t = (t ^ (t >> 15)) * (t | 1);
                t ^= t + (t ^ (t >> 7)) * (t | 61);
                return (float)((t ^ (t >> 14)) / 4294967296.0);
            }
        }
    }

    public static class Signals
    {
        public const float GREEN = 10f, YELLOW = 2.5f, ALL_RED = 2f;
        const float HALF_CYCLE = GREEN + YELLOW + ALL_RED;
        const float CYCLE = HALF_CYCLE * 2f;

        /// <summary>Seconds since the light at (i, j) for traffic along `axis` last turned green.</summary>
        public static float Phase(int i, int j, Axis axis, float t)
        {
            float phase = t + (((i + j) % 2) != 0 ? HALF_CYCLE : 0f);
            if (axis == Axis.EW) phase += HALF_CYCLE;
            return phase % CYCLE;
        }

        /// <summary>State of the light at crossing (i, j) for traffic travelling along `axis`.</summary>
        public static Light State(int i, int j, Axis axis, float t)
        {
            float phase = t + (((i + j) % 2) != 0 ? HALF_CYCLE : 0f);
            if (axis == Axis.EW) phase += HALF_CYCLE;
            phase %= CYCLE;
            if (phase < GREEN) return Light.Green;
            if (phase < GREEN + YELLOW) return Light.Yellow;
            return Light.Red;
        }
    }

    public interface IPose { float X { get; } float Z { get; } float Heading { get; } float V { get; } }

    /// <summary>One lane of one road, in one direction.</summary>
    public struct Route
    {
        public Axis axis; public int road; public int dir; public int lane;
        public float LaneCentre()
        {
            float off = World.LANE_OFFSETS[lane];
            return axis == Axis.NS ? World.RoadPos(road) - dir * off : World.RoadPos(road) + dir * off;
        }
        public float Along(float x, float z) => axis == Axis.NS ? z : x;
        public float Across(float x, float z) => axis == Axis.NS ? x : z;
        public float Heading() => axis == Axis.NS ? (dir > 0 ? 0f : Mathf.PI) : (dir > 0 ? Mathf.PI / 2 : -Mathf.PI / 2);
        public float LateralError(IPose p)
        {
            float side = Across(p.X, p.Z) - LaneCentre();
            return axis == Axis.NS ? side * dir : -side * dir;
        }
        public Vector2 Point(float s, float left = 0f)
        {
            float c = LaneCentre() + (axis == Axis.NS ? left * dir : -left * dir);
            return axis == Axis.NS ? new Vector2(c, s) : new Vector2(s, c);
        }
        public bool PastEnd(IPose p)
        {
            float s = Along(p.X, p.Z);
            return dir > 0 ? s > World.HI : s < World.LO;
        }
        /// <summary>Distance from the front bumper to the next stop line, and its crossing.</summary>
        public (float dist, int cross) NextStop(float s, float behind = -0.3f)
        {
            float dist = float.PositiveInfinity; int cross = -1;
            for (int k = 0; k < World.N_ROADS; k++)
            {
                float d = (World.RoadPos(k) - dir * World.STOP_DIST - s) * dir - World.CAR_HALF_L;
                if (d > behind && d < dist) { dist = d; cross = k; }
            }
            return (dist, cross);
        }
        public Light LightAt(int cross, float t) =>
            axis == Axis.NS ? Signals.State(road, cross, Axis.NS, t) : Signals.State(cross, road, Axis.EW, t);
    }

    public struct Command { public float steer; public float accel; public bool reverse; }

    public static class Idm
    {
        const float ACCEL = 2.2f, DECEL = 3f, TIME_GAP = 1.3f, MIN_GAP = 2.5f;
        /// <summary>Acceleration that keeps a safe gap to something `gap` metres ahead.</summary>
        public static float Follow(float v, float vmax, float gap, float closing)
        {
            float free = 1f - Mathf.Pow(v / vmax, 4);
            if (float.IsPositiveInfinity(gap)) return ACCEL * free;
            float wanted = MIN_GAP + Mathf.Max(0f, v * TIME_GAP + v * closing / (2f * Mathf.Sqrt(ACCEL * DECEL)));
            return ACCEL * (free - Mathf.Pow(wanted / Mathf.Max(gap, 0.1f), 2));
        }
    }

    /// <summary>The rule-based driver (the AI's teacher), same rules as src/autopilot.ts.</summary>
    public static class Autopilot
    {
        public const float CRUISE_SPEED = 11f;
        const float WHEELBASE = 2.9f;
        const float STOP_MARGIN = 1.5f, START_BRAKING = 1.2f, YELLOW_STOP_DECEL = 3f, MAX_BRAKE = 6f, EMERGENCY_BRAKE = 9f;

        public static (float need, float accel) StopBrake(float v, float dist)
        {
            float room = dist - STOP_MARGIN;
            if (v < 0.3f && room < 1.5f) return (0f, -2f);
            if (room <= 0.05f) return (v > 1f ? float.PositiveInfinity : 0f, v > 1f ? -MAX_BRAKE : -3f);
            float need = v * v / (2f * room);
            if (need < START_BRAKING) return (need, float.PositiveInfinity);
            return (need, -Mathf.Min(need, MAX_BRAKE));
        }

        /// <summary>Distance from the front bumper to 1 m before the next zebra on this lane that someone is
        /// crossing, or infinity.</summary>
        /// <summary>Can the driver see this person? Set by the simulation (a line of sight past parked cars,
        /// trees and walls); null sees everyone.</summary>
        public static System.Func<Walkers.Walker, bool> Seen;
        /// <summary>Set by the simulation: past a row of parked cars with people about, a lower speed and a line
        /// a little away from the row (someone can step out from between them). Speed cap, and metres to move off.</summary>
        public static System.Func<Route, float, (float cap, float shift)> Caution;
        public const float CAUTION_SPEED = 8.5f, CAUTION_SHIFT = 0.35f;

        public static float ZebraStop(Axis axis, int road, int dir, float s, Walkers people, float halfL = World.CAR_HALF_L, bool look = false)
        {
            float best = float.PositiveInfinity;
            if (people == null) return best;
            foreach (var w in people.crossers)
            {
                if (!w.active || w.axis != axis || w.road != road || !w.OnCrossing) continue;
                if (look && Seen != null && !Seen(w)) continue; // hidden behind something: the driver cannot react yet
                float d = (w.zp - s) * dir - halfL - World.ZEBRA_W / 2f - 1f;
                if (d > -1.5f && d < best) best = d;
            }
            return best;
        }

        /// <summary>Is someone walking on the crossing over road (axis, road) at `zp` (within a metre)?</summary>
        public static bool SomeoneOn(Axis axis, int road, float zp, Walkers people)
        {
            if (people == null) return false;
            foreach (var w in people.crossers)
                if (w.active && w.axis == axis && w.road == road && w.OnCrossing && Mathf.Abs(w.zp - zp) < 1.2f) return true;
            return false;
        }

        /// <summary>Where a car turning off road `rOld` onto the cross road stops for people on the crossing it
        /// is about to drive over: its front 2.5 m short of the crossing's near edge.</summary>
        public static float ExitStopAlong(float rOld, int nd) => rOld + nd * (World.WALK - World.WALK_W / 2f - 2.5f);

        /// <summary>Sets up a turn at junction k from route r: +1 right, -1 left. The curve runs from just
        /// outside the junction on this lane to just outside it on the cross road's inner lane.</summary>
        public static void PlanTurn(TurnPlan plan, Route r, int k, int turn)
        {
            plan.at = k; plan.turn = turn; plan.active = false; plan.waited = 0f;
            if (turn == 0) return;
            var f = r.axis == Axis.NS ? new Vector2(0f, r.dir) : new Vector2(r.dir, 0f);
            var right = new Vector2(-f.y, f.x); var nf = turn > 0 ? right : -right;
            Axis na = r.axis == Axis.NS ? Axis.EW : Axis.NS;
            int nd = na == Axis.NS ? (nf.y > 0 ? 1 : -1) : (nf.x > 0 ? 1 : -1);
            float oldOff = World.LANE_OFFSETS[r.lane], newOff = World.LANE_OFFSETS[0];
            float rOld = World.RoadPos(r.road), rNew = World.RoadPos(k);
            // A left turn starts inside the junction, past the crossing: a car waiting there for a gap leaves the
            // crossing free, as a real one does.
            float e0 = turn > 0 ? 2f : World.LEFT_WAIT - World.HALF, e2 = turn > 0 ? 2f : 0f;
            if (r.axis == Axis.NS)
            {
                plan.pc = new Vector2(rOld - r.dir * oldOff, rNew + nd * newOff);
                plan.p0 = new Vector2(plan.pc.x, rNew - r.dir * (World.HALF + e0));
                plan.p2 = new Vector2(rOld + nd * (World.HALF + e2), plan.pc.y);
            }
            else
            {
                plan.pc = new Vector2(rNew - nd * newOff, rOld + r.dir * oldOff);
                plan.p0 = new Vector2(rNew - r.dir * (World.HALF + e0), plan.pc.y);
                plan.p2 = new Vector2(plan.pc.x, rOld + nd * (World.HALF + e2));
            }
            plan.next = new Route { axis = na, road = k, dir = nd, lane = 0 };
            plan.exitZp = rOld + nd * World.WALK;
            plan.stopAlong = ExitStopAlong(rOld, nd);
        }

        /// <summary>A left turn may go: no oncoming car reaches the junction within 4 s, none stands in it.</summary>
        public static bool LeftClear(Route r, int k, List<Npc> npcs)
        {
            float J = World.RoadPos(k);
            foreach (var o in npcs)
            {
                if (o.turning || o.axis != r.axis || o.road != r.road || o.dir != -r.dir) continue;
                float d = (J - o.s) * o.dir;
                if (d < -(World.HALF + World.CAR_HALF_L)) continue;
                if (o.v < 0.5f ? d < World.HALF + 1f : (d + World.HALF) / o.v < 4f) return false;
            }
            return true;
        }

        /// <summary>Distance along the turn from `pos` (nearest curve sample `from`) to where the car must stop
        /// for the crossing at the end of the turn.</summary>
        static float PathTo(TurnPlan q, Vector2 pos, int from)
        {
            Axis na = q.next.axis; int nd = q.next.dir;
            float d = 0f; var prev = pos;
            for (int i = from; i <= 64; i++)
            {
                var b = Bez(q, i / 64f);
                float along = na == Axis.NS ? b.y : b.x;
                if ((along - q.stopAlong) * nd >= 0f) return d + Vector2.Distance(prev, b) - ((along - q.stopAlong) * nd);
                d += Vector2.Distance(prev, b); prev = b;
            }
            return d;
        }

        static Vector2 Bez(TurnPlan q, float u) => (1 - u) * (1 - u) * q.p0 + 2 * u * (1 - u) * q.pc + u * u * q.p2;

        static float Steer(IPose p, Vector2 target, float reach)
        {
            float dx = target.x - p.X, dz = target.y - p.Z;
            float sin = Mathf.Sin(p.Heading), cos = Mathf.Cos(p.Heading);
            return Mathf.Atan(2f * WHEELBASE * Mathf.Sin(Mathf.Atan2(dx * cos - dz * sin, dx * sin + dz * cos)) / reach);
        }

        public static Command Expert(IPose p, Route r, List<Npc> npcs, float t, Walkers people = null, TurnPlan plan = null)
        {
            float v = Mathf.Max(0f, p.V);
            float s = r.Along(p.X, p.Z);
            if (plan != null && plan.active)
            {
                // On the curve: aim at the point of the path (curve, then the new lane) `reach` ahead.
                float rch = Mathf.Clamp(4f + 0.5f * v, 5f, 9f);
                var pos = new Vector2(p.X, p.Z);
                int best = 0; float bestD = float.MaxValue;
                for (int i = 0; i <= 64; i++) { float d = (Bez(plan, i / 64f) - pos).sqrMagnitude; if (d < bestD) { bestD = d; best = i; } }
                Vector2 aim = Vector2.zero; bool found = false;
                for (int i = best; i <= 64 && !found; i++) { var q = Bez(plan, i / 64f); if ((q - pos).magnitude >= rch) { aim = q; found = true; } }
                if (!found)
                {
                    float along = plan.next.Along(plan.p2.x, plan.p2.y) + plan.next.dir * (rch - (plan.p2 - pos).magnitude);
                    aim = plan.next.Point(along);
                }
                float acc = Idm.Follow(v, plan.turn > 0 ? 5f : 6f, float.PositiveInfinity, 0f);
                plan.yielding = false;
                if (SomeoneOn(plan.next.axis, plan.next.road, plan.exitZp, people))
                {
                    float gap = PathTo(plan, pos, best) - World.CAR_HALF_L;
                    if (gap > -1f) { acc = Mathf.Min(acc, StopBrake(v, Mathf.Max(0f, gap)).accel); plan.yielding = true; }
                }
                float sn = Mathf.Sin(p.Heading), cs = Mathf.Cos(p.Heading);
                foreach (var n in npcs)
                {
                    float ox = n.x - p.X, oz = n.z - p.Z, ah = ox * sn + oz * cs, sd = -ox * cs + oz * sn;
                    if (ah > 0f && ah < 2f * World.CAR_HALF_L + 3f && Mathf.Abs(sd) < 2.2f) acc = Mathf.Min(acc, -6f);
                }
                return new Command { steer = Mathf.Clamp(Steer(p, aim, rch), -0.5f, 0.5f), accel = Mathf.Clamp(acc, -6f, 2.5f) };
            }

            float reach = Mathf.Clamp(5f + 0.7f * v, 6f, 16f);
            (float cap, float shift) careful = Caution != null && (plan == null || !plan.active) ? Caution(r, s) : (float.PositiveInfinity, 0f);
            Vector2 target = r.Point(s + r.dir * reach, careful.shift);
            float dx = target.x - p.X, dz = target.y - p.Z;
            float sin = Mathf.Sin(p.Heading), cos = Mathf.Cos(p.Heading);
            float ahead = dx * sin + dz * cos;
            float left = dx * cos - dz * sin;
            float steer = Mathf.Atan(2f * WHEELBASE * Mathf.Sin(Mathf.Atan2(left, ahead)) / reach);

            float accel = Idm.Follow(v, Mathf.Min(CRUISE_SPEED, careful.cap), float.PositiveInfinity, 0f);
            float centre = r.LaneCentre();
            foreach (var n in npcs)
            {
                float gap = (r.Along(n.X, n.Z) - s) * r.dir;
                if (gap <= 0f || gap > 80f || Mathf.Abs(r.Across(n.X, n.Z) - centre) > 1.9f) continue;
                float theirs = n.axis == r.axis && n.dir == r.dir ? n.V : 0f;
                accel = Mathf.Min(accel, Idm.Follow(v, CRUISE_SPEED, gap - 2f * World.CAR_HALF_L, v - theirs));
            }
            var stop = r.NextStop(s);
            if (stop.cross >= 0 && stop.dist < 90f)
            {
                Light state = r.LightAt(stop.cross, t);
                var brake = StopBrake(v, stop.dist);
                if (state == Light.Red || (state == Light.Yellow && brake.need <= YELLOW_STOP_DECEL))
                    accel = Mathf.Min(accel, brake.accel);
            }
            // Someone on a zebra ahead: stop a metre short of it and wait until they are off the road.
            float zebra = ZebraStop(r.axis, r.road, r.dir, s, people, World.CAR_HALF_L, true);
            if (zebra < 60f)
            {
                var (need, a) = StopBrake(v, Mathf.Max(0f, zebra));
                accel = Mathf.Min(accel, a);
                // Someone stepping out close ahead: brake as hard as the tyres allow, not the comfortable 6 m/s².
                if (need > MAX_BRAKE) accel = Mathf.Min(accel, -Mathf.Min(EMERGENCY_BRAKE, need * 1.1f));
            }
            // A turn coming up: slow to turning speed, and for a left turn wait at the junction for a gap.
            if (plan != null && plan.turn != 0 && plan.at >= 0)
            {
                float entry = (r.Along(plan.p0.x, plan.p0.y) - s) * r.dir;
                if (entry < 30f) accel = Mathf.Min(accel, Idm.Follow(v, plan.turn > 0 ? 5f : 6f, float.PositiveInfinity, 0f));
                plan.yielding = false;
                if (entry < 30f && SomeoneOn(plan.next.axis, plan.next.road, plan.exitZp, people))
                {
                    float gap = Mathf.Max(0f, entry) + PathTo(plan, plan.p0, 0) - World.CAR_HALF_L;
                    accel = Mathf.Min(accel, StopBrake(v, Mathf.Max(0f, gap)).accel); plan.yielding = true;
                }
                bool clear = plan.turn > 0 || LeftClear(r, plan.at, npcs);
                if (!clear && entry < 25f) accel = Mathf.Min(accel, StopBrake(v, Mathf.Max(0f, entry - 0.3f)).accel);
                plan.go = clear && entry < 0.6f;
            }
            return new Command { steer = Mathf.Clamp(steer, -0.5f, 0.5f), accel = Mathf.Clamp(accel, -EMERGENCY_BRAKE, 2.5f) };
        }
    }

    /// <summary>The ego car's next turn: where (junction `at`), which way, the curve, and the route after it.</summary>
    public class TurnPlan
    {
        public int at = -1, turn; public bool active, go, yielding; public float waited, exitZp, stopAlong;
        public Vector2 p0, pc, p2; public Route next;
    }

    /// <summary>Another car: keeps its lane, follows the car ahead and obeys the lights.</summary>
    public class Npc : IPose
    {
        public Axis axis; public int road; public int dir; public int lane;
        public float s, v, vmax; public int paint;
        /// <summary>While turning: the road it turns into (axis, direction) and the crossing over it at the exit.</summary>
        public Axis exitAxis; public int exitDir; public float exitZp;
        public float x, z, heading;
        public float X => x; public float Z => z; public float Heading => heading; public float V => v;
        public bool braking;
        /// <summary>A lane change under way: the lane it left and how far across it is (1 = done), and how
        /// long it has stood behind something that does not move.</summary>
        public int laneFrom = -1; public float laneT = 1f, waited;
        public const float CHANGE_TIME = 3f;
        /// <summary>A turn at the next junction: +1 right (from the kerb lane), -1 left (from the inner lane,
        /// after a gap in the oncoming traffic), 0 straight on; `plannedFor` is that junction. While `turning`
        /// the car follows a curve p0 - pc - p2 (u from 0 to 1) onto road `plannedFor` of the other axis.</summary>
        public int turn, plannedFor = -1; public bool turning;
        public UnityEngine.Vector2 p0, pc, p2; public float u, turnLen, turnWait;

        public void Place()
        {
            float r = World.RoadPos(road), off = World.LANE_OFFSETS[lane], dOff = 0f;
            if (laneT < 1f && laneFrom >= 0)
            {
                float a = World.LANE_OFFSETS[laneFrom], b = off, t = laneT;
                off = Mathf.Lerp(a, b, t * t * (3f - 2f * t));
                dOff = (b - a) * 6f * t * (1f - t) / CHANGE_TIME; // sideways speed, to turn the car into the move
            }
            float vv = Mathf.Max(v, 3f);
            if (axis == Axis.NS) { x = r - dir * off; z = s; heading = Mathf.Atan2(-dir * dOff, dir * vv); }
            else { x = s; z = r + dir * off; heading = Mathf.Atan2(dir * vv, dir * dOff); }
        }
    }

    public class Traffic
    {
        public readonly List<Npc> npcs = new List<Npc>();
        public const int PAINTS = 20; // Look.Paints

        /// <param name="salt">0 for the usual city (tests); anything else shifts every stream, for a new one each Play.</param>
        public Traffic(Rng rnd, int perDirection, IPose avoid, uint salt = 0)
        {
            turnRng = new Rng(3301u + salt);
            foreach (Axis axis in new[] { Axis.NS, Axis.EW })
                for (int road = 0; road < World.N_ROADS; road++)
                    foreach (int dir in new[] { 1, -1 })
                        for (int n = 0; n < perDirection; n++) Spawn(rnd, axis, road, dir, avoid, World.LO + 10f, World.HI - 10f);
            // Most of each road runs through empty outskirts, so the city itself looked deserted: two more
            // cars per direction inside the city. Their own random stream keeps the first ones where they were.
            var town = new Rng(9137u + salt);
            foreach (Axis axis in new[] { Axis.NS, Axis.EW })
                for (int road = 0; road < World.N_ROADS; road++)
                    foreach (int dir in new[] { 1, -1 })
                        for (int n = 0; n < 2; n++) Spawn(town, axis, road, dir, avoid, -10f, World.CITY + 10f);
            // And one more each way in the city (queues at the lights were one car long), from a third stream.
            var busy = new Rng(9161u + salt);
            foreach (Axis axis in new[] { Axis.NS, Axis.EW })
                for (int road = 0; road < World.N_ROADS; road++)
                    foreach (int dir in new[] { 1, -1 })
                        Spawn(busy, axis, road, dir, avoid, -10f, World.CITY + 10f);
        }

        void Spawn(Rng rnd, Axis axis, int road, int dir, IPose avoid, float from, float to)
        {
            for (int attempt = 0; attempt < 40; attempt++)
            {
                int lane = rnd.Next() < 0.5f ? 0 : 1;
                float s = from + rnd.Next() * (to - from);
                bool free = true;
                for (int k = 0; k < World.N_ROADS && free; k++)
                    if (Mathf.Abs(s - World.RoadPos(k)) < World.STOP_DIST + 4f) free = false;
                foreach (var o in npcs)
                    if (o.axis == axis && o.road == road && o.dir == dir && o.lane == lane && Mathf.Abs(o.s - s) < 16f) free = false;
                if (!free) continue;
                var npc = new Npc { axis = axis, road = road, dir = dir, lane = lane, s = s, vmax = 8f + rnd.Next() * 5f };
                npc.paint = Mathf.FloorToInt(rnd.Next() * PAINTS);
                npc.Place();
                if (Mathf.Sqrt((npc.x - avoid.X) * (npc.x - avoid.X) + (npc.z - avoid.Z) * (npc.z - avoid.Z)) < 30f) continue;
                npc.v = npc.vmax * 0.7f;
                npcs.Add(npc);
                return;
            }
        }

        public Walkers people;
        readonly Rng turnRng;
        /// <summary>Turns finished, and left turns that waited for oncoming traffic (for tests).</summary>
        public int turnsDone, leftWaits;

        static Vector2 Forward(Npc n) => n.axis == Axis.NS ? new Vector2(0f, n.dir) : new Vector2(n.dir, 0f);

        /// <summary>Is there a gap to turn left across: no oncoming car (or the ego car) reaching the junction
        /// within 4 s, none standing in it.</summary>
        bool LeftClear(Npc n, int k, IPose ego)
        {
            float J = World.RoadPos(k);
            bool Threat(float d, float v)
            {
                if (d < -(World.HALF + World.CAR_HALF_L)) return false; // gone through
                if (v < 0.5f) return d < World.HALF + 1f;             // standing in the junction
                return (d + World.HALF) / v < 4f;
            }
            foreach (var o in npcs)
            {
                if (o == n || o.turning || o.axis != n.axis || o.road != n.road || o.dir != -n.dir) continue;
                if (Threat((J - o.s) * o.dir, o.v)) return false;
            }
            float across = n.axis == Axis.NS ? ego.X : ego.Z, along = n.axis == Axis.NS ? ego.Z : ego.X;
            float dirAlong = n.axis == Axis.NS ? Mathf.Cos(ego.Heading) : Mathf.Sin(ego.Heading);
            if (Mathf.Abs(across - World.RoadPos(n.road)) < World.HALF && dirAlong * -n.dir > 0.7f && Threat((J - along) * -n.dir, Mathf.Abs(ego.V))) return false;
            return true;
        }

        /// <summary>The lane the turn ends in: free from 15 m before the end of the curve to 8 m past it?</summary>
        bool ExitFree(Npc n)
        {
            Axis na = n.axis == Axis.NS ? Axis.EW : Axis.NS;
            var f = Forward(n); var right = new Vector2(-f.y, f.x); var nf = n.turn > 0 ? right : -right;
            int nd = na == Axis.NS ? (nf.y > 0 ? 1 : -1) : (nf.x > 0 ? 1 : -1);
            float exit = World.RoadPos(n.road) + nd * (World.HALF + (n.turn > 0 ? 2f : 0f));
            foreach (var o in npcs)
                if (o != n && o.axis == na && o.road == n.plannedFor && o.dir == nd && o.lane == 0 && (o.s - exit) * nd > -15f && (o.s - exit) * nd < 8f) return false;
            return true;
        }

        void BeginTurn(Npc n)
        {
            int k = n.plannedFor;
            var f = Forward(n); var right = new Vector2(-f.y, f.x); var nf = n.turn > 0 ? right : -right;
            Axis na = n.axis == Axis.NS ? Axis.EW : Axis.NS;
            int nd = na == Axis.NS ? (nf.y > 0 ? 1 : -1) : (nf.x > 0 ? 1 : -1);
            float oldOff = World.LANE_OFFSETS[n.lane], newOff = World.LANE_OFFSETS[0];
            float rOld = World.RoadPos(n.road), rNew = World.RoadPos(k), e = n.turn > 0 ? 2f : 0f;
            float e0 = n.turn > 0 ? 2f : World.LEFT_WAIT - World.HALF; // a left turner starts (and waits) past the crossing
            // Where the two lane lines cross, and the ends of the curve on each, just outside the junction.
            if (n.axis == Axis.NS)
            {
                n.pc = new Vector2(rOld - n.dir * oldOff, rNew + nd * newOff);
                n.p0 = new Vector2(n.pc.x, rNew - n.dir * (World.HALF + e0));
                n.p2 = new Vector2(rOld + nd * (World.HALF + e), n.pc.y);
            }
            else
            {
                n.pc = new Vector2(rNew - nd * newOff, rOld + n.dir * oldOff);
                n.p0 = new Vector2(rNew - n.dir * (World.HALF + e0), n.pc.y);
                n.p2 = new Vector2(n.pc.x, rOld + nd * (World.HALF + e));
            }
            n.exitAxis = na; n.exitDir = nd; n.exitZp = rOld + nd * World.WALK;
            n.turnLen = 0f; var prev = n.p0;
            for (int i = 1; i <= 16; i++) { var p = Bezier(n, i / 16f); n.turnLen += Vector2.Distance(prev, p); prev = p; }
            n.u = 0f; n.turning = true;
        }

        static Vector2 Bezier(Npc n, float u) => (1 - u) * (1 - u) * n.p0 + 2 * u * (1 - u) * n.pc + u * u * n.p2;

        void StepTurn(Npc n, float dt, IPose ego)
        {
            float acc = Idm.Follow(n.v, n.turn > 0 ? 5f : 6.5f, float.PositiveInfinity, 0f);
            float sin = Mathf.Sin(n.heading), cos = Mathf.Cos(n.heading);
            bool Blocks(IPose p)
            {
                float dx = p.X - n.x, dz = p.Z - n.z, ahead = dx * sin + dz * cos, side = -dx * cos + dz * sin;
                return ahead > 0f && ahead < 2f * World.CAR_HALF_L + 2.5f && Mathf.Abs(side) < 2.2f;
            }
            if (Blocks(ego)) acc = -6f;
            foreach (var o in npcs) if (o != n && Blocks(o)) acc = -6f;
            // People on the crossing over the road it turns into: stop short of it.
            if (Autopilot.SomeoneOn(n.exitAxis, n.plannedFor, n.exitZp, people))
            {
                float along = n.exitAxis == Axis.NS ? n.z : n.x;
                float gap = (n.exitZp - n.exitDir * (World.WALK_W / 2f + 2.5f) - along) * n.exitDir - World.CAR_HALF_L;
                if (gap > -1f) acc = Mathf.Min(acc, Autopilot.StopBrake(n.v, Mathf.Max(0f, gap)).accel);
            }
            n.v = Mathf.Max(0f, n.v + acc * dt);
            n.braking = acc < -0.4f || n.v < 0.3f;
            n.u += n.v * dt / Mathf.Max(1f, n.turnLen);
            if (n.u >= 1f)
            {
                Axis na = n.axis == Axis.NS ? Axis.EW : Axis.NS;
                var d = n.p2 - n.pc;
                n.road = n.plannedFor; n.axis = na;
                n.dir = na == Axis.NS ? (d.y > 0 ? 1 : -1) : (d.x > 0 ? 1 : -1);
                n.lane = 0; n.laneFrom = -1; n.laneT = 1f;
                n.s = na == Axis.NS ? n.p2.y : n.p2.x;
                n.turning = false; n.turn = 0; n.plannedFor = -1; turnsDone++;
                n.Place();
                return;
            }
            var pos = Bezier(n, n.u);
            var tangent = 2f * (1f - n.u) * (n.pc - n.p0) + 2f * n.u * (n.p2 - n.pc);
            n.x = pos.x; n.z = pos.y; n.heading = Mathf.Atan2(tangent.x, tangent.y);
            n.s = n.axis == Axis.NS ? pos.y : pos.x; // followers in the old lane still see it until it is gone
        }

        public void Update(float dt, float t, IPose ego)
        {
            foreach (var n in npcs)
            {
                if (n.turning) { StepTurn(n, dt, ego); continue; }
                float acc = Idm.Follow(n.v, n.vmax, float.PositiveInfinity, 0f);
                foreach (var o in npcs)
                {
                    if (o == n || o.axis != n.axis || o.road != n.road || o.dir != n.dir || o.lane != n.lane) continue;
                    float ahead0 = (o.s - n.s) * n.dir;
                    if (ahead0 > 0f && ahead0 < 80f)
                        acc = Mathf.Min(acc, Idm.Follow(n.v, n.vmax, ahead0 - 2f * World.CAR_HALF_L, n.v - o.v));
                }
                float sin = Mathf.Sin(n.heading), cos = Mathf.Cos(n.heading);
                float dx = ego.X - n.x, dz = ego.Z - n.z;
                float ahead = dx * sin + dz * cos;
                float side = -dx * cos + dz * sin;
                // The ego car as a box at any angle: how far it reaches along and across this car's lane. A car
                // standing across the lane (nose on the pavement, tail in the road) blocks it too, though its
                // centre is outside it; before, traffic only saw a car whose centre was in the lane, and ran
                // into one parked nose-in at the kerb.
                float rel = ego.Heading - n.heading;
                const float EGO_L = World.CAR_HALF_L + 0.25f, EGO_W = World.CAR_HALF_W;
                float reachAlong = EGO_L * Mathf.Abs(Mathf.Cos(rel)) + EGO_W * Mathf.Abs(Mathf.Sin(rel));
                float reachAcross = EGO_L * Mathf.Abs(Mathf.Sin(rel)) + EGO_W * Mathf.Abs(Mathf.Cos(rel));
                bool egoBlocks = false;
                // (Not while going round it: the free lane was checked before starting.)
                if (n.laneT >= 1f && ahead + reachAlong > 0f && ahead < 45f && Mathf.Abs(side) < World.CAR_HALF_W + reachAcross + 0.3f)
                {
                    float egoSpeed = Mathf.Max(0f, ego.V * Mathf.Cos(rel));
                    acc = Mathf.Min(acc, Idm.Follow(n.v, n.vmax, ahead - reachAlong - World.CAR_HALF_L, n.v - egoSpeed));
                    egoBlocks = ahead < 25f && Mathf.Abs(ego.V) < 0.5f;
                }
                // Held up behind a car that is not moving: after a few seconds, go round it in the other lane
                // when that lane is free and the stopped car does not reach into it too.
                n.waited = egoBlocks && n.v < 0.5f ? n.waited + dt : 0f;
                if (n.waited > 5f && n.laneT >= 1f)
                {
                    int other = 1 - n.lane;
                    float shiftLat = (World.LANE_OFFSETS[other] - World.LANE_OFFSETS[n.lane]) * (n.axis == Axis.NS ? -n.dir : n.dir);
                    float ox = n.axis == Axis.NS ? n.x + shiftLat : n.x, oz = n.axis == Axis.NS ? n.z : n.z + shiftLat;
                    float oside = -(ego.X - ox) * cos + (ego.Z - oz) * sin;
                    bool free = Mathf.Abs(oside) > World.CAR_HALF_W + reachAcross + 0.5f;
                    foreach (var o in npcs)
                        if (o != n && o.axis == n.axis && o.road == n.road && o.dir == n.dir && o.lane == other && (o.s - n.s) * n.dir > -14f && (o.s - n.s) * n.dir < 30f) free = false;
                    if (free) { n.laneFrom = n.lane; n.lane = other; n.laneT = 0f; n.waited = 0f; }
                }
                if (n.laneT < 1f) n.laneT = Mathf.Min(1f, n.laneT + dt / Npc.CHANGE_TIME);
                // Turning: decided once per junction, 45 m out; right from the kerb lane, left from the inner one.
                if (n.laneT >= 1f)
                    for (int k = 0; k < World.N_ROADS; k++)
                    {
                        float toJunction = (World.RoadPos(k) - n.s) * n.dir;
                        if (toJunction < World.HALF + 6f || toJunction > 45f || k == n.plannedFor) continue;
                        n.plannedFor = k;
                        float pick = turnRng.Next();
                        n.turn = n.lane == 1 && pick < 0.25f ? 1 : n.lane == 0 && pick < 0.2f ? -1 : 0;
                        n.turnWait = 0f;
                    }
                if (n.turn != 0 && n.plannedFor >= 0)
                {
                    float entry = (World.RoadPos(n.plannedFor) - n.dir * (n.turn > 0 ? World.HALF + 2f : World.LEFT_WAIT) - n.s) * n.dir;
                    if (entry < -1f || n.laneT < 1f) n.turn = 0; // overshot, or changed lanes: straight on
                    else
                    {
                        if (entry < 30f) acc = Mathf.Min(acc, Idm.Follow(n.v, n.turn > 0 ? 5f : 6.5f, float.PositiveInfinity, 0f));
                        bool clear = (n.turn > 0 || LeftClear(n, n.plannedFor, ego)) && ExitFree(n);
                        if (!clear && entry < 25f)
                        {
                            acc = Mathf.Min(acc, Idm.Follow(n.v, n.vmax, entry + 2f, n.v));
                            if (n.v < 0.3f) { if (n.turnWait == 0f && n.turn < 0) leftWaits++; n.turnWait += dt; }
                        }
                        if (clear && entry < 0.4f) { BeginTurn(n); continue; }
                    }
                }
                float dist = float.PositiveInfinity; int cross = -1;
                for (int k = 0; k < World.N_ROADS; k++)
                {
                    float d = (World.RoadPos(k) - n.dir * World.STOP_DIST - n.s) * n.dir - World.CAR_HALF_L;
                    if (d > -0.3f && d < dist) { dist = d; cross = k; }
                }
                if (cross >= 0 && dist < 70f)
                {
                    Light state = n.axis == Axis.NS ? Signals.State(n.road, cross, Axis.NS, t) : Signals.State(cross, n.road, Axis.EW, t);
                    bool canStop = dist > n.v * n.v / 7f;
                    if (state == Light.Red || (state == Light.Yellow && canStop))
                        acc = Mathf.Min(acc, Idm.Follow(n.v, n.vmax, dist + 1.5f, n.v));
                }
                float zebra = Autopilot.ZebraStop(n.axis, n.road, n.dir, n.s, people);
                if (zebra < 60f) acc = Mathf.Min(acc, Idm.Follow(n.v, n.vmax, Mathf.Max(0f, zebra) + 1.5f, n.v));
                acc = Mathf.Max(-9f, acc);
                n.braking = acc < -0.4f || n.v < 0.3f;
                n.v = Mathf.Max(0f, n.v + acc * dt);
                n.s += n.dir * n.v * dt;
                if (n.dir > 0 && n.s > World.HI) n.s = World.LO;
                if (n.dir < 0 && n.s < World.LO) n.s = World.HI;
                n.Place();
            }
        }
    }

    /// <summary>The car the autopilot (later the AI) drives. Kinematic bicycle model, as in src/vehicle.ts.</summary>
    public class Ego : IPose
    {
        const float WHEELBASE = 2.9f, MAX_FORWARD = 42f;
        public float x, z, heading, v, steer, accel;
        public float X => x; public float Z => z; public float Heading => heading; public float V => v;

        public void Place(float px, float pz, float h, float speed = 0f)
        {
            x = px; z = pz; heading = h; v = speed; steer = 0f; accel = 0f;
        }

        public void Update(float dt, Command cmd)
        {
            float maxSteer = 0.6f / (1f + Mathf.Pow(Mathf.Abs(v) / 14f, 2));
            float rate = 1.8f * dt;
            float power = 5f * (1f - v / MAX_FORWARD);
            steer += Mathf.Clamp(Mathf.Clamp(cmd.steer, -maxSteer, maxSteer) - steer, -rate, rate);
            accel = Mathf.Clamp(cmd.accel, -9.5f, power);
            // Reverse only when asked for (a person driving); otherwise braking stops at zero.
            float nv = v + accel * dt;
            if (cmd.reverse) v = Mathf.Max(-5f, nv);
            else if (v < 0f) v = Mathf.Min(0f, nv);
            else v = Mathf.Max(0f, nv);
            heading += v / WHEELBASE * Mathf.Tan(steer) * dt;
            x += Mathf.Sin(heading) * v * dt;
            z += Mathf.Cos(heading) * v * dt;
        }
    }

    /// <summary>People walking up and down the pavements, in simulator space. Each walks to the end of its stretch
    /// and back, placed from sim time alone; one the car hits stands still from then on.</summary>
    public partial class Walkers
    {
        public const float RADIUS = 0.3f;
        public class Walker
        {
            public float ax, az, bx, bz, len, speed, phase;
            public bool stopped, active = true; public float stoppedAt;
            public float x, z, heading, step; // where it is now, and how far it has walked (for the stride)
            // Someone who crosses at a mid-block zebra: waits on one side, crosses when no car is too close to
            // stop, waits, comes back. State 0 and 2 waiting, 1 and 3 crossing.
            public bool crosser; public Axis axis; public int road, state; public float zp, wait, timer;
            /// <summary>For someone at a junction crossing: the junction (along the crossed road), else -1. They
            /// only step out in the first seconds of the walk phase (the cross road's green).</summary>
            public int junction = -1;
            /// <summary>Someone who runs out without looking (tests): no waiting for a gap or the lights.</summary>
            public bool darter;
            public bool OnCrossing => crosser && (state == 1 || state == 3);
        }
        public readonly List<Walker> all = new List<Walker>();
        public readonly List<Walker> crossers = new List<Walker>();
        /// <summary>Asked before someone steps onto a zebra: is every car far enough off to stop?</summary>
        public System.Func<Walker, bool> clearToCross;
        float lastTime;

        /// <summary>Lays out one or two people on most block sides, each on a line along the pavement kept clear of
        /// the trees, posts, walls and parked cars in `obstacles`.</summary>
        /// <summary>How far round its stretch (a fraction of the out-and-back) every walker is moved on, so each
        /// time of day finds people elsewhere. A fixed number of seconds could bring someone back to nearly the same spot.</summary>
        public float shift;

        /// <summary>Different people about for each time of day and weather; half of them stay in when it rains
        /// or after dark.</summary>
        public void SetMood(int mood, bool fewer)
        {
            shift = Mathf.Repeat(mood * 0.37f, 1f);
            for (int i = 0; i < all.Count; i++) all[i].active = !fewer || i % 2 == 0;
        }

        readonly uint salt;

        /// <param name="salt">0 for the usual people (tests); anything else, other people in other places.</param>
        public Walkers(List<Rect> obstacles, List<Rect> keepOff = null, uint salt = 0)
        {
            this.salt = salt;
            if (keepOff != null) { obstacles = new List<Rect>(obstacles); obstacles.AddRange(keepOff); }
            var rnd = new Rng(5153u + salt);
            const float END = 4f;
            float[] ins = { 3.4f, 3.1f, 2.8f }; // metres in from the kerb, the wider pavement first (clear of the parking bays)
            for (int i = 0; i < World.N_ROADS - 1; i++)
                for (int j = 0; j < World.N_ROADS - 1; j++)
                {
                    float cx = World.RoadPos(i) + World.HALF + World.BLOCK / 2, cz = World.RoadPos(j) + World.HALF + World.BLOCK / 2;
                    float t = World.BLOCK / 2 - END;
                    for (int side = 0; side < 4; side++)
                    {
                        float many = rnd.Next(); // about 2.2 a side: the streets of flats still looked empty at 1.7
                        int count = many < 0.05f ? 0 : many < 0.25f ? 1 : many < 0.6f ? 2 : many < 0.88f ? 3 : 4;
                        for (int n = 0; n < count; n++)
                        {
                            float speed = 1.1f + rnd.Next() * 0.5f, phase = rnd.Next() * 200f, pick = rnd.Next();
                            // Best line: the longest clear run over the candidate offsets.
                            Vector2 bestA = default, bestB = default; float bestLen = 0f;
                            foreach (float inset in ins)
                            {
                                float e = World.BLOCK / 2 - inset + (n == 1 ? -0.0f : 0f);
                                Vector2 a, b;
                                switch (side)
                                {
                                    case 0: a = new Vector2(cx - t, cz - e); b = new Vector2(cx + t, cz - e); break;
                                    case 1: a = new Vector2(cx - t, cz + e); b = new Vector2(cx + t, cz + e); break;
                                    case 2: a = new Vector2(cx - e, cz - t); b = new Vector2(cx - e, cz + t); break;
                                    default: a = new Vector2(cx + e, cz - t); b = new Vector2(cx + e, cz + t); break;
                                }
                                var near = new List<Rect>();
                                foreach (var r in obstacles)
                                    if (r.xMax > Mathf.Min(a.x, b.x) - 1f && r.xMin < Mathf.Max(a.x, b.x) + 1f && r.yMax > Mathf.Min(a.y, b.y) - 1f && r.yMin < Mathf.Max(a.y, b.y) + 1f)
                                        near.Add(r);
                                float total = Vector2.Distance(a, b), runStart = 0f;
                                for (float d = 0f; d <= total + 0.01f; d += 0.4f)
                                {
                                    var p = Vector2.Lerp(a, b, d / total);
                                    bool clear = true;
                                    foreach (var r in near)
                                        if (p.x > r.xMin - RADIUS - 0.15f && p.x < r.xMax + RADIUS + 0.15f && p.y > r.yMin - RADIUS - 0.15f && p.y < r.yMax + RADIUS + 0.15f) { clear = false; break; }
                                    if (!clear || d + 0.4f > total + 0.01f)
                                    {
                                        float end = clear ? d : d - 0.4f;
                                        if (end - runStart > bestLen + 0.5f)
                                        {
                                            bestLen = end - runStart;
                                            bestA = Vector2.Lerp(a, b, runStart / total); bestB = Vector2.Lerp(a, b, end / total);
                                        }
                                        runStart = d + 0.4f;
                                    }
                                }
                                if (bestLen > total - 0.5f) break; // the whole side is clear
                            }
                            if (bestLen < 8f) continue;
                            // Two on one side keep to slightly different lines.
                            var across = side < 2 ? new Vector2(0f, 1f) : new Vector2(1f, 0f);
                            var shift = across * ((pick - 0.5f) * 0.3f);
                            all.Add(new Walker { ax = bestA.x + shift.x, az = bestA.y + shift.y, bx = bestB.x + shift.x, bz = bestB.y + shift.y, len = bestLen, speed = speed, phase = phase });
                        }
                    }
                }
            AddCrossers();
        }

        public void Update(float time)
        {
            float dt = Mathf.Clamp(time - lastTime, 0f, 0.5f); lastTime = time;
            foreach (var w in all)
            {
                if (w.stopped || !w.active) continue;
                if (w.crosser) { Cross(w, dt); continue; }
                float d = time * w.speed + w.phase + shift * 2f * w.len;
                float lap = Mathf.Repeat(d, 2f * w.len);
                bool back = lap > w.len;
                float along = back ? 2f * w.len - lap : lap;
                w.x = w.ax + (w.bx - w.ax) * (along / w.len);
                w.z = w.az + (w.bz - w.az) * (along / w.len);
                float dx = (w.bx - w.ax) * (back ? -1f : 1f), dz = (w.bz - w.az) * (back ? -1f : 1f);
                w.heading = Mathf.Atan2(dx, dz);
                w.step = d;
            }
        }
    }

    public partial class Walkers
    {
        void AddCrossers()
        {
            var rnd = new Rng(6619u + salt);
            foreach (Axis axis in new[] { Axis.NS, Axis.EW })
                for (int road = 0; road < World.N_ROADS; road++)
                    for (int span = 0; span < World.N_ROADS - 1; span++)
                    {
                        if (!World.MidZebra(axis, road, span)) continue;
                        int count = rnd.Next() < 0.4f ? 2 : 1;
                        for (int n = 0; n < count; n++)
                        {
                            float r = World.RoadPos(road), zp = World.ZebraPos(span) + (n == 0 ? -0.5f : 0.5f), e = World.HALF + 1.2f;
                            var w = new Walker
                            {
                                crosser = true, axis = axis, road = road, zp = zp,
                                speed = 1.2f + rnd.Next() * 0.3f, wait = 8f + rnd.Next() * 14f, phase = rnd.Next() * 200f,
                                state = rnd.Next() < 0.5f ? 0 : 2, timer = rnd.Next() * 20f,
                            };
                            if (axis == Axis.NS) { w.ax = r - e; w.az = zp; w.bx = r + e; w.bz = zp; }
                            else { w.ax = zp; w.az = r - e; w.bx = zp; w.bz = r + e; }
                            w.len = 2f * e;
                            Place(w, w.state == 0 ? 0f : 1f, w.state == 0);
                            all.Add(w); crossers.Add(w);
                        }
                    }
            // People at the junction crossings, crossing with the lights: one at about every third crossing.
            foreach (Axis axis in new[] { Axis.NS, Axis.EW })
                for (int road = 0; road < World.N_ROADS; road++)
                    for (int k = 0; k < World.N_ROADS; k++)
                        foreach (int side in new[] { -1, 1 })
                        {
                            if (rnd.Next() > 0.35f) continue;
                            float r = World.RoadPos(road), zp = World.RoadPos(k) + side * World.WALK, e = World.HALF + 1.2f;
                            var w = new Walker
                            {
                                crosser = true, axis = axis, road = road, zp = zp, junction = k,
                                speed = 1.35f + rnd.Next() * 0.3f, wait = 3f + rnd.Next() * 20f, phase = rnd.Next() * 200f,
                                state = rnd.Next() < 0.5f ? 0 : 2, timer = rnd.Next() * 20f,
                            };
                            if (axis == Axis.NS) { w.ax = r - e; w.az = zp; w.bx = r + e; w.bz = zp; }
                            else { w.ax = zp; w.az = r - e; w.bx = zp; w.bz = r + e; }
                            w.len = 2f * e;
                            Place(w, w.state == 0 ? 0f : 1f, w.state == 0);
                            all.Add(w); crossers.Add(w);
                        }
        }

        static void Place(Walker w, float f, bool towardsB)
        {
            w.x = Mathf.Lerp(w.ax, w.bx, f); w.z = Mathf.Lerp(w.az, w.bz, f);
            w.heading = towardsB ? Mathf.Atan2(w.bx - w.ax, w.bz - w.az) : Mathf.Atan2(w.ax - w.bx, w.az - w.bz);
        }

        void Cross(Walker w, float dt)
        {
            w.timer += dt;
            if (w.state == 0 || w.state == 2)
            {
                Place(w, w.state == 0 ? 0f : 1f, w.state == 0);
                w.step = 0f; // feet together
                if (w.darter) { if (w.timer > w.wait) { w.state++; w.timer = 0f; } return; }
                bool walkSignal = w.junction < 0 || Signals.Phase(w.road, w.junction, w.axis == Axis.NS ? Axis.EW : Axis.NS, lastTime) < 4f;
                if (w.timer > w.wait && walkSignal && (clearToCross == null || clearToCross(w))) { w.state++; w.timer = 0f; }
                return;
            }
            float f = Mathf.Clamp01(w.timer * w.speed / w.len);
            Place(w, w.state == 1 ? f : 1f - f, w.state == 1);
            w.step = w.timer * w.speed;
            if (f >= 1f) { w.state = (w.state + 1) % 4; w.timer = 0f; }
        }
    }

    /// <summary>Runs the world: lights, traffic and the ego car driven by the autopilot.</summary>
    public class Simulation
    {
        public readonly Ego ego = new Ego();
        public readonly Traffic traffic;
        public Route route;
        public float time;
        public Command lastCommand;
        /// <summary>True when a person drives with the keyboard; manualCommand is then used instead of the autopilot.</summary>
        public bool manual;
        public Command manualCommand;
        public int redRuns;
        /// <summary>Crashes into buildings or other cars, and the sim time of the last one.</summary>
        public int crashes;
        public float lastCrash = -99f;
        public string lastCrashWhat = "";
        /// <summary>Half length and width of the car being driven (the detailed model is a little longer).</summary>
        public float egoHalfL = World.CAR_HALF_L, egoHalfW = World.CAR_HALF_W;
        /// <summary>Solid things in the city (building walls, tree trunks, posts) as simulator-space
        /// rectangles: x, z of the low corner and their sizes. Filled in by the city builder.</summary>
        public readonly List<Rect> obstacles = new List<Rect>();
        /// <summary>People on the pavements, set up once the city is built (they keep clear of its obstacles).</summary>
        public Walkers people;
        /// <summary>How hard the last crash was, in m/s.</summary>
        public float lastCrashSpeed;
        /// <summary>The solid thing last touched, and the one hit in the last counted crash.</summary>
        public Rect lastBlocked, lastCrashRect;
        public float lastCrashX, lastCrashZ, lastCrashHeading;
        /// <summary>When a wheel last went over a kerb, and how fast.</summary>
        public float lastBump = -99f, lastBumpSpeed;
        bool[] kerbWheel = new bool[4];

        /// <summary>Does a car at (x, z, heading) touch a solid thing? Name of what it touches, or null.</summary>
        public string Blocked(float x, float z, float heading)
        {
            float reach = egoHalfL + 1f;
            foreach (var r in obstacles)
            {
                if (x + reach < r.xMin || x - reach > r.xMax || z + reach < r.yMin || z - reach > r.yMax) continue;
                if (World.Overlap(x, z, heading, egoHalfL, egoHalfW, r.center.x, r.center.y, 0f, r.height / 2f, r.width / 2f))
                {
                    lastBlocked = r;
                    return r.width * r.height > 4f ? "a building" : r.width < 0.45f ? "a post" : "a tree";
                }
            }
            return null;
        }
        /// <summary>The car's pose before the last step, for smooth drawing between steps.</summary>
        public float prevX, prevZ, prevHeading;
        readonly Rng rnd;
        string lastRedKey = "";

        /// <summary>The defaults give the one city the tests know; other seeds (each Play) give other traffic, other
        /// turns and another start.</summary>
        public Simulation(uint trafficSeed = 42, uint pilotSeed = 7)
        {
            // The web simulator starts here: right-hand lane of the third north-south road.
            PlaceEgo(World.RoadPos(2) - World.LANE_OFFSETS[0], World.RoadPos(2) + 25f, 0f);
            bool usual = trafficSeed == 42 && pilotSeed == 7;
            traffic = new Traffic(new Rng(trafficSeed), 2, ego, usual ? 0u : trafficSeed);
            rnd = new Rng(pilotSeed);
            turnRnd = new Rng(usual ? 5521u : pilotSeed * 2654435761u + 5521u);
            route = new Route { axis = Axis.NS, road = 2, dir = 1, lane = 0 };
        }

        public void Step(float dt)
        {
            time += dt;
            if (manual)
            {
                // Off the city, or on the far side of a building: put the car back on a road.
                if (Mathf.Abs(ego.x) > World.HI + 40f || Mathf.Abs(ego.z) > World.HI + 40f) Respawn();
                lastCommand = manualCommand;
            }
            else
            {
                if (route.PastEnd(ego)) Respawn();
                PlanEgoTurn();
                Autopilot.Seen = CanSee;
                Autopilot.Caution = Caution;
                lastCommand = Autopilot.Expert(ego, route, traffic.npcs, time, people, plan);
            }
            prevX = ego.x; prevZ = ego.z; prevHeading = ego.heading;
            ego.Update(dt, lastCommand);
            if (!manual) FollowTurn(dt);
            traffic.Update(dt, time, ego);
            people?.Update(time);
            Collide();
            Kerbs();

            var stop = route.NextStop(route.Along(ego.x, ego.z), -2f);
            if (stop.cross >= 0 && stop.dist < 0f && stop.dist > -2f && route.LightAt(stop.cross, time) == Light.Red)
            {
                string key = route.axis + ":" + route.road + ":" + stop.cross + ":" + route.dir;
                if (key != lastRedKey) { redRuns++; lastRedKey = key; }
            }
        }

        void PlaceEgo(float x, float z, float h, float speed = 0f)
        {
            ego.Place(x, z, h, speed);
            prevX = x; prevZ = z; prevHeading = h;
        }

        /// <summary>Wheels going up or down a kerb jolt the car and cost it some speed.</summary>
        void Kerbs()
        {
            float sin = Mathf.Sin(ego.heading), cos = Mathf.Cos(ego.heading);
            int k = 0; bool bump = false;
            foreach (var (a, b) in new[] { (1.45f, 0.8f), (1.45f, -0.8f), (-1.45f, 0.8f), (-1.45f, -0.8f) })
            {
                bool up = World.Ground(ego.x + sin * a + cos * b, ego.z + cos * a - sin * b) > 0f;
                if (up != kerbWheel[k]) bump = true;
                kerbWheel[k++] = up;
            }
            if (!bump || Mathf.Abs(ego.v) < 0.5f) return;
            if (time - lastBump > 0.15f) { lastBumpSpeed = Mathf.Abs(ego.v); lastBump = time; ego.v *= 0.88f; }
        }

        /// <summary>Stops the car where it was if it has run into a building lot or another car.</summary>
        /// <summary>Would the car at this pose touch anything solid: a wall, a trunk, a car or a person?</summary>
        bool Touches(float x, float z, float heading)
        {
            var keep = lastBlocked;
            bool hit = Blocked(x, z, heading) != null;
            lastBlocked = keep;
            if (!hit)
                foreach (var n in traffic.npcs)
                    if (World.Overlap(x, z, heading, egoHalfL, egoHalfW, n.x, n.z, n.heading, World.CAR_HALF_L, World.CAR_HALF_W)) { hit = true; break; }
            if (!hit && people != null)
                foreach (var w in people.all)
                    if (w.active && World.Overlap(x, z, heading, egoHalfL, egoHalfW, w.x, w.z, 0f, Walkers.RADIUS, Walkers.RADIUS)) { hit = true; break; }
            return hit;
        }

        void Collide()
        {
            string what = Blocked(ego.x, ego.z, ego.heading);
            Rect touched = lastBlocked;
            if (what == null)
                foreach (var n in traffic.npcs)
                    if (World.Overlap(ego.x, ego.z, ego.heading, egoHalfL, egoHalfW, n.x, n.z, n.heading, World.CAR_HALF_L, World.CAR_HALF_W))
                    {
                        what = "a car";
                        n.v = 0f;
                        break;
                    }
            if (what == null && people != null)
                foreach (var w in people.all)
                    if (w.active && World.Overlap(ego.x, ego.z, ego.heading, egoHalfL, egoHalfW, w.x, w.z, 0f, Walkers.RADIUS, Walkers.RADIUS))
                    {
                        what = "a person";
                        w.stopped = true; w.stoppedAt = time;
                        break;
                    }
            if (what == null) return;
            // Back to the last free pose, then forward again as far as is still free (a few halvings of the
            // step), so the car stops against what it hit rather than up to a step short of it; then a small
            // rebound away from it.
            float nx = ego.x, nz = ego.z, nh = ego.heading, turn = Mathf.DeltaAngle(prevHeading * Mathf.Rad2Deg, nh * Mathf.Rad2Deg) * Mathf.Deg2Rad;
            float lo = 0f, hi = 1f;
            for (int it = 0; it < 5; it++)
            {
                float m = (lo + hi) / 2f;
                if (Touches(Mathf.Lerp(prevX, nx, m), Mathf.Lerp(prevZ, nz, m), prevHeading + turn * m)) hi = m; else lo = m;
            }
            ego.x = Mathf.Lerp(prevX, nx, lo); ego.z = Mathf.Lerp(prevZ, nz, lo); ego.heading = prevHeading + turn * lo;
            float hit = ego.v;
            // Count real impacts, not every step spent pushing against a wall.
            if (Mathf.Abs(hit) > 1.5f)
            {
                crashes++; lastCrash = time; lastCrashWhat = what; lastCrashSpeed = Mathf.Abs(hit);
                lastCrashRect = what == "a car" || what == "a person" ? default : touched;
                lastCrashX = ego.x; lastCrashZ = ego.z; lastCrashHeading = ego.heading;
            }
            float back = Mathf.Clamp(hit * 0.04f, -0.3f, 0.3f);
            float bx = ego.x - Mathf.Sin(ego.heading) * back, bz = ego.z - Mathf.Cos(ego.heading) * back;
            if (Mathf.Abs(back) > 0.01f && Blocked(bx, bz, ego.heading) == null) { ego.x = bx; ego.z = bz; }
            ego.v = Mathf.Abs(hit) > 1.5f ? -0.2f * hit : 0f;
            ego.accel = 0f;
        }

        /// <summary>Moves the car to a random free spot on a random lane, as src/pilot.ts does.</summary>
        /// <summary>May this person step onto their zebra now: is every car on that road either stopped short
        /// of it, past it, or far enough off to stop gently (3 m/s², a second to react, 3 m to spare)?</summary>
        /// <summary>Is the line from the driver's seat to this person clear of solid things (parked cars, trunks,
        /// walls)? Flat: a parked car hides someone of any height behind it, as a van would.</summary>
        /// <summary>Driving in the kerb lane past parked cars (within 20 m ahead) while someone is in sight
        /// on that side within 25 m: slow to 8.5 m/s and keep 0.35 m further from the row.</summary>
        public (float cap, float shift) Caution(Route r, float s)
        {
            if (r.lane != 1) return (float.PositiveInfinity, 0f);
            float centre = r.LaneCentre();
            float kerb = Mathf.Sign(r.Across(r.Point(s, -1f).x, r.Point(s, -1f).y) - centre); // the side the bays are on
            bool parked = false;
            foreach (var o in obstacles)
            {
                // Car sized: 3.5 m or more along the road, 1.5 m or more across (posts and trees are smaller).
                float along = r.axis == Axis.NS ? o.height : o.width, across = r.axis == Axis.NS ? o.width : o.height;
                if (along < 3.5f || across < 1.5f || along > 7f) continue;
                float off = (r.Across(o.center.x, o.center.y) - centre) * kerb;
                float ahead = (r.Along(o.center.x, o.center.y) - s) * r.dir;
                if (off > 2f && off < 4f && ahead > -4f && ahead < 20f) { parked = true; break; }
            }
            if (!parked) return (float.PositiveInfinity, 0f);
            // Past parked cars always a little off the row: someone stepping out shows sooner. Slower only with people about.
            if (people == null) return (float.PositiveInfinity, Autopilot.CAUTION_SHIFT);
            foreach (var w in people.all)
            {
                if (!w.active) continue;
                float off = (r.Across(w.x, w.z) - centre) * kerb;
                float ahead = (r.Along(w.x, w.z) - s) * r.dir;
                if (off > -1f && off < 9f && ahead > 0f && ahead < 25f && CanSee(w, true)) return (Autopilot.CAUTION_SPEED, Autopilot.CAUTION_SHIFT);
            }
            return (float.PositiveInfinity, Autopilot.CAUTION_SHIFT);
        }

        /// <summary>Whether the driver can see the person. overCars: a standing adult's head shows over a
        /// parked saloon, so for noticing people about, car-sized things hide no one.</summary>
        public bool CanSee(Walkers.Walker w) => CanSee(w, false);
        public bool CanSee(Walkers.Walker w, bool overCars)
        {
            float sn = Mathf.Sin(ego.heading), cs = Mathf.Cos(ego.heading);
            float ax = ego.x + sn * 0.3f + cs * 0.35f, az = ego.z + cs * 0.3f - sn * 0.35f; // the driver sits left of centre
            float bx = w.x, bz = w.z;
            float minX = Mathf.Min(ax, bx), maxX = Mathf.Max(ax, bx), minZ = Mathf.Min(az, bz), maxZ = Mathf.Max(az, bz);
            foreach (var r in obstacles)
            {
                if (r.xMax < minX || r.xMin > maxX || r.yMax < minZ || r.yMin > maxZ) continue;
                if (r.width < 0.3f && r.height < 0.3f) continue; // thin posts hide no one
                if (overCars && Mathf.Max(r.width, r.height) < 7f && Mathf.Min(r.width, r.height) < 2.6f) continue;
                if (r.Contains(new Vector2(bx, bz))) continue;
                // Liang-Barsky: does the segment cross the rectangle?
                float t0 = 0f, t1 = 1f, dx = bx - ax, dz = bz - az;
                bool hit = true;
                foreach (var (p, q) in new[] { (-dx, ax - r.xMin), (dx, r.xMax - ax), (-dz, az - r.yMin), (dz, r.yMax - az) })
                {
                    if (Mathf.Abs(p) < 1e-6f) { if (q < 0f) { hit = false; break; } continue; }
                    float t = q / p;
                    if (p < 0f) { if (t > t1) { hit = false; break; } if (t > t0) t0 = t; }
                    else { if (t < t0) { hit = false; break; } if (t < t1) t1 = t; }
                }
                if (hit && t0 < t1) return false;
            }
            return true;
        }

        public bool ClearToCross(Walkers.Walker w)
        {
            bool Safe(IPose c)
            {
                float across = w.axis == Axis.NS ? c.X : c.Z, along = w.axis == Axis.NS ? c.Z : c.X;
                if (Mathf.Abs(across - World.RoadPos(w.road)) > World.HALF + 0.5f) return true;
                float dirAlong = w.axis == Axis.NS ? Mathf.Cos(c.Heading) : Mathf.Sin(c.Heading);
                float vAlong = c.V * dirAlong, v = Mathf.Abs(vAlong);
                float gap = w.zp - along;
                if (v < 0.3f) return Mathf.Abs(gap) > World.CAR_HALF_L + World.ZEBRA_W / 2f + 0.5f;
                float d = gap * Mathf.Sign(vAlong) - World.CAR_HALF_L - World.ZEBRA_W / 2f;
                if (d < -(2f * World.CAR_HALF_L + World.ZEBRA_W)) return true; // gone past
                if (d < 0f) return false;                                     // on it
                return d > v * v / 6f + v + 3f;
            }
            if (!Safe(ego)) return false;
            foreach (var n in traffic.npcs) if (!Safe(n)) return false;
            return true;
        }

        /// <summary>The ego's turns: decided 45 m before each junction, as the traffic does (left from the inner
        /// lane, right from the kerb lane, a third of the time each); off in tests that need it straight.</summary>
        public readonly TurnPlan plan = new TurnPlan();
        public bool egoTurns = true;
        public int turnsTaken;
        readonly Rng turnRnd;

        void PlanEgoTurn()
        {
            if (!egoTurns || plan.active) return;
            float s = route.Along(ego.x, ego.z);
            for (int k = 0; k < World.N_ROADS; k++)
            {
                float toJ = (World.RoadPos(k) - s) * route.dir;
                if (toJ < World.HALF + 6f || toJ > 45f || k == plan.at) continue;
                float pick = turnRnd.Next();
                Autopilot.PlanTurn(plan, route, k, route.lane == 1 && pick < 0.33f ? 1 : route.lane == 0 && pick < 0.33f ? -1 : 0);
            }
        }

        void FollowTurn(float dt)
        {
            if (plan.turn == 0) return;
            if (!plan.active)
            {
                if (ego.v < 0.3f && plan.turn < 0) plan.waited += dt;
                if (plan.go) plan.active = true;
                else if ((route.Along(plan.p0.x, plan.p0.y) - route.Along(ego.x, ego.z)) * route.dir < -3f) plan.turn = 0; // missed it
                return;
            }
            // Done once past the end of the curve along the new road.
            if ((plan.next.Along(ego.x, ego.z) - plan.next.Along(plan.p2.x, plan.p2.y)) * plan.next.dir > 0f)
            {
                route = plan.next; plan.active = false; plan.turn = 0; plan.go = false; plan.at = -1; turnsTaken++;
            }
        }

        /// <summary>A random start on a road inside the city (the outskirts are empty), for a new Play.</summary>
        public void StartSomewhere()
        {
            for (int i = 0; i < 60; i++)
            {
                Respawn();
                float s = route.Along(ego.x, ego.z);
                if (s > 10f && s < World.CITY - 10f) return;
            }
        }

        public void Respawn()
        {
            for (int attempt = 0; attempt < 200; attempt++)
            {
                var r = new Route
                {
                    axis = rnd.Next() < 0.5f ? Axis.NS : Axis.EW,
                    road = Mathf.FloorToInt(rnd.Next() * World.N_ROADS),
                    dir = rnd.Next() < 0.5f ? 1 : -1,
                    lane = rnd.Next() < 0.5f ? 0 : 1,
                };
                float fromStart = 15f + rnd.Next() * (World.HI - World.LO - 140f);
                float s = r.dir > 0 ? World.LO + fromStart : World.HI - fromStart;
                bool inJunction = false;
                for (int k = 0; k < World.N_ROADS; k++) if (Mathf.Abs(s - World.RoadPos(k)) < World.STOP_DIST + 1f) inJunction = true;
                if (inJunction) continue;
                Vector2 at = r.Point(s);
                bool blocked = false;
                foreach (var n in traffic.npcs) if (Vector2.Distance(new Vector2(n.x, n.z), at) < 18f) blocked = true;
                if (blocked) continue;
                float room = r.NextStop(s).dist - 4f;
                if (room < 30f) continue;
                float v = Mathf.Min(rnd.Next() * Autopilot.CRUISE_SPEED, Mathf.Sqrt(2f * 1.5f * room));
                PlaceEgo(at.x, at.y, r.Heading(), v);
                route = r;
                plan.at = -1; plan.turn = 0; plan.active = false; plan.go = false;
                return;
            }
        }
    }
}
