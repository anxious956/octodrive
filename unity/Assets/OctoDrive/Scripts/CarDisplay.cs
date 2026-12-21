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
        float speedKmh;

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
            ego.transform.SetPositionAndRotation(V(e.x, 0.02f, e.z), Yaw(e.heading));
            ShowTracks(sim.perception);

            // The planned path: along the lane, up to the stop line when the car must stop.
            var r = sim.route;
            float s = r.Along(e.x, e.z);
            var stop = r.NextStop(s);
            nextLight = null;
            float length = 42f;
            bool stopping = false;
            if (stop.cross >= 0 && stop.dist < 90f)
            {
                var state = r.LightAt(stop.cross, sim.time);
                nextLight = state; nextDist = stop.dist;
                var brake = Autopilot.StopBrake(e.v, stop.dist);
                stopping = state == Light.Red || (state == Light.Yellow && brake.need <= 3f);
                if (stopping) length = Mathf.Clamp(stop.dist - 1.5f, 0f, 42f);
            }
            BuildPath(r, s + r.dir * CAR_HALF_L, length);
            BuildRoute(sim);
            pin.SetActive(sim.hasDest);
            if (sim.hasDest) pin.transform.position = V(sim.Dest.x, 0f, sim.Dest.y);

            stopBar.SetActive(nextLight.HasValue && stop.dist < 70f);
            if (stopBar.activeSelf)
            {
                float lineS = s + r.dir * (stop.dist + CAR_HALF_L);
                var p = r.Point(lineS);
                stopBar.transform.SetPositionAndRotation(V(p.x, 0.03f, p.y), Yaw(r.Heading()));
                stopBar.GetComponent<Renderer>().sharedMaterial = Look.Get(nextLight == Light.Green ? "VizGo" : nextLight == Light.Yellow ? "LampYellow" : "VizStop");
            }
            status = stopping ? (e.v < 0.3f ? "Stopped for red light" : $"Stopping for {(nextLight == Light.Red ? "red" : "yellow")} light · {nextDist:0} m")
                   : nextLight.HasValue && stop.dist < 70f ? $"Light ahead {(nextLight == Light.Green ? "green" : "yellow")} · {nextDist:0} m" : "Following lane";
            if (sim.route.Changing) status = "Changing lanes";
            if (sim.hasDest) status += $"  ·  {sim.NavDistance():0} m to go";
            else if (sim.time - sim.arrivedAt < 4f) status = "Arrived";

            Vector3 car = V(e.x, 0f, e.z);
            Vector3 fwd = Yaw(e.heading) * Vector3.forward;
            camera.transform.position = car - fwd * 9f + Vector3.up * 9f;
            camera.transform.rotation = Quaternion.LookRotation(car + fwd * 12f - camera.transform.position, Vector3.up);
        }

        void BuildPath(Route r, float from, float length)
        {
            var verts = new List<Vector3>(); var tris = new List<int>();
            int steps = Mathf.Max(1, Mathf.CeilToInt(length / 2f));
            for (int k = 0; k <= steps; k++)
            {
                float s = from + r.dir * length * k / steps;
                var a = r.Point(s, 0.55f); var b = r.Point(s, -0.55f);
                verts.Add(V(a.x, 0.04f, a.y)); verts.Add(V(b.x, 0.04f, b.y));
                if (k > 0) { int i = verts.Count - 4; tris.AddRange(new[] { i, i + 2, i + 1, i + 1, i + 2, i + 3, i, i + 1, i + 2, i + 1, i + 3, i + 2 }); }
            }
            pathMesh.Clear();
            if (length < 0.5f) return;
            pathMesh.SetVertices(verts); pathMesh.SetTriangles(tris, 0);
            pathMesh.RecalculateBounds();
        }

        GameObject Icon(Kind k)
        {
            switch (k)
            {
                case Kind.Car: return Look.Car("Seen car", new Color(0.44f, 0.46f, 0.50f), true, out _);
                case Kind.Taxi: return Look.Car("Seen taxi", new Color(0.95f, 0.78f, 0.15f), true, out _);
                case Kind.Parked: return Look.Car("Seen parked car", new Color(0.24f, 0.25f, 0.28f), true, out _);
                case Kind.Van:
                {
                    var go = new GameObject("Seen van");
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
                case Kind.Pedestrian:
                case Kind.Child:
                {
                    var go = new GameObject(k == Kind.Child ? "Seen child" : "Seen person");
                    float h = k == Kind.Child ? 0.65f : 1f;
                    var m = Look.Get(k == Kind.Child ? "VizChild" : "VizPerson");
                    Look.Part(go, Look.Capsule, m, new Vector3(0f, 0.85f * h, 0f), new Vector3(0.55f, 0.85f * h, 0.55f));
                    Look.Part(go, Look.Cylinder, m, new Vector3(0f, 0.01f, 0f), new Vector3(1.3f, 0.01f, 1.3f)); // a ring on the ground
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

        void ShowTracks(Perception p)
        {
            foreach (Kind k in System.Enum.GetValues(typeof(Kind))) used[k] = 0;
            foreach (var t in p.tracks)
            {
                if (t.conf < 0.3f) continue;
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
                if (t.kind == Kind.Pedestrian || t.kind == Kind.Child)
                {
                    // Someone on or stepping into the road: drawn in warning colour.
                    var want = t.crossing ? warn : Look.Get(t.kind == Kind.Child ? "VizChild" : "VizPerson");
                    foreach (var r in icon.GetComponentsInChildren<Renderer>()) r.sharedMaterial = want;
                }
                if (t.kind == Kind.Light)
                    icon.transform.Find("Lamp").GetComponent<Renderer>().sharedMaterial = Look.Get(t.light == Light.Green ? "VizGo" : t.light == Light.Yellow ? "LampYellow" : "VizStop");
            }
            foreach (var pair in pools)
                for (int i = used[pair.Key]; i < pair.Value.Count; i++) pair.Value[i].SetActive(false);
            var c = p.counts;
            int cars = c[(int)Kind.Car] + c[(int)Kind.Taxi], people = c[(int)Kind.Pedestrian] + c[(int)Kind.Child];
            string extra = (c[(int)Kind.Van] > 0 ? $" · {c[(int)Kind.Van]} van" : "") + (c[(int)Kind.Works] > 0 ? $" · roadworks" : "");
            seenLine = $"{cars} cars{(c[(int)Kind.Taxi] > 0 ? $" ({c[(int)Kind.Taxi]} taxi)" : "")} · {c[(int)Kind.Parked]} parked · {people} people{(c[(int)Kind.Child] > 0 ? $" ({c[(int)Kind.Child]} child)" : "")}{extra}";
        }

        /// <summary>The way to the destination as a thin line along the middle of the lanes.</summary>
        void BuildRoute(Simulation sim)
        {
            routeMesh.Clear();
            if (!sim.hasDest) return;
            var pts = sim.NavPath();
            var verts = new List<Vector3>(); var tris = new List<int>();
            for (int i = 1; i < pts.Count; i++)
            {
                Vector2 a = pts[i - 1], b = pts[i], d = b - a;
                if (d.sqrMagnitude < 0.01f) continue;
                var side = new Vector2(-d.y, d.x).normalized * 0.22f;
                int o = verts.Count;
                verts.Add(V(a.x + side.x, 0.03f, a.y + side.y)); verts.Add(V(a.x - side.x, 0.03f, a.y - side.y));
                verts.Add(V(b.x + side.x, 0.03f, b.y + side.y)); verts.Add(V(b.x - side.x, 0.03f, b.y - side.y));
                tris.AddRange(new[] { o, o + 2, o + 1, o + 1, o + 2, o + 3, o, o + 1, o + 2, o + 1, o + 3, o + 2 });
            }
            routeMesh.SetVertices(verts); routeMesh.SetTriangles(tris, 0);
            routeMesh.RecalculateBounds();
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
            var small = new GUIStyle(GUI.skin.label) { fontSize = 13 };
            small.normal.textColor = new Color(0.8f, 0.82f, 0.86f);
            GUI.Label(new Rect(rect.x + 14, rect.y + 8, 220, 40), $"{speedKmh:0} km/h", big);
            GUI.Label(new Rect(rect.x + 14, rect.yMax - 28, w - 28, 22), status, small);
            var right = new GUIStyle(small) { alignment = TextAnchor.UpperRight };
            GUI.Label(new Rect(rect.x + 14, rect.y + 12, w - 28, 22), seenLine, right);
        }

        public string Status => status;
    }
}
