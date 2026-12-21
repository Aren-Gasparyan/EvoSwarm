using System.Collections.Generic;
using EvoSwarm.Core;
using UnityEngine;

namespace EvoSwarm.View
{
    using Terrain = EvoSwarm.Core.Terrain;

    /// <summary>Остров вокруг поля, вода, деревья, лодка и всё, что летает в воздухе. На игру не влияет.</summary>
    public sealed class Scenery : MonoBehaviour
    {
        private const int Outline = 84, WaterX = 44, WaterZ = 32;
        private const float WaterLevel = -1.02f;

        private sealed class Mote { public Transform T; public Vector3 Pos; public float Phase, Speed, Size; }

        private Theme _theme;
        private Rng _rng;
        private float _hx, _hz, _p1, _p2, _ax, _az; // _ax, _az — где летают снег, листья и светлячки
        private Mesh _water;
        private Vector3[] _verts, _normals;
        private float[,] _height;
        private LineRenderer _foam;
        private Transform _boat;
        private readonly List<Mote> _motes = new List<Mote>();
        private readonly List<Object> _owned = new List<Object>();

        public static void ApplyLight(Theme t, Light sun, Camera cam)
        {
            sun.color = t.Sun;
            sun.intensity = t.SunPower;
            RenderSettings.ambientSkyColor = t.Sky;
            RenderSettings.ambientEquatorColor = t.Equator;
            RenderSettings.ambientGroundColor = t.Shade;
            RenderSettings.fogColor = t.Haze;
            cam.backgroundColor = t.Haze;
        }

        public void Init(GameMap map, Theme theme, int seed)
        {
            _theme = theme;
            _rng = new Rng(seed * 97 + 11);
            _hx = map.W * .5f + 3.6f; _hz = map.H * .5f + 3.1f;
            _ax = map.W * .5f + 3.5f; _az = map.H * .5f + 2;
            _p1 = _rng.Range(0f, 6f); _p2 = _rng.Range(0f, 6f);

            var still = Art.Node("Still", transform);
            BuildIsland(still);
            BarrierEnds(still, map);
            Decorate(still, map);
            for (int i = 0; i < 6; i++) Islet(still, i);
            foreach (var m in Art.Merge(still)) _owned.Add(m);

            BuildWater();
            BuildFoam();
            BuildBoat();
            BuildAir();
        }

        private void OnDestroy() { foreach (var o in _owned) if (o != null) Destroy(o); }

        /// <summary>Расстояние от центра до берега: скруглённый прямоугольник с волнистым краем.</summary>
        private float Shore(float a)
        {
            float c = Mathf.Abs(Mathf.Cos(a)) / _hx, s = Mathf.Abs(Mathf.Sin(a)) / _hz;
            float c2 = c * c, s2 = s * s;
            float r = 1f / Mathf.Sqrt(Mathf.Sqrt(c2 * c2 + s2 * s2));
            return r + .38f * Mathf.Sin(3 * a + _p1) + .28f * Mathf.Sin(7 * a + _p2);
        }

        private Vector3 Edge(int i, float extra, float y)
        {
            float a = i * 2 * Mathf.PI / Outline, r = Shore(a) + extra;
            return new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r);
        }

        private void BuildIsland(Transform root)
        {
            var top = new List<Vector3>(); var cliff = new List<Vector3>(); var sand = new List<Vector3>();
            for (int i = 0; i < Outline; i++)
            {
                int j = (i + 1) % Outline;
                top.Add(new Vector3(0, -.14f, 0)); top.Add(Edge(j, 0, -.14f)); top.Add(Edge(i, 0, -.14f));
                float w0 = .28f + .1f * Mathf.Sin(i * 2.3f), w1 = .28f + .1f * Mathf.Sin(j * 2.3f);
                Band(cliff, Edge(i, 0, -.14f), Edge(j, 0, -.14f), Edge(i, w0, -.72f), Edge(j, w1, -.72f));
                Band(sand, Edge(i, w0, -.72f), Edge(j, w1, -.72f), Edge(i, 2.3f, -1.3f), Edge(j, 2.3f, -1.3f));
            }
            Own(root, top, _theme.Grass); Own(root, cliff, _theme.Dirt); Own(root, sand, _theme.Sand);
        }

        private static void Band(List<Vector3> v, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            // a, b — верхний край, c, d — нижний; обход по часовой стрелке, если смотреть снаружи.
            v.Add(a); v.Add(b); v.Add(c);
            v.Add(b); v.Add(d); v.Add(c);
        }

