// Street dogs and cats, drawn: they follow the simulator's animal walkers (SimCore Walkers, animal 1 a dog,
// 2 a cat). Dogs the sandy, cream, black and brown of Turkish street dogs, most with the council's yellow ear
// tag; cats tabby, ginger, grey, black and white. They trot (diagonal legs together), stand wagging or looking
// about, and the dogs lie stretched out on the pavement.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace OctoDrive
{
    public class Animals
    {
        class Beast
        {
            public Walkers.Walker w; public Transform root, body, head, tail; public Transform[] legs = new Transform[4];
            public float legLen, stride, lieDrop;
        }

        readonly List<Beast> beasts = new List<Beast>();
        public IEnumerable<Transform> Figures { get { foreach (var b in beasts) yield return b.root; } }

        // Dull, dusty coats (the first, brighter ones came out as a yellow balloon dog under the tone mapping).
        static readonly Color[] DogCoats =
        {
            new Color(0.42f, 0.38f, 0.32f), new Color(0.56f, 0.54f, 0.49f), new Color(0.05f, 0.048f, 0.045f),
            new Color(0.24f, 0.18f, 0.13f), new Color(0.33f, 0.31f, 0.28f), new Color(0.38f, 0.30f, 0.22f),
        };
        static readonly Color[] CatCoats =
        {
            new Color(0.60f, 0.37f, 0.17f), new Color(0.40f, 0.40f, 0.41f), new Color(0.04f, 0.04f, 0.04f),
            new Color(0.78f, 0.77f, 0.74f), new Color(0.36f, 0.29f, 0.22f),
        };

        public Animals(Transform parent, Walkers walkers)
        {
            var root = new GameObject("Animals").transform;
            root.SetParent(parent, false);
            var rnd = new Rng(7331);
            var dark = Look.Solid("Animal nose", new Color(0.03f, 0.03f, 0.03f), 0.6f);
            var tag = Look.Solid("Ear tag", new Color(0.95f, 0.78f, 0.05f), 0.4f);
            var dogMats = new Material[DogCoats.Length]; var catMats = new Material[CatCoats.Length];
            var masks = new Material[DogCoats.Length];
            for (int i = 0; i < dogMats.Length; i++)
            {
                dogMats[i] = Look.Solid("Dog coat " + i, DogCoats[i], 0f); // fur: no sheen (at 0.1 it read as plastic)
                masks[i] = Look.Solid("Dog mask " + i, DogCoats[i] * 0.5f, 0.05f); // the darker muzzle and ears most have
            }
            for (int i = 0; i < catMats.Length; i++) catMats[i] = Look.Solid("Cat coat " + i, CatCoats[i], 0.05f);
            foreach (var w in walkers.all)
            {
                if (w.animal == 0) continue;
                float pick = rnd.Next(), size = 0.88f + rnd.Next() * 0.24f, tagged = rnd.Next();
                int c = Mathf.FloorToInt(pick * DogCoats.Length) % DogCoats.Length;
                var b = w.Dog ? Dog(root, dogMats[c], masks[c], dark, tagged < 0.7f ? tag : null, size)
                              : Cat(root, catMats[Mathf.FloorToInt(pick * catMats.Length) % catMats.Length], dark, size);
                b.w = w;
                beasts.Add(b);
            }
        }

        static Transform Node(Transform parent, string name, Vector3 pos)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false); t.localPosition = pos;
            return t;
        }

        static GameObject P(Transform parent, Mesh mesh, Material mat, Vector3 pos, Vector3 scale, Vector3 euler = default)
        {
            var go = new GameObject(mesh.name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos; go.transform.localScale = scale; go.transform.localEulerAngles = euler;
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.GetComponent<MeshRenderer>(); mr.sharedMaterial = mat; mr.shadowCastingMode = ShadowCastingMode.On;
            return go;
        }

        /// <summary>A medium street dog, about 0.6 m at the shoulder: deep chest, tucked belly, legs thick at the
        /// top and slim below, drop ears and a darker muzzle, a tail carried up in a curve; an ear tag in the left
        /// ear on most.</summary>
        static Beast Dog(Transform parent, Material coat, Material mask, Material dark, Material tag, float size)
        {
            var b = new Beast { legLen = 0.46f, stride = 1.0f * size };
            b.root = Node(parent, "Dog", Vector3.zero);
            b.root.localScale = Vector3.one * size;
            b.body = Node(b.root, "Body", Vector3.zero);
            P(b.body, Look.Capsule, coat, new Vector3(0, 0.54f, -0.03f), new Vector3(0.23f, 0.34f, 0.25f), new Vector3(90f, 0, 0));  // barrel
            P(b.body, Look.Sphere, coat, new Vector3(0, 0.52f, 0.19f), new Vector3(0.26f, 0.33f, 0.3f));                            // deep chest
            P(b.body, Look.Sphere, coat, new Vector3(0, 0.56f, -0.25f), new Vector3(0.25f, 0.25f, 0.26f));                          // haunch
            P(b.body, Look.Capsule, coat, new Vector3(0, 0.67f, 0.33f), new Vector3(0.16f, 0.15f, 0.17f), new Vector3(-40f, 0, 0)); // neck
            b.head = Node(b.body, "Head", new Vector3(0, 0.78f, 0.42f));
            P(b.head, Look.Sphere, coat, Vector3.zero, new Vector3(0.17f, 0.17f, 0.2f));                                         // skull
            P(b.head, Look.Capsule, mask, new Vector3(0, -0.035f, 0.115f), new Vector3(0.1f, 0.085f, 0.1f), new Vector3(90f, 0, 0)); // muzzle
            P(b.head, Look.Sphere, dark, new Vector3(0, -0.02f, 0.2f), new Vector3(0.045f, 0.035f, 0.035f));                     // nose
            foreach (float x in new[] { -0.06f, 0.06f })
            {
                P(b.head, Look.Sphere, dark, new Vector3(x, 0.025f, 0.075f), new Vector3(0.022f, 0.02f, 0.016f));               // eyes
                // Drop ears: hanging down the sides of the head from the top.
                var ear = P(b.head, Look.Cube, mask, new Vector3(x * 1.45f, 0.0f, -0.01f), new Vector3(0.025f, 0.11f, 0.075f), new Vector3(0, 0, x > 0 ? 12f : -12f));
                if (tag != null && x < 0) P(ear.transform, Look.Cube, tag, new Vector3(-0.6f, 0.3f, 0.1f), new Vector3(0.8f, 0.22f, 0.4f));
            }
            int i = 0;
            foreach (float z in new[] { 0.2f, -0.25f })
                foreach (float x in new[] { -0.08f, 0.08f })
                {
                    var leg = Node(b.body, "Leg", new Vector3(x, 0.5f, z));
                    P(leg, Look.Capsule, coat, new Vector3(0, -0.07f, 0), new Vector3(0.1f, 0.15f, 0.12f));   // upper leg, into the body
                    P(leg, Look.Capsule, coat, new Vector3(0, -0.27f, 0), new Vector3(0.058f, 0.2f, 0.064f)); // slim lower leg
                    P(leg, Look.Sphere, mask, new Vector3(0, -0.46f, 0.02f), new Vector3(0.07f, 0.05f, 0.095f)); // paw
                    b.legs[i++] = leg;
                }
            b.tail = Node(b.body, "Tail", new Vector3(0, 0.6f, -0.36f));
            P(b.tail, Look.Capsule, coat, new Vector3(0, 0.09f, 0), new Vector3(0.055f, 0.11f, 0.055f));
            var tip = Node(b.tail, "Tip", new Vector3(0, 0.19f, 0));
            tip.localRotation = Quaternion.Euler(-40f, 0f, 0f); // curling over
            P(tip, Look.Capsule, coat, new Vector3(0, 0.07f, 0), new Vector3(0.045f, 0.09f, 0.045f));
            b.lieDrop = 0.37f;
            return b;
        }

        /// <summary>A cat: long low body, small round head with upright ears, a long tail.</summary>
        static Beast Cat(Transform parent, Material coat, Material dark, float size)
        {
            var b = new Beast { legLen = 0.21f, stride = 0.55f * size };
            b.root = Node(parent, "Cat", Vector3.zero);
            b.root.localScale = Vector3.one * size;
            b.body = Node(b.root, "Body", Vector3.zero);
            P(b.body, Look.Capsule, coat, new Vector3(0, 0.25f, 0f), new Vector3(0.14f, 0.23f, 0.15f), new Vector3(90f, 0, 0));
            b.head = Node(b.body, "Head", new Vector3(0, 0.33f, 0.24f));
            P(b.head, Look.Sphere, coat, Vector3.zero, new Vector3(0.11f, 0.1f, 0.1f));
            P(b.head, Look.Sphere, coat, new Vector3(0, -0.018f, 0.045f), new Vector3(0.06f, 0.045f, 0.045f)); // muzzle
            P(b.head, Look.Sphere, dark, new Vector3(0, -0.005f, 0.07f), new Vector3(0.015f, 0.012f, 0.01f));
            foreach (float x in new[] { -0.03f, 0.03f })
            {
                P(b.head, Look.Cube, coat, new Vector3(x * 1.3f, 0.05f, -0.005f), new Vector3(0.035f, 0.035f, 0.012f), new Vector3(0, 0, 45f)); // ears
                P(b.head, Look.Sphere, Look.Solid("Cat eye", new Color(0.55f, 0.6f, 0.15f), 0.85f), new Vector3(x, 0.012f, 0.045f), new Vector3(0.018f, 0.014f, 0.01f));
            }
            int i = 0;
            foreach (float z in new[] { 0.12f, -0.13f })
                foreach (float x in new[] { -0.045f, 0.045f })
                {
                    var leg = Node(b.body, "Leg", new Vector3(x, 0.22f, z));
                    P(leg, Look.Capsule, coat, new Vector3(0, -0.1f, 0), new Vector3(0.04f, 0.11f, 0.04f));
                    b.legs[i++] = leg;
                }
            b.tail = Node(b.body, "Tail", new Vector3(0, 0.28f, -0.22f));
            P(b.tail, Look.Capsule, coat, new Vector3(0, 0.15f, 0), new Vector3(0.03f, 0.16f, 0.03f));
            b.lieDrop = 0.15f;
            return b;
        }

        public void Update(float time)
        {
            foreach (var b in beasts)
            {
                var w = b.w;
                if (b.root.gameObject.activeSelf != w.active) b.root.gameObject.SetActive(w.active);
                if (!w.active) continue;
                bool lying = w.Lying || w.stopped;
                bool moving = !lying && (w.crosser ? w.OnCrossing : w.speed > 0f);
                float ground = Mathf.Max(0.01f, World.Ground(w.x, w.z));
                b.root.SetPositionAndRotation(World.ToUnity(w.x, ground, w.z), World.Yaw(w.heading));
                float ph = w.step / b.stride * Mathf.PI * 2f, s = Mathf.Sin(ph);
                if (lying)
                {
                    // Lying as street dogs do, like a sphinx: belly on the ground, front legs out ahead, the back ones
                    // folded under and out to the side; head up, looking about.
                    b.body.localPosition = new Vector3(0f, -b.lieDrop, 0f);
                    b.body.localRotation = Quaternion.identity;
                    for (int i = 0; i < 4; i++) b.legs[i].localRotation = Quaternion.Euler(i < 2 ? -84f : -80f, 0f, 0f);
                    b.tail.localRotation = Quaternion.Euler(-95f, Mathf.Sin(time * 0.5f + w.phase) * 15f, 0f);
                    b.head.localRotation = Quaternion.Euler(8f, Mathf.Sin(time * 0.23f + w.phase) * 30f, 0f);
                    continue;
                }
                b.body.localPosition = new Vector3(0f, moving ? Mathf.Abs(Mathf.Cos(ph)) * 0.025f : 0f, 0f);
                b.body.localRotation = Quaternion.Euler(moving && w.Cat ? s * 3f : 0f, 0f, 0f);
                // A trot: the diagonal pairs move together (front left with back right).
                float a = moving ? (w.Cat ? 34f : 28f) : 0f;
                b.legs[0].localRotation = Quaternion.Euler(-s * a, 0, 0);
                b.legs[3].localRotation = Quaternion.Euler(-s * a, 0, 0);
                b.legs[1].localRotation = Quaternion.Euler(s * a, 0, 0);
                b.legs[2].localRotation = Quaternion.Euler(s * a, 0, 0);
                if (w.Dog)
                {
                    // Tail carried up behind, wagging while it stands; the head turns to look up and down the road.
                    b.tail.localRotation = Quaternion.Euler(-50f, Mathf.Sin(time * (moving ? 6f : 11f) + w.phase) * (moving ? 10f : 28f), 0f);
                    b.head.localRotation = Quaternion.Euler(moving ? 6f : 0f, moving ? 0f : Mathf.Sin(time * 0.6f + w.phase) * 40f, 0f);
                }
                else
                {
                    // A cat runs with its tail out behind; standing, tail up and the head turned to the road.
                    b.tail.localRotation = Quaternion.Euler(moving ? -100f : -15f, 0f, moving ? 0f : Mathf.Sin(time * 1.3f + w.phase) * 12f);
                    b.head.localRotation = Quaternion.Euler(0f, moving ? 0f : Mathf.Sin(time * 0.8f + w.phase) * 50f, 0f);
                }
            }
        }
    }
}
