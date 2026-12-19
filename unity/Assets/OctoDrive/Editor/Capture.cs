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
            sim.mood = Mood.Day;
            sim.Sync(true);
            File.Delete(Path.Combine("Captures", "0-warmup.png"));
            Debug.Log("OctoDrive capture finished: " + Path.GetFullPath("Captures"));
        }

        static void Shot(OctoDriveSim sim, OctoDriveSim.CameraMode mode, Mood mood, string name)
        {
            const int W = 1920, H = 1080;
            sim.cameraMode = mode;
            sim.mood = mood;
            sim.Sync(true);

            var cam = sim.mainCamera;
            var main = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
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

            var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            File.WriteAllBytes(Path.Combine("Captures", name + ".png"), tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            main.Release();
            Object.DestroyImmediate(main);
            Debug.Log($"OctoDrive capture: {name} ({sim.display.Status})");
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
            int inside = 0;
            for (int k = 0; k < 60 * 40; k++)
            {
                // Drive into whatever is ahead for 30 s, then back up for 10 s.
                bool back = k >= 60 * 30;
                s.manualCommand = back ? new Command { steer = 0f, accel = -3f, reverse = true } : new Command { steer = k < 60 * 6 ? 0.25f : 0f, accel = 4.5f };
                s.Step(1f / 60f);
                if (World.Solid(s.ego.x, s.ego.z)) inside++;
                if (k % 10 == 0 && k < 60 * 34) Frame(sim, $"drive/f_{k / 10:000}.jpg", 1f / 6f);
            }
            Debug.Log($"OctoDrive crash test: crashes {s.crashes} (last: {s.lastCrashWhat}), frames inside a lot {inside}, car at ({s.ego.x:0.0}, {s.ego.z:0.0}) speed {s.ego.v:0.0}");
        }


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
