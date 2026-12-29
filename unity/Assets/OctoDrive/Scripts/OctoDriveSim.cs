// Runs the simulation and keeps the 3D scene in step with it: the city, the traffic, the
// self-driving car, the chase camera and the car's display.
using System.Collections.Generic;
using UnityEngine;

namespace OctoDrive
{
    [ExecuteAlways]
    public class OctoDriveSim : MonoBehaviour
    {
        public enum CameraMode { Chase, Low, Orbit, Top }

        [Header("Camera")]
        public Camera mainCamera;
        public CameraMode cameraMode = CameraMode.Chase;
        [Header("Time")]
        [Range(0f, 4f)] public float timeScale = 1f;
        public Mood mood = Mood.Day;
        public UnityEngine.Light sun;
        [Header("Asset Store models (filled by OctoDrive > Set up project)")]
        public GameObject[] buildingPrefabs = new GameObject[0];
        public GameObject[] treePrefabs = new GameObject[0];
        public Material daySky, rainSky;
        [Tooltip("Detailed model for the car you drive; the procedural car is used when empty.")]
        public GameObject egoModel;
        public float egoModelScale = 1.574f;

        public Simulation sim;
        public CityBuilder city;
        public CarDisplay display;
        public Weather weather;
        public Pedestrians people;
        public Animals animals;
        GameObject world;
        public GameObject egoCar;
        public readonly List<GameObject> npcCars = new List<GameObject>();
        readonly List<List<Renderer>> npcBrakes = new List<List<Renderer>>();
        List<Renderer> egoBrakes;
        float accumulator;
        public float orbit;
        Vector3 camVel;

        const float DT = 1f / 60f;

        void OnEnable()
        {
            if (Application.isPlaying) Init((uint)System.Environment.TickCount | 1u);
        }

        void OnDisable()
        {
            if (!Application.isPlaying) Clear();
        }

        /// <summary>Builds everything. Safe to call again; the editor tools use it outside play mode. Seed 0 is the
        /// usual city day the captures and tests know; Play passes a new seed each time.</summary>
        public void Init(uint seed = 0, Simulation ready = null)
        {
            Clear();
            world = new GameObject("OctoDrive World") { hideFlags = Application.isPlaying ? HideFlags.None : HideFlags.DontSave };
            world.transform.SetParent(transform, false);
            city = new CityBuilder { buildingPrefabs = buildingPrefabs, treePrefabs = treePrefabs, detailModel = egoModel, detailScale = egoModelScale };
            city.Build(world.transform);
            // (`ready`: a simulation already made on this city and set up, as the driving exam does for a station.)
            sim = ready ?? MakeSim(seed);
            people = new Pedestrians(world.transform, sim.people);
            animals = new Animals(world.transform, sim.people);

            var egoPaint = new Color(0.56f, 0.58f, 0.61f); // iridium silver metallic: darker and cooler than the white cars
            egoCar = egoModel != null ? CarModel.FromModel(egoModel, egoModelScale, egoPaint, out egoBrakes)
                                      : Look.Car("Ego", egoPaint, false, out egoBrakes);
            if (egoModel != null) { sim.egoHalfL = 2.47f; sim.egoHalfW = 0.95f; }
            egoCar.transform.SetParent(world.transform, false);
            string[] plates = { "34 ODK 27", "06 KR 518", "35 AB 1330", "16 EH 806", "34 RT 462" };
            foreach (var n in sim.traffic.npcs)
            {
                int i = npcCars.Count;
                if (n.Ems)
                {
                    npcCars.Add(Emergency.Build(world.transform, n.ev)); npcBrakes.Add(new List<Renderer>());
                    continue;
                }
                if (n.Bike || n.Moto || n.Bus)
                {
                    var bike = n.Bus ? Buses.Build(world.transform, i) : n.Moto ? Cyclists.BuildMoto(world.transform, i) : Cyclists.Build(world.transform, i);
                    npcCars.Add(bike); npcBrakes.Add(new List<Renderer>());
                    continue;
                }
                var car = Look.Car("Car", Look.Paints[n.paint], false, out var brakes);
                car.transform.SetParent(world.transform, false);
                // The parked cars' two silhouettes (saloon, hatchback), so the traffic is not a row of clones.
                CarModel.Shape(car, i % 5 < 3 ? 0 : 1);
                if (Look.Taxi(Look.Paints[n.paint])) { Look.TaxiSign(car, out var lit); city.modelGlow.Add(lit); }
                npcCars.Add(car);
                npcBrakes.Add(brakes);
            }
            hazards = new Hazards(world.transform, sim.traffic.blockers);
            foreach (var st in sim.traffic.busStops)
            {
                var r = new Route { axis = st.axis, road = st.road, dir = st.dir, lane = 1 };
                var p = r.Point(st.s);
                Buses.Stop(world.transform).transform.SetPositionAndRotation(World.ToUnity(p.x, 0f, p.y), World.Yaw(r.Heading()));
            }
            // The detailed model for the cars nearest the camera only, a few copies moved from car to car: the
            // procedural body looked a toy up close (round 41), and a copy for every car ran the graphics memory out.
            nearCars.Clear(); nearHeld.Clear();
            if (egoModel != null)
                for (int k = 0; k < NEAR_CARS; k++)
                {
                    var near = CarModel.FromModel(egoModel, egoModelScale, Look.Paints[0], out var nearBrakes, "Car", plates[k % plates.Length]);
                    near.transform.SetParent(world.transform, false);
                    near.SetActive(false);
                    var paint = near.transform.Find("Shadow caster").GetComponent<Renderer>().sharedMaterial;
                    var taxi = Look.TaxiSign(near, out _); taxi.SetActive(false);
                    nearCars.Add(new NearCar { car = near, brakes = nearBrakes, paint = paint, wheels = near.GetComponent<WheelRig>(), npc = -1, taxi = taxi });
                }
            Debug.Log($"OctoDrive: {npcCars.Count} traffic cars, the {nearCars.Count} nearest the camera the detailed model");

            weather = new Weather(world.transform, city.streetLamps, egoCar, daySky, rainSky);
            var volume = FindAnyObjectByType<UnityEngine.Rendering.Volume>();
            if (volume != null && volume.sharedProfile != null && volume.sharedProfile.TryGet(out UnityEngine.Rendering.Universal.ColorAdjustments grade)) weather.Grade = grade;
            weather.AddGlow(city.modelGlow);
            weather.trafficCars = sim.traffic.npcs.FindAll(n => n.kind == Npc.CAR || n.Bus || n.Ems); // buses light the road too
            sim.perception.isTaxi = n => Look.Taxi(Look.Paints[n.paint]);
            display = new CarDisplay();
            display.Build(world.transform, sim);
            if (mainCamera == null) mainCamera = Camera.main;
            Sync(true);
        }

