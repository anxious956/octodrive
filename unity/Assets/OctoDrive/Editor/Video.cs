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

        /// <summary>The trained model at the wheel in the game itself, from the start of the default drive (nothing picked): the I key pressed twice, then
        /// 45 s by day, 25 s by night, 25 s of rain, the autopilot as safety driver as in play. Fifteen frames a second into Captures/drive, and a line every
        /// half second in Captures/drive.txt: time, speed, who has the wheel, takeovers, crashes, touches, what the screen says.</summary>
        public static void ModelDrive()
        {
            EditorSceneManager.OpenScene(Setup.ScenePath);
            var sim = Object.FindAnyObjectByType<OctoDriveSim>();
            sim.Init(11);
            sim.NextAiMode(); sim.NextAiMode();
            string dir = Path.Combine("Captures", "drive");
            Directory.CreateDirectory(dir);
            // DRIVEFRAMES=123,464: the same drive, but only these pictures (into drive_try), for trying a light.
            string some = System.Environment.GetEnvironmentVariable("DRIVEFRAMES"); var only = string.IsNullOrEmpty(some) ? null : new System.Collections.Generic.HashSet<string>(some.Split(','));
            if (only != null) { dir = Path.Combine("Captures", "drive_try"); Directory.CreateDirectory(dir); }
            foreach (var old in Directory.GetFiles(dir, "frame_*.jpg")) File.Delete(old);
            var main = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
            var log = new System.Text.StringBuilder(); var ci = System.Globalization.CultureInfo.InvariantCulture;
            var s = sim.sim; int frame = 0;
            log.AppendLine($"mode {sim.aiMode}, planner {sim.planner != null}, camera model {sim.model != null}");
            Render(sim, main, tex, null);
            foreach (var part in new[] { (45f, Mood.Day), (25f, Mood.Night), (25f, Mood.Rain) })
            {
                sim.mood = part.Item2; sim.cameraMode = OctoDriveSim.CameraMode.Chase; sim.Sync(true);
                for (int f = 0; f < Mathf.RoundToInt(part.Item1 * 15f); f++)
                {
                    for (int k = 0; k < 4; k++)
                    {
                        s.Step(1f / 60f);
                        if (sim.planner != null && sim.planner.Due(s)) { s.modelCommand = sim.planner.Drive(s); s.modelStamp = s.time; }
                    }
                    sim.Sync(false, 1f / 15f); sim.weather.StepEffects(1f / 15f);
                    if (f % 8 == 0) log.AppendLine(string.Format(ci, "{0:00000} {1:0.0} s {2} {3:0.0} m/s {4} takeovers {5} crashes {6} touches {7} at ({8:0},{9:0}) | {10} | {11}", frame, s.time, part.Item2, s.ego.v, s.ModelHasIt ? "model" : "autopilot", s.takeovers, s.crashes, s.touches, s.ego.x, s.ego.z, sim.display.Status, sim.display.SeenLine));
                    if (only == null || only.Contains(frame.ToString())) Render(sim, main, tex, Path.Combine(dir, $"frame_{frame:00000}.jpg"));
                    frame++;
                }
            }
            main.Release();
            File.WriteAllText(Path.Combine("Captures", only == null ? "drive.txt" : "drive_try.txt"), log.ToString());
            Debug.Log($"OctoDrive model drive: {frame} frames");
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
