using System.Collections.Generic;
using EvoSwarm.Core;
using UnityEngine;

namespace EvoSwarm.View
{
    using Terrain = EvoSwarm.Core.Terrain;

    /// <summary>Рисует поле, башни, врагов, снаряды и эффекты. Читает состояние боя, но не меняет его.</summary>
    public sealed class BoardView : MonoBehaviour
    {
        private sealed class EnemyView { public Transform Root, Bar, Fill, Frost; public Art.EnemyModel Model; public float Phase, Yaw, Hp, Punch, Lift; public Vector3 Offset; public bool Seen; public float Y; public Transform Shade; }
        private sealed class TowerView { public Transform Root, Head; public int Level; public float Kick, Yaw, Born; public bool Seen; }
        private sealed class Fx { public Transform T; public Renderer R; public Vector3 Vel, From, To; public float Age, Life, Spin; public Color C; public bool Gravity; }
        private sealed class Bolt { public LineRenderer L; public float Age; }

        private World _world;
        private Sfx _sfx;
        private Transform _root, _enemyRoot, _towerRoot, _fxRoot, _core, _hover, _hoverRing, _hoverLine, _selectRing, _selectLine, _heat;
        private Renderer _hoverRend, _ringRend, _lineRend, _selectRend, _selectLineRend;
        private readonly List<LineRenderer> _preview = new List<LineRenderer>();
        private readonly List<Transform> _swirls = new List<Transform>(), _ripples = new List<Transform>();
        private RouteView _routes;
        private WavePlan _plan;
        private Texture2D _heatTex;
        private readonly Dictionary<Enemy, EnemyView> _enemies = new Dictionary<Enemy, EnemyView>();
        private readonly Dictionary<Tower, TowerView> _towers = new Dictionary<Tower, TowerView>();
        private readonly List<Fx> _fx = new List<Fx>();
        private readonly Stack<Fx> _cubePool = new Stack<Fx>(), _discPool = new Stack<Fx>();
        private readonly List<Bolt> _bolts = new List<Bolt>();
        private readonly List<Transform> _shots = new List<Transform>();
        private readonly List<Enemy> _goneE = new List<Enemy>();
        private readonly List<Tower> _goneT = new List<Tower>();
        private MaterialPropertyBlock _block;
        private readonly Dictionary<int, GameObject> _tufts = new Dictionary<int, GameObject>();
        private readonly List<Object> _owned = new List<Object>();
        private Theme _theme;
        private float _boltY;
        private int _version = -1;
        private float _coreHit;

        public bool ShowPaths = true, ShowHeat;
        /// <summary>Золото за убийство в текущей волне: только для всплывающих чисел.</summary>
        public int KillGold;
        public System.Action<Vector3, string, Color> Popup;
        public System.Action<float> Shake;

        public static Vector3 ToWorld(GameMap m, V2 p, float y = 0) => new Vector3(p.X - (m.W - 1) / 2f, y, p.Y - (m.H - 1) / 2f);

        public int CellAt(Vector3 w)
        {
            var m = _world.Map;
            return m.CellAt(new V2(w.x + (m.W - 1) / 2f, w.z + (m.H - 1) / 2f));
        }

        public void Init(World world, Sfx sfx, int seed)
        {
            _world = world; _sfx = sfx;
            _block = new MaterialPropertyBlock();
            _theme = Theme.For(seed);
            _root = Art.Node("Board", transform);
            _enemyRoot = Art.Node("Enemies", _root);
            _towerRoot = Art.Node("Towers", _root);
            _fxRoot = Art.Node("Effects", _root);
            BuildGround(seed);

            _routes = Art.Node("Routes", _root).gameObject.AddComponent<RouteView>();
            for (int i = 0; i < GameMap.GateCount * world.Map.Lanes.Length; i++)
            {
                _preview.Add(Line("Path preview", .085f, Alpha(Art.Accent, .95f)));
                _preview[i].sortingOrder = 5;
            }

            _hover = Art.Part(_root, Art.Quad(), Art.Fade, Vector3.zero, Vector3.one * .94f, default, false);
            _hoverRend = _hover.GetComponent<Renderer>();
            _hoverRing = Art.Part(_root, Art.Disc(), Art.Fade, Vector3.zero, Vector3.one, default, false);
            _ringRend = _hoverRing.GetComponent<Renderer>();
            _hoverLine = Art.Part(_root, Art.Ring(), Art.Fade, Vector3.zero, Vector3.one, default, false);
            _lineRend = _hoverLine.GetComponent<Renderer>();
            _selectLine = Art.Part(_root, Art.Ring(), Art.Fade, Vector3.zero, Vector3.one, default, false);
            _selectLineRend = _selectLine.GetComponent<Renderer>();
            _selectRing = Art.Part(_root, Art.Disc(), Art.Fade, Vector3.zero, Vector3.one, default, false);
            _selectRend = _selectRing.GetComponent<Renderer>();
            // Прозрачные слои лежат почти вплотную, поэтому порядок задан явно: иначе они мерцают.
            Order(_heat, 1);
            Order(_selectRing, 6); Order(_selectLine, 7); Order(_hoverRing, 8); Order(_hover, 9); Order(_hoverLine, 10);
            HideHover(); Select(null);
        }