        /// <summary>The simulation on the built city. Each Play a new city day: other traffic, other people, other
        /// turns and another start. Seed 0, for the editor tools, is the usual day, so captures and tests stay
        /// comparable.</summary>
        public Simulation MakeSim(uint seed)
        {
            var s = seed == 0 ? new Simulation() : new Simulation(seed * 747796405u + 2891336453u | 1u, seed * 2654435761u | 1u);
            s.obstacles.AddRange(city.obstacles);
            s.people = new Walkers(s.obstacles, city.keepOff, seed);
            s.traffic.people = s.people; s.people.AddBusRiders(s.traffic.busStops);
            s.people.clearToCross = s.ClearToCross; s.people.carAt = s.CarAt;
            if (egoModel != null) { s.egoHalfL = 2.47f; s.egoHalfW = 0.95f; }
            if (seed != 0) s.StartSomewhere();
            return s;
        }

        void Clear()
        {
            CarModel.ForgetPlates();
            if (world != null) DestroyImmediate(world);
            npcCars.Clear(); npcBrakes.Clear(); nearCars.Clear(); nearHeld.Clear();
            if (display != null) display.Release();
            if (weather != null) weather.Release();
            weather = null;
            display = null; sim = null;
        }

        void Update()
        {
            if (!Application.isPlaying || sim == null) return;
            if (Input.GetKeyDown(KeyCode.C)) cameraMode = (CameraMode)(((int)cameraMode + 1) % 4);
            // (Not in an exam station: the weather is the station's, and the car stays where the station put it.)
            bool inStation = exam != null && !exam.Over;
            if (Input.GetKeyDown(KeyCode.N) && !inStation) mood = (Mood)(((int)mood + 1) % 4);
            if (Input.GetKeyDown(KeyCode.R) && !inStation) sim.Respawn();
            if (Input.GetKeyDown(KeyCode.M)) sim.manual = !sim.manual;
            if (Input.GetKeyDown(KeyCode.G)) mapOpen = !mapOpen;
            if (Input.GetKeyDown(KeyCode.I)) NextAiMode();
            if (Input.GetKeyDown(KeyCode.X)) ToggleExam();
            ReadDriver();
            accumulator += Time.deltaTime * timeScale;
            int steps = 0;
            // (The numbers model answers inside the loop, by the simulation's own clock: asked once a frame, twenty answers a second became
            // fifteen at 30 frames a second, and never more than the frames there were.)
            bool numbers = aiMode != ModelDriver.Mode.Off && !sim.manual && model == null && planner != null;
            while (accumulator >= DT && steps < 12)
            {
                sim.Step(DT); accumulator -= DT; steps++;
                // (Twenty answers a second, five at walking pace, and at once when its turn begins or in a new simulation.)
                if (numbers && planner.Due(sim)) { sim.modelCommand = planner.Drive(sim); sim.modelStamp = sim.time; }
            }
            if (steps == 12) accumulator = 0f;
            Sync(false, Time.deltaTime);
            if (aiMode != ModelDriver.Mode.Off && !sim.manual && model != null) model.Tick(sim, mainCamera);
            Sounds();
            ExamTick();
        }

        // ---- The driving exam (X): fifteen stations, whoever has the wheel marked as an examiner would. ----

        /// <summary>The exam being taken, and the last one finished (its report card is on screen).</summary>
        public Exam exam, examDone;
        int examForm; float examOverAt = -1f; bool stationHand; Mood moodBefore; string examWho = "";

        string DriverNow => sim.manual ? "you" : aiMode == ModelDriver.Mode.Drives && HasModel ? "the trained model" : "the autopilot";

        /// <summary>X: starts the exam; in one, ends it there; with a report card up, closes it.</summary>
        public void ToggleExam()
        {
            if (examDone != null) { examDone = null; return; }
            if (exam != null) { EndExam(); return; }
            exam = new Exam(); examForm = (int)((uint)System.Environment.TickCount % 30u); moodBefore = mood;
            BeginStation(0);
        }

        /// <summary>A fresh city for the station, set up for it (the next seed up when one has not got what it
        /// needs: a clear street, a bus stop), and everything on screen built anew on it.</summary>
        void BeginStation(int st)
        {
            bool hand = sim.manual;
            for (; st < Exam.STATIONS; st++)
            {
                uint seed = Exam.Seed(st, examForm);
                for (uint tries = 0; tries < 40; tries++)
                {
                    var s = MakeSim(seed + tries);
                    s.modelStops = s.modelSigns = s.modelRound = model == null && planner != null; // (before the station begins: it asks who is given the word)
                    if (!exam.Begin(s, st)) continue;
                    mood = exam.night ? Mood.Night : exam.rain ? Mood.Rain : Mood.Day;
                    Init(seed + tries, s);
                    sim.manual = hand; sim.manualCommand = default; steerInput = 0f;
                    sim.modelDrives = aiMode == ModelDriver.Mode.Drives && HasModel && !hand;
                    sim.modelStops = sim.modelSigns = sim.modelRound = model == null && planner != null; // the planner model is given the word to stop and shown the sign lines; the camera model is not
                    examOverAt = -1f; accumulator = 0f; stationHand = hand;
                    exam.results[st].driver = DriverNow;
                    heardCrashes = sim.crashes; heardBump = sim.lastBump; // (not the new city's first step as a kerb struck)
                    Resources.UnloadUnusedAssets(); // (the city before this one)
                    return;
                }
            }
            EndExam();
        }

