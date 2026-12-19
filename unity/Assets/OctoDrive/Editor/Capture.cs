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

            sim.Advance(14f);
            Shot(sim, OctoDriveSim.CameraMode.Chase, Mood.Day, "0-warmup"); // the first frame has no colour grading yet
            Shot(sim, OctoDriveSim.CameraMode.Chase, Mood.Day, "1-chase");
            Shot(sim, OctoDriveSim.CameraMode.Low, Mood.Day, "2-low");
            sim.orbit = 145f;
            Shot(sim, OctoDriveSim.CameraMode.Orbit, Mood.Day, "5-car");
            sim.orbit = 90f;  Shot(sim, OctoDriveSim.CameraMode.Orbit, Mood.Day, "8-side");
            sim.orbit = 180f; Shot(sim, OctoDriveSim.CameraMode.Orbit, Mood.Day, "9-front");
            sim.orbit = 35f;  Shot(sim, OctoDriveSim.CameraMode.Orbit, Mood.Day, "10-rear");
            sim.Advance(9f);
            Shot(sim, OctoDriveSim.CameraMode.Top, Mood.Day, "3-top");
            Shot(sim, OctoDriveSim.CameraMode.Chase, Mood.Night, "4-night");
            Shot(sim, OctoDriveSim.CameraMode.Chase, Mood.Sunset, "6-sunset");
            Shot(sim, OctoDriveSim.CameraMode.Low, Mood.Rain, "7-rain");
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
                cam.position = at + near.transform.right * 11f + near.transform.forward * 9f + Vector3.up * 2.6f;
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
        static void RenderTo(OctoDriveSim sim, string name)
        {
            const int W = 1920, H = 1080;
            var cam = sim.mainCamera;
            var rt = ShotTarget();
            cam.targetTexture = rt; cam.Render(); cam.targetTexture = null;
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

            // Put the car's display in the lower-left corner, as on screen.
            RenderTexture.active = main;
            GL.PushMatrix();
            GL.LoadPixelMatrix(0, W, H, 0);
            float w = 440, h = w * 9 / 16;
            if (mode != OctoDriveSim.CameraMode.Orbit) Graphics.DrawTexture(new Rect(24, H - h - 24, w, h), sim.display.texture); // beauty shots go without it
            GL.PopMatrix();

            var tex = ShotPixels();
            tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            File.WriteAllBytes(Path.Combine("Captures", name + ".png"), tex.EncodeToPNG());
            Debug.Log($"OctoDrive capture: {name} ({sim.display.Status}) mem {UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong() >> 20} MB gfx {UnityEngine.Profiling.Profiler.GetAllocatedMemoryForGraphicsDriver() >> 20} MB");
        }

        /// <summary>Drives the car by hand in a tight circle for a while, then straight on: it must stop at
        /// buildings and count crashes, never end up inside a building lot.</summary>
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
                Debug.Log($"OctoDrive crash test: first hit {firstWhat} box {hitRect}");
            }
            Debug.Log($"OctoDrive crash test: crashes {s.crashes} (last: {s.lastCrashWhat}), frames overlapping something {inside}, first crash at {crashAt:0.0} s, car at ({s.ego.x:0.0}, {s.ego.z:0.0}) speed {s.ego.v:0.0}");
        }


        static Texture2D crashLabel;

        /// <summary>One small chase-camera frame of a drive, for judging motion and crashes.</summary>
        static void Frame(OctoDriveSim sim, string name, float dt)
        {
            const int W = 960, H = 540;
            sim.Sync(false, dt);
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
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
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            File.WriteAllBytes(Path.Combine("Captures", name), tex.EncodeToJPG(88));
            Object.DestroyImmediate(tex);
            rt.Release();
            Object.DestroyImmediate(rt);
        }
    }
}
