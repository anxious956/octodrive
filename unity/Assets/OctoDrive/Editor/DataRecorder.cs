// Training data from inside the city: the car drives itself (the expert autopilot, to destinations it picks
// itself) and, five times a second, the view from its windscreen camera is saved with what a driving model is
// to learn from it: the expert's steering and acceleration, the speed, the next turn the route takes, the light
// ahead, and a 2D box round every car, two-wheeler, person and animal the cameras make out in the picture.
// By day, at night and in rain, a new city (seed) every episode.
//
// Run from the command line (Unity closed):
//   Unity.exe -batchmode -quit -projectPath D:\OctoCode\unity -executeMethod OctoDrive.EditorTools.DataRecorder.Record
//     [-seeds 1,2,3] [-minutes 3] [-perturb 0|1] [-out D:\OctoCode\data\unity]
// Writes <out>\<date-time>\images\000001.jpg ... and labels.jsonl, one line a picture.
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace OctoDrive.EditorTools
{
    public static class DataRecorder
    {
        const int W = ModelDriver.W, H = ModelDriver.H;
        const float EVERY = ModelDriver.EVERY, FOV = ModelDriver.FOV;

        static string Arg(string name, string fallback)
        {
            var a = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(a, name);
            return i >= 0 && i + 1 < a.Length ? a[i + 1] : fallback;
        }

        public static void Record()
        {
            var inv = CultureInfo.InvariantCulture;
            int[] seeds = Arg("-seeds", "1,2,3").Split(',').Select(int.Parse).ToArray();
            float minutes = float.Parse(Arg("-minutes", "3"), inv);
            bool perturb = Arg("-perturb", "1") != "0";
            string root = Path.Combine(Arg("-out", Path.GetFullPath("../data/unity")), DateTime.Now.ToString("yyyyMMdd-HHmm"));
            Directory.CreateDirectory(Path.Combine(root, "images"));

            EditorSceneManager.OpenScene(Setup.ScenePath);
            DynamicGI.UpdateEnvironment();
            var sim = Object.FindAnyObjectByType<OctoDriveSim>();
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 2 };
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
            var moods = new[] { Mood.Day, Mood.Night, Mood.Rain };
            int frame = 0;
            using (var labels = new StreamWriter(Path.Combine(root, "labels.jsonl"), false, new UTF8Encoding(false)))
            {
                for (int e = 0; e < seeds.Length; e++)
                {
                    var mood = moods[e % moods.Length];
                    sim.Init((uint)seeds[e]);
                    // (The city before this one is still in memory until asked for: 18 cities ran the machine out of it.)
                    UnityEditor.EditorUtility.UnloadUnusedAssetsImmediate(); GC.Collect();
                    sim.mood = mood; sim.Sync(true);
                    var s = sim.sim;
                    // Two drives in three turn at six junctions in ten (left and right alike) rather than make
                    // for a destination: going somewhere, the car turned once in three minutes, and 1,600
                    // pictures held two turns, both to the left (the critic, round 18).
                    s.autoDest = e % 3 == 2;
                    if (!s.autoDest) s.ClearDestination();
                    sim.Advance(5f); // traffic under way
                    float stood = 0f; int standing = 0;
                    int crashes0 = s.crashes;
                    var shake = new System.Random(seeds[e] * 7919);
                    float nextShake = 6f; int shaken = 0;
                    for (float t = 0f; t < minutes * 60f; t += EVERY)
                    {
                        // Off its line now and then (half a metre aside, a few degrees round), on a straight
                        // stretch at speed with nothing near: the expert steers back, and the pictures of that
                        // teach a model what to do when it has drifted, which perfect driving never shows it.
                        if (perturb && t >= nextShake)
                        {
                            nextShake = t + 5f + (float)shake.NextDouble() * 6f;
                            var eg = s.ego;
                            bool calm = !s.plan.active && !s.route.Changing && eg.v > 4f && !s.lastCommand.reverse;
                            foreach (var n in s.traffic.everything)
                                if ((n.x - eg.x) * (n.x - eg.x) + (n.z - eg.z) * (n.z - eg.z) < 12f * 12f) calm = false;
                            if (calm)
                            {
                                float side = ((float)shake.NextDouble() * 2f - 1f) * 0.55f, turn = ((float)shake.NextDouble() * 2f - 1f) * 0.06f;
                                float sn = Mathf.Sin(eg.heading), cn = Mathf.Cos(eg.heading);
                                s.PlaceEgo(eg.x + cn * side, eg.z - sn * side, eg.heading + turn, eg.v);
                                shaken = 15; // 3 s of getting back
                            }
                        }
                        if (shaken > 0) shaken--;
                        sim.Advance(EVERY);
                        // Standing (at a red light, in a queue): after the first two seconds one picture in five.
                        // Half of all the pictures were of a red light, the car not moving.
                        stood = Mathf.Abs(s.ego.v) < 0.1f ? stood + EVERY : 0f;
                        if (stood > 2f && ++standing % 5 != 0) continue;
                        var cam = sim.mainCamera;
                        float fov0 = cam.fieldOfView;
                        ModelDriver.PlaceCamera(s, cam);
                        cam.fieldOfView = FOV; cam.aspect = (float)W / H;
                        sim.NearDetail(cam.transform.position);
                        sim.weather.Follow(cam.transform.position, sim.egoCar.transform.position, 0f, true);
                        cam.targetTexture = rt; cam.Render(); cam.targetTexture = null;
                        RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply(); RenderTexture.active = null;
                        frame++;
                        File.WriteAllBytes(Path.Combine(root, "images", frame.ToString("000000") + ".jpg"), tex.EncodeToJPG(90));
                        labels.WriteLine(Label(sim, cam, frame, seeds[e], mood, s.crashes > crashes0, shaken > 0));
                        crashes0 = s.crashes;
                        cam.fieldOfView = fov0; cam.ResetAspect();
                    }
                    labels.Flush();
                    Debug.Log($"OctoDrive data: seed {seeds[e]} {mood} done, {frame} pictures so far");
                }
            }
            Debug.Log($"OctoDrive data: {frame} pictures in {root}");
        }

        /// <summary>Length, width and height of each kind of thing (m), for its box in the picture.</summary>
        static Vector3 Size(Kind k) => k switch
        {
            Kind.Pedestrian => new Vector3(0.5f, 0.5f, 1.75f),
            Kind.Child => new Vector3(0.4f, 0.4f, 1.2f),
            Kind.Bike => new Vector3(1.8f, 0.6f, 1.7f),
            Kind.Moto => new Vector3(2.1f, 0.8f, 1.5f),
            Kind.Animal => new Vector3(0.9f, 0.35f, 0.6f),
            Kind.Van => new Vector3(5.4f, 2.0f, 2.3f),
            Kind.Bus => new Vector3(12f, 2.55f, 3.1f),
            Kind.Ambulance => new Vector3(6f, 2.2f, 2.7f),
            Kind.FireEngine => new Vector3(8f, 2.5f, 3.2f),
            Kind.Works => new Vector3(14f, 2.6f, 1.1f),
            _ => new Vector3(4.7f, 1.9f, 1.45f),
        };

        /// <summary>One line of labels for a picture. `expert`: the autopilot's command where the model was driving
        /// (what it should have done there), else the command that drove the car.</summary>
        public static string Label(OctoDriveSim sim, Camera cam, int frame, int seed, Mood mood, bool crashed, bool recovering, bool expert = false)
        {
            var inv = CultureInfo.InvariantCulture;
            var s = sim.sim;
            var drove = expert ? s.expertCommand : s.lastCommand;
            float along = s.route.Along(s.ego.x, s.ego.z);
            var stop = s.route.NextStop(along);
            string light = stop.cross >= 0 && stop.dist < 80f ? s.route.LightAt(stop.cross, s.time).ToString() : "None";
            int turn = s.plan.at >= 0 ? s.plan.turn : 0;
            float toTurn = s.plan.at >= 0 ? (World.RoadPos(s.plan.at) - along) * s.route.dir : -1f;
            var sb = new StringBuilder();
            sb.Append('{');
            sb.AppendFormat(inv, "\"frame\":{0},\"image\":\"images/{0:000000}.jpg\",\"seed\":{1},\"mood\":\"{2}\",\"t\":{3:0.00},", frame, seed, mood, s.time);
            sb.AppendFormat(inv, "\"speed\":{0:0.000},\"steer\":{1:0.0000},\"accel\":{2:0.000},\"reverse\":{3},", s.ego.v, drove.steer, drove.accel, drove.reverse ? "true" : "false");
            sb.AppendFormat(inv, "\"lane\":{0},\"changing\":{1},\"turn\":{2},\"to_turn\":{3:0.0},\"in_turn\":{4},", s.route.lane, s.route.Changing ? "true" : "false", turn, toTurn, s.plan.active ? "true" : "false");
            // What the model is told there (ModelDriver.Command), and whether the stretch is one the autopilot keeps for itself.
            sb.AppendFormat(inv, "\"cmd\":{0},\"own\":\"{1}\",", ModelDriver.Command(s), s.ExpertOnly() ?? "");
            sb.AppendFormat(inv, "\"light\":\"{0}\",\"to_stop\":{1:0.0},\"crash\":{2},\"recovering\":{3},\"objects\":[", light, stop.cross >= 0 ? stop.dist : -1f, crashed ? "true" : "false", recovering ? "true" : "false");
            bool first = true;
            foreach (var tr in s.perception.tracks)
            {
                if (!tr.seen || tr.kind == Kind.Light) continue;
                var size = Size(tr.kind);
                var c = World.ToUnity(tr.x, 0f, tr.z);
                var rot = World.Yaw(tr.heading);
                float x0 = 1f, y0 = 1f, x1 = 0f, y1 = 0f; bool behind = false;
                for (int k = 0; k < 8; k++)
                {
                    var corner = c + rot * new Vector3(((k & 1) == 0 ? -0.5f : 0.5f) * size.y, (k & 2) == 0 ? 0f : size.z, ((k & 4) == 0 ? -0.5f : 0.5f) * size.x);
                    var vp = cam.WorldToViewportPoint(corner);
                    if (vp.z < 0.3f) { behind = true; break; }
                    x0 = Mathf.Min(x0, vp.x); x1 = Mathf.Max(x1, vp.x); y0 = Mathf.Min(y0, vp.y); y1 = Mathf.Max(y1, vp.y);
                }
                if (behind) continue;
                x0 = Mathf.Clamp01(x0); x1 = Mathf.Clamp01(x1); y0 = Mathf.Clamp01(y0); y1 = Mathf.Clamp01(y1);
                if ((x1 - x0) * W < 3f || (y1 - y0) * H < 3f) continue; // off the picture, or a few pixels
                float dist = Vector2.Distance(new Vector2(tr.x, tr.z), new Vector2(s.ego.x, s.ego.z));
                if (!first) sb.Append(',');
                first = false;
                // Box in pixels from the top left, as image tools count.
                sb.AppendFormat(inv, "{{\"kind\":\"{0}\",\"box\":[{1:0},{2:0},{3:0},{4:0}],\"dist\":{5:0.0},\"v\":{6:0.0}}}",
                    tr.kind, x0 * W, (1f - y1) * H, x1 * W, (1f - y0) * H, dist, tr.v);
            }
            sb.Append("]}");
            return sb.ToString();
        }
    }
}
