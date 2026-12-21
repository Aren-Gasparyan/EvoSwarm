using System.Collections.Generic;
using EvoSwarm.Core;
using UnityEngine;

namespace EvoSwarm.View
{
    using Terrain = EvoSwarm.Core.Terrain;

    /// <summary>
    /// Показывает, как пойдёт следующая волна. Маршруты всех врагов складываются в поток:
    /// чем больше врагов пройдёт по отрезку, тем он шире и ярче.
    /// </summary>
    public sealed class RouteView : MonoBehaviour
    {
        private struct Edge { public Vector3 A, B; public float Start, Length, Share; public Color C; }

        private static readonly Color[] Colors = { Art.Gene[1], Art.Hex("FF9A5C"), Art.Hex("8FD8FF") };
        private readonly List<Edge> _edges = new List<Edge>();
        private readonly Dictionary<long, int> _index = new Dictionary<long, int>();
        private readonly List<Transform> _arrows = new List<Transform>();
        private MaterialPropertyBlock _block;
        private Mesh _mesh;
        private GameObject _lines;

        /// <summary>Доля волны, которая пойдёт через каждый переход.</summary>
        public readonly float[] LaneShare = new float[GameMap.MaxLanes];

        private void Awake()
        {
            _block = new MaterialPropertyBlock();
            _mesh = new Mesh { name = "routes" };
            _lines = Art.Part(transform, _mesh, Art.Fade, Vector3.zero, Vector3.one, default, false).gameObject;
            _lines.GetComponent<Renderer>().sortingOrder = 2;
        }

        private void OnDestroy() { if (_mesh != null) Destroy(_mesh); }

        public void Rebuild(World w, WavePlan plan, bool visible)
        {
            _edges.Clear(); _index.Clear();
            System.Array.Clear(LaneShare, 0, LaneShare.Length);
            float one = 1f / plan.Genomes.Length;
            foreach (var g in plan.Genomes)
            {
                var mode = World.ModeOf(g.Kind);
                var r = w.RouteOf(g);
                float y = mode == MoveMode.Fly ? .75f : .06f, walked = 0;
                for (int i = 1; i < r.Cells.Count; i++)
                {
                    int a = r.Cells[i - 1], b = r.Cells[i];
                    Vector3 p = At(w.Map, a, y), q = At(w.Map, b, y);
                    float len = (q - p).magnitude;
                    long key = ((long)(int)mode << 40) | ((long)a << 20) | (long)b;
                    if (_index.TryGetValue(key, out int k))
                    {
                        var e = _edges[k]; e.Share += one; _edges[k] = e;
                        walked = e.Start + len;
                        continue;
                    }
                    _index[key] = _edges.Count;
                    _edges.Add(new Edge { A = p, B = q, Start = walked, Length = len, Share = one, C = Colors[(int)mode] });
                    walked += len;
                }
                if (r.Lane >= 0) LaneShare[r.Lane] += one;
            }
            gameObject.SetActive(visible);
            if (visible) BuildMesh();
        }

        private static Vector3 At(GameMap m, int c, float y) =>
            BoardView.ToWorld(m, m.Center(c), y + (m.Ground[c] == Terrain.Hill ? Structures.HillHeight : 0));

        private void BuildMesh()
        {
            var v = new List<Vector3>(); var c = new List<Color>(); var t = new List<int>();
            foreach (var e in _edges)
            {
                float w = .02f + .07f * Mathf.Sqrt(e.Share);
                var side = Vector3.Cross(Vector3.up, (e.B - e.A).normalized) * w;
                var col = BoardView.Alpha(e.C, Mathf.Clamp01(.18f + .7f * e.Share));
                int k = v.Count;
                v.Add(e.A - side); v.Add(e.A + side); v.Add(e.B + side); v.Add(e.B - side);
                for (int i = 0; i < 4; i++) c.Add(col);
                t.AddRange(new[] { k, k + 1, k + 2, k, k + 2, k + 3 });
            }
            _mesh.Clear();
            _mesh.SetVertices(v); _mesh.SetColors(c); _mesh.SetUVs(0, new List<Vector2>(new Vector2[v.Count])); _mesh.SetTriangles(t, 0);
            _mesh.RecalculateBounds();
        }

        private void Update()
        {
            const float gap = 1.9f;
            float flow = Time.time * 1.2f;
            int used = 0;
            foreach (var e in _edges)
            {
                if (e.Share < .045f) continue; // одиночек показываем только линией
                for (float s = Mathf.Repeat(flow - e.Start, gap); s < e.Length; s += gap)
                {
                    if (used == _arrows.Count)
                    {
                        _arrows.Add(Art.Part(transform, Art.Arrow(), Art.Fade, Vector3.zero, Vector3.one, default, false));
                        _arrows[used].GetComponent<Renderer>().sortingOrder = 4;
                    }
                    var t = _arrows[used++];
                    t.gameObject.SetActive(true);
                    t.localPosition = Vector3.Lerp(e.A, e.B, s / e.Length) + Vector3.up * .012f;
                    t.localEulerAngles = new Vector3(0, Mathf.Atan2(e.B.x - e.A.x, e.B.z - e.A.z) * Mathf.Rad2Deg, 0);
                    t.localScale = Vector3.one * Mathf.Lerp(.65f, 1.15f, Mathf.Sqrt(e.Share));
                    var r = t.GetComponent<Renderer>();
                    r.GetPropertyBlock(_block);
                    _block.SetColor("_Color", BoardView.Alpha(e.C, Mathf.Clamp01(.45f + e.Share)));
                    r.SetPropertyBlock(_block);
                }
            }
            for (int i = used; i < _arrows.Count; i++) if (_arrows[i].gameObject.activeSelf) _arrows[i].gameObject.SetActive(false);
        }
    }
}