        private void Own(Transform root, List<Vector3> v, Color c)
        {
            var m = Art.Flat("island", v);
            _owned.Add(m);
            Art.Part(root, m, Art.Solid(c), Vector3.zero, Vector3.one);
        }

        private float[] _endX = { 99, 99 }; // где река или хребет выходит за поле: снизу и сверху

        /// <summary>Река течёт до берега и падает в море, хребет тянется до края острова.</summary>
        private void BarrierEnds(Transform root, GameMap map)
        {
            Material wet = null;
            if (map.IsRiver) { wet = Art.Wet(_theme.Water); _owned.Add(wet); }
            for (int end = 0; end < 2; end++)
            {
                int row = end == 0 ? 0 : map.H - 1, side = end == 0 ? -1 : 1;
                for (int x = 0; x < map.W; x++)
                {
                    var g = map.Ground[map.Id(x, row)];
                    if (g != Terrain.Water && g != Terrain.Ridge) continue;
                    _endX[end] = x - (map.W - 1) * .5f;
                }
                float px = _endX[end], from = map.H * .5f + .28f, to = Shore(Mathf.Atan2(side * (_hz - .3f), px));
                to = Mathf.Sqrt(Mathf.Max(1, to * to - px * px)); // край острова на этой вертикали
                if (map.IsRiver)
                {
                    Art.Part(root, Art.Prism(4, .7071f, .7071f, 1f), wet, new Vector3(px, -.135f, side * (from + to) * .5f), new Vector3(.92f, .035f, to - from + .1f));
                    Art.Part(root, Art.Prism(4, .7071f, .7071f, 1f), wet, new Vector3(px, -1.1f, side * (to + .12f)), new Vector3(.8f, .98f, .5f));
                    for (int s = -1; s <= 1; s += 2)
                        for (float z = from + .3f; z < to - .2f; z += .62f)
                        {
                            var stone = Art.Node("bank", root, new Vector3(px + s * _rng.Range(.52f, .6f), -.14f, side * z));
                            float k = _rng.Range(.09f, .15f);
                            Art.Part(stone, Art.Ball(1 + _rng.Range(0, 5), .28f), Art.Solid(Art.Shade(_theme.Rock, _rng)), new Vector3(0, k * .4f, 0), new Vector3(k, k * .8f, k));
                        }
                }
                else
                    for (float z = from + .5f; z < to - .3f; z += .95f)
                        Structures.Mountain(Art.Node("ridge", root, new Vector3(px + _rng.Range(-.15f, .15f), -.15f, side * z)), _theme, _rng.Range(0, 9999));
            }
        }

        private void Decorate(Transform root, GameMap map)
        {
            float bx = map.W * .5f + .55f, bz = map.H * .5f + .55f;
            var taken = new List<Vector4>(); // x, z и радиус занятого места
            for (int tries = 0, n = 0; tries < 3000 && n < 140 * _hx / 13f; tries++)
            {
                float x = _rng.Range(-_hx, _hx), z = _rng.Range(-_hz, _hz);
                if (Mathf.Abs(x) < bx + .35f && Mathf.Abs(z) < bz + .35f) continue;
                if (x * x + z * z > Mathf.Pow(Shore(Mathf.Atan2(z, x)) - .45f, 2)) continue;
                var p = new Vector3(x, -.14f, z);
                // Высокие деревья только сзади и по бокам, чтобы не закрывать поле.
                if (Mathf.Abs(x - _endX[z < 0 ? 0 : 1]) < 1.15f && Mathf.Abs(z) > bz - .5f) continue;
                bool tall = z > -bz && n < 38 * _hx / 13f;
                // Крона не должна нависать над полем и срастаться с соседней.
                float size = tall ? .56f : .26f;
                if (tall && Mathf.Abs(x) < bx + .95f && Mathf.Abs(z) < bz + .95f) continue;
                bool free = true;
                foreach (var q in taken)
                {
                    float dx = q.x - x, dz = q.y - z, gap = q.z + size;
                    if (dx * dx + dz * dz < gap * gap) { free = false; break; }
                }
                if (!free) continue;
                taken.Add(new Vector4(x, z, size, 0)); n++;
                var node = Art.Node("decor", root, p);
                if (tall) Art.Tree(node, _theme, _rng);
                else if (_rng.Value() < .2f) Art.Pebbles(node, _theme, _rng);
                else if (_rng.Value() < .3f) Art.Bush(node, _theme, _rng);
                else Art.Tuft(node, _theme, _rng, _rng.Value() < .5f);
            }
        }