        void ExamTick()
        {
            if (exam == null) return;
            // The wheel changing hands in a station (a driving key takes it from the autopilot, M gives it back): in
            // its first three seconds the station starts again for the one who has it now; later it ends there
            // with no points. (One arrow key made the whole card "you"; M at the hard moment was free help.)
            if (!exam.Over && sim.manual != stationHand)
            {
                if (exam.Seconds < 3f) { BeginStation(exam.station); return; }
                exam.Void("the wheel changed hands in the middle of the station");
            }
            if (!exam.Over) return;
            // The station's result stays up three seconds, then the next.
            if (examOverAt < 0f) examOverAt = Time.unscaledTime;
            if (Time.unscaledTime - examOverAt < 3f) return;
            if (exam.station + 1 < Exam.STATIONS) BeginStation(exam.station + 1); else EndExam();
        }

        void EndExam()
        {
            if (exam == null) return;
            exam.Stop();
            examWho = "";
            foreach (var r in exam.results) if (r != null) examWho = examWho == "" || examWho == r.driver ? r.driver : "more than one driver";
            if (examWho == "") examWho = DriverNow;
            Debug.Log("OctoDrive: " + exam.Report(examWho));
            examDone = exam; exam = null; mood = moodBefore; examOverAt = -1f;
        }

        static void Shade(Rect r, float alpha)
        {
            var old = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, alpha);
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = old;
        }

