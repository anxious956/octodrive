// The car's own screen: a simplified, dark view of what the car knows (lanes, other cars, its
// planned path and the next traffic light), drawn by a second camera into a corner of the screen.
// Its objects live far below the city (VIZ_Y), where the main camera never looks.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using static OctoDrive.World;

namespace OctoDrive
{
    public class CarDisplay
    {
        public const float VIZ_Y = -2000f;
        public Camera camera;
        public RenderTexture texture;

        GameObject root, ego, stopBar, pin;
        /// <summary>Icons for what the cameras pick out, a pool per class, shown for each live track.</summary>
        readonly Dictionary<Kind, List<GameObject>> pools = new Dictionary<Kind, List<GameObject>>();
        readonly Dictionary<Kind, int> used = new Dictionary<Kind, int>();
        Material warn;
        string seenLine = "";
        Mesh routeMesh;
        Mesh pathMesh;
        Light? nextLight;
        float nextDist;
        string status = "";
        float speedKmh, sightM; int limitKmh = 50;
        // For the captures, which draw these lines themselves (OnGUI does not run there).
        public float SpeedKmh => speedKmh; public float SightM => sightM; public int LimitKmh => limitKmh;
        /// <summary>The sign for the junction ahead when it has no lights (DUR, YOL VER, main road), else null.</summary>
        Material junctionSign;
        public Material JunctionSign => junctionSign;
        float camYaw = float.NaN, camAt = -1f;

        static Vector3 V(float x, float y, float z) => ToUnity(x, VIZ_Y + y, z);