        // ----- Мысли ИИ: куда он мог бы поставить башню -----

        private readonly List<Transform> _ideas = new List<Transform>();
        private Transform _ideaRing;

        /// <summary>На эту же клетку претендует действие с оценкой выше: кружки рисовались бы друг на друге.</summary>
        private static bool Covered(Thought t, int a)
        {
            if (a == t.Chosen) return false;
            for (int b = 0; b < Agent.StartWave; b++)
                if (b != a && t.Allowed[b] && t.Cell[b] == t.Cell[a] && (b == t.Chosen || t.Score[b] > t.Score[a])) return true;
            return false;
        }

        /// <summary>Отмечает на поле места всех рассмотренных ходов: чем выше оценка, тем ярче кружок. Выбранный обведён.</summary>
        public void ShowIdeas(Thought t)
        {
            if (_ideaRing == null)
            {
                _ideaRing = Art.Part(_root, Art.Ring(), Art.Fade, Vector3.zero, Vector3.one, default, false);
                Order(_ideaRing, 15);
                Tint(_ideaRing.GetComponent<Renderer>(), Art.Accent);
            }
            int used = 0;
            _ideaRing.gameObject.SetActive(false);
            if (t != null)
                for (int a = 0; a < Agent.StartWave; a++)
                {
                    int cell = t.Cell[a];
                    if (!t.Allowed[a] || cell < 0 || Covered(t, a)) continue;
                    if (used == _ideas.Count) { _ideas.Add(Art.Part(_root, Art.Disc(), Art.Fade, Vector3.zero, Vector3.one, default, false)); Order(_ideas[used], 14); }
                    var d = _ideas[used++];
                    float k = t.Bar(a);
                    var at = ToWorld(_world.Map, _world.Map.Center(cell), .08f + HeightAt(_world.Map.Center(cell)));
                    d.gameObject.SetActive(true);
                    d.localPosition = at;
                    d.localScale = Vector3.one * (.2f + .24f * k);
                    Tint(d.GetComponent<Renderer>(), Alpha(Art.TowerColor(a == 4 ? TowerType.Wall : (TowerType)(a % 5)), .25f + .6f * k));
                    if (a != t.Chosen) continue;
                    _ideaRing.gameObject.SetActive(true);
                    _ideaRing.localPosition = at + Vector3.up * .01f;
                }
            for (int i = used; i < _ideas.Count; i++) _ideas[i].gameObject.SetActive(false);
        }

        private static void Order(Transform t, int layer) => t.GetComponent<Renderer>().sortingOrder = layer;

        public static Color Alpha(Color c, float a) { c.a = a; return c; }

        private void Tint(Renderer r, Color c)
        {
            // Материал один на всех, цвет задаётся отдельно каждому объекту.
            r.GetPropertyBlock(_block);
            _block.SetColor("_Color", c);
            _block.SetColor("_RendererColor", Color.white);
            r.SetPropertyBlock(_block);
        }

        private LineRenderer Line(string n, float width, Color c)
        {
            var go = new GameObject(n);
            go.transform.SetParent(_root, false);
            var l = go.AddComponent<LineRenderer>();
            l.sharedMaterial = Art.Fade;
            l.widthMultiplier = width;
            l.startColor = l.endColor = c;
            l.numCornerVertices = 4; l.numCapVertices = 4;
            l.alignment = LineAlignment.TransformZ;
            go.transform.localEulerAngles = new Vector3(90, 0, 0);
            l.useWorldSpace = true;
            l.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            l.positionCount = 0;
            return l;
        }

