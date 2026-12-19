// Renders a showcase video as numbered frames (Captures/video/frame_00000.jpg ...), from the
// command line: -executeMethod OctoDrive.EditorTools.Video.Run. Encode them with ffmpeg.
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace OctoDrive.EditorTools
{
    public static class Video
    {
        const int W = 1920, H = 1080, FPS = 30;

        struct Shot
        {
            public float seconds; public OctoDriveSim.CameraMode camera; public Mood mood; public float orbit;
            public Shot(float s, OctoDriveSim.CameraMode c, Mood m, float o = 0f) { seconds = s; camera = c; mood = m; orbit = o; }
        }

        static readonly Shot[] Script =
        {
            new Shot(5f, OctoDriveSim.CameraMode.Orbit, Mood.Day, 150f),
            new Shot(4f, OctoDriveSim.CameraMode.Chase, Mood.Day),
            new Shot(4f, OctoDriveSim.CameraMode.Chase, Mood.Sunset),
            new Shot(4f, OctoDriveSim.CameraMode.Low, Mood.Rain),
            new Shot(5f, OctoDriveSim.CameraMode.Chase, Mood.Night),
        };

        [MenuItem("OctoDrive/Render showcase video frames")]
        public static void Run()
        {
            EditorSceneManager.OpenScene(Setup.ScenePath);
            var sim = Object.FindAnyObjectByType<OctoDriveSim>();
            sim.Init();
            string dir = Path.Combine("Captures", "video");
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            Directory.CreateDirectory(dir);

            var main = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
            float dt = 1f / FPS;
            int frame = 0;

            sim.Advance(4f); // start moving, away from the first light
            // One throwaway frame: colour grading is not ready on the very first render.
            Render(sim, main, tex, null);

            foreach (var shot in Script)
            {
                sim.cameraMode = shot.camera;
                sim.mood = shot.mood;
                if (shot.camera == OctoDriveSim.CameraMode.Orbit) sim.orbit = shot.orbit;
                sim.Sync(true);
                int frames = Mathf.RoundToInt(shot.seconds * FPS);
                for (int f = 0; f < frames; f++)
                {
                    sim.sim.Step(dt / 2); sim.sim.Step(dt / 2);
                    sim.Sync(false, dt);
                    sim.weather.StepEffects(dt);
                    Render(sim, main, tex, Path.Combine(dir, $"frame_{frame++:00000}.jpg"));
                }
            }
            main.Release();
            Debug.Log($"OctoDrive video: {frame} frames in {Path.GetFullPath(dir)}");
        }

        static void Render(OctoDriveSim sim, RenderTexture main, Texture2D tex, string path)
        {
            var cam = sim.mainCamera;
            cam.targetTexture = main;
            cam.Render();
            cam.targetTexture = null;
            sim.display.camera.Render();

            RenderTexture.active = main;
            GL.PushMatrix();
            GL.LoadPixelMatrix(0, W, H, 0);
            float w = 560, h = w * 9 / 16;
            Graphics.DrawTexture(new Rect(28, H - h - 28, w, h), sim.display.texture);
            GL.PopMatrix();
            tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            if (path != null) File.WriteAllBytes(path, tex.EncodeToJPG(93));
        }
    }
}