        void ExamGui(GUIStyle style)
        {
            if (exam == null && examDone == null) return;
            var amber = new Color(1f, 0.75f, 0.2f); var red = new Color(1f, 0.35f, 0.3f); var green = new Color(0.45f, 0.95f, 0.5f);
            var head = new GUIStyle(style) { fontSize = 20, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            var mid = new GUIStyle(style) { fontSize = 16, alignment = TextAnchor.MiddleCenter };
            float w = Mathf.Min(780f, Screen.width - 40f), x = (Screen.width - w) / 2f;
            if (exam != null && exam.station >= 0)
            {
                int st = exam.station; var res = exam.results[st];
                Exam.Fault last = null;
                foreach (var f in exam.faults) if (f.station == st) last = f;
                bool show = last != null && (exam.Over || exam.Seconds - last.t < 5f);
                Shade(new Rect(x, 44f, w, show ? 112f : 86f), 0.55f);
                GUI.Label(new Rect(x, 48f, w, 28f), $"DRIVING EXAM  ·  {st + 1} of {Exam.STATIONS}  ·  {Exam.Names[st]}", head);
                GUI.Label(new Rect(x, 76f, w, 24f), Exam.Tasks[st], mid);
                // What the examiner says just now, large in the middle of the screen (STOP!).
                if (exam.say != null && !exam.Over)
                {
                    var shout = new GUIStyle(style) { fontSize = 64, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
                    shout.normal.textColor = exam.say == "STOP!" ? red : green;
                    GUI.Label(new Rect(0f, Screen.height * 0.28f, Screen.width, 90f), exam.say, shout);
                }
                string line = exam.Over ? (res != null && res.grave ? "0 / 10: this fails the exam" : $"{(res != null ? res.points : 0f):0.#} / 10")
                                        : $"{exam.Points:0.#} points  ·  {exam.Seconds:0} s  ·  X ends the exam";
                mid.normal.textColor = exam.Over ? (res != null && res.grave ? red : green) : Color.white;
                GUI.Label(new Rect(x, 100f, w, 24f), line, mid);
                if (show)
                {
                    mid.normal.textColor = last.grave ? red : amber;
                    GUI.Label(new Rect(x, 126f, w, 24f), (last.grave ? "FAILS THE EXAM: " : $"-{last.points:0.#}: ") + last.what, mid);
                }
                return;
            }
            if (examDone == null) return;
            // The report card.
            var d = examDone;
            int lines = 0;
            // (At most two faults shown under a station, the worst first, and how many more: a bad drive's card ran off the screen.)
            const int SHOWN = 2;
            for (int i = 0; i < Exam.STATIONS; i++) { int n = 0; foreach (var f in d.faults) if (f.station == i) n++; lines += 1 + Mathf.Min(n, SHOWN); }
            float h = 58f + lines * 21f + 64f, y = Mathf.Max(40f, (Screen.height - h) / 2f);
            Shade(new Rect(x, y, w, h), 0.72f);
            GUI.Label(new Rect(x, y + 8f, w, 30f), $"DRIVING EXAM  ·  {examWho}", head);
            float row = y + 48f;
            var small = new GUIStyle(style) { fontSize = 13 };
            var right = new GUIStyle(style) { alignment = TextAnchor.MiddleRight };
            for (int i = 0; i < Exam.STATIONS; i++)
            {
                var r = d.results[i];
                style.normal.textColor = right.normal.textColor = r == null ? Color.gray : r.grave ? red : Color.white;
                GUI.Label(new Rect(x + 24f, row, w - 200f, 21f), $"{i + 1}.  {Exam.Names[i]}", style);
                GUI.Label(new Rect(x + w - 304f, row, 280f, 21f), r == null ? "not driven" : (examWho == "more than one driver" ? r.driver + ":  " : "") + (r.grave ? "FAILED HERE" : $"{r.points:0.#} / 10{(r.finished ? "" : "  (not finished)")}{(r.untaught ? "  (not taught yet)" : "")}"), right);
                row += 21f;
                var mine = d.faults.FindAll(f => f.station == i);
                mine.Sort((a, b) => a.grave != b.grave ? (a.grave ? -1 : 1) : b.points.CompareTo(a.points));
                for (int q = 0; q < mine.Count && q < SHOWN; q++)
                {
                    var f = mine[q];
                    small.normal.textColor = f.grave ? red : amber;
                    string more = q == SHOWN - 1 && mine.Count > SHOWN ? $"   (+{mine.Count - SHOWN} more)" : "";
                    GUI.Label(new Rect(x + 52f, row, w - 76f, 21f), (f.grave ? "fails the exam: " : $"-{f.points:0.#}: ") + f.what + more, small);
                    row += 21f;
                }
            }
            style.normal.textColor = Color.white;
            head.fontSize = 24;
            head.normal.textColor = d.Passed ? green : red;
            if (d.Verdict.Length > 40) head.fontSize = 15;
            GUI.Label(new Rect(x, row + 8f, w, 32f), $"{d.Total:0} / 100  ·  {d.Verdict}", head);
            mid.normal.textColor = Color.gray;
            GUI.Label(new Rect(x, row + 38f, w, 22f), "X closes this", mid);
        }

        /// <summary>The trained model (Resources/driver_unity.bytes), if there is one, and what it is doing: nothing,
        /// watching (its answers compared with the autopilot's), or driving with the autopilot as safety driver.</summary>
        public ModelDriver model;
        public ModelDriver.Mode aiMode;
        /// <summary>With no camera model: the model that drives from what the car perceives as numbers
        /// (Resources/planner.bytes, taught without Unity by tools/headless/plan_loop.sh), if there is one.</summary>
        public PlannerNet planner;
        bool HasModel => model != null || planner != null;
        bool modelLooked;

        public void NextAiMode()
        {
            if (!modelLooked)
            {
                modelLooked = true; model = ModelDriver.Load();
                if (model == null) { var asset = Resources.Load<TextAsset>("planner"); if (asset != null) planner = PlannerNet.Load(asset.bytes); }
            }
            if (!HasModel) { aiMode = ModelDriver.Mode.Off; aiNote = Time.time; return; }
            aiMode = (ModelDriver.Mode)(((int)aiMode + 1) % 3);
            sim.modelDrives = aiMode == ModelDriver.Mode.Drives;
            sim.modelStops = sim.modelSigns = sim.modelRound = model == null && planner != null;
            if (sim.modelDrives) { sim.manual = false; sim.takeovers = 0; sim.modelKm = sim.modelTime = sim.guardTime = 0f; }
        }
        float aiNote = -99f;

        string AiLine()
        {
            if (!HasModel) return Time.time - aiNote < 6f ? "  ·  no trained model yet (tools/headless/plan_loop.sh or train/train_unity.py makes one)" : "";
            if (aiMode == ModelDriver.Mode.Off) return "";
            string sees = model != null ? $"sees light {DriverNet.Lights[model.last.light]}, {model.last.dist:0} m clear" : "drives from what the car perceives (no camera)";
            if (aiMode == ModelDriver.Mode.Shadow)
                return $"  ·  AI WATCHING: steering {sim.steerApart * Mathf.Rad2Deg:0.0}° and {sim.accelApart:0.0} m/s² from the autopilot  ·  {sees}";
            string perTake = sim.takeovers > 0 ? $"{sim.modelKm * 1000f / sim.takeovers:0} m a takeover" : "no takeover yet";
            // (A siren behind, a DUR sign, the roundabout: the autopilot's own parts, which the model is not asked to do yet.)
            string now = sim.guardT > 0f ? (Simulation.OwnPart(sim.guardWhy) ? $"AUTOPILOT'S PART ({sim.guardWhy})" : $"SAFETY DRIVER HAS IT ({sim.guardWhy})") : "AI DRIVING";
            return $"  ·  {now}: {sim.modelKm:0.00} km, {sim.takeovers} takeovers ({perTake})  ·  {sees}";
        }

        // Crash and kerb sounds, made in code: a low body thud with a metallic rattle, and a soft tyre knock. The
        // engine, tyres, wind, rain, indicator and horn come from CarSynth, fed the car's state every frame.
        AudioSource audioOut;
        AudioClip crashClip, kerbClip;
        int heardCrashes; float heardBump = -1f;
        CarAudio carAudio;
        bool muted;
        int indManual; bool indSteered;
        void Sounds()
        {
            if (carAudio == null)
            {
                var go = new GameObject("Car sounds");
                go.transform.SetParent(transform, false);
                carAudio = go.AddComponent<CarAudio>();
            }
            if (Input.GetKeyDown(KeyCode.V)) muted = !muted;
            var synth = carAudio.synth;
            var e = sim.ego;
            synth.speed = e.v; synth.accel = e.accel; synth.steer = e.steer;
            synth.rain = mood == Mood.Rain ? 1f : 0f;
            synth.indicator = Indicator();
            synth.horn = Input.GetKey(KeyCode.H);
            synth.volume = muted ? 0f : 0.8f;
            if (audioOut != null) audioOut.mute = muted;
            if (audioOut == null)
            {
                audioOut = gameObject.AddComponent<AudioSource>();
                audioOut.playOnAwake = false; audioOut.spatialBlend = 0f;
                crashClip = MakeHit("Crash", 0.9f, 55f, 0.75f, 2600f);
                kerbClip = MakeHit("Kerb", 0.22f, 80f, 0.08f, 0f);
                heardCrashes = sim.crashes; heardBump = sim.lastBump;
            }
            if (sim.crashes > heardCrashes)
            {
                heardCrashes = sim.crashes;
                audioOut.PlayOneShot(crashClip, Mathf.Clamp(0.35f + sim.lastCrashSpeed * 0.06f, 0.35f, 1f));
            }
            if (sim.lastBump != heardBump)
            {
                heardBump = sim.lastBump;
                audioOut.PlayOneShot(kerbClip, Mathf.Clamp(sim.lastBumpSpeed * 0.08f, 0.15f, 0.7f));
            }
        }

        static AudioClip MakeHit(string name, float seconds, float thudHz, float rattle, float rattleHz)
        {
            const int RATE = 44100;
            int n = (int)(seconds * RATE);
            var data = new float[n];
            var rnd = new System.Random(7);
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)RATE;
                float thud = Mathf.Sin(2f * Mathf.PI * thudHz * t * (1f - t * 0.6f)) * Mathf.Exp(-t * 14f);
                float noise = (float)rnd.NextDouble() * 2f - 1f;
                lp += (noise - lp) * 0.25f;                                       // a dull crunch
                float crunch = lp * Mathf.Exp(-t * 22f) * 0.8f;
                float ring = rattleHz > 0f ? (Mathf.Sin(2f * Mathf.PI * rattleHz * t) * 0.5f + Mathf.Sin(2f * Mathf.PI * rattleHz * 1.47f * t) * 0.35f)
                                             * Mathf.Exp(-t * 9f) * (0.5f + 0.5f * Mathf.Sin(t * 70f)) * rattle : 0f;
                float attack = Mathf.Clamp01(t * 400f);
                data[i] = Mathf.Clamp((thud + crunch + ring * 0.4f) * attack * 0.8f, -1f, 1f);
            }
            var clip = AudioClip.Create(name, n, 1, RATE, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>The autopilot signals each turn it has planned; driving, Q and E work the stalk, and it
        /// cancels itself once the wheel comes back from the turn, as a real one does.</summary>
        int Indicator()
        {
            if (!sim.manual) { indManual = 0; indSteered = false; return -sim.plan.turn; } // a plan's +1 is a right turn
            if (Input.GetKeyDown(KeyCode.Q)) { indManual = indManual == 1 ? 0 : 1; indSteered = false; }
            if (Input.GetKeyDown(KeyCode.E)) { indManual = indManual == -1 ? 0 : -1; indSteered = false; }
            if (indManual != 0)
            {
                float into = sim.ego.steer * indManual;
                if (into > 0.12f) indSteered = true;
                else if (indSteered && into < 0.04f) { indManual = 0; indSteered = false; }
            }
            return indManual;
        }

        float steerInput;

        /// <summary>Arrow keys or WASD drive the car when manual driving is on (M).</summary>
        float brakeHeld;
        void ReadDriver()
        {
            // Any driving key takes the wheel from the autopilot.
            bool any = Input.GetKey(KeyCode.UpArrow) || Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.DownArrow) || Input.GetKey(KeyCode.S)
                    || Input.GetKey(KeyCode.LeftArrow) || Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.RightArrow) || Input.GetKey(KeyCode.D);
            if (any) sim.manual = true;
            if (!sim.manual) return;
            float target = 0f;
            if (Input.GetKey(KeyCode.LeftArrow) || Input.GetKey(KeyCode.A)) target += 1f;   // the simulator turns left for positive steer
            if (Input.GetKey(KeyCode.RightArrow) || Input.GetKey(KeyCode.D)) target -= 1f;
            steerInput = Mathf.MoveTowards(steerInput, target, (target == 0f ? 3f : 1.6f) * Time.deltaTime);
            bool up = Input.GetKey(KeyCode.UpArrow) || Input.GetKey(KeyCode.W);
            bool down = Input.GetKey(KeyCode.DownArrow) || Input.GetKey(KeyCode.S);
            bool brake = Input.GetKey(KeyCode.Space);
            float v = sim.ego.v;
            float accel = -0.4f * Mathf.Sign(v); // rolling
            bool reverse = v < -0.05f;
            if (up) accel = v < -0.1f ? 8f : 4.5f;                 // forward, or brake while backing up
            else if (down)
            {
                // (Harder the longer it is held, 3 to 8 m/s² in 0.8 s: at 8 flat every stop was an emergency stop,
                // and the exam marked each as hard braking. Space is the emergency brake.)
                if (v > 0.3f) accel = -Mathf.Lerp(3f, 8f, brakeHeld / 0.8f);
                else { accel = -3f; reverse = true; }              // stopped: back up
            }
            brakeHeld = down && v > 0.3f ? brakeHeld + Time.deltaTime : 0f;
            if (brake) accel = v > 0.05f ? -9f : v < -0.05f ? 9f : 0f;
            sim.manualCommand = new Command { steer = steerInput * 0.6f, accel = accel, reverse = reverse };
        }

