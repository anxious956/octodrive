using System.Collections.Generic;
// Renders still pictures of the scene without opening the editor window:
// Unity.exe -batchmode -projectPath ... -executeMethod OctoDrive.EditorTools.Capture.Run -quit
// Pictures go to the project's Captures folder.
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace OctoDrive.EditorTools
{
    public static class Capture
    {
        [MenuItem("OctoDrive/Capture pictures")]
        public static void Run()
        {
            EditorSceneManager.OpenScene(Setup.ScenePath);
            DynamicGI.UpdateEnvironment();
            var sim = Object.FindAnyObjectByType<OctoDriveSim>();
            sim.Init();
            Directory.CreateDirectory("Captures");
            SignSheet();

            sim.Advance(14f);
            Shot(sim, OctoDriveSim.CameraMode.Chase, Mood.Day, "0-warmup"); // the first frame has no colour grading yet
            Shot(sim, OctoDriveSim.CameraMode.Chase, Mood.Day, "1-chase");
            Shot(sim, OctoDriveSim.CameraMode.Low, Mood.Day, "2-low");
            sim.orbit = 145f;
            Shot(sim, OctoDriveSim.CameraMode.Orbit, Mood.Day, "5-car");
            sim.orbit = 90f;  Shot(sim, OctoDriveSim.CameraMode.Orbit, Mood.Day, "8-side");
            {
                // The ego's paint as the renderer has it (silver: metallic 0.65, smooth 0.5, coat 0.7 / 0.82).
                var seen = new HashSet<Material>();
                foreach (var r in sim.egoCar.GetComponentsInChildren<Renderer>(true))
                    foreach (var m in r.sharedMaterials)
                        if (m != null && m.HasProperty("_ClearCoatMask") && seen.Add(m))
                            Debug.Log($"OctoDrive ego paint {m.name} on {r.name} ({m.shader.name}): colour {m.GetColor("_BaseColor")}, metallic {m.GetFloat("_Metallic"):0.00}, smooth {m.GetFloat("_Smoothness"):0.00}, coat {m.GetFloat("_ClearCoatMask"):0.00} / {m.GetFloat("_ClearCoatSmoothness"):0.00}, keyword {m.IsKeywordEnabled("_CLEARCOAT")}");
            }
            sim.orbit = 180f; Shot(sim, OctoDriveSim.CameraMode.Orbit, Mood.Day, "9-front");
            sim.orbit = 35f;  Shot(sim, OctoDriveSim.CameraMode.Orbit, Mood.Day, "10-rear");
            sim.Advance(9f);
            Shot(sim, OctoDriveSim.CameraMode.Top, Mood.Day, "3-top");
            Shot(sim, OctoDriveSim.CameraMode.Chase, Mood.Night, "4-night");
            Shot(sim, OctoDriveSim.CameraMode.Chase, Mood.Sunset, "6-sunset");
            Shot(sim, OctoDriveSim.CameraMode.Low, Mood.Rain, "7-rain");
            Shot(sim, OctoDriveSim.CameraMode.Chase, Mood.Rain, "7b-rain-chase");
            {
                // Parked cars must show no lit lamp in any weather.
                int lit = 0, mats = 0; var litNames = new HashSet<string>();
                foreach (var pc in sim.city.parkedCars)
                    foreach (var r in pc.GetComponentsInChildren<Renderer>(true))
                        foreach (var m in r.sharedMaterials)
                        {
                            if (m == null || !m.HasProperty("_EmissionColor")) continue;
                            mats++;
                            var e = m.GetColor("_EmissionColor");
                            if (m.IsKeywordEnabled("_EMISSION") && e.maxColorComponent > 0.01f) { lit++; litNames.Add(m.name + " on " + r.name); }
                        }
                Debug.Log($"OctoDrive parked lamps in the rain: {lit} lit materials of {mats} on {sim.city.parkedCars.Count} parked cars: {string.Join(", ", litNames)}");
            }
            // A street-level look at parked cars: the nearest car park or service lane to the start.
            if (sim.city != null && sim.city.parkedCars.Count > 0)
            {
                var car = sim.egoCar.transform.position;
                GameObject near = null; float best = float.MaxValue;
                foreach (var p in sim.city.parkedCars)
                {
                    float d = (p.transform.position - car).sqrMagnitude;
                    if (d < best) { best = d; near = p; }
                }
                sim.mood = Mood.Day; sim.cameraMode = OctoDriveSim.CameraMode.Chase; sim.Sync(true);
                var at = near.transform.position;
                var cam = sim.mainCamera.transform;
                // From the road side (a car in a kerbside bay has the shop awnings on its other side).
                var side = near.transform.right;
                var tryAt = at + side * 6f;
                if (World.Ground(-tryAt.x, tryAt.z) > 0f) side = -side;
                cam.position = at + side * 8f + near.transform.forward * 9f + Vector3.up * 2.2f;
                cam.rotation = Quaternion.LookRotation(at + Vector3.up * 0.6f - cam.position);
                RenderTo(sim, "11-parked");
            }
            // People on the pavement, from eye height with the sun behind the camera, so they are lit:
            // the nearest walker whose camera spot and line of sight are clear of walls, trees and cars.
            if (sim.people != null)
            {
                sim.mood = Mood.Day; sim.cameraMode = OctoDriveSim.CameraMode.Chase; sim.Sync(true);
                var light = RenderSettings.sun != null ? RenderSettings.sun : Object.FindAnyObjectByType<UnityEngine.Light>();
                var lit = Vector3.ProjectOnPlane(light.transform.forward, Vector3.up).normalized;
                var car = sim.egoCar.transform.position;
                var order = new List<Transform>(sim.people.Figures);
                order.Sort((p, q) => (p.position - car).sqrMagnitude.CompareTo((q.position - car).sqrMagnitude));
                bool Clear(Vector3 u)
                {
                    float x = -u.x, z = u.z; // back to simulator space
                    foreach (var r in sim.sim.obstacles)
                        if (x > r.xMin - 0.8f && x < r.xMax + 0.8f && z > r.yMin - 0.8f && z < r.yMax + 0.8f) return false;
                    return true;
                }
                foreach (var near in order)
                {
                    var at = near.position - lit * 9f + Vector3.up * 1.7f;
                    bool ok = true;
                    for (int k = 0; k <= 8 && ok; k++) ok = Clear(Vector3.Lerp(at, near.position, k / 10f));
                    if (!ok) continue;
                    var cam = sim.mainCamera.transform;
                    cam.position = at;
                    cam.rotation = Quaternion.LookRotation(near.position + Vector3.up * 1.0f - at);
                    RenderTo(sim, "12-people");
                    break;
                }
            }
            // The nearest detailed traffic car, close from the side, preferably in the sun.
            {
                sim.mood = Mood.Day; sim.cameraMode = OctoDriveSim.CameraMode.Chase; sim.Sync(true);
                var car = sim.egoCar.transform.position;
                GameObject suv = null; float best = float.MaxValue;
                var sunLight = RenderSettings.sun != null ? RenderSettings.sun : Object.FindAnyObjectByType<UnityEngine.Light>();
                var sunDir = -(sunLight != null ? sunLight.transform.forward : Vector3.down);
                // The scene has no colliders: walk towards the sun over the obstacle boxes (buildings, trees) until
                // the ray is above them. The ray starts at roof height of the car.
                float flat = new Vector2(sunDir.x, sunDir.z).magnitude, rise = sunDir.y / Mathf.Max(flat, 1e-3f);
                var toSun = new Vector2(-sunDir.x, sunDir.z) / Mathf.Max(flat, 1e-3f); // in sim coordinates
                bool InSun(Vector3 p)
                {
                    for (float d = 0.5f; d < 400f; d += 0.5f)
                    {
                        if (1.4f + d * rise > 70f) return true;
                        var q = new Vector2(-p.x, p.z) + toSun * d;
                        foreach (var r in sim.sim.obstacles) if (r.Contains(q)) return false;
                    }
                    return true;
                }
                for (int i = 0; i < sim.npcCars.Count; i++)
                {
                    var at0 = sim.npcCars[i].transform.position + Vector3.up;
                    bool lit = InSun(at0) && InSun(at0 + sim.npcCars[i].transform.forward * 1.8f) && InSun(at0 - sim.npcCars[i].transform.forward * 1.8f);
                    // Inside the city, not out on the grass at its edge.
                    bool inCity = -at0.x > 10f && -at0.x < World.CITY - 10f && at0.z > 10f && at0.z < World.CITY - 10f;
                    float d = (at0 - car).sqrMagnitude * (lit ? 1f : 100f) * (inCity ? 1f : 50f);
                    if (d < best) { best = d; suv = sim.npcCars[i]; }
                }
                if (suv != null)
                {
                    var at = suv.transform.position;
                    Debug.Log($"OctoDrive capture: close-up car {sim.npcCars.IndexOf(suv)} at {at}, {Mathf.Sqrt(best):0} m score, in the sun {InSun(at + Vector3.up)}, sun rise {rise:0.00} dir {toSun}");
                    var cam = sim.mainCamera.transform;
                    // Whichever side and corner gives a view clear of posts and trunks.
                    // The sunlit side first, so the body shows its paint rather than its shadow.
                    float sunSide = Vector3.Dot(suv.transform.right, sunDir) >= 0f ? 1f : -1f;
                    foreach (var side in new[] { sunSide, -sunSide })
                        foreach (var along in new[] { 2.5f, -2.5f, 0f })
                        {
                            cam.position = at + suv.transform.right * 6.5f * side + suv.transform.forward * along + Vector3.up * 1.3f;
                            if (InView(sim.sim, cam.position, at + Vector3.up * 0.8f)) goto aimed;
                        }
                    aimed:
                    cam.rotation = Quaternion.LookRotation(at + Vector3.up * 0.8f - cam.position);
                    sim.weather.ReflectFrom(at); // the reflections otherwise show the test car's street
                    RenderTo(sim, "13-traffic");
                    Debug.Log("OctoDrive capture: detailed copies for 13-traffic:" + sim.NearReport());
                }
            }
            // The third row of shops close from the street, by day and by night: the eating house and the phone
            // shop (the first two bays of the row) on a face that looks onto a road.
            if (sim.city != null)
            {
                float mid = World.CITY / 2f; Vector3 bestCam = Vector3.zero, bestAim = Vector3.zero; float best = float.MaxValue;
                for (int i = 0; i < sim.city.apartments.Count && i < sim.city.shopRows.Count; i++)
                {
                    if (sim.city.shopRows[i] != 2) continue;
                    var a = sim.city.apartments[i];
                    float hx = (a.z - 0.5f) / 2f, hz = (a.w - 0.5f) / 2f;
                    var o = World.ToUnity(a.x, 0f, a.y);
                    var faces = new[]
                    {
                        (new Vector3(-hx, 0, -hz), new Vector3(hx, 0, -hz), Vector3.back, a.z - 0.5f),
                        (new Vector3(hx, 0, -hz), new Vector3(hx, 0, hz), Vector3.right, a.w - 0.5f),
                        (new Vector3(hx, 0, hz), new Vector3(-hx, 0, hz), Vector3.forward, a.z - 0.5f),
                        (new Vector3(-hx, 0, hz), new Vector3(-hx, 0, -hz), Vector3.left, a.w - 0.5f),
                    };
                    foreach (var (fa, fb, n, len) in faces)
                    {
                        int bays = Mathf.Max(1, Mathf.RoundToInt(len / 32f)) * 4;
                        var aim = o + Vector3.Lerp(fa, fb, 1f / bays) + Vector3.up * 2.0f; // between the first two bays
                        var at = aim + n * 7.5f + Vector3.up * -0.4f;
                        var sim2 = new Vector2(-at.x, at.z);
                        bool onRoad = false;
                        for (int r = 0; r < World.N_ROADS; r++)
                            if (Mathf.Abs(sim2.x - World.RoadPos(r)) < World.HALF + 5f || Mathf.Abs(sim2.y - World.RoadPos(r)) < World.HALF + 5f) onRoad = true;
                        if (!onRoad || !InView(sim.sim, at, aim + n * 0.8f)) continue; // the aim itself is on the building's edge
                        float d = (a.x - mid) * (a.x - mid) + (a.y - mid) * (a.y - mid);
                        if (d < best) { best = d; bestCam = at; bestAim = aim; }
                    }
                }
                if (best < float.MaxValue)
                    foreach (var mood in new[] { Mood.Day, Mood.Night })
                    {
                        sim.mood = mood; sim.cameraMode = OctoDriveSim.CameraMode.Chase; sim.Sync(true);
                        var cam = sim.mainCamera.transform;
                        cam.position = bestCam;
                        cam.rotation = Quaternion.LookRotation(bestAim - bestCam);
                        sim.weather.ReflectFrom(bestAim);
                        RenderTo(sim, mood == Mood.Day ? "19-shops" : "20-shops-night");
                    }
                else Debug.LogWarning($"OctoDrive capture: no third-row shop front on a road ({sim.city.shopRows.FindAll(r => r == 2).Count} blocks of that row)");
            }
            // The taxi nearest the ego, three-quarters from the front, by day and by night (its roof sign lit).
            foreach (var mood in new[] { Mood.Day, Mood.Night })
            {
                sim.mood = mood; sim.cameraMode = OctoDriveSim.CameraMode.Chase; sim.Sync(true);
                var ego = sim.egoCar.transform.position;
                GameObject taxi = null; float best = float.MaxValue;
                for (int i = 0; i < sim.npcCars.Count; i++)
                {
                    if (!Look.Taxi(Look.Paints[sim.sim.traffic.npcs[i].paint])) continue;
                    var p = sim.npcCars[i].transform.position;
                    bool inCity = -p.x > 10f && -p.x < World.CITY - 10f && p.z > 10f && p.z < World.CITY - 10f;
                    float d = (p - ego).sqrMagnitude * (inCity ? 1f : 50f);
                    if (d < best) { best = d; taxi = sim.npcCars[i]; }
                }
                if (taxi == null) { Debug.LogWarning("OctoDrive capture: no taxi in the traffic"); break; }
                var at = taxi.transform.position;
                var cam = sim.mainCamera.transform;
                foreach (var side in new[] { 1f, -1f })
                    foreach (var ahead in new[] { 4.5f, -4.5f })
                    {
                        cam.position = at + taxi.transform.right * 4.5f * side + taxi.transform.forward * ahead + Vector3.up * 1.5f;
                        if (InView(sim.sim, cam.position, at + Vector3.up * 0.9f)) goto aimedTaxi;
                    }
                aimedTaxi:
                cam.rotation = Quaternion.LookRotation(at + Vector3.up * 0.9f - cam.position);
                sim.weather.ReflectFrom(at);
                RenderTo(sim, mood == Mood.Day ? "17-taxi" : "18-taxi-night");
                Debug.Log($"OctoDrive capture: taxi {sim.npcCars.IndexOf(taxi)} at {at}, {Mathf.Sqrt(best):0} m from the ego;" + sim.NearReport());
            }
            // Apartments from the far pavement, by day and by night: the block nearest the city's middle
            // that faces a north-south road.
            if (sim.city != null && sim.city.apartments.Count > 0)
            {
                float mid = World.CITY / 2f; Vector4 pick = sim.city.apartments[0]; float best = float.MaxValue;
                // Prefer a block with a tiled roof, so the roof is in the picture.
                var pool = new List<int>(sim.city.hipped);
                if (pool.Count == 0) for (int i = 0; i < sim.city.apartments.Count; i++) pool.Add(i);
                foreach (int i in pool)
                {
                    var a = sim.city.apartments[i];
                    float d = (a.x - mid) * (a.x - mid) + (a.y - mid) * (a.y - mid);
                    if (d < best) { best = d; pick = a; }
                }
                int road = 0; float near = float.MaxValue;
                for (int k = 0; k < World.N_ROADS; k++) { float dd = Mathf.Abs(World.RoadPos(k) - pick.x); if (dd < near) { near = dd; road = k; } }
                float roadX = World.RoadPos(road), s = Mathf.Sign(roadX - pick.x);
                foreach (var mood in new[] { Mood.Day, Mood.Night })
                {
                    sim.mood = mood; sim.cameraMode = OctoDriveSim.CameraMode.Chase; sim.Sync(true);
                    var cam = sim.mainCamera.transform;
                    cam.position = World.ToUnity(roadX + s * (World.HALF + 2.5f), 1.6f, pick.y - 24f);
                    cam.rotation = Quaternion.LookRotation(World.ToUnity(pick.x, 13f, pick.y + 2f) - cam.position);
                    sim.weather.ReflectFrom(World.ToUnity(pick.x, 0f, pick.y));
                    RenderTo(sim, mood == Mood.Day ? "14-apartments" : "15-apartments-night");
                }
                // A tiled roof from 20 m, level with its eaves, as from a balcony across the street.
                if (sim.city.hipped.Count > 0)
                {
                    int bestI = 0; float bd = float.MaxValue;
                    for (int q = 0; q < sim.city.hipped.Count; q++)
                    {
                        var a = sim.city.apartments[sim.city.hipped[q]];
                        float d = (a.x - mid) * (a.x - mid) + (a.y - mid) * (a.y - mid);
                        if (d < bd) { bd = d; bestI = q; }
                    }
                    var roofApt = sim.city.apartments[sim.city.hipped[bestI]]; float eaves = sim.city.hippedTop[bestI];
                    sim.mood = Mood.Day; sim.cameraMode = OctoDriveSim.CameraMode.Chase; sim.Sync(true);
                    var cam = sim.mainCamera.transform;
                    cam.position = World.ToUnity(roofApt.x - roofApt.z / 2f - 14f, eaves + 6f, roofApt.y - roofApt.w / 2f - 12f);
                    cam.rotation = Quaternion.LookRotation(World.ToUnity(roofApt.x, eaves + 1.5f, roofApt.y) - cam.position);
                    sim.weather.ReflectFrom(World.ToUnity(roofApt.x, eaves, roofApt.y));
                    RenderTo(sim, "16-roof");
                }
            }
            sim.mood = Mood.Day;
            sim.Sync(true);
            File.Delete(Path.Combine("Captures", "0-warmup.png"));
            Debug.Log("OctoDrive capture finished: " + Path.GetFullPath("Captures"));
        }

        // One render target and one read-back texture for all the full-size shots: making and freeing a pair
        // per shot coincided with intermittent native crashes in the graphics driver.
        static RenderTexture shotTarget;
        static Texture2D shotPixels;
        static RenderTexture ShotTarget()
        {
            if (shotTarget == null) shotTarget = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            return shotTarget;
        }
        static Texture2D ShotPixels()
        {
            if (shotPixels == null) shotPixels = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
            return shotPixels;
        }

        /// <summary>Renders the main camera where it stands, without the car's display.</summary>
        /// <summary>Every shop name, drawn as the signs draw them: proof that Ş, İ, Ğ, Ü, Ö and Ç come out right.</summary>
        static void SignSheet()
        {
            var names = CityBuilder.ShopTitles;
            float row = 0.42f, h = row * names.Length;
            var tex = Labels.Render("Sign sheet", 7f, h, 1400, new Color(0.10f, 0.28f, 0.16f), st =>
            {
                for (int i = 0; i < names.Length; i++) st.Text(names[i], 0f, h / 2f - row * (i + 0.5f), 0.28f, new Color(0.95f, 0.93f, 0.86f));
            });
            File.WriteAllBytes(Path.Combine("Captures", "signs.png"), tex.EncodeToPNG());
        }

        /// <summary>The same view again in another weather (the camera kept where it is).</summary>
        static void RenderIn(OctoDriveSim sim, Mood mood, string name)
        {
            var cam = sim.mainCamera.transform;
            Vector3 p = cam.position; Quaternion r = cam.rotation; var old = sim.mood;
            sim.mood = mood; sim.Sync(true);
            cam.position = p; cam.rotation = r;
            RenderTo(sim, name);
            sim.mood = old; sim.Sync(true);
            cam.position = p; cam.rotation = r;
        }

        static void RenderTo(OctoDriveSim sim, string name)
        {
            const int W = 1920, H = 1080;
            var cam = sim.mainCamera;
            var rt = ShotTarget();
            // Until there is a real person model, nobody stands within 6 m of a still camera: up close the
            // figures read as mannequins.
            var hidden = new List<GameObject>();
            if (sim.people != null)
                foreach (var f in sim.people.Figures)
                    if (f.gameObject.activeSelf && Vector3.Distance(f.position, cam.transform.position) < 6f) { f.gameObject.SetActive(false); hidden.Add(f.gameObject); }
            sim.NearDetail(cam.transform.position);
            sim.weather.Follow(cam.transform.position, sim.egoCar.transform.position, 0f, true); // street lights round the camera
            cam.targetTexture = rt; cam.Render(); cam.targetTexture = null;
            foreach (var g in hidden) g.SetActive(true);
            RenderTexture.active = rt;
            var tex = ShotPixels();
            tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply();
            RenderTexture.active = null;
            File.WriteAllBytes(Path.Combine("Captures", name + ".png"), tex.EncodeToPNG());
        }

        static void Shot(OctoDriveSim sim, OctoDriveSim.CameraMode mode, Mood mood, string name)
        {
            const int W = 1920, H = 1080;
            sim.cameraMode = mode;
            sim.mood = mood;
            sim.Sync(true);

            var cam = sim.mainCamera;
            var main = ShotTarget();
            cam.targetTexture = main;
            cam.Render();
            cam.targetTexture = null;
            sim.display.camera.Render();

            // The lines OnGUI puts over the display on screen (it does not run here), drawn first, as drawing them
            // renders with a camera of its own: the speed (orange 5 km/h over), what the car sees under it, the status.
            var d = sim.display;
            // (Readable: at 7.5 units the limit and status lines were a few pixels high and grey.)
            var top = Labels.Render("hud top", 440f, 76f, 880, new Color(0f, 0f, 0f, 0f), st =>
            {
                st.Text($"{d.SpeedKmh:0} km/h", -220f + 62f, 19f, 17f, d.SpeedKmh > d.LimitKmh + 5f ? new Color(1f, 0.6f, 0.15f) : Color.white);
                st.Text(d.SeenLine, -220f + 150f, -14f, 12f, Color.white, false);
            });
            var bottom = Labels.Render("hud status", 440f, 34f, 880, new Color(0f, 0f, 0f, 0.6f), st =>
                st.Text(d.Status, 0f, 0f, 15f, Color.white, false));

            // Put the car's display in the lower-left corner, as on screen.
            RenderTexture.active = main;
            GL.PushMatrix();
            GL.LoadPixelMatrix(0, W, H, 0);
            float w = 440, h = w * 9 / 16;
            if (mode != OctoDriveSim.CameraMode.Orbit) // beauty shots go without it
            {
                Graphics.DrawTexture(new Rect(24, H - h - 24, w, h), sim.display.texture);
                float k = w / 560f, x0 = 24, y0 = H - h - 24;
                Graphics.DrawTexture(new Rect(x0, y0, 440f, 76f), top);
                Graphics.DrawTexture(new Rect(x0, y0 + h - 34f, 440f, 34f), bottom);
                Graphics.DrawTexture(new Rect(x0 + 150f * k, y0 + 10f * k, 36f * k, 36f * k), TrafficSigns.Limit(d.LimitKmh).mainTexture);
                if (d.JunctionSign != null) Graphics.DrawTexture(new Rect(x0 + 192f * k, y0 + 8f * k, 40f * k, 40f * k), d.JunctionSign.mainTexture);
            }
            GL.PopMatrix();
            Object.DestroyImmediate(top); Object.DestroyImmediate(bottom);

            var tex = ShotPixels();
            tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            File.WriteAllBytes(Path.Combine("Captures", name + ".png"), tex.EncodeToPNG());
            Debug.Log($"OctoDrive capture: {name} ({sim.display.Status}) mem {UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong() >> 20} MB gfx {UnityEngine.Profiling.Profiler.GetAllocatedMemoryForGraphicsDriver() >> 20} MB");
        }

        /// <summary>Drives the car by hand in a tight circle for a while, then straight on: it must stop at
        /// buildings and count crashes, never end up inside a building lot.</summary>
        /// <summary>Times frames as on screen: 20 s of autopilot driving in the chase view at 1920x1080, each
        /// frame the simulation steps, the sync (people, near cars, reflections) and both cameras, waiting for
        /// the GPU to finish. Writes Captures/bench.txt.</summary>
        public static void Bench()
        {
            EditorSceneManager.OpenScene(Setup.ScenePath);
            DynamicGI.UpdateEnvironment();
            var sim = Object.FindAnyObjectByType<OctoDriveSim>();
            sim.Init();
            sim.cameraMode = OctoDriveSim.CameraMode.Chase;
            sim.mood = Mood.Day;
            sim.Advance(14f);
            // OCTO_BENCH_SCALE=0.5 renders a quarter of the pixels: if the frame then takes as long, the
            // processor is the limit, not the graphics card.
            float scale = float.TryParse(System.Environment.GetEnvironmentVariable("OCTO_BENCH_SCALE"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var sc) ? sc : 1f;
            var rt = new RenderTexture((int)(1920 * scale), (int)(1080 * scale), 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            var one = new Texture2D(1, 1, TextureFormat.RGB24, false);
            var sb = new System.Text.StringBuilder();
            foreach (var mood in new[] { Mood.Day, Mood.Night })
            {
                sim.mood = mood; sim.Sync(true);
                var ms = new List<double>(); double cpuSum = 0, stepSum = 0, submitSum = 0;
                for (int f = 0; f < 60 * 20 + 30; f++)
                {
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    sim.sim.Step(1f / 60f);
                    double step = sw.Elapsed.TotalMilliseconds;
                    if (f == 30) System.Array.Clear(sim.syncMs, 0, 4);
                    sim.Sync(false, 1f / 60f);
                    double cpu = sw.Elapsed.TotalMilliseconds;
                    sim.mainCamera.targetTexture = rt;
                    sim.mainCamera.Render();
                    sim.mainCamera.targetTexture = null;
                    sim.display.camera.Render();
                    double submit = sw.Elapsed.TotalMilliseconds - cpu;
                    RenderTexture.active = rt;
                    one.ReadPixels(new Rect(0, 0, 1, 1), 0, 0); // waits for the GPU
                    RenderTexture.active = null;
                    if (f < 30) continue; // warm-up
                    ms.Add(sw.Elapsed.TotalMilliseconds); cpuSum += cpu; stepSum += step; submitSum += submit;
                }
                ms.Sort();
                double avg = 0; foreach (var m in ms) avg += m; avg /= ms.Count;
                long tris = 0; int renderers = 0;
                foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude))
                {
                    if (!r.enabled) continue;
                    var mf = r.GetComponent<MeshFilter>();
                    if (mf == null || mf.sharedMesh == null) continue;
                    renderers++;
                    if ((r.transform.position - sim.mainCamera.transform.position).sqrMagnitude < 80f * 80f)
                        tris += (long)mf.sharedMesh.GetIndexCount(0) / 3 * 1 + SubTris(mf.sharedMesh);
                }
                if (mood == Mood.Day)
                {
                    // What the many renderers are: counted by the city's top-level groups and by name.
                    var groups = new Dictionary<string, int[]>();
                    foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude))
                    {
                        if (!r.enabled) continue;
                        var t = r.transform; string top = t.name;
                        while (t.parent != null && t.parent.parent != null) t = t.parent;
                        string key = t.name.Split(' ', '(', '_')[0] + " / " + r.name.Split(' ', '(', '_', '.')[0];
                        if (!groups.TryGetValue(key, out var c)) groups[key] = c = new int[2];
                        c[0]++; if (r.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.Off) c[1]++;
                    }
                    var list = new List<KeyValuePair<string, int[]>>(groups);
                    list.Sort((a, b) => b.Value[0].CompareTo(a.Value[0]));
                    for (int i = 0; i < Mathf.Min(40, list.Count); i++) sb.AppendLine($"  {list[i].Value[0],6} renderers, {list[i].Value[1],6} cast shadows: {list[i].Key}");
                }
                string line = $"{mood}: frame avg {avg:0.0} ms ({1000 / avg:0} fps), median {ms[ms.Count / 2]:0.0}, 95% {ms[(int)(ms.Count * 0.95)]:0.0}, worst {ms[ms.Count - 1]:0.0} ms; cpu part avg {cpuSum / ms.Count:0.0} ms (step {stepSum / ms.Count:0.0}, people {sim.syncMs[0] / ms.Count:0.0}, weather {sim.syncMs[1] / ms.Count:0.0}, near cars {sim.syncMs[2] / ms.Count:0.0}, reflections {sim.syncMs[3] / ms.Count:0.0}); cameras' cpu {submitSum / ms.Count:0.0} ms, the rest waiting on the GPU; triangles within 80 m {tris / 1000000.0:0.0} M, mesh renderers {renderers}";
                sb.AppendLine(line);
                Debug.Log("OctoDrive bench " + line);
            }
            Directory.CreateDirectory("Captures");
            File.WriteAllText("Captures/bench.txt", sb.ToString());
        }

        static long SubTris(Mesh m)
        {
            long t = 0;
            for (int i = 1; i < m.subMeshCount; i++) t += (long)m.GetIndexCount(i) / 3;
            return t;
        }

        /// <summary>The autopilot on the usual day and on six random ones (as each Play now starts): five minutes
        /// each, crashes, red lights run, turns and restarts counted. Writes Captures/seeds.txt.</summary>
        /// <summary>A random day's roadworks and a double-parked van: the car comes up behind each in its lane
        /// and goes round it (chase views a few seconds apart), and a still look from the pavement.</summary>
        /// <summary>Night lighting tried at a few settings, the same view each time: Captures/lab-*.png.</summary>
        public static void NightLab()
        {
            EditorSceneManager.OpenScene(Setup.ScenePath);
            DynamicGI.UpdateEnvironment();
            var sim = Object.FindAnyObjectByType<OctoDriveSim>();
            sim.Init(11);
            Directory.CreateDirectory("Captures");
            var s = sim.sim;
            s.route = new Route { axis = Axis.NS, road = 2, dir = 1, lane = 1 };
            s.plan.at = -1; s.plan.turn = 0; s.ClearDestination(); s.autoDest = false;
            // Between two lamps (12 and 36 m past the kerb), the road ahead clear.
            var p0 = s.route.Point(World.RoadPos(2) + World.HALF + 22f); s.PlaceEgo(p0.x, p0.y, s.route.Heading(), 0f);
            sim.Advance(0.5f);
            var sets = new (string n, float head, float lamp, float range, float exp, float pitch, bool ck, bool flip)[]
            {
                ("cone3", 160f, 320f, 20f, 0.1f, 3f, false, false), ("ck500", 500f, 320f, 20f, 0.1f, 0f, true, false), ("ck500f", 500f, 320f, 20f, 0.1f, 0f, true, true), ("ck1500", 1500f, 320f, 20f, 0.1f, 0f, true, false),
            };
            foreach (var t in sets)
            {
                Weather.BeamFlip = t.flip; Weather.ResetBeam();
                Weather.BeamCookie = t.ck; Weather.HeadPower = t.head; Weather.LampPower = t.lamp; Weather.LampRange = t.range; Weather.NightExposure = t.exp; Weather.HeadPitch = t.pitch;
                sim.mood = Mood.Day; sim.Sync(true);
                Shot(sim, OctoDriveSim.CameraMode.Chase, Mood.Night, "lab-" + t.n);
                Shot(sim, OctoDriveSim.CameraMode.Low, Mood.Night, "lab-low-" + t.n);
                var ec = sim.egoCar.transform; var cm = sim.mainCamera.transform;
                cm.position = ec.position - ec.forward * 3f - ec.right * 3.5f + Vector3.up * 5.5f;
                cm.rotation = Quaternion.LookRotation(ec.position + ec.forward * 16f - cm.position);
                RenderTo(sim, "lab-high-" + t.n);
            }
            Weather.HeadPower = 650f; Weather.LampPower = 320f; Weather.LampRange = 20f; Weather.NightExposure = 0.1f; Weather.HeadPitch = 0f; Weather.BeamCookie = true; Weather.BeamFlip = false; Weather.ResetBeam();
            Debug.Log("OctoDrive night lab done");
        }

        /// <summary>The city for the headless tests: its solid things (buildings, walls, trees, parked cars, kiosks), so what the cameras see there is
        /// what they see here, and the ground people keep off. Kept in git: run this again after any change to what stands in the city.</summary>
        public static void ExportCity()
        {
            EditorSceneManager.OpenScene(Setup.ScenePath);
            var sim = Object.FindAnyObjectByType<OctoDriveSim>();
            sim.Init(11); WriteCity(sim);
        }
        /// <summary>The same drives as the headless tests' PARITY=1, line for line: the game's city, simulation and model as Unity runs them. Any line
        /// that differs in the first seconds is something the tests do not have as the game does.</summary>
        public static void Parity()
        {
            EditorSceneManager.OpenScene(Setup.ScenePath);
            var sim = Object.FindAnyObjectByType<OctoDriveSim>(); sim.Init(11); WriteCity(sim);
            var all = new System.Text.StringBuilder();
            foreach (uint seed in new[] { 48900u, 48902u, 48903u })
            {
                var s = sim.MakeSim(seed); s.perception.isTaxi = sim.sim.perception.isTaxi; var net = PlannerNet.Load(Resources.Load<TextAsset>("planner").bytes);
                var log = new System.Text.StringBuilder(); var ci = System.Globalization.CultureInfo.InvariantCulture; bool rain = seed % 4 == 2, night = seed % 4 == 3;
                s.modelDrives = s.modelStops = s.modelSigns = s.modelRound = true;
                var clock = System.Diagnostics.Stopwatch.StartNew(); // (40 s of each: the editor runs this many times slower than the tests)
                for (int k = 0; k < 60 * 40; k++)
                {
                    s.Step(1f / 60f);
                    s.people.SetMood(rain ? 2 : night ? 3 : 0, rain || night); s.SetSight(night, rain); s.people.Update(s.time);
                    if (net.Due(s)) { s.modelCommand = net.Drive(s); s.modelStamp = s.time; }
                    if (k % 30 != 29) continue;
                    double cars = 0, folk = 0; int seen = 0; foreach (var o in s.traffic.npcs) cars += o.x + o.z; foreach (var w in s.people.all) if (w.active) folk += w.x + w.z; foreach (var t in s.perception.tracks) if (t.seen) seen++;
                    log.AppendLine(string.Format(ci, "{0} {1:0.00} {2:0.000} {3:0.000} {4:0.0000} {5:0.000} {6:0.000} {7:0.000} {8} {9:0.00} {10:0.00} {11} {12}", seed, s.time, s.ego.x, s.ego.z, s.ego.heading, s.ego.v, s.modelCommand.accel, s.modelCommand.steer, seen, cars, folk, s.takeovers, s.crashes));
                }
                all.Append(log); Debug.Log($"PARITY {seed}: {clock.Elapsed.TotalMilliseconds / 2400:0.00} ms a step"); File.WriteAllText("Captures/parity_unity.txt", all.ToString());
            }
            File.WriteAllText("Captures/parity_unity.txt", all.ToString());
        }
        /// <summary>What the export was made from: the tests compare it with the code as it is now and stop when it is another (P.cs, CityHash: the same sum).</summary>
        static string CityHash()
        {
            using (var sha = System.Security.Cryptography.SHA256.Create())
                return System.BitConverter.ToString(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(File.ReadAllText("Assets/OctoDrive/Scripts/CityBuilder.cs").Replace("\r", "")))).Replace("-", "").ToLowerInvariant();
        }
        static void WriteCity(OctoDriveSim sim)
        {
            Directory.CreateDirectory("Captures");
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            string Line(Rect r) => string.Format(inv, "{0:0.###} {1:0.###} {2:0.###} {3:0.###}", r.xMin, r.yMin, r.width, r.height);
            File.WriteAllLines("../tools/headless/city_obstacles.txt", sim.sim.obstacles.ConvertAll(Line)); File.WriteAllText("../tools/headless/city_source.txt", CityHash() + "\n"); File.WriteAllLines("../tools/headless/city_keepoff.txt", sim.city.keepOff.ConvertAll(Line));
        }
        public static void HazardShots()
        {
            EditorSceneManager.OpenScene(Setup.ScenePath);
            DynamicGI.UpdateEnvironment();
            var sim = Object.FindAnyObjectByType<OctoDriveSim>();
            sim.Init(11);
            Directory.CreateDirectory("Captures");
            var s = sim.sim;
            WriteCity(sim);
            foreach (int kind in new[] { Npc.WORKS, Npc.VAN })
            {
                var b = s.traffic.blockers.Find(x => x.kind == kind);
                if (b == null) continue;
                string tag = kind == Npc.WORKS ? "works" : "van";
                s.route = new Route { axis = b.axis, road = b.road, dir = b.dir, lane = b.lane };
                s.plan.at = -1; s.plan.turn = 0; s.ClearDestination(); s.autoDest = false;
                // Start mid-block behind it, clear of the junction behind (teleporting into a junction meets the
                // cross traffic), at town-street pace.
                float rear = b.s - b.dir * b.halfL;
                float toJ = (rear - World.RoadPos(Mathf.FloorToInt(rear / World.PITCH + (b.dir > 0 ? 0f : 1f)))) * b.dir;
                float behind = Mathf.Clamp(toJ - World.HALF - 4f, 6f, 30f);
                var p = s.route.Point(rear - b.dir * behind);
                s.PlaceEgo(p.x, p.y, s.route.Heading(), 4f);
                int c0 = s.crashes, l0 = s.laneChanges;
                string[] names = { "a", "b", "c", "d" };
                foreach (var n in names)
                {
                    sim.Advance(2f);
                    Shot(sim, OctoDriveSim.CameraMode.Chase, Mood.Day, $"12-{tag}-{n}");
                }
                Debug.Log($"OctoDrive hazard {tag}: started {behind:0} m behind, crashes {s.crashes - c0}, lane changes {s.laneChanges - l0}, ego lane {s.route.lane}");
                // From the pavement, looking along the road at it.
                var cam = sim.mainCamera.transform;
                var at = World.ToUnity(b.x, 0f, b.z);
                var back = World.ToUnity(b.x - Mathf.Sin(b.heading) * (b.halfL + (kind == Npc.WORKS ? 30f : 12f)), 0f, b.z - Mathf.Cos(b.heading) * (b.halfL + (kind == Npc.WORKS ? 30f : 12f)));
                cam.position = back + Vector3.up * 2.4f;
                cam.rotation = Quaternion.LookRotation(at + Vector3.up * 0.5f - cam.position);
                RenderTo(sim, $"12-{tag}-still");
                if (kind == Npc.WORKS)
                {
                    // The warning sign close, from the driver's side of it.
                    var signs = Object.FindObjectsByType<Transform>(FindObjectsSortMode.None);
                    Transform best = null; float bd = 1e9f;
                    foreach (var t in signs)
                        if (t.name == "Road works sign" && (t.position - cam.position).sqrMagnitude < bd) { bd = (t.position - cam.position).sqrMagnitude; best = t; }
                    if (best != null)
                    {
                        var look = best.position + Vector3.up * 1.2f;
                        var from = look - best.forward * 4f; from.y = 1.3f;
                        if (Physics.Linecast(from, look)) from = look + best.forward * 4f;
                        var keepPos = cam.position; var keepRot = cam.rotation;
                        cam.position = from; cam.rotation = Quaternion.LookRotation(look - from);
                        RenderTo(sim, "12-works-sign");
                        cam.position = keepPos; cam.rotation = keepRot;
                    }
                }
            }
            // A cyclist in the kerb lane: come up behind it, follow, go round.
            var bike = s.traffic.npcs.Find(n => n.Bike && n.s > World.HALF + 60f && n.s < World.CITY - 120f);
            if (bike != null)
            {
                s.route = new Route { axis = bike.axis, road = bike.road, dir = bike.dir, lane = 1 };
                s.plan.at = -1; s.plan.turn = 0;
                var p = s.route.Point(bike.s - bike.dir * 20f);
                s.PlaceEgo(p.x, p.y, s.route.Heading(), 5f);
                int c0 = s.crashes, l0 = s.laneChanges;
                foreach (var n in new[] { "a", "b", "c", "d" })
                {
                    sim.Advance(2f);
                    Shot(sim, OctoDriveSim.CameraMode.Chase, Mood.Day, $"13-bike-{n}");
                }
                Debug.Log($"OctoDrive cyclist: crashes {s.crashes - c0}, lane changes {s.laneChanges - l0}, ego lane {s.route.lane}, bike v {bike.v:0.0}");
                // Close, from the side of the road.
                var cam = sim.mainCamera.transform;
                var at = World.ToUnity(bike.x, 0.9f, bike.z);
                float sx = Mathf.Cos(bike.heading), sz = -Mathf.Sin(bike.heading); // its right
                cam.position = World.ToUnity(bike.x + sx * 3.5f + Mathf.Sin(bike.heading) * 3f, 1.5f, bike.z + sz * 3.5f + Mathf.Cos(bike.heading) * 3f);
                cam.rotation = Quaternion.LookRotation(at - cam.position);
                RenderTo(sim, "13-bike-still");
            }
            // A courier riding up between the lanes at a red light: wait for one, then look from behind the queue.
            Npc moto = null;
            for (int i = 0; i < 240 && moto == null; i++)
            {
                sim.Advance(0.5f);
                moto = s.traffic.npcs.Find(n => n.Moto && n.split > 0.95f && n.v > 1.5f);
            }
            if (moto != null)
            {
                var cam = sim.mainCamera.transform;
                float h = moto.heading, fx = Mathf.Sin(h), fz = Mathf.Cos(h);
                cam.position = World.ToUnity(moto.x - fx * 9f, 2.2f, moto.z - fz * 9f);
                cam.rotation = Quaternion.LookRotation(World.ToUnity(moto.x + fx * 6f, 0.8f, moto.z + fz * 6f) - cam.position);
                RenderTo(sim, "14-moto-split");
                RenderIn(sim, Mood.Rain, "14-moto-split-rain");
                cam.position = World.ToUnity(moto.x + fx * 3f + fz * 0.6f, 1.4f, moto.z + fz * 3f - fx * 0.6f);
                cam.rotation = Quaternion.LookRotation(World.ToUnity(moto.x, 0.9f, moto.z) - cam.position);
                RenderTo(sim, "14-moto-front");
                Debug.Log($"OctoDrive moto split at t={s.time:0} v {moto.v:0.0}");
            }
            else Debug.Log("OctoDrive moto: none split in 120 s");
            // A bus at its stop, from behind in the next lane, then the stop from across the road.
            Npc bus = null;
            for (int i = 0; i < 240 && bus == null; i++)
            {
                sim.Advance(0.5f);
                bus = s.traffic.npcs.Find(n => n.Bus && n.dwell > 3f);
            }
            if (bus != null)
            {
                // A clear view: traffic beside and behind the bus sent on (a car in the inner lane hid the person).
                float ahead2 = 160f;
                // Our own car held in the inner lane 12 m behind the bus's tail, as it comes up to it: what it and
                // its screen see when someone steps out by the bus's nose.
                var er = new Route { axis = bus.axis, road = bus.road, dir = bus.dir, lane = 0 };
                s.route = er; s.plan.at = -1; s.plan.turn = 0;
                var ep = er.Point(bus.s - bus.dir * (bus.halfL + 12f + s.egoHalfL));
                void HoldEgo() => s.PlaceEgo(ep.x, ep.y, er.Heading());
                HoldEgo();
                foreach (var n in s.traffic.npcs)
                    if (n != bus && (n.x - bus.x) * (n.x - bus.x) + (n.z - bus.z) * (n.z - bus.z) < 45f * 45f)
                    {
                        n.turning = false; n.turn = 0; n.axis = bus.axis; n.road = bus.road; n.dir = bus.dir; n.lane = 0; n.laneT = 1f;
                        n.s = bus.s + bus.dir * ahead2; n.v = 0f; ahead2 += 12f; n.Place();
                    }
                // Someone off it crosses in front of it (from the start: one may already have gone when it pulled in);
                // then wait for the lamps' bright half-second.
                foreach (var w in s.people.all) if (w.busStop == bus.served) { w.active = false; w.state = 0; }
                s.people.Release(bus.served, true, 0f);
                var cam = sim.mainCamera.transform;
                float h = bus.heading, fx = Mathf.Sin(h), fz = Mathf.Cos(h), rx = -fz, rz = fx; // forward, the kerb side
                // First the moment they step out past the bus's outer side, as the car behind sees it: from the inner
                // lane, 14 m behind the bus's tail, at a driver's eye height.
                Walkers.Walker rider = null;
                foreach (var w in s.people.all) if (w.busStop == bus.served) rider = w;
                sim.Advance(0.1f); HoldEgo(); // (draws the cars where they were moved to)
                Debug.Log($"OctoDrive bus rider {(rider == null ? "none" : rider.active ? "out" : "not out")}");
                bool hud = false;
                for (int i = 0; i < 80 && rider != null; i++)
                {
                    float out_ = (rider.x - bus.x) * rx + (rider.z - bus.z) * rz; // towards the kerb from the bus's middle
                    if (rider.active && rider.state == 1 && out_ < -bus.halfW - 0.25f) break;
                    if (rider.active && rider.state == 1 && out_ < -bus.halfW + 0.15f && !hud)
                    {
                        // Half out past the nose: the driver's view behind our car, with its screen.
                        hud = true;
                        sim.cameraMode = OctoDriveSim.CameraMode.Chase;
                        Shot(sim, OctoDriveSim.CameraMode.Chase, sim.mood, "15-bus-dart-hud");
                    }
                    sim.Advance(0.1f); HoldEgo();
                }
                if (rider != null) Debug.Log($"OctoDrive bus rider at ({rider.x:0.0},{rider.z:0.0}) state {rider.state} active {rider.active} timer {rider.timer:0.0} wait {rider.wait:0.0}; bus ({bus.x:0.0},{bus.z:0.0}) h {bus.heading:0.00} stop zp {rider.zp:0.0} axis {rider.axis}");
                { var far = er.Point(bus.s + bus.dir * 140f); s.PlaceEgo(far.x, far.y, er.Heading()); sim.Sync(true); } // (out of the free camera's way)
                cam.position = World.ToUnity(bus.x - fx * (bus.halfL + 14f) - rx * 3.5f, 1.25f, bus.z - fz * (bus.halfL + 14f) - rz * 3.5f);
                cam.rotation = Quaternion.LookRotation(World.ToUnity(bus.x + fx * 20f - rx * 3.5f, 1.1f, bus.z + fz * 20f - rz * 3.5f) - cam.position);
                RenderTo(sim, "15-bus-dart");
                cam.position = World.ToUnity(bus.x + fx * 14f - rx * 7f, 2.0f, bus.z + fz * 14f - rz * 7f);
                cam.rotation = Quaternion.LookRotation(World.ToUnity(bus.x + rx * 2f, 1.6f, bus.z + rz * 2f) - cam.position);
                RenderTo(sim, "15-bus-front");
                RenderIn(sim, Mood.Night, "15-bus-front-night");
                // From across the road, square on to its side windows: the riders against the lit cabin.
                cam.position = World.ToUnity(bus.x - rx * 9f, 2.1f, bus.z - rz * 9f);
                cam.rotation = Quaternion.LookRotation(World.ToUnity(bus.x, 2.0f, bus.z) - cam.position);
                RenderIn(sim, Mood.Night, "15-bus-side-night");
                RenderTo(sim, "15-bus-side");
                for (int i = 0; i < 20 && (s.time % 0.8f) > 0.3f; i++) sim.Advance(0.1f);
                cam.position = World.ToUnity(bus.x - fx * 20f - rx * 3f, 2.6f, bus.z - fz * 20f - rz * 3f);
                cam.rotation = Quaternion.LookRotation(World.ToUnity(bus.x + fx * 4f, 1.4f, bus.z + fz * 4f) - cam.position);
                RenderTo(sim, "15-bus-stop");
                Debug.Log($"OctoDrive bus at a stop, t={s.time:0}");
            }
            else Debug.Log("OctoDrive bus: none at a stop in 120 s");
            AnimalShots(sim);
            EmsShots(sim);
        }

        /// <summary>The ambulance and the fire engine on a call, coming up behind our car mid block: the screen as
        /// it moves over, the view from behind them, and them going by (the fire engine at night).</summary>
        public static void EmsOnly()
        {
            EditorSceneManager.OpenScene(Setup.ScenePath);
            DynamicGI.UpdateEnvironment();
            var sim = Object.FindAnyObjectByType<OctoDriveSim>();
            sim.Init(11);
            Directory.CreateDirectory("Captures");
            EmsShots(sim);
            Debug.Log("OctoDrive EMS shots done");
        }

        /// <summary>The car's display alone (its road picture, without the text), at a few moments: before a turn, in one, straight on.</summary>
        public static void DisplayOnly()
        {
            EditorSceneManager.OpenScene(Setup.ScenePath);
            var sim = Object.FindAnyObjectByType<OctoDriveSim>();
            sim.Init(11);
            Directory.CreateDirectory("Captures");
            int n = 0; bool turned = false, near = false; float last = -99f;
            for (int i = 0; i < 1800 && n < 6; i++)
            {
                sim.Advance(0.1f);
                var s = sim.sim; var st = s.route.NextStop(s.route.Along(s.ego.x, s.ego.z));
                bool inTurn = s.plan.active, before = !inTurn && s.plan.turn != 0 && s.plan.at == st.cross && st.dist < 25f;
                if (!(inTurn && !turned || before && !near || s.time - last > 25f && !inTurn && s.ego.v > 5f)) continue;
                turned = inTurn; near = before; last = s.time;
                sim.Sync(true); sim.display.camera.Render();
                var rt = sim.display.texture; RenderTexture.active = rt;
                var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); tex.Apply(); RenderTexture.active = null;
                File.WriteAllBytes(Path.Combine("Captures", $"display-{++n}.png"), tex.EncodeToPNG()); Object.DestroyImmediate(tex);
                Debug.Log($"OctoDrive display {n}: t {s.time:0.0} turn {s.plan.turn} active {s.plan.active} stop {st.dist:0} | {sim.display.Status} | {sim.display.SeenLine}");
            }
        }

        /// <summary>The roundabout: coming up to it on the car's screen (its sign, the inner lane ending), from
        /// above by day and night, from the inner lane's end, and the car going round the island.</summary>
        public static void RoundOnly()
        {
            EditorSceneManager.OpenScene(Setup.ScenePath);
            DynamicGI.UpdateEnvironment();
            var sim = Object.FindAnyObjectByType<OctoDriveSim>();
            sim.Init(11);
            Directory.CreateDirectory("Captures");
            RoundShots(sim);
            Debug.Log("OctoDrive round shots done");
        }

        static void RoundShots(OctoDriveSim sim)
        {
            var s = sim.sim;
            for (int i = 0; i < 200; i++) sim.Advance(0.1f); // traffic settled in round it
            var c = Round.Centre;
            var r = new Route { axis = Axis.NS, road = Round.I, dir = 1, lane = 1 };
            s.route = r; s.ClearDestination(); s.autoDest = false; s.egoTurns = false; s.ClearDrive();
            float J = World.RoadPos(Round.J);
            foreach (var n in s.traffic.npcs)
                if (!n.still && n.axis == r.axis && n.road == r.road && n.dir == r.dir && (J - n.s) > 10f && (J - n.s) < 60f) { n.s -= 70f; n.turning = false; n.Place(); }
            var p = r.Point(J - 42f); s.PlaceEgo(p.x, p.y, r.Heading(), 6f);
            Autopilot.PlanTurn(s.plan, s.route, Round.J, -1);
            sim.Advance(0.1f);
            Shot(sim, OctoDriveSim.CameraMode.Chase, Mood.Day, "21-round-approach");
            var cam = sim.mainCamera.transform;
            cam.position = World.ToUnity(c.x - 20f, 26f, c.y - 20f);
            cam.rotation = Quaternion.LookRotation(World.ToUnity(c.x, 0f, c.y) - cam.position);
            RenderTo(sim, "21-round-above");
            RenderIn(sim, Mood.Night, "21-round-above-night");
            // From the kerb by the inner lane's end, looking on to the island.
            cam.position = World.ToUnity(c.x - World.HALF - 1.5f, 1.7f, c.y - Round.LANE_END - 8f);
            cam.rotation = Quaternion.LookRotation(World.ToUnity(c.x + 1f, 0.8f, c.y) - cam.position);
            RenderTo(sim, "21-round-laneend");
            for (int i = 0; i < 300 && !s.plan.active; i++) sim.Advance(0.1f);
            for (int i = 0; i < 12; i++) sim.Advance(0.1f);
            Shot(sim, OctoDriveSim.CameraMode.Chase, Mood.Day, "21-round-in");
            Debug.Log($"OctoDrive round: ego at ({s.ego.x - c.x:0.0},{s.ego.z - c.y:0.0}) turning {s.plan.active} entries {s.roundEntries}");
        }

        /// <summary>On to a moment the flashers are lit (of the red side, or the blue), in steps of 1/50 s.</summary>
        static void LitPhase(OctoDriveSim sim, bool? red = null)
        {
            for (int i = 0; i < 60; i++)
            {
                float t = sim.sim.time;
                if (Emergency.Lit(t) && (red == null || Emergency.RedSide(t) == red.Value)) break;
                sim.Advance(0.02f);
            }
        }

        static void EmsShots(OctoDriveSim sim)
        {
            var s = sim.sim;
            Traffic.SirenAlways = true;
            foreach (int ev in new[] { 1, 2 })
            {
                var em = s.traffic.npcs.Find(n => n.Ems && n.ev == ev);
                if (em == null) { Debug.Log("OctoDrive EMS: none " + ev); continue; }
                // A stretch with nothing standing in it (earlier shots move vans and roadworks about), the other
                // emergency vehicle out of the way.
                bool found = false; Route r = default; float s0 = 0f;
                for (int road = 1; road < World.N_ROADS - 1 && !found; road++)
                    for (int span = 1; span < World.N_ROADS - 2 && !found; span++)
                    {
                        float a0 = World.RoadPos(span) + World.HALF + 30f;
                        bool clear = !s.traffic.blockers.Exists(b => b.axis == Axis.NS && b.road == road && b.dir == 1 && b.s > a0 - 60f && b.s < a0 + 120f);
                        if (clear && (ev == 1 || road != 2)) { r = new Route { axis = Axis.NS, road = road, dir = 1, lane = 0 }; s0 = a0; found = true; }
                    }
                if (!found) { Debug.Log("OctoDrive EMS: no clear stretch"); continue; }
                foreach (var other in s.traffic.npcs) if (other.Ems && other != em) { other.axis = Axis.EW; other.road = 0; other.s = 5f; other.lane = 0; other.laneT = 1f; other.turning = false; other.Place(); }
                // (The ambulance by day with our car already in the kerb lane: it goes by on the left. Starting in
                // its lane the car met a red before it could move over, and the ambulance waits behind it there.)
                if (ev == 1) r.lane = 1;
                s.route = r; s.plan.at = -1; s.plan.turn = 0; s.ClearDestination(); s.autoDest = false; s.egoTurns = false;
                float park = s0 + 110f;
                foreach (var n in s.traffic.npcs)
                    if (n != em && n.axis == r.axis && n.road == r.road && n.dir == r.dir && Mathf.Abs(n.s - s0) < 90f) { n.turning = false; n.turn = 0; n.s = park; n.lane = 1; n.laneT = 1f; n.v = 0f; park += 14f; n.Place(); }
                em.axis = r.axis; em.road = r.road; em.dir = r.dir; em.lane = 0; em.laneT = 1f; em.turning = false; em.turn = 0; em.plannedFor = -1;
                em.s = s0 - 32f; em.v = 13f; em.Place();
                var p = r.Point(s0); s.PlaceEgo(p.x, p.y, r.Heading(), 7f); s.ClearDrive();
                sim.cameraMode = OctoDriveSim.CameraMode.Chase;
                for (int i = 0; i < 60 && (s.route.Along(s.ego.x, s.ego.z) - em.s) > 12f; i++) sim.Advance(0.1f);
                string name = ev == 1 ? "20-ambulance" : "20-fire-engine";
                var mood = ev == 1 ? Mood.Day : Mood.Night;
                Shot(sim, OctoDriveSim.CameraMode.Chase, mood, name + "-behind-hud");
                var cam = sim.mainCamera.transform;
                LitPhase(sim);
                cam.position = World.ToUnity(em.x - 2.5f, 3.2f, em.z - 14f);
                cam.rotation = Quaternion.LookRotation(World.ToUnity(em.x + 1.5f, 1.2f, em.z + 12f) - cam.position);
                RenderTo(sim, name + "-from-behind");
                for (int i = 0; i < 80 && (em.s - s.route.Along(s.ego.x, s.ego.z)) < 9f; i++) sim.Advance(0.1f);
                LitPhase(sim);
                Shot(sim, OctoDriveSim.CameraMode.Chase, mood, name + "-past");
                // Its flashers thrown on the road and the house fronts, from the pavement ahead, both colours.
                for (int i = 0; i < 25; i++) sim.Advance(0.1f);
                float hx = Mathf.Sin(em.heading), hz = Mathf.Cos(em.heading);
                foreach (bool red in new[] { true, false })
                {
                    LitPhase(sim, red);
                    cam.position = World.ToUnity(em.x + hx * 16f + hz * 8.5f, 1.7f, em.z + hz * 16f - hx * 8.5f);
                    cam.rotation = Quaternion.LookRotation(World.ToUnity(em.x, 1.6f, em.z) - cam.position);
                    RenderIn(sim, Mood.Night, name + (red ? "-glow-red-night" : "-glow-blue-night"));
                }
                Debug.Log($"OctoDrive EMS {ev}: ego lane {s.route.lane} v {s.ego.v:0.0}, it {em.s - s.route.Along(s.ego.x, s.ego.z):0.0} m ahead in lane {em.lane}, held {s.evHeld:0.0} s");
            }
            Traffic.SirenAlways = false;
        }

        /// <summary>A dog and a cat crossing the street mid-block, from a driver's eye height 12 m back, and a dog
        /// lying on the pavement, close up.</summary>
        static void AnimalShots(OctoDriveSim sim)
        {
            var s = sim.sim;
            var cam = sim.mainCamera.transform;
            foreach (int kind in new[] { 1, 2 })
            {
                var w = s.people.crossers.Find(x => x.animal == kind && x.active);
                if (w == null) { Debug.Log($"OctoDrive animals: no {(kind == 1 ? "dog" : "cat")} crossing"); continue; }
                w.state = 1; w.timer = 0.42f * w.len / w.speed;
                sim.Advance(0.1f);
                bool ns = w.axis == Axis.NS;
                // Behind it along the road, a little to the side of its path, looking at it.
                float bx = ns ? w.x + 1.2f : w.zp - 12f, bz = ns ? w.zp - 12f : w.z + 1.2f;
                // From the other end if that one stands in roadworks (it stood among the cones, the barrier behind it).
                float Clear(float x, float z) { float m = 99f; foreach (var n in s.traffic.blockers) m = Mathf.Min(m, Mathf.Max(Mathf.Abs(n.x - x), Mathf.Abs(n.z - z)) - n.halfL); return m; }
                float bx2 = ns ? w.x + 1.2f : w.zp + 12f, bz2 = ns ? w.zp + 12f : w.z + 1.2f;
                if (Clear(bx, bz) < 3f && Clear(bx2, bz2) > Clear(bx, bz)) { bx = bx2; bz = bz2; }
                cam.position = World.ToUnity(bx, 1.25f, bz);
                cam.rotation = Quaternion.LookRotation(World.ToUnity(w.x, 0.35f, w.z) - cam.position);
                RenderTo(sim, kind == 1 ? "16-dog-cross" : "16-cat-cross");
                if (kind == 1) RenderIn(sim, Mood.Night, "16-dog-cross-night");
                foreach (var n in s.traffic.blockers)
                    if (Mathf.Abs(n.x - w.x) + Mathf.Abs(n.z - w.z) < 60f)
                        Debug.Log($"OctoDrive near the {(kind == 1 ? "dog" : "cat")} at ({w.x:0.0},{w.z:0.0}), cam ({bx:0.0},{bz:0.0}): blocker kind {n.kind} at ({n.x:0.0},{n.z:0.0}) h {n.heading:0.00} lane {n.lane} halfL {n.halfL:0.0} dir {n.dir}");
                // Close, from the side ahead of it, at a crouch.
                float h = w.heading, fx = Mathf.Sin(h), fz = Mathf.Cos(h);
                cam.position = World.ToUnity(w.x + fx * 2.2f + fz * 2.4f, 0.75f, w.z + fz * 2.2f - fx * 2.4f);
                cam.rotation = Quaternion.LookRotation(World.ToUnity(w.x, kind == 1 ? 0.45f : 0.22f, w.z) - cam.position);
                RenderTo(sim, kind == 1 ? "16-dog-close" : "16-cat-close");
            }
            var dog = s.people.all.Find(x => x.Lying && x.active);
            if (dog == null) { Debug.Log("OctoDrive animals: no dog lying"); return; }
            float Road(float x, float z)
            {
                float best = 999f;
                for (int k = 0; k < World.N_ROADS; k++) best = Mathf.Min(best, Mathf.Min(Mathf.Abs(x - World.RoadPos(k)), Mathf.Abs(z - World.RoadPos(k))));
                return best;
            }
            var along = new Vector2(dog.bx - dog.ax, dog.bz - dog.az).normalized;
            var side = new Vector2(-along.y, along.x);
            if (Road(dog.x + side.x * 2.5f, dog.z + side.y * 2.5f) > Road(dog.x - side.x * 2.5f, dog.z - side.y * 2.5f)) side = -side; // towards the road
            var c = new Vector2(dog.x, dog.z) + side * 1.9f + along * 1.7f;
            cam.position = World.ToUnity(c.x, 1.0f, c.y);
            cam.rotation = Quaternion.LookRotation(World.ToUnity(dog.x, 0.25f, dog.z) - cam.position);
            RenderTo(sim, "16-dog-lying");
            Debug.Log("OctoDrive animals shot");
            SignShots(sim);
        }

        /// <summary>A junction with no lights: the car stood at its DUR line (with its screen), the sign close; a
        /// school's 30 under its triangle, close and with the car going through at 27.</summary>
        static void SignShots(OctoDriveSim sim)
        {
            var s = sim.sim;
            var cam = sim.mainCamera.transform;
            s.egoTurns = false; s.plan.at = -1; s.plan.turn = 0; s.ClearDestination(); s.autoDest = false;
            void Close(float x, float z, float dx, float dz, float y, string name)
            {
                // From the driver's seat 8 m before it, in the kerb lane.
                float rx = -dz, rz = dx;
                var eye = World.ToUnity(x - dx * 8f - rx * 2.2f, 1.4f, z - dz * 8f - rz * 2.2f);
                cam.position = eye; cam.rotation = Quaternion.LookRotation(World.ToUnity(x, y, z) - eye);
                RenderTo(sim, name);
            }
            {
                var u = Signals.UNLIT[0];
                Axis minor = u.major == Axis.NS ? Axis.EW : Axis.NS;
                int road = minor == Axis.EW ? u.j : u.i, cross = minor == Axis.EW ? u.i : u.j;
                s.route = new Route { axis = minor, road = road, dir = 1, lane = 1 };
                var p = s.route.Point(World.RoadPos(cross) - 50f);
                s.PlaceEgo(p.x, p.y, s.route.Heading(), 8f);
                int k = 0;
                for (; k < 300; k++)
                {
                    sim.Advance(0.1f);
                    var st = s.route.NextStop(s.route.Along(s.ego.x, s.ego.z));
                    if (k > 20 && st.dist < 3f && s.ego.v < 0.1f) break;
                }
                // The full second's stop, then the roll up to the line (or let go: whichever comes first).
                float firstStop = s.route.NextStop(s.route.Along(s.ego.x, s.ego.z), -2f).dist;
                for (int m = 0; m < 30 && Signals.EgoGoI < 0; m++) sim.Advance(0.1f);
                var st2 = s.route.NextStop(s.route.Along(s.ego.x, s.ego.z), -2f);
                Shot(sim, OctoDriveSim.CameraMode.Chase, Mood.Day, "17-dur-stop");
                Shot(sim, OctoDriveSim.CameraMode.Chase, Mood.Night, "17-dur-stop-night");
                {
                    // The car's own dipped beams, mid block between two lamps with the road ahead clear: from
                    // behind and above it, the even light 5-40 m on and its cut-off (the critic, round 16; at the
                    // DUR line the beam went out into the junction).
                    var keep = s.route; var at = new Vector3(s.ego.x, s.ego.z, s.ego.heading);
                    var hr = new Route { axis = Axis.NS, road = 2, dir = 1, lane = 1 };
                    float hs = World.RoadPos(2) + World.HALF + 22f;
                    foreach (var n in s.traffic.everything) if (n.axis == Axis.NS && n.road == 2 && n.dir == 1 && n.s > hs - 15f && n.s < hs + 60f) { n.s = hs + 75f + n.halfL; n.Place(); }
                    var hp = hr.Point(hs); s.route = hr; s.PlaceEgo(hp.x, hp.y, hr.Heading(), 0f); s.ClearDrive();
                    sim.mood = Mood.Night; sim.Sync(true);
                    var ec = sim.egoCar.transform; var cm = sim.mainCamera.transform;
                    cm.position = ec.position - ec.forward * 7f + Vector3.up * 3.4f;
                    cm.rotation = Quaternion.LookRotation(ec.position + ec.forward * 22f - cm.position);
                    RenderIn(sim, Mood.Night, "19-headlights-night");
                    s.route = keep; s.PlaceEgo(at.x, at.y, at.z, 0f); s.ClearDrive(); sim.Sync(true);
                }
                Debug.Log($"OctoDrive DUR shot after {k * 0.1f:0.0} s, DUR stops {s.durStops}; nose to the line {firstStop:0.00} m at the stop, {st2.dist:0.00} m now at {s.ego.v * 3.6f:0} km/h, let go {Signals.EgoGoI >= 0}");
                // The main road's diamond at the same junction, from its kerb lane.
                float mdx = u.major == Axis.EW ? 1f : 0f, mdz = u.major == Axis.NS ? 1f : 0f;
                float MX = World.RoadPos(u.i), MZ = World.RoadPos(u.j), mb = World.STOP_DIST + 0.3f, mo = World.HALF + 0.6f;
                Close(MX - mdx * mb - mdz * mo, MZ - mdz * mb + mdx * mo, mdx, mdz, 2.6f, "17-main-sign");
                float dx = minor == Axis.NS ? 0f : 1f, dz = minor == Axis.NS ? 1f : 0f, c = World.HALF + 1f;
                float X = World.RoadPos(u.i), Z = World.RoadPos(u.j);
                float back = World.STOP_DIST + 0.3f, out_ = World.HALF + 0.6f;
                Close(X - dx * back - dz * out_, Z - dz * back + dx * out_, dx, dz, 2.6f, "17-dur-sign");
            }
            // The corner kiosk: from the side road's line it hides the main road; the car rolls up to look.
            {
                var k = World.KIOSKS[0]; int ui = Signals.UnlitIndex(k.i, k.j);
                Axis minor = Signals.UNLIT[ui].major == Axis.NS ? Axis.EW : Axis.NS;
                int road = minor == Axis.NS ? k.i : k.j, cross = minor == Axis.NS ? k.j : k.i; float J = World.RoadPos(cross);
                s.route = new Route { axis = minor, road = road, dir = k.dir, lane = 1 };
                s.plan.at = -1; s.plan.turn = 0; s.ClearDestination(); s.autoDest = false; s.egoTurns = false;
                var p0 = s.route.Point(J - k.dir * 45f); s.PlaceEgo(p0.x, p0.y, s.route.Heading(), 6f);
                int c0 = s.creeps; float atLine = 99f;
                for (int m = 0; m < 400; m++)
                {
                    sim.Advance(0.1f);
                    var st = s.route.NextStop(s.route.Along(s.ego.x, s.ego.z), -7.5f);
                    if (st.cross == cross && Mathf.Abs(s.ego.v) < 0.05f && st.dist > 0f && st.dist < 2f && atLine > 50f) { atLine = st.dist; Shot(sim, OctoDriveSim.CameraMode.Chase, Mood.Day, "18-kiosk-line"); }
                    if (s.creeps > c0 && st.cross == cross && st.dist < -1f && Mathf.Abs(s.ego.v) < 0.05f) { Shot(sim, OctoDriveSim.CameraMode.Chase, Mood.Day, "18-kiosk-creep"); Debug.Log($"OctoDrive kiosk: stood {atLine:0.00} m from the line, crept to {-st.dist:0.00} m past it, why held {s.traffic.WhyHeld}"); break; }
                    if (Signals.EgoGoI >= 0 && st.dist < -1f) { Debug.Log($"OctoDrive kiosk: let go at {-st.dist:0.00} m past the line, creeps {s.creeps - c0}"); break; }
                }
                var kr = World.Kiosks()[0];
                float ex = kr.center.x + k.dir * 9f, ez = kr.center.y - k.dir * 9f;
                var kc = sim.mainCamera.transform;
                kc.position = World.ToUnity(ex, 1.7f, ez); kc.rotation = Quaternion.LookRotation(World.ToUnity(kr.center.x, 1.6f, kr.center.y) - kc.position);
                RenderTo(sim, "18-kiosk");
            }
            for (int road = 0; road < World.N_ROADS; road++)
                for (int span = 0; span < World.N_ROADS - 1; span++)
                {
                    if (!World.School(Axis.EW, road, span)) continue;
                    s.route = new Route { axis = Axis.EW, road = road, dir = 1, lane = 1 };
                    float s0 = World.RoadPos(span) + World.SIGN_AT;
                    var p = s.route.Point(s0 - 60f + 0f);
                    s.PlaceEgo(p.x, p.y, s.route.Heading(), 12f);
                    Signals.GreenFor = Axis.EW; // a clear run into the zone (it stood at the red before it)
                    for (int k = 0; k < 200 && (s.route.Along(s.ego.x, s.ego.z) - s0) < 14f; k++) sim.Advance(0.1f);
                    Signals.GreenFor = null;
                    Shot(sim, OctoDriveSim.CameraMode.Chase, Mood.Day, "17-school-drive");
                    Shot(sim, OctoDriveSim.CameraMode.Chase, Mood.Rain, "17-school-drive-rain");
                    sim.mood = Mood.Day; sim.Sync(true); // (the school frame after it came out in the rain)
                    Debug.Log($"OctoDrive school shot: {s.ego.v * 3.6f:0} km/h, limit {sim.display.LimitKmh}");
                    // The school across the road from its gate: the wall, the gate with its name, the flag, the rails.
                    foreach (var g in World.Schools())
                    {
                        if (g.axis != Axis.EW || g.road != road || g.span != span) continue;
                        float off = World.SCHOOL_FENCE + 2f * World.HALF + 3f;
                        var eye = World.ToUnity(g.gx + g.nx * off + g.nz * 6f, 1.6f, g.gz + g.nz * off - g.nx * 6f);
                        cam.position = eye; cam.rotation = Quaternion.LookRotation(World.ToUnity(g.gx - g.nx * 6f, 4.5f, g.gz - g.nz * 6f) - eye);
                        RenderTo(sim, "17-school");
                    }
                    float side = World.HALF + 0.6f, r = World.RoadPos(road);
                    Close(s0, r + side, 1f, 0f, 3.0f, "17-school-sign");
                    var q = World.ZebraPos(span) - 8f;
                    Close(q, r + side, 1f, 0f, 2.5f, "17-noparking-sign");
                    return;
                }
        }

        public static void SeedTest()
        {
            EditorSceneManager.OpenScene(Setup.ScenePath);
            var sim = Object.FindAnyObjectByType<OctoDriveSim>();
            var sb = new System.Text.StringBuilder();
            uint[] seeds = { 0u, 11u, 2024u, 31337u, 777777u, 123456789u, 4000000001u };
            int crashes = 0, reds = 0;
            sim.Init(); // the city once: building it seven times ran the graphics memory out
            foreach (uint seed in seeds)
            {
                var s = sim.MakeSim(seed);
                s.egoHalfL = sim.sim.egoHalfL; s.egoHalfW = sim.sim.egoHalfW; // the detailed car's size, as Init sets it
                float x0 = s.ego.x, z0 = s.ego.z;
                int jumps = 0; float px = s.ego.x, pz = s.ego.z, moved = 0f;
                var clock = System.Diagnostics.Stopwatch.StartNew();
                for (int k = 0; k < 60 * 300; k++)
                {
                    s.Step(1f / 60f);
                    float d = Mathf.Sqrt((s.ego.x - px) * (s.ego.x - px) + (s.ego.z - pz) * (s.ego.z - pz));
                    if (d > 5f) jumps++; else moved += d; // a jump is a restart
                    px = s.ego.x; pz = s.ego.z;
                }
                string line = $"seed {seed,10}: start ({x0:0},{z0:0})  crashes {s.crashes}  red runs {s.redRuns}  turns {s.turnsTaken}  restarts {jumps}  driven {moved / 1000f:0.0} km  ({clock.Elapsed.TotalSeconds:0.0} s)";
                Debug.Log("OctoDrive " + line);
                sb.AppendLine(line);
                if (seed != 0) { crashes += s.crashes; reds += s.redRuns; }
            }
            sb.AppendLine($"random days: {crashes} crashes, {reds} red runs in 30 minutes");
            Directory.CreateDirectory("Captures");
            File.WriteAllText("Captures/seeds.txt", sb.ToString());
        }

        public static void CrashTest()
        {
            EditorSceneManager.OpenScene(Setup.ScenePath);
            var sim = Object.FindAnyObjectByType<OctoDriveSim>();
            sim.Init();
            var s = sim.sim;
            s.manual = true;
            Directory.CreateDirectory("Captures/drive");
            foreach (var f in Directory.GetFiles("Captures/drive")) File.Delete(f);
            sim.cameraMode = OctoDriveSim.CameraMode.Chase;
            sim.mood = Mood.Day;
            sim.Sync(true);
            Frame(sim, "drive/warmup.jpg", 0f); // the first frame has no colour grading yet
            File.Delete("Captures/drive/warmup.jpg");
            int inside = 0, frame = 0;
            float crashAt = -1f, firstX = 0f, firstZ = 0f, firstH = 0f;
            Rect firstRect = default; string firstWhat = "";
            float firstKerb = -1f; int kerbFrame = 0;
            for (int k = 0; k < 60 * 20; k++)
            {
                // Turn into the nearest building, back away from it a second after the crash, then drive on.
                float t = k / 60f;
                if (crashAt < 0f && s.crashes > 0) { crashAt = t; firstRect = s.lastCrashRect; firstX = s.lastCrashX; firstZ = s.lastCrashZ; firstH = s.lastCrashHeading; firstWhat = s.lastCrashWhat; }
                Command cmd;
                if (crashAt < 0f) cmd = new Command { steer = t < 6f ? 0.25f : 0f, accel = 4.5f };
                else if (t < crashAt + 1f) cmd = new Command { steer = 0f, accel = -0.4f };
                else if (t < crashAt + 3.5f) cmd = new Command { steer = -0.3f, accel = -3f, reverse = true };
                else cmd = new Command { steer = 0.2f, accel = 3f };
                s.manualCommand = cmd;
                s.Step(1f / 60f);
                if (s.Blocked(s.ego.x, s.ego.z, s.ego.heading) != null) inside++;
                // The first kerb from the side, so the body's rise and tilt can be seen (12 frames a second).
                if (firstKerb < 0f && s.lastBump > 0f) firstKerb = t;
                if (firstKerb >= 0f && t < firstKerb + 1.4f && k % 5 == 0)
                {
                    sim.cameraMode = OctoDriveSim.CameraMode.Orbit;
                    sim.orbit = World.Yaw(s.ego.heading).eulerAngles.y - 90f;
                    sim.Sync(true);
                    Frame(sim, $"drive/kerb_{kerbFrame++:00}.jpg", 0f);
                    Debug.Log($"OctoDrive kerb frame {kerbFrame - 1}: t {t - firstKerb:0.00} s, pitch {sim.bodyPitch:0.0} deg, roll {sim.bodyRoll:0.0} deg, speed {s.ego.v:0.0} m/s");
                    sim.cameraMode = OctoDriveSim.CameraMode.Chase;
                    sim.Sync(true);
                }
                if (k % 10 == 0) Frame(sim, $"drive/f_{frame++:000}.jpg", 1f / 6f);
            }
            // The chase camera with a building right behind the car: it must stay out of the wall.
            if (s.crashes > 0)
            {
                s.ego.Place(firstX, firstZ, firstH + Mathf.PI, 0f);
                s.prevX = firstX; s.prevZ = firstZ; s.prevHeading = firstH + Mathf.PI;
                sim.cameraMode = OctoDriveSim.CameraMode.Chase;
                sim.Sync(true);
                for (int k = 0; k < 90; k++)
                {
                    s.manualCommand = new Command { steer = 0f, accel = k < 60 ? 1.5f : -2f };
                    s.Step(1f / 60f);
                    if (k % 10 == 0) Frame(sim, $"drive/wall_{k / 10}.jpg", 1f / 6f);
                }
            }
            // Back to the first crash, with the solid boxes nearby drawn in (the one hit in yellow).
            if (s.crashes > 0)
            {
                var hitRect = firstRect;
                s.ego.Place(firstX, firstZ, firstH, 0f);
                s.prevX = firstX; s.prevZ = firstZ; s.prevHeading = firstH;
                var boxes = new GameObject("Crash boxes");
                var red = Look.Solid("Box red", new Color(1f, 0.1f, 0.1f), 0.2f);
                var yellow = Look.Solid("Box yellow", new Color(1f, 0.85f, 0.1f), 0.2f);
                foreach (var r in s.obstacles)
                {
                    if (Mathf.Abs(r.center.x - firstX) > 30f || Mathf.Abs(r.center.y - firstZ) > 30f) continue;
                    var b = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    b.transform.SetParent(boxes.transform);
                    b.transform.position = World.ToUnity(r.center.x, 0.3f, r.center.y);
                    b.transform.localScale = new Vector3(r.width, 0.25f, r.height);
                    b.GetComponent<Renderer>().sharedMaterial = r == hitRect ? yellow : red;
                }
                sim.cameraMode = OctoDriveSim.CameraMode.Chase;
                sim.Sync(true);
                Frame(sim, "drive/boxes-chase.jpg", 0f);
                sim.cameraMode = OctoDriveSim.CameraMode.Top;
                sim.Sync(true);
                Frame(sim, "drive/boxes-top.jpg", 0f);
                Object.DestroyImmediate(boxes); // they stood about as red blocks in every later test's frames
                Debug.Log($"OctoDrive crash test: first hit {firstWhat} box {hitRect}");
            }
            Debug.Log($"OctoDrive crash test: crashes {s.crashes} (last: {s.lastCrashWhat}), frames overlapping something {inside}, first crash at {crashAt:0.0} s, car at ({s.ego.x:0.0}, {s.ego.z:0.0}) speed {s.ego.v:0.0}");
            PersonTest(sim);
        }

        /// <summary>With the car still standing nose-in at the kerb and its tail in the lane, a traffic car comes up
        /// that lane: it must stop behind, wait, then go round in the other lane, and never touch the car.</summary>
        /// <summary>The body's weight transfer, for the eye: a hard stop from 15 m/s seen from the side, and a
        /// turn at 10 m/s seen from behind (drive/brake_XX, drive/turn_XX), with the pitch and roll logged.</summary>
        static void RideTest(OctoDriveSim sim)
        {
            var s = sim.sim;
            void Clear(float x, float z) { foreach (var o in s.traffic.npcs) if (Vector2.Distance(new Vector2(o.x, o.z), new Vector2(x, z)) < 90f) { o.s += 400f * o.dir; o.Place(); } }
            var lane = new Npc { axis = Axis.NS, road = 2, dir = 1, lane = 0, s = World.RoadPos(1) + 14f };
            lane.Place();
            s.ego.Place(lane.x, lane.z, lane.heading, 15f);
            s.prevX = s.ego.x; s.prevZ = s.ego.z; s.prevHeading = s.ego.heading;
            Clear(lane.x, lane.z);
            sim.Sync(true);
            float most = 0f; int frame = 0;
            for (int k = 0; k < 150; k++)
            {
                s.manualCommand = new Command { steer = 0f, accel = k < 15 ? 0f : -8f };
                s.Step(1f / 60f);
                sim.Sync(false, 1f / 60f);
                // From the side, level with the car and riding along with it, so the nose dip shows.
                var at = sim.egoCar.transform.position;
                var cam = sim.mainCamera.transform;
                cam.position = at + World.Yaw(s.ego.heading) * Vector3.right * 6.5f + Vector3.up * 0.9f;
                cam.rotation = Quaternion.LookRotation(at + Vector3.up * 0.7f - cam.position);
                most = Mathf.Max(most, sim.bodyPitch);
                if (k >= 9 && k % 9 == 0 && frame < 12) Frame(sim, $"drive/brake_{frame++:00}.jpg", 0f, false);
            }
            Debug.Log($"OctoDrive ride test: hard stop from 15 m/s, nose down at most {most:0.00} deg, now {sim.bodyPitch:0.00} deg at {s.ego.v:0.0} m/s");

            var turnLane = new Npc { axis = Axis.NS, road = 2, dir = 1, lane = 0, s = World.RoadPos(2) - 22f };
            turnLane.Place();
            s.ego.Place(turnLane.x, turnLane.z, turnLane.heading, 10f);
            s.prevX = s.ego.x; s.prevZ = s.ego.z; s.prevHeading = s.ego.heading;
            Clear(turnLane.x, turnLane.z);
            sim.cameraMode = OctoDriveSim.CameraMode.Chase;
            sim.Sync(true);
            float lean = 0f; frame = 0; int crashes = s.crashes;
            for (int k = 0; k < 150; k++)
            {
                float t = k / 60f;
                s.manualCommand = new Command { steer = t > 0.9f && t < 2.1f ? 0.45f : 0f, accel = 10f - s.ego.v };
                s.Step(1f / 60f);
                sim.Sync(false, 1f / 60f);
                if (Mathf.Abs(sim.bodyRoll) > Mathf.Abs(lean)) lean = sim.bodyRoll;
                if (k >= 30 && k % 10 == 0 && frame < 12) Frame(sim, $"drive/turn_{frame++:00}.jpg", 0f, false);
            }
            Debug.Log($"OctoDrive ride test: turn at 10 m/s, lean at most {lean:0.00} deg, crashes {s.crashes - crashes}");

            // The chase camera's distance: pulling away from 3 m/s, then braking hard. Frames every 0.4 s.
            var gapLane = new Npc { axis = Axis.NS, road = 2, dir = 1, lane = 0, s = World.RoadPos(2) + 12f };
            gapLane.Place();
            s.ego.Place(gapLane.x, gapLane.z, gapLane.heading, 3f);
            s.prevX = s.ego.x; s.prevZ = s.ego.z; s.prevHeading = s.ego.heading;
            Clear(gapLane.x, gapLane.z);
            sim.cameraMode = OctoDriveSim.CameraMode.Chase;
            sim.Sync(true);
            frame = 0;
            float cruise = 0f, pulling = 0f, braking = float.MaxValue;
            for (int k = 0; k < 240; k++)
            {
                float t = k / 60f;
                float accel = t < 2.6f ? 3f : -7f;
                if (t >= 2.6f && s.ego.v < 0.5f) accel = 0f;
                s.manualCommand = new Command { steer = 0f, accel = accel };
                s.Step(1f / 60f);
                sim.Sync(false, 1f / 60f);
                var c = sim.mainCamera.transform.position - sim.egoCar.transform.position; c.y = 0f;
                float d = c.magnitude;
                if (k == 10) cruise = d;
                if (t < 2.6f) pulling = Mathf.Max(pulling, d);
                else if (s.ego.v > 0.5f) braking = Mathf.Min(braking, d);
                if (k % 24 == 0 && frame < 10) Frame(sim, $"drive/gap_{frame++:00}.jpg", 0f, false);
            }
            Debug.Log($"OctoDrive ride test: chase distance {cruise:0.00} m at the start, {pulling:0.00} m pulling away, {braking:0.00} m braking");
        }

        static void QueueTest(OctoDriveSim sim)
        {
            var s = sim.sim;
            float tx = s.ego.x - Mathf.Sin(s.ego.heading) * s.egoHalfL, tz = s.ego.z - Mathf.Cos(s.ego.heading) * s.egoHalfL;
            // The lane the tail stands in, and a car 40 m back up it.
            Npc car = null; float best = float.MaxValue;
            var probe = new Npc();
            foreach (Axis axis in new[] { Axis.NS, Axis.EW })
                for (int road = 0; road < World.N_ROADS; road++)
                    foreach (int dir in new[] { 1, -1 })
                        for (int lane = 0; lane < 2; lane++)
                        {
                            probe.axis = axis; probe.road = road; probe.dir = dir; probe.lane = lane; probe.s = axis == Axis.NS ? tz : tx;
                            probe.Place();
                            float d = Vector2.Distance(new Vector2(probe.x, probe.z), new Vector2(tx, tz));
                            if (d < best) { best = d; car = new Npc { axis = axis, road = road, dir = dir, lane = lane }; }
                        }
            Debug.Log($"OctoDrive queue test: tail {best:0.00} m from the centre of lane {car?.lane} of road {car?.road} ({car?.axis}, dir {car?.dir}); ego at ({s.ego.x:0.0}, {s.ego.z:0.0}) heading {s.ego.heading * Mathf.Rad2Deg:0}");
            if (car == null || best > 2.5f) { Debug.Log($"OctoDrive queue test: the tail is not in a lane ({best:0.0} m)"); return; }
            // Take the traffic car nearest to that spot and put it there, clearing anything else close by.
            var n = s.traffic.npcs[0];
            float along = car.axis == Axis.NS ? tz : tx;
            n.axis = car.axis; n.road = car.road; n.dir = car.dir; n.lane = car.lane; n.laneT = 1f; n.laneFrom = -1; n.waited = 0f;
            n.s = along - car.dir * 40f; n.v = 9f; n.vmax = 11f; n.Place();
            foreach (var o in s.traffic.npcs)
                if (o != n && Vector2.Distance(new Vector2(o.x, o.z), new Vector2(tx, tz)) < 70f) { o.s += 400f * o.dir; o.Place(); }
            int crashes = s.crashes, frame = 0; float closest = float.MaxValue, stoppedFor = 0f; bool changed = false;
            // Held still: a braking command on a stopped car drives it backwards.
            s.ego.v = 0f;
            var waitedFor = new Dictionary<string, float>(); float movedOn = -1f;
            for (int k = 0; k < 60 * 45; k++)
            {
                s.manualCommand = new Command { steer = 0f, accel = 0f };
                s.ego.v = 0f; s.ego.accel = 0f;
                s.Step(1f / 60f);
                closest = Mathf.Min(closest, Vector2.Distance(new Vector2(n.x, n.z), new Vector2(tx, tz)));
                if (n.v < 0.3f) stoppedFor += 1f / 60f;
                if (n.laneFrom >= 0) changed = true;
                // Why it waits: the light at its next stop line, or the car it follows.
                var nr = new Route { axis = n.axis, road = n.road, dir = n.dir, lane = n.lane };
                var ns = nr.NextStop(n.s);
                string why = ns.cross >= 0 && ns.dist < 6f && nr.LightAt(ns.cross, s.time) != Light.Green ? $"{nr.LightAt(ns.cross, s.time)} light {ns.dist:0.0} m ahead" : "the stopped car";
                string kind = why.Contains("light") ? "a red or yellow light" : "the stopped car";
                if (n.v < 0.3f) { waitedFor.TryGetValue(kind, out var w0); waitedFor[kind] = w0 + 1f / 60f; }
                if (changed && movedOn < 0f && n.v > 3f && k > 60 * 15) movedOn = k / 60f;
                if (k % 60 == 0)
                {
                    float hx = Mathf.Sin(n.heading), hz = Mathf.Cos(n.heading);
                    float ah = (s.ego.x - n.x) * hx + (s.ego.z - n.z) * hz, sd = -(s.ego.x - n.x) * hz + (s.ego.z - n.z) * hx;
                    Debug.Log($"OctoDrive queue {k / 60f:0.0}s: car v {n.v:0.0} lane {n.lane} t {n.laneT:0.00} waited {n.waited:0.0}; ego ahead {ah:0.0} side {sd:0.0} heading diff {Mathf.DeltaAngle(n.heading * Mathf.Rad2Deg, s.ego.heading * Mathf.Rad2Deg):0} ego v {s.ego.v:0.00}; waiting for {why}; crashes {s.crashes - crashes}");
                }
                if (k % 120 == 0)
                {
                    // From above, between the two cars.
                    sim.cameraMode = OctoDriveSim.CameraMode.Top;
                    sim.Sync(true);
                    var mid = (World.ToUnity(n.x, 0f, n.z) + sim.egoCar.transform.position) / 2f;
                    var cam = sim.mainCamera.transform;
                    var up = World.ToUnity(Mathf.Sin(n.heading), 0f, Mathf.Cos(n.heading));
                    cam.position = mid + Vector3.up * 30f;
                    cam.rotation = Quaternion.LookRotation(Vector3.down, up);
                    Frame(sim, $"drive/queue_{frame++:00}.jpg", 0f, false);
                }
            }
            Debug.Log($"OctoDrive queue test: crashes {s.crashes - crashes}, closest {closest:0.0} m from the stopped car's tail, stood still {stoppedFor:0.0} s ({string.Join(", ", System.Linq.Enumerable.Select(waitedFor, p => $"{p.Value:0.0} s for {p.Key}"))}), went round {changed}, drove on at {movedOn:0.0} s, now {n.v:0.0} m/s");
        }

        /// <summary>Is the straight line from the eye to a point clear of the solid things near the ground
        /// (trunks, posts, walls)? Checked in simulator space, with half a metre to spare.</summary>
        static bool InView(Simulation s, Vector3 eye, Vector3 at)
        {
            for (int k = 1; k < 20; k++)
            {
                var p = Vector3.Lerp(eye, at, k / 20f);
                float x = -p.x, z = p.z;
                foreach (var r in s.obstacles)
                    if (x > r.xMin - 0.5f && x < r.xMax + 0.5f && z > r.yMin - 0.5f && z < r.yMax + 0.5f) return false;
            }
            return true;
        }

        /// <summary>Drives off the road, across the pavement, at someone walking there. The car must stop
        /// against them (a crash with "a person"), never overlap them, and they must stand still after.</summary>
        static void PersonTest(OctoDriveSim sim)
        {
            var s = sim.sim;
            if (s.people == null || s.people.all.Count == 0) { Debug.Log("OctoDrive person test: no people"); return; }
            const float V = 6f;
            // A spot on someone's line with a clear run to it straight from the nearer lane.
            Walkers.Walker who = null; Vector2 start = default, target = default; float along = 0f;
            foreach (var w in s.people.all)
            {
                if (!w.active || w.animal != 0) continue;
                var a = new Vector2(w.ax, w.az); var b = new Vector2(w.bx, w.bz);
                var dir = (b - a) / w.len; var n = new Vector2(-dir.y, dir.x);
                for (float d = 4f; d < w.len - 4f && who == null; d += 2f)
                {
                    var p = a + dir * d;
                    foreach (float sgn in new[] { 1f, -1f })
                    {
                        // Out to the road, then into the middle of the near lane.
                        float m = 0f;
                        while (m < 12f && World.Ground(p.x + n.x * sgn * m, p.y + n.y * sgn * m) > 0f) m += 0.25f;
                        if (m >= 12f) continue;
                        var st = p + n * sgn * (m + 1.8f);
                        float heading = Mathf.Atan2(p.x - st.x, p.y - st.y);
                        float run = Vector2.Distance(st, p);
                        bool clear = true;
                        for (float r = 0f; r < run - World.CAR_HALF_L - 0.2f && clear; r += 0.4f)
                        {
                            var q = st + (p - st) / run * r;
                            clear = s.Blocked(q.x, q.y, heading) == null;
                        }
                        foreach (var c in s.traffic.npcs)
                            if ((new Vector2(c.x, c.z) - st).magnitude < 25f) clear = false;
                        if (!clear) continue;
                        who = w; start = st; target = p; along = d;
                        break;
                    }
                }
                if (who != null) break;
            }
            if (who == null) { Debug.Log("OctoDrive person test: no clear run to anyone"); return; }
            // Time them to be at the target when the car's nose gets there.
            float heading0 = Mathf.Atan2(target.x - start.x, target.y - start.y);
            float eta = (Vector2.Distance(start, target) - World.CAR_HALF_L) / V;
            float arrive = s.time + eta;
            who.phase = Mathf.Repeat(along - arrive * who.speed - s.people.shift * 2f * who.len, 2f * who.len);
            s.ego.Place(start.x, start.y, heading0, V);
            s.prevX = start.x; s.prevZ = start.y; s.prevHeading = heading0;
            int crashesBefore = s.crashes, overlap = 0, frame = 0, personHits = 0;
            var others = new List<string>();
            float gap = -1f; bool shot = false;
            sim.cameraMode = OctoDriveSim.CameraMode.Chase;
            sim.Sync(true);
            for (int k = 0; k < 60 * 3; k++)
            {
                // After the contact the car is held where it stopped (a braking command on a stopped car would
                // drive it backwards, and the queue test after this needs it standing nose-in at the kerb).
                bool hitAlready = s.crashes > crashesBefore;
                if (hitAlready) s.ego.v = 0f;
                s.manualCommand = new Command { steer = 0f, accel = hitAlready ? 0f : 0.5f };
                int c0 = s.crashes;
                s.Step(1f / 60f);
                if (s.crashes > c0) { if (s.lastCrashWhat == "a person") personHits++; else others.Add(s.lastCrashWhat); }
                if (World.Overlap(s.ego.x, s.ego.z, s.ego.heading, s.egoHalfL, s.egoHalfW, who.x, who.z, 0f, Walkers.RADIUS, Walkers.RADIUS)) overlap++;
                if (s.crashes > crashesBefore && !shot)
                {
                    // At the moment of contact: how far the person's centre is from the front of the car, measured
                    // along the car (they touch at no more than the person's radius), then a side and a top view.
                    // Where the car stopped against them (before the small rebound that follows a crash).
                    float fx = Mathf.Sin(s.lastCrashHeading), fz = Mathf.Cos(s.lastCrashHeading);
                    float ahead = (who.x - s.lastCrashX) * fx + (who.z - s.lastCrashZ) * fz, side = (who.x - s.lastCrashX) * fz - (who.z - s.lastCrashZ) * fx;
                    gap = ahead - s.egoHalfL;
                    float rebound = Vector2.Distance(new Vector2(s.ego.x, s.ego.z), new Vector2(s.lastCrashX, s.lastCrashZ));
                    Debug.Log($"OctoDrive person test: contact, person centre {gap:0.00} m ahead of the bumper (person radius {Walkers.RADIUS:0.00}), {side:0.00} m off the centre line; then rebound {rebound:0.00} m");
                    // From the side, turning round the car until the view of both is clear of trunks and posts.
                    sim.cameraMode = OctoDriveSim.CameraMode.Orbit;
                    float baseYaw = World.Yaw(s.ego.heading).eulerAngles.y;
                    var person = World.ToUnity(who.x, 1f, who.z);
                    foreach (float turn in new[] { -90f, -60f, -120f, -45f, -135f, 90f, 60f, 120f, 45f, 135f })
                    {
                        sim.orbit = baseYaw + turn;
                        sim.Sync(true);
                        var eye = sim.mainCamera.transform.position;
                        // Both, and the frame either side of them: a trunk at the edge of the picture spoils it too.
                        var carAt = sim.egoCar.transform.position + Vector3.up;
                        var fwd = sim.egoCar.transform.forward;
                        if (InView(s, eye, person) && InView(s, eye, carAt) && InView(s, eye, person + fwd * 4f) && InView(s, eye, carAt - fwd * 5f)) break;
                    }
                    Frame(sim, "drive/person-side.jpg", 0f);
                    // From above, low enough to make out the person: 14 m over the middle of the two.
                    sim.cameraMode = OctoDriveSim.CameraMode.Top;
                    sim.Sync(true);
                    var mid = (person + sim.egoCar.transform.position) / 2f;
                    var cam = sim.mainCamera.transform;
                    cam.position = mid + Vector3.up * 14f - sim.egoCar.transform.forward * 4f;
                    cam.rotation = Quaternion.LookRotation(mid - cam.position, sim.egoCar.transform.forward);
                    Frame(sim, "drive/person-top.jpg", 0f, false);
                    sim.cameraMode = OctoDriveSim.CameraMode.Chase;
                    sim.Sync(true);
                    shot = true;
                }
                if (k % 6 == 0) Frame(sim, $"drive/person_{frame++:00}.jpg", 1f / 10f);
            }
            float wx = who.x, wz = who.z;
            for (int k = 0; k < 60; k++)
            {
                s.ego.v = 0f;
                s.manualCommand = new Command { steer = 0f, accel = 0f };
                int c0 = s.crashes;
                s.Step(1f / 60f);
                if (s.crashes > c0) { if (s.lastCrashWhat == "a person") personHits++; else others.Add(s.lastCrashWhat); }
            }
            bool still = Mathf.Abs(who.x - wx) < 0.01f && Mathf.Abs(who.z - wz) < 0.01f;
            Debug.Log($"OctoDrive person test: crashes with the person {personHits}, other crashes {others.Count} ({string.Join(", ", others)}), frames overlapping the person {overlap}, person stopped {who.stopped} and still {still}");
            QueueTest(sim);
            RideTest(sim);
            ZebraTest(sim);
        }

        /// <summary>The autopilot at 10 m/s towards a mid-block zebra where someone is about to cross: it should
        /// stop short, wait until they are off the road, and drive on. Chase frames drive/zebra_XX.</summary>
        /// <summary>At night: a traffic car turns left at a junction while another comes the other way; it should
        /// wait for the gap, then turn. The ego car follows the turner and stops behind it (close tail lamps).
        /// Chase frames drive/left_XX.</summary>
        static void TurnTest(OctoDriveSim sim)
        {
            var s = sim.sim;
            const int ROAD = 2, K = 3;
            float J = World.RoadPos(K);
            var npcs = s.traffic.npcs;
            // Out of the way: everything near this junction.
            foreach (var o in npcs)
            {
                o.turning = false; o.turn = 0; o.plannedFor = -1;
                if (Vector2.Distance(new Vector2(o.x, o.z), new Vector2(World.RoadPos(ROAD), J)) < 120f) { o.s += 400f * o.dir; o.Place(); }
            }
            var a = npcs[0]; var b = npcs[1];
            a.axis = Axis.NS; a.road = ROAD; a.dir = 1; a.lane = 0; a.laneT = 1f; a.laneFrom = -1; a.s = J - 36f; a.v = 8f; a.vmax = 11f;
            a.plannedFor = K; a.turn = -1; a.turnWait = 0f; a.Place();
            b.axis = Axis.NS; b.road = ROAD; b.dir = -1; b.lane = 0; b.laneT = 1f; b.laneFrom = -1; b.s = J + 75f; b.v = 10f; b.vmax = 11f;
            b.plannedFor = K; b.turn = 0; b.Place();
            // The light at this junction just turned green for this road.
            float half = Signals.GREEN + Signals.YELLOW + Signals.ALL_RED;
            s.time = half + 2f * half * 20f;
            QuietCrossers(s);
            s.route = new Route { axis = Axis.NS, road = ROAD, dir = 1, lane = 0 };
            s.egoTurns = false;
            var lane = new Npc { axis = Axis.NS, road = ROAD, dir = 1, lane = 0, s = J - 52f };
            lane.Place();
            s.ego.Place(lane.x, lane.z, lane.heading, 8f);
            s.prevX = s.ego.x; s.prevZ = s.ego.z; s.prevHeading = s.ego.heading;
            s.manual = false;
            sim.cameraMode = OctoDriveSim.CameraMode.Chase;
            sim.mood = Mood.Night;
            sim.Sync(true);
            int crashes = s.crashes, turns = s.traffic.turnsDone, frame = 0;
            float waited = 0f, gapAtGo = float.NaN, closest = float.MaxValue, took = 0f, tailGap = float.MaxValue, arrived = float.NaN, ttcThen = float.NaN, began = float.NaN;
            bool turned = false;
            for (int k = 0; k < 60 * 25; k++)
            {
                bool before = a.turning;
                s.Step(1f / 60f);
                sim.Sync(false, 1f / 60f);
                if (!a.turning && a.turn < 0 && a.v < 1f) waited += 1f / 60f;
                float entryLeft = (J - World.HALF - a.s);
                float ttcB = (b.s - J) * -b.dir < -World.HALF ? float.PositiveInfinity : ((b.s - J) + World.HALF) / Mathf.Max(0.1f, b.v);
                if (float.IsNaN(arrived) && !a.turning && entryLeft < 4f) { arrived = k / 60f; ttcThen = ttcB; }
                if (float.IsNaN(began) && a.turning) began = k / 60f;
                if (!before && a.turning) gapAtGo = (b.s - J) * b.dir < -World.HALF ? float.PositiveInfinity : ((J - b.s) * b.dir + World.HALF) / Mathf.Max(0.1f, b.v);
                if (a.turning) took += 1f / 60f;
                closest = Mathf.Min(closest, Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z)));
                if (a.turn < 0 && !a.turning) tailGap = Mathf.Min(tailGap, Vector2.Distance(new Vector2(a.x, a.z), new Vector2(s.ego.x, s.ego.z)));
                if (a.axis == Axis.EW) turned = true; // this car, not any other in the city
                if (k % 50 == 0 && frame < 12) Frame(sim, $"drive/left_{frame++:00}.jpg", 0f, false);
                if (k == 400)
                {
                    // Which light makes the glow on the back of the car ahead? The same frame without each.
                    sim.weather.LightsForTest(false, true); Frame(sim, "drive/left_no_ego_lights.jpg", 0f, false);
                    sim.weather.LightsForTest(true, false); Frame(sim, "drive/left_no_traffic_lights.jpg", 0f, false);
                    sim.weather.LightsForTest(true, true); Frame(sim, "drive/left_all_lights.jpg", 0f, false);
                }
                if (turned && frame >= 12) break;
            }
            Debug.Log($"OctoDrive turn test: the left-turner reached the junction at {arrived:0.0} s with the oncoming car {ttcThen:0.0} s off, began turning at {began:0.0} s");
            Debug.Log($"OctoDrive turn test: the left-turner waited {waited:0.0} s (under 1 m/s) for the oncoming car, turned in {took:0.0} s, closest to the oncoming car {closest:0.0} m, ego {tailGap:0.0} m behind it at most, turned {turned}, ego crashes {s.crashes - crashes}, left waits in all {s.traffic.leftWaits}");
            sim.mood = Mood.Day;
            s.manual = true;
            EgoTurnTest(sim);
        }

        /// <summary>By day: the ego car on autopilot turns left at a junction while a car comes the other way;
        /// it should wait for the gap, turn onto the cross road's inner lane and drive on. Frames drive/eturn_XX.</summary>
        static void EgoTurnTest(OctoDriveSim sim)
        {
            var s = sim.sim;
            const int ROAD = 2, K = 3;
            float J = World.RoadPos(K);
            var npcs = s.traffic.npcs;
            foreach (var o in npcs)
            {
                o.turning = false; o.turn = 0; o.plannedFor = -1;
                if (Vector2.Distance(new Vector2(o.x, o.z), new Vector2(World.RoadPos(ROAD), J)) < 120f) { o.s += 400f * o.dir; o.Place(); }
            }
            var b = npcs[1];
            b.axis = Axis.NS; b.road = ROAD; b.dir = -1; b.lane = 0; b.laneT = 1f; b.laneFrom = -1; b.s = J + 62f; b.v = 10f; b.vmax = 11f;
            b.plannedFor = K; b.turn = 0; b.Place();
            float half = Signals.GREEN + Signals.YELLOW + Signals.ALL_RED;
            s.time = half + 2f * half * 30f;
            QuietCrossers(s);
            s.route = new Route { axis = Axis.NS, road = ROAD, dir = 1, lane = 0 };
            var lane = new Npc { axis = Axis.NS, road = ROAD, dir = 1, lane = 0, s = J - 40f };
            lane.Place();
            s.ego.Place(lane.x, lane.z, lane.heading, 8f);
            s.prevX = s.ego.x; s.prevZ = s.ego.z; s.prevHeading = s.ego.heading;
            s.manual = false; s.egoTurns = true;
            Autopilot.PlanTurn(s.plan, s.route, K, -1);
            QuietCrossers(s);
            sim.cameraMode = OctoDriveSim.CameraMode.Chase;
            sim.mood = Mood.Day;
            sim.Sync(true);
            int crashes = s.crashes, turns = s.turnsTaken, frame = 0;
            float arrived = float.NaN, ttcThen = float.NaN, began = float.NaN, done = float.NaN, worst = 0f, kerb = 0f;
            float rearClear = float.NaN; // while waiting: how far the back bumper is past the crossing (positive = clear)
            for (int k = 0; k < 60 * 25; k++)
            {
                s.Step(1f / 60f);
                sim.Sync(false, 1f / 60f);
                float tt = k / 60f;
                float entryLeft = J - World.HALF - (s.ego.z + s.egoHalfL);
                float ttcB = (b.s - J) < -World.HALF ? float.PositiveInfinity : ((b.s - J) + World.HALF) / Mathf.Max(0.1f, b.v);
                if (float.IsNaN(arrived) && entryLeft < 3f) { arrived = tt; ttcThen = ttcB; }
                if (float.IsNaN(began) && s.plan.active) began = tt;
                if (float.IsNaN(done) && s.turnsTaken > turns) done = tt;
                if (!float.IsNaN(done)) worst = Mathf.Max(worst, Mathf.Abs(s.route.LateralError(s.ego)));
                if (World.Ground(s.ego.x, s.ego.z) > 0f) kerb += 1f / 60f;
                if (float.IsNaN(rearClear) && s.plan.active) // where it stood (or crept) waiting for the gap
                    rearClear = (s.ego.z - s.egoHalfL) - (J - World.WALK + World.WALK_W / 2f);
                if (k % 80 == 0 && frame < 12) Frame(sim, $"drive/eturn_{frame++:00}.jpg", 0f, false);
                if (!float.IsNaN(done) && tt > done + 3f && frame >= 12) break;
            }
            Debug.Log($"OctoDrive ego turn test: reached the junction at {arrived:0.0} s with the oncoming car {ttcThen:0.0} s off, began turning at {began:0.0} s, finished at {done:0.0} s, now on {s.route.axis} road {s.route.road} dir {s.route.dir}, worst lane error after it {worst:0.00} m, {kerb:0.0} s with a wheel centre on the pavement, crashes {s.crashes - crashes}, back bumper {rearClear:0.0} m past the crossing while waiting");
            s.manual = true;
            EgoYieldTest(sim);
        }

        /// <summary>By day: the ego turns right while someone crosses the road it turns into. It should stop short
        /// of the crossing, wait for them and then go. Frames drive/yield_XX.</summary>
        /// <summary>Tests jump the clock, which leaves people at junction crossings half way over: send each
        /// back to the kerb it was walking from, waiting.</summary>
        static void QuietCrossers(Simulation s, Walkers.Walker except = null)
        {
            foreach (var c in s.people.crossers)
            {
                if (c == except || c.junction < 0) continue;
                if (c.state == 1) c.state = 0; else if (c.state == 3) c.state = 2;
                c.timer = 0f;
            }
        }

        static void DartTest(OctoDriveSim sim) { DartRun(sim, 12f, "dart"); DartRun(sim, 10f, "dart10"); DartRun(sim, 10f, "dart10busy", true); }

        /// <summary>By day at 10 m/s: someone hidden in front of a parked car runs out when the car is `at` metres
        /// off, nowhere near a crossing. The driver only reacts once it can see them (past the parked car's side).
        /// Frames drive/{name}_XX every 0.25 s from the moment they start.</summary>
        static void DartRun(OctoDriveSim sim, float at, string name, bool busy = false)
        {
            var s = sim.sim;
            const int ROAD = 2;
            float R = World.RoadPos(ROAD);
            // A car parked in a bay on the ego's side (west of road 2, going +z) with 40 m clear behind it and
            // 30 m to the next junction ahead.
            Rect cover = default; bool found = false;
            foreach (var r in s.obstacles)
            {
                if (r.center.x > R - World.HALF || r.center.x < R - World.HALF - World.BAY_D || r.height < 3.5f) continue;
                float front = r.yMax, toJ = float.MaxValue, fromJ = float.MaxValue;
                for (int k = 0; k < World.N_ROADS; k++)
                {
                    float d = World.RoadPos(k) - front;
                    if (d > 0f) toJ = Mathf.Min(toJ, d); else fromJ = Mathf.Min(fromJ, -d);
                }
                if (toJ > 30f && fromJ > 15f && front > World.RoadPos(1) && front < World.RoadPos(4)) { cover = r; found = true; break; }
            }
            if (!found) { Debug.Log($"OctoDrive {name} test: no parked car to hide behind"); return; }
            float zp = cover.yMax + 0.45f, px = cover.center.x;
            foreach (var o in s.traffic.npcs)
                if (Vector2.Distance(new Vector2(o.x, o.z), new Vector2(R, zp)) < 140f) { o.turning = false; o.turn = 0; o.plannedFor = -1; o.s += 400f * o.dir; o.Place(); }
            Walkers.Walker w = null; int seen = 0;
            foreach (var c in s.people.crossers) if (c.junction >= 0 && ++seen == 2) { w = c; break; }
            w.darter = true; w.axis = Axis.NS; w.road = ROAD; w.zp = zp; w.junction = -1;
            w.ax = px; w.az = zp; w.bx = R + World.HALF + 1.2f; w.bz = zp; w.len = w.bx - w.ax;
            w.state = 0; w.timer = 0f; w.wait = 1e9f; w.speed = 2.4f; w.active = true; w.stopped = false;
            QuietCrossers(s, w);
            // Nobody else crossing this road nearby: the car should meet the runner at full speed.
            var paused = new List<Walkers.Walker>();
            foreach (var c in s.people.crossers)
                if (c != w && c.active && c.axis == Axis.NS && c.road == ROAD && Mathf.Abs(c.zp - zp) < 150f) { c.active = false; paused.Add(c); }
            // Busy: someone in plain sight on that pavement 14 m past the runner, standing (the careful driver's cue).
            Walkers.Walker bystander = null;
            if (busy && paused.Count > 0)
            {
                bystander = paused[0]; paused.RemoveAt(0);
                float bx = R - World.HALF - World.BAY_D - 1.2f, bz = zp + 5f;
                bystander.axis = Axis.EW; bystander.road = 0; bystander.junction = 0; bystander.darter = false;
                bystander.ax = bystander.bx = bystander.x = bx; bystander.az = bystander.bz = bystander.z = bz;
                bystander.state = 0; bystander.timer = 0f; bystander.wait = 1e9f; bystander.active = true; bystander.stopped = false;
            }
            s.route = new Route { axis = Axis.NS, road = ROAD, dir = 1, lane = 1 };
            var lane = new Npc { axis = Axis.NS, road = ROAD, dir = 1, lane = 1, s = zp - 40f };
            // A time when the next lights stay green for the whole run, asked of the same rule the driver reads:
            // nothing but the runner to slow for.
            var stopAhead = s.route.NextStop(zp - 40f);
            float t0 = 1500f;
            for (int n = 0; n < 120; n++)
            {
                float t = 1500f + n * 0.5f;
                if (stopAhead.cross < 0 || (s.route.LightAt(stopAhead.cross, t) == Light.Green && s.route.LightAt(stopAhead.cross, t + 8f) == Light.Green)) { t0 = t; break; }
            }
            s.time = t0;
            lane.Place();
            s.ego.Place(lane.x, lane.z, lane.heading, 10f);
            s.prevX = s.ego.x; s.prevZ = s.ego.z; s.prevHeading = s.ego.heading;
            s.manual = false; s.egoTurns = false;
            s.plan.turn = 0; s.plan.at = -1; s.plan.active = false;
            sim.cameraMode = OctoDriveSim.CameraMode.Chase;
            sim.mood = Mood.Day;
            sim.Sync(true);
            int crashes = s.crashes, frame = 0, trigK = -1;
            (float cap, float shift) careAt = default;
            float vAt = float.NaN, peak = 0f, prevV = s.ego.v, closest = 99f, stoppedAt = float.NaN, seenAt = float.NaN, seenT = float.NaN, brakeT = float.NaN;
            for (int k = 0; k < 60 * 12; k++)
            {
                s.Step(1f / 60f);
                sim.Sync(false, 1f / 60f);
                float front = zp - (s.ego.z + s.egoHalfL);
                if (trigK < 0 && front < at) { w.wait = 0f; w.timer = 0f; trigK = k; vAt = s.ego.v; careAt = s.Caution(s.route, s.route.Along(s.ego.x, s.ego.z)); }
                if (trigK >= 0)
                {
                    float tt = (k - trigK) / 60f;
                    if (float.IsNaN(seenAt) && w.OnCrossing && s.CanSee(w)) { seenAt = front; seenT = tt; }
                    float dec = (prevV - s.ego.v) * 60f;
                    if (s.crashes == crashes) peak = Mathf.Max(peak, dec); // the brakes, not the crash stopping it
                    if (float.IsNaN(brakeT) && dec > 3f) brakeT = tt;
                    closest = Mathf.Min(closest, Vector2.Distance(new Vector2(w.x, w.z), new Vector2(s.ego.x, s.ego.z)) - s.egoHalfL);
                    if (float.IsNaN(stoppedAt) && s.ego.v < 0.05f) stoppedAt = front;
                    if ((k - trigK) % 15 == 0 && frame < 10) Frame(sim, $"drive/{name}_{frame++:00}.jpg", 0f, false);
                }
                prevV = s.ego.v;
                if (frame >= 10 && w.state >= 2) break;
            }
            Debug.Log($"OctoDrive {name} test: someone hidden in front of a parked car ran out with the car {at:0} m off at {vAt:0.0} m/s (careful: cap {careAt.cap:0.0}, {careAt.shift:0.00} m off the row); first seen {seenT:0.00} s later with the front {seenAt:0.0} m from them, braking from {brakeT:0.00} s, hardest {peak:0.0} m/s², stopped {stoppedAt:0.0} m short of their line, closest {closest:0.0} m, crashes {s.crashes - crashes}{(s.crashes > crashes ? $" ({s.lastCrashWhat} at {s.lastCrashSpeed:0.0} m/s)" : "")}");
            // Leave them waiting on the far pavement for good (the people are switched back on with the mood, so
            // "inactive" does not last): a runner left standing in the road stopped the next run's car.
            w.darter = false; w.stopped = false; w.state = 2; w.timer = 0f; w.wait = 1e9f; w.x = w.bx; w.z = w.bz;
            foreach (var c in paused) c.active = true;
            s.manual = true;
        }

        static void EgoYieldTest(OctoDriveSim sim)
        {
            var s = sim.sim;
            const int ROAD = 2, K = 3;
            float J = World.RoadPos(K), R = World.RoadPos(ROAD);
            foreach (var o in s.traffic.npcs)
                if (Vector2.Distance(new Vector2(o.x, o.z), new Vector2(R, J)) < 120f) { o.turning = false; o.turn = 0; o.plannedFor = -1; o.s += 400f * o.dir; o.Place(); }
            // Someone at the crossing over road K, on the side the ego turns into (it turns right: -x).
            Walkers.Walker w = null;
            foreach (var c in s.people.crossers) if (c.junction >= 0) { w = c; break; }
            float zp = R - World.WALK, e = World.HALF + 1.2f;
            w.axis = Axis.EW; w.road = K; w.zp = zp; w.junction = ROAD;
            w.ax = zp; w.az = J + e; w.bx = zp; w.bz = J - e; w.len = 2f * e; // from the far side towards the ego's side
            w.state = 0; w.timer = 0f; w.wait = 2.5f; w.speed = 1.3f; w.active = true; w.stopped = false;
            QuietCrossers(s, w);
            float half = Signals.GREEN + Signals.YELLOW + Signals.ALL_RED;
            s.time = 2f * half * 40f + ((ROAD + K) % 2 != 0 ? half : 0f); // NS green just starting at (ROAD, K)
            s.route = new Route { axis = Axis.NS, road = ROAD, dir = 1, lane = 1 };
            var lane = new Npc { axis = Axis.NS, road = ROAD, dir = 1, lane = 1, s = J - 38f };
            lane.Place();
            s.ego.Place(lane.x, lane.z, lane.heading, 8f);
            s.prevX = s.ego.x; s.prevZ = s.ego.z; s.prevHeading = s.ego.heading;
            s.manual = false; s.egoTurns = true;
            Autopilot.PlanTurn(s.plan, s.route, K, 1);
            sim.cameraMode = OctoDriveSim.CameraMode.Chase;
            sim.mood = Mood.Day;
            sim.Sync(true);
            int crashes = s.crashes, turns = s.turnsTaken, frame = 0;
            float stepped = float.NaN, stoppedFor = 0f, closest = 99f, done = float.NaN, crossed = float.NaN;
            for (int k = 0; k < 60 * 30; k++)
            {
                s.Step(1f / 60f);
                sim.Sync(false, 1f / 60f);
                float tt = k / 60f;
                if (k == 0) QuietCrossers(s, w);
                if (float.IsNaN(stepped) && w.OnCrossing) stepped = tt;
                if (!float.IsNaN(stepped) && float.IsNaN(crossed) && !w.OnCrossing) crossed = tt;
                if (s.plan.yielding && s.ego.v < 0.3f) stoppedFor += 1f / 60f;
                if (w.OnCrossing) closest = Mathf.Min(closest, Vector2.Distance(new Vector2(w.x, w.z), new Vector2(s.ego.x, s.ego.z)) - s.egoHalfL);
                if (float.IsNaN(done) && s.turnsTaken > turns) done = tt;
                if (k % 75 == 0 && frame < 12) Frame(sim, $"drive/yield_{frame++:00}.jpg", 0f, false);
                if (!float.IsNaN(done) && tt > done + 2f && frame >= 12) break;
            }
            Debug.Log($"OctoDrive yield test: the person stepped out at {stepped:0.0} s and was across at {crossed:0.0} s; the turning car stood {stoppedFor:0.0} s for them, came within {closest:0.0} m of them, finished the turn at {done:0.0} s, crashes {s.crashes - crashes}{(s.crashes > crashes ? $" ({s.lastCrashWhat} at {s.lastCrashX:0.0},{s.lastCrashZ:0.0})" : "")}");
            DartTest(sim);
            s.manual = true;
        }

        static void ZebraTest(OctoDriveSim sim)
        {
            var s = sim.sim;
            const int ROAD = 2, SPAN = 4;
            float zp = World.ZebraPos(SPAN);
            Walkers.Walker who = null;
            foreach (var w in s.people.crossers) if (w.axis == Axis.NS && w.road == ROAD && Mathf.Abs(w.zp - zp) < 1f) { who = w; break; }
            if (who == null) { Debug.Log("OctoDrive zebra test: no one at that zebra"); return; }
            who.active = true; who.stopped = false; who.state = 0; who.timer = 0f; who.wait = 0.5f;
            foreach (var w in s.people.crossers) if (w != who && w.axis == Axis.NS && w.road == ROAD) w.active = false;
            s.route = new Route { axis = Axis.NS, road = ROAD, dir = 1, lane = 0 };
            s.egoTurns = false;
            var lane = new Npc { axis = Axis.NS, road = ROAD, dir = 1, lane = 0, s = zp - 45f };
            lane.Place();
            s.ego.Place(lane.x, lane.z, lane.heading, 10f);
            s.prevX = s.ego.x; s.prevZ = s.ego.z; s.prevHeading = s.ego.heading;
            foreach (var o in s.traffic.npcs)
                if (o.axis == Axis.NS && o.road == ROAD && Mathf.Abs(o.s - zp) < 90f) { o.s += 200f; o.Place(); }
            s.manual = false;
            sim.cameraMode = OctoDriveSim.CameraMode.Chase;
            sim.Sync(true);
            int crashes = s.crashes, frame = 0;
            float closest = float.MaxValue, stoppedAt = float.NaN, waited = 0f, stepped = float.NaN;
            bool wentOn = false, closeShot = false;
            for (int k = 0; k < 60 * 30; k++)
            {
                s.Step(1f / 60f);
                sim.Sync(false, 1f / 60f);
                float t = k / 60f;
                if (float.IsNaN(stepped) && who.state == 1) stepped = (zp - s.ego.z);
                float front = zp - World.ZEBRA_W / 2f - (s.ego.z + s.egoHalfL);
                if (who.OnCrossing) closest = Mathf.Min(closest, Vector2.Distance(new Vector2(who.x, who.z), new Vector2(s.ego.x, s.ego.z)));
                if (s.ego.v < 0.1f) { waited += 1f / 60f; if (float.IsNaN(stoppedAt)) stoppedAt = front; }
                if (!float.IsNaN(stoppedAt) && s.ego.z > zp + 5f) { wentOn = true; }
                if (k % 90 == 0 && frame < 12) Frame(sim, $"drive/zebra_{frame++:00}.jpg", 0f, false);
                // One close look when the person is in the middle of the road, from just behind the stopped car.
                if (!closeShot && who.OnCrossing && Mathf.Abs(who.x - World.RoadPos(ROAD)) < 1.5f)
                {
                    closeShot = true;
                    var cam = sim.mainCamera.transform;
                    cam.position = World.ToUnity(s.ego.x - 1.2f, 2.1f, s.ego.z - 3.5f);
                    cam.LookAt(World.ToUnity(who.x, 1.0f, who.z));
                    Frame(sim, "drive/zebra_close.jpg", 0f, false);
                    sim.Sync(true);
                }
                if (wentOn && frame >= 12) break;
            }
            int zebraCrashes = s.crashes - crashes; // before the turn tests that follow add their own
            TurnTest(sim);
            Debug.Log($"OctoDrive zebra test: the person stepped out with the car {stepped:0.0} m off, the car stopped {stoppedAt:0.0} m short of the zebra, waited {waited:0.0} s, came within {closest:0.0} m of the person, crashes {zebraCrashes}, drove on {wentOn}");
            s.manual = true;
        }


        static Texture2D crashLabel;

        /// <summary>One small chase-camera frame of a drive, for judging motion and crashes.</summary>
        static void Frame(OctoDriveSim sim, string name, float dt, bool place = true)
        {
            const int W = 960, H = 540;
            if (place) sim.Sync(false, dt);
            // One target and one readback texture for every frame: a fresh pair each time (hundreds per test run)
            // ran the graphics memory out once the traffic became the detailed model.
            if (frameTarget == null) frameTarget = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            if (framePixels == null) framePixels = new Texture2D(W, H, TextureFormat.RGB24, false);
            var rt = frameTarget;
            sim.NearDetail(sim.mainCamera.transform.position);
            sim.mainCamera.targetTexture = rt;
            sim.mainCamera.Render();
            sim.mainCamera.targetTexture = null;
            RenderTexture.active = rt;
            // What the player sees on screen after a crash: a red edge and the word, drawn into the frame.
            float since = sim.sim.time - sim.sim.lastCrash;
            if (since >= 0f && since < 1f)
            {
                if (crashLabel == null)
                    crashLabel = Labels.Render("Crash", 3f, 0.6f, 600, new Color(0f, 0f, 0f, 0f), st => st.Text("CRASH!", 0f, 0f, 0.42f, new Color(1f, 0.25f, 0.2f)));
                GL.PushMatrix();
                GL.LoadPixelMatrix(0, W, H, 0);
                float e = H * 0.035f;
                if (since < 0.35f)
                {
                    var edge = new Color(1f, 0f, 0f, 0.35f * (1f - since / 0.35f));
                    foreach (var r in new[] { new Rect(0, 0, W, e), new Rect(0, H - e, W, e), new Rect(0, 0, e, H), new Rect(W - e, 0, e, H) })
                        Graphics.DrawTexture(r, Texture2D.whiteTexture, new Rect(0, 0, 1, 1), 0, 0, 0, 0, edge);
                }
                Graphics.DrawTexture(new Rect(W / 2 - 150, H * 0.2f, 300, 60), crashLabel, new Rect(0, 0, 1, 1), 0, 0, 0, 0, new Color(0.5f, 0.5f, 0.5f, 0.5f * (1f - since)));
                GL.PopMatrix();
            }
            var tex = framePixels;
            tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            File.WriteAllBytes(Path.Combine("Captures", name), tex.EncodeToJPG(88));
        }
        static RenderTexture frameTarget;
        static Texture2D framePixels;
    }
}
