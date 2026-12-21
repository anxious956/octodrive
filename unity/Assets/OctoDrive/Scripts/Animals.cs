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
            public Walkers.Walker w; public Transform root, body, head, tail, tailMid, tailTip;
            public Transform[] legs = new Transform[4], knees = new Transform[4];
            public float legLen, stride, lieDrop;
        }

        readonly List<Beast> beasts = new List<Beast>();
        public IEnumerable<Transform> Figures { get { foreach (var b in beasts) yield return b.root; } }

        // Turkish street dogs, mostly Anatolian shepherd (Kangal) crosses: a lighter coat below, a darker saddle
        // over the back, a black mask on most. Dull, dusty colours (bright ones came out as a balloon dog).
        // { underside, saddle, mask }
        static readonly Color[][] DogCoats =
        {
            new[] { new Color(0.54f, 0.47f, 0.36f), new Color(0.33f, 0.26f, 0.18f), new Color(0.07f, 0.06f, 0.05f) }, // cream, black mask
            new[] { new Color(0.50f, 0.40f, 0.28f), new Color(0.36f, 0.27f, 0.18f), new Color(0.08f, 0.06f, 0.05f) }, // fawn
            new[] { new Color(0.40f, 0.27f, 0.15f), new Color(0.05f, 0.045f, 0.04f), new Color(0.05f, 0.045f, 0.04f) }, // black and tan
            new[] { new Color(0.30f, 0.21f, 0.14f), new Color(0.19f, 0.13f, 0.09f), new Color(0.10f, 0.07f, 0.05f) }, // brown
            new[] { new Color(0.57f, 0.55f, 0.51f), new Color(0.37f, 0.35f, 0.32f), new Color(0.22f, 0.21f, 0.2f) },  // grey and white
            new[] { new Color(0.56f, 0.51f, 0.42f), new Color(0.47f, 0.41f, 0.32f), new Color(0.30f, 0.24f, 0.17f) },  // pale
        };
        // Cats: tabby and ginger most (sarman, tekir), then black, white, grey, black-and-white. { coat, stripes }
        static readonly Color[][] CatCoats =
        {
            new[] { new Color(0.34f, 0.29f, 0.22f), new Color(0.23f, 0.19f, 0.14f) },  // brown tabby (tekir)
            new[] { new Color(0.37f, 0.36f, 0.34f), new Color(0.25f, 0.24f, 0.23f) },  // grey tabby
            new[] { new Color(0.58f, 0.34f, 0.14f), new Color(0.43f, 0.24f, 0.09f) },  // ginger (sarman)
            new[] { new Color(0.64f, 0.43f, 0.22f), new Color(0.48f, 0.31f, 0.14f) },  // pale ginger
            new[] { new Color(0.04f, 0.04f, 0.04f), new Color(0f, 0f, 0f) },          // black
            new[] { new Color(0.78f, 0.77f, 0.74f), new Color(0f, 0f, 0f) },          // white
            new[] { new Color(0.38f, 0.38f, 0.39f), new Color(0f, 0f, 0f) },          // grey
            new[] { new Color(0.06f, 0.06f, 0.06f), new Color(0.8f, 0.79f, 0.76f) },  // black and white
        };
        static readonly float[] CatOdds = { 0.18f, 0.12f, 0.2f, 0.1f, 0.12f, 0.1f, 0.08f, 0.1f }; // 60 % tabby or ginger

        public Animals(Transform parent, Walkers walkers)
        {
            var root = new GameObject("Animals").transform;
            root.SetParent(parent, false);
            var rnd = new Rng(7331);
            var dark = Look.Solid("Animal nose", new Color(0.03f, 0.03f, 0.03f), 0.6f);
            var tag = Look.Solid("Ear tag", new Color(1f, 0.8f, 0.02f), 0.35f);
            var dogMats = new Material[DogCoats.Length][];
            for (int i = 0; i < dogMats.Length; i++)
            {
                dogMats[i] = new Material[3];
                for (int k = 0; k < 3; k++) dogMats[i][k] = Look.Solid("Dog coat " + i + "." + k, DogCoats[i][k], k == 2 ? 0.08f : 0f); // fur: no sheen
            }
            var catMats = new Material[CatCoats.Length][];
            for (int i = 0; i < catMats.Length; i++)
                catMats[i] = new[] { Look.Solid("Cat coat " + i, CatCoats[i][0], 0.03f), Look.Solid("Cat marks " + i, CatCoats[i][1], 0.03f) };
            foreach (var w in walkers.all)
            {
                if (w.animal == 0) continue;
                float pick = rnd.Next(), size = 0.9f + rnd.Next() * 0.22f, tagged = rnd.Next();
                Beast b;
                if (w.Dog)
                {
                    var m = dogMats[Mathf.FloorToInt(pick * DogCoats.Length) % DogCoats.Length];
                    b = Dog(root, m[0], m[1], m[2], dark, tagged < 0.7f ? tag : null, size);
                }
                else
                {
                    int c = 0; float acc = CatOdds[0];
                    while (pick > acc && c < CatOdds.Length - 1) acc += CatOdds[++c];
                    b = Cat(root, catMats[c][0], CatCoats[c][1].maxColorComponent > 0f ? catMats[c][1] : null, c <= 3, dark, size);
                }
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

        /// <summary>A body lofted along z through rings: half-width rx, half-height ry, centre height cy at each z.
        /// a0..a1 the part of each ring (degrees from the side, 90 the top): all of it, or only the back for a saddle.</summary>
        static Mesh Loft(string name, float[] z, float[] rx, float[] ry, float[] cy, float a0 = -180f, float a1 = 180f, float grow = 0f)
        {
            const int N = 18;
            var v = new List<Vector3>(); var t = new List<int>();
            for (int k = 0; k < z.Length; k++)
                for (int i = 0; i <= N; i++)
                {
                    float a = Mathf.Lerp(a0, a1, i / (float)N) * Mathf.Deg2Rad;
                    v.Add(new Vector3(Mathf.Cos(a) * (rx[k] + grow), cy[k] + Mathf.Sin(a) * (ry[k] + grow), z[k]));
                }
            for (int k = 0; k < z.Length - 1; k++)
                for (int i = 0; i < N; i++)
                {
                    int q = k * (N + 1) + i, r = q + N + 1;
                    t.AddRange(new[] { q, q + 1, r, r, q + 1, r + 1 });
                }
            var m = new Mesh { name = name };
            m.SetVertices(v); m.SetTriangles(t, 0); m.RecalculateNormals(); m.RecalculateBounds();
            return m;
        }

        /// <summary>A flat triangle, both faces, for an ear: base along x at y=0, tip at (0, 1).</summary>
        static Mesh earMesh;
        static Mesh Ear()
        {
            if (earMesh != null) return earMesh;
            earMesh = new Mesh { name = "Ear" };
            earMesh.SetVertices(new List<Vector3> { new Vector3(-0.5f, 0, 0), new Vector3(0.5f, 0, 0), new Vector3(0, 1f, 0),
                                                   new Vector3(-0.5f, 0, 0), new Vector3(0.5f, 0, 0), new Vector3(0, 1f, 0) });
            earMesh.SetTriangles(new[] { 0, 2, 1, 3, 4, 5 }, 0);
            earMesh.RecalculateNormals(); earMesh.RecalculateBounds();
            return earMesh;
        }

        static Mesh dogBody, dogSaddle, dogMuzzle, dogTailMesh;

        /// <summary>A big street dog, 0.6 m at the shoulder, an Anatolian cross: one soft body widening forward to a
        /// deep chest, a darker saddle over the back, legs with a joint at the elbow and hock, a broad head with a
        /// short black muzzle and half-dropped ears, a thick tail in three pieces that curls over the back or round
        /// the body when it lies; the council's yellow tag in the left ear on most.</summary>
        static Beast Dog(Transform parent, Material coat, Material saddle, Material mask, Material dark, Material tag, float size)
        {
            if (dogBody == null)
            {
                float[] z = { -0.40f, -0.36f, -0.28f, -0.14f, 0.02f, 0.16f, 0.27f, 0.36f, 0.42f };
                float[] rx = { 0.02f, 0.09f, 0.125f, 0.12f, 0.125f, 0.14f, 0.13f, 0.09f, 0.02f };
                float[] ry = { 0.02f, 0.11f, 0.14f, 0.12f, 0.14f, 0.18f, 0.17f, 0.12f, 0.02f };
                float[] cy = { 0.58f, 0.58f, 0.575f, 0.585f, 0.56f, 0.53f, 0.55f, 0.6f, 0.62f };
                dogBody = Loft("Dog body", z, rx, ry, cy);
                dogSaddle = Loft("Dog saddle", new[] { -0.36f, -0.28f, -0.14f, 0.02f, 0.16f, 0.27f, 0.36f },
                    new[] { 0.09f, 0.125f, 0.12f, 0.125f, 0.14f, 0.13f, 0.09f }, new[] { 0.11f, 0.14f, 0.12f, 0.14f, 0.18f, 0.17f, 0.12f },
                    new[] { 0.58f, 0.575f, 0.585f, 0.56f, 0.53f, 0.55f, 0.6f }, -12f, 192f, 0.004f); // down the flanks too
                dogMuzzle = Loft("Dog muzzle", new[] { 0f, 0.06f, 0.12f, 0.15f, 0.16f }, new[] { 0.06f, 0.052f, 0.042f, 0.034f, 0.01f },
                    new[] { 0.055f, 0.048f, 0.04f, 0.033f, 0.01f }, new[] { 0f, -0.005f, -0.01f, -0.012f, -0.012f });
                dogTailMesh = Loft("Dog tail", new[] { 0f, 0.02f, 0.08f, 0.15f, 0.16f }, new[] { 0.01f, 0.035f, 0.04f, 0.034f, 0.01f },
                    new[] { 0.01f, 0.035f, 0.04f, 0.034f, 0.01f }, new[] { 0f, 0f, 0f, 0f, 0f });
            }
            var b = new Beast { legLen = 0.48f, stride = 1.05f * size };
            b.root = Node(parent, "Dog", Vector3.zero);
            b.root.localScale = Vector3.one * size;
            b.body = Node(b.root, "Body", Vector3.zero);
            P(b.body, dogBody, coat, Vector3.zero, Vector3.one);
            P(b.body, dogSaddle, saddle, Vector3.zero, Vector3.one);
            // The neck: thick, ruffed, rising forward from the shoulders.
            b.head = Node(b.body, "Head", new Vector3(0, 0.75f, 0.49f));
            // (The neck goes with the head, down into the chest, so it follows when the head is laid on the paws.)
            P(b.head, Look.Capsule, saddle, new Vector3(0, -0.12f, -0.09f), new Vector3(0.17f, 0.14f, 0.17f), new Vector3(-45f, 0, 0));
            P(b.head, Look.Sphere, coat, new Vector3(0, -0.19f, -0.07f), new Vector3(0.17f, 0.17f, 0.14f)); // the light throat
            P(b.head, Look.Sphere, saddle, new Vector3(0, 0.01f, -0.02f), new Vector3(0.2f, 0.18f, 0.21f)); // broad skull
            P(b.head, Look.Sphere, coat, new Vector3(0, -0.045f, -0.03f), new Vector3(0.165f, 0.1f, 0.13f)); // cheeks
            P(b.head, dogMuzzle, mask, new Vector3(0, -0.035f, 0.06f), new Vector3(1.1f, 1.1f, 0.8f));         // short broad muzzle
            P(b.head, Look.Sphere, dark, new Vector3(0, -0.035f, 0.185f), new Vector3(0.05f, 0.04f, 0.035f));  // nose
            foreach (float x in new[] { -0.06f, 0.06f })
            {
                P(b.head, Look.Sphere, dark, new Vector3(x * 0.92f, 0.025f, 0.058f), new Vector3(0.022f, 0.018f, 0.016f)); // eyes, half sunk in the skull
                // Half-dropped ears: up from the top of the skull, folding forward and out at the tip.
                var ear = Node(b.head, "Ear", new Vector3(x * 1.25f, 0.07f, -0.02f));
                ear.localRotation = Quaternion.Euler(-30f, x > 0 ? -25f : 25f, x > 0 ? -70f : 70f);
                P(ear, Ear(), mask, Vector3.zero, new Vector3(0.1f, 0.11f, 1f));
                // The council tag: a yellow plastic tab through the left ear, big enough to see from the road.
                if (tag != null && x < 0)
                    P(b.head, Look.Cube, tag, new Vector3(x * 1.9f, 0.05f, -0.01f), new Vector3(0.012f, 0.045f, 0.035f), new Vector3(0, 0, 70f));
            }
            int i = 0;
            foreach (float z in new[] { 0.2f, -0.27f })
                foreach (float x in new[] { -0.085f, 0.085f })
                {
                    bool front = z > 0f;
                    var leg = Node(b.body, "Leg", new Vector3(x, 0.52f, z));
                    // Upper leg (shoulder, or a thick thigh behind) into the body, then the joint.
                    P(leg, Look.Capsule, front ? coat : saddle, new Vector3(0, -0.08f, front ? 0f : -0.01f), front ? new Vector3(0.1f, 0.15f, 0.12f) : new Vector3(0.12f, 0.17f, 0.16f));
                    var knee = Node(leg, "Joint", new Vector3(0, -0.24f, 0));
                    P(knee, Look.Capsule, coat, new Vector3(0, -0.11f, 0), new Vector3(0.078f, 0.14f, 0.085f)); // lower leg
                    P(knee, Look.Sphere, coat, new Vector3(0, -0.235f, 0.03f), new Vector3(0.09f, 0.06f, 0.115f)); // paw
                    b.legs[i] = leg; b.knees[i] = knee; i++;
                }
            // The tail: thick, in three pieces, carried up and curled over the back.
            b.tail = Node(b.body, "Tail", new Vector3(0, 0.62f, -0.37f));
            P(b.tail, dogTailMesh, saddle, Vector3.zero, Vector3.one);
            b.tailMid = Node(b.tail, "Tail mid", new Vector3(0, 0, 0.14f));
            P(b.tailMid, dogTailMesh, saddle, Vector3.zero, new Vector3(0.9f, 0.9f, 1f));
            b.tailTip = Node(b.tailMid, "Tail tip", new Vector3(0, 0, 0.14f));
            P(b.tailTip, dogTailMesh, coat, Vector3.zero, new Vector3(0.75f, 0.75f, 0.9f));
            b.lieDrop = 0.31f;
            return b;
        }

        static Mesh catSpine, catBand;

        /// <summary>A cat: long low body, small round head with upright ears, a long tail.</summary>
        static Beast Cat(Transform parent, Material coat, Material marks, bool striped, Material dark, float size)
        {
            var b = new Beast { legLen = 0.21f, stride = 0.55f * size };
            b.root = Node(parent, "Cat", Vector3.zero);
            b.root.localScale = Vector3.one * size;
            b.body = Node(b.root, "Body", Vector3.zero);
            P(b.body, Look.Capsule, coat, new Vector3(0, 0.25f, 0f), new Vector3(0.14f, 0.23f, 0.15f), new Vector3(90f, 0, 0));
            if (marks != null && striped)
            {
                // A tabby: a darker line down the spine, and short bands from it part way down the sides, over the
                // top half only (whole rings round it read as a zebra).
                if (catSpine == null)
                {
                    catSpine = Loft("Cat spine", new[] { -0.19f, -0.16f, 0.1f, 0.14f }, new[] { 0.073f, 0.073f, 0.073f, 0.073f },
                        new[] { 0.078f, 0.078f, 0.078f, 0.078f }, new[] { 0.25f, 0.25f, 0.25f, 0.25f }, 72f, 108f, 0.002f);
                    catBand = Loft("Cat band", new[] { -0.007f, 0.007f }, new[] { 0.072f, 0.072f }, new[] { 0.077f, 0.077f },
                        new[] { 0.25f, 0.25f }, 28f, 152f, 0.001f);
                }
                P(b.body, catSpine, marks, Vector3.zero, Vector3.one);
                for (int k = 0; k < 6; k++)
                    P(b.body, catBand, marks, new Vector3(0, 0, -0.13f + k * 0.042f), Vector3.one, new Vector3(0, 0, (k % 2 == 0 ? 6f : -6f)));
            }
            else if (marks != null) // black and white: a white chest and belly
                P(b.body, Look.Sphere, marks, new Vector3(0, 0.215f, 0.08f), new Vector3(0.11f, 0.1f, 0.2f));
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
                    P(leg, Look.Capsule, coat, new Vector3(0, -0.03f, z < 0f ? -0.01f : 0f), z < 0f ? new Vector3(0.065f, 0.09f, 0.085f) : new Vector3(0.055f, 0.08f, 0.06f)); // thigh, shoulder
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
                    if (w.Cat)
                    {
                        b.body.localRotation = Quaternion.identity;
                        for (int i = 0; i < 4; i++) b.legs[i].localRotation = Quaternion.Euler(i < 2 ? -84f : -80f, 0f, 0f);
                        b.tail.localRotation = Quaternion.Euler(-95f, Mathf.Sin(time * 0.5f + w.phase) * 15f, 0f);
                        continue;
                    }
                    b.body.localRotation = Quaternion.Euler(-3f, 0f, 0f);
                    // Front legs: the elbow back on the ground, the forearms out flat ahead.
                    for (int i = 0; i < 2; i++) { b.legs[i].localRotation = Quaternion.Euler(47f, 0f, 0f); b.knees[i].localRotation = Quaternion.Euler(-137f, 0f, 0f); }
                    // Back legs folded under, the thighs splayed out a little, the hocks flat behind.
                    for (int i = 2; i < 4; i++)
                    {
                        b.legs[i].localRotation = Quaternion.Euler(-70f, 0f, i == 2 ? -8f : 8f);
                        b.knees[i].localRotation = Quaternion.Euler(150f, 0f, 0f);
                    }
                    // The tail down behind and round along one side.
                    b.tail.localRotation = Quaternion.Euler(160f, 0f, 0f);
                    b.tailMid.localRotation = Quaternion.Euler(0f, 85f, 0f);
                    b.tailTip.localRotation = Quaternion.Euler(0f, 80f + Mathf.Sin(time * 0.4f + w.phase) * 8f, 0f);
                    // Half of them dozing, the head laid on the paws; the rest with the head up, looking about.
                    bool dozing = Mathf.Sin(time * 0.02f + w.phase * 3f) > 0f;
                    b.head.localPosition = dozing ? new Vector3(0f, 0.49f, 0.58f) : new Vector3(0f, 0.75f, 0.47f);
                    b.head.localRotation = dozing ? Quaternion.Euler(12f, 0f, 0f) : Quaternion.Euler(8f, Mathf.Sin(time * 0.23f + w.phase) * 30f, 0f);
                    continue;
                }
                b.body.localPosition = new Vector3(0f, moving ? Mathf.Abs(Mathf.Cos(ph)) * 0.025f : 0f, 0f);
                if (w.Dog) b.head.localPosition = new Vector3(0f, 0.75f, 0.49f);
                b.body.localRotation = Quaternion.Euler(moving && w.Cat ? s * 3f : 0f, 0f, 0f);
                // A trot: the diagonal pairs move together (front left with back right).
                float a = moving ? (w.Cat ? 34f : 28f) : 0f;
                // (A dog's hind leg is angled: the thigh forward, the hock back; a cat's legs stay straight.)
                float hip = w.Dog ? -14f : 0f;
                b.legs[0].localRotation = Quaternion.Euler(-s * a, 0, 0);
                b.legs[3].localRotation = Quaternion.Euler(-s * a + hip, 0, 0);
                b.legs[1].localRotation = Quaternion.Euler(s * a, 0, 0);
                b.legs[2].localRotation = Quaternion.Euler(s * a + hip, 0, 0);
                if (w.Dog)
                {
                    // Tail carried up behind, wagging while it stands; the head turns to look up and down the road.
                    // The lower legs: the front ones bend back as they lift.
                    b.knees[0].localRotation = Quaternion.Euler(moving ? -Mathf.Max(0f, s) * 30f : 0f, 0, 0);
                    b.knees[1].localRotation = Quaternion.Euler(moving ? -Mathf.Max(0f, -s) * 30f : 0f, 0, 0);
                    b.knees[3].localRotation = Quaternion.Euler(28f + (moving ? Mathf.Max(0f, s) * 20f : 0f), 0, 0);
                    b.knees[2].localRotation = Quaternion.Euler(28f + (moving ? Mathf.Max(0f, -s) * 20f : 0f), 0, 0);
                    // The tail up and curled over the back, wagging (its pieces lie along +z: -135 aims it back and up).
                    b.tail.localRotation = Quaternion.Euler(-135f, Mathf.Sin(time * (moving ? 6f : 11f) + w.phase) * (moving ? 10f : 28f), 0f);
                    b.tailMid.localRotation = Quaternion.Euler(-55f, 0f, 0f);
                    b.tailTip.localRotation = Quaternion.Euler(-50f, 0f, 0f);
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