        /// <summary>Runs the simulation for `seconds` without drawing; used by the editor capture tool.</summary>
        public void Advance(float seconds)
        {
            for (float t = 0; t < seconds; t += DT) sim.Step(DT);
            Sync(true);
        }

        Vector3 egoPos; Quaternion egoRot = Quaternion.identity, egoYaw = Quaternion.identity;
        float ridePitch, rideRoll, ridePitchV, rideRollV, lastHeading;
        readonly float[] wheelH = new float[4];
        float[] npcPrev = new float[0];

        public void Sync(bool snapCamera, float dt = 0f)
        {
            var e = sim.ego;
            // The simulation steps at 60 Hz; draw between its last two steps so motion is smooth at any frame rate.
            float alpha = Application.isPlaying ? Mathf.Clamp01(accumulator / DT) : 1f;
            float hx = Mathf.Lerp(sim.prevX, e.x, alpha), hz = Mathf.Lerp(sim.prevZ, e.z, alpha);
            float hh = sim.prevHeading + Mathf.DeltaAngle(sim.prevHeading * Mathf.Rad2Deg, e.heading * Mathf.Rad2Deg) * Mathf.Deg2Rad * alpha;
            egoPos = World.ToUnity(hx, 0f, hz); egoRot = egoYaw = World.Yaw(hh);
            // Ride: each wheel's ground height (the pavement is a kerb up), eased so the body rises over it.
            float sinH = Mathf.Sin(hh), cosH = Mathf.Cos(hh);
            int w = 0;
            foreach (var (fa, fb) in new[] { (1.45f, 0.8f), (1.45f, -0.8f), (-1.45f, 0.8f), (-1.45f, -0.8f) })
            {
                float g = World.Ground(hx + sinH * fa + cosH * fb, hz + cosH * fa - sinH * fb);
                wheelH[w] = dt <= 0f ? g : Mathf.MoveTowards(wheelH[w], g, dt * 1.6f);
                w++;
            }
            float front = (wheelH[0] + wheelH[1]) / 2, rear = (wheelH[2] + wheelH[3]) / 2;
            float left = (wheelH[0] + wheelH[2]) / 2, right = (wheelH[1] + wheelH[3]) / 2; // sim b > 0 is the car's left
            float pitch = -Mathf.Atan2(front - rear, 2.9f) * Mathf.Rad2Deg, roll = Mathf.Atan2(right - left, 1.6f) * Mathf.Rad2Deg;
            float since = sim.time - sim.lastBump;
            float jolt = since >= 0f && since < 0.3f ? Mathf.Sin(since * 40f) * (1f - since / 0.3f) * Mathf.Min(0.035f, sim.lastBumpSpeed * 0.004f) : 0f;
            egoPos += Vector3.up * ((front + rear) / 2 + jolt);
            // Weight transfer: the nose dips under braking and lifts when pulling away, the body leans out of a
            // turn. A damped spring (about 1.5 Hz, damping 0.5), so it settles with a small overshoot.
            if (snapCamera || dt <= 0f) { ridePitch = rideRoll = ridePitchV = rideRollV = 0f; lastHeading = hh; }
            else
            {
                float yawRate = Mathf.DeltaAngle(lastHeading * Mathf.Rad2Deg, hh * Mathf.Rad2Deg) * Mathf.Deg2Rad / dt;
                lastHeading = hh;
                float wantPitch = Mathf.Clamp(-e.accel * 0.19f, -1f, 1.5f);           // braking at 8 m/s2: 1.5 degrees down
                float wantRoll = Mathf.Clamp(-e.v * yawRate * 0.5f, -3f, 3f);         // 4 m/s2 sideways: 2 degrees
                const float W = 9.4f, Z = 0.5f;
                // In small steps: one step of a sixth of a second (the video frames) made the spring blow up
                // and tumbled the body, and the camera following it ended up inside the car.
                int steps = Mathf.CeilToInt(dt / 0.005f);
                float h = dt / steps;
                for (int k = 0; k < steps; k++)
                {
                    ridePitchV += (W * W * (wantPitch - ridePitch) - 2f * Z * W * ridePitchV) * h; ridePitch += ridePitchV * h;
                    rideRollV += (W * W * (wantRoll - rideRoll) - 2f * Z * W * rideRollV) * h; rideRoll += rideRollV * h;
                }
            }
            pitch += ridePitch; roll += rideRoll;
            egoRot *= Quaternion.Euler(pitch, 0f, roll);
            bodyPitch = pitch; bodyRoll = roll;
            egoCar.transform.SetPositionAndRotation(egoPos, egoRot);
            var rig = egoCar.GetComponent<WheelRig>();
            if (rig != null) rig.Drive(e.v, e.steer, dt);
            SetBrakes(egoBrakes, e.accel < -0.4f || e.v < 0.3f);
            for (int n = 0; n < npcCars.Count; n++)
            {
                var c = sim.traffic.npcs[n];
                // Traffic is drawn a fraction of a step ahead along its heading, matching the car's smoothing.
                float lead = Application.isPlaying ? (alpha - 1f) * c.v * DT : 0f;
                npcCars[n].transform.SetPositionAndRotation(World.ToUnity(c.x + Mathf.Sin(c.heading) * lead, 0f, c.z + Mathf.Cos(c.heading) * lead), World.Yaw(c.heading));
                SetBrakes(npcBrakes[n], c.braking);
                if (c.Bike) { Cyclists.Animate(npcCars[n], c.v, dt); continue; }
                if (c.Moto) { Cyclists.AnimateMoto(npcCars[n], c.v, dt); continue; }
                if (c.Bus) { Buses.Animate(npcCars[n], c.dwell > 0f, sim.time); continue; }
                if (c.Ems) { Emergency.Animate(npcCars[n], c.siren, sim.time, mood == Mood.Night); continue; }
                var wheels = npcCars[n].GetComponent<WheelRig>();
                if (wheels != null) wheels.Drive(c.v, 0f, dt);
            }
            hazards?.Sync(sim.time);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            city.UpdateSignals(sim.time);
            sim.people?.SetMood((int)mood, mood == Mood.Rain || mood == Mood.Night);
            sim.SetSight(mood == Mood.Night, mood == Mood.Rain);
            sim.people?.Update(sim.time);
            people?.Update();
            animals?.Update(sim.time);
            syncMs[0] += clock.Elapsed.TotalMilliseconds; clock.Restart();
            display.Sync(sim);
            weather.viewCamera = mainCamera;
            weather.Apply(mood, sun);
            TrafficSigns.Glow(mood == Mood.Night ? 0.45f : 0f);
            Buses.Night(mood == Mood.Night);
            CityBuilder.KioskNight(mood == Mood.Night);
            syncMs[1] += clock.Elapsed.TotalMilliseconds; clock.Restart();
            PlaceCamera(snapCamera, dt);
            if (mainCamera != null) NearDetail(mainCamera.transform.position, dt);
            syncMs[2] += clock.Elapsed.TotalMilliseconds; clock.Restart();
            if (mainCamera != null) weather.Follow(mainCamera.transform.position, egoPos, dt, snapCamera);
            syncMs[3] += clock.Elapsed.TotalMilliseconds;
        }