        private void BuildGround(int seed)
        {
            var m = _world.Map;
            var rng = new Rng(seed + 555);
            var ground = Art.Node("Ground", _root);
            var tile = Art.Prism(4, .7071f, .7071f, .2f);
            var wet = Art.Wet(Color.Lerp(_theme.Water, Color.white, .08f));
            _owned.Add(wet);
            for (int c = 0; c < m.Size; c++)
            {
                var kind = m.Ground[c];
                var at = ToWorld(m, m.Center(c));
                if (m.IsRiver && (kind == Terrain.Water || kind == Terrain.Bridge))
                {
                    Art.Part(ground, tile, Art.Solid(_theme.Dirt * .6f), at + Vector3.down * .45f, Vector3.one);
                    Art.Part(ground, tile, wet, at + Vector3.up * (Structures.WaterLevel - .1f), new Vector3(1, .5f, 1));
                    if (kind == Terrain.Bridge) Structures.Bridge(Art.Node("Bridge", ground, at));
                    if (kind == Terrain.Water && rng.Value() < .8f)
                        _ripples.Add(Art.Part(_root, Art.Quad(), Art.Fade, at + new Vector3(rng.Range(-.3f, .3f), Structures.WaterLevel + .02f, rng.Range(-.5f, .5f)), new Vector3(.035f, 1, .3f), default, false));
                    continue;
                }
                Color col = (m.X(c) + m.Y(c)) % 2 == 0 ? _theme.Ground1 : _theme.Ground2;
                // Утоптанная земля показывает, что здесь строить нельзя.
                if (m.Reserved(c) || m.IsCrossing(c)) col = Color.Lerp(col, _theme.Dirt, .5f);
                Art.Part(ground, tile, Art.Solid(Art.Shade(col, rng, .014f)), at + Vector3.down * .2f, Vector3.one);
                if (kind == Terrain.Rock) Art.Rock(Art.Node("Rock", ground, at), _theme, seed * 31 + c);
                if (kind == Terrain.Ridge) Structures.Mountain(Art.Node("Ridge", ground, at), _theme, seed * 13 + c);
                if (kind == Terrain.Pass) Structures.Pass(Art.Node("Pass", ground, at), _theme);
                if (kind == Terrain.Hill) Structures.Hill(Art.Node("Hill", ground, at), _theme);
            }
            for (int i = 0; i < m.Lanes.Length; i++)
            {
                if (!m.Lanes[i].IsTunnel) continue;
                Structures.Tunnel(Art.Node("In", ground, ToWorld(m, m.Center(m.Lanes[i].Enter))), _theme, Structures.Lamp[i], true);
                Structures.Tunnel(Art.Node("Out", ground, ToWorld(m, m.Center(m.Lanes[i].Exit))), _theme, Structures.Lamp[i], false);
            }
            // Каменная рамка вокруг поля.
            var frame = Art.Solid(Color.Lerp(_theme.Rock, _theme.Dirt, .45f));
            float fx = m.W * .5f + .14f, fz = m.H * .5f + .14f;
            var bar = Art.Prism(4, .7071f, .7071f, 1f);
            Art.Part(ground, bar, frame, new Vector3(0, -.24f, fz), new Vector3(m.W + .2f, .27f, .28f));
            Art.Part(ground, bar, frame, new Vector3(0, -.24f, -fz), new Vector3(m.W + .2f, .27f, .28f));
            Art.Part(ground, bar, frame, new Vector3(fx, -.24f, 0), new Vector3(.28f, .27f, m.H + .2f));
            Art.Part(ground, bar, frame, new Vector3(-fx, -.24f, 0), new Vector3(.28f, .27f, m.H + .2f));
            for (int i = 0; i < 4; i++) // угловые столбики закрывают стыки рамки
            {
                var corner = new Vector3(i % 2 == 0 ? fx : -fx, -.25f, i < 2 ? fz : -fz);
                Art.Part(ground, Art.Prism(4, .28f, .26f, .42f), frame, corner, Vector3.one);
                Art.Part(ground, Art.Prism(4, .2f, 0, .14f), Art.Solid(_theme.Rock), corner + Vector3.up * .42f, Vector3.one);
            }
            foreach (var mesh in Art.Merge(ground)) _owned.Add(mesh);

            // Трава и цветы на свободных клетках: исчезают, когда здесь что-то строят.
            for (int c = 0; c < m.Size; c++)
            {
                if (m.Ground[c] != Terrain.Grass || m.Reserved(c) || rng.Value() > .42f) continue;
                var spot = Art.Node("Tuft", _root, ToWorld(m, m.Center(c)));
                int n = rng.Range(1, 3);
                for (int i = 0; i < n; i++)
                    Art.Tuft(Art.Node("t", spot, new Vector3(rng.Range(.2f, .4f) * (rng.Value() < .5f ? -1 : 1), 0, rng.Range(.2f, .4f) * (rng.Value() < .5f ? -1 : 1))), _theme, rng, rng.Value() < .35f);
                foreach (var mesh in Art.Merge(spot)) _owned.Add(mesh);
                _tufts[c] = spot.gameObject;
            }
            Art.Node("Scenery", _root).gameObject.AddComponent<Scenery>().Init(m, _theme, seed);
            foreach (int g in m.Gates) _swirls.Add(Art.Portal(Art.Node("Portal", _root, ToWorld(m, m.Center(g)))));
            _core = Art.BaseCore(Art.Node("Base", _root, ToWorld(m, m.Center(m.Base))));

            _heatTex = new Texture2D(m.W, m.H, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            _heat = Art.Part(_root, Art.Quad(), new Material(Art.Fade) { mainTexture = _heatTex }, new Vector3(0, .03f, 0), new Vector3(m.W, 1, m.H), default, false);
            _heat.gameObject.SetActive(false);
        }

        private void OnDestroy() { foreach (var o in _owned) if (o != null) Destroy(o); }

        // ----- Подсказки при строительстве -----

        public void Hover(int cell, bool ok, float range, Color c, List<List<int>> preview)
        {
            var p = ToWorld(_world.Map, _world.Map.Center(cell), .05f + HeightAt(_world.Map.Center(cell)));
            _hover.gameObject.SetActive(true);
            _hover.localPosition = p;
            Tint(_hoverRend, Alpha(ok ? c : Art.Bad, .55f));
            _hoverRing.gameObject.SetActive(range > 0);
            _hoverRing.localPosition = p + Vector3.up * .01f;
            _hoverRing.localScale = new Vector3(range, 1, range);
            Tint(_ringRend, Alpha(ok ? c : Art.Bad, .12f));
            _hoverLine.gameObject.SetActive(range > 0);
            _hoverLine.localPosition = p + Vector3.up * .02f;
            _hoverLine.localScale = _hoverRing.localScale;
            Tint(_lineRend, Alpha(ok ? c : Art.Bad, .9f));
            for (int i = 0; i < _preview.Count; i++) SetPath(_preview[i], ok && preview != null && i < preview.Count ? preview[i] : null, .1f);
        }

        public void HideHover()
        {
            _hover.gameObject.SetActive(false);
            _hoverRing.gameObject.SetActive(false);
            _hoverLine.gameObject.SetActive(false);
            foreach (var l in _preview) l.positionCount = 0;
        }

        public void Select(Tower t)
        {
            _selectRing.gameObject.SetActive(t != null);
            _selectLine.gameObject.SetActive(t != null);
            if (t == null) return;
            float r = Mathf.Max(t.Stats.Range, .6f);
            _selectRing.localPosition = ToWorld(_world.Map, t.Pos, .05f + HeightAt(t.Pos));
            _selectRing.localScale = new Vector3(r, 1, r);
            Tint(_selectRend, Alpha(Art.TowerColor(t.Type), .14f));
            _selectLine.localPosition = _selectRing.localPosition + Vector3.up * .01f;
            _selectLine.localScale = _selectRing.localScale;
            Tint(_selectLineRend, Alpha(Art.TowerColor(t.Type), .95f));
        }

        private void SetPath(LineRenderer l, List<int> cells, float y)
        {
            if (cells == null) { l.positionCount = 0; return; }
            l.positionCount = cells.Count;
            for (int i = 0; i < cells.Count; i++) l.SetPosition(i, ToWorld(_world.Map, _world.Map.Center(cells[i]), y));
        }

        /// <summary>Высота земли под точкой: холмы приподняты, мост чуть выше берега.</summary>
        private float HeightAt(V2 p)
        {
            int c = _world.Map.CellAt(p);
            if (c < 0) return 0;
            var g = _world.Map.Ground[c];
            return g == Terrain.Hill ? Structures.HillHeight : g == Terrain.Bridge ? .06f : 0;
        }

        public void SetPlan(WavePlan plan) { _plan = plan; _version = -1; }
        public float LaneShare(int lane) => _routes.LaneShare[lane];
        public Vector3 LanePoint(int lane) => ToWorld(_world.Map, _world.Map.Center(_world.Map.Lanes[lane].Enter), 1.25f);

        private void RefreshFields()
        {
            _version = _world.Version;
            if (_plan != null) _routes.Rebuild(_world, _plan, ShowPaths);
            foreach (var kv in _tufts) kv.Value.SetActive(_world.Map.Walkable(kv.Key));
            _heat.gameObject.SetActive(ShowHeat);
            if (!ShowHeat) return;
            float max = .5f;
            foreach (float d in _world.Danger) max = Mathf.Max(max, d);
            for (int c = 0; c < _world.Map.Size; c++)
            {
                float k = Mathf.Sqrt(_world.Danger[c] / max);
                _heatTex.SetPixel(_world.Map.X(c), _world.Map.Y(c), Alpha(Color.Lerp(Art.Hex("2E6BFF"), Art.Hex("FF4030"), k), .65f * k));
            }
            _heatTex.Apply();
        }

        public void MarkDirty() => _version = -1;

        // ----- Кадр -----

        public void Render(float alpha, float dt)
        {
            if (_version != _world.Version) RefreshFields();
            RenderTowers(dt);
            RenderEnemies(alpha, dt);
            RenderShots(alpha);
            HandleEvents();
            UpdateFx(dt);
            foreach (var r in _ripples)
            {
                var p = r.localPosition;
                p.z -= dt * .55f;
                float cell = Mathf.Repeat(p.z + (_world.Map.H - 1) / 2f + .5f, 1f);
                if (cell > .97f) p.z += .96f;
                r.localPosition = p;
                Tint(r.GetComponent<Renderer>(), new Color(1, 1, 1, .28f * Mathf.Sin(cell * Mathf.PI)));
            }
            foreach (var s in _swirls) s.Rotate(0, 90 * dt, 0);
            if (_ideaRing != null && _ideaRing.gameObject.activeSelf) _ideaRing.localScale = Vector3.one * (.6f + .07f * Mathf.Sin(Time.time * 5));
            _coreHit = Mathf.MoveTowards(_coreHit, 0, dt * 2);
            if (_core != null)
            {
                _core.Rotate(0, 40 * dt, 0);
                _core.localScale = Vector3.one * (1 + .08f * Mathf.Sin(Time.time * 2.5f) + .5f * _coreHit);
            }
        }

        private void RenderTowers(float dt)
        {
            foreach (var v in _towers.Values) v.Seen = false;
            foreach (var t in _world.Towers)
            {
                if (!_towers.TryGetValue(t, out var v) || v.Level != t.Level)
                {
                    float yaw = v != null ? v.Yaw : -90;
                    if (v != null) Destroy(v.Root.gameObject);
                    v = new TowerView { Level = t.Level, Yaw = yaw, Root = Art.Node(t.Type.ToString(), _towerRoot, ToWorld(_world.Map, t.Pos, HeightAt(t.Pos))) };
                    v.Head = Art.Tower(t.Type, t.Level, v.Root);
                    _towers[t] = v;
                    Burst(t.Pos, .1f, _theme.Sand, 8, .07f);
                    if (t.Level > 1) Pulse(t.Pos, .95f, Alpha(Art.Accent, .75f), .45f);
                }
                v.Seen = true;
                v.Born += dt;
                float pop = Mathf.Min(1, v.Born / .25f);
                v.Root.localScale = Vector3.one * (pop + .25f * Mathf.Sin(pop * Mathf.PI));
                if (v.Head == null) continue;
                v.Kick = Mathf.MoveTowards(v.Kick, 0, dt * 5);
                if (t.Type == TowerType.Frost || t.Type == TowerType.Tesla)
                {
                    v.Head.Rotate(0, 50 * dt, 0);
                    v.Head.localScale = Vector3.one * (1 + .25f * v.Kick);
                }
                else
                {
                    Vector3 aim = ToWorld(_world.Map, t.Aim - t.Pos + new V2((_world.Map.W - 1) / 2f, (_world.Map.H - 1) / 2f));
                    if (aim.sqrMagnitude > .01f) v.Yaw = Mathf.LerpAngle(v.Yaw, Mathf.Atan2(aim.x, aim.z) * Mathf.Rad2Deg, 1 - Mathf.Exp(-14 * dt));
                    v.Head.localEulerAngles = new Vector3(-10 * v.Kick, v.Yaw, 0);
                }
            }
            _goneT.Clear();
            foreach (var kv in _towers) if (!kv.Value.Seen) _goneT.Add(kv.Key);
            foreach (var t in _goneT) { Destroy(_towers[t].Root.gameObject); _towers.Remove(t); }
        }

        private const float FlyHeight = .85f;

        private void RenderEnemies(float alpha, float dt)
        {
            foreach (var v in _enemies.Values) v.Seen = false;
            var cam = Camera.main;
            foreach (var e in _world.Enemies)
            {
                if (!_enemies.TryGetValue(e, out var v))
                {
                    v = new EnemyView { Root = Art.Node("Enemy", _enemyRoot), Yaw = 90, Phase = e.Id * 1.7f };
                    v.Model = Art.Enemy(e.Genome, e.Elite, v.Root);
                    v.Y = HeightAt(e.Pos);
                    if (e.Flies)
                    {
                        v.Shade = Art.Part(v.Root, Art.Disc(), Art.Fade, Vector3.zero, Vector3.one * .2f, default, false);
                        Tint(v.Shade.GetComponent<Renderer>(), new Color(0, 0, 0, .35f));
                        Order(v.Shade, 13);
                    }
                    // Небольшой сдвиг, чтобы рой не шёл ровно в затылок; на бой не влияет.
                    if (!e.Elite) v.Offset = new Vector3(Mathf.Sin(e.Id * 12.9f) * .17f, 0, Mathf.Sin(e.Id * 78.2f) * .17f);
                    v.Frost = Art.Part(v.Root, Art.Disc(), Art.Fade, new Vector3(0, .05f, 0), Vector3.one * .34f, default, false);
                    Tint(v.Frost.GetComponent<Renderer>(), Alpha(Art.Gene[4], .5f));
                    Order(v.Frost, 11);
                    v.Bar = Art.Node("bar", v.Root);
                    var back = Art.Part(v.Bar, Art.Quad(), Art.Fade, Vector3.zero, new Vector3(.62f, 1, .10f), new Vector3(-90, 0, 0), false);
                    Tint(back.GetComponent<Renderer>(), new Color(0, 0, 0, .7f));
                    Order(back, 20);
                    v.Fill = Art.Part(v.Bar, Art.Quad(), Art.Fade, new Vector3(0, 0, -.01f), new Vector3(.58f, 1, .06f), new Vector3(-90, 0, 0), false);
                    Order(v.Fill, 21);
                    _enemies[e] = v;
                }
                v.Seen = true;
                V2 pos = e.Prev + (e.Pos - e.Prev) * alpha;
                float ground = HeightAt(pos);
                // Под самой постройкой землекоп целиком уходит в грунт, рядом с ней зарывается наполовину.
                byte over = e.Digging ? _world.Map.Built[_world.Map.CellAt(pos)] : GameMap.None;
                float goal = e.Flies ? FlyHeight + .07f * Mathf.Sin(v.Phase * .5f) : ground - (over != GameMap.None ? e.Elite ? 1.5f : .9f : e.Digging ? .2f : 0);
                v.Lift = Mathf.Lerp(v.Lift, over == GameMap.Tower ? .75f : over == GameMap.Wall ? .25f : 0, 1 - Mathf.Exp(-9 * dt));
                v.Y = Mathf.Lerp(v.Y, goal, 1 - Mathf.Exp(-9 * dt));
                v.Root.localPosition = ToWorld(_world.Map, pos, v.Y) + v.Offset;
                v.Model.Pivot.gameObject.SetActive(!e.Underground);
                if (v.Shade != null) v.Shade.localPosition = new Vector3(0, ground + .06f - v.Y, 0);
                if (e.Digging && Random.value < dt * (over != GameMap.None ? 16 : 9)) Burst(pos, ground + .3f, _theme.Dirt, 1, .11f);
                V2 dir = e.Pos - e.Prev;
                if (dir.SqrLen > 1e-7f) v.Yaw = Mathf.LerpAngle(v.Yaw, Mathf.Atan2(dir.X, dir.Y) * Mathf.Rad2Deg, 1 - Mathf.Exp(-10 * dt));
                var face = Quaternion.Euler(0, v.Yaw, 0);
                float sp = e.Speed * (e.SlowTime > 0 ? 1 - e.SlowFactor : 1);
                v.Phase += dt * sp * 9;
                v.Model.Pivot.localRotation = face;
                v.Model.Pivot.localScale = Vector3.one * (Mathf.Min(1, e.Alive * 4) * (e.Child ? .62f : 1));
                for (int i = 0; i < v.Model.Wings.Length; i++) v.Model.Wings[i].localRotation = Quaternion.Euler(0, 0, (i == 0 ? 1 : -1) * (12 + 34 * Mathf.Sin(v.Phase * 2.2f)));
                v.Model.Body.localRotation = Quaternion.Euler(0, 0, 4 * Mathf.Sin(v.Phase));
                if (e.Hp < v.Hp - .01f) v.Punch = 1;
                v.Hp = e.Hp;
                v.Punch = Mathf.MoveTowards(v.Punch, 0, dt * 7);
                float puff = 1 + .05f * Mathf.Sin(v.Phase * 2);
                v.Model.Body.localScale = new Vector3(puff + .16f * v.Punch, puff - .2f * v.Punch, puff + .16f * v.Punch);
                for (int i = 0; i < v.Model.Legs.Length; i++)
                {
                    var leg = v.Model.Legs[i];
                    leg.localRotation = Quaternion.Euler(28 * Mathf.Sin(v.Phase + (i % 2) * Mathf.PI), 0, 0);
                }
                v.Frost.gameObject.SetActive(e.SlowTime > 0 && !e.Underground);
                bool hurt = e.Hp < e.MaxHp - .01f && !e.Underground;
                v.Bar.gameObject.SetActive(hurt);
                if (hurt && cam != null)
                {
                    float k = Mathf.Clamp01(e.Hp / e.MaxHp);
                    v.Bar.position = v.Root.position + Vector3.up * ((e.Elite ? 1.25f : .85f) + v.Lift + Mathf.Max(0, e.Flies ? 0 : ground - v.Y));
                    v.Bar.rotation = cam.transform.rotation;
                    v.Bar.localScale = Vector3.one * (e.Elite ? 1.8f : 1f);
                    v.Fill.localScale = new Vector3(.58f * k, 1, .06f);
                    v.Fill.localPosition = new Vector3(-.29f * (1 - k), 0, -.01f);
                    Tint(v.Fill.GetComponent<Renderer>(), Color.Lerp(Art.Bad, Art.Good, k));
                }
            }
            _goneE.Clear();
            foreach (var kv in _enemies) if (!kv.Value.Seen) _goneE.Add(kv.Key);
            foreach (var e in _goneE) { Destroy(_enemies[e].Root.gameObject); _enemies.Remove(e); }
        }

        private void RenderShots(float alpha)
        {
            var list = _world.Projectiles;
            while (_shots.Count < list.Count) _shots.Add(Art.Part(_fxRoot, Art.Ball(0, 0), Art.Shine(Art.Gene[2]), Vector3.zero, Vector3.one * .08f, default, false));
            for (int i = 0; i < _shots.Count; i++)
            {
                bool on = i < list.Count;
                _shots[i].gameObject.SetActive(on);
                if (!on) continue;
                var p = list[i];
                V2 pos = p.Prev + (p.Pos - p.Prev) * alpha;
                bool mortar = p.Splash > 0;
                float done = p.Total > .01f ? Mathf.Clamp01((pos - p.From).Len / p.Total) : 1;
                float from = .75f + HeightAt(p.From);
                float y = mortar ? from + 1.6f * Mathf.Sin(done * Mathf.PI) - .5f * done : Mathf.Lerp(from, p.Target.Flies ? FlyHeight + .2f : .3f, done);
                _shots[i].localPosition = ToWorld(_world.Map, pos, y);
                _shots[i].GetComponent<Renderer>().sharedMaterial = Art.Shine(Art.DamageColor(p.Type));
                V2 d = p.Goal - p.Pos;
                _shots[i].localRotation = Quaternion.Euler(0, Mathf.Atan2(d.X, d.Y) * Mathf.Rad2Deg, 0);
                _shots[i].localScale = mortar ? Vector3.one * .13f : new Vector3(.045f, .045f, .2f);
            }
        }

        private void HandleEvents()
        {
            foreach (var ev in _world.Events)
            {
                if (ev.Tower != null && _towers.TryGetValue(ev.Tower, out var tv)) tv.Kick = 1;
                switch (ev.Kind)
                {
                    case SimEventKind.Shot:
                        if (ev.Type == DamageType.Fire)
                        {
                            Burst(ev.A, 1.0f, Art.Hex("D8D2CC"), 4, .08f);
                            _sfx.Play("mortar", .6f);
                        }
                        else _sfx.Play("bolt", .6f);
                        break;
                    case SimEventKind.Hit: Burst(ev.A, ev.Enemy.Flies ? FlyHeight + .2f : .35f, Art.DamageColor(ev.Type), 2, .05f); break;
                    case SimEventKind.Explosion:
                        Pulse(ev.A, ev.Radius, Alpha(Art.Gene[3], .6f), .35f);
                        Burst(ev.A, .2f, Art.Gene[3], 7, .09f);
                        _sfx.Play("boom", .6f);
                        break;
                    case SimEventKind.FrostPulse:
                        Pulse(ev.A, ev.Radius, Alpha(Art.Gene[4], .32f), .45f);
                        _sfx.Play("frost", .5f);
                        break;
                    case SimEventKind.Heal:
                        Pulse(ev.A, ev.Radius, Alpha(Art.Kind[4], .3f), .6f);
                        _sfx.Play("heal", .5f);
                        break;
                    case SimEventKind.Split: Burst(ev.A, .3f, Art.Kind[3], 12, .1f); _sfx.Play("split", .6f); break;
                    case SimEventKind.TunnelIn:
                    case SimEventKind.TunnelOut: Burst(ev.A, .1f, _theme.Dirt, 7, .09f); break;
                    case SimEventKind.Lightning: Lightning(ev.A, ev.B, (ev.A - ev.Tower.Pos).SqrLen < .01f, ev.Enemy.Flies); _sfx.Play("zap", .6f); break;
                    case SimEventKind.EnemyDied:
                        Burst(ev.A, ev.Enemy.Flies ? FlyHeight + .1f : .25f, EnemyColor(ev.Enemy), ev.Enemy.Elite ? 26 : 9, ev.Enemy.Elite ? .16f : .1f);
                        Pulse(ev.A, ev.Enemy.Elite ? 2.2f : .55f, Alpha(EnemyColor(ev.Enemy), .5f), ev.Enemy.Elite ? .7f : .3f);
                        if (ev.Final) Popup?.Invoke(ToWorld(_world.Map, ev.A, .9f), "+" + KillGold, Art.Accent);
                        if (ev.Enemy.Elite) { Shake?.Invoke(.35f); _sfx.Play("boom"); }
                        _sfx.Play("die", .7f);
                        break;
                    case SimEventKind.EnemyLeaked:
                        _coreHit = 1;
                        Pulse(ev.A, 1.6f, Alpha(Art.Bad, .7f), .5f);
                        Popup?.Invoke(ToWorld(_world.Map, ev.A, 1.4f), "−" + (ev.Enemy.Elite ? Balance.EliteLives : 1), Art.Bad);
                        Shake?.Invoke(ev.Enemy.Elite ? .6f : .22f);
                        _sfx.Play("leak");
                        break;
                }
            }
            _world.Events.Clear();
        }

        private static Color EnemyColor(Enemy e) => Art.Kind[(int)e.Genome.Kind];

        // ----- Эффекты (с пулом, чтобы не создавать объекты каждый выстрел) -----

        private void Burst(V2 at, float y, Color c, int n, float size)
        {
            for (int i = 0; i < n && _fx.Count < 400; i++)
            {
                var f = _cubePool.Count > 0 ? _cubePool.Pop() : NewFx(Art.Prism(4, .7071f, .7071f, 1f), Art.Solid(c));
                f.R.sharedMaterial = Art.Solid(c);
                f.T.gameObject.SetActive(true);
                f.T.localPosition = ToWorld(_world.Map, at, y);
                f.T.localScale = Vector3.one * size * Random.Range(.6f, 1.2f);
                f.From = f.T.localScale;
                f.Vel = new Vector3(Random.Range(-1.6f, 1.6f), Random.Range(1.2f, 3.4f), Random.Range(-1.6f, 1.6f));
                f.Age = 0; f.Life = Random.Range(.35f, .7f); f.Spin = Random.Range(-500, 500); f.Gravity = true;
                _fx.Add(f);
            }
        }

        private void Pulse(V2 at, float radius, Color c, float life)
        {
            var f = _discPool.Count > 0 ? _discPool.Pop() : NewFx(Art.Disc(), Art.Fade);
            f.T.gameObject.SetActive(true);
            Order(f.T, 12);
            f.T.localPosition = ToWorld(_world.Map, at, .1f);
            f.To = new Vector3(radius, 1, radius);
            f.T.localScale = f.To * .2f;
            f.C = c; f.Age = 0; f.Life = life; f.Gravity = false;
            Tint(f.R, c);
            _fx.Add(f);
        }

        private Fx NewFx(Mesh m, Material mat)
        {
            var t = Art.Part(_fxRoot, m, mat, Vector3.zero, Vector3.one, default, false);
            return new Fx { T = t, R = t.GetComponent<Renderer>() };
        }

        private void Lightning(V2 a, V2 b, bool fromTower, bool toAir)
        {
            Bolt bolt = null;
            foreach (var x in _bolts) if (x.Age > .18f) { bolt = x; break; }
            if (bolt == null)
            {
                bolt = new Bolt { L = Line("Lightning", .09f, Art.Gene[5]) };
                bolt.L.alignment = LineAlignment.View;
                _bolts.Add(bolt);
            }
            bolt.Age = 0;
            float end = toAir ? FlyHeight + .2f : .35f + HeightAt(b);
            Vector3 p = ToWorld(_world.Map, a, fromTower ? 1.05f + HeightAt(a) : _boltY), q = ToWorld(_world.Map, b, end);
            _boltY = end;
            const int n = 7;
            bolt.L.positionCount = n;
            for (int i = 0; i < n; i++)
            {
                float k = i / (n - 1f), amp = Mathf.Sin(k * Mathf.PI) * .16f;
                bolt.L.SetPosition(i, Vector3.Lerp(p, q, k) + Random.insideUnitSphere * amp);
            }
        }

        private void UpdateFx(float dt)
        {
            for (int i = _fx.Count - 1; i >= 0; i--)
            {
                var f = _fx[i];
                f.Age += dt;
                float k = f.Age / f.Life;
                if (k >= 1)
                {
                    f.T.gameObject.SetActive(false);
                    (f.Gravity ? _cubePool : _discPool).Push(f);
                    _fx.RemoveAt(i);
                    continue;
                }
                if (f.Gravity)
                {
                    f.Vel.y -= 9 * dt;
                    var p = f.T.localPosition + f.Vel * dt;
                    if (p.y < .05f) { p.y = .05f; f.Vel = new Vector3(f.Vel.x * .5f, -f.Vel.y * .3f, f.Vel.z * .5f); }
                    f.T.localPosition = p;
                    f.T.Rotate(f.Spin * dt, f.Spin * dt, 0);
                    f.T.localScale = f.From * (1 - k * k);
                }
                else
                {
                    f.T.localScale = Vector3.Lerp(f.To * .2f, f.To, 1 - (1 - k) * (1 - k));
                    Tint(f.R, Alpha(f.C, f.C.a * (1 - k)));
                }
            }
            foreach (var b in _bolts)
            {
                b.Age += dt;
                b.L.enabled = b.Age < .18f;
                b.L.widthMultiplier = .09f * Mathf.Clamp01(1 - b.Age / .18f);
            }
        }
    }
}