        private void Islet(Transform root, int i)
        {
            float a = i * 1.05f + _rng.Range(-.3f, .3f) + .5f;
            float d = Shore(a) + _rng.Range(8f, 12.5f), r = _rng.Range(.9f, 2f);
            var n = Art.Node("islet", root, new Vector3(Mathf.Cos(a) * d, -1.35f, Mathf.Sin(a) * d));
            Art.Part(n, Art.Prism(7, r * 1.35f, r * 1.05f, .45f), Art.Solid(_theme.Sand), Vector3.zero, Vector3.one);
            Art.Part(n, Art.Prism(7, r * .95f, r * .8f, .4f), Art.Solid(_theme.Grass), new Vector3(0, .4f, 0), Vector3.one);
            int k = r > 1.4f ? 3 : 1;
            for (int t = 0; t < k; t++)
                Art.Tree(Art.Node("tree", n, Quaternion.Euler(0, t * 120 + 30, 0) * new Vector3(0, .78f, k > 1 ? r * .48f : 0)), _theme, _rng);
        }

        // ----- Вода -----

        private void BuildWater()
        {
            _verts = new Vector3[WaterX * WaterZ * 6];
            _normals = new Vector3[_verts.Length];
            _height = new float[WaterX + 1, WaterZ + 1];
            var tris = new int[_verts.Length];
            for (int i = 0; i < tris.Length; i++) tris[i] = i;
            UpdateWater(0);
            _water = new Mesh { name = "water", vertices = _verts, normals = _normals, triangles = tris };
            _water.bounds = new Bounds(Vector3.zero, new Vector3(130, 4, 100));
            _water.MarkDynamic();
            var mat = Art.Wet(_theme.Water);
            _owned.Add(_water); _owned.Add(mat);
            Art.Part(transform, _water, mat, new Vector3(0, WaterLevel, 0), Vector3.one, default, false).GetComponent<Renderer>().receiveShadows = true;
        }

        private void UpdateWater(float t)
        {
            const float sx = 116f / WaterX, sz = 88f / WaterZ;
            for (int x = 0; x <= WaterX; x++)
                for (int z = 0; z <= WaterZ; z++)
                    _height[x, z] = .10f * Mathf.Sin(x * .9f + t * 1.1f) + .08f * Mathf.Sin(z * 1.3f - t * .9f + x * .4f);
            int k = 0;
            for (int x = 0; x < WaterX; x++)
                for (int z = 0; z < WaterZ; z++)
                {
                    float x0 = x * sx - 58, z0 = z * sz - 40;
                    var a = new Vector3(x0, _height[x, z], z0);
                    var b = new Vector3(x0, _height[x, z + 1], z0 + sz);
                    var c = new Vector3(x0 + sx, _height[x + 1, z + 1], z0 + sz);
                    var d = new Vector3(x0 + sx, _height[x + 1, z], z0);
                    k = Tri(k, a, b, c);
                    k = Tri(k, a, c, d);
                }
        }

        private int Tri(int k, Vector3 a, Vector3 b, Vector3 c)
        {
            var n = Vector3.Cross(b - a, c - a).normalized;
            _verts[k] = a; _verts[k + 1] = b; _verts[k + 2] = c;
            _normals[k] = n; _normals[k + 1] = n; _normals[k + 2] = n;
            return k + 3;
        }

        private void BuildFoam()
        {
            var go = new GameObject("Foam");
            go.transform.SetParent(transform, false);
            go.transform.localEulerAngles = new Vector3(90, 0, 0);
            _foam = go.AddComponent<LineRenderer>();
            _foam.sharedMaterial = Art.Fade;
            _foam.alignment = LineAlignment.TransformZ;
            _foam.useWorldSpace = true;
            _foam.loop = true;
            _foam.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _foam.positionCount = Outline;
        }

        private void BuildBoat()
        {
            _boat = Art.Node("Boat", transform);
            var wood = Art.Solid(Art.Wood);
            Art.Part(_boat, Art.Prism(4, .35f, .55f, .32f), wood, Vector3.zero, new Vector3(1, 1, 2.1f));
            Art.Part(_boat, Art.Prism(5, .05f, .04f, 1.9f), wood, new Vector3(0, .2f, .1f), Vector3.one);
            Art.Part(_boat, Art.Prism(3, .75f, 0, 1.45f), Art.Solid(Art.Hex("F4EBDD")), new Vector3(0, .55f, -.22f), new Vector3(.12f, 1, 1), new Vector3(0, 0, 0));
            Art.Part(_boat, Art.Prism(3, .2f, 0, .3f), Art.Solid(Art.Accent), new Vector3(0, 2.1f, -.05f), new Vector3(.2f, 1, 1), new Vector3(-90, 0, 0));
        }

        // ----- Воздух -----