        /// <summary>Time spent in Sync, summed: signals and people, display and weather, camera and near cars, reflections.</summary>
        public readonly double[] syncMs = new double[4];

        class NearCar { public GameObject car; public List<Renderer> brakes; public Material paint; public WheelRig wheels; public int npc; public GameObject taxi; }
        const int NEAR_CARS = 12;
        const float NEAR_IN = 25f, NEAR_OUT = 32f; // in at 25 m, back out past 32 m: no flicker at the edge
        readonly List<NearCar> nearCars = new List<NearCar>();
        readonly Dictionary<int, NearCar> nearHeld = new Dictionary<int, NearCar>();
        readonly List<int> nearOrder = new List<int>();

        /// <summary>Which traffic car each detailed copy stands in for, with its paint and the car's own: proof the
        /// copies take each car's colour.</summary>
        public string NearReport()
        {
            var sb = new System.Text.StringBuilder();
            foreach (var nc in nearCars)
            {
                if (nc.npc < 0) continue;
                Color want = Look.Paints[sim.traffic.npcs[nc.npc].paint], got = nc.paint.GetColor("_BaseColor");
                sb.Append($" car {nc.npc} paint {sim.traffic.npcs[nc.npc].paint} {(want == got ? "ok" : "WRONG")};");
            }
            return sb.ToString();
        }

