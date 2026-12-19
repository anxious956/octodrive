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
        public Material daySky;
        [Tooltip("Detailed model for the car you drive; the procedural car is used when empty.")]
        public GameObject egoModel;
        public float egoModelScale = 1.574f;

        public Simulation sim;
        public CityBuilder city;
        public CarDisplay display;
        public Weather weather;
        GameObject world, egoCar;
        readonly List<GameObject> npcCars = new List<GameObject>();
        readonly List<List<Renderer>> npcBrakes = new List<List<Renderer>>();
        List<Renderer> egoBrakes;
        float accumulator;
        public float orbit;
        Vector3 camVel;

        const float DT = 1f / 60f;

        void OnEnable()
        {
            if (Application.isPlaying) Init();
        }

        void OnDisable()
        {
            if (!Application.isPlaying) Clear();
        }

        /// <summary>Builds everything. Safe to call again; the editor tools use it outside play mode.</summary>
        public void Init()
        {
            Clear();
            sim = new Simulation();
            world = new GameObject("OctoDrive World") { hideFlags = Application.isPlaying ? HideFlags.None : HideFlags.DontSave };
            world.transform.SetParent(transform, false);
            city = new CityBuilder { buildingPrefabs = buildingPrefabs, treePrefabs = treePrefabs };
            city.Build(world.transform);

            var egoPaint = new Color(0.40f, 0.41f, 0.43f); // selenite grey metallic
            egoCar = egoModel != null ? CarModel.FromModel(egoModel, egoModelScale, egoPaint, out egoBrakes)
                                      : Look.Car("Ego", egoPaint, false, out egoBrakes);
            egoCar.transform.SetParent(world.transform, false);
            foreach (var n in sim.traffic.npcs)
            {
                var car = Look.Car("Car", Look.Paints[n.paint], false, out var brakes);
                car.transform.SetParent(world.transform, false);
                npcCars.Add(car);
                npcBrakes.Add(brakes);
            }

            weather = new Weather(world.transform, city.streetLamps, egoCar, daySky);
            weather.AddGlow(city.modelGlow);
            display = new CarDisplay();
            display.Build(world.transform, sim);
            if (mainCamera == null) mainCamera = Camera.main;
            Sync(true);
        }

        void Clear()
        {
            if (world != null) DestroyImmediate(world);
            npcCars.Clear(); npcBrakes.Clear();
            if (display != null) display.Release();
            if (weather != null) weather.Release();
            weather = null;
            display = null; sim = null;
        }

        void Update()
        {
            if (!Application.isPlaying || sim == null) return;
            if (Input.GetKeyDown(KeyCode.C)) cameraMode = (CameraMode)(((int)cameraMode + 1) % 4);
            if (Input.GetKeyDown(KeyCode.N)) mood = (Mood)(((int)mood + 1) % 4);
            if (Input.GetKeyDown(KeyCode.R)) sim.Respawn();
            if (Input.GetKeyDown(KeyCode.M)) sim.manual = !sim.manual;
            ReadDriver();
            accumulator += Time.deltaTime * timeScale;
            int steps = 0;
            while (accumulator >= DT && steps < 12) { sim.Step(DT); accumulator -= DT; steps++; }
            if (steps == 12) accumulator = 0f;
            Sync(false, Time.deltaTime);
        }

        float steerInput;

        /// <summary>Arrow keys or WASD drive the car when manual driving is on (M).</summary>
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
            float accel = -0.4f; // rolling
            if (Input.GetKey(KeyCode.UpArrow) || Input.GetKey(KeyCode.W)) accel = 4.5f;
            if (Input.GetKey(KeyCode.DownArrow) || Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.Space)) accel = -8f;
            sim.manualCommand = new Command { steer = steerInput * 0.6f, accel = accel };
        }

        /// <summary>Runs the simulation for `seconds` without drawing; used by the editor capture tool.</summary>
        public void Advance(float seconds)
        {
            for (float t = 0; t < seconds; t += DT) sim.Step(DT);
            Sync(true);
        }

        public void Sync(bool snapCamera, float dt = 0f)
        {
            var e = sim.ego;
            egoCar.transform.SetPositionAndRotation(World.ToUnity(e.x, 0f, e.z), World.Yaw(e.heading));
            var rig = egoCar.GetComponent<WheelRig>();
            if (rig != null) rig.Drive(e.v, e.steer, dt);
            SetBrakes(egoBrakes, e.accel < -0.4f || e.v < 0.3f);
            for (int n = 0; n < npcCars.Count; n++)
            {
                var c = sim.traffic.npcs[n];
                npcCars[n].transform.SetPositionAndRotation(World.ToUnity(c.x, 0f, c.z), World.Yaw(c.heading));
                SetBrakes(npcBrakes[n], c.braking);
            }
            city.UpdateSignals(sim.time);
            display.Sync(sim);
            weather.Apply(mood, sun);
            PlaceCamera(snapCamera, dt);
            if (mainCamera != null) weather.Follow(mainCamera.transform.position, World.ToUnity(e.x, 0f, e.z), dt, snapCamera);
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

        void PlaceCamera(bool snap, float dt)
        {
            if (mainCamera == null) return;
            var e = sim.ego;
            Vector3 car = World.ToUnity(e.x, 0f, e.z);
            Quaternion yaw = World.Yaw(e.heading);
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
                    pos = car - fwd * 7.5f + Vector3.up * 2.7f;
                    look = car + fwd * 10f + Vector3.up * 1.0f;
                    break;
            }
            var t = mainCamera.transform;
            if (snap || dt <= 0f) t.position = pos;
            else t.position = Vector3.SmoothDamp(t.position, pos, ref camVel, 0.25f, Mathf.Infinity, dt); // explicit dt: the video recorder has no real frame time
            t.rotation = Quaternion.LookRotation(look - t.position, Vector3.up);
        }

        void OnGUI()
        {
            if (sim == null || display == null) return;
            display.DrawGui();
            var e = sim.ego;
            var style = new GUIStyle(GUI.skin.label) { fontSize = 15 };
            style.normal.textColor = Color.white;
            string who = sim.manual ? "YOU DRIVE: arrows / WASD, Space brakes, M autopilot" : "AUTOPILOT: press an arrow key or WASD to drive";
            GUI.Label(new Rect(16, 12, 1100, 24), $"OctoDrive  ·  {e.v * 3.6f:0} km/h  ·  {who}  ·  C camera  N weather  R new start", style);
        }
    }
}
