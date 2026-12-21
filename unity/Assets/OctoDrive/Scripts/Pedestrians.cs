// The people on the pavements, drawn: simple figures that follow the simulator's walkers (SimCore Walkers).
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace OctoDrive
{
    public class Pedestrians
    {
        class Figure { public Transform root, legL, legR, armL, armR; public Walkers.Walker w; public float stride = STRIDE; }

        readonly List<Figure> figures = new List<Figure>();
        public IEnumerable<Transform> Figures { get { foreach (var f in figures) yield return f.root; } }
        const float STRIDE = 1.4f; // metres per full step cycle

        static readonly Color[] Tops =
        {
            new Color(0.08f, 0.09f, 0.11f), new Color(0.55f, 0.55f, 0.56f), new Color(0.12f, 0.17f, 0.30f),
            new Color(0.62f, 0.58f, 0.50f), new Color(0.40f, 0.10f, 0.09f), new Color(0.80f, 0.80f, 0.78f),
            new Color(0.22f, 0.30f, 0.24f), new Color(0.30f, 0.22f, 0.16f),
            // Coats, T-shirts and jumpers in the colours a Turkish street wears: mustard, rust, teal, burgundy,
            // olive, dusty pink, camel, khaki, a red anorak. Eight shades looked like one uniform.
            new Color(0.55f, 0.42f, 0.12f), new Color(0.48f, 0.22f, 0.12f), new Color(0.10f, 0.30f, 0.32f),
            new Color(0.30f, 0.07f, 0.10f), new Color(0.32f, 0.33f, 0.18f), new Color(0.62f, 0.44f, 0.44f),
            new Color(0.52f, 0.38f, 0.24f), new Color(0.42f, 0.40f, 0.30f), new Color(0.60f, 0.08f, 0.07f),
            new Color(0.18f, 0.18f, 0.20f),
        };
        // Jeans, black, charcoal and grey: the bare-skin legs made the figures look like toys.
        static readonly Color[] Bottoms =
        {
            new Color(0.14f, 0.20f, 0.33f), new Color(0.10f, 0.14f, 0.24f), new Color(0.05f, 0.05f, 0.06f),
            new Color(0.16f, 0.16f, 0.17f), new Color(0.34f, 0.34f, 0.35f),
            new Color(0.22f, 0.32f, 0.48f), new Color(0.55f, 0.48f, 0.36f), new Color(0.30f, 0.27f, 0.20f), // light jeans, beige, khaki
        };
        static readonly Color[] Shoes =
        {
            new Color(0.04f, 0.04f, 0.045f), new Color(0.80f, 0.80f, 0.78f), new Color(0.22f, 0.13f, 0.08f), new Color(0.35f, 0.35f, 0.37f),
        };
        static readonly Color[] Bags =
        {
            new Color(0.85f, 0.85f, 0.82f), new Color(0.06f, 0.06f, 0.07f), new Color(0.30f, 0.17f, 0.10f), new Color(0.75f, 0.70f, 0.55f),
        };
        static readonly Color[] Skins =
        {
            new Color(0.86f, 0.68f, 0.56f), new Color(0.72f, 0.53f, 0.40f), new Color(0.52f, 0.36f, 0.25f), new Color(0.32f, 0.21f, 0.15f),
        };
        static readonly Color[] Hair =
        {
            new Color(0.05f, 0.04f, 0.035f), new Color(0.16f, 0.10f, 0.06f), new Color(0.30f, 0.20f, 0.12f), new Color(0.50f, 0.48f, 0.46f),
        };

        public Pedestrians(Transform parent, Walkers walkers)
        {
            var rnd = new Rng(6271);
            var root = new GameObject("Pedestrians").transform;
            root.SetParent(parent, false);
            var tops = Mats("Coat", Tops, 0.2f); var bottoms = Mats("Trousers", Bottoms, 0.15f);
            var skins = Mats("Skin", Skins, 0.3f); var hair = Mats("Hair", Hair, 0.35f); var shoes = Mats("Shoe", Shoes, 0.4f);
            var bags = Mats("Bag", Bags, 0.35f);
            Material Pick(Material[] m) => m[Mathf.FloorToInt(rnd.Next() * m.Length) % m.Length];
            var look = new Rng(6287); // a stream of its own, so the colours above stay as they were
            foreach (var w in walkers.all)
            {
                // 1.55-1.90 m tall (the figure is 1.83 m at scale 1), shoulders +-10%, one in twenty a child.
                float height = (1.55f + look.Next() * 0.35f) / 1.83f, build = 0.9f + look.Next() * 0.2f;
                if (look.Next() < 0.05f) height = 0.6f + look.Next() * 0.1f;
                var f = Build(root, Pick(tops), Pick(bottoms), Pick(skins), Pick(hair), shoes[Mathf.FloorToInt(look.Next() * shoes.Length) % shoes.Length], height, build);
                // Each their own pace: a stride 10% longer or shorter, scaled with height (from the figure count, so
                // the look stream above is unchanged).
                f.stride = STRIDE * height * (0.9f + 0.2f * Mathf.Repeat(Mathf.Sin(figures.Count * 12.9898f) * 43758.55f, 1f));
                if (look.Next() < 0.15f)
                {
                    // A shopping bag or a handbag in one hand, swinging with the arm.
                    var hand = (look.Next() < 0.5f ? f.armR : f.armL).GetChild(0);
                    bool plastic = look.Next() < 0.5f;
                    var bag = bags[plastic ? 0 : 1 + Mathf.FloorToInt(look.Next() * 3f) % 3];
                    Part(hand, Look.Cube, bag, new Vector3(0, -0.56f - (plastic ? 0.2f : 0.14f), 0.02f), plastic ? new Vector3(0.05f, 0.32f, 0.26f) : new Vector3(0.09f, 0.22f, 0.28f), Vector3.zero);
                }
                f.w = w; w.child = height < 0.8f;
                figures.Add(f);
            }
        }

        static Material[] Mats(string name, Color[] colours, float smooth)
        {
            var m = new Material[colours.Length];
            for (int i = 0; i < m.Length; i++) m[i] = Look.Solid(name + " " + i, colours[i], smooth);
            return m;
        }

        static Figure Build(Transform parent, Material top, Material bottom, Material skin, Material hair, Material shoe, float height, float build = 1f)
        {
            var f = new Figure();
            var root = new GameObject("Pedestrian").transform;
            root.SetParent(parent, false);
            root.localScale = new Vector3(height * build, height, height * build);
            f.root = root;
            // Chest narrower than before, tapering to the waist; hips in the trouser colour.
            Part(root, Look.Capsule, top, new Vector3(0, 1.30f, 0), new Vector3(0.36f, 0.30f, 0.22f), Vector3.zero);
            Part(root, Look.Capsule, top, new Vector3(0, 1.10f, 0), new Vector3(0.30f, 0.16f, 0.20f), Vector3.zero);
            Part(root, Look.Capsule, bottom, new Vector3(0, 0.96f, 0), new Vector3(0.32f, 0.12f, 0.21f), Vector3.zero);
            Part(root, Look.Cylinder, skin, new Vector3(0, 1.58f, 0), new Vector3(0.09f, 0.05f, 0.09f), Vector3.zero); // neck
            Part(root, Look.Sphere, skin, new Vector3(0, 1.71f, 0.01f), new Vector3(0.19f, 0.23f, 0.21f), Vector3.zero); // head
            Part(root, Look.Sphere, hair, new Vector3(0, 1.75f, -0.03f), new Vector3(0.205f, 0.20f, 0.225f), Vector3.zero); // hair cap
            f.legL = Limb(root, bottom, shoe, new Vector3(-0.085f, 0.96f, 0), new Vector3(0.12f, 0.88f, 0.14f), 0f, false);
            f.legR = Limb(root, bottom, shoe, new Vector3(0.085f, 0.96f, 0), new Vector3(0.12f, 0.88f, 0.14f), 0f, false);
            // Arms hang a few degrees away from the body, with hands.
            f.armL = Limb(root, top, skin, new Vector3(-0.21f, 1.47f, 0), new Vector3(0.085f, 0.56f, 0.09f), -4f, true);
            f.armR = Limb(root, top, skin, new Vector3(0.21f, 1.47f, 0), new Vector3(0.085f, 0.56f, 0.09f), 4f, true);
            return f;
        }

        /// <summary>A limb hanging from a pivot at the hip or shoulder, so it can swing; a hand or a shoe at the end.</summary>
        static Transform Limb(Transform root, Material mat, Material end, Vector3 pivot, Vector3 size, float spread, bool hand)
        {
            var p = new GameObject("Limb").transform;
            p.SetParent(root, false);
            p.localPosition = pivot;
            var inner = new GameObject("Spread").transform;
            inner.SetParent(p, false);
            inner.localRotation = Quaternion.Euler(0, 0, spread);
            Part(inner, Look.Capsule, mat, new Vector3(0, -size.y / 2, 0), new Vector3(size.x, size.y / 2, size.z), Vector3.zero);
            if (hand) Part(inner, Look.Sphere, end, new Vector3(0, -size.y - 0.04f, 0), new Vector3(0.08f, 0.10f, 0.06f), Vector3.zero);
            else Part(inner, Look.Cube, end, new Vector3(0, -size.y - 0.04f, 0.05f), new Vector3(0.11f, 0.08f, 0.26f), Vector3.zero);
            return p;
        }

        static void Part(Transform parent, Mesh mesh, Material mat, Vector3 pos, Vector3 scale, Vector3 euler)
        {
            var go = new GameObject(mesh.name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos; go.transform.localScale = scale; go.transform.localEulerAngles = euler;
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = mat; mr.shadowCastingMode = ShadowCastingMode.On;
        }

        /// <summary>Moves each figure to its walker; one that was hit stands still.</summary>
        public void Update()
        {
            foreach (var f in figures)
            {
                var w = f.w;
                if (f.root.gameObject.activeSelf != w.active) f.root.gameObject.SetActive(w.active);
                if (!w.active) continue;
                float swing = w.stopped ? 0f : Mathf.Sin(w.step / f.stride * Mathf.PI * 2f);
                f.root.SetPositionAndRotation(World.ToUnity(w.x, Mathf.Max(0.01f, World.Ground(w.x, w.z)) + Mathf.Abs(swing) * 0.03f, w.z), World.Yaw(w.heading));
                // A walking stance even mid-stride (one foot a little ahead), and a slight sway from side to side,
                // so no single frame catches someone standing to attention.
                float stance = w.stopped ? 0f : 5f, sway = w.stopped ? 0f : Mathf.Cos(w.step / f.stride * Mathf.PI * 2f) * 2f;
                // Someone waiting to cross is not a statue: weight shifts from foot to foot, a look up and down the road.
                if (w.crosser && (w.state == 0 || w.state == 2) && !w.stopped)
                {
                    float t = w.timer + w.phase;
                    sway = Mathf.Sin(t * 0.8f) * 2.5f;
                    stance = 3f + Mathf.Sin(t * 0.8f) * 3f;
                    f.root.rotation *= Quaternion.Euler(0f, Mathf.Sin(t * 0.37f) * 35f, 0f);
                }
                // The shoulders turn a little against the stride, and the body leans into the walk.
                f.root.rotation *= Quaternion.Euler(w.stopped ? 0f : 2.5f, swing * 4f, sway);
                f.legL.localRotation = Quaternion.Euler(swing * 24f + stance, 0, 0);
                f.legR.localRotation = Quaternion.Euler(-swing * 24f - stance, 0, 0);
                f.armL.localRotation = Quaternion.Euler(-swing * 25f, 0, 0); // a real arm swings about 25 degrees each way (critic, round 62)
                f.armR.localRotation = Quaternion.Euler(swing * 25f, 0, 0);
            }
        }
    }
}
