// How good is the trained model? It drives the car in cities it never saw, the autopilot beside it as safety
// driver, and the kilometres it manages between takeovers are counted, by weather, with the reason for each
// takeover. First it is checked that the simulator's reader gives the same numbers as the trained model.
//
//   Unity.exe -batchmode -quit -projectPath D:\OctoCode\unity -executeMethod OctoDrive.EditorTools.ModelEval.Run
//     [-seeds 301,302,303] [-minutes 3] [-check D:\OctoCode\train\out-unity\driver_unity_check.bin] [-report file.txt]
//     [-baseline 1]   no model at all: the wheel straight and no pedal, the number any model has to beat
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

            bool baseline = Arg("-baseline", "0") == "1";
            var driver = baseline ? null : ModelDriver.Load();
            if (!baseline && driver == null) { Say("no model: put driver_unity.bytes in Assets/OctoDrive/Resources"); Finish(report); return; }
            string check = Arg("-check", Path.GetFullPath("../train/out-unity/driver_unity_check.bin"));
            if (!baseline && File.Exists(check)) Say($"reader check: largest difference from the trained model {driver.net.Check(File.ReadAllBytes(check)):0.000000}");
            if (baseline) Say("baseline: no model, the wheel straight and no pedal");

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
            float km = 0f, time = 0f, guard = 0f, own = 0f, expertKm = 0f; int takes = 0, crashes = 0, silent = 0;
            // What it was asked to do, each time, and whether it got through that without a takeover: metres a
            // takeover is mostly straight road.
            string[] asked = { "turn left", "straight on", "turn right", "lane to the left", "lane to the right" };
            var evN = new int[ModelDriver.COMMANDS]; var evGood = new int[ModelDriver.COMMANDS];
            var whyAll = new Dictionary<string, int>();
            for (int e = 0; e < seeds.Length; e++)
            {
                var mood = moods[e % moods.Length];
                sim.Init((uint)seeds[e]);
                // (The city before this one is still in memory until asked for: 18 cities ran the machine out of it.)
                UnityEditor.EditorUtility.UnloadUnusedAssetsImmediate(); GC.Collect();
                sim.mood = mood; sim.Sync(true);
                var s = sim.sim;
                // (Every other drive turns at random, three junctions in ten each way, as the recordings do: to a
                // destination it is a turn in three minutes, and the test measured straight road.)
                s.autoDest = e % 2 == 0;
                if (!s.autoDest) s.ClearDestination();
                sim.Advance(5f);
                s.modelDrives = true;
                int evCmd = ModelDriver.STRAIGHT; bool evOk = true;
                int crash0 = s.crashes, seen = 0; float msSum = 0f, steerSum = 0f, accelSum = 0f, driven = 0f; int looks = 0;
                var why = new Dictionary<string, int>();
                for (float t = 0f; t < minutes * 60f; t += ModelDriver.EVERY)
                {
                    var cam = sim.mainCamera;
                    ModelDriver.PlaceCamera(s, cam);
                    sim.NearDetail(cam.transform.position);
                    sim.weather.Follow(cam.transform.position, sim.egoCar.transform.position, 0f, true);
                    if (baseline) { s.modelCommand = default; s.modelStamp = s.time; }
                    else driver.RunNow(s, cam);
                    if (labels != null && !baseline && t > 0f && !s.expertCommand.reverse)
                    {
                        // (The labels are of the step just driven: the autopilot's command for the place this picture shows.)
                        frame++;
                        File.WriteAllBytes(Path.Combine(record, "images", frame.ToString("000000") + ".jpg"), driver.Picture.EncodeToJPG(90));
                        cam.fieldOfView = ModelDriver.FOV; cam.aspect = (float)ModelDriver.W / ModelDriver.H;
                        labels.WriteLine(DataRecorder.Label(sim, cam, frame, seeds[e], mood, false, s.guardT > 0f, true));
                        cam.ResetAspect();
                    }
                    msSum += baseline ? 0f : driver.lastMs; looks++; driven += Mathf.Abs(s.ego.v) * ModelDriver.EVERY / 1000f;
                    steerSum += Mathf.Abs(s.modelCommand.steer - s.expertCommand.steer); accelSum += Mathf.Abs(s.modelCommand.accel - s.expertCommand.accel);
                    int cmd = ModelDriver.Command(s);
                    if (cmd != evCmd)
                    {
                        if (evCmd != ModelDriver.STRAIGHT) { evN[evCmd]++; if (evOk) evGood[evCmd]++; }
                        evCmd = cmd; evOk = true;
                    }
                    sim.Advance(ModelDriver.EVERY);
                    if (s.takeovers > seen)
                    {
                        seen = s.takeovers; evOk = false;
                        why[s.guardWhy] = why.TryGetValue(s.guardWhy, out int c) ? c + 1 : 1;
                        whyAll[s.guardWhy] = whyAll.TryGetValue(s.guardWhy, out int c2) ? c2 + 1 : 1;
                    }
                }
                string reasons = string.Join(", ", why.OrderByDescending(p => p.Value).Select(p => $"{p.Key} {p.Value}"));
                own += s.ownTime; expertKm += driven - s.modelKm;
                Say(string.Format(inv, "seed {0} {1}: model drove {2:0.00} km ({3:0}% of the time), {4} takeovers ({5}), crashes {6}; apart from the autopilot: steering {7:0.000} rad, acceleration {8:0.00} m/s2; {9:0} ms a look",
                    seeds[e], mood, s.modelKm, 100f * s.modelTime / Mathf.Max(1f, s.modelTime + s.guardTime), s.takeovers, reasons, s.crashes - crash0, steerSum / looks, accelSum / looks, msSum / looks));
                km += s.modelKm; time += s.modelTime; guard += s.guardTime; takes += s.takeovers; crashes += s.crashes - crash0; silent += s.noAnswers;
                s.modelDrives = false;
            }
            Say(string.Format(inv, "ALL: {0:0.00} km by the model, {1} takeovers = {2:0} m a takeover; the model had the wheel {3:0}% of the time; crashes {4}; reasons: {5}",
                km, takes, takes > 0 ? km * 1000f / takes : km * 1000f, 100f * time / Mathf.Max(1f, time + guard), crashes,
                string.Join(", ", whyAll.OrderByDescending(p => p.Value).Select(p => $"{p.Key} {p.Value}"))));
            // (Sirens, DUR and YOL VER signs and the roundabout are the autopilot's: not the model's time, not its faults.)
            Say(string.Format(inv, "the autopilot's own parts (siren, DUR, YOL VER, roundabout): {0:0} s of {1:0} s; mean speed with the model at the wheel {2:0} km/h",
                own, time + guard + own, time > 0f ? km / time * 3600f : 0f));
            Say("done without a takeover: " + string.Join(", ", Enumerable.Range(0, ModelDriver.COMMANDS).Where(c => c != ModelDriver.STRAIGHT).Select(c => $"{asked[c]} {evGood[c]}/{evN[c]}"))
                + $"; takeovers for no answer from the model: {silent} (should be none)");
            if (labels != null) { labels.Dispose(); Say($"{frame} pictures with the autopilot's answers in {record}"); }
            Finish(report);
        }

        /// <summary>The driving exam, taken by the trained model with the autopilot as safety driver (or, with
        /// `-driver autopilot`, by the autopilot alone): the same fifteen stations and the same marking as in Play.
        ///   -executeMethod OctoDrive.EditorTools.ModelEval.Exam [-forms 2] [-first 0] [-driver model|alone|none|autopilot] [-report file.txt]
        /// `alone`: the model with no safety driver at all, as the exam is meant to be taken. `none`: no model, the
        /// wheel straight and no pedal, with the safety driver: what the exam gives for nothing.</summary>
        public static void Exam()
        {
            var inv = CultureInfo.InvariantCulture;
            AssetDatabase.Refresh();
            int forms = int.Parse(Arg("-forms", "1")), first = int.Parse(Arg("-first", "0"));
            bool byModel = Arg("-driver", "model") != "autopilot", alone = Arg("-driver", "model") == "alone", none = Arg("-driver", "model") == "none";
            string who = !byModel ? "the autopilot" : none ? "no model (wheel straight, no pedal) with the safety driver" : alone ? "the trained model, alone" : "the trained model with its safety driver";
            var report = new StringBuilder();
            void Say(string line) { report.AppendLine(line); Debug.Log("OctoDrive exam: " + line); }

            var driver = byModel && !none ? ModelDriver.Load() : null;
            if (byModel && !none && driver == null) { Say("no model: put driver_unity.bytes in Assets/OctoDrive/Resources"); Finish(report); return; }
            EditorSceneManager.OpenScene(Setup.ScenePath);
            DynamicGI.UpdateEnvironment();
            var sim = Object.FindAnyObjectByType<OctoDriveSim>();
            sim.Init(); // the city, for the stations' simulations to be made on
            float sum = 0f, taught = 0f; int passed = 0;
            for (int form = first; form < first + forms; form++)
            {
                var exam = new OctoDrive.Exam();
                for (int st = 0; st < OctoDrive.Exam.STATIONS; st++)
                {
                    Simulation s = null; uint seed = OctoDrive.Exam.Seed(st, form);
                    for (uint tries = 0; tries < 40 && s == null; tries++)
                    {
                        var made = sim.MakeSim(seed + tries);
                        if (exam.Begin(made, st)) { s = made; seed += tries; }
                    }
                    if (s == null) { Say($"station {st + 1}: no city for it"); continue; }
                    sim.mood = exam.night ? Mood.Night : exam.rain ? Mood.Rain : Mood.Day;
                    sim.Init(seed, s);
                    UnityEditor.EditorUtility.UnloadUnusedAssetsImmediate(); GC.Collect();
                    sim.Sync(true);
                    s.modelDrives = byModel; s.modelAlone = alone;
                    exam.results[st].driver = who;
                    // (At most four minutes a station, whatever the exam's own clock says.)
                    for (float t = 0f; t < 240f && !exam.Over; t += ModelDriver.EVERY)
                    {
                        if (none) { s.modelCommand = default; s.modelStamp = s.time; }
                        else if (byModel)
                        {
                            var cam = sim.mainCamera;
                            ModelDriver.PlaceCamera(s, cam);
                            sim.NearDetail(cam.transform.position);
                            sim.weather.Follow(cam.transform.position, sim.egoCar.transform.position, 0f, true);
                            driver.RunNow(s, cam);
                        }
                        sim.Advance(ModelDriver.EVERY);
                    }
                    if (!exam.Over) exam.Stop(); // (four minutes up: not finished)
                    s.modelDrives = false;
                }
                exam.End();
                Say(exam.Report(who + ", form " + form).TrimEnd());
                sum += exam.Total; taught += exam.TotalTaught; if (exam.Passed) passed++;
            }
            Say(string.Format(inv, "EXAM, {0}: {1} forms, passed {2}, mean {3:0.0} / 100{4}", who, forms, passed, sum / Mathf.Max(1, forms),
                byModel ? string.Format(inv, "; on the stations a model is taught: {0:0.0} / 100", taught / Mathf.Max(1, forms)) : ""));
            Finish(report);
        }

        static void Finish(StringBuilder report)
        {
            string path = Arg("-report", "");
            if (path != "") File.WriteAllText(path, report.ToString());
        }
    }
}