        private void BuildAir()
        {
            int n = _theme.Air == Ambience.Snow ? 70 : 34;
            for (int i = 0; i < n; i++)
            {
                Mesh mesh; Material mat; float size;
                switch (_theme.Air)
                {
                    case Ambience.Leaves: mesh = Art.Prism(4, .7071f, .5f, .12f); mat = Art.Solid(i % 2 == 0 ? _theme.Leaf1 : _theme.Leaf2); size = _rng.Range(.09f, .15f); break;
                    case Ambience.Snow: mesh = Art.Ball(0, 0); mat = Art.Solid(Color.white); size = _rng.Range(.025f, .05f); break;
                    case Ambience.Fireflies: mesh = Art.Ball(0, 0); mat = Art.Shine(Art.Hex("D8FF7A")); size = _rng.Range(.03f, .055f); break;
                    default: mesh = Art.Ball(0, 0); mat = Art.Shine(Art.Hex("FFF3B8")); size = _rng.Range(.015f, .03f); break;
                }
                _motes.Add(new Mote
                {
                    T = Art.Part(transform, mesh, mat, Vector3.zero, Vector3.one * size, default, false),
                    Pos = new Vector3(_rng.Range(-_ax, _ax), _rng.Range(.2f, 7f), _rng.Range(-_az, _az)),
                    Phase = _rng.Range(0f, 6.28f), Speed = _rng.Range(.6f, 1.3f), Size = size
                });
            }
        }

        private void Update()
        {
            float t = Time.time, dt = Time.deltaTime;
            UpdateWater(t);
            _water.vertices = _verts;
            _water.normals = _normals;

            float tide = .12f * Mathf.Sin(t * .9f);
            _foam.widthMultiplier = .16f + .06f * Mathf.Sin(t * .9f + 1);
            _foam.startColor = _foam.endColor = new Color(1, 1, 1, .38f + .18f * Mathf.Sin(t * .9f));
            for (int i = 0; i < Outline; i++) _foam.SetPosition(i, Edge(i, 1.42f + tide + .05f * Mathf.Sin(t * 1.7f + i), WaterLevel + .21f));

            float a = t * .02f + _p1, r = Shore(a) + 3.9f;
            var p = new Vector3(Mathf.Cos(a) * r, WaterLevel + .02f + .06f * Mathf.Sin(t * 1.3f), Mathf.Sin(a) * r);
            var ahead = new Vector3(Mathf.Cos(a + .02f) * r, 0, Mathf.Sin(a + .02f) * r) - new Vector3(p.x, 0, p.z);
            _boat.localPosition = p;
            _boat.localEulerAngles = new Vector3(3 * Mathf.Sin(t * 1.1f), Mathf.Atan2(ahead.x, ahead.z) * Mathf.Rad2Deg, 4 * Mathf.Sin(t * .8f));

            foreach (var m in _motes) Move(m, t, dt);
        }

        private void Move(Mote m, float t, float dt)
        {
            float w = t * m.Speed + m.Phase;
            switch (_theme.Air)
            {
                case Ambience.Snow:
                    m.Pos += new Vector3(.25f * Mathf.Sin(w), -.9f * m.Speed, .1f) * dt;
                    break;
                case Ambience.Leaves:
                    m.Pos += new Vector3(.7f + .5f * Mathf.Sin(w * 1.4f), -.55f * m.Speed, .3f * Mathf.Cos(w)) * dt;
                    m.T.localEulerAngles = new Vector3(60 * Mathf.Sin(w * 1.7f), w * 60, 40 * Mathf.Cos(w));
                    break;
                case Ambience.Fireflies:
                    m.Pos += new Vector3(.5f * Mathf.Sin(w * .7f), .3f * Mathf.Cos(w * 1.1f), .5f * Mathf.Cos(w * .6f + m.Phase)) * dt;
                    m.Pos.y = Mathf.Clamp(m.Pos.y, .4f, 2.4f);
                    m.T.localScale = Vector3.one * m.Size * Mathf.Clamp01(.5f + Mathf.Sin(w * 2));
                    break;
                default:
                    m.Pos += new Vector3(.3f + .2f * Mathf.Sin(w), .12f * Mathf.Cos(w), .15f) * dt;
                    break;
            }
            if (m.Pos.y < -.8f) m.Pos.y = 7;
            if (m.Pos.x > _ax) m.Pos.x = -_ax;
            if (m.Pos.x < -_ax) m.Pos.x = _ax;
            if (m.Pos.z > _az) m.Pos.z = -_az;
            if (m.Pos.z < -_az) m.Pos.z = _az;
            m.T.localPosition = m.Pos;
        }
    }
}
