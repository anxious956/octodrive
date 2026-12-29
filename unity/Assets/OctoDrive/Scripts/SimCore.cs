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
        public const float STOP_DIST = HALF + 6.8f; // 1.4 m short of the crossing
        /// <summary>The ego car, an E63: 4.94 m long. (It was taken for 4.50 m, as the traffic's cars are, everywhere but in the
        /// game's own collisions: the autopilot had 22 cm less in front of it than it reckoned, and no test showed it.)</summary>
        public const float CAR_HALF_L = 2.47f;
        /// <summary>A saloon of the traffic: 4.50 m.</summary>
        public const float NPC_HALF_L = 2.25f;
        public const float CAR_HALF_W = 0.95f;
        public const float LO = -EXT + 10f;
        public const float HI = CITY + EXT - 10f;

        public static float RoadPos(int k) => k * PITCH;

        /// <summary>Junction crossings: centre this far from the junction centre, this wide. A left turner waits
        /// with its centre LEFT_WAIT from the junction centre, its back clear of the crossing.</summary>
        public const float WALK = HALF + 4f, WALK_W = 2.8f, LEFT_WAIT = 6.0f; // crossings 4 m back from the junction's mouth, as in town: a car turning right or waiting has room off them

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

        /// <summary>Speed limits, m/s: 50 km/h in town, 30 by a school. A school is by some of the zebras; its
        /// stretch starts at the signs SIGN_AT past the junction (a "school crossing" triangle over a 30) and runs
        /// to the next junction, where a 50 stands again.</summary>
        public const float LIMIT_TOWN = 50f / 3.6f, LIMIT_SCHOOL = 30f / 3.6f, SIGN_AT = HALF + 10f;
        public static bool School(Axis axis, int road, int span) =>
            MidZebra(axis, road, span) && (road * 2 + span + (axis == Axis.NS ? 0 : 1)) % 3 == 0;
        /// <summary>A school by a school stretch: block (i, j) beside it, the gate in its fence facing the zebra at
        /// (gx, gz), (nx, nz) the way out of the gate to the road. The block is the one on the right going up the
        /// road (the other one at the city's edge); a corner block may front two stretches, with a gate on each.</summary>
        /// <summary>Corner kiosks (büfe) on the pavement by two side roads' lines at junctions with no lights, on
        /// the right going in: from the line they hide the main road from about 25 m to 60 m out, so a car there has
        /// to roll up past the line (short of the crossing) to see. (i, j) the junction, the side road's direction.</summary>
        public static readonly (int i, int j, int dir)[] KIOSKS = { (2, 1, 1), (1, 3, 1) };
        public const float KIOSK_U0 = 1f, KIOSK_U1 = 4.5f, KIOSK_W0 = 7.5f, KIOSK_W1 = 11f, KIOSK_H = 2.9f;
        /// <summary>The kiosks' footprints (u: from the side road's kerb along the main road; w: from the main
        /// road's kerb back along the side road).</summary>
        public static List<Rect> Kiosks()
        {
            var list = new List<Rect>();
            foreach (var k in KIOSKS)
            {
                int u = Signals.UnlitIndex(k.i, k.j); if (u < 0) continue;
                Axis minor = Signals.UNLIT[u].major == Axis.NS ? Axis.EW : Axis.NS;
                float X = RoadPos(k.i), Z = RoadPos(k.j);
                float a0, a1, b0, b1; // x range, z range
                if (minor == Axis.NS)
                {   // going dz = dir: right is -dir in x; before the junction is -dir in z
                    a0 = X - k.dir * (HALF + KIOSK_U0); a1 = X - k.dir * (HALF + KIOSK_U1);
                    b0 = Z - k.dir * (HALF + KIOSK_W0); b1 = Z - k.dir * (HALF + KIOSK_W1);
                }
                else
                {   // going dx = dir: right is +dir in z; before the junction is -dir in x
                    b0 = Z + k.dir * (HALF + KIOSK_U0); b1 = Z + k.dir * (HALF + KIOSK_U1);
                    a0 = X - k.dir * (HALF + KIOSK_W0); a1 = X - k.dir * (HALF + KIOSK_W1);
                }
                list.Add(Rect.MinMaxRect(Mathf.Min(a0, a1), Mathf.Min(b0, b1), Mathf.Max(a0, a1), Mathf.Max(b0, b1)));
            }
            return list;
        }

        public struct SchoolSite { public Axis axis; public int road, span, i, j; public float gx, gz, nx, nz; }
        public const float SCHOOL_FENCE = 5.8f; // from the block's edge
        static List<SchoolSite> schools;
        public static List<SchoolSite> Schools()
        {
            if (schools != null) return schools;
            schools = new List<SchoolSite>();
            foreach (Axis axis in new[] { Axis.NS, Axis.EW })
                for (int road = 0; road < N_ROADS; road++)
                    for (int span = 0; span < N_ROADS - 1; span++)
                    {
                        if (!School(axis, road, span)) continue;
                        var site = new SchoolSite { axis = axis, road = road, span = span };
                        float edge = RoadPos(road), z = ZebraPos(span);
                        if (axis == Axis.NS)
                        {
                            site.i = road - 1 >= 0 ? road - 1 : road; site.j = span;
                            float side = site.i == road - 1 ? -1f : 1f;
                            site.gx = edge + side * (HALF + SCHOOL_FENCE); site.gz = z; site.nx = -side; site.nz = 0f;
                        }
                        else
                        {
                            site.j = road <= N_ROADS - 2 ? road : road - 1; site.i = span;
                            float side = site.j == road ? 1f : -1f;
                            site.gz = edge + side * (HALF + SCHOOL_FENCE); site.gx = z; site.nz = -side; site.nx = 0f;
                        }
                        schools.Add(site);
                    }
            return schools;
        }
        public static int SpanAt(float s) => Mathf.FloorToInt(s / PITCH);
        /// <summary>The limit for traffic going `dir` along (axis, road) at `s`.</summary>
        public static float LimitAt(Axis axis, int road, int dir, float s)
        {
            int span = SpanAt(s);
            if (!School(axis, road, span)) return LIMIT_TOWN;
            float from = dir > 0 ? RoadPos(span) + SIGN_AT : RoadPos(span + 1) - SIGN_AT;
            return (s - from) * dir >= 0f ? LIMIT_SCHOOL : LIMIT_TOWN;
        }
        /// <summary>The next place a lower limit starts within `range` metres ahead: its distance and limit (none: +inf).</summary>
        public static (float dist, float limit) LowerAhead(Axis axis, int road, int dir, float s, float range)
        {
            float here = LimitAt(axis, road, dir, s);
            for (int k = 0; k < N_ROADS - 1; k++)
            {
                if (!School(axis, road, k)) continue;
                float from = dir > 0 ? RoadPos(k) + SIGN_AT : RoadPos(k + 1) - SIGN_AT;
                float d = (from - s) * dir;
                if (d > 0f && d < range && LIMIT_SCHOOL < here) return (d, LIMIT_SCHOOL);
            }
            return (float.PositiveInfinity, here);
        }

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
        /// <summary>Set by a staged test (the exam's yellow light): every light in the city this many seconds
        /// further on in its cycle.</summary>
        public static float Shift;
        public static float Phase(int i, int j, Axis axis, float t)
        {
            float phase = t + Shift + (((i + j) % 2) != 0 ? HALF_CYCLE : 0f);
            if (axis == Axis.EW) phase += HALF_CYCLE;
            return phase % CYCLE;
        }

        /// <summary>State of the light at crossing (i, j) for traffic travelling along `axis`.</summary>
        /// <summary>For tests only: every light green along this axis (and red across it).</summary>
        public static Axis? GreenFor;

        /// <summary>Junctions with no lights: the main road (`major`) goes, the side road has a DUR (stop) sign, or
        /// a YOL VER (give way) one where `dur` is false. A car on the side road stops at its line (for DUR a full
        /// stop of a second), then goes when nothing on the main road would reach the junction within 5.5 s,
        /// nothing is in it, and no one from the other side arrived at their line first (when level, the one
        /// turning left waits). Its own light reads red until then, green after (each car keeps its `goAt`).</summary>
        public static readonly (int i, int j, Axis major, bool dur)[] UNLIT =
            { (1, 3, Axis.NS, true), (2, 1, Axis.EW, false), (3, 4, Axis.NS, true), (4, 2, Axis.EW, true) };
        public static int UnlitIndex(int i, int j)
        {
            for (int k = 0; k < UNLIT.Length; k++) if (UNLIT[k].i == i && UNLIT[k].j == j) return k;
            return -1;
        }
        public static bool Unlit(int i, int j) => UnlitIndex(i, j) >= 0 || Round.At(i, j);
        /// <summary>Traffic along `axis` on road `road` meets cross road `cross` at a side road's stop/give-way line.</summary>
        public static bool SideRoad(Axis axis, int road, int cross, out bool dur)
        {
            int i = axis == Axis.NS ? road : cross, j = axis == Axis.NS ? cross : road;
            // (The roundabout: every way in is a side road with a YOL VER, the traffic round the island its main road.)
            if (Round.At(i, j)) { dur = false; return true; }
            int k = UnlitIndex(i, j);
            dur = k >= 0 && UNLIT[k].dur;
            return k >= 0 && UNLIT[k].major != axis;
        }
        /// <summary>The ego car let go from a side road's line at junction (i, j) (-1: none).</summary>
        public static int EgoGoI = -1, EgoGoJ = -1;
        /// <summary>The junction where the ego car on the main road has stopped to let a side road's car out (-1: none).</summary>
        public static int EgoCourtesyI = -1, EgoCourtesyJ = -1;
        /// <summary>The time now (set by the traffic each step), for checks that have no clock of their own.</summary>
        public static float Now;
        public const float MAIN_GAP = 5.5f;

        public static Light State(int i, int j, Axis axis, float t)
        {
            if (GreenFor.HasValue) return axis == GreenFor.Value ? Light.Green : Light.Red;
            if (Round.At(i, j)) return Light.Red; // (green for each car once it is let in)
            int u = UnlitIndex(i, j);
            if (u >= 0) return UNLIT[u].major == axis ? Light.Green : Light.Red;
            float phase = t + Shift + (((i + j) % 2) != 0 ? HALF_CYCLE : 0f);
            if (axis == Axis.EW) phase += HALF_CYCLE;
            phase %= CYCLE;
            if (phase < GREEN) return Light.Green;
            if (phase < GREEN + YELLOW) return Light.Yellow;
            return Light.Red;
        }

        /// <summary>Seconds since this light turned yellow (of use only while it is yellow).</summary>
        public static float IntoYellow(int i, int j, Axis axis, float t)
        {
            float phase = t + Shift + (((i + j) % 2) != 0 ? HALF_CYCLE : 0f);
            if (axis == Axis.EW) phase += HALF_CYCLE;
            return Mathf.Max(0f, phase % CYCLE - GREEN);
        }
    }

    /// <summary>The roundabout (göbek) at junction (I, J): no lights, a raised island in the middle and one lane
    /// round it. Every way in has a YOL VER line: a car gives way to what is already in it (driving round the
    /// island, the right way: anticlockwise seen from above) and to what is about to come in from its left.
    /// The inner lane ends LANE_END before the middle, so everyone comes in from the kerb lane: straight on
    /// stays in it (the island passes on the left), a right turn is the usual one, a left goes round the island
    /// out to the kerb lane of the road on the left.</summary>
    public static class Round
    {
        public const int I = 3, J = 3;
        /// <summary>The island's kerb radius; where the inner lane ends (from the middle); the taper before.</summary>
        public const float ISLAND = 2.6f, LANE_END = World.STOP_DIST + 12f;
        /// <summary>Where a left turn starts and ends (from the middle), and how much wider its curve's corner is
        /// than the lanes' crossing point (round the island with half a metre to spare).</summary>
        public const float ENTRY = World.HALF + 2.5f, LEFT_WIDE = 1.55f;
        /// <summary>Top speed through it (25 km/h).</summary>
        public const float SPEED = 7f;
        public static bool At(int i, int j) => i == I && j == J;
        /// <summary>Does road (axis, road) meet cross road `cross` at the roundabout?</summary>
        public static bool On(Axis axis, int road, int cross) => axis == Axis.NS ? road == I && cross == J : road == J && cross == I;
        /// <summary>The roundabout's index along road (axis, road), or -1 if the road does not go through it.</summary>
        public static int CrossOf(Axis axis, int road) => axis == Axis.NS ? (road == I ? J : -1) : (road == J ? I : -1);
        public static Vector2 Centre => new Vector2(World.RoadPos(I), World.RoadPos(J));
        /// <summary>From `s` going `dir` along (axis, road): how far on the middle is (negative once past it), or
        /// NaN if the road does not go through it.</summary>
        public static float Along(Axis axis, int road, int dir, float s)
        {
            int k = CrossOf(axis, road);
            return k < 0 ? float.NaN : (World.RoadPos(k) - s) * dir;
        }

        /// <summary>The way through it, as points (x, z) a metre or so apart, of a car coming along `axis` going
        /// `dir` and taking `turn` (+1 right, -1 left, 0 straight on): from its line to 12 m out the other side.</summary>
        public static void Path(Axis axis, int dir, int turn, List<Vector2> pts)
        {
            pts.Clear();
            var f = axis == Axis.NS ? new Vector2(0f, dir) : new Vector2(dir, 0f);
            var rt = new Vector2(-f.y, f.x);
            var c = Centre;
            Vector2 P(float lat, float along) => c + rt * lat + f * along;
            float L = World.LANE_OFFSETS[1];
            if (turn == 0)
            {
                for (float a = -World.STOP_DIST; a <= 12f; a += 1f) pts.Add(P(L, a));
                return;
            }
            float e = turn > 0 ? World.HALF + 2f : ENTRY;
            for (float a = -World.STOP_DIST; a < -e; a += 1f) pts.Add(P(L, a));
            Vector2 p0, pc, p2;
            if (turn > 0) { p0 = P(L, -e); pc = P(L, -L) * 1f; pc = c + (pc - c) * ((L - 1.2f) / L); p2 = P(e, -L); }
            else { p0 = P(L, -e); pc = c + (P(L, L) - c) * LEFT_WIDE; p2 = P(-e, L); }
            for (int i = 0; i <= 16; i++) { float u = i / 16f; pts.Add((1 - u) * (1 - u) * p0 + 2 * u * (1 - u) * pc + u * u * p2); }
            var nf = turn > 0 ? rt : -rt;
            var last = pts[pts.Count - 1];
            for (float a = 1f; a <= 12f - e; a += 1f) pts.Add(last + nf * a);
        }
    }

    public interface IPose { float X { get; } float Z { get; } float Heading { get; } float V { get; } }
    /// <summary>A pose as seen (a track, an unseen car taken as there).</summary>
    public sealed class Pose : IPose
    {
        public float X { get; } public float Z { get; } public float Heading { get; } public float V { get; }
        public Pose(float x, float z, float h, float v) { X = x; Z = z; Heading = h; V = v; }
    }

    /// <summary>One lane of one road, in one direction.</summary>
    public struct Route
    {
        public Axis axis; public int road; public int dir; public int lane;
        /// <summary>A lane change under way: from lane `laneFrom` to `lane`, an S over `changeLen` metres of road
        /// from `changeAt` along it (none when changeLen is 0).</summary>
        public int laneFrom; public float changeAt, changeLen;
        public bool Changing => changeLen > 0f;
        /// <summary>How far from the road's middle the car should be at `s`: the lane, or partway across.</summary>
        public float OffsetAt(float s)
        {
            float to = World.LANE_OFFSETS[lane];
            if (changeLen <= 0f) return to;
            float u = Mathf.Clamp01((s - changeAt) * dir / changeLen);
            return Mathf.Lerp(World.LANE_OFFSETS[laneFrom], to, u * u * (3f - 2f * u));
        }
        public float CentreAt(float s) =>
            axis == Axis.NS ? World.RoadPos(road) - dir * OffsetAt(s) : World.RoadPos(road) + dir * OffsetAt(s);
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
            float c = CentreAt(s) + (axis == Axis.NS ? left * dir : -left * dir);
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
        public Light LightAt(int cross, float t)
        {
            int i = axis == Axis.NS ? road : cross, j = axis == Axis.NS ? cross : road;
            if (i == Signals.EgoGoI && j == Signals.EgoGoJ) return Light.Green; // let go from a side road's line
            if (i == Signals.EgoCourtesyI && j == Signals.EgoCourtesyJ) return Light.Red; // letting one out of it
            return Signals.State(i, j, axis, t);
        }
        public float IntoYellow(int cross, float t) => Signals.IntoYellow(axis == Axis.NS ? road : cross, axis == Axis.NS ? cross : road, axis, t);
    }

    public struct Command { public float steer; public float accel; public bool reverse; }

    public static class Idm
    {
        const float ACCEL = 2.2f, DECEL = 3f, TIME_GAP = 1.3f;
        public const float MIN_GAP = 2.5f;
        /// <summary>Acceleration that keeps a safe gap to something `gap` metres ahead.</summary>
        public static float Follow(float v, float vmax, float gap, float closing)
        {
            // (Over the speed wanted: down to it at 3.5 m/s² at most. Unbounded, a lower speed asked for all at
            // once, to pass a bus at its stop or 30 m before a turn, braked the car as for a child in the road.)
            float free = Mathf.Max(1f - Mathf.Pow(v / vmax, 4), -3.5f / ACCEL);
            if (float.IsPositiveInfinity(gap)) return ACCEL * free;
            float wanted = MIN_GAP + Mathf.Max(0f, v * TIME_GAP + v * closing / (2f * Mathf.Sqrt(ACCEL * DECEL)));
            return ACCEL * (free - Mathf.Pow(wanted / Mathf.Max(gap, 0.1f), 2));
        }
    }

    /// <summary>The rule-based driver (the AI's teacher), same rules as src/autopilot.ts.</summary>
    public static class Autopilot
    {
        public const float CRUISE_SPEED = 0.9f * World.LIMIT_TOWN, BUS_PASS_SPEED = 4.2f;
        public const float CRUISE_SHARE = 0.9f;
        /// <summary>The speed the car keeps on route r at s: 90 % of the limit, and down to a lower one by its sign.</summary>
        public static float Cruise(Route r, float s, float v)
        {
            float c = CRUISE_SHARE * World.LimitAt(r.axis, r.road, r.dir, s);
            var lower = World.LowerAhead(r.axis, r.road, r.dir, s, 80f);
            if (lower.dist < 80f)
            {
                float vl = CRUISE_SHARE * lower.limit;
                c = Mathf.Min(c, Mathf.Sqrt(vl * vl + 2f * 1.5f * Mathf.Max(0f, lower.dist - 3f)));
            }
            return c;
        }
        /// <summary>How far the cameras make out the shortest-seen thing that matters (an animal at night); the car
        /// goes no faster than it could stop within 0.8 of it (0.2 s to react, 6 m/s²).</summary>
        public static float SightReach = 999f;
        public static float SightSpeed(float reach)
        {
            float d = 0.8f * reach; // v*0.2 + v²/12 = d
            return (-0.2f + Mathf.Sqrt(0.04f + d / 3f)) * 6f;
        }
        const float WHEELBASE = 2.9f;
        const float STOP_MARGIN = 1.5f, START_BRAKING = 1.2f, YELLOW_STOP_DECEL = 3f, MAX_BRAKE = 6f, EMERGENCY_BRAKE = 9f;

        /// <summary>Set by the simulation: the ego car has done what a side road's line asks (stood a second at
        /// DUR, slowed at YOL VER) and waits there for the main road.</summary>
        public static bool SideLineReady;
        /// <summary>Set by the simulation: metres past a side road's line the car may roll to look round what hides
        /// the main road (0: none).</summary>
        public static float SideCreep;
        /// <summary>How far past its mark over a side road's line it is still held there: at the main road's edge up to half a metre over it.
        /// (Braked hard to that edge it stood 1 cm over: no longer held by anything, not let go either, it rolled 1.6 m out and stood for good.)</summary>
        public static float PastMark => SideCreep > 1.3f ? 0.8f : 0.3f;
        /// <summary>Over a side road's line at more than a walk and held back from the main road after all (someone has come into sight there):
        /// how hard it has to brake to stand at the main road's edge.</summary>
        public static bool HeldAtEdge(Route r, int k, float d, float v, float t, out float accel)
        {
            accel = 0f; if (v <= 2f || !SideLineReady || SideCreep <= 0f || d <= -SideCreep - PastMark || r.LightAt(k, t) == Light.Green || !Signals.SideRoad(r.axis, r.road, k, out _)) return false;
            accel = -Mathf.Min(v * v / (2f * Mathf.Max(0.05f, d + SideCreep)), EMERGENCY_BRAKE); return true;
        }
        /// <summary>Set by the simulation when it drives on what its cameras make out: a traffic car as perceived
        /// (null: not seen). Null: on where the cars truly are.</summary>
        public static System.Func<Npc, IPose> View;

        /// <summary>On yellow: stop, or go on? Stop if 3 m/s² will do it as the light turns yellow; and having
        /// begun to, keep to it: the bar rises 0.8 m/s² for each second of yellow gone. With the bar fixed at 3 a car
        /// braking at just that had the braking it needed creep over it (a pedal answers a moment late), let go
        /// half a second in, and reached the line on red: twice in 48 drives, the autopilot's own answers once.
        /// (One that was too close to stop as it turned yellow is past the bar for good: going on at its speed, what
        /// it would need grows by more than 1.2 m/s² a second at any speed driven here.)</summary>
        public static bool YellowStops(float need, float into) => need <= YELLOW_STOP_DECEL + 0.8f * into;
        /// <summary>Past that bar, but at its speed it would not be over the line 0.15 s before the light is red, and can still stop short of it
        /// at 6 m/s²: it stops after all, and this is how hard (0: it goes on). `dist`: nose to line. (One that had braked too little for the yellow
        /// was at 2.7 m/s 2.5 m from the line, "too late to stop", drove on, and the light was red as it got there: 4 of 46 long drives, all the model's.)</summary>
        public static float YellowLate(float v, float dist, float into)
        {
            float left = Mathf.Max(0f, Signals.YELLOW - into), hard = v * v / (2f * Mathf.Max(0.05f, dist - 0.3f));
            return LookAtRed && dist > 0f && dist > v * Mathf.Max(0f, left - 0.15f) && hard <= 6f ? Mathf.Max(hard, 0.5f) : 0f;
        }
        /// <summary>Off: as before (tests).</summary>
        public static bool LookAtRed = true;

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
        /// <summary>Is lane `lane` of road (axis, road, dir) blocked by something standing within 35 m past `from`?</summary>
        public static System.Func<Axis, int, int, int, float, bool> LaneBlocked;
        public const float CAUTION_SPEED = 8.5f; public static float CAUTION_SHIFT = 0.35f;
        /// <summary>The most it does past parked cars in the kerb lane with nobody in sight (a child or an animal is hidden by them).</summary>
        public static float ParkedSpeed = 7f;

        public static float ZebraStop(Axis axis, int road, int dir, float s, Walkers people, float halfL = World.CAR_HALF_L, bool look = false)
        {
            float best = float.PositiveInfinity;
            if (people == null) return best;
            foreach (var w in people.crossers)
            {
                if (!w.active || w.axis != axis || w.road != road || !w.OnCrossing) continue;
                if (look && Seen != null && !Seen(w)) continue; // hidden behind something: the driver cannot react yet
                float d = (w.zp - s) * dir - halfL - World.ZEBRA_W / 2f - 1f;
                // (Until the nose is over their line. Let go a metre before it, a car that had braked hard for
                // someone stepping out and stopped 0.9 m from their line set off again at them.)
                if (d > -2.5f && d < best) best = d;
            }
            return best;
        }

        /// <summary>Is someone walking on the crossing over road (axis, road) at `zp` (within a metre)?</summary>
        public static bool SomeoneOn(Axis axis, int road, float zp, Walkers people, bool look = false)
        {
            if (people == null) return false;
            foreach (var w in people.crossers)
                if (w.active && w.axis == axis && w.road == road && w.OnCrossing && Mathf.Abs(w.zp - zp) < 1.2f && (!look || Seen == null || Seen(w))) return true;
            return false;
        }

        /// <summary>Where a car turning off road `rOld` onto the cross road stops for people on the crossing it
        /// is about to drive over: its front 2.5 m short of the crossing's near edge.</summary>
        public static float ExitStopAlong(float rOld, int nd) => rOld + nd * (World.WALK - World.WALK_W / 2f - 2.5f);

        /// <summary>Sets up a turn at junction k from route r: +1 right, -1 left. The curve runs from just
        /// outside the junction on this lane to just outside it on the cross road's inner lane.</summary>
        public static void PlanTurn(TurnPlan plan, Route r, int k, int turn)
        {
            plan.at = k; plan.road = r.road; plan.turn = turn; plan.active = false; plan.waited = 0f;
            plan.round = Round.On(r.axis, r.road, k);
            if (turn == 0) return;
            var f = r.axis == Axis.NS ? new Vector2(0f, r.dir) : new Vector2(r.dir, 0f);
            var right = new Vector2(-f.y, f.x); var nf = turn > 0 ? right : -right;
            Axis na = r.axis == Axis.NS ? Axis.EW : Axis.NS;
            int nd = na == Axis.NS ? (nf.y > 0 ? 1 : -1) : (nf.x > 0 ? 1 : -1);
            // Right turns into the kerb lane, left turns into the inner one, as the rules say (out of the
            // roundabout, both into the kerb lane: it has one lane).
            int newLane = turn > 0 || plan.round ? 1 : 0;
            // Something standing in that lane just past the junction (roadworks, a van): end the turn in the other
            // lane instead. Before, a left turn ended behind roadworks with no room to back up and go round.
            if (!plan.round && LaneBlocked != null && LaneBlocked(na, k, nd, newLane, World.RoadPos(r.road))) newLane = 1 - newLane;
            float oldOff = World.LANE_OFFSETS[r.lane], newOff = World.LANE_OFFSETS[newLane];
            float rOld = World.RoadPos(r.road), rNew = World.RoadPos(k);
            // A left turn starts inside the junction, past the crossing: a car waiting there for a gap leaves the
            // crossing free, as a real one does.
            float e0 = turn > 0 ? 2f : World.LEFT_WAIT - World.HALF, e2 = turn > 0 ? 2f : 0f;
            if (plan.round && turn < 0) e0 = e2 = Round.ENTRY - World.HALF; // (from its line, round the island)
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
            // A right turn swings a little wide (its middle 1.2 m further from the kerb's corner): from the kerb lane
            // the plain curve passes 0.2 m from the corner with its side, and the back cuts over the pavement, where
            // people wait to cross.
            if (turn > 0)
            {
                var c = r.axis == Axis.NS ? new Vector2(rOld, rNew) : new Vector2(rNew, rOld);
                plan.pc = c + (plan.pc - c) * ((newOff - 1.2f) / newOff);
            }
            else if (plan.round)
            {
                // Round the island: the corner pushed out so the curve keeps 4.2 m from the middle.
                var c = r.axis == Axis.NS ? new Vector2(rOld, rNew) : new Vector2(rNew, rOld);
                plan.pc = c + (plan.pc - c) * Round.LEFT_WIDE;
            }
            plan.next = new Route { axis = na, road = k, dir = nd, lane = newLane };
            plan.exitZp = rOld + nd * World.WALK;
            plan.stopAlong = ExitStopAlong(rOld, nd);
        }

        /// <summary>Room on the lane a turn ends in, from the end of the curve to a car's length past it.</summary>
        public static bool ExitRoom(TurnPlan q, List<Npc> npcs, float more = 0f)
        {
            var nr = q.next; float c = nr.LaneCentre(), a0 = nr.Along(q.p2.x, q.p2.y);
            foreach (var n in npcs)
            {
                if (n.v > 2.5f + 0.3f * more || n.turning || Mathf.Abs(nr.Across(n.X, n.Z) - c) > 1.9f) continue;
                float d = (nr.Along(n.X, n.Z) - a0) * nr.dir;
                if (d + n.halfL > -3f + World.CAR_HALF_L && d - n.halfL < World.CAR_HALF_L + 4f + more) return false;
            }
            return true;
        }

        /// <summary>Room to go straight over junction k in route r's lane: no car standing (or crawling) in the lane
        /// from the junction's middle to a car's length past it. Without it, cars drove in on green and stood
        /// there, across the other road, and the junction locked up.</summary>
        public static bool BoxFree(Route r, int k, List<Npc> npcs)
        {
            float J = World.RoadPos(k), centre = r.LaneCentre();
            foreach (var n in npcs)
            {
                if (n.v > 2.5f || n.turning) continue;
                if (Mathf.Abs(r.Across(n.X, n.Z) - centre) > 1.9f) continue;
                float d = (r.Along(n.X, n.Z) - J) * r.dir;
                if (d > 0f && d < World.HALF + 2f * World.CAR_HALF_L + 3f) return false;
            }
            return true;
        }

        /// <summary>A left turn may go: no oncoming car reaches the junction within 4 s, none stands in it.</summary>
        public static bool LeftClear(Route r, int k, List<Npc> npcs, float egoWait = 0f) => LeftClear(r, k, npcs, egoWait, false, out _);

        /// <summary>As LeftClear; `turnerFirst` says it is a left turner opposite that goes first (so wait for it at
        /// the stop line: standing in the junction we would be in the way of its curve).</summary>
        public static bool LeftClear(Route r, int k, List<Npc> npcs, float egoWait, bool egoIn, out bool turnerFirst)
        {
            float J = World.RoadPos(k); turnerFirst = false;
            foreach (var o in npcs)
            {
                if (o.axis != r.axis || o.road != r.road || o.dir != -r.dir) continue;
                // Driving on what the cameras make out: one not seen is not there; where and how fast as tracked.
                float os = o.s, ov = o.v;
                if (View != null) { var c = View(o); if (c == null) continue; os = r.axis == Axis.NS ? c.Z : c.X; ov = Mathf.Abs(c.V); }
                if (o.turn < 0 && o.plannedFor == k)
                {
                    if (o.turning) { turnerFirst = true; return false; } // its curve crosses ours: after it
                    // Waiting opposite: the curves cross, one goes at a time. The one already in the junction first,
                    // else the one that has waited longer (us when level; the traffic uses the same rule).
                    bool oIn = Mathf.Abs(os - J) < World.HALF;
                    if (oIn != egoIn) { if (oIn) { turnerFirst = true; return false; } continue; }
                    if (o.turnWait > egoWait + 0.05f) { turnerFirst = true; return false; }
                    continue;
                }
                if (o.turning) continue;
                float d = (J - os) * o.dir;
                if (d < -(World.HALF + World.CAR_HALF_L)) continue;
                // Standing at a side road's line opposite, not let go: it waits for us.
                if (o.goAt != k && ov < 0.5f && Signals.SideRoad(o.axis, o.road, k, out _) && d > World.HALF + o.halfL) continue;
                if (Traffic.StopsShort(o, k, J, Signals.Now)) continue;
                if (d < World.HALF + 1f && ov < 3f) return false; // standing (or creeping) in the junction
                if (o.turn > 0 && o.plannedFor == k) continue; // turning off to its right: not across our curve
                // When it gets there pulling away as hard as a city driver does (3.5 m/s²; the traffic here pulls away
                // at 2.2 at most), not at the speed it has now: one just moving off its line on the same green reached
                // the junction a second after we set off across it.
                float dd = d + World.HALF;
                if (dd > 0f && (-ov + Mathf.Sqrt(ov * ov + 7f * dd)) / 3.5f < 4f) return false;
            }
            return true;
        }

        /// <summary>Someone coming across from the side: the gentlest way out. `accel` if that meets nobody in the next 2.5 s,
        /// they going on as they are; else the least braking that does not; else, if it would run into them, all there is.
        /// Only one that can no longer stop: the others are most likely coming to their line. Before, a car was seen where it stood, not where it would be: one came out of a side road and the car sped
        /// up until 0.3 s before it ran into its side at 30 km/h.</summary>
        static float WayOut(IPose p, Route r, float steer, float v, float accel, List<Npc> npcs, out Npc who)
        {
            who = null; float sin = Mathf.Sin(p.Heading), cos = Mathf.Cos(p.Heading), k = Mathf.Tan(Mathf.Clamp(steer, -0.5f, 0.5f)) / WHEELBASE;
            List<Npc> coming = null;
            foreach (var n in npcs)
            {
                float nv = n.V, ox = n.X - p.X, oz = n.Z - p.Z;
                if (n.still || nv < 1f || ox * ox + oz * oz > 50f * 50f || ox * sin + oz * cos < 0f) continue;
                float rel = n.Heading - p.Heading, sr = Mathf.Sin(rel), side = ox * cos - oz * sin;
                if (Mathf.Abs(sr) < 0.5f) continue; // along the road, not across it: the other rules
                if (side * sr > 0f && Mathf.Abs(side) > World.CAR_HALF_W + n.halfL) continue; // going away
                float gap = (Mathf.Abs(side) - World.CAR_HALF_W - n.halfL * Mathf.Abs(sr) - n.halfW * Mathf.Abs(Mathf.Cos(rel))) / Mathf.Abs(sr);
                // Too fast to stop at its line at 3.5 m/s², or, over it, short of this car's way at 4: it is coming.
                float toLine = n.axis == r.axis || n.turning ? -1f : (World.RoadPos(r.road) - n.dir * World.STOP_DIST - (n.axis == Axis.NS ? n.Z : n.X)) * n.dir - n.halfL;
                // (Over its line and not creeping it is coming: held to be able to stop still, one at 7.7 m/s was braked for
                // until it was over the line, then let go of, and it ran into this car's side.)
                bool overLine = toLine <= 0f && n.axis != r.axis && !n.turning && nv > 3f;
                if (side * sr < 0f && gap > 0.5f && !overLine && (toLine > 0f ? nv * nv / 7f < toLine + 0.5f : nv * nv / 8f < gap)) continue;
                (coming ??= new List<Npc>()).Add(n);
            }
            if (coming == null) return accel;
            // Do they meet if this car changes its speed by `a` a second? `front`: its nose into them.
            // (Braking for it, a little less to spare will do: else it braked for a moment, found it 10 cm short, and went on.)
            bool Meets(float a, float spare, out bool front, out Npc met)
            {
                front = false; met = null; float x = p.X, z = p.Z, h = p.Heading, u = v;
                for (float t = 0f; t <= 2.5f; t += 0.1f)
                {
                    foreach (var n in coming)
                    {
                        if (n.turning && t > 0.8f) continue; // one turning is soon somewhere else than straight on
                        float fx = n.X + Mathf.Sin(n.Heading) * n.V * t, fz = n.Z + Mathf.Cos(n.Heading) * n.V * t;
                        if (!World.Overlap(x, z, h, World.CAR_HALF_L + spare, World.CAR_HALF_W + 0.3f, fx, fz, n.Heading, n.halfL + 0.3f, n.halfW + 0.3f)) continue;
                        met = n; front = (fx - x) * Mathf.Sin(h) + (fz - z) * Mathf.Cos(h) > 0f; return true;
                    }
                    u = Mathf.Max(0f, u + a * 0.1f); h += k * u * 0.1f; x += Mathf.Sin(h) * u * 0.1f; z += Mathf.Cos(h) * u * 0.1f;
                }
                return false;
            }
            if (!Meets(accel, 0.5f, out bool nose, out who)) { who = null; return accel; }
            foreach (float a in new[] { 0f, -2f, -4f, -6f, -EMERGENCY_BRAKE }) if (a < accel && !Meets(a, 0.1f, out _, out _)) return a;
            return nose ? Mathf.Min(accel, -EMERGENCY_BRAKE) : accel; // (hit in its own side all the same: get out of the way)
        }
        /// <summary>The first one coming across from the side, as it can be seen: metres to its way, seconds until it is in this
        /// car's way at the speed it has, and how hard it would have to brake to stop at its line (m/s²; over it, short of
        /// this car's way). For the planner model: no judgement of who will stop.</summary>
        public static bool FromTheSide(IPose p, Route r, List<Npc> npcs, out float metres, out float seconds, out float itsNeed)
        {
            metres = seconds = itsNeed = 0f; bool any = false; float sin = Mathf.Sin(p.Heading), cos = Mathf.Cos(p.Heading);
            foreach (var o in npcs)
            {
                if (o.still) continue;
                IPose n = o; if (View != null) { n = View(o); if (n == null) continue; }
                float nv = Mathf.Abs(n.V), ox = n.X - p.X, oz = n.Z - p.Z, on = ox * sin + oz * cos;
                if (nv < 1f || ox * ox + oz * oz > 45f * 45f || on < 0f) continue;
                float rel = n.Heading - p.Heading, sr = Mathf.Sin(rel), cr = Mathf.Abs(Mathf.Cos(rel)), side = ox * cos - oz * sin;
                if (Mathf.Abs(sr) < 0.5f || side * sr > 0f && Mathf.Abs(side) > World.CAR_HALF_W + o.halfL) continue;
                float gap = Mathf.Max(0f, (Mathf.Abs(side) - World.CAR_HALF_W - o.halfL * Mathf.Abs(sr) - o.halfW * cr) / Mathf.Abs(sr)), t = gap / nv;
                if (t > 3f || any && t >= seconds) continue;
                float toLine = o.axis == r.axis || o.turning ? -1f : (World.RoadPos(r.road) - o.dir * World.STOP_DIST - (o.axis == Axis.NS ? n.Z : n.X)) * o.dir - o.halfL;
                any = true; seconds = t; metres = Mathf.Max(0f, on - World.CAR_HALF_L - o.halfW * Mathf.Abs(sr) - o.halfL * cr);
                itsNeed = nv * nv / (2f * Mathf.Max(0.3f, toLine > 0f ? toLine : gap));
            }
            return any;
        }
        /// <summary>Off: as before it looked where a car from the side will be (tests). Who it braked for, in the last answer.</summary>
        public static bool LookAcross = true; public static Npc AcrossBy;

        /// <summary>Who that look at its body alone made it brake for, in the last answer (tests).</summary>
        public static Walkers.Walker HeldBy;

        /// <summary>The same look for the planner model's inputs: in how long its body meets someone on foot in this turn (false: nobody).</summary>
        public static bool BodyMeets(IPose p, TurnPlan plan, float v, Walkers people, out float until)
        {
            until = 0f; if (people == null) return false;
            var pos = new Vector2(p.X, p.Z); int best = 0; float bestD = float.MaxValue;
            for (int i = 0; i <= 64; i++) { float d = (Bez(plan, i / 64f) - pos).sqrMagnitude; if (d < bestD) { bestD = d; best = i; } }
            return MeetsSomeone(p, plan, pos, best, v, people, out until, out _);
        }

        /// <summary>In a turn: does its body come within a metre of someone in the next second and a half, both going on as
        /// they are, and in how long? Its body, not its path: at full lock it runs up to a metre wide of the curve and its
        /// nose swings out further, so someone two metres off the path was right in front of the bumper, and was hit at 2 m/s.</summary>
        static bool MeetsSomeone(IPose p, TurnPlan plan, Vector2 pos, int best, float v, Walkers people, out float until, out Walkers.Walker met)
        {
            until = 0f; met = null; float pace = Mathf.Max(v, 1f); var off = pos - Bez(plan, best / 64f);
            float endAlong = plan.next.Along(plan.p2.x, plan.p2.y), went = 0f; int i = best; var prev = Bez(plan, best / 64f);
            var tan = Bez(plan, Mathf.Min(1f, (best + 1) / 64f)) - Bez(plan, Mathf.Max(0f, (best - 1) / 64f));
            for (float t = 0f; t <= 1.5f; t += 0.25f)
            {
                while (went < pace * t) { i++; var q = i <= 64 ? Bez(plan, i / 64f) : plan.next.Point(endAlong + plan.next.dir * 0.25f * (i - 64)); tan = q - prev; went += tan.magnitude; prev = q; }
                // (From where it is and how it stands now, back onto the curve over 4 m.)
                float back = Mathf.Clamp01(went / 4f), turned = Mathf.DeltaAngle(p.Heading * Mathf.Rad2Deg, Mathf.Atan2(tan.x, tan.y) * Mathf.Rad2Deg) * Mathf.Deg2Rad;
                float x = prev.x + off.x * (1f - back), z = prev.y + off.y * (1f - back), h = p.Heading + turned * back, sn = Mathf.Sin(h), cs = Mathf.Cos(h);
                foreach (var w in people.all)
                {
                    if (!w.active || Mathf.Abs(w.x - x) > 9f || Mathf.Abs(w.z - z) > 9f || Seen != null && !Seen(w)) continue;
                    // On a crossing and walking: where they will be, with a metre to spare. Anyone else: where they are, just missed.
                    bool walks = w.OnCrossing && !w.stopped && w.carWait <= 0f; float go = walks ? w.speed * t * (w.state == 1 ? 1f : -1f) / w.len : 0f, spare = walks ? 1f : 0.3f;
                    float ox = w.x + (w.bx - w.ax) * go - x, oz = w.z + (w.bz - w.az) * go - z, ahead = ox * sn + oz * cs;
                    if (ahead < World.CAR_HALF_L - 0.5f) continue; // beside its body or behind it: braking would not help
                    if (ahead < World.CAR_HALF_L + Walkers.RADIUS + spare && Mathf.Abs(ox * cs - oz * sn) < World.CAR_HALF_W + Walkers.RADIUS + spare) { until = t; met = w; return true; }
                }
            }
            return false;
        }

        /// <summary>In a turn across the other way: `accel` if nobody coming along there meets it in the next 3 s, both on their
        /// way (the other gathering speed as traffic does); else the least braking that keeps out of it; else quickly on; else all
        /// the brakes there are. (LeftClear asks before the turn only: one that stood over its line and drove off once the
        /// turn had begun ran into the ego in 15 of 26 staged cases, and the ego did not brake.)</summary>
        static float OutOfItsWay(IPose p, TurnPlan plan, Vector2 pos, int best, float v, float accel, float must, List<Npc> npcs, out Npc who)
        {
            who = null; var f0 = (plan.pc - plan.p0).normalized; List<(IPose at, Npc n)> coming = null;
            foreach (var o in npcs)
            {
                if (o.still || o.turning) continue;
                IPose n = o; if (View != null) { n = View(o); if (n == null) continue; }
                float dx = n.X - p.X, dz = n.Z - p.Z;
                float nv0 = Mathf.Abs(n.V), dot = Mathf.Sin(n.Heading) * f0.x + Mathf.Cos(n.Heading) * f0.y;
                if (nv0 < 0.3f || dx * dx + dz * dz > 40f * 40f) continue;
                // One on the road across that will not stop at its red: too fast for its line, or over it already.
                if (CrossInTurn && OnTheRoadAcross(plan, o, n) && nv0 > 2f)
                {
                    float line = CrossLine(plan, o, n); if (line > 0f && nv0 * nv0 / 7f < line + 0.5f) continue;
                    (coming ??= new List<(IPose, Npc)>()).Add((n, o)); continue;
                }
                if (dot > -0.8f) continue;
                // (Signalling a turn of its own here: to its right it is not across this turn, to its left it waits for the one under
                // way. Stopped for, one of those stood nose to nose with the ego, and the green of the road across went by.)
                if (o.turn != 0 && o.plannedFor == plan.at || Traffic.StopsShort(o, plan.at, World.RoadPos(plan.at), Signals.Now)) continue;
                (coming ??= new List<(IPose, Npc)>()).Add((n, o));
            }
            if (coming == null) return accel;
            var off = pos - Bez(plan, best / 64f); float endAt = plan.next.Along(plan.p2.x, plan.p2.y);
            var t0 = Bez(plan, Mathf.Min(1f, (best + 1) / 64f)) - Bez(plan, Mathf.Max(0f, (best - 1) / 64f));
            float skew = Mathf.DeltaAngle(Mathf.Atan2(t0.x, t0.y) * Mathf.Rad2Deg, p.Heading * Mathf.Rad2Deg) * Mathf.Deg2Rad;
            bool Meets(float a, float spare, out bool front, out Npc met)
            {
                front = false; met = null; float u = v, went = 0f, done = 0f; int i = best; var prev = Bez(plan, best / 64f); var tan = t0;
                for (float t = 0f; t <= 3f; t += 0.1f)
                {
                    while (done < went) { i++; var q = i <= 64 ? Bez(plan, i / 64f) : plan.next.Point(endAt + plan.next.dir * 0.25f * (i - 64)); tan = q - prev; done += tan.magnitude; prev = q; }
                    float back = 1f - Mathf.Clamp01(went / 4f), h = Mathf.Atan2(tan.x, tan.y) + skew * back, x = prev.x + off.x * back, z = prev.y + off.y * back;
                    foreach (var (n, o) in coming)
                    {
                        float nv = Mathf.Abs(n.V), run = nv * t + (nv < 9f && !o.SlowingDown && o.axis != plan.next.axis ? 1.1f * t * t : 0f), fx = n.X + Mathf.Sin(n.Heading) * run, fz = n.Z + Mathf.Cos(n.Heading) * run;
                        if (!World.Overlap(x, z, h, World.CAR_HALF_L + spare, World.CAR_HALF_W + 0.3f, fx, fz, n.Heading, o.halfL + 0.3f, o.halfW + 0.3f)) continue;
                        met = o; front = (fx - x) * Mathf.Sin(h) + (fz - z) * Mathf.Cos(h) > 0f; return true;
                    }
                    u = Mathf.Clamp(u + a * 0.1f, 0f, a > 0f ? Mathf.Max(u, 8f) : u); went += u * 0.1f;
                }
                return false;
            }
            if (!Meets(accel, 0.5f, out bool nose, out who)) { who = null; return accel; }
            // (With room to spare first: slipping by with ten centimetres, it was touched on its tail. Never quicker than
            // `must`, what someone on foot or a car right ahead leaves it: it sped up to 4 m/s towards one on the crossing, to clear a
            // car that was stopping. This is the only place where the pedal goes up again; everywhere else it only comes down.)
            float quick = Mathf.Min(2.5f, must);
            foreach (float spare in new[] { 0.5f, 0.1f })
            {
                foreach (float a in new[] { 0f, -2f, -4f, -6f, -EMERGENCY_BRAKE }) if (a < accel && !Meets(a, spare, out _, out _)) return a;
                if (quick > accel && !Meets(quick, spare, out _, out _)) return quick;
            }
            return nose ? Mathf.Min(accel, -EMERGENCY_BRAKE) : Mathf.Max(accel, quick);
        }

        /// <summary>Off: in a turn it looks only at who comes the other way, as before (tests).</summary>
        public static bool CrossInTurn = true;
        /// <summary>One going along the road this turn ends in, towards the junction or in it (not one ahead, past where the turn ends),
        /// where lights settle who goes: with none, who goes first is settled before the turn begins.</summary>
        public static bool OnTheRoadAcross(TurnPlan plan, Npc o, IPose n)
        {
            var to = plan.next; if (plan.turn == 0 || plan.round || o.turning || o.axis != to.axis || o.road != to.road) return false;
            if (to.axis == Axis.EW ? Signals.Unlit(plan.road, to.road) : Signals.Unlit(to.road, plan.road)) return false;
            float a = o.axis == Axis.NS ? n.Z : n.X, end = to.Along(plan.p2.x, plan.p2.y);
            return o.dir == to.dir ? (end - a) * o.dir - o.halfL > 0f : (World.RoadPos(plan.road) - a) * o.dir + World.HALF > -o.halfL;
        }
        /// <summary>One on the road across this turn: metres from its nose to its stop line (over it: under 0).</summary>
        public static float CrossLine(TurnPlan plan, Npc o, IPose n) =>
            (World.RoadPos(plan.road) - o.dir * World.STOP_DIST - (o.axis == Axis.NS ? n.Z : n.X)) * o.dir - o.halfL;

        /// <summary>In a turn: is this one standing where the rest of the turn, from where the car really is, goes by it with a hand's
        /// width to spare? Ahead of the nose is not in the way then: two cars turning left past each other stood nose to nose, a metre
        /// and a half between them, and neither moved again.</summary>
        public static bool ComesBy(IPose p, TurnPlan plan, Npc n)
        {
            if (Mathf.Abs(n.v) > 0.3f || plan.round || n.kind == Npc.BIKE) return false; // (never for a cyclist; people and animals are not in this list)
            var pos = new Vector2(p.X, p.Z); int i = 0; float bestD = float.MaxValue;
            for (int k = 0; k <= 64; k++) { float d = (Bez(plan, k / 64f) - pos).sqrMagnitude; if (d < bestD) { bestD = d; i = k; } }
            var off = pos - Bez(plan, i / 64f); var t0 = Bez(plan, Mathf.Min(1f, (i + 1) / 64f)) - Bez(plan, Mathf.Max(0f, (i - 1) / 64f));
            float skew = Mathf.DeltaAngle(Mathf.Atan2(t0.x, t0.y) * Mathf.Rad2Deg, p.Heading * Mathf.Rad2Deg) * Mathf.Deg2Rad, went = 0f, endAt = plan.next.Along(plan.p2.x, plan.p2.y);
            var prev = Bez(plan, i / 64f); var tan = t0;
            while (went < 12f)
            {
                float back = 1f - Mathf.Clamp01(went / 4f);
                if (World.Overlap(prev.x + off.x * back, prev.y + off.y * back, Mathf.Atan2(tan.x, tan.y) + skew * back, World.CAR_HALF_L + 0.2f, World.CAR_HALF_W + 0.25f, n.x, n.z, n.heading, n.halfL, n.halfW)) return false;
                i++; var q = i <= 64 ? Bez(plan, i / 64f) : plan.next.Point(endAt + plan.next.dir * 0.25f * (i - 64)); tan = q - prev; went += tan.magnitude; prev = q;
            }
            return true;
        }

        /// <summary>In a turn: where its middle will be a moment on along the curve, and its heading there. The planner model's input
        /// asks here too: it had its own sum, which came out up to a metre further on when the car was off the curve, and the
        /// autopilot then braked for a car beside it that the model was not told of.</summary>
        public static void BodySoon(TurnPlan plan, Vector2 pos, float v, out Vector2 at, out float h)
        {
            int i = 0; float bestD = float.MaxValue;
            for (int k = 0; k <= 64; k++) { float d = (Bez(plan, k / 64f) - pos).sqrMagnitude; if (d < bestD) { bestD = d; i = k; } }
            float want = Mathf.Max(0.6f, v * 0.6f), went = 0f; at = pos;
            while (i < 64 && went < want) { i++; var q = Bez(plan, i / 64f); went += (q - at).magnitude; at = q; }
            var tan = Bez(plan, Mathf.Min(1f, (i + 1) / 64f)) - Bez(plan, Mathf.Max(0f, (i - 1) / 64f));
            h = Mathf.Atan2(tan.x, tan.y);
        }

        /// <summary>A long vehicle turning beside the car, `d` metres of the car's way on: does its tail, swinging out, meet it there?</summary>
        public static bool TailIn(Npc n, float x, float z, float h, float d, float v)
        {
            if (!Traffic.TAIL_LOOK || !n.turning || n.halfL <= 2.6f || d < 0.01f) return false;
            Traffic.FurtherOn(n, d * n.v / Mathf.Max(v, 1f), out float nx, out float nz, out float nh);
            return World.Overlap(x, z, h, World.CAR_HALF_L + 0.1f, World.CAR_HALF_W + 0.2f, nx, nz, nh, n.halfL, n.halfW);
        }

        public static bool SWEEP_TURNS = System.Environment.GetEnvironmentVariable("SWEEPTURN") != "0";
        /// <summary>In a turn: metres it can still drive before its body, going where the car really goes, meets something standing
        /// or creeping (infinity: nothing). At full lock it runs up to a metre wide of the curve: turning right it went half into
        /// the inner lane, and into the last car of the queue standing there, which was on nobody's path until it was 5 m off.</summary>
        public static float TurnSweep(IPose p, TurnPlan plan, float v, List<Npc> npcs) => Sweep(p, plan, plan.next, v, npcs);

        /// <summary>The same out of a turn, or pushed off its lane: on a straight road, its middle or its nose not yet where its lane
        /// goes (the arc of the moment bends away from what it will come back beside). Infinity when it is on its lane, or changing.</summary>
        public static float BackSweep(IPose p, Route r, float v, List<Npc> npcs)
        {
            if (r.Changing || Mathf.Abs(r.Across(p.X, p.Z) - r.LaneCentre()) < 0.4f && Mathf.Abs(Mathf.DeltaAngle(p.Heading * Mathf.Rad2Deg, r.Heading() * Mathf.Rad2Deg)) < 4f) return float.PositiveInfinity;
            return Sweep(p, null, r, v, npcs);
        }

        static float Sweep(IPose p, TurnPlan plan, Route to, float v, List<Npc> npcs)
        {
            float room = float.PositiveInfinity; if (!SWEEP_TURNS) return room;
            float sweep = Mathf.Min(14f, v * v / 4f + 4f); List<Npc> near = null;
            foreach (var n in npcs)
            {
                float ox = n.x - p.X, oz = n.z - p.Z;
                if (n.v > 2f || ox * ox + oz * oz > (sweep + 9f) * (sweep + 9f)) continue;
                if (World.Overlap(p.X, p.Z, p.Heading, World.CAR_HALF_L + 0.1f, World.CAR_HALF_W + 0.12f, n.x, n.z, n.heading, n.halfL, n.halfW)) continue; // (that close already: else it could not move off)
                (near ??= new List<Npc>()).Add(n);
            }
            if (near == null) return room;
            const float STEP = 0.25f; float x = p.X, z = p.Z, h = p.Heading, pace = Mathf.Max(v, 1.5f), rch = Mathf.Clamp(4f + 0.5f * v, 5f, 9f);
            float endAt = plan != null ? to.Along(plan.p2.x, plan.p2.y) : 0f; int best = 0; float bestD = float.MaxValue; var pos = new Vector2(x, z);
            for (int i = 0; i <= 64 && plan != null; i++) { float d = (Bez(plan, i / 64f) - pos).sqrMagnitude; if (d < bestD) { bestD = d; best = i; } }
            float st = p is Ego e ? e.steer : float.NaN;
            for (float went = 0f; went <= sweep; went += STEP)
            {
                // The way it steers (as Expert), the wheel turning no faster than it does.
                pos = new Vector2(x, z);
                while (plan != null && best < 64 && (Bez(plan, (best + 1) / 64f) - pos).sqrMagnitude <= (Bez(plan, best / 64f) - pos).sqrMagnitude) best++;
                Vector2 aim = Vector2.zero; bool found = false, past = plan == null || (to.Along(x, z) - endAt) * to.dir > 0f;
                // (Past the curve's end it steers as on a straight road, looking further on: slower back into the middle of its lane.)
                if (past) rch = Mathf.Clamp(5f + 0.7f * v, 6f, 16f);
                for (int i = best; i <= 64 && !found && !past; i++) { var q = Bez(plan, i / 64f); if ((q - pos).magnitude >= rch) { aim = q; found = true; } }
                if (!found) aim = to.Point(past ? to.Along(x, z) + to.dir * rch : endAt + to.dir * (rch - (plan.p2 - pos).magnitude));
                float dx = aim.x - x, dz = aim.y - z, sin = Mathf.Sin(h), cos = Mathf.Cos(h);
                float want = Mathf.Clamp(Mathf.Atan(2f * WHEELBASE * Mathf.Sin(Mathf.Atan2(dx * cos - dz * sin, dx * sin + dz * cos)) / rch), -0.5f, 0.5f);
                st = float.IsNaN(st) ? want : st + Mathf.Clamp(want - st, -1.8f * STEP / pace, 1.8f * STEP / pace);
                h += STEP / WHEELBASE * Mathf.Tan(st); x += Mathf.Sin(h) * STEP; z += Mathf.Cos(h) * STEP;
                foreach (var n in near) if (World.Overlap(x, z, h, World.CAR_HALF_L + 0.1f, World.CAR_HALF_W + 0.12f, n.x, n.z, n.heading, n.halfL, n.halfW)) return went;
            }
            return room;
        }

        /// <summary>In a turn: metres from the front bumper along its way to where it stops for people on the crossing the
        /// turn ends over (it stands from 3 m of that place on: StopBrake).</summary>
        public static float ToExitCrossing(TurnPlan q, float x, float z)
        {
            var pos = new Vector2(x, z); int best = 0; float bestD = float.MaxValue;
            for (int i = 0; i <= 64; i++) { float d = (Bez(q, i / 64f) - pos).sqrMagnitude; if (d < bestD) { bestD = d; best = i; } }
            return PathTo(q, pos, best) - World.CAR_HALF_L;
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

        /// <summary>How far (x, z) is from the curve of the turn under way (not a roundabout's: 0 there).</summary>
        public static float OffTurn(TurnPlan q, float x, float z)
        {
            if (q.round) return 0f;
            var at = new Vector2(x, z); float best = float.PositiveInfinity; var prev = q.p0;
            for (int i = 1; i <= 24; i++)
            {
                var b = Bez(q, i / 24f); var ab = b - prev;
                float u = Mathf.Clamp01(Vector2.Dot(at - prev, ab) / Mathf.Max(1e-4f, ab.sqrMagnitude));
                best = Mathf.Min(best, (prev + u * ab - at).magnitude);
                prev = b;
            }
            return best;
        }

        static float Steer(IPose p, Vector2 target, float reach)
        {
            float dx = target.x - p.X, dz = target.y - p.Z;
            float sin = Mathf.Sin(p.Heading), cos = Mathf.Cos(p.Heading);
            return Mathf.Atan(2f * WHEELBASE * Mathf.Sin(Mathf.Atan2(dx * cos - dz * sin, dx * sin + dz * cos)) / reach);
        }

        public static Command Expert(IPose p, Route r, List<Npc> npcs, float t, Walkers people = null, TurnPlan plan = null)
        {
            float v = Mathf.Max(0f, p.V);
            float s = r.Along(p.X, p.Z); HeldBy = null; AcrossBy = null;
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
                float acc = Idm.Follow(v, plan.turn > 0 ? 4f : 6f, float.PositiveInfinity, 0f);
                plan.yielding = false;
                if (SomeoneOn(plan.next.axis, plan.next.road, plan.exitZp, people, true))
                {
                    acc = Mathf.Min(acc, Idm.Follow(v, 2f, float.PositiveInfinity, 0f)); // creeping while someone crosses
                    float gap = PathTo(plan, pos, best) - World.CAR_HALF_L;
                    if (gap > -1f) { acc = Mathf.Min(acc, StopBrake(v, Mathf.Max(0f, gap)).accel); plan.yielding = true; }
                }
                // Anyone on or by the curve ahead (stepping off the corner, crossing where the car swings through,
                // not only on the crossing at its end): stop short of them. Before, a right turn on a fresh green
                // ran into someone still crossing by the corner at 4 m/s.
                if (people != null)
                {
                    // (And on along the new lane: the crossing lies just past the curve's end, so a car already past
                    // where it stops for it drove at 2 m/s into someone it had had in front of it for a second and a half.)
                    float along2 = 0f, endAt = plan.next.Along(plan.p2.x, plan.p2.y); var prev = pos;
                    for (int i = best; along2 < 15f; i += 2)
                    {
                        var q = i <= 64 ? Bez(plan, i / 64f) : plan.next.Point(endAt + plan.next.dir * 0.25f * (i - 64)); along2 += (q - prev).magnitude; prev = q;
                        if (along2 < World.CAR_HALF_L) continue; // beside the car's own body: braking would not help
                        foreach (var w in people.all)
                        {
                            // Someone walking near the curve; someone standing (waiting for the car) only right on it.
                            if (!w.active || (new Vector2(w.x, w.z) - q).magnitude > World.CAR_HALF_W + (w.stopped ? 0.4f : 0.9f) || Seen != null && !Seen(w)) continue;
                            acc = Mathf.Min(acc, StopBrake(v, Mathf.Max(0f, along2 - World.CAR_HALF_L - 0.8f)).accel);
                            plan.yielding = true;
                        }
                    }
                    if (MeetsSomeone(p, plan, pos, best, v, people, out float until, out var met))
                    {
                        float need = v / (2f * Mathf.Max(until, 0.05f)), was = acc;
                        if (need > 3.5f) need = EMERGENCY_BRAKE; // hard at all: then all there is (just enough left 0.6 m)
                        acc = Mathf.Min(acc, v < 0.3f ? -2f : need < START_BRAKING ? acc : -Mathf.Min(need, EMERGENCY_BRAKE));
                        if (acc < was - 0.5f) HeldBy = met;
                        plan.yielding = true;
                    }
                }
                // The most the pedal may be, whatever is decided further down: `must`, for people, animals and a car right ahead.
                float sn = Mathf.Sin(p.Heading), cs = Mathf.Cos(p.Heading), must = plan.yielding ? acc : float.PositiveInfinity;
                foreach (var n in npcs)
                {
                    float ox = n.x - p.X, oz = n.z - p.Z, ah = ox * sn + oz * cs, sd = -ox * cs + oz * sn;
                    // Its box, at its angle, reaching towards ours.
                    float rl = n.heading - p.Heading;
                    float across = World.CAR_HALF_L * Mathf.Abs(Mathf.Sin(rl)) + World.CAR_HALF_W * Mathf.Abs(Mathf.Cos(rl));
                    if (ah > 0f && ah < 2f * World.CAR_HALF_L + 3f && Mathf.Abs(sd) < World.CAR_HALF_W + across + 0.25f && !ComesBy(p, plan, n)) acc = must = Mathf.Min(acc, -6f);
                }
                // One from the other way that has set off since (over its red, or not seen to): where both will be.
                if (LookAcross && !plan.round) { acc = OutOfItsWay(p, plan, pos, best, v, acc, must, npcs, out var by); if (by != null) AcrossBy = by; }
                // Where its body will be a moment on along the curve: not into the side of a car beside it (turning, its
                // front swung into one creeping up the next lane). Only if not already that close (else it could not move off).
                {
                    BodySoon(plan, pos, v, out var prev, out float h);
                    foreach (var n in npcs)
                    {
                        if (Mathf.Abs(n.x - p.X) > 12f || Mathf.Abs(n.z - p.Z) > 12f) continue;
                        if (World.Overlap(p.X, p.Z, p.Heading, World.CAR_HALF_L + 0.1f, World.CAR_HALF_W + 0.15f, n.x, n.z, n.heading, n.halfL, n.halfW)) continue;
                        if (World.Overlap(prev.x, prev.y, h, World.CAR_HALF_L + 0.1f, World.CAR_HALF_W + 0.15f, n.x, n.z, n.heading, n.halfL, n.halfW))
                            acc = Mathf.Min(acc, StopBrake(v, 0f).accel);
                    }
                }
                // What stands or goes its way on the path ahead (the rest of the curve, then the new lane): followed as on
                // a straight road. Before, a car in a turn braked for one ahead only when their middles were 7.6 m
                // apart, whatever its length: coming out of the roundabout at 6 m/s behind a bus that was stopping, it
                // braked with its nose a metre from the bus's tail, and hit it (the autopilot's own answers, given
                // five times a second; answering every step it stopped with nothing to spare).
                // (Not one driving across the path further on: it will be gone, and who goes first there is settled
                // before the turn begins.)
                {
                    List<Npc> near = null;
                    foreach (var n in npcs)
                    {
                        float ox = n.x - p.X, oz = n.z - p.Z;
                        if (ox * ox + oz * oz > 34f * 34f) continue;
                        if (World.Overlap(p.X, p.Z, p.Heading, World.CAR_HALF_L + 0.1f, World.CAR_HALF_W + 0.15f, n.x, n.z, n.heading, n.halfL, n.halfW)) continue;
                        (near ??= new List<Npc>()).Add(n);
                    }
                    if (near != null)
                    {
                        float went = 0f, cap = plan.turn > 0 ? 4f : 6f, endAlong = plan.next.Along(plan.p2.x, plan.p2.y); var prev = pos; bool found2 = false;
                        for (int i = best + 1; went < 25f && !found2; i++)
                        {
                            Vector2 q, tan;
                            if (i <= 64) { if (i % 2 != 0 && i != 64) { var m = Bez(plan, i / 64f); went += (m - prev).magnitude; prev = m; continue; } q = Bez(plan, i / 64f); tan = Bez(plan, Mathf.Min(1f, (i + 1) / 64f)) - Bez(plan, Mathf.Max(0f, (i - 1) / 64f)); }
                            else { float al = endAlong + plan.next.dir * 0.75f * (i - 64); q = plan.next.Point(al); tan = plan.next.Point(al + plan.next.dir) - q; }
                            went += (q - prev).magnitude; prev = q;
                            if (went < 0.5f) continue;
                            float h = Mathf.Atan2(tan.x, tan.y);
                            foreach (var n in near)
                            {
                                float rel = n.heading - h, theirs = n.v * Mathf.Cos(rel);
                                if (n.v > 2f && theirs < 0.5f * n.v) continue;
                                if (!World.Overlap(q.x, q.y, h, World.CAR_HALF_L + 0.1f, World.CAR_HALF_W + 0.1f, n.x, n.z, n.heading, n.halfL, n.halfW)) continue;
                                acc = Mathf.Min(acc, Idm.Follow(v, cap, went, v - Mathf.Max(0f, theirs)));
                                found2 = true; break;
                            }
                        }
                    }
                }
                {
                    float room = TurnSweep(p, plan, v, npcs);
                    if (!float.IsInfinity(room)) acc = Mathf.Min(acc, StopBrake(v, room + 1.1f).accel);
                }
                // (In a turn it brakes at 6 m/s² at most, whatever was worked out above with 9: tried with 9, 416 staged turns came out the same.)
                return new Command { steer = Mathf.Clamp(Steer(p, aim, rch), -0.5f, 0.5f), accel = Mathf.Clamp(Mathf.Min(acc, must), -6f, 2.5f) };
            }

            float reach = Mathf.Clamp(5f + 0.7f * v, 6f, 16f);
            (float cap, float shift) careful = Caution != null && (plan == null || !plan.active) ? Caution(r, s) : (float.PositiveInfinity, 0f);
            Vector2 target = r.Point(s + r.dir * reach, careful.shift);
            float dx = target.x - p.X, dz = target.y - p.Z;
            float sin = Mathf.Sin(p.Heading), cos = Mathf.Cos(p.Heading);
            float ahead = dx * sin + dz * cos;
            float left = dx * cos - dz * sin;
            float steer = Mathf.Atan(2f * WHEELBASE * Mathf.Sin(Mathf.Atan2(left, ahead)) / reach);

            // 90 % of the limit here (45 km/h in town, 27 by a school), slowing in time for a lower one ahead
            // (1.5 m/s², down to it by the sign), and no faster than it can stop within what it sees.
            float cruise = Cruise(r, s, v);
            float accel = Idm.Follow(v, Mathf.Min(Mathf.Min(cruise, SightSpeed(SightReach)), careful.cap), float.PositiveInfinity, 0f);
            foreach (var n in npcs)
            {
                float along = r.Along(n.X, n.Z), gap = (along - s) * r.dir;
                if (gap <= 0f || gap > 80f) continue;
                // In the path: beside where this car's middle will be when its front reaches the other's back
                // (changing lanes the path bends, and a car being gone round drops out of it).
                // A car at an angle (turning, or across the road in a junction) reaches further sideways than its
                // middle; before, one standing across the lane with its middle just outside was driven into.
                float rel = n.Heading - r.Heading();
                float reachAcross = n.halfL * Mathf.Abs(Mathf.Sin(rel)) + n.halfW * Mathf.Abs(Mathf.Cos(rel));
                float reachAlong = n.halfL * Mathf.Abs(Mathf.Cos(rel)) + n.halfW * Mathf.Abs(Mathf.Sin(rel));
                // Half a metre to spare from something ahead; once it is already beside the car, only what it
                // takes not to touch (else a car crossing just past the nose held it, and it held that car).
                float spare = Mathf.Clamp(0.15f + 0.1f * (gap - World.CAR_HALF_L - reachAlong), 0.15f, 0.5f);
                if (Mathf.Abs(r.Across(n.X, n.Z) - r.CentreAt(along - r.dir * (World.CAR_HALF_L + reachAlong))) > World.CAR_HALF_W + reachAcross + spare) continue;
                float theirs = Mathf.Max(0f, n.V * Mathf.Cos(rel));
                accel = Mathf.Min(accel, Idm.Follow(v, cruise, gap - World.CAR_HALF_L - reachAlong, v - theirs));
            }
            // Keep a crossing clear: a queue standing just past one leaves no room for this car beyond it, so it stops
            // short of the crossing instead of on it (it stood on a zebra in a queue).
            {
                float Near(float c, float w) => (c - r.dir * w / 2f - s) * r.dir - World.CAR_HALF_L;
                void Keep(float c, float w)
                {
                    float dn = Near(c, w);
                    if (dn < 0.3f || dn > 30f) return;
                    float far = c + r.dir * w / 2f;
                    foreach (var n in npcs)
                    {
                        if (n.v > 6f) continue;
                        float along = r.Along(n.X, n.Z);
                        if (Mathf.Abs(r.Across(n.X, n.Z) - r.CentreAt(along)) > 1.9f) continue;
                        // Where it will stand if it is slowing to a stop (a slow car just past the crossing stopped
                        // there as this one followed it over, leaving it on the crossing).
                        float past = (along - r.dir * n.halfL - far) * r.dir + (n.v > 2f ? n.v * n.v / 6f : 0f);
                        if (past > -0.5f && past < 2f * World.CAR_HALF_L + Idm.MIN_GAP) { accel = Mathf.Min(accel, StopBrake(v, Mathf.Max(0f, dn - 0.5f)).accel); return; }
                    }
                }
                for (int k = 0; k < World.N_ROADS; k++)
                {
                    Keep(World.RoadPos(k) + r.dir * World.WALK, World.WALK_W); // the crossing beyond a junction
                    // and the one before it: a car turning off ahead and stopped for people just past it (it followed
                    // it over on green, then stood on the crossing through the whole red).
                    Keep(World.RoadPos(k) - r.dir * World.WALK, World.WALK_W);
                }
                for (int sp = 0; sp < World.N_ROADS - 1; sp++) if (World.MidZebra(r.axis, r.road, sp)) Keep(World.ZebraPos(sp), World.ZEBRA_W);
            }
            // Where the car itself will go (not where the lane goes): its box swept along the arc it is steering, up to
            // the distance it needs to stop. The lane path bends round things, but the car lags its path through a
            // lane change and cuts the corner; this stops it short of a tail it would clip.
            {
                float k = Mathf.Tan(Mathf.Clamp(steer, -0.5f, 0.5f)) / WHEELBASE, reachSweep = Mathf.Min(18f, v * v / 8f + 4f);
                foreach (var n in npcs)
                {
                    float ox = n.X - p.X, oz = n.Z - p.Z;
                    if (ox * ox + oz * oz > (reachSweep + 9f) * (reachSweep + 9f)) continue;
                    if (ox * sin + oz * cos < -2f) continue;
                    float hx = p.X, hz = p.Z, hh = p.Heading;
                    for (float d = 0f; d <= reachSweep; d += 0.75f)
                    {
                        if (World.Overlap(hx, hz, hh, 2.5f + 0.1f, World.CAR_HALF_W + 0.12f, n.X, n.Z, n.Heading, n.halfL, n.halfW) || TailIn(n, hx, hz, hh, d, v))
                        {
                            // Within a hand's breadth of it already: hold still (a stall part way across is backed out
                            // of); before, this was left to rules that did not see it, and the corner went in.
                            if (d < 0.01f) { accel = Mathf.Min(accel, v > 0.2f ? -4f : -1f); break; }
                            accel = Mathf.Min(accel, StopBrake(v, d + 1.1f).accel);
                            break;
                        }
                        hh += k * 0.75f; hx += Mathf.Sin(hh) * 0.75f; hz += Mathf.Cos(hh) * 0.75f;
                    }
                }
            }
            float backTo = BackSweep(p, r, v, npcs);
            if (!float.IsInfinity(backTo)) accel = Mathf.Min(accel, StopBrake(v, backTo + 1.1f).accel);
            if (LookAcross && v > 0.5f)
            {
                float outA = WayOut(p, r, steer, v, accel, npcs, out var across);
                if (outA < accel) { accel = outA; AcrossBy = across; }
            }
            var stop = r.NextStop(s);
            if (stop.cross >= 0 && stop.dist < 25f && stop.dist > 0.5f && (plan == null || plan.turn == 0 || plan.at != stop.cross) && !BoxFree(r, stop.cross, npcs))
                accel = Mathf.Min(accel, StopBrake(v, stop.dist).accel); // no room past the junction: wait outside it
            // Something across the junction ahead (a car from the cross road waiting in it to turn left, or finishing
            // its turn as the lights change): wait at the line until it has cleared (on green the car drove in and
            // one waiting there turned left across its nose).
            if (stop.cross >= 0 && stop.dist > 0.3f && stop.dist < 15f && v * v / 8f < stop.dist)
            {
                float cx = r.axis == Axis.NS ? World.RoadPos(r.road) : World.RoadPos(stop.cross), cz = r.axis == Axis.NS ? World.RoadPos(stop.cross) : World.RoadPos(r.road);
                float h = r.Heading();
                foreach (var o in npcs)
                    if (!o.still && Mathf.Abs(o.X - cx) < World.HALF && Mathf.Abs(o.Z - cz) < World.HALF && Mathf.Abs(Mathf.Sin(o.Heading - h)) > 0.35f)
                    { accel = Mathf.Min(accel, StopBrake(v, stop.dist).accel); break; }
            }
            if (stop.cross >= 0 && stop.dist < 90f)
            {
                Light state = r.LightAt(stop.cross, t);
                float sd = stop.dist;
                // A side road's line: stop with the nose 0.8 m from it (not 1.5 as at lights: the line is where one
                // looks from); once stopped (a full second at DUR), roll up to 0.3 m at a walk to look along the
                // main road, as drivers do.
                bool crawl = false;
                if (state == Light.Red && Signals.SideRoad(r.axis, r.road, stop.cross, out _))
                {
                    float mark = SideLineReady ? (SideCreep > 0f ? -SideCreep : 0.3f) : 0.8f;
                    sd = stop.dist + 1.5f - mark;
                    // Come up the last metres at a crawl (slowed early, it stood 1.2 m back: StopBrake holds a car
                    // under 0.3 m/s anywhere within 1.5 m of its mark).
                    if (stop.dist < 3f && v < 1f)
                    {
                        crawl = true;
                        float want = stop.dist > mark + 0.05f ? Mathf.Min(0.8f, 0.9f * Mathf.Sqrt(stop.dist - mark)) : 0f;
                        accel = Mathf.Min(accel, want <= 0f ? -3f : (want - v) * 3f);
                    }
                }
                var brake = StopBrake(v, sd);
                if (crawl) brake.accel = float.PositiveInfinity;
                if (state == Light.Red || (state == Light.Yellow && YellowStops(brake.need, r.IntoYellow(stop.cross, t))))
                    accel = Mathf.Min(accel, brake.accel);
                else if (state == Light.Yellow) { float hard = YellowLate(v, stop.dist, r.IntoYellow(stop.cross, t)); if (hard > 0f) accel = Mathf.Min(accel, -hard); }
            }
            // Crept a little over the line (behind a car turning off ahead) but not into the junction, and the light
            // not green: wait there. The line behind it was no longer the next stop, and it went on into the junction
            // on red, into a car crossing on its green.
            for (int k = 0; k < World.N_ROADS; k++)
            {
                float d = (World.RoadPos(k) - r.dir * World.STOP_DIST - s) * r.dir - World.CAR_HALF_L;
                bool atEdge = SideLineReady && SideCreep > 1.3f && d > -SideCreep - PastMark;
                if (d > -0.3f || d < -(World.STOP_DIST - World.HALF) && !atEdge) continue;
                if (HeldAtEdge(r, k, d, v, t, out float pull)) { accel = Mathf.Min(accel, pull); continue; }
                if (v > 2f) continue;
                // Rolling up past a side road's line to see round a kiosk: on to its mark at a walk, then wait.
                // (Before the turn's own rules: with a turn planned there it skipped this, the line was behind
                // it, and it drove out into the main road unbidden and was hit, round 14.)
                if (SideLineReady && SideCreep > 0f && d > -SideCreep - PastMark && r.LightAt(k, t) != Light.Green && Signals.SideRoad(r.axis, r.road, k, out _))
                {
                    float want = d > -SideCreep + 0.05f ? Mathf.Min(0.8f, 0.9f * Mathf.Sqrt(d + SideCreep)) : 0f;
                    accel = Mathf.Min(accel, want <= 0f ? -3f : (want - v) * 3f);
                    continue;
                }
                if (d < -(World.STOP_DIST - World.HALF) || plan != null && plan.turn != 0 && plan.at == k) continue; // turning there: the turn's own rules
                if (r.LightAt(k, t) != Light.Green) accel = Mathf.Min(accel, StopBrake(v, 0f).accel);
            }
            // Someone on a zebra ahead: stop a metre short of it and wait until they are off the road.
            float zebra = ZebraStop(r.axis, r.road, r.dir, s, people, World.CAR_HALF_L, true);
            if (zebra < 60f)
            {
                var (need, a) = StopBrake(v, Mathf.Max(0f, zebra));
                accel = Mathf.Min(accel, a);
                // Someone stepping out close ahead: brake as hard as the tyres allow, not the comfortable 6 m/s².
                if (need > MAX_BRAKE) accel = Mathf.Min(accel, -Mathf.Min(EMERGENCY_BRAKE, need * 1.1f));
                // Well past where it should have stopped, and still rolling: held hard to the end. (Eased to 3 m/s² under
                // 1 m/s, as for a gentle stop, it touched a child at 0.6 m/s that it had room to stop for.)
                if (zebra < STOP_MARGIN - 0.5f && v > 0.05f) accel = Mathf.Min(accel, -EMERGENCY_BRAKE);
            }
            // The roundabout: through it at 25 km/h (slowing 1.5 m/s² for it); in the inner lane, stopped where that
            // ends until it has moved over.
            float toRound = Round.Along(r.axis, r.road, r.dir, s);
            if (!float.IsNaN(toRound) && (plan == null || !plan.active))
            {
                if (toRound > -World.HALF - World.CAR_HALF_L && toRound < 60f)
                    accel = Mathf.Min(accel, Idm.Follow(v, Mathf.Sqrt(Round.SPEED * Round.SPEED + 3f * Mathf.Max(0f, toRound - 10f)), float.PositiveInfinity, 0f));
                if (r.lane == 0 && !r.Changing && toRound > World.HALF + 3f && toRound < 150f)
                    accel = Mathf.Min(accel, StopBrake(v, Mathf.Max(0f, toRound - Round.LANE_END - World.CAR_HALF_L)).accel);
            }
            // A turn coming up: slow to turning speed, and for a left turn wait at the junction for a gap.
            if (plan != null && plan.turn != 0 && plan.at >= 0)
            {
                float entry = (r.Along(plan.p0.x, plan.p0.y) - s) * r.dir;
                // (Down to it at 1.5 m/s², there 6 m before the curve: at 30 m all at once, it braked at 9 m/s².)
                float turnV = plan.turn > 0 ? 4f : 6f;
                if (entry < 70f) accel = Mathf.Min(accel, Idm.Follow(v, Mathf.Sqrt(turnV * turnV + 3f * Mathf.Max(0f, entry - 6f)), float.PositiveInfinity, 0f));
                plan.yielding = false;
                if (entry < 30f && SomeoneOn(plan.next.axis, plan.next.road, plan.exitZp, people, true))
                {
                    float gap = Mathf.Max(0f, entry) + PathTo(plan, plan.p0, 0) - World.CAR_HALF_L;
                    // While the line is still ahead, wait there: from a kerb lane the curve is too short to stand on, and
                    // it stood with its middle on the near crossing.
                    // (For 6 s: with people coming one after another it then edges up to the curve, as drivers do.)
                    if (stop.cross == plan.at && stop.dist > 0.3f && plan.turn > 0 && plan.waited < 6f) gap = Mathf.Min(gap, stop.dist);
                    accel = Mathf.Min(accel, StopBrake(v, Mathf.Max(0f, gap)).accel); plan.yielding = true;
                }
                bool turnerFirst = false;
                bool egoIn = Mathf.Abs(s - World.RoadPos(plan.at)) < World.HALF;
                bool clear = plan.turn > 0 || plan.round || LeftClear(r, plan.at, npcs, plan.waited, egoIn, out turnerFirst);
                if (turnerFirst && egoIn) accel = Mathf.Min(accel, StopBrake(v, 0f).accel); // in the junction: hold where it is (it may have backed out of their way)
                if (turnerFirst && !egoIn && stop.cross == plan.at && stop.dist > 0.3f)
                    accel = Mathf.Min(accel, StopBrake(v, stop.dist).accel); // out of its way, at the line
                // Room on the road it turns into: else it would stand in the junction, across the others.
                // (Waiting for it at the stop line while that is still ahead, not in the junction.)
                // Still before the line it asks for more room (a car more, and slow ones too): else the lane filled
                // while it crossed the line, and it stood waiting on the crossing.
                bool beforeLine = stop.cross == plan.at && stop.dist > 0.3f;
                if (entry > 0.3f && !ExitRoom(plan, npcs, beforeLine && plan.turn > 0 && plan.waited < 6f ? 5f : 0f))
                {
                    clear = false;
                    float waitAt = stop.cross == plan.at && stop.dist > 0.3f ? stop.dist : entry - 0.3f;
                    accel = Mathf.Min(accel, StopBrake(v, Mathf.Max(0f, waitAt)).accel);
                }
                if (!clear && entry < 25f) accel = Mathf.Min(accel, StopBrake(v, Mathf.Max(0f, entry - 0.3f)).accel);
                // Out of a side road (or into the roundabout): not before it has been let go. Rolled up to the
                // junction's edge to look, it stood where the curve starts, and a turn planned there (to the right,
                // after 30 s of waiting to go straight on) began at once, into a car on the main road 1.4 s off.
                bool let = !Signals.SideRoad(r.axis, r.road, plan.at, out _) || r.LightAt(plan.at, t) == Light.Green;
                if (!let && entry < 25f) accel = Mathf.Min(accel, StopBrake(v, Mathf.Max(0f, entry - 0.3f)).accel);
                plan.go = clear && let && entry < 0.6f;
            }
            return new Command { steer = Mathf.Clamp(steer, -0.5f, 0.5f), accel = Mathf.Clamp(accel, -EMERGENCY_BRAKE, 2.5f) };
        }
    }

    /// <summary>The ego car's next turn: where (junction `at`), which way, the curve, and the route after it.</summary>
    public class TurnPlan
    {
        public int at = -1, turn; public bool active, go, yielding, round; public float waited, exitZp, stopAlong;
        public Vector2 p0, pc, p2; public Route next; public int road; // (the road it turns off)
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
        /// <summary>How its speed has been changing over the last quarter of a second or so, m/s² (seen, not told: its brake lights alone
        /// may be stuck on), and the speed it had a step ago.</summary>
        public float pace, vWas;
        public bool SlowingDown => braking && pace < -0.3f;
        /// <summary>A lane change under way: the lane it left and how far across it is (1 = done), and how
        /// long it has stood behind something that does not move.</summary>
        public int laneFrom = -1; public float laneT = 1f, waited;
        /// <summary>At a side road's line of a junction with no lights: when it got there (-1 not yet), how long it
        /// has stood still there, and the junction it has been let go at (-1 none).</summary>
        public float arriveT = -1f, lineWait; public int goAt = -1;
        /// <summary>In the inner lane, waiting near its end before the roundabout to move over into the kerb lane.</summary>
        public bool mergeWait;
        /// <summary>In its turn and stopped for the ego car standing in its way (what the ego goes by to make way: one judged it by
        /// a box, the other by its curve, and they stood).</summary>
        public bool heldByEgo;
        /// <summary>How long it has stood (v under 0.3 m/s).</summary>
        public float standT;
        /// <summary>The junction it last drove into with something across its way in it (counted once; tests).</summary>
        public int busySeen = -1;
        /// <summary>On the main road, stopped at junction `courtesyAt` (its cross road) to let a car out of the side
        /// road that has waited long (since `courtesyT`); `courtesySeen` the last junction it thought about it at.</summary>
        public int courtesyAt = -1, courtesySeen = -1; public float courtesyT;
        public const float CHANGE_TIME = 3f;
        /// <summary>A turn at the next junction: +1 right (from the kerb lane), -1 left (from the inner lane,
        /// after a gap in the oncoming traffic), 0 straight on; `plannedFor` is that junction. While `turning`
        /// the car follows a curve p0 - pc - p2 (u from 0 to 1) onto road `plannedFor` of the other axis.</summary>
        public int turn, plannedFor = -1; public bool turning;
        public UnityEngine.Vector2 p0, pc, p2; public float u, turnLen, turnWait;
        /// <summary>Its size (half length, half width), and whether it is a thing standing in the road rather than a
        /// car driving: a van double-parked with its hazards on (kind 1), or roadworks behind cones (kind 2).</summary>
        public float halfL = World.NPC_HALF_L, halfW = World.CAR_HALF_W;
        public bool still; public int kind;
        public const int CAR = 0, VAN = 1, WORKS = 2, BIKE = 3, MOTO = 4, BUS = 5, EMS = 6;
        /// <summary>An ambulance (ev 1) or a fire engine (ev 2), on a call with its siren and lights on (`siren`) part
        /// of the time; then it keeps to the inner lane at up to 15 m/s and goes straight on, and the traffic ahead of
        /// it moves over to the kerb lane, or slows there and pulls in to the kerb (`pull`, 0..1). It stops for red
        /// lights all the same. `yieldEv`: one is coming up behind this car.</summary>
        public int ev; public bool siren, yieldEv; public float sirenPhase, vbase, pull;
        public bool Ems => kind == EMS;
        /// <summary>Its own top speed, kept down by a school's 30 (most drivers a little over it).</summary>
        public float Vcap
        {
            get
            {
                if (turning || vmax <= World.LIMIT_SCHOOL) return vmax;
                const float OVER = 0.6f;
                if (World.LimitAt(axis, road, dir, s) < World.LIMIT_TOWN) return Mathf.Min(vmax, World.LIMIT_SCHOOL + OVER);
                var lower = World.LowerAhead(axis, road, dir, s, 70f);
                if (lower.dist > 70f) return vmax;
                float vl = lower.limit + OVER;
                return Mathf.Min(vmax, Mathf.Sqrt(vl * vl + 2f * 1.5f * lower.dist));
            }
        }
        public bool Bike => kind == BIKE;
        /// <summary>A city bus: it stops at each stop on its road for 8-15 s (`dwell`), its hazards on, standing in
        /// the kerb lane; the traffic behind goes round it. `served` is the last stop it stood at.</summary>
        public bool Bus => kind == BUS;
        public float dwell; public int served = -1;
        /// <summary>A motorbike courier: quick, and at a red light it rides up between the two lanes of stopped cars
        /// to the front (`split` 0 in its lane .. 1 on the line between the lanes).</summary>
        public bool Moto => kind == MOTO;
        public float split;

        /// <summary>A long one moves over along the road, not in a given time: at walking pace a bus stood at 30 degrees in its move, its nose
        /// over the middle line in front of whoever came the other way.</summary>
        public float ChangePace => halfL > 3.5f ? Mathf.Clamp(v / 7f, 0.15f, 1f) : 1f;
        public void Place()
        {
            float r = World.RoadPos(road), off = World.LANE_OFFSETS[lane], dOff = 0f;
            if (laneT < 1f && laneFrom >= 0)
            {
                float a = World.LANE_OFFSETS[laneFrom], b = off, t = laneT;
                off = Mathf.Lerp(a, b, t * t * (3f - 2f * t));
                dOff = (b - a) * 6f * t * (1f - t) / CHANGE_TIME * ChangePace; // sideways speed, to turn the car into the move
            }
            if (split > 0f) off = Mathf.Lerp(off, (World.LANE_OFFSETS[0] + World.LANE_OFFSETS[1]) / 2f, split); // the line between the lanes
            if (pull > 0f && lane == 1) off += 0.55f * pull * pull * (3f - 2f * pull); // in to the kerb for a siren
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
        /// <summary>Things standing in a lane (double-parked vans, roadworks), and the cars and these together, for
        /// those who must keep clear of both.</summary>
        public readonly List<Npc> blockers = new List<Npc>();
        public readonly List<Npc> everything = new List<Npc>();

        public Traffic(Rng rnd, int perDirection, IPose avoid, uint salt = 0, bool hazards = false)
        {
            turnRng = new Rng(3301u + salt); riderRng = new Rng(9311u + salt);
            if (hazards) PlaceHazards(new Rng(7717u + salt), avoid);
            if (hazards) PlaceBusStops(new Rng(7741u + salt));
            foreach (Axis axis in new[] { Axis.NS, Axis.EW })
                for (int road = 0; road < World.N_ROADS; road++)
                    foreach (int dir in new[] { 1, -1 })
                        for (int n = 0; n < perDirection; n++) Spawn(rnd, axis, road, dir, avoid, World.LO + 10f, World.HI - 10f);
            // People on bicycles in the kerb lane on a random day, at 4-6 m/s: the traffic and the ego car queue
            // behind them and go round when the other lane is free. Their own stream, and placed first in the
            // city, so the cars keep clear of them.
            if (hazards)
            {
                var bikes = new Rng(9203u + salt);
                for (int i = 0; i < 10; i++)
                {
                    var axis = bikes.Next() < 0.5f ? Axis.NS : Axis.EW;
                    int road = Mathf.FloorToInt(bikes.Next() * World.N_ROADS) % World.N_ROADS;
                    Spawn(bikes, axis, road, bikes.Next() < 0.5f ? 1 : -1, avoid, -10f, World.CITY + 10f, Npc.BIKE);
                }
                var motos = new Rng(9241u + salt);
                for (int i = 0; i < 8; i++)
                {
                    var axis = motos.Next() < 0.5f ? Axis.NS : Axis.EW;
                    int road = Mathf.FloorToInt(motos.Next() * World.N_ROADS) % World.N_ROADS;
                    Spawn(motos, axis, road, motos.Next() < 0.5f ? 1 : -1, avoid, -10f, World.CITY + 10f, Npc.MOTO);
                }
                // Buses, each on a road with stops on its side.
                var buses = new Rng(9277u + salt);
                for (int i = 0; i < 6 && busStops.Count > 0 && WithBuses; i++)
                {
                    var st = busStops[Mathf.FloorToInt(buses.Next() * busStops.Count) % busStops.Count];
                    Spawn(buses, st.axis, st.road, st.dir, avoid, -10f, World.CITY + 10f, Npc.BUS);
                }
            }
            // An ambulance and a fire engine, each on a call (siren on) for 100 s in every 240.
            if (hazards && WithEmergency)
            {
                var ems = new Rng(9431u + salt);
                for (int i = 0; i < 2; i++)
                {
                    var axis = ems.Next() < 0.5f ? Axis.NS : Axis.EW;
                    int road = Mathf.FloorToInt(ems.Next() * World.N_ROADS) % World.N_ROADS;
                    Spawn(ems, axis, road, ems.Next() < 0.5f ? 1 : -1, avoid, -10f, World.CITY + 10f, Npc.EMS);
                }
            }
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
            everything.AddRange(npcs); everything.AddRange(blockers);
        }

        /// <summary>Roadworks and double-parked vans in the middle of some blocks: 6 of each, one at most to a side of
        /// a block, clear of the junctions and the zebras, none within 40 m of the start.</summary>
        void PlaceHazards(Rng r, IPose avoid)
        {
            var taken = new HashSet<(Axis, int, int, int)>();
            for (int i = 0, tries = 0; i < 12 && tries < 300; tries++)
            {
                var axis = r.Next() < 0.5f ? Axis.NS : Axis.EW;
                int road = Mathf.FloorToInt(r.Next() * World.N_ROADS) % World.N_ROADS, span = Mathf.FloorToInt(r.Next() * (World.N_ROADS - 1)) % (World.N_ROADS - 1);
                int dir = r.Next() < 0.5f ? 1 : -1;
                if (!taken.Add((axis, road, span, dir))) continue;
                int kind = i < 6 ? Npc.WORKS : Npc.VAN;
                float halfL = kind == Npc.WORKS ? 7f : 2.7f;
                float s = World.RoadPos(span) + World.HALF + 14f + halfL + r.Next() * (World.BLOCK - 28f - 2f * halfL);
                if (World.MidZebra(axis, road, span) && Mathf.Abs(s - World.ZebraPos(span)) < halfL + 6f) { taken.Remove((axis, road, span, dir)); continue; }
                // Nothing on the way up to the roundabout: its inner lane ends there, and one standing in the kerb
                // lane left no way past at all (the ego and all behind it stood for minutes).
                float toRound = Round.Along(axis, road, dir, s);
                if (!float.IsNaN(toRound) && toRound > 0f && toRound < Round.LANE_END + 45f + halfL) { taken.Remove((axis, road, span, dir)); continue; }
                int lane = kind == Npc.VAN ? 1 : r.Next() < 0.7f ? 1 : 0;
                var b = new Npc { axis = axis, road = road, dir = dir, lane = lane, s = s, vmax = 0f, v = 0f, still = true, kind = kind, halfL = halfL, halfW = kind == Npc.WORKS ? 1.3f : 1.0f };
                b.Place();
                if (Mathf.Abs(b.x - avoid.X) + Mathf.Abs(b.z - avoid.Z) < 40f) { taken.Remove((axis, road, span, dir)); continue; }
                blockers.Add(b); i++;
            }
        }

        /// <summary>A bus stop: where on which road a bus stands (its centre), in the kerb lane.</summary>
        public struct BusStop { public Axis axis; public int road, dir; public float s; }
        public readonly List<BusStop> busStops = new List<BusStop>();
        readonly Rng riderRng;
        /// <summary>For tests: a day without the buses (to replay a day from before they came).</summary>
        public static bool WithBuses = true;
        /// <summary>For tests: a day without the ambulance and fire engine; and one with their sirens on all the time.</summary>
        public static bool WithEmergency = true, SirenAlways;
        public const float SIREN_CYCLE = 240f, SIREN_ON = 100f, EV_SPEED = 15f;
        int emsMade;
        /// <summary>Seconds a siren was held up by a car in its lane ahead within 25 m (not at a red), the ego car apart.</summary>
        public float evHeldByTraffic;
        /// <summary>The ego held behind a van or roadworks asks the queue in the other lane to let it in: which lane
        /// (-1 none), on which road, and where it is.</summary>
        public int mergeLane = -1; public Route mergeRoute; public float mergeAt;
        /// <summary>The room, bumper to bumper, the ego car needs in front of one standing behind it in the other lane to move
        /// over, and a traffic car at its lane's end needs. The one that lets them in goes by the same number (and a hand more):
        /// with another, it stood for one that would not come, and both stood for good (three times, in three places).
        /// (A motorcycle, that may come up between the lanes, more; not once it has stood for 3 s: one 63 cm behind the ego's
        /// tail was standing for the ego, and the ego for it.)</summary>
        public static float EgoMergeRoom(Npc behind) => behind.Moto && behind.standT < 3f ? 1.5f : 0.3f;
        public const float MERGE_ROOM = 1f;
        readonly List<Npc> sirens = new List<Npc>();
        /// <summary>No junction (with its crossings) and no mid-block zebra on this road between `from` and `to`
        /// (along it): where an ambulance or fire engine may go by a car on its right. In a junction or at a
        /// crossing one passing on the inside meets a car turning right or someone stepping out (critic, round 16).</summary>
        public static bool OpenRoad(Axis axis, int road, float from, float to)
        {
            float a = Mathf.Min(from, to), b = Mathf.Max(from, to);
            for (int k = 0; k < World.N_ROADS; k++)
            {
                float j = World.RoadPos(k);
                if (j + World.WALK + World.WALK_W + 2f > a && j - World.WALK - World.WALK_W - 2f < b) return false;
            }
            for (int sp = 0; sp < World.N_ROADS - 1; sp++)
                if (World.MidZebra(axis, road, sp))
                {
                    float z = World.ZebraPos(sp);
                    if (z + 6f > a && z - 6f < b) return false;
                }
            return true;
        }
        /// <summary>A siren on the same road and way, behind (x, z) within `range` m or still alongside (its distance,
        /// negative alongside; else +inf).</summary>
        public float SirenBehind(Axis axis, int road, int dir, float along, float range, out Npc which)
        {
            float best = float.PositiveInfinity; which = null;
            foreach (var e in sirens)
            {
                if (e.axis != axis || e.road != road || e.dir != dir || e.turning) continue;
                // (Till it is clearly past: alongside, the car it is passing kept its speed and the siren could not
                // get back in front of it.)
                float d = (along - e.s) * dir;
                if (d > -(e.halfL + World.CAR_HALF_L + 3f) && d < range && d < best) { best = d; which = e; }
            }
            return best;
        }

        /// <summary>Bus stops two thirds along some blocks (clear of the zebra a third along), none where roadworks or a
        /// van stand on that side of the block.</summary>
        void PlaceBusStops(Rng r)
        {
            foreach (Axis axis in new[] { Axis.NS, Axis.EW })
                for (int road = 0; road < World.N_ROADS; road++)
                    foreach (int dir in new[] { 1, -1 })
                        for (int span = 0; span < World.N_ROADS - 1; span++)
                        {
                            if (r.Next() > 0.35f) continue;
                            float s = dir > 0 ? World.RoadPos(span) + World.HALF + 40f : World.RoadPos(span + 1) - World.HALF - 40f;
                            bool clash = false;
                            foreach (var b in blockers)
                                if (b.axis == axis && b.road == road && b.dir == dir && Mathf.Abs(b.s - s) < b.halfL + 12f) clash = true;
                            if (!clash) busStops.Add(new BusStop { axis = axis, road = road, dir = dir, s = s });
                        }
        }

        void Spawn(Rng rnd, Axis axis, int road, int dir, IPose avoid, float from, float to, int kind = Npc.CAR)
        {
            bool bike = kind == Npc.BIKE;
            for (int attempt = 0; attempt < 40; attempt++)
            {
                int lane = bike || kind == Npc.BUS ? 1 : rnd.Next() < 0.5f ? 0 : 1;
                float s = from + rnd.Next() * (to - from);
                bool free = true;
                for (int k = 0; k < World.N_ROADS && free; k++)
                    if (Mathf.Abs(s - World.RoadPos(k)) < World.STOP_DIST + 4f) free = false;
                foreach (var o in npcs)
                    if (o.axis == axis && o.road == road && o.dir == dir && o.lane == lane && Mathf.Abs(o.s - s) < 16f + (kind == Npc.BUS ? 6f : 0f)) free = false;
                foreach (var o in blockers)
                    if (o.axis == axis && o.road == road && o.dir == dir && o.lane == lane && Mathf.Abs(o.s - s) < o.halfL + 12f) free = false;
                if (!free) continue;
                var npc = bike ? new Npc { axis = axis, road = road, dir = dir, lane = lane, s = s, vmax = 4f + rnd.Next() * 2f, kind = Npc.BIKE, halfL = 0.9f, halfW = 0.35f }
                        : kind == Npc.BUS ? new Npc { axis = axis, road = road, dir = dir, lane = 1, s = s, vmax = 9f + rnd.Next() * 2f, kind = Npc.BUS, halfL = 6f, halfW = 1.25f }
                        : kind == Npc.MOTO ? new Npc { axis = axis, road = road, dir = dir, lane = lane, s = s, vmax = 11f + rnd.Next() * 4f, kind = Npc.MOTO, halfL = 1.05f, halfW = 0.42f }
                        : kind == Npc.EMS ? new Npc { axis = axis, road = road, dir = dir, lane = 0, s = s, vmax = 12f, kind = Npc.EMS, ev = emsMade % 2 + 1, halfL = emsMade % 2 == 0 ? 2.9f : 4.4f, halfW = emsMade % 2 == 0 ? 1.05f : 1.25f, sirenPhase = rnd.Next() * SIREN_CYCLE }
                               : new Npc { axis = axis, road = road, dir = dir, lane = lane, s = s, vmax = 11f + rnd.Next() * 3.5f }; // 40-52 km/h in a 50
                npc.paint = Mathf.FloorToInt(rnd.Next() * PAINTS);
                npc.Place();
                if (Mathf.Sqrt((npc.x - avoid.X) * (npc.x - avoid.X) + (npc.z - avoid.Z) * (npc.z - avoid.Z)) < 30f) continue;
                npc.v = npc.vmax * 0.7f; npc.vbase = npc.vmax;
                if (kind == Npc.EMS) emsMade++;
                npcs.Add(npc);
                return;
            }
        }

        public Walkers people;
        readonly Rng turnRng;
        /// <summary>Turns finished, and left turns that waited for oncoming traffic (for tests).</summary>
        public int turnsDone, leftWaits, giveUps;

        /// <summary>Room past junction k in this car's lane (see Autopilot.BoxFree), the ego car included.</summary>
        bool BoxFreeFor(Npc n, int k)
        {
            float J = World.RoadPos(k);
            foreach (var o in npcs)
            {
                if (o == n || o.v > 2.5f || o.turning || o.axis != n.axis || o.road != n.road || o.dir != n.dir || o.lane != n.lane) continue;
                float d = (o.s - J) * n.dir;
                if (d > 0f && d < World.HALF + 2f * World.CAR_HALF_L + 3f) return false;
            }
            if (egoPose != null && Mathf.Abs(egoPose.V) < 2.5f)
            {
                float across = n.axis == Axis.NS ? egoPose.X : egoPose.Z, along = n.axis == Axis.NS ? egoPose.Z : egoPose.X;
                float lane = n.axis == Axis.NS ? World.RoadPos(n.road) - n.dir * World.LANE_OFFSETS[n.lane] : World.RoadPos(n.road) + n.dir * World.LANE_OFFSETS[n.lane];
                float d = (along - J) * n.dir;
                if (Mathf.Abs(across - lane) < 1.9f && d > 0f && d < World.HALF + 2f * World.CAR_HALF_L + 3f) return false;
            }
            return true;
        }
        IPose egoPose;
        /// <summary>Set by the simulation: the ego car is waiting to turn left at junction egoLeftAt (else -1), on
        /// this road, this way, for this long.</summary>
        public int egoLeftAt = -1, egoLeftRoad, egoLeftDir; public Axis egoLeftAxis; public float egoLeftWait;
        /// <summary>The ego's route (its lane is the one it is in or changing into).</summary>
        public Route egoRoute; public bool egoKnown;

        /// <summary>Is a car of the other road, or one turning (or the ego car going across), inside junction k
        /// of this car's road?</summary>
        /// <summary>The light for this car at junction k on its road: green once let go from a side road's line.</summary>
        static Light NpcLight(Npc n, int k, float t)
        {
            if (n.goAt == k) return Light.Green;
            if (n.courtesyAt == k) return Light.Red;
            return n.axis == Axis.NS ? Signals.State(n.road, k, Axis.NS, t) : Signals.State(k, n.road, Axis.EW, t);
        }

        /// <summary>Share of slow main-road cars that stop to let out a side road's car that has waited 20 s (tests
        /// set 1). Turkish drivers do, flashing their lights; the classic crash then is the car in the next lane
        /// that does not, so the one let out still looks at everything else itself (MainClear excuses only the car
        /// that stopped).</summary>
        public static float CourtesyShare = 0.4f;
        readonly Rng courtesyRng = new Rng(9001);
        /// <summary>Times a car stopped to let one out (tests).</summary>
        public int courtesies;
        /// <summary>Times a car drove over its line at more than 2 m/s with something across its way in the junction,
        /// and of those the times it did so at more than 6 m/s with traffic of the cross road in it (tests).</summary>
        public int busyRuns, busyFast;
        /// <summary>The ego car at a side road's line (set by the simulation): its junction and how long it has waited there.</summary>
        public int egoSideI = -1, egoSideJ = -1; public float egoSideWait;

        /// <summary>Is there a car standing just ahead of this one in its lane (it is in a queue)?</summary>
        bool Queued(Npc q)
        {
            foreach (var o in npcs)
            {
                if (o == q || o.axis != q.axis || o.road != q.road || o.dir != q.dir || o.lane != q.lane) continue;
                float g = (o.s - q.s) * q.dir - o.halfL - q.halfL;
                if (g > -1f && g < 6f && o.v < 1f) return true;
            }
            return false;
        }

        /// <summary>Is a car at a side road's line of unlit junction (i, j) waiting at least `minWait` s, or one let go
        /// there not yet through? (`major` the main road's axis.)</summary>
        public bool SideWaiting(int i, int j, Axis major, float minWait, out bool letGo)
        {
            letGo = false;
            Axis minor = major == Axis.NS ? Axis.EW : Axis.NS;
            int sideRoad = minor == Axis.NS ? i : j, at = minor == Axis.NS ? j : i;
            float J = World.RoadPos(at);
            bool waiting = false;
            foreach (var o in npcs)
            {
                if (o.axis != minor || o.road != sideRoad) continue;
                if (o.goAt == at) { letGo = true; continue; }
                float d = (J - o.dir * World.STOP_DIST - o.s) * o.dir - o.halfL;
                if (d < 3f && d > -2f && o.lineWait >= minWait) waiting = true;
            }
            if (Signals.EgoGoI == i && Signals.EgoGoJ == j) letGo = true;
            else if (egoSideI == i && egoSideJ == j && egoSideWait >= minWait) waiting = true;
            return waiting;
        }

        /// <summary>A slow main-road car nearing a junction with no lights where a side road's car has waited 20 s
        /// may stop at the junction to let it out (CourtesyShare of them, once each); it goes on once the one let
        /// out is through, or after 4 s if none has gone, 15 s at most. Never a car going faster than 25 km/h,
        /// nor one that could not stop gently.</summary>
        void Courtesy(Npc n, int cross, float dist, float t)
        {
            if (n.courtesyAt >= 0)
            {
                int ci = n.axis == Axis.NS ? n.road : n.courtesyAt, cj = n.axis == Axis.NS ? n.courtesyAt : n.road;
                bool waiting = SideWaiting(ci, cj, n.axis, 0.5f, out bool letGo);
                if (t - n.courtesyT > 15f || !letGo && (!waiting || t - n.courtesyT > 6f)) n.courtesyAt = -1;
                return;
            }
            if (cross < 0 || n.turning || n.Bus || n.Moto || n.courtesySeen == cross) return;
            int i = n.axis == Axis.NS ? n.road : cross, j = n.axis == Axis.NS ? cross : n.road;
            if (!Signals.Unlit(i, j) || Signals.SideRoad(n.axis, n.road, cross, out _)) return;
            if (dist > 30f || dist < 2f || n.v > 6.9f || dist < n.v * n.v / 5f + 1f) return;
            if (!SideWaiting(i, j, n.axis, 20f, out _)) return;
            n.courtesySeen = cross;
            if (courtesyRng.Next() < CourtesyShare) { n.courtesyAt = cross; n.courtesyT = t; courtesies++; }
        }

        /// <summary>A car on a side road at a junction with no lights: stops at the line (DUR: a full second; YOL VER:
        /// slowed to a crawl near it will do), then is let go when the way is clear and it is its turn.</summary>
        void SideRoadLine(Npc n, int cross, float dist, float t, float dt, IPose ego)
        {
            // Past the junction it was let go at: done with it.
            if (n.goAt >= 0 && (World.RoadPos(n.goAt) - n.s) * n.dir < -(World.HALF + n.halfL)) { n.goAt = -1; n.arriveT = -1f; n.lineWait = 0f; }
            // Let go but not over its line yet (held a moment by something crossing): looked at again, and held
            // back if the main road is no longer clear (let go, it waited for a car going across, and one coming
            // along the main road at 42 km/h ran into it).
            if (n.goAt >= 0 && cross == n.goAt && n.v * n.v / 5f < dist - 0.2f)
            {
                int gi = n.axis == Axis.NS ? n.road : cross, gj = n.axis == Axis.NS ? cross : n.road;
                if (!MainClear(gi, gj, n, ego, n.axis, n.dir, n.arriveT, n.turn < 0 && n.plannedFor == cross, n.turn > 0 && n.plannedFor == cross)) n.goAt = -1;
                else return;
            }
            if (n.goAt >= 0 || cross < 0 || n.still) return;
            if (!Signals.SideRoad(n.axis, n.road, cross, out bool dur)) return;
            if (dist > 12f) { n.arriveT = -1f; n.lineWait = 0f; return; }
            if (dist < 3f && n.v < 0.1f) n.lineWait += dt;
            bool there = dur ? dist < 3f && n.v < 0.1f : n.v < 4.5f || n.lineWait > 0f;
            if (there && n.arriveT < 0f) n.arriveT = t;
            bool eligible = dur ? n.lineWait >= 1f : there;
            if (!eligible) return;
            int i = n.axis == Axis.NS ? n.road : cross, j = n.axis == Axis.NS ? cross : n.road;
            // (Turning right, only for what comes from its left, as the ego car does: waiting for both ways, one stood 106 s at a
            // busy main road, eight cars behind it and the junction before them shut.)
            if (MainClear(i, j, n, ego, n.axis, n.dir, n.arriveT, n.turn < 0 && n.plannedFor == cross, n.turn > 0 && n.plannedFor == cross)) { n.goAt = cross; if (Round.At(i, j)) roundEntries++; }
        }

        /// <summary>May a car on the side road at junction (i, j), from going `dir` along `axis`, that got to its line at
        /// `arrived`, go now? Nothing in the junction, nothing on the main road reaching it within MAIN_GAP s (or
        /// standing just short of it), and no one at the other side road's line first.</summary>
        /// <summary>The nearest points along each way of the main road the ego car at a side road's line cannot see
        /// (set by the simulation when it drives on what it perceives), and the speed a car unseen there is taken at
        /// (the limit, 50 km/h).</summary>
        public readonly List<(float x, float z, int dir)> egoUnseen = new List<(float x, float z, int dir)>();

        readonly List<Vector2> ringA = new List<Vector2>(48), ringB = new List<Vector2>(48);
        /// <summary>Cars let into the roundabout (tests).</summary>
        public int roundEntries;
        /// <summary>The ego's next turn (the junction along its road, and which way), for the roundabout.</summary>
        public int egoTurnAt = -1, egoTurn;

        /// <summary>May a car at a line of the roundabout, coming along `axis` going `dir` and taking `turn` there,
        /// go in now? Not while anything already in it (let in, or over its line and not yet 12 m out the other
        /// side) would be where their ways cross (2.8 m) while this car is, give or take a second (from where each
        /// is, at its speed, gathering speed at 1.5 m/s² up to 25 km/h); nor while one stands still in it across
        /// its way. Nor (unless `strict`, which asks only the first) while one coming up to the
        /// line on its left, moving and under 2 s from it, would cross its way: it will be in first. One already
        /// past the crossing point, going away, is followed, as are the cars in the same way in.</summary>
        public bool RingClear(object self, IPose ego, Axis axis, int dir, int turn, bool strict = false)
        {
            Round.Path(axis, dir, turn, ringA);
            var f = axis == Axis.NS ? new Vector2(0f, dir) : new Vector2(dir, 0f);
            var rt = new Vector2(-f.y, f.x);
            var me = self is Npc sn ? new Vector2(sn.x, sn.z) : new Vector2(ego.X, ego.Z);
            float myV = self is Npc sv ? sv.v : Mathf.Abs(ego.V), myHalfL = self is Npc sh ? sh.halfL : World.CAR_HALF_L;
            int Nearest(List<Vector2> pts, Vector2 at)
            {
                int k = 0; float best = float.PositiveInfinity;
                for (int q = 0; q < pts.Count; q++) { float d = (pts[q] - at).sqrMagnitude; if (d < best) { best = d; k = q; } }
                return k;
            }
            float Run(List<Vector2> pts, int a, int b) { float d = 0f; for (int q = a; q < b; q++) d += (pts[q + 1] - pts[q]).magnitude; return d; }
            // Time to cover d from speed v, gathering speed at `a` m/s² (1.5 unless said) up to Round.SPEED.
            float T(float d, float v, float a = 1.5f)
            {
                v = Mathf.Min(v, Round.SPEED);
                float tAcc = (Round.SPEED - v) / a, dAcc = v * tAcc + 0.5f * a * tAcc * tAcc;
                return d <= dAcc ? (-v + Mathf.Sqrt(v * v + 2f * a * d)) / a : tAcc + (d - dAcc) / Round.SPEED;
            }
            int a0 = Nearest(ringA, me);
            // Where b's way (from where it is) comes within 2.8 m of ours ahead of us: each stretch the two share,
            // at the point b comes onto it. `q` says where along b's way to look from (0 at first) and is left past
            // the stretch found, for the next. (Only the first used to be looked at. One just into the ring at the
            // far side, turning left as the ego was, is on the ego's way out there, and long gone when the ego
            // comes; but it comes round to the ego's way in, and the ego went in 1.3 s ahead of it.)
            int Touch(int q)
            {
                for (int i = a0; i < ringA.Count; i++) if ((ringB[q] - ringA[i]).sqrMagnitude < 2.8f * 2.8f) return i;
                return -1;
            }
            bool Crossing(Vector2 at, Axis bAxis, int bDir, int bTurn, bool fromStart, out float dB, out float dA, ref int q)
            {
                dB = dA = 0f;
                Round.Path(bAxis, bDir, bTurn, ringB);
                int from = fromStart ? 0 : Nearest(ringB, at);
                for (q = Mathf.Max(q, from); q < ringB.Count; q++)
                {
                    int i = Touch(q);
                    if (i < 0) continue;
                    dB = Run(ringB, from, q) + (fromStart ? (ringB[0] - at).magnitude : 0f);
                    dA = Run(ringA, a0, i);
                    do q++; while (q < ringB.Count && Touch(q) >= 0);
                    return true;
                }
                return false;
            }
            // From b's nose on (b at `at`, its way in ringB), does its way stay clear of ours ahead of us?
            bool TailOnly(Vector2 at, float halfL)
            {
                int f0 = Nearest(ringB, at); float run = 0f;
                for (int k = f0; k < ringB.Count; k++)
                {
                    if (k > f0) run += (ringB[k] - ringB[k - 1]).magnitude;
                    if (run >= halfL && Touch(k) >= 0) return false;
                }
                return true;
            }
            bool Holds(object who, float x, float z, float v, Axis bAxis, int bRoad, int bDir, int bTurn, bool letIn, float halfL, float pad = 0f)
            {
                if (who == self || Round.CrossOf(bAxis, bRoad) < 0) return false;
                if (bAxis == axis && bDir == dir) return false; // the same way in: followed
                float along = Round.Along(bAxis, bRoad, bDir, bAxis == Axis.NS ? z : x);
                var at = new Vector2(x, z);
                bool overLine = along - halfL < World.STOP_DIST - 0.5f;
                // (`strict`, the count of times the ego did not give way: to those in it, over their line. One still
                // standing at its line, let in after the ego had set off, was counted against the ego before.)
                if (letIn && !(strict && !overLine) || overLine && along > -12f - halfL)
                {
                    int q = 0; bool first = true;
                    while (Crossing(at, bAxis, bDir, bTurn, false, out float dB, out float dA, ref q))
                    {
                    // (`strict`: not one standing with only its tail left on our way: from its nose on, its way never
                    // comes near ours. One went round ahead of the ego, left the ring and stopped at the crossing past
                    // it; the ego, already on its way in behind it, was marked as not having given way to it.)
                    if (first && strict && v < 0.5f && TailOnly(at, halfL)) return false;
                    if (first && v < 0.5f && overLine && !(strict && dB > 2f * halfL)) return true; // standing in it, across our way
                    first = false;
                    // Over the crossing point (its whole length and the margin past it) while we are, give or take a
                    // second (a second and a half before it gets there: it has the right of way)?
                    float bIn = T(dB, v), bOut = T(dB + 2f * halfL + 2.8f, v), aIn = T(dA, myV), aOut = T(dA + 2f * myHalfL + 2.8f, myV);
                    // (For the ego to go or wait by: each there as soon as it could be, picking up at 2.5 m/s². At
                    // 1.5 for both, one in the ring setting off briskly was at the ego's way in half a second behind
                    // it. The traffic among itself keeps the plain reckoning: with this one it waited half as long again.)
                    // (And a car's against the ego, `pad` set: let in after the ego was over its line, one was at
                    // the ego's way round half a second behind it.)
                    if (!strict && (!(self is Npc) || pad > 0f)) { bIn = T(dB, v, 2.5f); aIn = T(dA, myV, 2.5f); }
                    // (`strict`, for the tests: their times there overlapping at all.)
                    // (`pad` more for the ego: it slows for what it sees on its way round; an NPC let in 2 s after it on
                    // the opposite left turn met it in the ring and stood across its way.)
                    if (strict ? bOut > aIn && aOut > bIn : bOut + 1f + pad > aIn && aOut + 1.5f + pad > bIn) return true;
                    }
                    return false;
                }
                if (strict || v < 2.5f) return false;
                var fb = bAxis == Axis.NS ? new Vector2(0f, bDir) : new Vector2(bDir, 0f);
                float toLine = along - halfL - World.STOP_DIST;
                int q0 = 0;
                return Vector2.Dot(fb, rt) > 0.9f && toLine > -0.5f && toLine < 2f * v && Crossing(at, bAxis, bDir, bTurn, true, out _, out _, ref q0);
            }
            foreach (var o in npcs)
            {
                int ok = Round.CrossOf(o.axis, o.road);
                if (ok < 0) continue;
                if (Holds(o, o.x, o.z, o.v, o.axis, o.road, o.dir, o.plannedFor == ok ? o.turn : 0, o.goAt == ok, o.halfL)) return false;
            }
            if (self is Npc && egoKnown)
            {
                int ek = Round.CrossOf(egoRoute.axis, egoRoute.road);
                if (ek >= 0 && Holds(ego, ego.X, ego.Z, Mathf.Abs(ego.V), egoRoute.axis, egoRoute.road, egoRoute.dir, egoTurnAt == ek ? egoTurn : 0,
                    Signals.EgoGoI == Round.I && Signals.EgoGoJ == Round.J, World.CAR_HALF_L, 2f)) return false;
            }
            return true;
        }
        public const float UNSEEN_V = 13.9f;

        public bool MainClear(int i, int j, object self, IPose ego, Axis axis, int dir, float arrived, bool turningLeft, bool turningRight = false)
        {
            if (Round.At(i, j))
            {
                int rk = axis == Axis.NS ? j : i;
                return RingClear(self, ego, axis, dir, self is Npc sn ? (sn.plannedFor == rk ? sn.turn : 0) : turningLeft ? -1 : turningRight ? 1 : 0);
            }
            float X = World.RoadPos(i), Z = World.RoadPos(j);
            Axis major = axis == Axis.NS ? Axis.EW : Axis.NS;
            int majorRoad = major == Axis.NS ? i : j, cross = axis == Axis.NS ? j : i;
            float Jmajor = major == Axis.NS ? Z : X;
            int majorCross = major == Axis.NS ? j : i; // the junction's index along the main road
            bool forEgo = self is not Npc;
            // Turning right only joins the traffic coming from the left (near half): the far half's cars are no
            // matter (their nose in the junction still is, as everything in it).
            int nearDir = axis == Axis.NS ? -dir : dir;
            bool Blocks(IPose c, float halfL, Axis cAxis, int cRoad, int cDir, bool turning, float cArrive, int cGo, bool cLeft)
            {
                if (Mathf.Abs(c.X - X) < World.HALF + 0.5f && Mathf.Abs(c.Z - Z) < World.HALF + 0.5f) return true; // in it
                if (turning) return false;
                float along = cAxis == Axis.NS ? c.Z : c.X;
                if (cAxis == major && cRoad == majorRoad)
                {
                    if (turningRight && cDir != nearDir) return false;
                    float d = (Jmajor - along) * cDir - World.HALF - halfL; // to the junction's mouth
                    // Nose into the junction but its middle not yet (the box test above): still coming through
                    // (taken as past the mouth, the ego went and was hit by it).
                    if (d < -0.5f) return (Jmajor - along) * cDir > -(World.HALF + halfL);
                    if (d > 80f) return false;
                    // Stopped to let side-road cars out: no threat (it alone; the rest still count).
                    if (Mathf.Abs(c.V) < 0.5f && (c is Npc cq ? cq.courtesyAt == majorCross : Signals.EgoCourtesyI == i && Signals.EgoCourtesyJ == j)) return false;
                    // Standing just short of it: it may go any moment; once it has stood 4 s it is in a queue (or
                    // waiting itself) and a side-road car may go (held 50 s behind one queued at the mouth).
                    // (Only one with a car standing close ahead of it: one stopped with the road clear ahead, to
                    // let the ego out and then no longer, set off as the ego went and hit it.)
                    if (Mathf.Abs(c.V) < 0.5f)
                    {
                        if (d < 12f) return !(c is Npc q && q.standT > 4f && Queued(q));
                        // Further out, standing with nothing to keep it there (a bus near the end of its stop, one
                        // stopped for a crossing): it may set off now and be here in 4 s (a bus pulled out of its
                        // stop 13 m from the mouth and hit the ego car crossing).
                        // As far out as pulling away at 2.5 m/s² would bring it here within the gap (38 m): one
                        // standing at a crossing 27 m up the road was let off, set off as the ego went and made
                        // it brake hard in the junction mouth (round 13, in rain).
                        // (The ego car's rule; traffic keeps 25 m, else side-road cars waited on for good.)
                        float reach = forEgo ? 0.5f * 2.5f * Signals.MAIN_GAP * Signals.MAIN_GAP : 25f;
                        return d < reach && !(c is Npc q2 && (Queued(q2) || q2.Bus && q2.dwell > 4f));
                    }
                    // As it could get there speeding up at 2.5 m/s² (one creeping at 1 m/s 9 m out was taken as
                    // 8 s away; it picked up and hit the ego car pulling out).
                    float u = Mathf.Abs(c.V), tAcc = (-u + Mathf.Sqrt(u * u + 5f * Mathf.Max(0f, d))) / 2.5f;
                    // Just pulling away (under 3 m/s): it is speeding up, so as it could get here doing so. (Two
                    // moving off from a crossing 16 m out at 0.8 m/s were taken as 20 s away; the ego went and
                    // had to brake hard in the mouth as they came through, round 13.)
                    // And so for traffic looking at the ego car: moving off 9 m out at 0.8 m/s it was taken as 10 s
                    // away; a car came out and it ran into its side at 30 km/h.
                    if (u < 3f && (forEgo || c is not Npc)) return tAcc < Signals.MAIN_GAP;
                    return tAcc < Signals.MAIN_GAP && d / u < Signals.MAIN_GAP + 3f || d / u < Signals.MAIN_GAP;
                }
                if (cAxis == axis && cRoad == (axis == Axis.NS ? i : j) && cDir == -dir)
                {
                    // The other side road's line: let go there, or got there first (level: the left turner waits).
                    float Jminor = axis == Axis.NS ? Z : X;
                    float d = (Jminor - along) * cDir - World.HALF - halfL;
                    if (d < -0.5f || d > World.STOP_DIST) return false;
                    // Straight on or to the right, both: their ways do not cross (one let go turning right stood
                    // for people on its crossing and held all four at the lines for a minute).
                    if (!turningLeft && !cLeft) return false;
                    if (cGo == cross) return true;
                    if (cArrive < 0f) return false;
                    if (cArrive < arrived - 0.5f) return true;
                    if (Mathf.Abs(cArrive - arrived) <= 0.5f) return turningLeft && !cLeft || (turningLeft == cLeft && cArrive < arrived);
                }
                return false;
            }
            foreach (var o in npcs)
            {
                if (o == self || o.still && !o.Bus) continue;
                // The ego car driving on what it perceives: a car not seen is not there; where and how fast as tracked.
                IPose c = o;
                if (forEgo && Autopilot.View != null) { c = Autopilot.View(o); if (c == null) continue; }
                if (Blocks(c, o.halfL, o.axis, o.road, o.dir, o.turning, o.arriveT, o.goAt, o.turn < 0 && o.plannedFor == cross))
                { if (forEgo || self == explainFor) WhyHeld = $"{o.axis} r{o.road} d{o.dir} kind {o.kind} at ({c.X - X:0.0},{c.Z - Z:0.0}) v {c.V:0.0} turning {o.turning} goAt {o.goAt} arrive {o.arriveT:0.0}"; return false; }
            }
            // Where the ego car cannot see along the main road, a car could be coming at the limit, unseen.
            if (forEgo && Autopilot.View != null)
                foreach (var ph in egoUnseen)
                    // (At the limit, not speeding up past it: the rule for seen cars lets them, and one unseen
                    // 78 m out held the car for good.)
                    if ((!turningRight || ph.dir == nearDir) && ((Jmajor - (major == Axis.NS ? ph.z : ph.x)) * ph.dir - World.HALF - World.CAR_HALF_L) / UNSEEN_V < Signals.MAIN_GAP)
                    { WhyHeld = $"unseen main road at ({ph.x - X:0.0},{ph.z - Z:0.0}) dir {ph.dir}"; return false; }
            if (self is Npc && ego != null && egoKnown)
            {
                int egoGo = Signals.EgoGoI == i && Signals.EgoGoJ == j ? cross : -1;
                if (Blocks(ego, World.CAR_HALF_L, egoRoute.axis, egoRoute.road, egoRoute.dir, egoTurning, egoArriveT, egoGo, egoLeftAt == cross)) return false;
            }
            return true;
        }
        /// <summary>The ego car at a side road's line (for the traffic's turn-taking there).</summary>
        public float egoArriveT = -1f; public bool egoTurning;
        /// <summary>What last held the ego car at a side road's line (for tests).</summary>
        public string WhyHeld = "";
        /// <summary>A traffic car whose reason for waiting at a side road's line goes to WhyHeld too (for tests).</summary>
        public object explainFor;

        /// <summary>Is a car from the other way turning left across this one in junction k just now? (Moving: of two that
        /// both stand, this one goes.)</summary>
        bool TurningAcross(Npc n, int k)
        {
            float cx = n.axis == Axis.NS ? World.RoadPos(n.road) : World.RoadPos(k), cz = n.axis == Axis.NS ? World.RoadPos(k) : World.RoadPos(n.road);
            bool Inside(float x, float z) => Mathf.Abs(x - cx) < World.HALF + 1f && Mathf.Abs(z - cz) < World.HALF + 1f;
            foreach (var o in npcs)
                if (o != n && o.turning && o.turn < 0 && o.axis == n.axis && o.road == n.road && o.dir == -n.dir && o.v > 0.3f && Inside(o.x, o.z)) return true;
            return egoPose != null && egoKnown && egoTurning && egoRoute.axis == n.axis && egoRoute.road == n.road && egoRoute.dir == -n.dir
                && egoTurn < 0 && Mathf.Abs(egoPose.V) > 0.3f && Inside(egoPose.X, egoPose.Z);
        }

        bool JunctionBusy(Npc n, int k, bool straightOnly = false)
        {
            float cx = n.axis == Axis.NS ? World.RoadPos(n.road) : World.RoadPos(k), cz = n.axis == Axis.NS ? World.RoadPos(k) : World.RoadPos(n.road);
            bool Inside(float x, float z) => Mathf.Abs(x - cx) < World.HALF + 1f && Mathf.Abs(z - cz) < World.HALF + 1f;
            bool Across(float h) => Mathf.Abs(Mathf.Sin(h - n.heading)) > 0.35f;
            foreach (var o in npcs)
                if (o != n && Inside(o.x, o.z) && (o.turning && !straightOnly || o.axis != n.axis) && Across(o.heading) && o.v > 0.2f) return true;
            return egoPose != null && Inside(egoPose.X, egoPose.Z) && Across(egoPose.Heading);
        }

        static Vector2 Forward(Npc n) => n.axis == Axis.NS ? new Vector2(0f, n.dir) : new Vector2(n.dir, 0f);

        /// <summary>An oncoming car that has red (or yellow, with room to stop) and will stop at its line: no threat
        /// to a left turn (a turner waited in the junction through the yellow and red for one that was stopping,
        /// and the cars behind it with it).</summary>
        public static bool StopsShort(Npc o, int k, float J, float t)
        {
            if (o.goAt == k) return false;
            Light l = o.axis == Axis.NS ? Signals.State(o.road, k, Axis.NS, t) : Signals.State(k, o.road, Axis.EW, t);
            if (l == Light.Green) return false;
            float toLine = (J - o.dir * World.STOP_DIST - o.s) * o.dir - o.halfL;
            // Standing a little over its line, held there by the red (it had moved up behind one turning off): it stays there. The
            // ego car waited in the junction for one like that through the whole of the other road's green, and that road for it.
            if (o.v < 0.5f && toLine > World.HALF - World.STOP_DIST) return true;
            return toLine > o.v * o.v / 7f + 0.5f;
        }

        /// <summary>Is there a gap to turn left across: no oncoming car (or the ego car) reaching the junction
        /// within 4 s, none standing in it.</summary>
        bool LeftClear(Npc n, int k, IPose ego)
        {
            float t0 = lastT;
            float J = World.RoadPos(k);
            bool Threat(float d, float v)
            {
                if (d < -(World.HALF + World.CAR_HALF_L)) return false; // gone through
                if (d < World.HALF + 1f && v < 3f) return true;     // standing (or creeping) in the junction
                // At the line, setting off (the light is the same for both): it will be there before the turn is done.
                if (d < World.STOP_DIST + World.CAR_HALF_L + 1.5f && v < 3f) return true;
                if (v < 0.5f) return false;
                // Time to get there, picking up speed as a car off the line does (2 m/s²).
                float t = (-v + Mathf.Sqrt(v * v + 4f * (d + World.HALF))) / 2f;
                return t < 4f;
            }
            foreach (var o in npcs)
            {
                if (o == n || o.axis != n.axis || o.road != n.road || o.dir != -n.dir) continue;
                if (o.turn < 0 && o.plannedFor == k)
                {
                    // Another left turner opposite. Their curves cross, so one goes at a time: the one that has
                    // waited longer (or, level, the first in the list). Before, each waited for the other, standing
                    // in the junction, for ever, and the queues behind them with them.
                    if (o.turning) return false;
                    if (o.turnWait > n.turnWait + 0.05f || (Mathf.Abs(o.turnWait - n.turnWait) <= 0.05f && npcs.IndexOf(o) < npcs.IndexOf(n))) return false;
                    continue;
                }
                if (o.turning) continue;
                // Standing at a side road's line opposite, not let go: it waits for us (it held us, we held it).
                if (o.goAt != k && o.v < 0.5f && Signals.SideRoad(o.axis, o.road, k, out _) && (J - o.s) * o.dir > World.HALF + o.halfL) continue;
                if (StopsShort(o, k, J, t0)) continue;
                if (Threat((J - o.s) * o.dir, o.v)) return false;
            }
            // The ego car waiting opposite to turn left too: by who has waited longer (the ego when level).
            float across = n.axis == Axis.NS ? ego.X : ego.Z, along = n.axis == Axis.NS ? ego.Z : ego.X;
            if (egoLeftAt == k && egoLeftAxis == n.axis && egoLeftRoad == n.road && egoLeftDir == -n.dir)
            {
                // Already in the junction goes first; else who has waited longer (the ego when level).
                bool egoIn = Mathf.Abs(along - J) < World.HALF, nIn = Mathf.Abs(n.s - J) < World.HALF;
                if (egoIn != nIn) return nIn;
                return n.turnWait > egoLeftWait + 0.05f;
            }
            float dirAlong = n.axis == Axis.NS ? Mathf.Cos(ego.Heading) : Mathf.Sin(ego.Heading);
            int gi = n.axis == Axis.NS ? n.road : k, gj = n.axis == Axis.NS ? k : n.road;
            bool egoHeld = Signals.SideRoad(n.axis, n.road, k, out _) && !(Signals.EgoGoI == gi && Signals.EgoGoJ == gj) && Mathf.Abs(ego.V) < 0.5f && (J - along) * -n.dir > World.HALF + World.CAR_HALF_L;
            if (!egoHeld && Mathf.Abs(across - World.RoadPos(n.road)) < World.HALF && dirAlong * -n.dir > 0.7f && Threat((J - along) * -n.dir, Mathf.Abs(ego.V))) return false;
            return true;
        }

        /// <summary>A courier at a red light with cars standing ahead in its lane rides up the line between the
        /// lanes to the front; once moving again it drops back into its lane where there is room.</summary>
        void Split(Npc n, int cross, float dist, float t, float dt, IPose ego)
        {
            bool red = false;
            if (cross >= 0 && dist < 70f)
                red = NpcLight(n, cross, t) != Light.Green;
            bool queue = false, beside = false;
            foreach (var o in npcs)
            {
                if (o == n || o.axis != n.axis || o.road != n.road || o.dir != n.dir || o.lane != n.lane) continue;
                float a = (o.s - n.s) * n.dir;
                if (a > 0f && a < 15f && o.v < 0.5f) queue = true;
                if (Mathf.Abs(a) < n.halfL + o.halfL + 2f && !(o.Moto && o.split > 0.5f)) beside = true;
            }
            // The ego car beside it in its lane counts too.
            float ea = (n.axis == Axis.NS ? ego.Z - n.s : ego.X - n.s) * n.dir;
            float eAcross = n.axis == Axis.NS ? ego.X : ego.Z;
            float laneC = n.axis == Axis.NS ? World.RoadPos(n.road) - n.dir * World.LANE_OFFSETS[n.lane] : World.RoadPos(n.road) + n.dir * World.LANE_OFFSETS[n.lane];
            if (Mathf.Abs(eAcross - laneC) < 1.6f && Mathf.Abs(ea) < n.halfL + World.CAR_HALF_L + 2f) beside = true;
            float want = red && queue && n.laneT >= 1f && !n.turning ? 1f : n.split > 0f && beside ? 1f : 0f;
            // Not up between the lanes with the ego car on the move beside where it would go, or coming up to there within 1.5 s; less than
            // half way, and with its own lane free, back into it. (It leaned over into the ego at 5 and 7 m/s: two drives of 30, one a crash.)
            if (want > 0f && n.split < 0.5f && Mathf.Abs(ego.V) > 0.5f && Mathf.Abs(eAcross - World.RoadPos(n.road) - (n.axis == Axis.NS ? -n.dir : n.dir) * (World.LANE_OFFSETS[0] + World.LANE_OFFSETS[1]) / 2f) < 2.4f)
            {
                float near = n.halfL + World.CAR_HALF_L + 1f;
                if (ea < near + Mathf.Max(0f, n.v - ego.V) * 1.5f && ea > -near - Mathf.Max(0f, ego.V - n.v) * 1.5f) want = beside && n.split > 0f ? n.split : 0f;
            }
            n.split = Mathf.MoveTowards(n.split, want, dt / 1.2f);
        }

        /// <summary>The lane the turn ends in: free from 15 m before the end of the curve to 8 m past it?</summary>
        bool ExitFree(Npc n)
        {
            Axis na = n.axis == Axis.NS ? Axis.EW : Axis.NS;
            var f = Forward(n); var right = new Vector2(-f.y, f.x); var nf = n.turn > 0 ? right : -right;
            int nd = na == Axis.NS ? (nf.y > 0 ? 1 : -1) : (nf.x > 0 ? 1 : -1);
            float exit = World.RoadPos(n.road) + nd * (World.HALF + (n.turn > 0 ? 2f : 0f));
            foreach (var o in npcs)
                if (o != n && o.axis == na && o.road == n.plannedFor && o.dir == nd && o.lane == (n.turn > 0 ? 1 : 0) && (o.s - exit) * nd > -15f && (o.s - exit) * nd < 8f) return false;
            return true;
        }

        void BeginTurn(Npc n)
        {
            int k = n.plannedFor;
            var f = Forward(n); var right = new Vector2(-f.y, f.x); var nf = n.turn > 0 ? right : -right;
            Axis na = n.axis == Axis.NS ? Axis.EW : Axis.NS;
            int nd = na == Axis.NS ? (nf.y > 0 ? 1 : -1) : (nf.x > 0 ? 1 : -1);
            bool rnd = Round.On(n.axis, n.road, k);
            float oldOff = World.LANE_OFFSETS[n.lane], newOff = World.LANE_OFFSETS[n.turn > 0 || rnd ? 1 : 0];
            float rOld = World.RoadPos(n.road), rNew = World.RoadPos(k), e = n.turn > 0 ? 2f : 0f;
            float e0 = n.turn > 0 ? 2f : World.LEFT_WAIT - World.HALF; // a left turner starts (and waits) past the crossing
            if (rnd && n.turn < 0) e0 = e = Round.ENTRY - World.HALF; // (at the roundabout from its line, round the island)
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
            if (rnd && n.turn < 0)
            {
                var c = n.axis == Axis.NS ? new Vector2(rOld, rNew) : new Vector2(rNew, rOld);
                n.pc = c + (n.pc - c) * Round.LEFT_WIDE;
            }
            n.exitAxis = na; n.exitDir = nd; n.exitZp = rOld + nd * World.WALK;
            n.turnLen = 0f; var prev = n.p0;
            for (int i = 1; i <= 16; i++) { var p = Bezier(n, i / 16f); n.turnLen += Vector2.Distance(prev, p); prev = p; }
            n.u = 0f; n.turning = true;
        }

        /// <summary>Is `b` in front of `a`, close (as StepTurn's test)?</summary>
        static bool Blocks2(Npc a, Npc b)
        {
            float sin = Mathf.Sin(a.heading), cos = Mathf.Cos(a.heading), dx = b.x - a.x, dz = b.z - a.z;
            float ahead = dx * sin + dz * cos, side = -dx * cos + dz * sin;
            return ahead > 0f && ahead < 2f * World.NPC_HALF_L + 2.5f && Mathf.Abs(side) < 2.2f;
        }

        static Vector2 Bezier(Npc n, float u) => (1 - u) * (1 - u) * n.p0 + 2 * u * (1 - u) * n.pc + u * u * n.p2;

        /// <summary>Does the rest of n's turn (9 m of it) pass within a hand's width of the ego car where it stands?</summary>
        static bool OnCurve(Npc n, IPose ego)
        {
            float du = 0.5f / Mathf.Max(1f, n.turnLen), last = Mathf.Min(1f, n.u + 9f / Mathf.Max(1f, n.turnLen));
            for (float u = n.u; u <= last; u += du)
            {
                var pos = Bezier(n, u); var way = 2f * (1f - u) * (n.pc - n.p0) + 2f * u * (n.p2 - n.pc);
                if (World.Overlap(pos.x, pos.y, Mathf.Atan2(way.x, way.y), n.halfL + 0.2f, n.halfW + 0.25f, ego.X, ego.Z, ego.Heading, World.CAR_HALF_L, World.CAR_HALF_W)) return true;
            }
            return false;
        }

        /// <summary>A long vehicle about to turn right looks in its mirrors: its tail swings out over the lane beside it. Not while the ego
        /// is there, or will be while it turns (as far as `entry` metres on, at the paces they have).</summary>
        static bool MirrorClear(Npc n, float entry, IPose ego)
        {
            if (!TAIL_LOOK || n.halfL <= 2.6f || n.turn <= 0) return true;
            float r = n.axis == Axis.NS ? n.dir > 0 ? 0f : Mathf.PI : n.dir > 0 ? Mathf.PI / 2f : -Mathf.PI / 2f;
            float dx = ego.X - n.x, dz = ego.Z - n.z, sin = Mathf.Sin(r), cos = Mathf.Cos(r), ahead = dx * sin + dz * cos, left = dx * cos - dz * sin;
            if (left < 1.5f || left > 5.5f || Mathf.Cos(ego.Heading - r) < 0.7f) return true;
            float from = entry / Mathf.Max(n.v, 1.5f), v = Mathf.Max(0f, ego.V), a = ahead - entry + v * from, b = a + v * 1.8f; // (from where the turn begins, metres on)
            return b + World.CAR_HALF_L < -n.halfL - 0.5f || a - World.CAR_HALF_L > 3.5f;
        }

        /// <summary>A vehicle in its turn, `on` metres further: its middle and heading. (A long one about to turn too: from where its turn begins.)</summary>
        public static void FurtherOn(Npc n, float on, out float x, out float z, out float h)
        {
            float u = Mathf.Min(1f, n.u + on / Mathf.Max(1f, n.turnLen)); var at = Bezier(n, u); var way = 2f * (1f - u) * (n.pc - n.p0) + 2f * u * (n.p2 - n.pc);
            x = at.x; z = at.y; h = Mathf.Atan2(way.x, way.y);
        }

        public static bool TAIL_LOOK = System.Environment.GetEnvironmentVariable("TAILLOOK") != "0";
        void StepTurn(Npc n, float dt, IPose ego)
        {
            float acc = Idm.Follow(n.v, n.turn > 0 ? 5f : 6.5f, float.PositiveInfinity, 0f);
            float sin = Mathf.Sin(n.heading), cos = Mathf.Cos(n.heading);
            bool Blocks(IPose p)
            {
                float dx = p.X - n.x, dz = p.Z - n.z, ahead = dx * sin + dz * cos, side = -dx * cos + dz * sin;
                return ahead > 0f && ahead < World.NPC_HALF_L + (p is Npc ? World.NPC_HALF_L : World.CAR_HALF_L) + 2.5f && Mathf.Abs(side) < 2.2f;
            }
            // (The ego standing: only if it is on the curve still to drive. Waiting for this one to turn first, with its nose 2 cm
            // inside the box straight ahead of it but clear of its curve, the two waited for each other for good.)
            n.heldByEgo = false;
            if (Blocks(ego) && (Mathf.Abs(ego.V) > 0.1f || OnCurve(n, ego))) { acc = -6f; n.heldByEgo = true; }
            // The ego at an angle on the curve ahead (turning too, further round): its box where this one's front will
            // be in a moment. Off the straight line ahead it was missed, and its back corner run into.
            for (float look = 0.5f; look <= 1.5f + n.v; look += 0.5f)
                if (World.Overlap(n.x + sin * look, n.z + cos * look, n.heading, n.halfL + 0.2f, n.halfW + 0.15f, ego.X, ego.Z, ego.Heading, World.CAR_HALF_L, World.CAR_HALF_W))
                { acc = Mathf.Min(acc, Autopilot.StopBrake(n.v, Mathf.Max(0f, look - 0.5f)).accel); n.heldByEgo = true; break; }
            // (A long one that has begun goes on: it looked before, MirrorClear. Only not into the ego standing beside it.)
            if (TAIL_LOOK && n.halfL > 2.6f && Mathf.Abs(ego.V) < 0.3f && !World.Overlap(n.x, n.z, n.heading, n.halfL, n.halfW, ego.X, ego.Z, ego.Heading, World.CAR_HALF_L, World.CAR_HALF_W))
                for (float on = 0.25f; on <= n.v * n.v / 10f + 0.5f; on += 0.25f)
                {
                    FurtherOn(n, on, out float fx, out float fz, out float fh);
                    if (World.Overlap(fx, fz, fh, n.halfL, n.halfW + 0.05f, ego.X, ego.Z, ego.Heading, World.CAR_HALF_L, World.CAR_HALF_W)) { acc = -6f; break; }
                }
            bool held = false;
            foreach (var o in npcs)
                if (o != n && Blocks(o))
                {
                    // Two turning cars nose to nose: the one that started first (higher u... further round) goes on.
                    if (o.turning && Blocks2(o, n) && (n.u > o.u || (n.u == o.u && npcs.IndexOf(n) < npcs.IndexOf(o)))) continue;
                    held = true;
                }
            if (held) acc = -6f;
            // Round the island, the car it comes up behind is at an angle to it (out on the road it turns into, or
            // crossing): its box where this one's front will be, as for the ego above.
            if (Round.On(n.axis, n.road, n.plannedFor))
                foreach (var o in npcs)
                {
                    if (o == n || (o.x - n.x) * (o.x - n.x) + (o.z - n.z) * (o.z - n.z) > 15f * 15f) continue;
                    if (o.turning && Blocks2(o, n)) continue;
                    for (float look = 0.5f; look <= 1.5f + n.v; look += 0.5f)
                        if (World.Overlap(n.x + sin * look, n.z + cos * look, n.heading, n.halfL + 0.2f, n.halfW + 0.15f, o.x, o.z, o.heading, o.halfL, o.halfW))
                        { acc = Mathf.Min(acc, Autopilot.StopBrake(n.v, Mathf.Max(0f, look - 0.5f)).accel); break; }
                }
            // People on the crossing over the road it turns into: stop short of it.
            if (Autopilot.SomeoneOn(n.exitAxis, n.plannedFor, n.exitZp, people))
            {
                float along = n.exitAxis == Axis.NS ? n.z : n.x;
                float gap = (n.exitZp - n.exitDir * (World.WALK_W / 2f + 2.5f) - along) * n.exitDir - n.halfL;
                if (gap > -1f) acc = Mathf.Min(acc, Autopilot.StopBrake(n.v, Mathf.Max(0f, gap)).accel);
            }
            n.v = Mathf.Max(0f, n.v + acc * dt);
            n.braking = acc < -0.4f || n.v < 0.3f;
            n.u += n.v * dt / Mathf.Max(1f, n.turnLen);
            if (n.u >= 1f)
            {
                Axis na = n.axis == Axis.NS ? Axis.EW : Axis.NS;
                var d = n.p2 - n.pc;
                bool wasRound = Round.On(n.axis, n.road, n.plannedFor);
                n.road = n.plannedFor; n.axis = na;
                n.dir = na == Axis.NS ? (d.y > 0 ? 1 : -1) : (d.x > 0 ? 1 : -1);
                n.lane = n.turn > 0 || wasRound ? 1 : 0; n.laneFrom = -1; n.laneT = 1f;
                n.s = na == Axis.NS ? n.p2.y : n.p2.x;
                n.turning = false; n.turn = 0; n.plannedFor = -1; turnsDone++; n.goAt = -1; n.arriveT = -1f; n.lineWait = 0f;
                n.Place();
                return;
            }
            var pos = Bezier(n, n.u);
            var tangent = 2f * (1f - n.u) * (n.pc - n.p0) + 2f * n.u * (n.p2 - n.pc);
            n.x = pos.x; n.z = pos.y; n.heading = Mathf.Atan2(tangent.x, tangent.y);
            n.s = n.axis == Axis.NS ? pos.y : pos.x; // followers in the old lane still see it until it is gone
        }

        float lastT;
        public void Update(float dt, float t, IPose ego)
        {
            egoPose = ego; lastT = t; Signals.Now = t;
            sirens.Clear();
            foreach (var n in npcs)
                if (n.Ems)
                {
                    n.siren = SirenAlways || Mathf.Repeat(t + n.sirenPhase, SIREN_CYCLE) < SIREN_ON;
                    n.vmax = n.siren ? EV_SPEED : n.vbase;
                    if (n.siren) { if (!n.turning) n.turn = 0; sirens.Add(n); }
                }
            foreach (var n in npcs)
            {
                // A siren coming up behind: within 70 m, to move over or slow; within 110 m, not to pull out into its lane.
                n.yieldEv = false;
                Npc sirenCar = null;
                float sirenD = n.Ems || n.turning ? float.PositiveInfinity : SirenBehind(n.axis, n.road, n.dir, n.s, 110f, out sirenCar);
                // (Out of whichever lane it is in: one held up in the kerb lane behind a car slowing there for it
                // crawled behind it for good.)
                int sirenLane = sirenCar == null ? 0 : sirenCar.laneT < 1f ? sirenCar.lane : sirenCar.lane;
                n.yieldEv = sirenD < 70f;
                n.pull = Mathf.MoveTowards(n.pull, n.yieldEv && n.lane == 1 && sirenLane == 0 && n.laneT >= 1f && !(n.Moto && n.split > 0f) ? 1f : 0f, dt / 1.5f); // (not a motorcycle between the lanes: it came 40 cm over into the ego car beside it)
                n.standT = n.v < 0.3f ? n.standT + dt : 0f;
                if (n.turning) { StepTurn(n, dt, ego); continue; }
                if (n.Bus && n.dwell > 0f)
                {
                    // At the stop, people getting on and off; then off again (no longer something standing there).
                    n.dwell -= dt; n.v = 0f; n.braking = true; n.still = n.dwell > 0f;
                    n.Place();
                    continue;
                }
                float acc = Idm.Follow(n.v, n.Vcap, float.PositiveInfinity, 0f);
                if (n.Bus && n.lane == 1 && n.laneT >= 1f)
                    for (int i = 0; i < busStops.Count; i++)
                    {
                        var st = busStops[i];
                        if (i == n.served || st.axis != n.axis || st.road != n.road || st.dir != n.dir) continue;
                        float to = (st.s - n.s) * n.dir;
                        if (to < -1.5f || to > 50f) continue;
                        acc = Mathf.Min(acc, Idm.Follow(n.v, n.Vcap, Mathf.Max(0.1f, to + Idm.MIN_GAP), n.v));
                        if (to < 1.2f && n.v < 0.4f)
                        {
                            n.dwell = 8f + turnRng.Next() * 7f; n.served = i; n.v = 0f;
                            // One in four stops, someone off it crosses in front of it (one in three of them without looking).
                            if (people != null && riderRng.Next() < 0.25f) people.Release(i, riderRng.Next() > 0.33f, 2f + riderRng.Next() * 3f);
                        }
                    }
                bool blockedAhead = false, emsBlocked = false;
                bool splitting = n.Moto && n.split > 0.5f;
                foreach (var o in everything)
                {
                    if (o == n || o.axis != n.axis || o.road != n.road || o.dir != n.dir) continue;
                    float ahead0 = (o.s - n.s) * n.dir;
                    bool otherSplit = o.Moto && o.split > 0.5f;
                    if (splitting)
                    {
                        // Between the lanes: held up by another bike there, or a car on the move in either lane (it
                        // may be pulling across); cars standing still it rides past.
                        bool inWay = otherSplit || (o.v >= 0.5f && (o.lane == n.lane || o.laneT < 1f)) || o.still && o.halfW > 1.1f;
                        if (!inWay) continue;
                    }
                    else if (o.lane != n.lane || (otherSplit && ahead0 < n.halfL + o.halfL + 0.5f)) continue; // (a bike riding up beside: not ahead)
                    if (ahead0 > 0f && ahead0 < 80f)
                    {
                        acc = Mathf.Min(acc, Idm.Follow(n.v, n.Vcap, ahead0 - n.halfL - o.halfL, n.v - o.v));
                        if (o.still && ahead0 - o.halfL < 45f) blockedAhead = true;
                        if (o.Bike && !n.Bike && ahead0 < 25f) blockedAhead = true; // round a bicycle when the other lane is free
                        if (n.Bike && o.v < 0.5f && !o.Bike && ahead0 - o.halfL < 12f && n.v < 0.5f) n.waited += dt; // stuck behind a car that stands
                    }
                    // (A car mid lane change reaches into the lane it is moving to: those behind there see it too.)
                    if (n.Ems && n.siren && !o.still && o.lane == n.lane && ahead0 > 0f && ahead0 < 25f && n.v < 6f && !o.braking) evHeldByTraffic += dt;
                    if (n.Ems && n.siren && !o.still && o.lane == n.lane && ahead0 > 0f && ahead0 - o.halfL - n.halfL < 15f && o.v < 4f && n.lane == 0) emsBlocked = true;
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
                const float EGO_L = World.CAR_HALF_L + 0.03f, EGO_W = World.CAR_HALF_W;
                float reachAlong = EGO_L * Mathf.Abs(Mathf.Cos(rel)) + EGO_W * Mathf.Abs(Mathf.Sin(rel));
                float reachAcross = EGO_L * Mathf.Abs(Mathf.Sin(rel)) + EGO_W * Mathf.Abs(Mathf.Cos(rel));
                bool egoBlocks = false;
                // (Not while going round it: the free lane was checked before starting.)
                if (n.laneT >= 1f && ahead + reachAlong > 0f && ahead < 45f && Mathf.Abs(side) < n.halfW + reachAcross + (splitting ? 0.15f : 0.3f))
                {
                    float egoSpeed = Mathf.Max(0f, ego.V * Mathf.Cos(rel));
                    acc = Mathf.Min(acc, Idm.Follow(n.v, n.Vcap, ahead - reachAlong - n.halfL, n.v - egoSpeed)); // (its own length: a bus's front is 6 m ahead of its middle)
                    egoBlocks = ahead < 25f && Mathf.Abs(ego.V) < 0.5f;
                }
                // Held up behind a car that is not moving: after a few seconds, go round it in the other lane
                // when that lane is free and the stopped car does not reach into it too.
                n.waited = egoBlocks && n.v < 0.5f ? n.waited + dt : 0f;
                // Roadworks or a double-parked van ahead in this lane: over into the other one as soon as it is free.
                if (blockedAhead && n.laneT >= 1f) n.waited = 6f;
                // A siren behind: out of the inner lane as soon as the kerb lane is free; in the kerb lane, slow to a
                // walk and in to the kerb till it has gone by. On a call itself: back into the inner lane.
                if (n.yieldEv && n.laneT >= 1f)
                {
                    if (n.lane == sirenLane) n.waited = 6f;
                    else if (sirenCar.v > 2f) acc = Mathf.Min(acc, Idm.Follow(n.v, 2.5f, float.PositiveInfinity, 0f));
                }
                // (Round one that cannot get out of its way: on its right only with no junction or crossing in the
                // next 45 m; else it waits behind it.)
                if (n.Ems && n.siren && n.laneT >= 1f && (n.lane == 1 && !blockedAhead || n.lane == 0 && emsBlocked && OpenRoad(n.axis, n.road, n.s - n.dir * 5f, n.s + n.dir * 45f))) n.waited = 6f;
                // (Nor round the ego or a car standing at a red there, as any car may: only round roadworks or a van.)
                if (n.Ems && n.siren && n.lane == 0 && n.laneT >= 1f && !blockedAhead && !OpenRoad(n.axis, n.road, n.s - n.dir * 5f, n.s + n.dir * 45f)) n.waited = 0f;
                // In the kerb lane with the siren on and a junction or crossing coming: not past a car in the inner
                // lane there (the ego too); behind it till the road is open again.
                if (n.Ems && n.siren && n.lane == 1 && n.laneT >= 1f && !OpenRoad(n.axis, n.road, n.s, n.s + n.dir * (n.halfL + 30f)))
                {
                    foreach (var o in everything)
                    {
                        if (o == n || o.axis != n.axis || o.road != n.road || o.dir != n.dir || o.lane != 0 || o.still) continue;
                        float g = (o.s - n.s) * n.dir - n.halfL - o.halfL;
                        if (g > 0.5f && g < 40f) acc = Mathf.Min(acc, Idm.Follow(n.v, n.Vcap, g, n.v - o.v));
                    }
                    if (egoKnown && egoRoute.axis == n.axis && egoRoute.road == n.road && egoRoute.dir == n.dir && egoRoute.lane == 0)
                    {
                        float g = ((n.axis == Axis.NS ? ego.Z : ego.X) - n.s) * n.dir - n.halfL - World.CAR_HALF_L;
                        if (g > 0.5f && g < 40f) acc = Mathf.Min(acc, Idm.Follow(n.v, n.Vcap, g, n.v - Mathf.Max(0f, ego.V)));
                    }
                }
                // The ego waiting to come in from behind a van: the car coming up behind it in this lane stops short of
                // its tail, so a gap opens beside it as the queue moves up.
                if (mergeLane >= 0 && !n.Ems && !n.Bike && n.laneT >= 1f && n.lane == mergeLane && n.axis == mergeRoute.axis && n.road == mergeRoute.road && n.dir == mergeRoute.dir && n.v < 6f)
                {
                    float g = (mergeAt - n.s) * n.dir - n.halfL - World.CAR_HALF_L;
                    // (Not with its nose already at the ego's tail: it cannot make the 30 cm the ego needs by standing there, and
                    // the two stood for each other for good. It goes by; the next one lets the ego in.)
                    if (g > EgoMergeRoom(n) + 0.1f && g < 30f) acc = Mathf.Min(acc, Idm.Follow(n.v, n.Vcap, g, n.v));
                }
                // The roundabout ahead has one lane: from the inner lane over into the kerb lane before that ends
                // (LANE_END from the middle), waiting at its end for a gap if need be, and the car coming up in the
                // kerb lane lets it in; through it at 25 km/h.
                float toRound = Round.Along(n.axis, n.road, n.dir, n.s);
                bool roundMerge = false;
                n.mergeWait = false;
                if (!float.IsNaN(toRound))
                {
                    if (toRound > -World.HALF - n.halfL && toRound < 60f)
                        acc = Mathf.Min(acc, Idm.Follow(n.v, Mathf.Min(n.Vcap, Mathf.Sqrt(Round.SPEED * Round.SPEED + 3f * Mathf.Max(0f, toRound - 10f))), float.PositiveInfinity, 0f));
                    if (n.lane == 0 && n.laneT >= 1f && toRound > World.HALF + 3f && toRound < 110f)
                    {
                        roundMerge = true;
                        float end = toRound - Round.LANE_END - n.halfL;
                        acc = Mathf.Min(acc, Idm.Follow(n.v, n.Vcap, Mathf.Max(0.1f, end + Idm.MIN_GAP), n.v));
                        n.mergeWait = end < 15f;
                    }
                    if (n.lane == 1 && n.laneT >= 1f && !n.Ems && toRound > Round.LANE_END - 5f && toRound < 80f)
                        foreach (var o in npcs)
                        {
                            if (!o.mergeWait || o.axis != n.axis || o.road != n.road || o.dir != n.dir || o.lane != 0) continue;
                            float g = (o.s - n.s) * n.dir - n.halfL - o.halfL;
                            // (Only one that has the metre it asks for to come over: this one stood for a motorcycle 85 cm ahead
                            // of its nose, that one waited for the metre, and the queue behind stood for good.)
                            if (g > MERGE_ROOM && g < 20f) acc = Mathf.Min(acc, Idm.Follow(n.v, n.Vcap, g, n.v));
                        }
                    // (Never out into the inner lane where it is about to end.)
                    if (n.lane == 1 && toRound > -World.HALF && toRound < Round.LANE_END + 25f) n.waited = 0f;
                    // Going straight through the ring: a car turning across it that stopped there (for something on
                    // its own way out) stands across this one's way too, off its lane where following does not see
                    // it. Stop short of it, unless this one is already in front of it (that one waits for this).
                    if (toRound > -World.HALF - n.halfL && toRound < World.HALF + 6f)
                    {
                        float sn = Mathf.Sin(n.heading), cn = Mathf.Cos(n.heading);
                        foreach (var o in npcs)
                        {
                            if (o == n || !(o.turning || (o.axis != n.axis))) continue;
                            if ((o.x - n.x) * (o.x - n.x) + (o.z - n.z) * (o.z - n.z) > 15f * 15f || Blocks2(o, n)) continue;
                            for (float look = 0.5f; look <= 1.5f + n.v; look += 0.5f)
                                if (World.Overlap(n.x + sn * look, n.z + cn * look, n.heading, n.halfL + 0.2f, n.halfW + 0.15f, o.x, o.z, o.heading, o.halfL, o.halfW))
                                { acc = Mathf.Min(acc, Autopilot.StopBrake(n.v, Mathf.Max(0f, look - 0.5f)).accel); break; }
                        }
                    }
                }
                // A long one moving over is still half in the lane it leaves, and follows only what is in the one it goes to: not into what is ahead
                // of its nose in the old one. (A bus 2.5 m behind the ego at a light began to move over as the light turned green and ran into its
                // tail. It cannot stand here for good: it goes on moving over, slowly, standing too.)
                if (n.halfL > 3.5f && n.laneT < 1f && !n.turning)
                {
                    float sn = Mathf.Sin(n.heading), cn = Mathf.Cos(n.heading);
                    bool In(float look, float x, float z, float h, float hl, float hw) => World.Overlap(n.x + sn * look, n.z + cn * look, n.heading, n.halfL + 0.2f, n.halfW + 0.15f, x, z, h, hl, hw);
                    for (float look = 0.5f; look <= 1.5f + n.v * (1f + n.v / 6f); look += 0.5f)
                    {
                        bool meets = egoKnown && In(look, ego.X, ego.Z, ego.Heading, World.CAR_HALF_L, World.CAR_HALF_W);
                        if (!meets) foreach (var o in npcs) if (o != n && !o.still && o.axis == n.axis && o.dir == n.dir && (o.s - n.s) * n.dir > 0f && (o.s - n.s) * n.dir < 25f && In(look, o.x, o.z, o.heading, o.halfL, o.halfW)) { meets = true; break; }
                        if (meets) { acc = Mathf.Min(acc, Autopilot.StopBrake(n.v, Mathf.Max(0f, look - 0.5f)).accel); break; }
                    }
                }
                // A bicycle goes round only things standing in its way, and back to the kerb as soon as it can.
                bool bikeBack = (n.Bike || n.Bus) && n.lane == 0 && !blockedAhead;
                // (Never out into the inner lane with a siren coming up behind.)
                if (!n.Ems && n.lane != sirenLane && sirenD < 110f) { n.waited = 0f; bikeBack = false; }
                // Not on the way into a junction or in it, unless standing (the roundabout apart): one that had planned
                // to turn left changed lanes at its line (the inner lane ends 90 m on, before the roundabout), which
                // gives the turn up, and drove straight on into the ego car, which had set off on its own left turn
                // across it because two left turns do not meet.
                bool atJunction = false;
                // (Standing: for 3 s, for one in the junction to turn left, and with no one turning across it. One rolling up to
                // where it turns fell under 1 m/s for a moment, changed lanes, so gave its turn up, and met the ego car.)
                bool leftIn = n.turn < 0 && n.plannedFor >= 0 && Mathf.Abs(World.RoadPos(n.plannedFor) - n.s) < World.HALF + n.halfL && (n.standT < 3f || TurningAcross(n, n.plannedFor));
                if (n.v > 1f || leftIn)
                    for (int kj = 0; kj < World.N_ROADS; kj++)
                    {
                        if (Round.On(n.axis, n.road, kj)) continue;
                        float toJ = (World.RoadPos(kj) - n.s) * n.dir;
                        if (toJ > -World.HALF - n.halfL && toJ < World.STOP_DIST + 10f) atJunction = true;
                    }
                if ((n.waited > 5f || bikeBack || roundMerge) && n.laneT >= 1f && !atJunction)
                {
                    int other = 1 - n.lane;
                    float shiftLat = (World.LANE_OFFSETS[other] - World.LANE_OFFSETS[n.lane]) * (n.axis == Axis.NS ? -n.dir : n.dir);
                    float ox = n.axis == Axis.NS ? n.x + shiftLat : n.x, oz = n.axis == Axis.NS ? n.z : n.z + shiftLat;
                    float oside = -(ego.X - ox) * cos + (ego.Z - oz) * sin;
                    // (Only the ego near: one in that lane 35 m back, standing behind a car this one held up, kept
                    // it out of it for good, and all four stood for four minutes.)
                    float oahead = (ego.X - ox) * sin + (ego.Z - oz) * cos;
                    bool free = Mathf.Abs(oside) > World.CAR_HALF_W + reachAcross + 0.5f || oahead > 30f + World.CAR_HALF_L + n.halfL || oahead < -(roundMerge && n.v < 1f && Mathf.Abs(ego.V) < 1.5f ? MERGE_ROOM : 14f) - World.CAR_HALF_L - n.halfL;
                    // The ego in that lane, or moving over into it, near: not now (a bus moved back into the kerb lane
                    // as the ego did, and ran into its back).
                    if (egoKnown && egoRoute.axis == n.axis && egoRoute.road == n.road && egoRoute.dir == n.dir && egoRoute.lane == other)
                    {
                        float egoAlong = n.axis == Axis.NS ? ego.Z : ego.X, de = (egoAlong - n.s) * n.dir;
                        float egoBack = roundMerge && n.v < 1f && Mathf.Abs(ego.V) < 1.5f ? MERGE_ROOM + n.halfL : 14f;
                        if (de > -egoBack - World.CAR_HALF_L && de < (egoBack < 14f ? n.halfL + 3f : 30f) + World.CAR_HALF_L) free = false;
                    }
                    // (Room ahead in it: 30 m when moving, 8 m from standing: a car held nose to nose by the ego in
                    // a junction did not go round it for 40 s for a bus standing at a stop 15 m on.)
                    float roomAhead = n.v < 1f ? (roundMerge ? n.halfL + 3f : 8f) : 30f;
                    foreach (var o in everything)
                    {
                        // (Moving over at the inner lane's end: a car standing behind, held there to let it in, is no matter.)
                        float back = roundMerge && n.v < 1f && o.v < 1.5f ? MERGE_ROOM + n.halfL : 14f;
                        if (o != n && o.axis == n.axis && o.road == n.road && o.dir == n.dir && o.lane == other && (o.s - n.s) * n.dir > -back - o.halfL && (o.s - n.s) * n.dir < roomAhead + o.halfL) free = false;
                    }
                    if (free) { n.laneFrom = n.lane; n.lane = other; n.laneT = 0f; n.waited = 0f; }
                }
                if (n.laneT < 1f) n.laneT = Mathf.Min(1f, n.laneT + dt / Npc.CHANGE_TIME * n.ChangePace);
                // Turning: decided once per junction, 45 m out; right from the kerb lane, left from the inner one.
                if (n.laneT >= 1f)
                    for (int k = 0; k < World.N_ROADS; k++)
                    {
                        float toJunction = (World.RoadPos(k) - n.s) * n.dir;
                        if (toJunction < World.HALF + 6f || toJunction > 45f || k == n.plannedFor) continue;
                        n.plannedFor = k;
                        float pick = turnRng.Next();
                        n.turn = n.Bike || n.Moto || n.Bus ? 0 : n.lane == 1 && pick < 0.25f ? 1 : n.lane == 0 && pick < 0.2f ? -1 : 0;
                        // (At the roundabout both from the kerb lane; the inner lane ends before it.)
                        if (Round.On(n.axis, n.road, k)) n.turn = n.Bike || n.Moto || n.Bus || n.lane != 1 ? 0 : pick < 0.25f ? 1 : pick < 0.45f ? -1 : 0;
                        n.turnWait = 0f;
                    }
                if (n.turn != 0 && n.plannedFor >= 0)
                {
                    bool rnd = Round.On(n.axis, n.road, n.plannedFor);
                    float entry = (World.RoadPos(n.plannedFor) - n.dir * (n.turn > 0 ? World.HALF + 2f : rnd ? Round.ENTRY : World.LEFT_WAIT) - n.s) * n.dir;
                    // In the junction, about to give its left turn up and go straight on: not into the side of the one from
                    // the other way just turning left in front of it (it set off again as the ego car did, and they met).
                    if (n.turn < 0 && !rnd && entry < 2f && (entry < -1f || n.turnWait > 15f) && TurningAcross(n, n.plannedFor)) acc = Mathf.Min(acc, -4f);
                    else if (entry < -1f || n.laneT < 1f) n.turn = 0; // overshot, or changed lanes: straight on
                    else
                    {
                        if (entry < 30f) acc = Mathf.Min(acc, Idm.Follow(n.v, n.turn > 0 ? 5f : 6.5f, float.PositiveInfinity, 0f));
                        bool clear = (n.turn > 0 || rnd || LeftClear(n, n.plannedFor, ego)) && ExitFree(n) && (rnd || MirrorClear(n, entry, ego));
                        if (!clear && entry < 25f)
                        {
                            acc = Mathf.Min(acc, Idm.Follow(n.v, n.Vcap, entry + 2f, n.v));
                            if (n.v < 0.3f) { if (n.turnWait == 0f && n.turn < 0) leftWaits++; n.turnWait += dt; }
                        }
                        if (clear && entry < 0.4f) { BeginTurn(n); continue; }
                        // Waited long enough: on straight over instead (as a driver gives up and turns later).
                        if (n.turnWait > 15f) { n.turn = 0; n.turnWait = 0f; giveUps++; }
                    }
                }
                float dist = float.PositiveInfinity; int cross = -1; bool overLine = false; int overK = -1; float overD = 0f;
                for (int k = 0; k < World.N_ROADS; k++)
                {
                    float d = (World.RoadPos(k) - n.dir * World.STOP_DIST - n.s) * n.dir - n.halfL;
                    if (d > -0.3f && d < dist) { dist = d; cross = k; }
                    // Crept a little over the line (behind a car turning off, or pushed up in a queue) but not yet into
                    // the junction: still held by a red. Before, such a car took itself as through and crossed on red
                    // into the ego car's green.
                    else if (d <= -0.3f && d > -(World.STOP_DIST - World.HALF) && n.v < 2f && !n.turning
                        && NpcLight(n, k, t) != Light.Green)
                    { overLine = true; overK = k; overD = d; }
                }
                if (overLine) acc = Mathf.Min(acc, -4f);
                // Held a little over a side road's line: that is still its line (it took the next junction's for
                // it, was never let go and stood there for good, with the ego car behind it).
                if (overLine && Signals.SideRoad(n.axis, n.road, overK, out _)) SideRoadLine(n, overK, overD, t, dt, ego);
                else SideRoadLine(n, cross, dist, t, dt, ego);
                Courtesy(n, cross, dist, t);
                // Something still in the junction across this car's way (one finishing a turn as the lights change,
                // the ego car among them): wait at the line until it has cleared.
                // (Looked for from as far out as it takes to stop, braking hard if it must. Before, only within 15 m of
                // the line and only if 4.5 m/s² would do: a motorbike coming up to a fresh green at 13 m/s never
                // looked, and hit the ego car, which had slowed in the junction for someone on the crossing beyond it.)
                if (cross >= 0 && dist < Mathf.Max(15f, n.v * n.v / 9f + 12f) && dist > 0.3f && dist > n.v * n.v / 14f && JunctionBusy(n, cross))
                    acc = Mathf.Min(acc, Idm.Follow(n.v, n.Vcap, dist + 1.5f, n.v));
                if (dist > 5f) n.busySeen = -1;
                else if (cross >= 0 && dist <= 0.3f && n.v > 2f && n.busySeen != cross && JunctionBusy(n, cross)) { busyRuns++; if (n.v > 6f && JunctionBusy(n, cross, true)) busyFast++; n.busySeen = cross; }
                if (cross >= 0 && dist < 25f && dist > 0.5f && (n.turn == 0 || n.plannedFor != cross) && !BoxFreeFor(n, cross))
                    acc = Mathf.Min(acc, Idm.Follow(n.v, n.Vcap, dist + 1.5f, n.v)); // no room past it: wait outside
                if (cross >= 0 && dist < 70f)
                {
                    Light state = NpcLight(n, cross, t);
                    // (As the ego car's rule: 3.5 m/s² will do it as the light turns yellow, and once braking it keeps
                    // to that, the bar rising with the seconds of yellow gone.)
                    bool canStop = dist > n.v * n.v / (7f + 1.6f * (state == Light.Yellow ? Signals.IntoYellow(n.axis == Axis.NS ? n.road : cross, n.axis == Axis.NS ? cross : n.road, n.axis, t) : 0f));
                    if (state == Light.Red || (state == Light.Yellow && canStop))
                        acc = Mathf.Min(acc, Idm.Follow(n.v, n.Vcap, dist + 1.5f, n.v));
                }
                if (n.Moto) Split(n, cross, dist, t, dt, ego);
                float zebra = Autopilot.ZebraStop(n.axis, n.road, n.dir, n.s, people, n.halfL);
                if (zebra < 60f) acc = Mathf.Min(acc, Idm.Follow(n.v, n.Vcap, Mathf.Max(0f, zebra) + 1.5f, n.v));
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
        /// <summary>The hardest the tyres can brake: 9.5 m/s² dry, 7 on a wet road.</summary>
        public float maxDecel = 9.5f;
        /// <summary>How fast braking builds up, m/s³: from nothing to full in about 0.2 s (it was at once: a car
        /// at 44 km/h stopped in 8.7 m for an animal 10 m ahead).</summary>
        public const float BRAKE_JERK = 50f;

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
            float want = Mathf.Clamp(cmd.accel, -maxDecel, power);
            accel = want < accel && want < 0f ? Mathf.Max(want, Mathf.Min(accel, 0f) - BRAKE_JERK * dt) : want;
            // Reverse only when asked for (a person driving); otherwise braking stops at zero.
            float nv = v + accel * dt;
            if (cmd.reverse) v = Mathf.Max(-5f, nv);
            // Still rolling back with the gear in drive: braking slows the roll back (a hard brake, accel -9,
            // sped it up backwards to 4.4 m/s into the car behind).
            else if (v < 0f) v = Mathf.Min(0f, v + Mathf.Max(Mathf.Abs(accel), 3f) * dt);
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
        /// <summary>Street dogs and cats (off in tests that compare with days before them).</summary>
        public static bool WithAnimals = true;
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
            /// <summary>Someone off a bus at a stop who crosses the road in front of it (bus stop `busStop`), not at a
            /// zebra: out of sight behind the bus until they step past its side. Waits hidden (inactive) otherwise.</summary>
            public int busStop = -1; public bool looks;
            /// <summary>How long they have waited on a crossing for a car in their way (reset at each kerb).</summary>
            public float carWait;
            /// <summary>A child (set by the figures: one in twenty is small).</summary>
            public bool child;
            /// <summary>Not a person: 1 a street dog, 2 a cat. A lying dog (speed 0) stays put on the pavement.</summary>
            public int animal;
            /// <summary>An animal that runs out without looking (one in ten).</summary>
            public bool reckless;
            /// <summary>Going round a car standing in the way: metres still to step along the road (0 none), and how
            /// far the line has been moved off its own place (put back at the kerb).</summary>
            public float detour, shifted;
            public bool Dog => animal == 1; public bool Cat => animal == 2; public bool Lying => animal == 1 && !crosser && speed == 0f;
            public bool OnCrossing => crosser && (state == 1 || state == 3);
        }
        public readonly List<Walker> all = new List<Walker>();
        public readonly List<Walker> crossers = new List<Walker>();
        /// <summary>Asked before someone steps onto a zebra: is every car far enough off to stop?</summary>
        public System.Func<Walker, bool> clearToCross;
        /// <summary>Is a car's body at this point (for someone crossing, about to step there)?</summary>
        public System.Func<float, float, int> carAt;

        /// <summary>The shortest step along the road from (x, z) that is clear of cars, past it by 0.4 m (0: none within 10 m).</summary>
        float Detour(Walker w, float x, float z)
        {
            float ux = w.axis == Axis.NS ? 0f : 1f, uz = w.axis == Axis.NS ? 1f : 0f;
            for (float d = 0.5f; d <= 8f; d += 0.5f)
            {
                if (carAt(x + ux * d, z + uz * d) == 0) return d + 0.4f;
                if (carAt(x - ux * d, z - uz * d) == 0) return -(d + 0.4f);
            }
            return 0f;
        }

        static void Shift(Walker w, float d)
        {
            if (w.axis == Axis.NS) { w.az += d; w.bz += d; } else { w.ax += d; w.bx += d; }
            w.zp += d; w.shifted += d;
        }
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
            // Only when it changes (it is called every frame: set each time, it brought back everyone who had gone,
            // the people off the buses standing about for good).
            if (mood == moodSet) return;
            moodSet = mood;
            shift = Mathf.Repeat(mood * 0.37f, 1f);
            for (int i = 0; i < all.Count; i++) if (all[i].busStop < 0) all[i].active = !fewer || i % 2 == 0;
        }
        int moodSet = -1;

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
            if (WithAnimals) AddAnimals(obstacles);
        }

        /// <summary>Street dogs and cats, as any Turkish town has: dogs lying about the pavements (most with a
        /// council ear tag) or trotting along them; now and then a dog or a cat crosses a street mid-block, out of
        /// nowhere, between the parked cars. They go when a car could still stop for them, if only just.</summary>
        void AddAnimals(List<Rect> obstacles)
        {
            var rnd = new Rng(7019u + salt);
            bool Free(float x, float z, float r)
            {
                foreach (var o in obstacles) if (x > o.xMin - r && x < o.xMax + r && z > o.yMin - r && z < o.yMax + r) return false;
                return true;
            }
            // Crossing mid-block, clear of the junctions and a zebra (people cross there; the animals anywhere else).
            foreach (Axis axis in new[] { Axis.NS, Axis.EW })
                for (int road = 0; road < World.N_ROADS; road++)
                    for (int span = 0; span < World.N_ROADS - 1; span++)
                    {
                        float roll = rnd.Next(), at = rnd.Next(), pace = rnd.Next(), first = rnd.Next(), lazy = rnd.Next();
                        int kind = roll < 0.10f ? 1 : roll < 0.18f ? 2 : 0;
                        if (kind == 0) continue;
                        // (25 m from the junction: a car stopping for one 20 m out stood with its tail on the crossing.)
                        float lo = World.RoadPos(span) + 25f, hi = World.RoadPos(span + 1) - 25f;
                        float zp = Mathf.Lerp(lo, hi, at);
                        // Well clear of a zebra: a car stopping for it otherwise stood with its tail on the zebra.
                        if (World.MidZebra(axis, road, span) && Mathf.Abs(zp - World.ZebraPos(span)) < 13f) zp = World.ZebraPos(span) + 14f;
                        float r = World.RoadPos(road), e = World.HALF + 1.0f;
                        var w = new Walker
                        {
                            crosser = true, animal = kind, axis = axis, road = road, zp = zp,
                            speed = kind == 1 ? 1.5f + pace * 0.6f : 2.6f + pace * 0.8f,
                            wait = (kind == 1 ? 20f : 30f) + lazy * 40f, phase = pace * 200f,
                            state = first < 0.5f ? 0 : 2, timer = first * 30f,
                        };
                        if (axis == Axis.NS) { w.ax = r - e; w.az = zp; w.bx = r + e; w.bz = zp; }
                        else { w.ax = zp; w.az = r - e; w.bx = zp; w.bz = r + e; }
                        w.len = 2f * e;
                        w.reckless = Mathf.Repeat(pace * 37f, 1f) < 0.1f;
                        Place(w, w.state == 0 ? 0f : 1f, w.state == 0);
                        all.Add(w); crossers.Add(w);
                    }
            // On the pavements: a dog lying in the sun, or one wandering up and down.
            for (int i = 0; i < World.N_ROADS - 1; i++)
                for (int j = 0; j < World.N_ROADS - 1; j++)
                {
                    float cx = World.RoadPos(i) + World.HALF + World.BLOCK / 2, cz = World.RoadPos(j) + World.HALF + World.BLOCK / 2;
                    for (int side = 0; side < 4; side++)
                    {
                        float roll = rnd.Next(), at = rnd.Next(), inset = 2.9f + rnd.Next() * 0.8f, pace = rnd.Next();
                        if (roll > 0.13f) continue;
                        bool walks = roll < 0.05f;
                        float e = World.BLOCK / 2 - inset, t = (at - 0.5f) * (World.BLOCK - 16f), half = walks ? 7f : 0.5f;
                        Vector2 a, b;
                        switch (side)
                        {
                            case 0: a = new Vector2(cx + t - half, cz - e); b = new Vector2(cx + t + half, cz - e); break;
                            case 1: a = new Vector2(cx + t - half, cz + e); b = new Vector2(cx + t + half, cz + e); break;
                            case 2: a = new Vector2(cx - e, cz + t - half); b = new Vector2(cx - e, cz + t + half); break;
                            default: a = new Vector2(cx + e, cz + t - half); b = new Vector2(cx + e, cz + t + half); break;
                        }
                        bool clear = true;
                        for (float f = 0f; f <= 1f && clear; f += 0.1f) { var p = Vector2.Lerp(a, b, f); clear = Free(p.x, p.y, 1.3f); } // trunks flare out wider than their solid box
                        if (!clear) continue;
                        all.Add(new Walker
                        {
                            animal = 1, ax = a.x, az = a.y, bx = b.x, bz = b.y, len = Vector2.Distance(a, b),
                            speed = walks ? 0.8f + pace * 0.4f : 0f, phase = pace * 100f,
                        });
                    }
                }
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
        /// <summary>One rider for each bus stop, waiting off the street until a bus stands there.</summary>
        public void AddBusRiders(List<Traffic.BusStop> stops)
        {
            for (int i = 0; i < stops.Count; i++)
            {
                var st = stops[i];
                var r = new Route { axis = st.axis, road = st.road, dir = st.dir, lane = 1 };
                // The kerb beside the bus: NS lanes lie at road - dir * offset, EW ones at road + dir * offset (taken as
                // NS for both, on EW roads they came out from the far side).
                float side = st.axis == Axis.NS ? -st.dir : st.dir;
                float rp = World.RoadPos(st.road), kerb = rp + side * (World.HALF + 1.2f), far = rp - side * (World.HALF + 1.2f);
                float zp = st.s + st.dir * 6.9f; // a step past the bus's front (it stands with its middle at the stop): right by its nose
                var w = new Walker { crosser = true, axis = st.axis, road = st.road, zp = zp, busStop = i, active = false, speed = 1.4f };
                // NS road: across is x.
                if (st.axis == Axis.NS) { w.ax = kerb; w.az = zp; w.bx = far; w.bz = zp; }
                else { w.ax = zp; w.az = kerb; w.bx = zp; w.bz = far; }
                w.len = Mathf.Abs(far - kerb);
                Place(w, 0f, true);
                all.Add(w); crossers.Add(w);
            }
        }

        /// <summary>A bus has stopped at stop `i`: its rider (if not already out) gets off and, after a moment, crosses
        /// in front of it. Most look first (wait for a gap they can see); some just go.</summary>
        public void Release(int i, bool looks, float after)
        {
            foreach (var w in crossers)
            {
                if (w.busStop != i || w.active) continue;
                w.active = true; w.state = 0; w.timer = 0f; w.wait = after; w.looks = looks; w.darter = !looks;
                Place(w, 0f, true);
            }
        }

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
                // (No lights at the junction: they cross when there is a gap, as on a zebra.)
                bool walkSignal = w.junction < 0 || (w.axis == Axis.NS ? Signals.Unlit(w.road, w.junction) : Signals.Unlit(w.junction, w.road))
                    || Signals.Phase(w.road, w.junction, w.axis == Axis.NS ? Axis.EW : Axis.NS, lastTime) < 4f;
                if (w.timer > w.wait && walkSignal && (clearToCross == null || w.reckless || clearToCross(w))) { w.state++; w.timer = 0f; }
                return;
            }
            float f = Mathf.Clamp01(w.timer * w.speed / w.len);
            // A car right in front of them (passing, or standing on the crossing): wait for it, don't walk into its side.
            // (A car standing there for good: after 4 s they go round it. Waiting on for ever, they held a car turning
            // in for them, which held the cars behind, one of them the car in their way.)
            if (carAt != null)
            {
                // (Looking further at speed: a cat trotting across walked into the side of the car going by.)
                float g = Mathf.Clamp01(f + (0.7f + 0.6f * w.speed) / w.len), fg = w.state == 1 ? g : 1f - g;
                float px = Mathf.Lerp(w.ax, w.bx, fg), pz = Mathf.Lerp(w.az, w.bz, fg);
                int at = carAt(px, pz);
                if (at > 0 && (w.carWait < 4f || Mathf.Abs(w.detour) >= 0.01f || at == 2))
                {
                    // Waiting for it; a car standing there after 4 s: stepping along the road to past its nearer end
                    // and on across there (they walked through it before).
                    if (w.carWait >= 4f && Mathf.Abs(w.detour) < 0.01f) w.detour = Detour(w, px, pz);
                    if (Mathf.Abs(w.detour) >= 0.01f)
                    {
                        float st = Mathf.Sign(w.detour) * Mathf.Min(Mathf.Abs(w.detour), w.speed * 0.8f * dt);
                        Shift(w, st); w.detour -= st; w.step += Mathf.Abs(st);
                    }
                    // No way round within 8 m, waited 12 s: on through, as before (standing in the road for good,
                    // they held a car yielding to them).
                    if (w.carWait < 12f || Mathf.Abs(w.detour) >= 0.01f) { w.timer -= dt; f = Mathf.Clamp01(w.timer * w.speed / w.len); }
                    w.carWait += dt;
                }
                else w.detour = 0f;
            }
            Place(w, w.state == 1 ? f : 1f - f, w.state == 1);
            w.step = w.timer * w.speed;
            if (f >= 1f)
            {
                w.state = (w.state + 1) % 4; w.timer = 0f; w.carWait = 0f; w.detour = 0f;
                if (w.shifted != 0f) { Shift(w, -w.shifted); Place(w, w.state == 2 ? 1f : 0f, w.state == 0); } // back to their own line, on the pavement
            }
            if (w.busStop >= 0 && w.state == 2) { w.active = false; w.state = 0; Place(w, 0f, true); } // across: gone on their way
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
        int lineCross = -1; float lineDist;
        /// <summary>What the car's cameras make of things around it (for its screen).</summary>
        public readonly Perception perception = new Perception();
        /// <summary>Decide at junctions on what the cameras make out (tracks: seen 3 times of 5, noisy, a step
        /// late) and on what they cannot see, rather than on where the cars truly are.</summary>
        public static bool DriveOnPerception = true;
        float unseenT = -1f, creepTo;
        /// <summary>Someone on or by the crossing over this side road at junction k (the car may not roll onto it).</summary>
        float crossHeld;
        /// <summary>A siren behind on this road (its distance, +inf none), for the screen; time an ambulance or fire
        /// engine was held up right behind this car in its lane (not at a red), the times that went on over 4 s
        /// (did not make way), and how many came up behind it (tests).</summary>
        public float sirenBehind = float.PositiveInfinity, evHeld; public int evNoYield, evMet; public Npc sirenCar;
        float evRun; bool evNear;
        /// <summary>Times one on a call went by this car on its right (from the kerb lane), of them in a junction or
        /// at a crossing, and the least room beside it then (m, side to side).</summary>
        public int evRightPass, evRightPassNear; public float evRightGap = 99f;
        readonly Dictionary<Npc, float> evAlong = new Dictionary<Npc, float>();
        readonly Dictionary<Npc, float> evSideGap = new Dictionary<Npc, float>();
        Command YieldToSiren(Command c, float dt)
        {
            float s = route.Along(ego.x, ego.z);
            foreach (var e in traffic.npcs)
            {
                if (!e.Ems) continue;
                bool same = e.siren && !e.turning && e.axis == route.axis && e.road == route.road && e.dir == route.dir;
                float rel = same ? (e.s - s) * route.dir : float.NaN;
                if (same && e.lane > route.lane && Mathf.Abs(rel) < e.halfL + World.CAR_HALF_L)
                {
                    float across = route.axis == Axis.NS ? Mathf.Abs(e.x - ego.x) : Mathf.Abs(e.z - ego.z);
                    float gap = across - e.halfW - World.CAR_HALF_W;
                    evSideGap[e] = evSideGap.TryGetValue(e, out var g0) ? Mathf.Min(g0, gap) : gap;
                }
                if (same && evAlong.TryGetValue(e, out var was) && was < 0f && rel >= 0f && e.lane > route.lane && e.laneT >= 1f)
                {
                    evRightPass++;
                    if (!Traffic.OpenRoad(route.axis, route.road, s - route.dir * 4f, s + route.dir * 4f)) evRightPassNear++;
                    if (evSideGap.TryGetValue(e, out var g1)) evRightGap = Mathf.Min(evRightGap, g1);
                }
                if (!same || rel > e.halfL + World.CAR_HALF_L + 2f || rel < -60f) evSideGap.Remove(e);
                evAlong[e] = same ? rel : float.NaN;
            }
            sirenBehind = traffic.SirenBehind(route.axis, route.road, route.dir, s, 110f, out sirenCar);
            bool near = sirenBehind < 70f;
            if (near && !evNear) evMet++;
            evNear = near;
            // In the kerb lane with one behind: slow to a walk, out of the junctions (never stopping in one, nor
            // on a crossing at a red: a car waiting at the line stays there).
            // (Only while it is coming on: one standing at a red behind is no reason to crawl.)
            if (sirenBehind < 50f && sirenCar.v > 2f && route.lane != sirenCar.lane && !route.Changing && !plan.active && !InJunction(s) && !InJunction(s + route.dir * 10f))
                c.accel = Mathf.Min(c.accel, Mathf.Max(-3f, (2.5f - ego.v) * 1.2f));
            // Held up: one right behind in this lane, close and slow, with this car not itself held by a red ahead.
            bool held = false;
            if (sirenCar != null && sirenCar.lane == route.lane && sirenCar.laneT >= 1f && !route.Changing && sirenBehind - sirenCar.halfL - egoHalfL < 25f && sirenCar.v < 6f)
            {
                // (Not held by this car while it waits at a red, a DUR line, or for people on the crossing ahead.)
                // (Crept over a DUR line to look: still waiting at it.)
                held = true;
                for (int k = 0; k < World.N_ROADS; k++)
                {
                    float d = (World.RoadPos(k) - route.dir * World.STOP_DIST - s) * route.dir - egoHalfL;
                    if (d < -(World.STOP_DIST - World.HALF) - 1f || d > 40f) continue;
                    if (route.LightAt(k, time) != Light.Green || d < 15f && CrossingBusy(k)) held = false;
                }
            }
            // (A "did not make way" counts only time out of the junctions: in one, and on its crossings, the car may
            // not move over; on a green it drives on through and moves over just after, as the critic asked.)
            bool inBox = !Traffic.OpenRoad(route.axis, route.road, s - route.dir * egoHalfL, s + route.dir * egoHalfL);
            if (held) evHeld += dt;
            if (held && !inBox) { if (evRun < 4f && evRun + dt >= 4f) evNoYield++; evRun += dt; } else if (!held) evRun = 0f;
            return c;
        }
        /// <summary>When and where it last gave up a busy main road and turned right instead, and how often (tests).</summary>
        public float rerouteT = -99f; public int rerouteAt = -1, reroutes;
        public bool CrossingBusy(int k, bool waiting = true)
        {
            if (people == null) return false;
            float zp = World.RoadPos(k) - route.dir * World.WALK, R = World.RoadPos(route.road);
            foreach (var w in people.all)
            {
                if (!w.active) continue;
                float along = route.axis == Axis.NS ? w.z : w.x, across = route.axis == Axis.NS ? w.x : w.z;
                if (Mathf.Abs(along - zp) >= World.WALK_W / 2f + 1.5f || !CanSee(w)) continue;
                float off = Mathf.Abs(across - R);
                if (off < World.HALF + 1f) return true;
                // Or walking up to it on the pavement, under 5 m from the kerb: the car would stand in their way
                // (the critic, round 14: someone about to cross must not find the car's nose on the zebra).
                // (Only someone who crosses there, within the crossing's width: people walking past the corner on
                // the main road's pavement held the car at the line for minutes.)
                if (Mathf.Abs(along - zp) > World.WALK_W / 2f + 0.5f) continue;
                // Walking up to it along the pavement, under 8 m from the kerb, facing across (round 15).
                if (waiting && !w.crosser && !w.stopped && w.speed > 0.1f && off < World.HALF + 8f)
                {
                    float hx = Mathf.Sin(w.heading), hz = Mathf.Cos(w.heading);
                    float toward = (route.axis == Axis.NS ? hx : hz) * Mathf.Sign(R - across);
                    if (toward > 0.7f) return true;
                }
                if (!w.crosser) continue;
                // About to step out: waiting at its kerb with the wait nearly over. (Someone standing there, their
                // face to the road, was taken as walking up to it, and held the car at the line for minutes.)
                if (waiting && (w.state == 0 || w.state == 2) && off < World.HALF + 3f && w.timer > w.wait - 1.5f) return true;
            }
            return false;
        }
        System.Func<Npc, IPose> view;
        /// <summary>Times it rolled up past a side road's line to see round what hid the main road (tests).</summary>
        public int creeps;
        bool creeping;

        /// <summary>From the line of side road junction (i, j): the nearest point each way along the main road, lane
        /// by lane up to 80 m out, the cameras cannot see.</summary>
        void FindUnseen(int i, int j)
        {
            traffic.egoUnseen.Clear();
            Axis major = route.axis == Axis.NS ? Axis.EW : Axis.NS;
            int mroad = major == Axis.NS ? i : j;
            float Jm = major == Axis.NS ? World.RoadPos(j) : World.RoadPos(i), R = World.RoadPos(mroad);
            foreach (int cd in new[] { 1, -1 })
                for (float d = 0f; d <= 80f; d += 2f)
                {
                    float along = Jm - cd * (World.HALF + World.CAR_HALF_L + d);
                    bool hidden = false; float hx = 0f, hz = 0f;
                    // Past the cameras' reach nothing is hidden, only too far to make out: in rain (a tenth less
                    // reach) the far end of the 80 m counted as hidden and the car stood at the edge for minutes.
                    {
                        float x0 = major == Axis.NS ? R : along, z0 = major == Axis.NS ? along : R;
                        if (!perception.InCarReach(this, x0, z0)) break;
                    }
                    foreach (float off in World.LANE_OFFSETS)
                    {
                        float x = major == Axis.NS ? R - cd * off : along, z = major == Axis.NS ? along : R + cd * off;
                        // A car there is hidden only if none of it shows: nose, middle and tail all behind something.
                        bool any = false;
                        foreach (float e in new[] { -2f, 0f, 2f })
                            if (perception.CanSeePoint(this, major == Axis.NS ? x : x + e, major == Axis.NS ? z + e : z, major)) { any = true; break; }
                        if (!any) { hidden = true; hx = x; hz = z; break; }
                    }
                    if (hidden) { traffic.egoUnseen.Add((hx, hz, cd)); break; }
                }
        }
        /// <summary>True when a person drives with the keyboard; manualCommand is then used instead of the autopilot.</summary>
        public bool manual;
        public Command manualCommand;

        // The trained model at the wheel, the autopilot beside it as a safety driver. The model's last answer is
        // put in `modelCommand` (stamped with the time) by whoever runs it; while `modelDrives` and that answer
        // is fresh, it steers and sets the speed, and the autopilot takes the car back for two seconds whenever
        // the model does not brake when it must, does not set off when it could, leaves its lane or its turn, or
        // steers well away from what the autopilot would do. Each time it has to is counted: metres per takeover
        // is how good the model is. What the model asks for is what the car does: nothing of the autopilot's is
        // mixed into it (its acceleration used to be held to the autopilot's + 1, so a model that had never learnt
        // to brake slowed down all the same and scored well: the critic, round 18).
        // `modelAlone`: no safety driver at all (the driving exam can be taken so).
        public bool modelDrives, modelAlone;
        public Command modelCommand, expertCommand;
        public float modelStamp = -99f;
        /// <summary>Takeovers, the kilometres and seconds the model itself drove, the seconds the safety driver had it.</summary>
        public int takeovers; public float modelKm, modelTime, guardTime;
        public float guardT; public string guardWhy = "";
        /// <summary>How far apart the model's steering and acceleration are from the autopilot's (eased over a second):
        /// kept up whether or not the model drives ("shadow mode").</summary>
        public float steerApart, accelApart;
        float steerOff, brakeLate, stillFor, stampSeen = -99f, steerDiff, accelMore, settle; bool guardOwn;
        /// <summary>Takeovers because the model gave no answer in time (it should be none).</summary>
        public int noAnswers;
        /// <summary>The parts of the drive the first models are not asked to do, and the autopilot does for them
        /// (null elsewhere): a siren behind, a DUR or YOL VER sign, the roundabout. One camera looking ahead
        /// cannot see what comes from behind or along the main road, so pictures of those stretches would teach
        /// a model to guess (the critic, round 18). Not counted as takeovers, not trained on, and said on screen.</summary>
        public string ExpertOnly()
        {
            if (stopNow && !modelStops) return "stop command";
            if (sirenBehind < 110f) return "siren behind";
            float s = route.Along(ego.x, ego.z);
            int k = plan.active ? plan.at : -1;
            if (k < 0)
            {
                var stop = route.NextStop(s, -(World.STOP_DIST + World.HALF + 2f * egoHalfL));
                if (stop.cross >= 0 && stop.dist < 35f) k = stop.cross;
            }
            if (k < 0) return null;
            if (Round.On(route.axis, route.road, k) && !modelRound) return "roundabout";
            return !modelSigns && Signals.SideRoad(route.axis, route.road, k, out bool dur) ? (dur ? "DUR sign" : "YOL VER sign") : null;
        }
        /// <summary>Is this reason for the autopilot having the car one of its own parts (ExpertOnly), not a fault of the model's?</summary>
        public static bool OwnPart(string why) => why == "siren behind" || why == "roundabout" || why == "stop command" || why != null && why.EndsWith(" sign");
        /// <summary>Told to stop there and then (the exam's emergency stop): the autopilot brakes as hard as is safe
        /// with a dry or wet road, and stands until this is taken back.</summary>
        public bool stopNow;
        /// <summary>The model is given the word to stop (the planner model is), so stopping on it is the model's to do.</summary>
        public bool modelStops;
        /// <summary>The model is shown a side road's line as the autopilot takes it (where to stop, when it has stood
        /// its second, how far to roll up and look), so DUR and YOL VER are the model's to drive.</summary>
        public bool modelSigns;
        /// <summary>The roundabout is the model's to drive too (its ways in are YOL VER lines, its pace an input).</summary>
        public bool modelRound;
        /// <summary>Seconds the autopilot drove its own parts (ExpertOnly) while the model had the car.</summary>
        public float ownTime;
        public bool ModelHasIt => modelDrives && !manual && guardT <= 0f && time - modelStamp < 0.6f;

        /// <summary>The safety driver's last defence, apart from every rule of the autopilot's: what the car's body is about to
        /// run into, all going on as they are, that braking at 4 m/s² no longer saves it from (null: nothing). Before, the
        /// safety driver saw only what the autopilot sees, and both drove into a car from the side.</summary>
        string AboutToHit()
        {
            if (ego.v < 1.5f) return null;
            float k = Mathf.Tan(Mathf.Clamp(lastCommand.steer, -0.6f, 0.6f)) / 2.9f, x = ego.x, z = ego.z, h = ego.heading, u = ego.v;
            for (float t = 0f; t < 1.5f && u > 0.5f; t += 0.1f)
            {
                float sn = Mathf.Sin(h), cs = Mathf.Cos(h);
                bool Ahead(float ox, float oz) => ox * sn + oz * cs > 1f;
                foreach (var n in traffic.everything)
                {
                    // (One slowing goes on slowing: an oncoming car letting this one turn left was taken as about to be hit.)
                    float on = n.braking ? Mathf.Min(n.V * t - 0.75f * t * t, n.V * n.V / 3f) : n.V * t;
                    if (n.braking && t > n.V / 1.5f) on = n.V * n.V / 3f;
                    float fx = n.x + Mathf.Sin(n.heading) * on, fz = n.z + Mathf.Cos(n.heading) * on;
                    if (Mathf.Abs(fx - x) > 14f || Mathf.Abs(fz - z) > 14f || !Ahead(fx - x, fz - z)) continue;
                    if (World.Overlap(x, z, h, egoHalfL, egoHalfW, fx, fz, n.heading, n.halfL, n.halfW)) return t > 0f ? $"kind {n.kind}{(n.still ? " still" : "")}" : null;
                }
                if (people != null)
                    foreach (var w in people.all)
                    {
                        if (!w.active || Mathf.Abs(w.x - x) > 9f || Mathf.Abs(w.z - z) > 9f) continue;
                        float go = w.OnCrossing && !w.stopped && w.carWait <= 0f ? w.speed * t * (w.state == 1 ? 1f : -1f) / w.len : 0f;
                        float ox = w.x + (w.bx - w.ax) * go - x, oz = w.z + (w.bz - w.az) * go - z, fwd = ox * sn + oz * cs;
                        if (fwd > 1f && fwd < egoHalfL + Walkers.RADIUS && Mathf.Abs(ox * cs - oz * sn) < egoHalfW + Walkers.RADIUS) return t > 0f ? "a person" : null;
                    }
                u -= 0.4f; h += k * u * 0.1f; x += Mathf.Sin(h) * u * 0.1f; z += Mathf.Cos(h) * u * 0.1f;
            }
            return null;
        }
        /// <summary>How often the autopilot, driving, was about to hit something and not braking hard: its blind spots (tests).</summary>
        public int blindMoments; public string blindWhat = ""; bool wasBlind;

        Command ModelOrExpert(Command expert, float dt)
        {
            expertCommand = expert;
            bool fresh = time - modelStamp < 0.6f;
            // The model is compared with the autopilot at the moment it answered, not through the fifth of a second
            // its answer then stands: into a turn the autopilot's wheel goes from 0 to full lock in one step, and a
            // model giving the autopilot's own answers was taken over from for "steering away" (so were late
            // brakings that were one look late).
            if (fresh && modelStamp != stampSeen) { stampSeen = modelStamp; steerDiff = Mathf.Abs(modelCommand.steer - expert.steer); accelMore = modelCommand.accel - expert.accel; }
            if (fresh)
            {
                float k = 1f - Mathf.Exp(-dt / 1f);
                steerApart = Mathf.Lerp(steerApart, steerDiff, k);
                accelApart = Mathf.Lerp(accelApart, Mathf.Abs(accelMore), k);
            }
            if (!modelDrives)
            {
                string hit = expert.accel > -4f && !expert.reverse ? AboutToHit() : null;
                if (hit != null && !wasBlind) { blindMoments++; blindWhat = FormattableString.Invariant($"{hit} t={time:0.0} at ({ego.x:0.0},{ego.z:0.0}) v {ego.v:0.0} asked {expert.accel:0.0}"); }
                wasBlind = hit != null; return expert;
            }
            float s = route.Along(ego.x, ego.z);
            string why = null; bool last = false;
            if (!fresh) why = "no answer from the model";
            else if (backingUp || expert.reverse) why = "backing up";
            else if (!modelAlone && ExpertOnly() is string own) { why = own; ownTime += dt; }
            else
            {
                // Not braking: asking for 1.5 m/s² more than the autopilot while it brakes, for 0.4 s; at once
                // when it brakes hard. (It was "the autopilot below -2.5": late, the critic said, and it was.)
                bool more = accelMore > 1.5f;
                brakeLate = more && expert.accel < -1f ? brakeLate + dt : 0f;
                // Not moving: the way clear (the autopilot would pull away) and the car standing for 4 s. A model
                // given its own speed to look at learns "standing, so stand"; that was no fault before.
                stillFor = expert.accel > 0.5f && Mathf.Abs(ego.v) < 0.5f ? stillFor + dt : 0f;
                steerOff = Mathf.Lerp(steerOff, steerDiff, 1f - Mathf.Exp(-dt / 0.4f));
                // Steering away: by what it does to the car, 2 m/s² sideways more than the autopilot's (wheelbase
                // 2.9 m), so less lock at speed; never under 0.05 rad (the model's own noise) nor over 0.3 (0.2 in a turn).
                // (In a turn 0.3 flat: there the wheel goes to full lock in one step, a look late is 0.2 of it, and
                // the turn's own curve is what the car is held to.)
                float lock_ = plan.active ? 0.3f : Mathf.Clamp(2f * 2.9f / Mathf.Max(1f, ego.v * ego.v), 0.05f, 0.3f);
                // (Moving over a lane, and for 3 s after it or a turn, the car is behind the line drawn for it, the
                // autopilot's too, by a metre and more: then it is held to the two lanes it is between.)
                settle = route.Changing || plan.active ? 3f : Mathf.Max(0f, settle - dt);
                // (Where it will be in 0.7 s as it is heading, too: 0.8 m off the kerb lane's middle is the car's side
                // on the kerb line already, and one drifting at 5 degrees was into a post there before it was 0.8 off.)
                float across = route.Across(ego.x, ego.z), c0 = LaneCentre(0), c1 = LaneCentre(1);
                float soon = across + 0.7f * ego.v * (route.axis == Axis.NS ? Mathf.Sin(ego.heading) : Mathf.Cos(ego.heading));
                bool Out(float a) => settle > 0f ? a < Mathf.Min(c0, c1) - 0.8f || a > Mathf.Max(c0, c1) + 0.8f : Mathf.Abs(a - route.CentreAt(s)) > 0.8f;
                bool outOfLane = Out(across) || Out(soon);
                // (Hard braking: after a quarter of a second, one look of the model's and a little. "At once" took
                // the car from a model giving the autopilot's own answers, each a fifth of a second old.)
                // Too fast for the turn coming up: more than can be shed by its start at 3 m/s² (the autopilot comes
                // down to it at 1.5). Left to the rule above, a model that never slows was given the car back every
                // two seconds, reached the turn at 25 km/h, went past it and into a wall.
                bool hot = false;
                if (plan.turn != 0 && plan.at >= 0 && !plan.active)
                {
                    float entry = (route.Along(plan.p0.x, plan.p0.y) - s) * route.dir, turnV = plan.turn > 0 ? 4f : 6f;
                    hot = entry > -3f && entry < 40f && ego.v > Mathf.Sqrt(turnV * turnV + 6f * Mathf.Max(0f, entry - 2f)) + 0.5f;
                }
                if (!modelAlone && AboutToHit() != null) { why = "about to hit"; last = true; }
                else if (hot) why = "too fast for the turn";
                else if (brakeLate > (expert.accel < -4f ? 0.25f : 0.4f)) why = "not braking";
                else if (stillFor > 4f) why = "not moving";
                // Out of its lane: 0.8 m off the middle is a wheel on the line. In a turn 1.6 m off its curve: the
                // autopilot itself runs up to 0.87 m off it as drawn.
                else if (!plan.active && outOfLane) why = "leaving its lane";
                else if (plan.active && Autopilot.OffTurn(plan, ego.x, ego.z) > 1.6f) why = "leaving its turn";
                else if (steerOff > lock_) why = "steering away";
            }
            if (modelAlone && why != "no answer from the model" && why != "backing up") why = null;
            bool counted = why != null && why != "backing up" && !OwnPart(why);
            if (why != null)
            {
                // (Counted when it is taken from the model: not while the safety driver already has it, and
                // not for backing up or the autopilot's own parts, which the model was never taught.)
                // (No answer: counted once the model has answered at all, not while it is still loading.)
                if ((guardT <= 0f || guardOwn) && counted && (fresh || stampSeen > -90f)) { takeovers++; if (!fresh) noAnswers++; }
                if (guardT <= 0f || guardOwn && counted) guardWhy = why;
                // (After a fault the autopilot keeps the car 2 s; after a part of its own, half a second, and that
                // time is its own too: it was booked as taken from the model.)
                guardOwn = !counted;
                guardT = counted ? 2f : 0.5f; steerOff = 0f; brakeLate = 0f; stillFor = 0f;
            }
            else guardT = Mathf.Max(0f, guardT - dt);
            if (guardT > 0f)
            {
                if (!guardOwn) guardTime += dt; else if (why == null) ownTime += dt;
                if (last || !modelAlone && expert.accel > -4f && !expert.reverse && AboutToHit() != null) expert.accel = -9f;
                return expert;
            }
            modelTime += dt; modelKm += Mathf.Abs(ego.v) * dt / 1000f;
            return new Command { steer = Mathf.Clamp(modelCommand.steer, -0.6f, 0.6f), accel = Mathf.Clamp(modelCommand.accel, -9f, 3f) };
        }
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
            // Static, so cleared here (a new simulation was let go at a DUR line it had never stopped at).
            Signals.EgoGoI = Signals.EgoGoJ = -1; Autopilot.SideLineReady = false; Signals.EgoCourtesyI = Signals.EgoCourtesyJ = -1;
            Autopilot.SideCreep = 0f;
            // And what the autopilot is handed each step by the simulation that is driving: until this one's first
            // step those were still the last one's (its clock, how far it saw in its weather, its people and its
            // tracked cars), so a drive came out differently after another drive in the same process than alone.
            Signals.Now = 0f; Autopilot.SightReach = 999f; Autopilot.Seen = null; Autopilot.Caution = null; Autopilot.LaneBlocked = null; Autopilot.View = null;
            obstacles.AddRange(World.Kiosks());
            // The web simulator starts here: right-hand lane of the third north-south road.
            PlaceEgo(World.RoadPos(2) - World.LANE_OFFSETS[0], World.RoadPos(2) + 25f, 0f);
            bool usual = trafficSeed == 42 && pilotSeed == 7;
            traffic = new Traffic(new Rng(trafficSeed), 2, ego, usual ? 0u : trafficSeed, !usual);
            rnd = new Rng(pilotSeed);
            turnRnd = new Rng(usual ? 5521u : pilotSeed * 2654435761u + 5521u);
            route = new Route { axis = Axis.NS, road = 2, dir = 1, lane = 0 };
        }

        /// <summary>A person at the wheel: which road, way and lane the car is on is read from where it is and how
        /// it points, so the lights, the signs and who gives way are counted for them as for the autopilot (the
        /// driving exam marks by those counts), and the autopilot, given the wheel back, goes on from where the
        /// person left the car (it used to make for the road it had last driven itself). In a junction, across
        /// the road or off it: as it last was.</summary>
        void TrackManual(float dt)
        {
            int ns = -1, ew = -1;
            for (int k = 0; k < World.N_ROADS; k++)
            {
                if (Mathf.Abs(ego.x - World.RoadPos(k)) < World.HALF) ns = k;
                if (Mathf.Abs(ego.z - World.RoadPos(k)) < World.HALF) ew = k;
            }
            if (ns >= 0 != ew >= 0)
            {
                var axis = ns >= 0 ? Axis.NS : Axis.EW;
                float f = axis == Axis.NS ? Mathf.Cos(ego.heading) : Mathf.Sin(ego.heading);
                if (Mathf.Abs(f) > 0.7f)
                {
                    int road = ns >= 0 ? ns : ew, dir = f > 0f ? 1 : -1;
                    if (axis != route.axis || road != route.road || dir != route.dir)
                    {
                        route = new Route { axis = axis, road = road, dir = dir, lane = route.lane };
                        lineCross = -1; egoLineWait = 0f;
                        plan.at = -1; plan.turn = 0; plan.active = false; plan.go = false;
                        backingUp = false; stuckFor = 0f; laneHold = 0f;
                        Signals.EgoGoI = Signals.EgoGoJ = -1; egoGoK = -1; traffic.egoArriveT = -1f;
                    }
                    float across = route.Across(ego.x, ego.z);
                    route.lane = Mathf.Abs(across - LaneCentre(0)) <= Mathf.Abs(across - LaneCentre(1)) ? 0 : 1;
                    route.changeLen = 0f;
                }
            }
            // The full stop at a DUR line is counted here: the autopilot's own count is part of its waiting there.
            // (As the autopilot's: one stop of a full second, the nose within 3 m of the line. It was any standing
            // added up from 12 m before it: a second's stop 11 m back, then rolling over the line, passed. Up to a
            // metre over the line the stop still counts, as a fault of its own: `durOver`.)
            var stop = route.NextStop(route.Along(ego.x, ego.z), -(World.STOP_DIST - World.HALF) - 0.5f);
            bool dur = false;
            bool side = stop.cross >= 0 && stop.dist < 3f && Signals.SideRoad(route.axis, route.road, stop.cross, out dur);
            if (!side) { egoLineWait = 0f; durRan = false; }
            else if (egoLineWait < 1f)
            {
                egoLineWait = Mathf.Abs(ego.v) < 0.3f && stop.dist > -1f ? egoLineWait + dt : 0f;
                if (egoLineWait >= 1f && stop.dist < -0.2f) durOver++;
                if (dur && stop.dist <= -1f && !durRan) { durRan = true; durRuns++; }
            }
        }

        /// <summary>A person's full stops made with the nose over a DUR line (up to a metre).</summary>
        public int durOver; bool durRan;

        float stepDt = 1f / 60f;
        public void Step(float dt)
        {
            stepDt = dt;
            foreach (var n in traffic.npcs) { n.pace += ((n.v - n.vWas) / dt - n.pace) * (1f - Mathf.Exp(-dt / 0.25f)); n.vWas = n.v; }
            time += dt;
            if (manual)
            {
                // Off the city, or on the far side of a building: put the car back on a road.
                if (Mathf.Abs(ego.x) > World.HI + 40f || Mathf.Abs(ego.z) > World.HI + 40f) Respawn();
                lastCommand = manualCommand;
                TrackManual(dt);
                YieldToSiren(manualCommand, dt); // (only its counting: a person holding an ambulance up is marked as the autopilot is)
            }
            else
            {
                if (route.PastEnd(ego)) Respawn();
                PlanEgoTurn();
                EgoLanes(dt);
                Autopilot.Seen = CanSee;
                Autopilot.SightReach = Mathf.Min(sightPeople, sightAnimals);
                Autopilot.Caution = Caution;
                Autopilot.LaneBlocked = (ax, rd, dr, ln, from) =>
                {
                    foreach (var b in traffic.blockers)
                        if (b.axis == ax && b.road == rd && b.dir == dr && b.lane == ln)
                        {
                            float d = (b.s - from) * dr - b.halfL;
                            if (d > -b.halfL * 2f && d < 50f) return true; // (at 35 roadworks 35 m on were missed: no room left to move over before them)
                        }
                    return false;
                };
                Autopilot.View = DriveOnPerception ? view ??= (n => { var tr = perception.Of(n); return tr == null ? null : new Pose(tr.x, tr.z, tr.heading, tr.v); }) : null;
                EgoSideRoad(dt); EgoCourtesy();
                lastCommand = backingUp ? BackUp() : Arrive(Autopilot.Expert(ego, route, traffic.everything, time, people, plan));
                if (!backingUp) lastCommand = YieldToSiren(lastCommand, dt);
                // A short swing across, begun at walking pace round something standing, is driven at the pace it was
                // laid out for (7 m at 2.8 m/s, 10 m at 4): gathering speed in it the car was at 16 km/h half way, the
                // steering behind, and stood a hand from the corner of the roadworks for 75 s, the queue behind it.
                if (!backingUp && route.Changing && route.changeLen < 12f)
                    lastCommand.accel = Mathf.Min(lastCommand.accel, Idm.Follow(ego.v, route.changeLen / 2.5f, float.PositiveInfinity, 0f));
                if (stopNow && !backingUp) lastCommand.accel = Mathf.Min(lastCommand.accel, ego.v > 0.1f ? -7.5f : -3f);
                lastCommand = ModelOrExpert(lastCommand, dt);
            }
            prevX = ego.x; prevZ = ego.z; prevHeading = ego.heading;
            ego.Update(dt, lastCommand);
            if (!manual) FollowTurn(dt);
            bool leftWaiting = !manual && plan.turn < 0 && !plan.active && plan.at >= 0 && (route.Along(plan.p0.x, plan.p0.y) - route.Along(ego.x, ego.z)) * route.dir < 25f;
            traffic.egoLeftAt = leftWaiting ? plan.at : -1; traffic.egoLeftAxis = route.axis; traffic.egoLeftRoad = route.road; traffic.egoLeftDir = route.dir; traffic.egoLeftWait = plan.waited;
            traffic.egoRoute = route; traffic.egoKnown = true; traffic.egoTurnAt = plan.at; traffic.egoTurn = plan.turn;
            traffic.Update(dt, time, ego);
            people?.Update(time);
            Collide();
            Kerbs();
            perception.Update(this, dt);

            // A red run: the front crossing the stop line while the light is red (not moving off on red from just
            // past it, having crossed on green and stopped there for the way ahead to clear).
            var stop = route.NextStop(route.Along(ego.x, ego.z), -2f);
            bool crossed = stop.cross >= 0 && stop.cross == lineCross && lineDist > 0f && stop.dist <= 0f;
            if (crossed) { lineK = stop.cross; lineT = time; lineLight = route.LightAt(stop.cross, time); }
            // Over a DUR line without the full stop of a second.
            // (A person's is counted in TrackManual: a metre over the line without it.)
            if (crossed && !manual && Signals.SideRoad(route.axis, route.road, stop.cross, out bool durHere) && durHere && egoLineWait < 1f) durRuns++;
            lineCross = stop.cross; lineDist = stop.dist;
            // (A side road's line with no lights is counted by the DUR and priority counters, not as a red.)
            if (crossed && route.LightAt(stop.cross, time) == Light.Red && !Signals.SideRoad(route.axis, route.road, stop.cross, out _))
            {
                string key = route.axis + ":" + route.road + ":" + stop.cross + ":" + route.dir;
                if (key != lastRedKey) { redRuns++; lastRedKey = key; }
            }
            // Or the front into the junction itself on red, going straight (past the line on green, stopped, then on
            // into the junction once it had turned red: the line check above never saw that).
            float sAlong = route.Along(ego.x, ego.z);
            int edgeNow = -1;
            for (int k = 0; k < World.N_ROADS; k++)
            {
                float d = (World.RoadPos(k) - route.dir * World.HALF - sAlong) * route.dir - egoHalfL;
                if (d <= 0f && d > -1.5f) edgeNow = k;
            }
            // (Not one that crossed its line on yellow a moment ago and is clearing the junction: that is the rule.)
            bool clearing = edgeNow == lineK && lineLight != Light.Red && time - lineT < 2.5f;
            // Into a junction with no lights from its side road with something on the main road close (2 s from it).
            if (edgeNow >= 0 && edgeNow != edgeLast && Round.On(route.axis, route.road, edgeNow)
                && !traffic.RingClear(this, ego, route.axis, route.dir, plan.at == edgeNow ? plan.turn : 0, strict: true)) roundRuns++;
            // (Turning out of it too: to the right, in front of one coming from the left, on the half it joins.)
            bool turnsHere = plan.turn != 0 && plan.at == edgeNow;
            if (edgeNow >= 0 && edgeNow != edgeLast && (!plan.active || turnsHere) && Signals.SideRoad(route.axis, route.road, edgeNow, out _) && !Round.On(route.axis, route.road, edgeNow))
            {
                int pi = route.axis == Axis.NS ? route.road : edgeNow, pj = route.axis == Axis.NS ? edgeNow : route.road;
                Axis major = route.axis == Axis.NS ? Axis.EW : Axis.NS;
                int mRoad = major == Axis.NS ? pi : pj; float J = major == Axis.NS ? World.RoadPos(pj) : World.RoadPos(pi);
                int nearDir = route.axis == Axis.NS ? -route.dir : route.dir;
                foreach (var o in traffic.npcs)
                {
                    if (o.turning || o.axis != major || o.road != mRoad || o.v < 2f) continue;
                    if (turnsHere && plan.turn > 0 && o.dir != nearDir) continue;
                    float d = (J - o.s) * o.dir - World.HALF - o.halfL;
                    if (d > -0.5f && d / o.v < 2f) { priorityRuns++; break; }
                }
            }
            // (A person driving out of a side road with no lights is never "let go" as the autopilot is, so its light
            // reads red for them always: theirs is counted by the DUR and give-way counts alone.)
            if (edgeNow >= 0 && edgeNow != edgeLast && !clearing && !(plan.turn != 0 && plan.at == edgeNow) && !plan.active && route.LightAt(edgeNow, time) == Light.Red
                && !(manual && Signals.SideRoad(route.axis, route.road, edgeNow, out _)))
            {
                string key = route.axis + ":" + route.road + ":" + edgeNow + ":" + route.dir;
                if (key != lastRedKey) { redRuns++; lastRedKey = key; }
            }
            edgeLast = edgeNow;
            afterStep?.Invoke(dt);
        }
        /// <summary>Called at the end of every step (the driving exam marks the drive from here).</summary>
        public System.Action<float> afterStep;
        int edgeLast = -1, lineK = -1; float lineT = -99f; Light lineLight = Light.Red;

        public void PlaceEgo(float x, float z, float h, float speed = 0f)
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
        bool touching;
        /// <summary>Contacts begun at over 0.3 m/s, crashes or not (a crash is one over 1.5 m/s).</summary>
        public int touches; public string lastTouchWhat; public float lastTouchSpeed;

        /// <summary>How far the car's centre at (x, z) is from the nearest car, thing or person it overlaps now.</summary>
        float Apart(float x, float z)
        {
            float best = float.MaxValue;
            foreach (var n in traffic.everything)
                if (World.Overlap(ego.x, ego.z, ego.heading, egoHalfL + 0.3f, egoHalfW + 0.3f, n.x, n.z, n.heading, n.halfL, n.halfW))
                    best = Mathf.Min(best, (new Vector2(x - n.x, z - n.z)).magnitude);
            if (people != null)
                foreach (var w in people.all)
                    if (w.active && World.Overlap(ego.x, ego.z, ego.heading, egoHalfL + 0.3f, egoHalfW + 0.3f, w.x, w.z, 0f, Walkers.RADIUS, Walkers.RADIUS))
                        best = Mathf.Min(best, (new Vector2(x - w.x, z - w.z)).magnitude);
            return best == float.MaxValue ? 0f : best;
        }

        bool Touches(float x, float z, float heading)
        {
            var keep = lastBlocked;
            bool hit = Blocked(x, z, heading) != null;
            lastBlocked = keep;
            if (!hit)
                foreach (var n in traffic.everything)
                    if (World.Overlap(x, z, heading, egoHalfL, egoHalfW, n.x, n.z, n.heading, n.halfL, n.halfW)) { hit = true; break; }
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
                foreach (var n in traffic.everything)
                    if (World.Overlap(ego.x, ego.z, ego.heading, egoHalfL, egoHalfW, n.x, n.z, n.heading, n.halfL, n.halfW))
                    {
                        what = n.kind == Npc.WORKS ? "the roadworks" : n.kind == Npc.VAN ? "a parked van" : n.Bike ? "a cyclist" : n.Moto ? "a motorbike" : n.Bus ? "a bus" : "a car";
                        n.v = 0f;
                        break;
                    }
            if (what == null && people != null)
                foreach (var w in people.all)
                    if (w.active && World.Overlap(ego.x, ego.z, ego.heading, egoHalfL, egoHalfW, w.x, w.z, 0f, Walkers.RADIUS, Walkers.RADIUS))
                    {
                        // Walked into the car standing still (an animal running out blind): not hit, it goes on.
                        // Frozen there as if hit, it held the car for good.
                        if (Mathf.Abs(ego.v) < 0.3f && !w.stopped) continue;
                        what = w.Dog ? "a dog" : w.Cat ? "a cat" : "a person";
                        w.stopped = true; w.stoppedAt = time;
                        break;
                    }
            if (what == null) { touching = false; return; }
            if (!touching && Mathf.Abs(ego.v) > 0.3f) { touches++; lastTouchWhat = what; lastTouchSpeed = ego.v; }
            touching = true;
            // Already against it before this step: let the car move off it (it froze there for good otherwise: no
            // pose, backing out included, was free). Moving off means its centre ends up further from the thing's.
            if (Touches(prevX, prevZ, prevHeading) && Apart(prevX, prevZ) < Apart(ego.x, ego.z)) return;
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
            // Past a bus standing at its stop: at 15 km/h from 25 m before its front, someone off it may step out in front of it.
            foreach (var b in traffic.npcs)
            {
                if (!b.Bus || b.dwell <= 0f || b.axis != r.axis || b.road != r.road || b.dir != r.dir) continue;
                float front = (r.Along(b.x, b.z) - s) * r.dir + b.halfL - World.CAR_HALF_L; // its front ahead of ours
                // Round its front corner at 10 km/h and a hand further from it: someone who got off walks round the
                // front of the bus and is hidden by it until they are two steps into the road. At 15 the car stopped
                // 0.9 m from one, braking as hard as it can.
                if (front > -1f && front < 25f)
                    return (Mathf.Min(Autopilot.BUS_PASS_SPEED, Mathf.Sqrt(2.8f * 2.8f + 3f * Mathf.Max(0f, front - 4f))), r.lane != b.lane ? Autopilot.CAUTION_SHIFT : 0f);
                // (Coming up to it: down to that speed at 1.5 m/s², not all at once at 25 m.)
                if (front >= 25f && front < 80f) return (Mathf.Sqrt(Autopilot.BUS_PASS_SPEED * Autopilot.BUS_PASS_SPEED + 3f * (front - 25f)), 0f);
            }
            if (r.lane != 1) return (float.PositiveInfinity, 0f);
            float centre = r.LaneCentre();
            float kerb = Mathf.Sign(r.Across(r.Point(s, -1f).x, r.Point(s, -1f).y) - centre); // the side the bays are on
            float row = float.PositiveInfinity; // metres to the first one beside its way
            foreach (var o in obstacles)
            {
                // Car sized: 3.5 m or more along the road, 1.5 m or more across (posts and trees are smaller).
                float along = r.axis == Axis.NS ? o.height : o.width, across = r.axis == Axis.NS ? o.width : o.height;
                if (along < 3.5f || across < 1.5f || along > 7f) continue;
                float off = (r.Across(o.center.x, o.center.y) - centre) * kerb;
                float ahead = (r.Along(o.center.x, o.center.y) - s) * r.dir;
                if (off > 2f && off < 4f && ahead > -4f && ahead < row) row = ahead;
            }
            // (Down to that speed at 1.5 m/s² on the way to the row: all at once at 20 m, it braked at 3.5.)
            float past = Mathf.Sqrt(Autopilot.ParkedSpeed * Autopilot.ParkedSpeed + 3f * Mathf.Max(0f, row - 12f));
            if (row >= 20f) return (row < 60f ? past : float.PositiveInfinity, 0f);
            // Past parked cars always a little off the row: someone stepping out shows sooner. Slower only with people about.
            if (people == null) return (Autopilot.ParkedSpeed, Autopilot.CAUTION_SHIFT);
            foreach (var w in people.all)
            {
                if (!w.active) continue;
                float off = (r.Across(w.x, w.z) - centre) * kerb;
                float ahead = (r.Along(w.x, w.z) - s) * r.dir;
                if (off > -1f && off < 9f && ahead > 0f && ahead < 25f && CanSee(w, true)) return (Mathf.Min(Autopilot.CAUTION_SPEED, Autopilot.ParkedSpeed), Autopilot.CAUTION_SHIFT);
            }
            return (past, Autopilot.CAUTION_SHIFT);
        }

        /// <summary>Whether the driver can see the person. overCars: a standing adult's head shows over a
        /// parked saloon, so for noticing people about, car-sized things hide no one.</summary>
        public bool CanSee(Walkers.Walker w) => CanSee(w, false);
        /// <summary>How far the car's cameras make out a person and an animal: by day as far as it cares; at night
        /// only as far as the headlights and street lamps show them, a dark dog least; in rain less again.</summary>
        public float sightPeople = 999f, sightAnimals = 999f;
        public void SetSight(bool night, bool rain)
        {
            sightPeople = night ? (rain ? 34f : 42f) : rain ? 55f : 999f;
            ego.maxDecel = rain ? 7f : 9.5f;
            sightAnimals = night ? (rain ? 18f : 22f) : rain ? 32f : 999f;
            // Cars are made out as far in rain as in the dry for now: at a tenth less reach one DUR case let
            // the car go 16 m back and it ran into a car crossing on the main road (round 13, to look into).
            perception.carVisibility = 1f;
            // People, cyclists and things on the road. (The game alone set this, so tests and lessons without Unity saw as far at night and in
            // rain as by day. Night and rain together is only in the tests.)
            perception.visibility = night ? (rain ? 0.5f : 0.7f) : rain ? 0.6f : 1f;
        }

        public bool CanSee(Walkers.Walker w, bool overCars)
        {
            float sn = Mathf.Sin(ego.heading), cs = Mathf.Cos(ego.heading);
            float reach = w.animal != 0 ? sightAnimals : sightPeople;
            if ((w.x - ego.x) * (w.x - ego.x) + (w.z - ego.z) * (w.z - ego.z) > reach * reach) return false;
            float ax = ego.x + sn * 0.3f + cs * 0.35f, az = ego.z + cs * 0.3f - sn * 0.35f; // the driver sits left of centre
            float bx = w.x, bz = w.z;
            float minX = Mathf.Min(ax, bx), maxX = Mathf.Max(ax, bx), minZ = Mathf.Min(az, bz), maxZ = Mathf.Max(az, bz);
            foreach (var r in obstacles)
            {
                if (r.xMax < minX || r.xMin > maxX || r.yMax < minZ || r.yMin > maxZ) continue;
                if (r.width < 0.3f && r.height < 0.3f) continue; // thin posts hide no one
                if (overCars && !w.child && w.animal == 0 && Mathf.Max(r.width, r.height) < 7f && Mathf.Min(r.width, r.height) < 2.6f) continue;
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
            // A bus or a van hides whoever is behind it (a saloon only a child: the adult's head shows over it).
            foreach (var n in traffic.everything)
            {
                if (n.halfL < 2.6f || n.turning) continue;
                if ((n.x - ax) * (n.x - ax) + (n.z - az) * (n.z - az) > 60f * 60f) continue;
                float hx = n.axis == Axis.NS ? n.halfW : n.halfL, hz = n.axis == Axis.NS ? n.halfL : n.halfW;
                var box = new Rect(n.x - hx, n.z - hz, 2f * hx, 2f * hz);
                if (box.Contains(new Vector2(bx, bz)) || box.Contains(new Vector2(ax, az))) continue;
                if (SegmentCrosses(ax, az, bx, bz, box)) return false;
            }
            return true;
        }

        /// <summary>Does a bus or a van stand between these two points (not the thing itself)? `lane`: the point is on a lane of
        /// a road that way, and one standing in that same lane does not count: whoever is behind it there cannot come
        /// through it, and comes past it in the next lane, where the car looks too.</summary>
        public bool BehindBus(float ax, float az, float x, float z, Npc self, Axis? lane = null)
        {
            foreach (var n in traffic.everything)
            {
                if (n == self || n.halfL < 2.6f || n.turning || (n.x - ax) * (n.x - ax) + (n.z - az) * (n.z - az) > 60f * 60f) continue;
                if (lane == n.axis && Mathf.Abs(lane == Axis.NS ? n.x - x : n.z - z) < 1.2f) continue;
                float hx = n.axis == Axis.NS ? n.halfW : n.halfL, hz = n.axis == Axis.NS ? n.halfL : n.halfW;
                var box = new Rect(n.x - hx, n.z - hz, 2f * hx, 2f * hz);
                if (!box.Contains(new Vector2(x, z)) && !box.Contains(new Vector2(ax, az)) && SegmentCrosses(ax, az, x, z, box)) return true;
            }
            return false;
        }

        static bool SegmentCrosses(float ax, float az, float bx, float bz, Rect r)
        {
            float t0 = 0f, t1 = 1f, dx = bx - ax, dz = bz - az;
            foreach (var (p, q) in new[] { (-dx, ax - r.xMin), (dx, r.xMax - ax), (-dz, az - r.yMin), (dz, r.yMax - az) })
            {
                if (Mathf.Abs(p) < 1e-6f) { if (q < 0f) return false; continue; }
                float t = q / p;
                if (p < 0f) { if (t > t1) return false; if (t > t0) t0 = t; }
                else { if (t < t0) return false; if (t < t1) t1 = t; }
            }
            return t0 < t1;
        }

        /// <summary>Something at (x, z) a walker would walk into: 0 nothing, 1 a car moving (or roadworks), 2 a car standing.</summary>
        public int CarAt(float x, float z)
        {
            int at = 0;
            if (World.Overlap(ego.x, ego.z, ego.heading, egoHalfL, egoHalfW, x, z, 0f, 0.3f, 0.3f)) at = Mathf.Abs(ego.v) < 0.3f ? 2 : 1;
            foreach (var n in traffic.everything)
                if (Mathf.Abs(n.x - x) < 8f && Mathf.Abs(n.z - z) < 8f && World.Overlap(n.x, n.z, n.heading, n.halfL, n.halfW, x, z, 0f, 0.3f, 0.3f))
                    at = Mathf.Max(at, n.kind != Npc.WORKS && Mathf.Abs(n.v) < 0.3f ? 2 : 1);
            return at;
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
                if (w.animal != 0) return d > v * v / 10f + 0.6f * v + 2f;   // an animal: when it could only just stop
                return d > v * v / 6f + v + 3f;
            }
            if (!Safe(ego)) return false;
            foreach (var n in traffic.npcs) if (!Safe(n)) return false;
            return true;
        }

        /// <summary>The ego's turns: decided 70 m before each junction (in time to change into the lane for it), right
        /// or left three times in ten each; off in tests that need it straight.</summary>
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
                if (toJ < World.HALF + 6f || toJ > 70f || k == plan.at) continue;
                int turn;
                // (Set off so near the junction that there is no changing lanes any more: a way that this lane has.)
                if (hasDest) turn = BestTurn(JunctionAt(route, k), Fwd(route), NEAR_ON && toJ < World.STOP_DIST + egoHalfL + 15f ? route.lane : -1, Round.On(route.axis, route.road, k));
                else { float pick = turnRnd.Next(); turn = pick < 0.3f ? 1 : pick < 0.6f ? -1 : 0; if (!StaysIn(route, k, turn)) turn = Instead(k, route.lane); }
                Autopilot.PlanTurn(plan, route, k, turn);
                if (turn != 0) turnsPlanned++;
                noChange = "";
            }
        }

        // ---- Navigation. A destination anywhere on the city's roads; at each junction the car takes the way that
        // leaves the least road to drive (the roads make a full grid, so that is the grid distance from the next
        // junction), keeping straight on when two ways are as short. With none set (autoDest) the car picks one
        // itself, somewhere else in the city, so no two drives take the same streets.
        public bool hasDest, autoDest = true; public Axis destAxis; public int destRoad; public float destS;
        public int arrivals; public float arrivedAt = -100f;
        /// <summary>The destination, in simulator x/z.</summary>
        public Vector2 Dest => destAxis == Axis.NS ? new Vector2(World.RoadPos(destRoad), destS) : new Vector2(destS, World.RoadPos(destRoad));

        static Vector2 Fwd(Route r) => r.axis == Axis.NS ? new Vector2(0f, r.dir) : new Vector2(r.dir, 0f);
        static Vector2 JunctionAt(Route r, int k) => r.axis == Axis.NS ? new Vector2(World.RoadPos(r.road), World.RoadPos(k)) : new Vector2(World.RoadPos(k), World.RoadPos(r.road));
        static Vector2 TurnDir(Vector2 f, int turn) { var right = new Vector2(-f.y, f.x); return turn == 0 ? f : turn > 0 ? right : -right; }

        /// <summary>Sets the destination: the point on the city's roads nearest (x, z), clear of the junctions.</summary>
        public void SetDestination(float x, float z)
        {
            float best = float.MaxValue;
            for (int k = 0; k < World.N_ROADS; k++)
            {
                float dNS = Mathf.Abs(x - World.RoadPos(k)), dEW = Mathf.Abs(z - World.RoadPos(k));
                if (dNS < best) { best = dNS; destAxis = Axis.NS; destRoad = k; destS = z; }
                if (dEW < best) { best = dEW; destAxis = Axis.EW; destRoad = k; destS = x; }
            }
            destS = Mathf.Clamp(destS, World.HALF + 10f, World.CITY - World.HALF - 10f);
            int seg = Mathf.FloorToInt(destS / World.PITCH);
            // Clear of the crossings: the car stops with its front 1.5 m past the spot, so at 10 m past the junction's
            // mouth its tail stood on the crossing beyond it while it waited there; nor on a mid-block zebra.
            float lo = World.RoadPos(seg) + World.HALF + 15f, hi = World.RoadPos(seg + 1) - World.HALF - 10f;
            destS = Mathf.Clamp(destS, lo, hi);
            if (World.MidZebra(destAxis, destRoad, seg) && Mathf.Abs(destS - World.ZebraPos(seg)) < 9f)
                destS = World.ZebraPos(seg) + (destS < World.ZebraPos(seg) ? -9f : 9f);
            hasDest = true;
            if (!plan.active) { plan.at = -1; plan.turn = 0; plan.go = false; } // decide the next junction again
        }

        public void ClearDestination() { hasDest = false; if (!plan.active) { plan.at = -1; plan.turn = 0; } }

        /// <summary>Road left to drive from junction J leaving in direction d: to the destination if it is on the
        /// stretch to the next junction, else one stretch plus the grid distance from there.</summary>
        float CostFrom(Vector2 J, Vector2 d)
        {
            var D = Dest; var N = J + d * World.PITCH;
            if (N.x < -1f || N.y < -1f || N.x > World.CITY + 1f || N.y > World.CITY + 1f) return 1e6f; // out of the city
            bool onLine = Mathf.Abs(d.x) > 0.5f ? Mathf.Abs(D.y - J.y) < 1f : Mathf.Abs(D.x - J.x) < 1f;
            float along = Vector2.Dot(D - J, d);
            if (onLine && along > 0f && along < World.PITCH) return along;
            return World.PITCH + Mathf.Abs(N.x - D.x) + Mathf.Abs(N.y - D.y);
        }

        /// <summary>Is there a junction further on that way? (Past the outermost ones the road only leaves the city: the car that took it
        /// was put down somewhere else at its end, 86 times in 80 drives of five minutes.)</summary>
        static bool StaysIn(Route r, int k, int turn)
        {
            var n = JunctionAt(r, k) + TurnDir(Fwd(r), turn) * World.PITCH;
            return n.x > -1f && n.y > -1f && n.x < World.CITY + 1f && n.y < World.CITY + 1f;
        }

        /// <summary>Counted only: turns planned, and those given up before the junction by what stood in the way of the lane for them.</summary>
        public int turnsPlanned; public readonly Dictionary<string, int> turnsGivenUp = new Dictionary<string, int>(); string noChange = "";
        string cameBy = "start"; float cameAt;
        void GaveUp(string why) { if (System.Environment.GetEnvironmentVariable("GAVE") != null) { float al = route.Along(ego.x, ego.z); System.Console.WriteLine(System.FormattableString.Invariant($"GAVE t={time:0} turn {plan.turn} at {plan.at}, {(World.RoadPos(plan.at) - al) * route.dir:0} m before it, lane {route.lane} v {ego.v:0.0}, {why}; came by {cameBy} {time - cameAt:0} s ago; hold {laneHold:0.0} stuck {stuckFor:0.0} lead {(leadCar != null ? 1 : 0)}")); } turnsGivenUp.TryGetValue(why, out int n); turnsGivenUp[why] = n + 1; }

        /// <summary>The turn at junction k given up: straight on, or where that leaves the city the turn that lane `lane` allows.</summary>
        int Instead(int k, int lane)
        {
            if (k < 0 || !egoTurns) return 0;
            if (NEAR_ON && hasDest) { int t = BestTurn(JunctionAt(route, k), Fwd(route), lane, Round.On(route.axis, route.road, k)); if (StaysIn(route, k, t)) return t; }
            if (StaysIn(route, k, 0)) return 0;
            if (lane == 1 && StaysIn(route, k, 1)) return 1;
            return (lane == 0 || Round.On(route.axis, route.road, k)) && StaysIn(route, k, -1) ? -1 : 0;
        }

        int BestTurn(Vector2 J, Vector2 f, int lane = -1, bool round = false)
        {
            int best = 0; float bestCost = float.MaxValue;
            foreach (int t in new[] { 0, 1, -1 })
            {
                if (lane >= 0 && (t > 0 && lane != 1 || t < 0 && lane != (round ? 1 : 0))) continue; // not from this lane
                float c = CostFrom(J, TurnDir(f, t)) + (t == 0 ? 0f : 12f);
                // Out of a turn into the lane from which the next junction, a corner of the city, has no way on: 60 m to change lanes in,
                // and with cars beside it the car went straight on, out of the city. (Unless the destination is on that stretch.)
                if (t != 0 && c > World.PITCH)
                {
                    Vector2 d = TurnDir(f, t), n = J + d * World.PITCH; bool In(Vector2 q) => q.x > -1f && q.y > -1f && q.x < World.CITY + 1f && q.y < World.CITY + 1f;
                    if (In(n) && !In(n + d * World.PITCH) && !In(n + TurnDir(d, t) * World.PITCH)) c += 100f;
                }
                if (c < bestCost - 0.01f) { bestCost = c; best = t; }
            }
            return best;
        }

        /// <summary>The way to the destination as points (simulator x/z): the car, each junction, the end.</summary>
        List<Vector2> navCache; float navAt = -1f; bool navHad;
        /// <summary>NavPath, worked out at most once per simulation step (the screen, map and status all ask).</summary>
        public List<Vector2> NavPath()
        {
            if (navCache != null && navAt == time && navHad == hasDest) return navCache;
            navCache = MakeNavPath(); navAt = time; navHad = hasDest;
            return navCache;
        }

        List<Vector2> MakeNavPath()
        {
            var pts = new List<Vector2> { new Vector2(ego.x, ego.z) };
            if (!hasDest) return pts;
            var r = plan.active ? plan.next : route;
            float s = r.Along(ego.x, ego.z);
            if (plan.active) { pts.Add(plan.p2); s = r.Along(plan.p2.x, plan.p2.y); }
            Vector2 f = Fwd(r), at = plan.active ? plan.p2 : new Vector2(ego.x, ego.z);
            // The first junction ahead, and the turn already chosen there.
            int k0 = -1; float bestK = float.MaxValue;
            for (int k = 0; k < World.N_ROADS; k++) { float d = (World.RoadPos(k) - s) * r.dir; if (d > -World.HALF && d < bestK) { bestK = d; k0 = k; } }
            var D = Dest;
            bool OnStretch(Vector2 a, Vector2 dir) { bool line = Mathf.Abs(dir.x) > 0.5f ? Mathf.Abs(D.y - a.y) < 1f : Mathf.Abs(D.x - a.x) < 1f; float al = Vector2.Dot(D - a, dir); return line && al > -2f && al < World.PITCH + 1f; }
            if (OnStretch(at, f) && (k0 < 0 || Vector2.Dot(D - at, f) < Vector2.Dot(JunctionAt(r, k0) - at, f))) { pts.Add(D); return pts; }
            if (k0 < 0) return pts;
            Vector2 J = JunctionAt(r, k0);
            float toJ0 = (World.RoadPos(k0) - s) * r.dir;
            int turn = !plan.active && plan.at == k0 ? plan.turn : toJ0 < World.HALF + 6f ? 0 : BestTurn(J, f);
            for (int i = 0; i < 24; i++)
            {
                pts.Add(J);
                f = TurnDir(f, turn);
                if (OnStretch(J, f)) { pts.Add(D); return pts; }
                J += f * World.PITCH;
                if (J.x < -1f || J.y < -1f || J.x > World.CITY + 1f || J.y > World.CITY + 1f) return pts;
                turn = BestTurn(J, f);
            }
            return pts;
        }

        readonly TurnPlan wayTurn = new TurnPlan();
        /// <summary>The way ahead as the car will drive it, from its nose: along its lane (a lane change with it), round
        /// each turn, to the destination, or 60 m on without one. For the screen: NavPath runs down the middle of the
        /// roads, and drawn beside the car's own lane it looked like a second way, off to the left.</summary>
        public List<Vector2> WayAhead()
        {
            var way = new List<Vector2>();
            void Add(Vector2 q) { if (way.Count == 0 || (way[way.Count - 1] - q).sqrMagnitude > 0.04f) way.Add(q); }
            void Curve(TurnPlan q, float from) { for (int i = 0; i <= 16; i++) { float u = Mathf.Lerp(from, 1f, i / 16f); Add((1 - u) * (1 - u) * q.p0 + 2 * u * (1 - u) * q.pc + u * u * q.p2); } }
            // (Along route r from `a` to `b`: every 2 m, for a lane change's S.)
            void Lane(Route q, float a, float b) { float d = (b - a) * q.dir; if (d <= 0f) return; int n = Mathf.Max(1, Mathf.CeilToInt(d / 2f)); for (int i = 0; i <= n; i++) Add(q.Point(Mathf.Lerp(a, b, i / (float)n))); }
            var r = route; float s;
            if (plan.active)
            {
                var me = new Vector2(ego.x, ego.z); float best = float.MaxValue, at = 0f;
                for (int i = 0; i <= 32; i++) { float u = i / 32f, d = ((1 - u) * (1 - u) * plan.p0 + 2 * u * (1 - u) * plan.pc + u * u * plan.p2 - me).sqrMagnitude; if (d < best) { best = d; at = u; } }
                Curve(plan, at); r = plan.next; s = r.Along(plan.p2.x, plan.p2.y);
            }
            else s = r.Along(ego.x, ego.z) + r.dir * World.CAR_HALF_L;
            var nav = NavPath(); int first = plan.active ? 2 : 1;
            // (No destination, or on its way out of town with no junction ahead: just the lane.)
            if (!hasDest || nav.Count <= first) { Lane(r, s, s + r.dir * 60f); return way; }
            for (int i = first; i < nav.Count; i++)
            {
                float to = r.Along(nav[i].x, nav[i].y);
                if (i == nav.Count - 1) { Lane(r, s, (nav[i] - Dest).sqrMagnitude < 1f || (to - s) * r.dir > 60f ? to : s + r.dir * 60f); break; }
                var on = nav[i + 1] - nav[i]; var f = Fwd(r);
                if (on.sqrMagnitude < 0.01f || Vector2.Dot(on.normalized, f) > 0.5f) continue; // (straight on)
                int turn = Vector2.Dot(on, new Vector2(-f.y, f.x)) > 0f ? 1 : -1, k = 0;
                for (int q = 1; q < World.N_ROADS; q++) if (Mathf.Abs(World.RoadPos(q) - to) < Mathf.Abs(World.RoadPos(k) - to)) k = q;
                var t = wayTurn;
                if (!plan.active && plan.at == k && plan.turn == turn && i == first) t = plan; else Autopilot.PlanTurn(t, r, k, turn);
                float start = r.Along(t.p0.x, t.p0.y);
                Lane(r, s, start); Curve(t, 0f);
                r = t.next; s = r.Along(t.p2.x, t.p2.y);
            }
            return way;
        }

        /// <summary>Road left to the destination along the way NavPath gives.</summary>
        public float NavDistance()
        {
            var p = NavPath(); float d = 0f;
            for (int i = 1; i < p.Count; i++) d += Mathf.Abs(p[i].x - p[i - 1].x) + Mathf.Abs(p[i].y - p[i - 1].y);
            return d;
        }

        /// <summary>Pulls up at the destination; a few seconds later sets off for a new one (autoDest).</summary>
        /// <summary>Ego at a side road's line of a junction with no lights: DUR a full stop of a second (YOL VER: slowed
        /// near it), then let go when the main road is clear and it is its turn. Counters: over a DUR line without
        /// that stop; into the junction with something on the main road under 2 s from it.</summary>
        public int durRuns, priorityRuns, durStops;
        /// <summary>Times the ego went into the roundabout, and into it with something in it whose way it crosses.</summary>
        public int roundEntries, roundRuns;
        public float egoLineWait; int egoGoK = -1;
        /// <summary>Off: once over a side road's line it does not look at the main road again, as before (tests). How often it held back.</summary>
        public static bool LookAgain = true; public static float LookGap = 2.8f, LookBrake = 7f; public int looksAgain;
        /// <summary>Between the line and the main road, with room to stop at its edge: would one on the main road be there within LookGap of the ego's nose (2.8 s: until it has cleared the lane; with 2 s 5 of 123 staged ones were touched, now none)?</summary>
        bool CutsInOn(float s0)
        {
            var st = route.NextStop(s0, -(World.STOP_DIST - World.HALF) - 0.5f); if (st.cross != egoGoK || Round.On(route.axis, route.road, st.cross)) return false;
            float edge = st.dist + World.STOP_DIST - World.HALF; if (st.dist > 0f || ego.v * ego.v / (2f * LookBrake) > edge - 0.3f) return false;
            float there = (-ego.v + Mathf.Sqrt(ego.v * ego.v + 4f * edge)) / 2f, J = World.RoadPos(route.road); Axis major = route.axis == Axis.NS ? Axis.EW : Axis.NS;
            int nearDir = route.axis == Axis.NS ? -route.dir : route.dir; bool right = plan.turn > 0 && plan.at == st.cross;
            foreach (var o in traffic.npcs)
            {
                if (o.turning || o.axis != major || o.road != st.cross || right && o.dir != nearDir || o.SlowingDown) continue;
                IPose n = o; if (Autopilot.View != null) { n = Autopilot.View(o); if (n == null) continue; }
                float nv = Mathf.Abs(n.V), d = (J - (major == Axis.NS ? n.Z : n.X)) * o.dir - World.HALF - o.halfL;
                if (nv > 2f && d > -0.5f && d / nv - there < LookGap) return true;
            }
            return false;
        }
        void EgoSideRoad(float dt)
        {
            float s0 = route.Along(ego.x, ego.z);
            // Let go before: done once past that junction (or no longer on a road through it).
            if (Signals.EgoGoI >= 0)
            {
                float J = route.axis == Axis.NS ? (route.road == Signals.EgoGoI ? World.RoadPos(Signals.EgoGoJ) : float.NaN)
                                                 : (route.road == Signals.EgoGoJ ? World.RoadPos(Signals.EgoGoI) : float.NaN);
                if (!plan.active && (float.IsNaN(J) || (J - s0) * route.dir < -(World.HALF + egoHalfL)))
                { Signals.EgoGoI = Signals.EgoGoJ = -1; egoGoK = -1; egoLineWait = 0f; traffic.egoArriveT = -1f; }
                else
                {
                    // Not over the line yet: looked at again, held back if the main road is no longer clear.
                    var st = route.NextStop(s0, -2f);
                    // (Only while it can still stop by the line: pulled up half a metre over it, it was no longer
                    // at a line and stood for good.)
                    if (!plan.active && st.cross == egoGoK && ego.v * ego.v / 5f < st.dist - 0.2f
                        && !traffic.MainClear(Signals.EgoGoI, Signals.EgoGoJ, this, ego, route.axis, route.dir, traffic.egoArriveT, plan.turn < 0 && plan.at == egoGoK, plan.turn > 0 && plan.at == egoGoK))
                    { Signals.EgoGoI = Signals.EgoGoJ = -1; egoGoK = -1; }
                    // Over the line, not yet on the main road: one that has only now come into sight, and would be there within 2.8 s of this
                    // car's nose, is waited for at the main road's edge, if it can still stop there. (A motorcycle is made out from
                    // 60 m, a car from 120: 63 m off and speeding up when it was let go, nothing in between, and it drove on out in front of it.)
                    else if (LookAgain && !plan.active && CutsInOn(s0))
                    { Signals.EgoGoI = Signals.EgoGoJ = -1; egoGoK = -1; creeping = true; creepTo = World.STOP_DIST - World.HALF - 0.3f; egoLineWait = Mathf.Max(egoLineWait, 1f); looksAgain++; }
                    else return;
                }
            }
            traffic.egoTurning = plan.active;
            Autopilot.SideLineReady = false;
            traffic.egoSideI = traffic.egoSideJ = -1;
            // (Up to the main road's edge: it may have rolled that far to look.)
            var stop = route.NextStop(s0, -(World.STOP_DIST - World.HALF) - 0.5f);
            if (stop.cross < 0 || !Signals.SideRoad(route.axis, route.road, stop.cross, out bool dur) || stop.dist > 12f)
            { egoLineWait = 0f; traffic.egoArriveT = -1f; return; }
            traffic.egoSideI = route.axis == Axis.NS ? route.road : stop.cross; traffic.egoSideJ = route.axis == Axis.NS ? stop.cross : route.road;
            traffic.egoSideWait = egoLineWait;
            if (stop.dist < 3f && Mathf.Abs(ego.v) < 0.1f) { if (egoLineWait < 1f && egoLineWait + dt >= 1f && dur) durStops++; egoLineWait += dt; }
            bool there = dur ? stop.dist < 3f && Mathf.Abs(ego.v) < 0.1f : ego.v < 4.5f || egoLineWait > 0f;
            Autopilot.SideLineReady = dur ? egoLineWait >= 1f : egoLineWait > 0.5f;
            if (there && traffic.egoArriveT < 0f) traffic.egoArriveT = time;
            int i = route.axis == Axis.NS ? route.road : stop.cross, j = route.axis == Axis.NS ? stop.cross : route.road;
            // What it cannot see along the main road from here (ten times a second): far enough out, it rolls up
            // past the line (short of the crossing) to look round it.
            // (Rolling towards a YOL VER line too, from where it may first be let go. Looked for only at a walk near
            // the line, a car hidden behind something was not there for one still rolling at 4 m/s: it was let go,
            // could no longer stop when the other came into sight, and pulled out half a second in front of it.)
            if (DriveOnPerception && !Round.At(i, j) && time - unseenT > 0.1f && (stop.dist < 6f && ego.v < 1.5f || !dur && there)) { unseenT = time; FindUnseen(i, j); }
            if (!DriveOnPerception || Round.At(i, j)) traffic.egoUnseen.Clear();
            bool hiddenNear = false;
            foreach (var ph in traffic.egoUnseen)
            {
                float a = route.axis == Axis.NS ? ph.x : ph.z, Jm = route.axis == Axis.NS ? World.RoadPos(i) : World.RoadPos(j);
                if ((Jm - a) * ph.dir - World.HALF - World.CAR_HALF_L < Traffic.UNSEEN_V * Signals.MAIN_GAP) hiddenNear = true;
            }
            // Rolls up in two goes: past the line to just short of the crossing, then, with no one on or by it,
            // over it to the main road's edge (nose 0.3 m short of its kerb lane), as far as drivers put their nose.
            if (Autopilot.SideLineReady && hiddenNear || creeping && stop.dist < 0.3f)
            {
                if (!creeping) { creeping = true; creeps++; creepTo = 1.2f; }
                const float EDGE = World.STOP_DIST - World.HALF - 0.3f;
                if (hiddenNear && stop.dist < -0.9f && creepTo < EDGE)
                {
                    // Someone waiting at the crossing's kerb may be waiting for this car: after 6 s the car goes on
                    // over (people go round a car standing on their way); one on it or about to step out it never
                    // drives at. (A crosser and the car waited on each other for minutes.)
                    bool busy = CrossingBusy(stop.cross, crossHeld < 6f);
                    crossHeld = busy ? crossHeld + dt : 0f;
                    if (!busy) creepTo = EDGE;
                }
                Autopilot.SideCreep = creepTo;
            }
            else { Autopilot.SideCreep = 0f; creeping = false; }
            if (!(dur ? egoLineWait >= 1f : there)) return;
            // Held over 30 s at the line of a busy main road, going straight on or left: turn right instead, which
            // only has to fit in with the traffic from the left, and find the way again from there (the critic,
            // round 15: drivers do that rather than wait a minute and more).
            // (Not at the roundabout: every way through it gives way to the same ring, and the half minute there was
            // mostly people on the crossing in front. The exam's form 9: told to go left, it left by the right.)
            if (egoLineWait > 30f && !Round.At(i, j) && route.lane == 1 && !(plan.turn > 0 && plan.at == stop.cross) && rerouteAt != stop.cross && StaysIn(route, stop.cross, 1))
            {
                Autopilot.PlanTurn(plan, route, stop.cross, 1);
                rerouteT = time; rerouteAt = stop.cross; reroutes++;
            }
            if (traffic.MainClear(i, j, this, ego, route.axis, route.dir, traffic.egoArriveT, plan.turn < 0 && plan.at == stop.cross, plan.turn > 0 && plan.at == stop.cross))
            { Signals.EgoGoI = i; Signals.EgoGoJ = j; egoGoK = stop.cross; if (Round.At(i, j)) roundEntries++; }
        }

        readonly Rng egoCourtesyRng = new Rng(9013);
        int egoCourtesySeen = -1; float egoCourtesyT;
        /// <summary>The ego car on the main road may stop to let out a side road's car that has waited 20 s, as the
        /// traffic does (Traffic.Courtesy): only slow (under 25 km/h), able to stop gently, and with nothing close
        /// behind it (it would be run into).</summary>
        void EgoCourtesy()
        {
            if (Signals.EgoCourtesyI >= 0)
            {
                bool waiting = traffic.SideWaiting(Signals.EgoCourtesyI, Signals.EgoCourtesyJ, route.axis, 0.5f, out bool letGo);
                if (time - egoCourtesyT > 15f || !letGo && (!waiting || time - egoCourtesyT > 6f) || plan.active)
                    Signals.EgoCourtesyI = Signals.EgoCourtesyJ = -1;
                return;
            }
            if (plan.active || route.Changing) return;
            float s0 = route.Along(ego.x, ego.z);
            var stop = route.NextStop(s0);
            if (stop.cross < 0 || stop.cross == egoCourtesySeen) return;
            int i = route.axis == Axis.NS ? route.road : stop.cross, j = route.axis == Axis.NS ? stop.cross : route.road;
            if (!Signals.Unlit(i, j) || Signals.SideRoad(route.axis, route.road, stop.cross, out _)) return;
            if (stop.dist > 30f || stop.dist < 3f || ego.v > 6.9f || stop.dist < ego.v * ego.v / 5f + 2.5f) return;
            if (!traffic.SideWaiting(i, j, route.axis, 20f, out _)) return;
            egoCourtesySeen = stop.cross;
            foreach (var o in traffic.npcs)
                if (o.axis == route.axis && o.road == route.road && o.dir == route.dir && (s0 - o.s) * route.dir > 0f && (s0 - o.s) * route.dir < 20f)
                    return; // something close behind
            if (egoCourtesyRng.Next() < Traffic.CourtesyShare) { Signals.EgoCourtesyI = i; Signals.EgoCourtesyJ = j; egoCourtesyT = time; egoCourtesies++; }
        }
        /// <summary>Times the ego car let one out (tests).</summary>
        public int egoCourtesies;

        /// <summary>Something ahead in this lane that will not move off (roadworks, a parked van), and the room to it.</summary>
        public bool StandingAhead(out float room)
        {
            room = float.PositiveInfinity;
            if (route.Changing || backingUp || plan.active) return false;
            var lead = Lead(route.Along(ego.x, ego.z), out float gap);
            if (lead == null || !lead.still || gap >= 40f) return false;
            room = gap; return true;
        }

        Command Arrive(Command cmd)
        {
            // Roadworks or a parked van ahead in this lane, and the other lane not free yet: wait back from it with
            // room to swing out (pressed up 2.5 m behind roadworks just past a junction it could neither pull out
            // nor back up over the crossing, and stood two minutes).
            if (StandingAhead(out float room)) cmd.accel = Mathf.Min(cmd.accel, Autopilot.StopBrake(ego.v, Mathf.Max(0f, room - 6f)).accel);
            if (!egoTurns) return cmd;
            if (!hasDest)
            {
                if (autoDest && time - arrivedAt > 4f) PickDestination();
                return cmd;
            }
            if (plan.active || route.axis != destAxis || route.road != destRoad) return cmd;
            float ahead = (destS - route.Along(ego.x, ego.z)) * route.dir - egoHalfL;
            if (ahead < -6f || ahead > 70f) return cmd;
            cmd.accel = Mathf.Min(cmd.accel, Autopilot.StopBrake(ego.v, Mathf.Max(0f, ahead + 1.5f)).accel);
            if (ahead < 1.5f && ego.v < 0.3f) { hasDest = false; arrivals++; arrivedAt = time; }
            return cmd;
        }

        /// <summary>A destination of its own: a random spot at least 300 m of road away.</summary>
        public void PickDestination()
        {
            for (int tries = 0; tries < 30; tries++)
            {
                float x = turnRnd.Next() * World.CITY, z = turnRnd.Next() * World.CITY;
                SetDestination(x, z);
                if (Mathf.Abs(Dest.x - ego.x) + Mathf.Abs(Dest.y - ego.z) > 300f) return;
            }
        }

        void FollowTurn(float dt)
        {
            if (plan.turn == 0) return;
            if (!plan.active)
            {
                if (ego.v < 0.3f && plan.turn != 0) plan.waited += dt;
                // Only from the lane for it: left from the inner lane, right from the kerb lane, never mid change.
                bool rightLane = plan.turn < 0 && !plan.round ? route.lane == 0 : route.lane == 1;
                if (!rightLane || route.Changing)
                {
                    if ((route.Along(plan.p0.x, plan.p0.y) - route.Along(ego.x, ego.z)) * route.dir < 20f) { int t = Instead(plan.at, route.lane); if (t != plan.turn) { GaveUp(route.Changing ? "still changing" : "wrong lane, " + noChange); Autopilot.PlanTurn(plan, route, plan.at, t); return; } }
                    plan.go = false;
                }
                if (plan.go) plan.active = true;
                else if ((route.Along(plan.p0.x, plan.p0.y) - route.Along(ego.x, ego.z)) * route.dir < -3f) { GaveUp("drove past it"); plan.turn = 0; } // missed it
                return;
            }
            // Done once past the end of the curve along the new road.
            if ((plan.next.Along(ego.x, ego.z) - plan.next.Along(plan.p2.x, plan.p2.y)) * plan.next.dir > 0f)
            {
                cameBy = (plan.turn > 0 ? "right" : "left") + " into lane " + plan.next.lane; cameAt = time; route = plan.next; plan.active = false; plan.turn = 0; plan.go = false; plan.at = -1; turnsTaken++; rerouteAt = -1;
                laneHold = 1.5f; // settle out of the turn before moving across
            }
        }

        /// <summary>A random start on a road inside the city (the outskirts are empty), for a new Play.</summary>
        /// <summary>For the captures: forget what the car was doing (backing up, waiting to go round, a turn) after
        /// it has been put somewhere new.</summary>
        public void ClearDrive()
        {
            backingUp = false; stuckFor = 0f; laneHold = 0f; changeStall = 0f;
            plan.at = -1; plan.turn = 0; plan.active = false; plan.go = false;
            Signals.EgoGoI = Signals.EgoGoJ = -1; egoGoK = -1; egoLineWait = 0f;
        }

        public void StartSomewhere()
        {
            for (int i = 0; i < 60; i++)
            {
                Respawn();
                float s = route.Along(ego.x, ego.z);
                if (s > 10f && s < World.CITY - 10f) return;
            }
        }

        // ---- Lanes. Keep right (the left lane is for overtaking and left turns), go round a car that stands still
        // for no reason (not at a red light), and be in the lane the next turn needs; each change an S over
        // 10-30 m of road, started only with room in the other lane, before the junction rather than in it.
        /// <summary>Seconds stood behind a car that does not move though nothing holds it; lane changes made.</summary>
        public float stuckFor; public int laneChanges, overtakes;
        /// <summary>The car (or thing) the ego follows now, for the screen.</summary>
        public Npc leadCar;
        float laneHold, backTo, changeStall, backFor = 99f, backFrom, backStill, angledStill, blockingTurner; bool backingUp, atLaneEnd;
        const float STUCK_WAIT = 6f;

        /// <summary>The nearest car in the car's path ahead, and the gap between bumpers.</summary>
        Npc Lead(float s, out float gap)
        {
            Npc best = null; gap = float.PositiveInfinity;
            foreach (var n in traffic.everything)
            {
                float along = route.Along(n.x, n.z), g = (along - s) * route.dir - egoHalfL - n.halfL;
                if (g < -2f * n.halfL || g > 80f || g >= gap) continue;
                if (Mathf.Abs(route.Across(n.x, n.z) - route.CentreAt(along - route.dir * (egoHalfL + n.halfL))) > 0.95f + n.halfW) continue;
                best = n; gap = g;
            }
            return best;
        }

        float LaneCentre(int lane) => (route.axis == Axis.NS ? -1f : 1f) * route.dir * World.LANE_OFFSETS[lane] + World.RoadPos(route.road);

        /// <summary>Room in `lane` for a change over `len` metres: nobody beside or in the stretch, and nobody
        /// coming up from behind who would be on the car within 3 s.</summary>
        float mergeAskT;
        /// <summary>Is there room to move over into the other lane now (for the exam: could the driver have made way)?</summary>
        public bool OtherLaneFree() => LaneFree(1 - route.lane, route.Along(ego.x, ego.z), 7f);
        bool LaneFree(int lane, float s, float len, bool queue = false)
        {
            float c = LaneCentre(lane), own = LaneCentre(route.lane);
            // (Setting off from a stand the change takes longer and ends at a walk: 5 s of room behind, not 3. The car
            // in the exam's form 22 was 3.1 s back at 40 km/h when the ego set off, and on it half way over.)
            // (Not once the traffic has been asked to let it in, `queue`: they are slowing for it by then. Asking for
            // 5 s then too, run 122 stood 67 s behind a broken-down car beside a queue.)
            // (3.5 s driving: at 3, one 14 m behind and 2 m/s faster braked at over 3 m/s² for it, twice in 210 staged cases.)
            float need = queue ? 3f : 3.5f + 1.5f * Mathf.Clamp01((3f - ego.v) / 3f);
            foreach (var n in traffic.everything)
            {
                float g = (route.Along(n.x, n.z) - s) * route.dir;
                // One coming up fast behind in our own lane will go round us through `lane`: as good as in it already.
                // (The exam's form 22: setting off round the roadworks as a car at 40 km/h behind moved out to pass
                // them too; the change was dropped half way, and that car braked hard for the nose in its way.)
                if (lane != route.lane && Mathf.Abs(route.Across(n.x, n.z) - own) < 1.9f && !n.turning
                    && g < -(egoHalfL + n.halfL) && g > -60f && n.v - ego.v > 4f && (-g - 6f) / (n.v + Gathering(n, need) - ego.v) < need) return false;
                if (Mathf.Abs(route.Across(n.x, n.z) - c) > 2.2f) continue;
                // Merging into a standing queue: behind a car standing ahead, with room for most of the S.
                if (queue && g > 0f && n.v < 0.5f && !n.Moto && g - n.halfL - egoHalfL > 0.7f * len + 1.5f) continue;
                // A car standing behind, clear of our tail (held by us, as like as not): no threat to pull in front of.
                // (A motorcycle, that may come up between the lanes: only one standing a metre and a half back.)
                bool heldBehind = g < 0f && n.v < 0.3f && -g > egoHalfL + n.halfL + Traffic.EgoMergeRoom(n) && ego.v < 2f; // (going forward only widens the gap)
                if (g > -9f - n.halfL && g < len + 6f + n.halfL && !heldBehind) return false;
                float closing = n.turning ? 0f : n.v + (g < 0f ? Gathering(n, need) : 0f) - ego.v;
                if (g <= -9f && g > (queue ? -45f : -60f) && closing > 0.5f && (-g - 9f) / closing < need) return false;
            }
            return true;
        }

        /// <summary>How much faster than now a car coming up behind will be on average over the next `time` s, if it is still
        /// getting up to speed: 1.5 m/s² up to 11 m/s. (One 40 m back at 25 km/h was taken to stay at that; it was at 37 when it
        /// got here, the change was dropped half way over, and it had to brake hard. The exam's form 28.)</summary>
        static float Gathering(Npc n, float time)
        {
            if (n.still || n.v < 3f || n.v > 11f) return 0f; // (slower than that it is in a queue, and lets us in)
            float left = 11f - n.v, t = left / 1.5f;
            return t >= time ? 0.75f * time : left * (1f - t / (2f * time));
        }

        /// <summary>A car standing or crawling in `lane` within 50 m ahead (held up there: stay out of it).</summary>
        bool SlowAhead(int lane, float s)
        {
            float c = LaneCentre(lane);
            foreach (var n in traffic.everything)
            {
                if (Mathf.Abs(route.Across(n.x, n.z) - c) > 1.9f) continue;
                float g = (route.Along(n.x, n.z) - s) * route.dir;
                if (g > 0f && g < 50f && (n.v < 4f || n.Bike)) return true;
            }
            return false;
        }

        /// <summary>Is the car ahead standing for no reason we can see: not in a queue (nothing close in front of it),
        /// no one on or near a crossing by it, no crossing (zebra or junction) within 20 m? Going round a car that
        /// has stopped for someone crossing is how people get run over.</summary>
        bool NoReason(Npc lead, float s, (float dist, int cross) stop)
        {
            if (lead.still) return true;
            float la = route.Along(lead.x, lead.z);
            foreach (var n in traffic.npcs)
            {
                if (n == lead || Mathf.Abs(route.Across(n.x, n.z) - route.Across(lead.x, lead.z)) > 1.9f) continue;
                float g = (route.Along(n.x, n.z) - la) * route.dir;
                if (g > 0f && g < 2f * World.CAR_HALF_L + 8f) return false; // a queue
            }
            if (stop.cross >= 0 && stop.dist < 30f) return false; // near a junction (and its crossings)
            int span = Mathf.FloorToInt((la - World.HALF) / World.PITCH);
            if (World.MidZebra(route.axis, route.road, span) && Mathf.Abs(World.ZebraPos(span) - la) < 20f) return false;
            if (people != null)
                foreach (var w in people.all)
                    if (w.active && Mathf.Abs(route.Along(w.x, w.z) - la) < 15f && Mathf.Abs(route.Across(w.x, w.z) - World.RoadPos(route.road)) < World.HALF + 2.5f) return false;
            return true;
        }

        bool StillAhead(int lane, float s)
        {
            float c = LaneCentre(lane);
            foreach (var n in traffic.everything)
            {
                if (!n.still || Mathf.Abs(route.Across(n.x, n.z) - c) > 1.9f) continue; // (a bus at its stop too)
                float g = (route.Along(n.x, n.z) - s) * route.dir;
                if (g > -n.halfL - 6f && g < 60f + n.halfL) return true;
            }
            return false;
        }

        /// <summary>Free road behind the car in its lane, bumper to bumper.</summary>
        float RoomBehind(float s)
        {
            float room = 30f, c = route.CentreAt(s);
            foreach (var n in traffic.everything)
            {
                if (Mathf.Abs(route.Across(n.x, n.z) - c) > 2.2f) continue;
                float g = (s - route.Along(n.x, n.z)) * route.dir - egoHalfL - n.halfL;
                if (g > -1f && g < room) room = Mathf.Max(0f, g);
            }
            // Never back into a junction (or over its stop line).
            for (int k = 0; k < World.N_ROADS; k++)
            {
                float d = (s - World.RoadPos(k)) * route.dir;
                if (d >= 0f && d < 40f) room = Mathf.Min(room, Mathf.Max(0f, d - egoHalfL - (World.WALK + World.WALK_W / 2f + 0.3f))); // not onto the crossing
                // In the junction short of its middle (waiting to turn left): back as far as the near crossing's edge.
                else if (d < 0f && d > -World.HALF) room = Mathf.Min(room, Mathf.Max(0f, World.WALK - World.WALK_W / 2f - 0.3f - (-d + egoHalfL)));
            }
            return room;
        }

        bool InJunction(float s)
        {
            for (int k = 0; k < World.N_ROADS; k++) if (Mathf.Abs(s - World.RoadPos(k)) < World.HALF + 3f) return true;
            return false;
        }

        void EgoLanes(float dt)
        {
            float s = route.Along(ego.x, ego.z);
            if (route.Changing && (s - route.changeAt) * route.dir >= route.changeLen) route.changeLen = 0f;
            laneHold = Mathf.Max(0f, laneHold - dt);
            // Stopped part way across behind something in the way (the change began too close to it): back to the
            // lane it came from, back off, and try again with more room.
            // (Not waiting at a red light part way across: that is no stall, the S goes on with the green.)
            var near = route.NextStop(s);
            bool atRed = near.cross >= 0 && near.dist < 15f && route.LightAt(near.cross, time) != Light.Green;
            // (Nor waiting for someone on a zebra just ahead: stopped for them part way into a lane change, the car
            // took it for a stall after 3 s, and backed up from the crossing and over the kerb.)
            atRed |= Autopilot.ZebraStop(route.axis, route.road, route.dir, s, people, egoHalfL, true) < 12f;
            changeStall = route.Changing && ego.v < 0.3f && !backingUp && !atRed ? changeStall + dt : 0f;
            // Standing at an angle to the road, not for a light (pulled up a hand's breadth from a corner going
            // round something, and held there for good): back off a little and let the steering try again.
            float skew = Mathf.Abs(Mathf.DeltaAngle(ego.heading * Mathf.Rad2Deg, route.Heading() * Mathf.Rad2Deg));
            // (Not at the inner lane's end, half turned to come over: it backed off as the queue moved, and lost its place in it.)
            angledStill = ego.v < 0.1f && skew > 7f && !backingUp && !atRed && !plan.active && !atLaneEnd ? angledStill + dt : 0f;
            // An opposite car turning left stands mid-curve because this car, waiting to turn left too, is in its way:
            // back out of it (they held each other for minutes).
            bool inTheirWay = false;
            // (Going straight on as well: stopped in the junction with its nose over that one's curve, neither went.)
            if (plan.turn <= 0 && !plan.active && ego.v < 0.1f && !backingUp)
                foreach (var n in traffic.npcs)
                {
                    if (!n.turning || n.turn >= 0 || n.v > 0.1f || !n.heldByEgo || n.axis != route.axis || n.road != route.road || n.dir != -route.dir) continue;
                    inTheirWay = true;
                }
            blockingTurner = inTheirWay ? blockingTurner + dt : 0f;
            if (blockingTurner > 2f && RoomBehind(s) > 1f)
            {
                blockingTurner = 0f; backingUp = true; backTo = float.PositiveInfinity; backFor = Mathf.Min(3f, RoomBehind(s)); backFrom = s;
            }
            if (angledStill > 4f && RoomBehind(s) > 1.5f)
            {
                angledStill = 0f; backingUp = true; backTo = float.PositiveInfinity; backFor = Mathf.Min(2.5f, RoomBehind(s)); backFrom = s;
            }
            // Moving over while a car comes up in that lane beside or just behind (the change was begun standing at
            // a red, the lane empty then; at the green one came by as the car pulled over, and they touched): while
            // still mostly in our own lane, back to it.
            if (route.Changing && route.laneFrom >= 0)
            {
                float across = route.Across(ego.x, ego.z), cFrom = LaneCentre(route.laneFrom), cTo = LaneCentre(route.lane);
                if (Mathf.Abs(across - cFrom) < 0.45f * Mathf.Abs(cTo - cFrom))
                    foreach (var n in traffic.npcs)
                    {
                        if (n.turning || Mathf.Abs(route.Across(n.x, n.z) - cTo) > 1.6f) continue;
                        float g = (route.Along(n.x, n.z) - s) * route.dir, closing = n.v - Mathf.Max(0f, ego.v);
                        if (g < World.CAR_HALF_L + n.halfL + 0.5f && g > -World.CAR_HALF_L - n.halfL - 1f - 2f * Mathf.Max(0f, closing) && n.v > 1f)
                        { route.lane = route.laneFrom; route.changeLen = 0f; laneHold = 0f; changeStall = 0f; break; }
                    }
            }
            if (changeStall > 3f)
            {
                route.lane = route.laneFrom; route.changeLen = 0f; laneHold = 0f; changeStall = 0f;
                if (RoomBehind(s) > 2f) { backingUp = true; backTo = float.PositiveInfinity; backFor = Mathf.Min(6f, RoomBehind(s)); backFrom = s; }
                if (plan.at >= 0) Autopilot.PlanTurn(plan, route, plan.at, plan.turn);
            }
            traffic.mergeLane = -1;
            if (plan.active) { stuckFor = 0f; leadCar = null; return; }
            var lead = Lead(s, out float leadGap);
            leadCar = lead != null && leadGap < 60f ? lead : null;
            var stop = route.NextStop(s);
            bool lightHolds = stop.cross >= 0 && stop.dist < leadGap + 35f && route.LightAt(stop.cross, time) != Light.Green;
            // (A car ahead waiting to turn off is no reason to go round it: it will go.)
            bool turner = lead != null && !lead.still && lead.turn != 0 && lead.plannedFor >= 0 && lead.turnWait < 20f;
            lightHolds = stop.cross >= 0 && stop.dist < leadGap + 60f && route.LightAt(stop.cross, time) != Light.Green;
            bool stuck = lead != null && leadGap < 20f && lead.v < 0.5f && ego.v < 1f && !lightHolds && !route.Changing && !turner && NoReason(lead, s, stop);
            stuckFor = stuck ? stuckFor + (lead.still ? 4f * dt : dt) : 0f; // a van or roadworks will not move off
            bool blocked = lead != null && lead.still && leadGap < 70f;
            // (Not by something past the junction it turns off at: for roadworks 15 m beyond its right turn the car
            // moved to the inner lane, 40 m before the turn, and so gave the turn up.)
            if (blocked && plan.turn != 0 && plan.at >= 0 && leadGap > (World.RoadPos(plan.at) - s) * route.dir - World.HALF - egoHalfL) blocked = false;
            // Held behind a van or roadworks with the other lane a standing queue (seed 106 stood 59 s for a gap):
            // after 6 s ask the car coming up in it to leave room behind it, as drivers let one in by turns, and
            // pull in behind a standing car ahead with room for the S.
            mergeAskT = blocked && ego.v < 0.5f && leadGap < 25f && !route.Changing && !backingUp ? mergeAskT + dt : 0f;
            if (mergeAskT > 6f) { traffic.mergeLane = 1 - route.lane; traffic.mergeRoute = route; traffic.mergeAt = s; }
            // The roundabout ahead: in the kerb lane for it (its inner lane ends); at that lane's end, the car coming
            // up in the kerb lane is asked to let it in, and it pulls in behind a standing one.
            float toRound = Round.Along(route.axis, route.road, route.dir, s);
            // (Not when it turns off before it: 45 m short of a left turn at the junction before the roundabout the
            // car moved out of the turn's lane for a roundabout it was not going to, and gave the turn up.)
            bool offBefore = plan.turn != 0 && plan.at >= 0 && plan.at != Round.CrossOf(route.axis, route.road) && (World.RoadPos(plan.at) - s) * route.dir > 0f;
            bool roundLane = !float.IsNaN(toRound) && toRound > World.HALF + 3f && toRound < 120f && !offBefore;
            bool roundEnd = roundLane && route.lane == 0 && !route.Changing && toRound - Round.LANE_END - egoHalfL < 8f && ego.v < 1f;
            atLaneEnd = roundEnd;
            if (roundEnd) { traffic.mergeLane = 1; traffic.mergeRoute = route; traffic.mergeAt = s; }
            if (route.Changing || laneHold > 0f || backingUp) { if (laneHold > 0f && noChange == "") noChange = "just after a turn or change"; return; }

            int want = 1;
            bool overtake = false;
            // A siren coming up behind: into the kerb lane and stay there till it has gone by (the law, and the
            // critic, round 16); never out of it while one is within 110 m.
            float sirenD = traffic.SirenBehind(route.axis, route.road, route.dir, s, 110f, out var siren);
            // (Out of whichever lane it is in: it may come up the kerb lane round one that could not move over.)
            if (sirenD < 110f && route.lane != siren.lane) return;
            if (sirenD < 80f) want = 1 - siren.lane;
            // (Never round anything into the inner lane where it ends. But something standing in the kerb lane well
            // before that, 40 m and more, is gone round: within 120 m of the roundabout the car stood behind a
            // parked van a junction before it, for good.)
            else if (roundLane && !(lead != null && (blocked || stuckFor > STUCK_WAIT) && route.lane == 1 && toRound - leadGap > Round.LANE_END + 40f)) want = 1;
            else if (stuckFor > STUCK_WAIT)
            {
                // Going round it: a turn this side of it is given up.
                if (plan.turn != 0 && plan.at >= 0) { GaveUp("went round something"); Autopilot.PlanTurn(plan, route, plan.at, Instead(plan.at, 1 - route.lane)); }
                want = 1 - route.lane; overtake = true;
            }
            else if (blocked) { want = 1 - route.lane; overtake = false; }
            else if (hasDest && route.axis == destAxis && route.road == destRoad && (destS - s) * route.dir > 0f && (destS - s) * route.dir < 80f) want = 1; // pull in to stop
            else if (plan.turn < 0 && plan.at >= 0) want = 0;
            else if (plan.turn > 0) want = 1;
            // Straight on at the next junction and off at the one after it: into the lane for that now. (Begun only in the last block, one turn
            // in five was given up: the lane beside was full, or the line too near.)
            else if (LOOK_ON && NextLane() is int ahead && ahead >= 0 && !(ahead == 1 && (SlowAhead(1, s) || StillAhead(1, s))) && !(ahead == 0 && StillAhead(0, s))) want = ahead;
            else if (route.lane == 0 && SlowAhead(1, s)) want = 0; // the right lane is held up ahead: stay out
            else if (route.lane == 0 && StillAhead(1, s)) want = 0; // roadworks or a van in the right lane ahead
            if (want == route.lane) return;

            // At walking pace the car can swing across in 7 m; faster, over 2.5 s.
            float len = Mathf.Clamp(ego.v * 2.5f, ego.v < 2f ? 7f : 10f, 30f);
            if (!overtake)
            {
                if (InJunction(s) || InJunction(s + route.dir * len)) return;
                // (Round something standing just past the junction: across before it, in the queue if need be.)
                if (stop.cross >= 0 && stop.dist < len + 8f && !blocked && !(roundLane && route.lane == 0))
                {
                    // Too late to get into the lane for the turn: straight on instead.
                    // (Not yet while there is still room for it at a walk: it is slowing down for the turn, or for the light.)
                    if (NEAR_ON && plan.turn != 0 && plan.at == stop.cross && stop.dist > 15f)
                    {
                        if (noChange == "") noChange = "waiting to slow";
                        if (ASK_IN) { traffic.mergeLane = want; traffic.mergeRoute = route; traffic.mergeAt = s; }
                        return;
                    }
                    if (plan.turn != 0 && plan.at == stop.cross) { GaveUp("too near, " + (noChange == "" ? "never tried" : noChange)); Autopilot.PlanTurn(plan, route, plan.at, Instead(plan.at, route.lane)); }
                    return;
                }
            }
            if (!LaneFree(want, s, len, mergeAskT > 6f && blocked || roundEnd))
            {
                noChange = "the lane was full";
                // Its indicator on for a turn: whoever comes up behind in that lane leaves it room, as drivers do.
                if (ASK_IN && !overtake && plan.turn != 0 && want == (plan.turn < 0 && !plan.round ? 0 : 1)) { traffic.mergeLane = want; traffic.mergeRoute = route; traffic.mergeAt = s; }
                return;
            }
            // Pulling out from behind a car that is not getting away: room to swing out past its tail first.
            // Pulling out from behind something not getting away: by the time the nose reaches its tail the car must be
            // most of the way across (70% along the S is 78% across: 2.7 m, a car's half width and the other's clear).
            if (!overtake && lead != null && lead.v < ego.v + 1f && leadGap < 0.7f * len + 0.5f)
            {
                if (blocked && ego.v < 0.3f && RoomBehind(s) > 0.7f * len - leadGap + 0.5f) { backingUp = true; backTo = 0.7f * len + 0.5f; backFrom = s; }
                return;
            }
            if (overtake && leadGap < 0.7f * len)
            {
                // Too close to swing out past it: back up first, if there is room behind.
                if (RoomBehind(s) > 0.7f * len - leadGap + 0.5f) { backingUp = true; backTo = 0.7f * len + 0.3f; backFrom = s; }
                return;
            }
            route.laneFrom = route.lane; route.lane = want; route.changeAt = s; route.changeLen = len;
            laneHold = 4f; stuckFor = 0f; laneChanges++;
            if (overtake) overtakes++;
            if (plan.at >= 0) Autopilot.PlanTurn(plan, route, plan.at, plan.turn);
        }

        public static bool NEAR_ON = System.Environment.GetEnvironmentVariable("NEARON") != "0", LOOK_ON = System.Environment.GetEnvironmentVariable("LOOKON") != "0", ASK_IN = System.Environment.GetEnvironmentVariable("ASKIN") != "0";
        /// <summary>The lane for the turn at the junction after the next one, when the way goes straight on at the next: -1 none.</summary>
        int NextLane()
        {
            if (!hasDest || !egoTurns || plan.turn != 0 || plan.at < 0 || plan.active) return -1;
            Vector2 f = Fwd(route), J = JunctionAt(route, plan.at), n = J + f * World.PITCH;
            if (!StaysIn(route, plan.at, 0)) return -1;
            // (The destination on the stretch between: pulls in for it by itself.)
            if (CostFrom(J, f) < World.PITCH) return -1;
            int t = BestTurn(n, f);
            int k = route.axis == Axis.NS ? Mathf.RoundToInt(n.y / World.PITCH) : Mathf.RoundToInt(n.x / World.PITCH);
            return t == 0 ? -1 : t > 0 || Round.On(route.axis, route.road, k) ? 1 : 0;
        }

        /// <summary>Would the tail be over the kerb of the road it is on?</summary>
        bool OffRoad(float x, float z, float heading)
        {
            float tx = x - Mathf.Sin(heading) * World.CAR_HALF_L, tz = z - Mathf.Cos(heading) * World.CAR_HALF_L;
            float now = Mathf.Abs(route.Across(ego.x - Mathf.Sin(ego.heading) * World.CAR_HALF_L, ego.z - Mathf.Cos(ego.heading) * World.CAR_HALF_L) - World.RoadPos(route.road));
            float then = Mathf.Abs(route.Across(tx, tz) - World.RoadPos(route.road)); // (one over it already may still come back)
            return then > World.HALF - World.CAR_HALF_W - 0.1f && then > now;
        }

        /// <summary>The front of the car at (x, z, heading), 8 cm wider than it is, on a vehicle there?</summary>
        bool NoseHits(float x, float z, float heading)
        {
            float half = egoHalfL / 2f, nx = x + Mathf.Sin(heading) * half, nz = z + Mathf.Cos(heading) * half;
            foreach (var n in traffic.everything)
                if (Mathf.Abs(n.x - nx) < 9f && Mathf.Abs(n.z - nz) < 9f && World.Overlap(nx, nz, heading, half + 0.08f, World.CAR_HALF_W + 0.08f, n.x, n.z, n.heading, n.halfL, n.halfW)) return true;
            return false;
        }

        /// <summary>Reversing slowly, coming straight with the road, until there is room to swing out round the car ahead.</summary>
        Command BackUp()
        {
            float s = route.Along(ego.x, ego.z);
            Lead(s, out float gap);
            bool someone = false;
            if (people != null)
                foreach (var w in people.all)
                {
                    if (!w.active) continue;
                    float b = (s - route.Along(w.x, w.z)) * route.dir, side = Mathf.Abs(route.Across(w.x, w.z) - route.Across(ego.x, ego.z));
                    if (b > 0f && b < egoHalfL + 6f && side < 2.2f) someone = true;
                }
            // Reversing but not moving (pressed against something behind, a corner on a car): stop trying.
            backStill = ego.v > -0.05f ? backStill + stepDt : 0f;
            // Nor back into something: the car is often at an angle, its tail swinging into the next lane.
            // Looking as far back as it would roll while stopping, plus a margin: at an angle across the lanes its
            // rear corner reaches the car behind before the lane's free length runs out (it backed into one at 1.2 m/s).
            float look = 0.6f + Mathf.Abs(ego.v) * 0.6f;
            // The wheel turned so that it comes straight with the road as it goes back: standing half turned into a lane change it
            // backed six metres straight along itself, tail first over the kerb, and then hit a post there setting off.
            float skewed = Mathf.DeltaAngle(route.Heading() * Mathf.Rad2Deg, ego.heading * Mathf.Rad2Deg) * Mathf.Deg2Rad, straighten = Mathf.Clamp(1.5f * skewed, -0.4f, 0.4f);
            // (Its nose swings out as it does: 15 cm from the corner of a bus standing at its stop, half turned to go round it, it wiped its own
            // corner along the bus. Straight back first, until the nose is clear.)
            if (straighten != 0f)
                for (float d = 0.1f; d < look; d += 0.1f)
                {
                    float h = ego.heading - d * Mathf.Tan(straighten) / 2.9f, m = (ego.heading + h) / 2f;
                    if (NoseHits(ego.x - Mathf.Sin(m) * d, ego.z - Mathf.Cos(m) * d, h)) { straighten = 0f; break; }
                }
            float turned = ego.heading - look * Mathf.Tan(straighten) / 2.9f, mid = (ego.heading + turned) / 2f;
            float bx = ego.x - Mathf.Sin(mid) * look, bz = ego.z - Mathf.Cos(mid) * look;
            bool behindHit = Touches(bx, bz, turned) || OffRoad(bx, bz, turned);
            // (`backTo` infinite: only `backFor` counts. As 99, with nothing ahead at all it was done before it began.)
            bool done = someone || behindHit || backStill > 1f || gap > backTo || RoomBehind(s) < 1.0f || (s - backFrom) * -route.dir >= backFor;
            if (done && ego.v > -0.05f) { backingUp = false; backFor = 99f; backStill = 0f; return new Command { accel = 0f }; }
            return new Command { steer = straighten, accel = done ? 3f : (ego.v > -1.2f ? -1.5f : 0f), reverse = true };
        }

        public void Respawn()
        {
            Signals.EgoGoI = Signals.EgoGoJ = -1; Signals.EgoCourtesyI = Signals.EgoCourtesyJ = -1; egoGoK = -1; egoLineWait = 0f; traffic.egoArriveT = -1f;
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
                for (int k = 0; k < World.N_ROADS; k++) if (Mathf.Abs(s - World.RoadPos(k)) < World.STOP_DIST + World.CAR_HALF_L + 3f) inJunction = true; // (its front short of the line)
                if (inJunction) continue;
                if (r.dir > 0 ? s > World.CITY : s < 0f) continue; // on its way out of the city already
                Vector2 at = r.Point(s);
                bool blocked = false;
                foreach (var n in traffic.everything) if (Vector2.Distance(new Vector2(n.x, n.z), at) < 18f) blocked = true;
                // Nor with someone on foot on the road just ahead (put down at 8.5 m/s, 5.6 m short of someone on a crossing, it passed them by half a metre).
                if (people != null) foreach (var w in people.all)
                {
                    float ahead = (r.Along(w.x, w.z) - s) * r.dir;
                    if (w.active && ahead > -World.CAR_HALF_L - 1f && ahead < 35f && Mathf.Abs((r.axis == Axis.NS ? w.x : w.z) - World.RoadPos(r.road)) < World.HALF + 0.5f) blocked = true;
                }
                if (blocked) continue;
                float room = r.NextStop(s).dist - 4f;
                if (room < 30f) continue;
                float v = Mathf.Min(rnd.Next() * Autopilot.CRUISE_SPEED, Mathf.Sqrt(2f * 1.5f * room));
                PlaceEgo(at.x, at.y, r.Heading(), v);
                route = r;
                backingUp = false; stuckFor = 0f; laneHold = 0f;
                plan.at = -1; plan.turn = 0; plan.active = false; plan.go = false;
                return;
            }
        }
    }
}
