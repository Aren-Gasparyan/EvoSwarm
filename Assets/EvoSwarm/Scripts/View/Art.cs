using System.Collections.Generic;
using EvoSwarm.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace EvoSwarm.View
{
    /// <summary>
    /// Вся графика строится кодом: низкополигональные сетки и материалы.
    /// Чтобы подставить свою модель, положи префаб в Resources/EvoSwarm/Models
    /// с именем Ballista1, Mortar3, Wall1, Rock, Base и т. п.
    /// </summary>
    public static class Art
    {
        public static readonly Color Ink = Hex("10161F"), Panel = Hex("18212D"), Line = Hex("2C3A4B"), Text = Hex("E9EEF4"),
            Muted = Hex("94A3B5"), Accent = Hex("FFB84D"), Good = Hex("7BD88F"), Bad = Hex("FF6B6B"),
            Ground1 = Hex("3B564F"), Ground2 = Hex("415E56"), Border = Hex("2B3E3A"), Stone = Hex("8A94A0"), Wood = Hex("9A6B43"), Metal = Hex("5B6675");

        /// <summary>Цвета генов: здоровье, скорость, защита от четырёх видов урона. Одни и те же в интерфейсе и на врагах.</summary>
        public static readonly Color[] Gene = { Hex("7BD88F"), Hex("FFE066"), Hex("D9C7A0"), Hex("FF7A45"), Hex("6FD3FF"), Hex("C99BFF") };
        public static Color TowerColor(TowerType t) => t == TowerType.Wall ? Stone : Gene[2 + (int)Balance.Stats(t, 1).Type];
        public static Color DamageColor(DamageType t) => Gene[2 + (int)t];

        public static Color Hex(string h)
        {
            ColorUtility.TryParseHtmlString("#" + h, out var c);
            return c;
        }

        // ----- Материалы -----
        private static readonly Dictionary<Color, Material> Lit = new Dictionary<Color, Material>();
        private static readonly Dictionary<Color, Material> Glow = new Dictionary<Color, Material>();
        private static Material _fade;

        public static string LitShader => GraphicsSettings.currentRenderPipeline != null ? "Universal Render Pipeline/Lit" : "Standard";

        private static Material Template(string name)
        {
            var m = Resources.Load<Material>("EvoSwarm/" + name);
            return m != null ? new Material(m) : new Material(Shader.Find(LitShader));
        }

        public static Material Solid(Color c)
        {
            if (Lit.TryGetValue(c, out var m) && m != null) return m;
            m = Template("Lit");
            m.color = c;
            return Lit[c] = m;
        }

        public static Material Shine(Color c)
        {
            if (Glow.TryGetValue(c, out var m) && m != null) return m;
            m = Template("Glow");
            m.color = c * .45f; // иначе свечение вместе со светом сцены уходит в белый
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", c * .7f);
            return Glow[c] = m;
        }

        /// <summary>Гладкая блестящая вода. Материал отдельный, его удаляет тот, кто создал.</summary>
        public static Material Wet(Color c)
        {
            var m = Template("Lit");
            m.color = c;
            m.SetFloat(m.HasProperty("_Smoothness") ? "_Smoothness" : "_Glossiness", .72f);
            return m;
        }

        /// <summary>Полупрозрачный материал без освещения: линии, круги, вспышки.</summary>
        public static Material Fade => _fade != null ? _fade : _fade = new Material(Shader.Find("Sprites/Default"));

        // ----- Сетки -----
        private static readonly Dictionary<string, Mesh> Meshes = new Dictionary<string, Mesh>();

        private static Mesh Build(string key, List<Vector3> v) => Meshes[key] = Flat(key, v);

        /// <summary>Сетка из отдельных треугольников. В общий кеш не попадает.</summary>
        public static Mesh Flat(string name, List<Vector3> v)
        {
            // Вершины не общие, поэтому грани плоские — тот самый низкополигональный вид.
            var tris = new int[v.Count];
            for (int i = 0; i < tris.Length; i++) tris[i] = i;
            var m = new Mesh { name = name };
            if (v.Count > 65000) m.indexFormat = IndexFormat.UInt32;
            m.SetVertices(v);
            m.SetTriangles(tris, 0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        /// <summary>
        /// Склеивает неподвижные детали с одинаковым материалом в одну сетку:
        /// вместо полутора тысяч объектов остаётся десяток.
        /// </summary>
        public static List<Mesh> Merge(Transform root)
        {
            var groups = new Dictionary<Material, List<Vector3>>();
            foreach (var f in root.GetComponentsInChildren<MeshFilter>())
            {
                var mat = f.GetComponent<Renderer>().sharedMaterial;
                if (!groups.TryGetValue(mat, out var list)) groups[mat] = list = new List<Vector3>();
                var verts = f.sharedMesh.vertices;
                foreach (int i in f.sharedMesh.triangles) list.Add(root.InverseTransformPoint(f.transform.TransformPoint(verts[i])));
            }
            for (int i = root.childCount - 1; i >= 0; i--)
            {
                root.GetChild(i).gameObject.SetActive(false);
                Object.Destroy(root.GetChild(i).gameObject);
            }
            var made = new List<Mesh>();
            foreach (var g in groups)
            {
                var m = Flat("merged", g.Value);
                made.Add(m);
                Part(root, m, g.Key, Vector3.zero, Vector3.one);
            }
            return made;
        }

        /// <summary>Усечённая пирамида на n-угольнике: радиусы r0 снизу и r1 сверху, высота h, низ в нуле.</summary>
        public static Mesh Prism(int n, float r0, float r1, float h)
        {
            string key = $"p{n}_{r0:0.000}_{r1:0.000}_{h:0.000}";
            if (Meshes.TryGetValue(key, out var m) && m != null) return m;
            var v = new List<Vector3>();
            float shift = n == 4 ? Mathf.PI / 4 : 0;
            for (int i = 0; i < n; i++)
            {
                float a = shift + i * 2 * Mathf.PI / n, b = shift + (i + 1) * 2 * Mathf.PI / n;
                Vector3 p0 = new Vector3(Mathf.Cos(a) * r0, 0, Mathf.Sin(a) * r0), p1 = new Vector3(Mathf.Cos(b) * r0, 0, Mathf.Sin(b) * r0);
                Vector3 q0 = new Vector3(Mathf.Cos(a) * r1, h, Mathf.Sin(a) * r1), q1 = new Vector3(Mathf.Cos(b) * r1, h, Mathf.Sin(b) * r1);
                if (r0 > 0) { v.Add(p0); v.Add(q0); v.Add(p1); }
                if (r1 > 0) { v.Add(p1); v.Add(q0); v.Add(q1); }
                if (r1 > 0) { v.Add(new Vector3(0, h, 0)); v.Add(q1); v.Add(q0); }
                if (r0 > 0) { v.Add(Vector3.zero); v.Add(p0); v.Add(p1); }
            }
            return Build(key, v);
        }

        /// <summary>Многогранник, близкий к шару; noise > 0 даёт камень.</summary>
        public static Mesh Ball(int seed, float noise)
        {
            string key = $"b{seed}_{noise:0.00}";
            if (Meshes.TryGetValue(key, out var m) && m != null) return m;
            float t = (1 + Mathf.Sqrt(5)) / 2;
            var p = new[]
            {
                new Vector3(-1, t, 0), new Vector3(1, t, 0), new Vector3(-1, -t, 0), new Vector3(1, -t, 0),
                new Vector3(0, -1, t), new Vector3(0, 1, t), new Vector3(0, -1, -t), new Vector3(0, 1, -t),
                new Vector3(t, 0, -1), new Vector3(t, 0, 1), new Vector3(-t, 0, -1), new Vector3(-t, 0, 1)
            };
            int[] f =
            {
                0,11,5, 0,5,1, 0,1,7, 0,7,10, 0,10,11, 1,5,9, 5,11,4, 11,10,2, 10,7,6, 7,1,8,
                3,9,4, 3,4,2, 3,2,6, 3,6,8, 3,8,9, 4,9,5, 2,4,11, 6,2,10, 8,6,7, 9,8,1
            };
            var v = new List<Vector3>();
            for (int i = 0; i < f.Length; i += 3)
            {
                Vector3 a = p[f[i]].normalized, b = p[f[i + 1]].normalized, c = p[f[i + 2]].normalized;
                Vector3 ab = (a + b).normalized, bc = (b + c).normalized, ca = (c + a).normalized;
                v.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
            }
            if (noise > 0)
                for (int i = 0; i < v.Count; i++)
                {
                    Vector3 q = v[i] * 1.7f + Vector3.one * (seed * 3.1f + 20f);
                    v[i] *= 1 - noise + 2 * noise * Mathf.PerlinNoise(q.x + q.z, q.y - q.z);
                }
            return Build(key, v);
        }

        /// <summary>Шар, вывернутый наизнанку: чуть больше тела, он виден только по краю и даёт контур.</summary>
        public static Mesh Shell()
        {
            if (Meshes.TryGetValue("shell", out var m) && m != null) return m;
            var v = new List<Vector3>(Ball(0, 0).vertices);
            for (int i = 0; i < v.Count; i += 3) { var t = v[i]; v[i] = v[i + 1]; v[i + 1] = t; }
            return Build("shell", v);
        }

        public static Mesh Quad()
        {
            if (Meshes.TryGetValue("quad", out var m) && m != null) return m;
            m = new Mesh { name = "quad" };
            m.vertices = new[] { new Vector3(-.5f, 0, -.5f), new Vector3(-.5f, 0, .5f), new Vector3(.5f, 0, .5f), new Vector3(.5f, 0, -.5f) };
            m.uv = new[] { Vector2.zero, Vector2.up, Vector2.one, Vector2.right };
            m.colors = new[] { Color.white, Color.white, Color.white, Color.white };
            m.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            m.RecalculateNormals();
            return Meshes["quad"] = m;
        }

        public static Mesh Disc()
        {
            if (Meshes.TryGetValue("disc", out var m) && m != null) return m;
            const int n = 48;
            var v = new Vector3[n + 1]; var c = new Color[n + 1]; var t = new int[n * 3];
            c[0] = Color.white;
            for (int i = 0; i < n; i++)
            {
                float a = i * 2 * Mathf.PI / n;
                v[i + 1] = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)); c[i + 1] = Color.white;
                t[3 * i] = 0; t[3 * i + 1] = (i + 1) % n + 1; t[3 * i + 2] = i + 1;
            }
            m = new Mesh { name = "disc", vertices = v, colors = c, triangles = t, uv = new Vector2[n + 1] };
            m.RecalculateNormals();
            return Meshes["disc"] = m;
        }

        public static Mesh Ring()
        {
            if (Meshes.TryGetValue("ring", out var m) && m != null) return m;
            const int n = 64;
            var v = new Vector3[n * 2]; var c = new Color[n * 2]; var t = new int[n * 6];
            for (int i = 0; i < n; i++)
            {
                float a = i * 2 * Mathf.PI / n;
                var d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                v[2 * i] = d * .975f; v[2 * i + 1] = d; c[2 * i] = c[2 * i + 1] = Color.white;
                int j = (i + 1) % n;
                int[] q = { 2 * i, 2 * j, 2 * j + 1, 2 * i, 2 * j + 1, 2 * i + 1 };
                for (int k = 0; k < 6; k++) t[6 * i + k] = q[k];
            }
            m = new Mesh { name = "ring", vertices = v, colors = c, triangles = t, uv = new Vector2[n * 2] };
            m.RecalculateNormals();
            return Meshes["ring"] = m;
        }

        /// <summary>Стрелка, бегущая по маршруту; остриё смотрит вдоль +Z.</summary>
        public static Mesh Arrow()
        {
            if (Meshes.TryGetValue("arrow", out var m) && m != null) return m;
            m = new Mesh
            {
                name = "arrow",
                vertices = new[]
                {
                    new Vector3(0, 0, .16f), new Vector3(.17f, 0, -.05f), new Vector3(.17f, 0, -.14f),
                    new Vector3(0, 0, .05f), new Vector3(-.17f, 0, -.14f), new Vector3(-.17f, 0, -.05f)
                },
                colors = new[] { Color.white, Color.white, Color.white, Color.white, Color.white, Color.white },
                uv = new Vector2[6],
                triangles = new[] { 0, 1, 3, 1, 2, 3, 0, 3, 5, 3, 4, 5 }
            };
            m.RecalculateNormals();
            return Meshes["arrow"] = m;
        }

        // ----- Сборка моделей -----
        public static Transform Node(string name, Transform parent, Vector3 pos = default)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = pos;
            return t;
        }

        public static Transform Part(Transform parent, Mesh mesh, Material mat, Vector3 pos, Vector3 scale, Vector3 euler = default, bool shadows = true)
        {
            var go = new GameObject(mesh.name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            go.transform.localEulerAngles = euler;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            r.receiveShadows = shadows;
            return go.transform;
        }

        public static Transform Box(Transform p, Color c, Vector3 pos, Vector3 size, Vector3 euler = default) =>
            Part(p, Prism(4, 0.7071f, 0.7071f, 1f), Solid(c), pos - Quaternion.Euler(euler) * new Vector3(0, size.y / 2, 0), size, euler);

        public static bool TryPrefab(string name, Transform parent)
        {
            var prefab = Resources.Load<GameObject>("EvoSwarm/Models/" + name);
            if (prefab == null) return false;
            Object.Instantiate(prefab, parent, false);
            return true;
        }

        /// <summary>Модель башни. Возвращает узел, который поворачивается за целью (или null).</summary>
        public static Transform Tower(TowerType type, int level, Transform root)
        {
            if (TryPrefab(type.ToString() + level, root)) return null;
            Color c = TowerColor(type);
            float h = 0.34f + 0.10f * (level - 1);
            if (type == TowerType.Wall)
            {
                Part(root, Prism(4, 0.64f, 0.60f, 0.42f), Solid(Stone), Vector3.zero, Vector3.one);
                for (int i = 0; i < 4; i++)
                    Box(root, Stone * 1.12f, new Vector3(i % 2 == 0 ? -.28f : .28f, 0.50f, i < 2 ? -.28f : .28f), new Vector3(.24f, .18f, .24f));
                return null;
            }
            Part(root, Prism(8, 0.46f, 0.42f, 0.14f), Solid(Metal), Vector3.zero, Vector3.one);
            Part(root, Prism(8, 0.36f, 0.28f, h), Solid(Stone), new Vector3(0, .14f, 0), Vector3.one);
            for (int l = 1; l < level; l++)
                Part(root, Prism(8, 0.385f, 0.385f, 0.045f), l < 3 ? Shine(c) : Shine(Accent), new Vector3(0, .1f + .105f * l, 0), Vector3.one);
            for (int i = 0; i < 4; i++)
                Box(root, Stone * .92f, Quaternion.Euler(0, 45 + i * 90, 0) * new Vector3(0, .10f, .40f), new Vector3(.2f, .2f, .16f), new Vector3(0, 45 + i * 90, 0));
            var head = Node("head", root, new Vector3(0, .14f + h, 0));
            switch (type)
            {
                case TowerType.Ballista:
                    Part(head, Prism(6, .18f, .14f, .12f), Solid(Wood), Vector3.zero, Vector3.one);
                    Box(head, Wood, new Vector3(0, .19f, .03f), new Vector3(.12f, .10f, .58f));
                    Box(head, c, new Vector3(-.17f, .235f, .17f), new Vector3(.38f, .07f, .07f), new Vector3(0, -25, 0));
                    Box(head, c, new Vector3(.17f, .235f, .17f), new Vector3(.38f, .07f, .07f), new Vector3(0, 25, 0));
                    Part(head, Prism(4, .055f, 0, .16f), Shine(c), new Vector3(0, .19f, .325f), Vector3.one, new Vector3(90, 0, 0));
                    break;
                case TowerType.Mortar:
                    Part(head, Prism(8, .25f, .23f, .10f), Solid(Metal), Vector3.zero, Vector3.one);
                    Part(head, Prism(8, .15f + .02f * level, .19f + .02f * level, .5f), Solid(Metal * .8f), new Vector3(0, .08f, -.08f), Vector3.one, new Vector3(38, 0, 0));
                    Part(head, Prism(8, .13f, .13f, .02f), Shine(c), new Vector3(0, .475f, .235f), Vector3.one, new Vector3(38, 0, 0));
                    break;
                case TowerType.Frost:
                    for (int i = 0; i < 3 + level; i++)
                    {
                        float a = i * 360f / (3 + level);
                        Part(head, Prism(5, .08f, 0, .34f), Solid(c), Quaternion.Euler(0, a, 0) * new Vector3(0, 0, .13f), Vector3.one, new Vector3(24, a, 0));
                    }
                    Part(head, Prism(6, .13f, 0, .52f + .06f * level), Shine(c), Vector3.zero, Vector3.one);
                    break;
                case TowerType.Tesla:
                    for (int i = 0; i < 3; i++)
                        Part(head, Prism(8, .2f - .04f * i, .2f - .04f * i, .05f), Solid(Metal), new Vector3(0, .04f + .13f * i, 0), Vector3.one);
                    Part(head, Prism(6, .06f, .05f, .45f), Solid(Wood), Vector3.zero, Vector3.one);
                    Part(head, Ball(0, 0), Shine(c), new Vector3(0, .55f, 0), Vector3.one * (.13f + .02f * level));
                    break;
            }
            return head;
        }

        public static void Rock(Transform root, Theme th, int seed)
        {
            if (TryPrefab("Rock", root)) return;
            var rng = new Rng(seed);
            int n = rng.Range(2, 5);
            for (int i = 0; i < n; i++)
            {
                float s = i == 0 ? rng.Range(.31f, .375f) : rng.Range(.10f, .155f);
                // Мелкие камни стоят по кругу у края клетки, чтобы не сливаться с большим и не вылезать к соседям.
                var pos = i == 0 ? new Vector3(0, s * .45f, 0) : Quaternion.Euler(0, 45 + i * 90 + rng.Range(-14f, 14f), 0) * new Vector3(0, s * .4f, .36f);
                float tall = s * rng.Range(.8f, 1.3f);
                var turn = new Vector3(0, rng.Range(0, 8) * 45, 0);
                int shape = 1 + rng.Range(0, 5);
                Part(root, Ball(shape, .28f), Solid(Shade(th.Rock, rng)), pos, new Vector3(s, tall, s), turn);
                if (i == 0 && th.Air == Ambience.Snow)
                    Part(root, Ball(shape, .28f), Solid(Snow), pos + Vector3.up * tall * .74f, new Vector3(s * .84f, tall * .42f, s * .84f), turn + new Vector3(0, 67, 0));
                else if (i == 0 && rng.Value() < .5f)
                    Part(root, Ball(shape, .28f), Solid(th.Grass), pos + Vector3.up * tall * 0.74f, new Vector3(s * .7f, tall * .42f, s * .7f), turn + new Vector3(0, 67, 0));
            }
        }

        public static readonly Color Snow = Hex("E8F1F7");
        /// <summary>Цвет вида врага в интерфейсе.</summary>
        public static readonly Color[] Kind = { Hex("E8323C"), Hex("1FB0FF"), Hex("FF9A00"), Hex("C42BE0"), Hex("F4FBF0") };
        /// <summary>Контур и ноги врагов: почти чёрный читается на любой земле.</summary>
        private static readonly Color Rim = Hex("141019");

        /// <summary>Немного разные оттенки одного цвета; их всего четыре, чтобы материалов было мало.</summary>
        public static Color Shade(Color c, Rng rng, float step = .05f)
        {
            float k = 1 + step * (rng.Range(0, 4) - 1.5f);
            return new Color(c.r * k, c.g * k, c.b * k, 1);
        }

        public static void Tree(Transform root, Theme th, Rng rng)
        {
            root.localScale = Vector3.one * rng.Range(.75f, 1.3f);
            root.localEulerAngles = new Vector3(rng.Range(-4f, 4f), rng.Range(0f, 360f), rng.Range(-4f, 4f));
            var leaf = Solid(Shade(rng.Value() < .5f ? th.Leaf1 : th.Leaf2, rng));
            Part(root, Prism(5, .08f, .05f, .5f), Solid(Wood * .8f), Vector3.zero, Vector3.one);
            if (th.Round)
            {
                Part(root, Ball(2, .2f), leaf, new Vector3(0, .82f, 0), new Vector3(.42f, .46f, .42f));
                Part(root, Ball(3, .2f), leaf, new Vector3(.24f, .62f, .08f), Vector3.one * .27f);
                Part(root, Ball(4, .2f), leaf, new Vector3(-.2f, .66f, -.1f), Vector3.one * .25f);
                return;
            }
            for (int i = 0; i < 3; i++)
            {
                var at = new Vector3(0, .28f + .27f * i, 0);
                var turn = new Vector3(0, i * 25, 0);
                Part(root, Prism(7, .40f - .09f * i, 0, .5f), leaf, at, Vector3.one, turn);
                if (th.Air == Ambience.Snow) Part(root, Prism(7, (.40f - .09f * i) * .62f + .03f, 0, .37f), Solid(Snow), at + Vector3.up * .19f, Vector3.one, turn);
            }
        }

        public static void Bush(Transform root, Theme th, Rng rng)
        {
            var leaf = Solid(Shade(th.Leaf2, rng));
            float s = rng.Range(.16f, .26f);
            Part(root, Ball(2, .2f), leaf, new Vector3(0, s * .6f, 0), new Vector3(s, s * .8f, s));
            Part(root, Ball(3, .2f), leaf, new Vector3(s * .9f, s * .45f, s * .3f), Vector3.one * s * .7f);
            if (rng.Value() < .5f)
                for (int i = 0; i < 4; i++)
                    Part(root, Ball(0, 0), Solid(th.Flower2), Quaternion.Euler(0, i * 90, 0) * new Vector3(s * .45f, s * 1.32f, 0), Vector3.one * .035f);
        }

        public static void Pebbles(Transform root, Theme th, Rng rng)
        {
            for (int i = 0; i < 3; i++)
            {
                float s = rng.Range(.06f, .13f);
                Part(root, Ball(1 + i, .28f), Solid(Shade(th.Rock, rng)), Quaternion.Euler(0, i * 120 + rng.Range(-20f, 20f), 0) * new Vector3(0, s * .4f, .2f), new Vector3(s, s * .8f, s));
            }
        }

        /// <summary>Пучок травы, иногда с цветком.</summary>
        public static void Tuft(Transform root, Theme th, Rng rng, bool flower)
        {
            var blade = Solid(Color.Lerp(th.Ground2, th.Leaf2, .55f));
            for (int i = 0; i < 4; i++)
                Part(root, Prism(3, .035f, 0, rng.Range(.12f, .2f)), blade, new Vector3(rng.Range(-.09f, .09f), 0, rng.Range(-.09f, .09f)), Vector3.one, new Vector3(rng.Range(-18f, 18f), i * 80, rng.Range(-18f, 18f)), false);
            if (!flower) return;
            float stem = rng.Range(.15f, .24f);
            Part(root, Prism(3, .012f, .012f, .2f), blade, Vector3.zero, new Vector3(1, stem / .2f, 1), default, false);
            Part(root, Prism(5, .02f, .055f, .04f), Solid(rng.Value() < .5f ? th.Flower1 : th.Flower2), new Vector3(0, stem - .01f, 0), Vector3.one, default, false);
        }

        public static Transform Portal(Transform root)
        {
            Part(root, Prism(8, .5f, .46f, .08f), Solid(Ink), Vector3.zero, Vector3.one);
            for (int i = 0; i < 6; i++)
                Part(root, Prism(4, .08f, .03f, .5f), Solid(Hex("5A3D6E")), Quaternion.Euler(0, i * 60, 0) * new Vector3(0, .05f, .36f), Vector3.one, new Vector3(9, i * 60, 0));
            var swirl = Node("swirl", root, new Vector3(0, .12f, 0));
            for (int i = 0; i < 3; i++) Part(swirl, Prism(3, .36f - .1f * i, .34f - .1f * i, .03f), Shine(Hex("D45BFF")), new Vector3(0, .03f * i, 0), Vector3.one, new Vector3(0, i * 40, 0), false);
            return swirl;
        }

        public static Transform BaseCore(Transform root)
        {
            if (TryPrefab("Base", root)) return null;
            Part(root, Prism(8, .5f, .46f, .16f), Solid(Metal), Vector3.zero, Vector3.one);
            for (int i = 0; i < 4; i++)
            {
                var q = Quaternion.Euler(0, 45 + i * 90, 0);
                Part(root, Prism(6, .1f, .08f, .5f), Solid(Stone), q * new Vector3(0, .12f, .38f), Vector3.one);
                Part(root, Prism(6, .12f, 0, .18f), Solid(Accent), q * new Vector3(0, .12f, .38f) + Vector3.up * .5f, Vector3.one);
            }
            var core = Node("core", root, new Vector3(0, .62f, 0));
            Part(core, Prism(6, 0, .18f, .24f), Shine(Accent), new Vector3(0, -.24f, 0), Vector3.one);
            Part(core, Prism(6, .18f, 0, .3f), Shine(Accent), Vector3.zero, Vector3.one);
            return core;
        }

        public sealed class EnemyModel { public Transform Pivot, Body; public Transform[] Legs, Wings; }

        /// <summary>
        /// Цвет тела показывает вид врага, тёмный контур отделяет его от земли. Остальное — отражение генома:
        /// живучие крупнее, быстрые вытянуты и с плавниками, устойчивые носят пластины цвета своей защиты.
        /// </summary>
        public static EnemyModel Enemy(Genome g, bool elite, Transform root)
        {
            Color main = Kind[(int)g.Kind];
            bool flyer = g.Kind == EnemyKind.Flyer, digger = g.Kind == EnemyKind.Digger;
            float size = (.19f + .20f * g.W[Genome.Health]) * (elite ? 1.7f : 1f) * (flyer ? .82f : 1f);
            float stretch = 1f + 1.1f * g.W[Genome.Speed];
            var pivot = Node("pivot", root);
            var body = Node("body", pivot, new Vector3(0, size * (digger ? 1.0f : 1.15f), 0));
            var hull = new Vector3(size, size * .85f, size * stretch);
            float rim = elite ? .05f : .034f;
            Part(body, Ball(0, 0), Solid(main), Vector3.zero, hull);
            Part(body, Shell(), Solid(Rim), Vector3.zero, hull + Vector3.one * rim, default, false);
            float eyeUp = digger ? .52f : .3f, eyeZ = digger ? .55f : .78f;
            for (int s = -1; s <= 1; s += 2)
            {
                Part(body, Ball(0, 0), Solid(g.Kind == EnemyKind.Healer ? Hex("2FB56B") : Color.white), new Vector3(s * size * .42f, size * eyeUp, size * stretch * eyeZ), Vector3.one * size * .24f);
                Part(body, Ball(0, 0), Solid(Ink), new Vector3(s * size * .44f, size * (eyeUp + .02f), size * stretch * eyeZ + size * .15f), Vector3.one * size * .13f);
            }
            if (g.W[Genome.Speed] > .2f && !flyer)
                Part(body, Prism(3, size * .4f, 0, size * 1.2f), Solid(Gene[1]), new Vector3(0, size * .4f, -size * stretch * .4f), new Vector3(.35f, 1, 1), new Vector3(-55, 0, 0));
            for (int r = 0; r < 4; r++)
            {
                float w = g.W[2 + r];
                if (w < .14f) continue;
                float a = -60 + r * 40;
                float k = size * (.5f + w);
                Part(body, Prism(5, k * .74f, k * .46f, k * .42f), Solid(Gene[2 + r]), Quaternion.Euler(0, 0, a) * new Vector3(0, size * .74f, 0), Vector3.one, new Vector3(0, 0, a));
            }
            if (elite)
                for (int i = 0; i < 5; i++)
                    Part(body, Prism(4, size * .12f, 0, size * .5f), Shine(Accent), Quaternion.Euler(0, i * 72, 0) * new Vector3(0, size * .75f, size * .3f), Vector3.one, new Vector3(15, i * 72, 0));

            var model = new EnemyModel { Pivot = pivot, Body = body, Legs = new Transform[flyer ? 0 : 6], Wings = new Transform[flyer ? 2 : 0] };
            switch (g.Kind)
            {
                case EnemyKind.Flyer:
                    for (int s = 0; s < 2; s++)
                    {
                        float side = s == 0 ? -1 : 1;
                        var wing = model.Wings[s] = Node("wing", body, new Vector3(side * size * .55f, size * .45f, 0));
                        Part(wing, Prism(3, size * 1.25f, size * 1.1f, size * .07f), Solid(Hex("EAF7FF")), new Vector3(side * size * 1.0f, 0, -size * .15f), new Vector3(1, 1, .62f), new Vector3(0, s == 0 ? 60 : 0, 0));
                    }
                    Part(body, Prism(4, size * .16f, 0, size * .9f), Solid(Kind[1] * .8f), new Vector3(0, 0, -size * stretch * .75f), Vector3.one, new Vector3(-95, 0, 0));
                    break;
                case EnemyKind.Digger:
                    Part(body, Prism(6, size * .42f, 0, size * 1.0f), Solid(Metal), new Vector3(0, -size * .12f, size * stretch * .72f), Vector3.one, new Vector3(90, 0, 0));
                    for (int i = 0; i < 2; i++)
                        Part(body, Prism(6, size * (.47f - .13f * i), size * (.40f - .13f * i), size * .09f), Solid(Kind[2]), new Vector3(0, -size * .12f, size * (stretch * .72f + .16f + .28f * i)), Vector3.one, new Vector3(90, 0, 0));
                    for (int s = -1; s <= 1; s += 2)
                        Part(body, Prism(4, size * .2f, size * .05f, size * .55f), Solid(Metal * 1.25f), new Vector3(s * size * .8f, -size * .35f, size * stretch * .45f), Vector3.one, new Vector3(75, s * 22, 0));
                    break;
                case EnemyKind.Splitter:
                    for (int s = -1; s <= 1; s += 2)
                    {
                        var at = new Vector3(s * size * .82f, size * .05f, -size * stretch * .42f);
                        Part(body, Ball(0, 0), Solid(Color.Lerp(main, Color.white, .35f)), at, Vector3.one * size * .56f);
                        Part(body, Shell(), Solid(Rim), at, Vector3.one * (size * .56f + rim), default, false);
                        for (int e = -1; e <= 1; e += 2)
                            Part(body, Ball(0, 0), Solid(Ink), at + new Vector3(e * size * .2f + s * size * .12f, size * .28f, size * .42f), Vector3.one * size * .1f);
                    }
                    break;
                case EnemyKind.Healer:
                    Part(body, Prism(5, size * .045f, size * .045f, size * .75f), Solid(Wood), new Vector3(0, size * .6f, -size * .1f), Vector3.one);
                    Part(body, Ball(0, 0), Shine(Hex("35E07F")), new Vector3(0, size * 1.48f, -size * .1f), Vector3.one * size * .25f);
                    for (int i = 0; i < 2; i++)
                        Box(body, Hex("35E07F"), new Vector3(0, size * 1.48f, -size * .1f), i == 0 ? new Vector3(size * .86f, size * .13f, size * .13f) : new Vector3(size * .12f, size * .86f, size * .12f));
                    break;
            }
            for (int i = 0; i < model.Legs.Length; i++)
            {
                float z = (i % 3 - 1) * size * stretch * .55f, x = (i < 3 ? -1 : 1) * size * .8f;
                model.Legs[i] = Node("leg", pivot, new Vector3(x, size * .9f, z));
                Part(model.Legs[i], Prism(4, size * .08f, size * .14f, size * .95f), Solid(Rim), new Vector3(0, -size * .9f, 0), Vector3.one);
            }
            return model;
        }
    }
}