        /// <summary>Puts the detailed model on the traffic cars nearest the camera, in each car's paint, and
        /// shows the light body on the rest. Called after the camera moves (the captures call it too).</summary>
        public void NearDetail(Vector3 cam, float dt = 0f)
        {
            if (nearCars.Count == 0 || sim == null) return;
            var npcs = sim.traffic.npcs;
            float Dist(int n) => Vector3.Distance(npcCars[n].transform.position, cam);
            // Let go of cars that drove off.
            foreach (var nc in nearCars)
                if (nc.npc >= 0 && Dist(nc.npc) > NEAR_OUT) { npcCars[nc.npc].SetActive(true); nearHeld.Remove(nc.npc); nc.npc = -1; nc.car.SetActive(false); }
            nearOrder.Clear();
            for (int n = 0; n < npcCars.Count; n++) if (npcs[n].kind == Npc.CAR && !nearHeld.ContainsKey(n) && Dist(n) < NEAR_IN) nearOrder.Add(n);
            nearOrder.Sort((a, b) => Dist(a).CompareTo(Dist(b)));
            foreach (int n in nearOrder)
            {
                NearCar free = nearCars.Find(c => c.npc < 0);
                if (free == null)
                {
                    // All taken: a car much nearer takes the copy from the farthest one.
                    NearCar far = null; float farD = 0f;
                    foreach (var c in nearCars) { float d = Dist(c.npc); if (d > farD) { farD = d; far = c; } }
                    if (far == null || Dist(n) > farD - 6f) break;
                    npcCars[far.npc].SetActive(true); nearHeld.Remove(far.npc); far.npc = -1;
                    free = far;
                }
                free.npc = n; nearHeld[n] = free;
                CarModel.Repaint(free.paint, Look.Paints[npcs[n].paint]);
                free.taxi.SetActive(Look.Taxi(Look.Paints[npcs[n].paint]));
                free.car.SetActive(true);
                npcCars[n].SetActive(false);
            }
            foreach (var nc in nearCars)
            {
                if (nc.npc < 0) continue;
                var t = npcCars[nc.npc].transform;
                nc.car.transform.SetPositionAndRotation(t.position, t.rotation);
                SetBrakes(nc.brakes, npcs[nc.npc].braking);
                if (nc.wheels != null) nc.wheels.Drive(npcs[nc.npc].v, 0f, dt);
            }
        }

