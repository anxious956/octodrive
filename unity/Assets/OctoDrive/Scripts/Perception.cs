// What the car's cameras make of the world, as a Tesla-style car shows it on its screen: each thing it has
// picked out, with its class, where it is (with a little measuring noise that grows with distance), how
// sure it is, and for a while after it has gone out of sight. Built from the simulation's own truth, but only
// what eight cameras round the car could see: in range for the direction (far ahead, less to the sides, least
// behind) and not hidden behind a building, a wall, a trunk or a parked car. Pure C#, so it runs headless.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace OctoDrive
{
    public enum Kind { Car, Taxi, Parked, Pedestrian, Child, Light, Van, Works, Bike, Moto, Bus, Animal, Ambulance, FireEngine }

    public class Track
    {
        public int id; public Kind kind;
        public float x, z, heading, v;
        /// <summary>0..1: rises while seen, falls once out of sight; gone at 0.</summary>
        public float conf;
        public bool seen; public float lastSeen;
        /// <summary>A traffic light: its state for our road, and the junction.</summary>
        public Light light; public int junction;
        /// <summary>Moving across our way within the next seconds: drawn in warning colours.</summary>
        public bool crossing;
        /// <summary>The car we follow (drawn in blue, as Tesla's screen does).</summary>
        public bool lead;
        /// <summary>An ambulance or fire engine with its lights going.</summary>
        public bool siren;
        /// <summary>Shown on the screen: seen on 3 of the last 5 looks, and until 5 are missed.</summary>
        public bool shown; internal int hits;
        internal bool mislabel;
        internal object key; internal bool touched;
    }

    public class Perception
    {
        public const float HZ = 10f;
        /// <summary>Camera reach by bearing from the nose: ahead, to the sides, behind (m).</summary>
        public const float FRONT = 120f, SIDE = 90f, BACK = 60f;
        /// <summary>How far cars are made out, as a share of the reach: their lights show at night, so only rain
        /// shortens it (cars waiting at a side road's line look 70 m along the main road).</summary>
        public float carVisibility = 1f;
        /// <summary>How far off a motorcycle is made out in clear weather (m; 0: as far as a car, its light is on). It was 60, a bicycle's: at night
        /// 42 and in rain 36 m, 3 and 2.6 s at 14 m/s, while the ego waits for a gap of 5.5 s at a main road: it pulled out in front of ones it could
        /// not know of (235 staged a weather: touched 4 at night and 4 in rain, one crash each; now 1 and 1, as with a car, no crash).</summary>
        public static float MotoReach = 0f;
        /// <summary>A parked saloon's footprint (the cameras, high on the windscreen, see over one to a car beyond).</summary>
        static bool CarSized(Rect o)
        {
            float l = Mathf.Max(o.width, o.height), w = Mathf.Min(o.width, o.height);
            return l >= 3.5f && l <= 7f && w >= 1.5f && w <= 2.6f;
        }
        /// <summary>The smallest solid thing (its longer side, m) that hides a car behind it.</summary>
        const float CAR_HIDER = 1.2f;
        public readonly List<Track> tracks = new List<Track>();
        readonly Dictionary<object, Track> byKey = new Dictionary<object, Track>();
        /// <summary>Set by the Unity side: which traffic cars are taxis.</summary>
        public Func<Npc, bool> isTaxi;
        /// <summary>How far the cameras see, as a share of their clear-day reach (night, rain: less).</summary>
        public float visibility = 1f;
        readonly Rng rng = new Rng(80085u);
        float timer; int nextId = 1;
        List<Rect> parked;

        /// <summary>Counts by class of what is seen now, for the screen's summary line.</summary>
        public readonly int[] counts = new int[Enum.GetValues(typeof(Kind)).Length];

        public void Update(Simulation sim, float dt)
        {
            if (parked == null)
            {
                // Parked cars: the car-sized boxes among the solid things (posts and trees are smaller, walls longer).
                parked = new List<Rect>();
                foreach (var o in sim.obstacles)
                {
                    if (CarSized(o)) parked.Add(o);
                }
            }
            timer += dt;
            // Between looks the tracks coast on their speed, and fade if not seen.
            foreach (var t in tracks)
            {
                t.x += Mathf.Sin(t.heading) * t.v * dt; t.z += Mathf.Cos(t.heading) * t.v * dt;
                t.conf = Mathf.MoveTowards(t.conf, t.shown ? 1f : 0f, dt / 0.25f); // fade in and out over a quarter second
            }
            if (timer >= 1f / HZ) { timer = 0f; Look(sim); }
            tracks.RemoveAll(t => { if (t.hits > 0 || t.conf > 0f) return false; byKey.Remove(t.key); return true; });
        }

        /// <summary>A bus or a van hides the car behind it, and the road.
        /// Off: with it on, a bus at its stop beside a YOL VER junction hides the next lane for as long as it stands, and 77
        /// crossings of 400 were not done in a minute (12 with it off). A known limit: the car sees cars through buses.</summary>
        public static bool HideBehindBuses = false;
        void Look(Simulation sim)
        {
            var e = sim.ego;
            float sn = Mathf.Sin(e.heading), cs = Mathf.Cos(e.heading);
            float ax = e.x + sn * 0.5f, az = e.z + cs * 0.5f; // the cameras: behind the windscreen, on the pillars
            foreach (var t in tracks) t.touched = false;
            Array.Clear(counts, 0, counts.Length);

            bool InRange(float x, float z, out float d) => Reach(e, x, z, visibility, out d);
            bool CarInRange(float x, float z, out float d) => Reach(e, x, z, carVisibility, out d);

            // Other cars: hidden by solid things and by parked cars, not by each other (the cameras sit high
            // enough to see over one car to the next, mostly).
            foreach (var n in sim.traffic.npcs)
            {
                if (!CarInRange(n.x, n.z, out float d)) continue;
                // (A tree trunk, a post or a bin hides none of a car: only buildings, walls, kiosks, parked cars.)
                if (!Clear(sim.obstacles, ax, az, n.x, n.z, null, CAR_HIDER, true)) continue;
                if (HideBehindBuses && !n.Bus)
                {
                    // Hidden only if nose, middle and tail all are (as Simulation.FindUnseen takes it for the road it cannot see).
                    float ns = Mathf.Sin(n.heading) * 2f, nc = Mathf.Cos(n.heading) * 2f;
                    if (sim.BehindBus(ax, az, n.x, n.z, n) && sim.BehindBus(ax, az, n.x + ns, n.z + nc, n) && sim.BehindBus(ax, az, n.x - ns, n.z - nc, n)) continue;
                }
                var kind = n.Ems ? (n.ev == 2 ? Kind.FireEngine : Kind.Ambulance) : n.Bus ? Kind.Bus : n.Bike ? Kind.Bike : n.Moto ? Kind.Moto : isTaxi != null && isTaxi(n) ? Kind.Taxi : Kind.Car;
                if (n.Bike && d > 60f * visibility || n.Moto && MotoReach > 0f && d > MotoReach * visibility) continue; // small: seen nearer than a car
                See(n, kind, n.x, n.z, n.heading, n.v, d, sim.time, false).siren = n.siren;
            }
            // Things standing in the road: a double-parked van, roadworks behind cones.
            foreach (var b in sim.traffic.blockers)
            {
                if (!InRange(b.x, b.z, out float d)) continue;
                if (!Clear(sim.obstacles, ax, az, b.x, b.z, null)) continue;
                See(b, b.kind == Npc.WORKS ? Kind.Works : Kind.Van, b.x, b.z, b.heading, 0f, d, sim.time, false, exact: true);
            }
            // People: a child is hidden by a parked car, an adult only by something taller.
            if (sim.people != null)
                foreach (var w in sim.people.all)
                {
                    if (!w.active || !InRange(w.x, w.z, out float d) || d > (w.animal != 0 ? 35f : 45f) * visibility) continue; // people are small: nearer; a dog or cat nearer still
                    bool child = Child(w), low = child || w.animal != 0;
                    if (!sim.CanSee(w, !low)) continue; // a child, a dog or a cat is hidden by a parked car
                    var kind = w.animal != 0 ? Kind.Animal : child ? Kind.Child : Kind.Pedestrian;
                    bool crossing = w.OnCrossing || Stepping(sim, w);
                    See(w, kind, w.x, w.z, w.heading, w.stopped ? 0f : w.speed, d, sim.time, crossing);
                }
            // Parked cars.
            foreach (var r in parked)
            {
                var c = r.center;
                if (!InRange(c.x, c.y, out float d) || d > 60f) continue;
                if (!Clear(sim.obstacles, ax, az, c.x, c.y, r)) continue;
                See(r, Kind.Parked, c.x, c.y, r.width > r.height ? Mathf.PI / 2f : 0f, 0f, d, sim.time, false, exact: true);
            }
            // The traffic light for our road at the next junction ahead.
            var route = sim.route;
            var stop = route.NextStop(route.Along(e.x, e.z));
            int li = route.axis == Axis.NS ? route.road : stop.cross, lj = route.axis == Axis.NS ? stop.cross : route.road;
            if (stop.cross >= 0 && stop.dist < 90f && !Signals.Unlit(li, lj)) // (no lights there: signs, on the screen's corner)
            {
                var J = route.axis == Axis.NS ? new Vector2(World.RoadPos(route.road), World.RoadPos(stop.cross)) : new Vector2(World.RoadPos(stop.cross), World.RoadPos(route.road));
                // On the far right corner, as the city puts them; keyed by junction and our way into it.
                var at = J + (route.axis == Axis.NS ? new Vector2(-route.dir * (World.HALF + 1f), route.dir * (World.HALF + 1f)) : new Vector2(route.dir * (World.HALF + 1f), route.dir * (World.HALF + 1f)));
                var t = See((route.axis, route.road, route.dir, stop.cross), Kind.Light, at.x, at.y, 0f, 0f, stop.dist, sim.time, false, exact: true);
                t.light = route.LightAt(stop.cross, sim.time); t.junction = stop.cross;
            }
            foreach (var t in tracks)
            {
                t.seen = t.touched;
                t.hits = t.seen ? Math.Min(5, t.hits + 1) : t.hits - 1;
                if (t.hits >= 3) t.shown = true;
                if (t.hits <= 0) t.shown = false;
                t.lead = t.key == (object)sim.leadCar;
                if (t.seen) counts[(int)t.kind]++;
            }
        }

        Track See(object key, Kind kind, float x, float z, float heading, float v, float d, float time, bool crossing, bool exact = false)
        {
            if (!byKey.TryGetValue(key, out var t))
            {
                t = new Track { id = nextId++, key = key, kind = kind, x = x, z = z, heading = heading, v = v };
                // Now and then a taxi is taken for a car and a car for a taxi, and keeps that label (3%).
                t.mislabel = (kind == Kind.Taxi || kind == Kind.Car) && rng.Next() < 0.03f;
                byKey[key] = t; tracks.Add(t);
            }
            if (t.mislabel) kind = kind == Kind.Taxi ? Kind.Car : kind == Kind.Car ? Kind.Taxi : kind;
            // Measuring noise grows with distance; smoothed, as a tracker smooths it.
            float sigma = exact ? 0f : 0.1f + 0.01f * d;
            float mx = x + (rng.Next() - 0.5f) * 2f * sigma, mz = z + (rng.Next() - 0.5f) * 2f * sigma;
            t.x = Mathf.Lerp(t.x, mx, 0.6f); t.z = Mathf.Lerp(t.z, mz, 0.6f);
            // Speed from the tracker: noisy as the position is, smoothed.
            float vm = exact ? v : Mathf.Max(0f, v + (rng.Next() - 0.5f) * 2f * (0.1f + 0.012f * d));
            t.v = t.touched || t.hits > 0 ? Mathf.Lerp(t.v, vm, 0.5f) : vm;
            t.heading = heading; t.kind = kind; t.crossing = crossing;
            t.conf = Mathf.Min(1f, t.conf + (1f / HZ) / 0.3f); // sure within 0.3 s
            t.lastSeen = time; t.touched = true;
            return t;
        }

        public static bool Child(Walkers.Walker w) => w.child;

        static bool Reach(Ego e, float x, float z, float vis, out float d)
        {
            float sn = Mathf.Sin(e.heading), cs = Mathf.Cos(e.heading);
            float dx = x - e.x, dz = z - e.z; d = Mathf.Sqrt(dx * dx + dz * dz);
            if (d < 0.1f) return true;
            float c = (dx * sn + dz * cs) / d; // cos of the bearing from the nose
            float reach = c >= 0f ? Mathf.Lerp(SIDE, FRONT, c * c) : Mathf.Lerp(SIDE, BACK, c * c);
            return d < reach * vis;
        }

        /// <summary>The track of this thing (a traffic car, a person), if it is shown (seen 3 times of 5).</summary>
        public Track Of(object key) => byKey.TryGetValue(key, out var t) && t.shown ? t : null;

        /// <summary>Could the cameras see a car at this point now (in reach, no building, wall or parked car
        /// between)? For what the car cannot see round a corner.</summary>
        /// <summary>Within the cameras' reach for a car (nothing said about what stands in the way).</summary>
        public bool InCarReach(Simulation sim, float x, float z) => Reach(sim.ego, x, z, carVisibility, out _);

        public bool CanSeePoint(Simulation sim, float x, float z, Axis? lane = null)
        {
            var e = sim.ego;
            if (!Reach(e, x, z, carVisibility, out _)) return false;
            float sn = Mathf.Sin(e.heading), cs = Mathf.Cos(e.heading);
            // (A bus or a van in the way hides the road as it hides the cars on it: not seen is not empty.)
            return Clear(sim.obstacles, e.x + sn * 0.5f, e.z + cs * 0.5f, x, z, null, CAR_HIDER, true)
                && !(HideBehindBuses && sim.BehindBus(e.x + sn * 0.5f, e.z + cs * 0.5f, x, z, null, lane));
        }

        /// <summary>Walking at the kerb towards the road, close ahead of us.</summary>
        static bool Stepping(Simulation sim, Walkers.Walker w) => w.darter;

        /// <summary>Is the line between the two points clear of the solid boxes (other than `skip`)?</summary>
        static bool Clear(List<Rect> solids, float ax, float az, float bx, float bz, Rect? skip, float minSize = 0.3f, bool overCars = false)
        {
            float minX = Mathf.Min(ax, bx), maxX = Mathf.Max(ax, bx), minZ = Mathf.Min(az, bz), maxZ = Mathf.Max(az, bz);
            foreach (var r in solids)
            {
                if (r.xMax < minX || r.xMin > maxX || r.yMax < minZ || r.yMin > maxZ) continue;
                if (r.width < minSize && r.height < minSize) continue;
                if (overCars && CarSized(r)) continue;
                if (skip.HasValue && r == skip.Value) continue;
                if (r.Contains(new Vector2(bx, bz)) || r.Contains(new Vector2(ax, az))) continue;
                float t0 = 0f, t1 = 1f, dx = bx - ax, dz = bz - az;
                bool hit = true;
                for (int k = 0; k < 4 && hit; k++)
                {
                    float p = k == 0 ? -dx : k == 1 ? dx : k == 2 ? -dz : dz;
                    float q = k == 0 ? ax - r.xMin : k == 1 ? r.xMax - ax : k == 2 ? az - r.yMin : r.yMax - az;
                    if (Mathf.Abs(p) < 1e-6f) { if (q < 0f) hit = false; continue; }
                    float tt = q / p;
                    if (p < 0f) { if (tt > t1) hit = false; else if (tt > t0) t0 = tt; }
                    else { if (tt < t0) hit = false; else if (tt < t1) t1 = tt; }
                }
                if (hit && t0 < t1) return false;
            }
            return true;
        }
    }
}
