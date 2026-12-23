// How good is the trained model? It drives the car in cities it never saw, the autopilot beside it as safety
// driver, and the kilometres it manages between takeovers are counted, by weather, with the reason for each
// takeover. First it is checked that the simulator's reader gives the same numbers as the trained model.
//
//   Unity.exe -batchmode -quit -projectPath D:\OctoCode\unity -executeMethod OctoDrive.EditorTools.ModelEval.Run
//     [-seeds 301,302,303] [-minutes 3] [-check D:\OctoCode\train\out-unity\driver_unity_check.bin] [-report file.txt]
//     [-record D:\OctoCode\data\unity]   also saves what the model saw with what the autopilot would have done
//                                          there: the pictures a next round of training learns its mistakes from
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace OctoDrive.EditorTools
{
    public static class ModelEval
    {
        static string Arg(string name, string fallback)
        {
            var a = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(a, name);
            return i >= 0 && i + 1 < a.Length ? a[i + 1] : fallback;
        }

        public static void Run()
        {
            var inv = CultureInfo.InvariantCulture;
            AssetDatabase.Refresh();
            int[] seeds = Arg("-seeds", "301,302,303").Split(',').Select(int.Parse).ToArray();
            float minutes = float.Parse(Arg("-minutes", "3"), inv);
            var report = new StringBuilder();
            void Say(string line) { report.AppendLine(line); Debug.Log("OctoDrive model: " + line); }

            var driver = ModelDriver.Load();
            if (driver == null) { Say("no model: put driver_unity.bytes in Assets/OctoDrive/Resources"); Finish(report); return; }
            string check = Arg("-check", Path.GetFullPath("../train/out-unity/driver_unity_check.bin"));
            if (File.Exists(check)) Say($"reader check: largest difference from the trained model {driver.net.Check(File.ReadAllBytes(check)):0.000000}");

            EditorSceneManager.OpenScene(Setup.ScenePath);
            DynamicGI.UpdateEnvironment();
            var sim = Object.FindAnyObjectByType<OctoDriveSim>();
            var moods = new[] { Mood.Day, Mood.Night, Mood.Rain };
            string record = Arg("-record", "");
            StreamWriter labels = null; int frame = 0;
            if (record != "")
            {
                record = Path.Combine(record, DateTime.Now.ToString("yyyyMMdd-HHmm") + "-model");
                Directory.CreateDirectory(Path.Combine(record, "images"));
                labels = new StreamWriter(Path.Combine(record, "labels.jsonl"), false, new UTF8Encoding(false));
            }
            float km = 0f, time = 0f, guard = 0f; int takes = 0, crashes = 0;
            var whyAll = new Dictionary<string, int>();
            for (int e = 0; e < seeds.Length; e++)
            {
                var mood = moods[e % moods.Length];
                sim.Init((uint)seeds[e]);
                // (The city before this one is still in memory until asked for: 18 cities ran the machine out of it.)
                UnityEditor.EditorUtility.UnloadUnusedAssetsImmediate(); GC.Collect();
                sim.mood = mood; sim.Sync(true);
                var s = sim.sim;
                s.autoDest = true;
                sim.Advance(5f);
                s.modelDrives = true;
                int crash0 = s.crashes, seen = 0; float msSum = 0f, steerSum = 0f, accelSum = 0f; int looks = 0;
                var why = new Dictionary<string, int>();
                for (float t = 0f; t < minutes * 60f; t += ModelDriver.EVERY)
                {
                    var cam = sim.mainCamera;
                    ModelDriver.PlaceCamera(s, cam);
                    sim.NearDetail(cam.transform.position);
                    sim.weather.Follow(cam.transform.position, sim.egoCar.transform.position, 0f, true);
                    driver.RunNow(s, cam);
                    if (labels != null && t > 0f && !s.expertCommand.reverse)
                    {
                        // (The labels are of the step just driven: the autopilot's command for the place this picture shows.)
                        frame++;
                        File.WriteAllBytes(Path.Combine(record, "images", frame.ToString("000000") + ".jpg"), driver.Picture.EncodeToJPG(90));
                        cam.fieldOfView = ModelDriver.FOV; cam.aspect = (float)ModelDriver.W / ModelDriver.H;
                        labels.WriteLine(DataRecorder.Label(sim, cam, frame, seeds[e], mood, false, s.guardT > 0f, true));
                        cam.ResetAspect();
                    }
                    msSum += driver.lastMs; looks++;
                    steerSum += Mathf.Abs(s.modelCommand.steer - s.expertCommand.steer); accelSum += Mathf.Abs(s.modelCommand.accel - s.expertCommand.accel);
                    sim.Advance(ModelDriver.EVERY);
                    if (s.takeovers > seen)
                    {
                        seen = s.takeovers;
                        why[s.guardWhy] = why.TryGetValue(s.guardWhy, out int c) ? c + 1 : 1;
                        whyAll[s.guardWhy] = whyAll.TryGetValue(s.guardWhy, out int c2) ? c2 + 1 : 1;
                    }
                }
                string reasons = string.Join(", ", why.OrderByDescending(p => p.Value).Select(p => $"{p.Key} {p.Value}"));
                Say(string.Format(inv, "seed {0} {1}: model drove {2:0.00} km ({3:0}% of the time), {4} takeovers ({5}), crashes {6}; apart from the autopilot: steering {7:0.000} rad, acceleration {8:0.00} m/s2; {9:0} ms a look",
                    seeds[e], mood, s.modelKm, 100f * s.modelTime / Mathf.Max(1f, s.modelTime + s.guardTime), s.takeovers, reasons, s.crashes - crash0, steerSum / looks, accelSum / looks, msSum / looks));
                km += s.modelKm; time += s.modelTime; guard += s.guardTime; takes += s.takeovers; crashes += s.crashes - crash0;
                s.modelDrives = false;
            }
            Say(string.Format(inv, "ALL: {0:0.00} km by the model, {1} takeovers = {2:0} m a takeover; the model had the wheel {3:0}% of the time; crashes {4}; reasons: {5}",
                km, takes, takes > 0 ? km * 1000f / takes : km * 1000f, 100f * time / Mathf.Max(1f, time + guard), crashes,
                string.Join(", ", whyAll.OrderByDescending(p => p.Value).Select(p => $"{p.Key} {p.Value}"))));
            if (labels != null) { labels.Dispose(); Say($"{frame} pictures with the autopilot's answers in {record}"); }
            Finish(report);
        }

        static void Finish(StringBuilder report)
        {
            string path = Arg("-report", "");
            if (path != "") File.WriteAllText(path, report.ToString());
        }
    }
}