        static void SetBrakes(List<Renderer> lights, bool on)
        {
            Material want = Look.Get(on ? "BrakeOn" : "Taillight"), other = Look.Get(on ? "Taillight" : "BrakeOn");
            foreach (var r in lights)
            {
                var mats = r.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++) if (mats[i] == other) { mats[i] = want; changed = true; }
                if (changed) r.sharedMaterials = mats;
            }
        }

        float camReach = 1f, chaseGap;
        /// <summary>The body's tilt from the kerbs, in degrees (for tests).</summary>
        [System.NonSerialized] public float bodyPitch, bodyRoll;

        bool InsideWall(float x, float z, float pad)
        {
            foreach (var r in sim.obstacles)
            {
                if (r.width * r.height < 4f) continue; // posts and trunks don't block the view
                if (x > r.xMin - pad && x < r.xMax + pad && z > r.yMin - pad && z < r.yMax + pad) return true;
            }
            return false;
        }

        void PlaceCamera(bool snap, float dt)
        {
            if (mainCamera == null) return;
            Vector3 car = egoPos;
            Quaternion yaw = egoYaw; // the heading only: the body's pitch and roll must not swing the camera
            Vector3 fwd = yaw * Vector3.forward;
            Vector3 pos, look;
            switch (cameraMode)
            {
                case CameraMode.Low:
                    pos = car - fwd * 5.5f + Vector3.up * 1.1f + yaw * Vector3.right * 1.6f;
                    look = car + fwd * 6f + Vector3.up * 0.9f;
                    break;
                case CameraMode.Orbit:
                    orbit += dt * 12f;
                    pos = car + Quaternion.Euler(0, orbit, 0) * new Vector3(0, 2.4f, -8.5f);
                    look = car + Vector3.up * 0.9f;
                    break;
                case CameraMode.Top:
                    pos = car - fwd * 18f + Vector3.up * 26f;
                    look = car + fwd * 12f;
                    break;
                default:
                    // The distance breathes with the speed changes, as behind a real following car: it opens
                    // up to 0.4 m pulling away and closes as much braking, eased over half a second.
                    float want = Mathf.Clamp(sim.ego.accel * 0.09f, -0.4f, 0.4f);
                    chaseGap = snap || dt <= 0f ? want : Mathf.Lerp(chaseGap, want, 1f - Mathf.Exp(-dt / 0.5f));
                    pos = car - fwd * (7.5f + chaseGap) + Vector3.up * 2.7f;
                    look = car + fwd * 10f + Vector3.up * 1.0f;
                    break;
            }
            // Keep the following cameras out of walls: walk from the car out to the camera and stop short of
            // the first building in the way; ease back out once the way is clear.
            if (cameraMode == CameraMode.Chase || cameraMode == CameraMode.Low)
            {
                // Walked in from above the roof, not from the middle of the car: pulled in close in front of a
                // wall, a camera on the line from 1.2 m up ended up inside the body.
                Vector3 from = car + Vector3.up * (cameraMode == CameraMode.Chase ? 2.6f : 1.9f);
                float clear = 1f;
                for (int i = 1; i <= 24; i++)
                {
                    float f = i / 24f;
                    Vector3 p = Vector3.Lerp(from, pos, f);
                    if (InsideWall(-p.x, p.z, 0.35f)) { clear = Mathf.Max(0.15f, (i - 1) / 24f); break; }
                }
                camReach = snap || dt <= 0f || clear < camReach ? clear : Mathf.MoveTowards(camReach, clear, dt * 0.8f);
                pos = Vector3.Lerp(from, pos, camReach);
            }
            var t = mainCamera.transform;
            if (snap || dt <= 0f) t.position = pos;
            else if (camReach < 0.999f) { t.position = pos; camVel = Vector3.zero; } // pulled in: no lag that could carry it into the wall
            else t.position = Vector3.SmoothDamp(t.position, pos, ref camVel, 0.25f, Mathf.Infinity, dt); // explicit dt: the video recorder has no real frame time
            t.rotation = Quaternion.LookRotation(look - t.position, Vector3.up);
            // A hand-held feel on the following cameras: a slow, small wander that grows with speed, as a camera
            // on a following car shakes over the road (a centimetre or two, a third of a degree).
            if (cameraMode == CameraMode.Chase || cameraMode == CameraMode.Low)
            {
                float k = 0.35f + Mathf.Clamp01(Mathf.Abs(sim.ego.v) / 14f) * 0.65f, tt = sim.time;
                float n1 = Mathf.PerlinNoise(tt * 1.7f, 0.3f) - 0.5f, n2 = Mathf.PerlinNoise(4.1f, tt * 2.3f) - 0.5f, n3 = Mathf.PerlinNoise(tt * 1.1f, 7.7f) - 0.5f;
                t.position += (t.right * n1 + t.up * n2) * 0.03f * k;
                t.rotation *= Quaternion.Euler(n2 * 0.6f * k, n3 * 0.6f * k, n1 * 0.4f * k);
            }
            // A short jolt after a crash, stronger for harder hits.
            float since = sim.time - sim.lastCrash;
            if (since >= 0f && since < 0.7f)
            {
                float amp = Mathf.Min(0.5f, sim.lastCrashSpeed * 0.04f) * (1f - since / 0.7f);
                t.position += new Vector3(Mathf.Sin(sim.time * 67f), Mathf.Sin(sim.time * 53f + 1f) * 0.6f, Mathf.Sin(sim.time * 61f + 2f)) * amp;
            }
        }

        bool mapOpen;
        Hazards hazards;

        string Nav() => sim.manual ? "no route" : sim.hasDest ? $"destination {sim.NavDistance():0} m" : sim.time - sim.arrivedAt < 4f ? "ARRIVED" : "driving around";

        void OnGUI()
        {
            if (sim == null || display == null) return;
            display.DrawGui();
            if (mapOpen) NavMap.Draw(sim);
            var e = sim.ego;
            var style = new GUIStyle(GUI.skin.label) { fontSize = 15 };
            style.normal.textColor = Color.white;
            if (sim.time - sim.lastCrash < 0.35f)
            {
                // A brief red flash at the screen's edges.
                var old = GUI.color;
                GUI.color = new Color(1f, 0f, 0f, 0.35f * (1f - (sim.time - sim.lastCrash) / 0.35f));
                float edge = Screen.height * 0.035f;
                GUI.DrawTexture(new Rect(0, 0, Screen.width, edge), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(0, Screen.height - edge, Screen.width, edge), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(0, 0, edge, Screen.height), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(Screen.width - edge, 0, edge, Screen.height), Texture2D.whiteTexture);
                GUI.color = old;
            }
            if (sim.time - sim.lastCrash < 1f)
            {
                var big = new GUIStyle(style) { fontSize = 30, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
                big.normal.textColor = new Color(1f, 0.25f, 0.2f, 1f - (sim.time - sim.lastCrash));
                GUI.Label(new Rect(0, Screen.height * 0.22f, Screen.width, 60), $"CRASH! You hit {sim.lastCrashWhat}", big);
            }
            if (aiMode == ModelDriver.Mode.Drives && sim.guardT > 1.6f && !Simulation.OwnPart(sim.guardWhy))
            {
                var big = new GUIStyle(style) { fontSize = 22, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
                big.normal.textColor = new Color(1f, 0.75f, 0.2f);
                GUI.Label(new Rect(0, Screen.height * 0.16f, Screen.width, 40), $"Safety driver took over: {sim.guardWhy}", big);
            }
            ExamGui(new GUIStyle(style));
            string who = sim.manual ? "YOU DRIVE: arrows / WASD (hold Down to reverse), Space brakes, Q/E signal, H horn, M autopilot" : "AUTOPILOT: press an arrow key or WASD to drive";
            string sig = carAudio != null && carAudio.synth.IndicatorLit ? (carAudio.synth.indicator > 0 ? "<<  " : ">>  ") : "";
            GUI.Label(new Rect(16, 12, 1400, 24), $"{sig}OctoDrive  ·  {e.v * 3.6f:0} km/h  ·  {who}  ·  crashes: {sim.crashes}  ·  {Nav()}  ·  G map  C camera  N weather  R new start  I AI  X exam  V sound{(muted ? " (off)" : "")}{AiLine()}", style);
        }
    }
}