        public void Build(Transform parent, Simulation sim)
        {
            root = new GameObject("Car display");
            root.transform.SetParent(parent, false);
            var batches = new Dictionary<Material, List<CombineInstance>>();
            void Quad(Material m, float x, float z, float sx, float sz, float y)
            {
                if (!batches.TryGetValue(m, out var l)) batches[m] = l = new List<CombineInstance>();
                l.Add(new CombineInstance { mesh = Look.Cube, transform = Matrix4x4.TRS(V(x, y, z), Quaternion.identity, new Vector3(sx, 0.02f, sz)) });
            }
            float span = CITY + 2 * EXT, mid = CITY / 2;
            var road = Look.Get("VizRoad");
            var line = Look.Get("VizLine");
            Quad(Look.Get("VizGround"), mid, mid, 3000, 3000, -0.05f);
            for (int k = 0; k < N_ROADS; k++)
            {
                Quad(road, RoadPos(k), mid, ROAD_W, span, 0f);
                Quad(road, mid, RoadPos(k), span, ROAD_W, 0.001f);
            }
            float margin = HALF + 4.5f;
            var segs = new List<Vector2> { new Vector2(-EXT, RoadPos(0) - margin) };
            for (int k = 0; k < N_ROADS - 1; k++) segs.Add(new Vector2(RoadPos(k) + margin, RoadPos(k + 1) - margin));
            segs.Add(new Vector2(RoadPos(N_ROADS - 1) + margin, CITY + EXT));
            for (int k = 0; k < N_ROADS; k++)
                foreach (var s in segs)
                    foreach (float off in new[] { -(HALF - 0.25f), -0.15f, 0.15f, HALF - 0.25f })
                    {
                        Quad(line, RoadPos(k) + off, (s.x + s.y) / 2, 0.12f, s.y - s.x, 0.01f);
                        Quad(line, (s.x + s.y) / 2, RoadPos(k) + off, s.y - s.x, 0.12f, 0.01f);
                    }
            // The lane lines between the two lanes each way (dashes, 3 m in 9), and the zebra crossings, at the
            // junctions and mid-block: the road read as one grey slab.
            foreach (var sg in segs)
                for (float a = sg.x + 1f; a + 3f < sg.y; a += 9f)
                    for (int k = 0; k < N_ROADS; k++)
                        foreach (float off in new[] { -3.5f, 3.5f })
                        {
                            Quad(line, RoadPos(k) + off, a + 1.5f, 0.12f, 3f, 0.01f);
                            Quad(line, a + 1.5f, RoadPos(k) + off, 3f, 0.12f, 0.01f);
                        }
            void Zebra(Axis axis, int k, float at)
            {
                for (float c = -HALF + 0.6f; c < HALF - 0.3f; c += 1.1f)
                    if (axis == Axis.NS) Quad(line, RoadPos(k) + c, at, 0.55f, ZEBRA_W, 0.012f);
                    else Quad(line, at, RoadPos(k) + c, ZEBRA_W, 0.55f, 0.012f);
            }
            for (int k = 0; k < N_ROADS; k++)
                for (int j = 0; j < N_ROADS; j++)
                    foreach (float side in new[] { -1f, 1f })
                    {
                        Zebra(Axis.NS, k, RoadPos(j) + side * WALK);
                        Zebra(Axis.EW, k, RoadPos(j) + side * WALK);
                    }
            foreach (Axis axis in new[] { Axis.NS, Axis.EW })
                for (int k = 0; k < N_ROADS; k++)
                    for (int zs = 0; zs < N_ROADS - 1; zs++)
                        if (MidZebra(axis, k, zs)) Zebra(axis, k, ZebraPos(zs));
            // The roundabout: its island as a ring, and the inner lane's end each way in (an edge line to the
            // YOL VER line, slanting bars across the lane).
            {
                var rc = Round.Centre;
                void Put(Mesh m, Material mat, Matrix4x4 trs)
                {
                    if (!batches.TryGetValue(mat, out var l)) batches[mat] = l = new List<CombineInstance>();
                    l.Add(new CombineInstance { mesh = m, transform = trs });
                }
                Put(Look.Cylinder, line, Matrix4x4.TRS(V(rc.x, 0.014f, rc.y), Quaternion.identity, new Vector3(2f * Round.ISLAND, 0.01f, 2f * Round.ISLAND)));
                Put(Look.Cylinder, Look.Get("VizGround"), Matrix4x4.TRS(V(rc.x, 0.02f, rc.y), Quaternion.identity, new Vector3(2f * Round.ISLAND - 0.5f, 0.01f, 2f * Round.ISLAND - 0.5f)));
                foreach (Axis axis in new[] { Axis.NS, Axis.EW })
                    foreach (int dir in new[] { 1, -1 })
                    {
                        var f = axis == Axis.NS ? new Vector2(0f, dir) : new Vector2(dir, 0f);
                        var rt = new Vector2(-f.y, f.x);
                        Vector2 P(float lat, float al) => rc + rt * lat + f * al;
                        void Bar(Vector2 a, Vector2 b2, float w)
                        {
                            var d = b2 - a; var m = (a + b2) / 2f;
                            Put(Look.Cube, line, Matrix4x4.TRS(V(m.x, 0.012f, m.y), Yaw(Mathf.Atan2(d.x, d.y)), new Vector3(w, 0.02f, d.magnitude)));
                        }
                        Bar(P(3.5f, -Round.LANE_END - 2f), P(3.5f, -STOP_DIST), 0.12f);
                        for (float al = -Round.LANE_END + 1.5f; al < -STOP_DIST - 1f; al += 2.2f) Bar(P(0.45f, al - 1.4f), P(3.2f, al + 1.4f), 0.25f);
                    }
            }
            foreach (var pair in batches)
            {
                var mesh = new Mesh { indexFormat = IndexFormat.UInt32 };
                mesh.CombineMeshes(pair.Value.ToArray(), true, true);
                var go = new GameObject("Display " + pair.Key.name);
                go.transform.SetParent(root.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = pair.Key; mr.shadowCastingMode = ShadowCastingMode.Off;
            }

            ego = Look.Car("Display ego", Color.white, true, out _);
            ego.transform.SetParent(root.transform, false);
            warn = Look.Get("VizWarn");
            foreach (var r in root.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = ShadowCastingMode.Off;

            pathMesh = new Mesh { name = "Path" };
            var path = new GameObject("Display path");
            path.transform.SetParent(root.transform, false);
            path.AddComponent<MeshFilter>().sharedMesh = pathMesh;
            path.AddComponent<MeshRenderer>().sharedMaterial = Look.Get("VizPath");

            stopBar = Look.Part(root, Look.Cube, Look.Get("VizStop"), Vector3.zero, new Vector3(3.2f, 0.05f, 0.5f));

            // The way to the destination (thin, under the lane path) and the destination's pin.
            routeMesh = new Mesh { name = "Route" };
            var route = new GameObject("Display route");
            route.transform.SetParent(root.transform, false);
            route.AddComponent<MeshFilter>().sharedMesh = routeMesh;
            var rr = route.AddComponent<MeshRenderer>(); rr.sharedMaterial = Look.Get("VizPath"); rr.shadowCastingMode = ShadowCastingMode.Off;
            pin = new GameObject("Display pin");
            pin.transform.SetParent(root.transform, false);
            Look.Part(pin, Look.Cylinder, Look.Get("VizStop"), new Vector3(0f, 1.6f, 0f), new Vector3(0.25f, 1.6f, 0.25f));
            Look.Part(pin, Look.Sphere, Look.Get("VizStop"), new Vector3(0f, 3.4f, 0f), new Vector3(1.4f, 1.4f, 1.4f));

            texture = new RenderTexture(1280, 720, 24) { name = "Car display", antiAliasing = 4 };
            var camGo = new GameObject("Display camera");
            camGo.transform.SetParent(root.transform, false);
            camera = camGo.AddComponent<Camera>();
            camera.targetTexture = texture;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.075f, 0.08f, 0.09f);
            camera.fieldOfView = 46f;
            camera.nearClipPlane = 0.3f;
            camera.farClipPlane = 260f;
            var data = camGo.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = false;
            data.renderShadows = false;
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
        }

        public void Release()
        {
            if (texture != null) { texture.Release(); Object.DestroyImmediate(texture); }
        }

        public void Sync(Simulation sim)
        {
            var e = sim.ego;
            speedKmh = e.v * 3.6f;
            limitKmh = Mathf.RoundToInt(World.LimitAt(sim.route.axis, sim.route.road, sim.route.dir, sim.route.Along(e.x, e.z)) * 3.6f);
            sightM = Mathf.Min(sim.sightPeople, sim.sightAnimals);
            ego.transform.SetPositionAndRotation(V(e.x, 0.02f, e.z), Yaw(e.heading));
            ShowTracks(sim.perception, sim.time);

            // The planned path: along the lane, up to the stop line when the car must stop.
            var r = sim.route;
            float s = r.Along(e.x, e.z);
            // (Rolled up past a side road's line to look: still that junction, not the next one's light.)
            var stop = r.NextStop(s, Autopilot.SideCreep > 0f ? -(World.STOP_DIST - World.HALF) - 0.5f : -0.3f);
            nextLight = null;
            float length = 42f;
            bool stopping = false;
            if (stop.cross >= 0 && stop.dist < 90f)
            {
                var state = r.LightAt(stop.cross, sim.time);
                nextLight = state; nextDist = stop.dist;
                var brake = Autopilot.StopBrake(e.v, stop.dist);
                // (In a turn that line is on the road it is leaving.)
                stopping = !sim.plan.active && (state == Light.Red || (state == Light.Yellow && brake.need <= 3f));
                if (stopping) length = Mathf.Clamp(stop.dist - 1.5f, 0f, 42f);
            }
            // One way, in two widths: wide for the next 42 m or to the stop line, thin from there to the destination.
            var way = sim.WayAhead();
            Ribbon(pathMesh, way, 0f, length, 0.55f, 0.04f);
            if (sim.hasDest) Ribbon(routeMesh, way, length, float.PositiveInfinity, 0.22f, 0.03f); else routeMesh.Clear();
            pin.SetActive(sim.hasDest);
            if (sim.hasDest) pin.transform.position = V(sim.Dest.x, 0f, sim.Dest.y);

            stopBar.SetActive(nextLight.HasValue && stop.dist < 70f && !sim.plan.active);
            if (stopBar.activeSelf)
            {
                float lineS = s + r.dir * (stop.dist + CAR_HALF_L);
                var p = r.Point(lineS);
                stopBar.transform.SetPositionAndRotation(V(p.x, 0.03f, p.y), Yaw(r.Heading()));
                stopBar.GetComponent<Renderer>().sharedMaterial = Look.Get(nextLight == Light.Green ? "VizGo" : nextLight == Light.Yellow ? "LampYellow" : "VizStop");
            }
 
            junctionSign = null;
            if (sim.plan.active && sim.plan.round)
            {
                junctionSign = TrafficSigns.Roundabout;
                status = $"In the roundabout · {(sim.plan.turn > 0 ? "first exit, right" : "third exit, left")}";
                if (sim.hasDest) status += $"  ·  {sim.NavDistance():0} m to go";
                goto statusDone;
            }
            if (stop.cross >= 0 && stop.dist < 70f)
            {
                int ji = r.axis == Axis.NS ? r.road : stop.cross, jj = r.axis == Axis.NS ? stop.cross : r.road;
                if (Round.At(ji, jj))
                {
                    junctionSign = TrafficSigns.Roundabout;
                    bool held = nextLight == Light.Red;
                    status = sim.route.lane == 0 && !sim.route.Changing && stop.dist > 8f ? "Lane ends · merging right for the roundabout"
                           : held ? (e.v < 0.3f ? "Giving way at the roundabout" : $"Roundabout ahead · give way · {stop.dist:0} m")
                           : sim.plan.round && sim.plan.at == stop.cross && sim.plan.turn != 0 ? $"Roundabout · {(sim.plan.turn > 0 ? "first exit, right" : "third exit, left")}"
                           : "Roundabout · straight on";
                    if (sim.route.Changing) status = "Changing lanes";
                    if (sim.hasDest) status += $"  ·  {sim.NavDistance():0} m to go";
                    goto statusDone;
                }
                int u = Signals.UnlitIndex(ji, jj);
                if (u >= 0)
                {
                    bool side = Signals.UNLIT[u].major != r.axis, dur = Signals.UNLIT[u].dur;
                    junctionSign = !side ? TrafficSigns.MainRoad : dur ? TrafficSigns.Dur : TrafficSigns.YolVer;
                    bool held = side && nextLight == Light.Red;
                    status = !side ? $"Main road · junction {stop.dist:0} m"
                           : sim.rerouteAt == stop.cross && sim.time - sim.rerouteT < 8f ? "Rerouting: main road busy · turning right"
                           : held && Autopilot.SideCreep > 0f && e.v < 0.3f && sim.CrossingBusy(stop.cross, false) ? "Waiting for pedestrian"
                           : held && Autopilot.SideCreep > 0f ? "Rolling forward to see the main road"
                           : held ? (e.v < 0.3f ? (dur ? "Stopped at stop sign · waiting for the main road" : "Giving way to the main road")
                                                 : $"{(dur ? "Stop sign" : "Give way")} ahead · {stop.dist:0} m")
                           : "Main road clear · going";
                    if (sim.route.Changing) status = "Changing lanes";
                    if (sim.hasDest) status += $"  ·  {sim.NavDistance():0} m to go";
                    goto statusDone;
                }
            }
            status = stopping ? (e.v < 0.3f ? "Stopped for red light" : $"Stopping for {(nextLight == Light.Red ? "red" : "yellow")} light · {nextDist:0} m")
                   : sim.plan.active ? (sim.plan.turn > 0 ? "Turning right" : "Turning left")
                   : nextLight.HasValue && stop.dist < 70f ? $"Light ahead {(nextLight == Light.Green ? "green" : "yellow")} · {nextDist:0} m" : "Following lane";
            if (sim.route.Changing) status = "Changing lanes";
            if (sim.hasDest) status += $"  ·  {sim.NavDistance():0} m to go";
            else if (sim.time - sim.arrivedAt < 4f) status = "Arrived";
            statusDone:
            // A siren behind outranks the rest: out of its lane, or slowing in the other one till it is by.
            if (sim.sirenBehind < 110f && sim.sirenCar != null)
                status = (sim.sirenCar.ev == 2 ? "Fire engine" : "Ambulance") + (sim.route.lane != sim.sirenCar.lane ? " behind · making way" : " behind · moving over");

            // Low behind the car, as Tesla's screen: 8 m back, 4.5 m up, looking down the road. The view turns
            // after the car a little late, so a lane change reads as the car moving, not the world swinging.
            Vector3 car = V(e.x, 0f, e.z);
            float want = e.heading;
            float camDt = sim.time - camAt; camAt = sim.time;
            bool snap = float.IsNaN(camYaw) || camDt <= 0f || camDt > 0.5f; // a new drive, or a jump (the captures)
            camYaw = snap ? want : camYaw + Mathf.DeltaAngle(camYaw * Mathf.Rad2Deg, want * Mathf.Rad2Deg) * Mathf.Deg2Rad * Mathf.Min(1f, camDt * 3f);
            Vector3 fwd = Yaw(camYaw) * Vector3.forward;
            camera.transform.position = car - fwd * 8f + Vector3.up * 4.5f;
            camera.transform.rotation = Quaternion.LookRotation(car + fwd * 11f - camera.transform.position, Vector3.up);
        }

        /// <summary>The part of `way` from `from` to `to` metres along it, as a flat band `half` metres to each side.</summary>
        static void Ribbon(Mesh mesh, List<Vector2> way, float from, float to, float half, float y)
        {
            mesh.Clear();
            var pts = new List<Vector2>(); float d = 0f;
            for (int i = 1; i < way.Count; i++)
            {
                Vector2 a = way[i - 1], b = way[i]; float len = Vector2.Distance(a, b);
                if (len < 1e-3f) continue;
                float u0 = Mathf.Clamp01((from - d) / len), u1 = Mathf.Clamp01((to - d) / len);
                if (d + len > from && d < to)
                {
                    if (pts.Count == 0) pts.Add(Vector2.Lerp(a, b, u0));
                    pts.Add(Vector2.Lerp(a, b, u1));
                }
                d += len;
            }
            if (pts.Count < 2 || (pts.Count == 2 && (pts[1] - pts[0]).sqrMagnitude < 0.25f)) return;
            var verts = new List<Vector3>(); var tris = new List<int>();
            for (int i = 0; i < pts.Count; i++)
            {
                Vector2 dir = pts[Mathf.Min(i + 1, pts.Count - 1)] - pts[Mathf.Max(i - 1, 0)];
                var side = new Vector2(-dir.y, dir.x).normalized * half;
                verts.Add(V(pts[i].x + side.x, y, pts[i].y + side.y)); verts.Add(V(pts[i].x - side.x, y, pts[i].y - side.y));
                if (i > 0) { int o = verts.Count - 4; tris.AddRange(new[] { o, o + 2, o + 1, o + 1, o + 2, o + 3, o, o + 1, o + 2, o + 1, o + 3, o + 2 }); }
            }
            mesh.SetVertices(verts); mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
        }

        static Material sirenBlue;
        static Material SirenBlue()
        {
            if (sirenBlue == null) { sirenBlue = new Material(Look.Get("VizGo")) { name = "VizSirenBlue" }; sirenBlue.SetColor("_BaseColor", new Color(0.15f, 0.35f, 1f)); }
            return sirenBlue;
        }

        GameObject Icon(Kind k)
        {
            switch (k)
            {
                case Kind.Car: return LeadMark(Look.Car("Seen car", new Color(0.44f, 0.46f, 0.50f), true, out _));
                case Kind.Taxi: return LeadMark(Look.Car("Seen taxi", new Color(0.95f, 0.78f, 0.15f), true, out _));
                case Kind.Parked: return Look.Car("Seen parked car", new Color(0.24f, 0.25f, 0.28f), true, out _);
                case Kind.Van:
                {
                    var go = LeadMark(new GameObject("Seen van"));
                    Look.Part(go, Look.Cube, Look.Get("VizPerson"), new Vector3(0f, 1.0f, 0f), new Vector3(2f, 2f, 5.3f));
                    Look.Part(go, Look.Cube, Look.Get("LampYellow"), new Vector3(0f, 2.05f, 0f), new Vector3(1.2f, 0.1f, 0.5f)); // hazards on
                    return go;
                }
                case Kind.Works:
                {
                    var go = new GameObject("Seen roadworks");
                    var w = Look.Get("VizWarn");
                    Look.Part(go, Look.Cube, Look.Get("VizParked"), new Vector3(0f, 0.01f, 0f), new Vector3(2.6f, 0.02f, 14f));
                    for (int i = 0; i < 7; i++)
                    {
                        Look.Part(go, Look.Cylinder, w, new Vector3(-1.2f, 0.35f, -6.5f + i * 2.1f), new Vector3(0.35f, 0.35f, 0.35f));
                        Look.Part(go, Look.Cylinder, w, new Vector3(1.2f, 0.35f, -6.5f + i * 2.1f), new Vector3(0.35f, 0.35f, 0.35f));
                    }
                    Look.Part(go, Look.Cube, Look.Get("VizStop"), new Vector3(0f, 0.6f, -7f), new Vector3(2.6f, 0.4f, 0.1f));
                    return go;
                }
                case Kind.Bike:
                {
                    // A rider on a bicycle: two wheels, a frame, a figure leaning over the bars.
                    var go = LeadMark(new GameObject("Seen cyclist"), 0.9f, 2.2f);
                    var m = Look.Get("VizPerson"); var dark = Look.Get("VizLine");
                    foreach (float z in new[] { -0.55f, 0.55f })
                        Look.Part(go, Look.Cylinder, dark, new Vector3(0f, 0.34f, z), new Vector3(0.68f, 0.03f, 0.68f)).transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                    Look.Part(go, Look.Cube, dark, new Vector3(0f, 0.55f, 0f), new Vector3(0.06f, 0.06f, 1.1f));
                    Look.Part(go, Look.Capsule, m, new Vector3(0f, 1.15f, -0.05f), new Vector3(0.42f, 0.45f, 0.42f)).transform.localRotation = Quaternion.Euler(35f, 0f, 0f);
                    Look.Part(go, Look.Sphere, m, new Vector3(0f, 1.55f, 0.3f), new Vector3(0.26f, 0.26f, 0.26f));
                    return go;
                }
                case Kind.Bus:
                {
                    // Grey like the cars, long and boxy, the window band and wheels darker (white read as a plain block).
                    var go = LeadMark(new GameObject("Seen bus"), 2.9f, 12.4f);
                    var m = Look.Get("VizCar"); // (flat, as all of the screen: a lit grey came out white)
                    var dark = Look.Get("VizLine");
                    Look.Part(go, Look.Cube, m, new Vector3(0f, 1.65f, 0f), new Vector3(2.5f, 2.6f, 12f));
                    Look.Part(go, Look.Cube, m, new Vector3(0f, 3.0f, -0.5f), new Vector3(2.0f, 0.15f, 9f)); // roof units
                    Look.Part(go, Look.Cube, dark, new Vector3(0f, 2.15f, -0.2f), new Vector3(2.52f, 0.9f, 10.4f)); // the windows
                    Look.Part(go, Look.Cube, dark, new Vector3(0f, 1.95f, 6.0f), new Vector3(2.3f, 1.4f, 0.04f)); // the windscreen
                    foreach (float z in new[] { -3.6f, 3.9f })
                        foreach (float x in new[] { -1.15f, 1.15f })
                            Look.Part(go, Look.Cylinder, dark, new Vector3(x, 0.5f, z), new Vector3(1f, 0.12f, 1f)).transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                    return go;
                }
                case Kind.Ambulance:
                case Kind.FireEngine:
                {
                    // Boxy, white or red, with the light bar on the roof that flashes red and blue on a call.
                    bool fire = k == Kind.FireEngine;
                    float L = fire ? 8.8f : 5.8f, W = fire ? 2.5f : 2.1f, H = fire ? 3.0f : 2.6f;
                    var go = LeadMark(new GameObject(fire ? "Seen fire engine" : "Seen ambulance"), W + 0.4f, L + 0.6f);
                    var body = fire ? Look.Get("VizStop") : Look.Get("VizPerson");
                    Look.Part(go, Look.Cube, body, new Vector3(0f, H / 2f + 0.2f, 0f), new Vector3(W, H, L));
                    Look.Part(go, Look.Cube, Look.Get("VizLine"), new Vector3(0f, H * 0.62f, L / 2f - 0.6f), new Vector3(W + 0.02f, 0.6f, 1.0f)); // the cab's windows
                    if (!fire) Look.Part(go, Look.Cube, Look.Get("VizStop"), new Vector3(0f, H * 0.42f, -0.5f), new Vector3(W + 0.03f, 0.22f, L - 1.6f)); // the red band
                    Look.Part(go, Look.Cube, Look.Get("VizStop"), new Vector3(-0.4f, H + 0.3f, L / 2f - 1.2f), new Vector3(0.7f, 0.2f, 0.35f)).name = "Bar L";
                    Look.Part(go, Look.Cube, SirenBlue(), new Vector3(0.4f, H + 0.3f, L / 2f - 1.2f), new Vector3(0.7f, 0.2f, 0.35f)).name = "Bar R";
                    return go;
                }
                case Kind.Moto:
                {
                    // A rider on a motorbike, with the box on the back.
                    var go = LeadMark(new GameObject("Seen motorbike"), 1.0f, 2.4f);
                    var m = Look.Get("VizPerson"); var dark = Look.Get("VizLine");
                    Look.Part(go, Look.Cube, dark, new Vector3(0f, 0.45f, 0f), new Vector3(0.3f, 0.5f, 1.9f));
                    Look.Part(go, Look.Capsule, m, new Vector3(0f, 1.15f, -0.05f), new Vector3(0.42f, 0.35f, 0.32f));
                    Look.Part(go, Look.Sphere, m, new Vector3(0f, 1.6f, 0.02f), new Vector3(0.3f, 0.3f, 0.3f));
                    Look.Part(go, Look.Cube, m, new Vector3(0f, 1.0f, -0.65f), new Vector3(0.45f, 0.42f, 0.42f));
                    return go;
                }
                case Kind.Pedestrian:
                case Kind.Child:
                {
                    // A small figure: legs, body, arms, head (a single capsule read as a bowling pin).
                    var go = new GameObject(k == Kind.Child ? "Seen child" : "Seen person");
                    // A fifth larger than life: at the screen's distance a life-size figure was hard to make out.
                    var fig = new GameObject("Figure"); fig.transform.SetParent(go.transform, false); fig.transform.localScale = Vector3.one * 1.2f;
                    float h = k == Kind.Child ? 0.65f : 1f;
                    var m = Look.Get(k == Kind.Child ? "VizChild" : "VizPerson");
                    foreach (float x in new[] { -0.12f, 0.12f })
                    {
                        Look.Part(fig, Look.Capsule, m, new Vector3(x, 0.45f * h, 0f), new Vector3(0.16f, 0.45f * h, 0.16f));
                        Look.Part(fig, Look.Capsule, m, new Vector3(x * 2.6f, 1.15f * h, 0f), new Vector3(0.12f, 0.32f * h, 0.12f));
                    }
                    Look.Part(fig, Look.Capsule, m, new Vector3(0f, 1.2f * h, 0f), new Vector3(0.42f, 0.38f * h, 0.26f));
                    Look.Part(fig, Look.Sphere, m, new Vector3(0f, 1.72f * h, 0f), new Vector3(0.26f * Mathf.Max(h, 0.8f), 0.28f * Mathf.Max(h, 0.8f), 0.26f * Mathf.Max(h, 0.8f)));
                    Look.Part(fig, Look.Cylinder, m, new Vector3(0f, 0.01f, 0f), new Vector3(1.3f, 0.01f, 1.3f)); // a ring on the ground
                    return go;
                }
                case Kind.Animal:
                {
                    // A four-legged figure (body, head with ears, tail), the children's orange: small, low and quick.
                    var go = new GameObject("Seen animal");
                    var m = Look.Get("VizChild");
                    Look.Part(go, Look.Capsule, m, new Vector3(0f, 0.55f, 0f), new Vector3(0.34f, 0.42f, 0.34f)).transform.localEulerAngles = new Vector3(90f, 0f, 0f);
                    Look.Part(go, Look.Sphere, m, new Vector3(0f, 0.8f, 0.55f), new Vector3(0.3f, 0.28f, 0.34f));
                    foreach (float x in new[] { -0.1f, 0.1f }) Look.Part(go, Look.Cube, m, new Vector3(x, 0.98f, 0.52f), new Vector3(0.07f, 0.14f, 0.05f));
                    foreach (float x in new[] { -0.12f, 0.12f })
                        foreach (float z in new[] { -0.28f, 0.28f })
                            Look.Part(go, Look.Capsule, m, new Vector3(x, 0.22f, z), new Vector3(0.1f, 0.22f, 0.1f));
                    Look.Part(go, Look.Capsule, m, new Vector3(0f, 0.72f, -0.55f), new Vector3(0.07f, 0.2f, 0.07f)).transform.localEulerAngles = new Vector3(-40f, 0f, 0f);
                    Look.Part(go, Look.Cylinder, m, new Vector3(0f, 0.01f, 0f), new Vector3(1.1f, 0.01f, 1.1f));
                    return go;
                }
                default:
                {
                    var go = new GameObject("Seen light");
                    Look.Part(go, Look.Cylinder, Look.Get("VizLine"), new Vector3(0f, 1.6f, 0f), new Vector3(0.18f, 1.6f, 0.18f));
                    Look.Part(go, Look.Cube, Look.Get("VizParked"), new Vector3(0f, 3.4f, 0f), new Vector3(0.6f, 1.5f, 0.5f));
                    Look.Part(go, Look.Sphere, Look.Get("VizGo"), new Vector3(0f, 3.4f, -0.3f), new Vector3(0.5f, 0.5f, 0.2f)).name = "Lamp";
                    return go;
                }
            }
        }

        /// <summary>A blue plate under a car's icon, lit when it is the car we follow.</summary>
        static GameObject LeadMark(GameObject car, float w = 2.5f, float l = 5.4f)
        {
            var m = Look.Part(car, Look.Cube, Look.Get("VizPath"), new Vector3(0f, 0.005f, 0f), new Vector3(w, 0.01f, l));
            m.name = "Lead mark"; m.SetActive(false);
            return car;
        }

        Light? shownLight;

        void ShowTracks(Perception p, float now)
        {
            shownLight = null;
            foreach (Kind k in System.Enum.GetValues(typeof(Kind))) used[k] = 0;
            foreach (var t in p.tracks)
            {
                if (t.conf < 0.02f) continue;
                if (t.kind == Kind.Light) shownLight = t.light;
                if (!pools.TryGetValue(t.kind, out var pool)) pools[t.kind] = pool = new List<GameObject>();
                int i = used[t.kind]++;
                if (i == pool.Count)
                {
                    var go = Icon(t.kind);
                    go.transform.SetParent(root.transform, false);
                    foreach (var r in go.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = ShadowCastingMode.Off;
                    pool.Add(go);
                }
                var icon = pool[i];
                icon.SetActive(true);
                icon.transform.SetPositionAndRotation(V(t.x, 0.02f, t.z), Yaw(t.heading));
                // Grows in as it is picked up and shrinks away as it is lost, rather than popping.
                icon.transform.localScale = Vector3.one * Mathf.Lerp(0.6f, 1f, Mathf.SmoothStep(0f, 1f, t.conf));
                var mark = icon.transform.Find("Lead mark");
                if (mark != null && mark.gameObject.activeSelf != t.lead) mark.gameObject.SetActive(t.lead);
                if (t.kind == Kind.Pedestrian || t.kind == Kind.Child || t.kind == Kind.Animal)
                {
                    // Someone on or stepping into the road: drawn in warning colour.
                    var want = t.crossing ? warn : Look.Get(t.kind == Kind.Pedestrian ? "VizPerson" : "VizChild");
                    foreach (var r in icon.GetComponentsInChildren<Renderer>()) r.sharedMaterial = want;
                }
                if (t.kind == Kind.Ambulance || t.kind == Kind.FireEngine)
                {
                    // On a call: the bar's halves swap red and blue four times a second; off it, both dark.
                    bool flip = Mathf.Repeat(now * 4f, 2f) < 1f;
                    var l = icon.transform.Find("Bar L").GetComponent<Renderer>(); var r = icon.transform.Find("Bar R").GetComponent<Renderer>();
                    l.sharedMaterial = !t.siren ? Look.Get("VizLine") : flip ? Look.Get("VizStop") : SirenBlue();
                    r.sharedMaterial = !t.siren ? Look.Get("VizLine") : flip ? SirenBlue() : Look.Get("VizStop");
                }
                if (t.kind == Kind.Light)
                    icon.transform.Find("Lamp").GetComponent<Renderer>().sharedMaterial = Look.Get(t.light == Light.Green ? "VizGo" : t.light == Light.Yellow ? "LampYellow" : "VizStop");
            }
            foreach (var pair in pools)
                for (int i = used[pair.Key]; i < pair.Value.Count; i++) pair.Value[i].SetActive(false);
            var c = p.counts;
            int cars = c[(int)Kind.Car] + c[(int)Kind.Taxi], people = c[(int)Kind.Pedestrian] + c[(int)Kind.Child];
            string extra = (c[(int)Kind.Bus] > 0 ? $" · {c[(int)Kind.Bus]} bus" : "") + (c[(int)Kind.Moto] > 0 ? $" · {c[(int)Kind.Moto]} motorbike" : "") + (c[(int)Kind.Bike] > 0 ? $" · {c[(int)Kind.Bike]} cyclist" : "") + (c[(int)Kind.Van] > 0 ? $" · {c[(int)Kind.Van]} van" : "") + (c[(int)Kind.Works] > 0 ? $" · roadworks" : "") + (c[(int)Kind.Animal] > 0 ? $" · {c[(int)Kind.Animal]} animal" : "")
                         + (c[(int)Kind.Ambulance] > 0 ? " · ambulance" : "") + (c[(int)Kind.FireEngine] > 0 ? " · fire engine" : "");
            seenLine = $"{cars} cars{(c[(int)Kind.Taxi] > 0 ? $" ({c[(int)Kind.Taxi]} taxi)" : "")} · {c[(int)Kind.Parked]} parked · {people} people{(c[(int)Kind.Child] > 0 ? $" ({c[(int)Kind.Child]} child)" : "")}{extra}";
        }

        /// <summary>Draws the display in the lower-left corner, with the car's speed and status.</summary>
        public void DrawGui()
        {
            if (texture == null) return;
            float w = Mathf.Min(560f, Screen.width * 0.36f), h = w * 9f / 16f;
            var rect = new Rect(16, Screen.height - h - 16, w, h);
            GUI.DrawTexture(rect, texture, ScaleMode.ScaleAndCrop);
            var big = new GUIStyle(GUI.skin.label) { fontSize = 30, fontStyle = FontStyle.Bold };
            big.normal.textColor = Color.white;
            var small = new GUIStyle(GUI.skin.label) { fontSize = 20 };
            small.normal.textColor = Color.white;
            var seen = new GUIStyle(small) { fontSize = 16, clipping = TextClipping.Clip, wordWrap = true };
            // Orange once 5 km/h over the limit; the limit as its sign beside the speed, under them what the car sees.
            if (speedKmh > limitKmh + 5f) big.normal.textColor = new Color(1f, 0.6f, 0.15f);
            GUI.Label(new Rect(rect.x + 14, rect.y + 8, 220, 40), $"{speedKmh:0} km/h", big);
            var limitTex = TrafficSigns.Limit(limitKmh).mainTexture;
            GUI.DrawTexture(new Rect(rect.x + 150, rect.y + 10, 36, 36), limitTex, ScaleMode.ScaleToFit, true);
            if (junctionSign != null) GUI.DrawTexture(new Rect(rect.x + 192, rect.y + 8, 40, 40), junctionSign.mainTexture, ScaleMode.ScaleToFit, true);
            GUI.Label(new Rect(rect.x + 14, rect.y + 48, w - 70, 44), sightM < 500f ? $"sight {sightM:0} m · {seenLine}" : seenLine, seen);
            // The status on a dark band across the bottom, to read at a glance.
            var oldC = GUI.color; GUI.color = new Color(0f, 0f, 0f, 0.55f);
            GUI.DrawTexture(new Rect(rect.x, rect.yMax - 36, w, 36), Texture2D.whiteTexture);
            GUI.color = oldC;
            GUI.Label(new Rect(rect.x + 14, rect.yMax - 33, w - 28, 30), status, small);
            if (shownLight.HasValue)
            {
                // The light for our lane, in the top right corner: three lamps, the lit one bright.
                float lx = rect.xMax - 36f, ly = rect.y + 8f;
                var old = GUI.color;
                GUI.color = new Color(0.1f, 0.1f, 0.11f, 0.95f); GUI.DrawTexture(new Rect(lx, ly, 22f, 58f), Texture2D.whiteTexture);
                Color[] on = { new Color(1f, 0.2f, 0.15f), new Color(1f, 0.7f, 0.1f), new Color(0.2f, 0.95f, 0.45f) };
                int lit = shownLight == Light.Red ? 0 : shownLight == Light.Yellow ? 1 : 2;
                for (int i = 0; i < 3; i++) { GUI.color = i == lit ? on[i] : on[i] * 0.25f; GUI.DrawTexture(new Rect(lx + 4f, ly + 4f + i * 17.5f, 14f, 14f), Texture2D.whiteTexture); }
                GUI.color = old;
            }
        }

        public string Status => status;
        public string SeenLine => seenLine;
    }
}
