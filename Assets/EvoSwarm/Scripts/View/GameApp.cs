using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using EvoSwarm.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace EvoSwarm.View
{
    /// <summary>Точка входа: создаёт сцену, принимает ввод и связывает ядро с графикой.</summary>
    public sealed class GameApp : MonoBehaviour
    {
        public GameSession Session { get; private set; }
        public BoardView Board { get; private set; }
        public Sfx Sfx { get; private set; }
        public int Seed { get; private set; }
        public int Speed = 1;
        public bool Autopilot { get; private set; }
        public Studio Studio { get; private set; }
        /// <summary>Выбранный в меню режим.</summary>
        public bool Endless;
        /// <summary>Настройки карты из меню: Any и 0 — как решит номер карты.</summary>
        public MapSize Size { get; private set; }
        public int Lanes { get; private set; }
        public Difficulty Level { get; set; } = Difficulty.Normal;
        public MindKind Mind { get; set; }
        /// <summary>Идущий турнир моделей или null.</summary>
        public CupRunner Cup { get; private set; }
        /// <summary>Модели, против которых играет человек, или null.</summary>
        public CupRunner Rivals { get; private set; }
        /// <summary>Показывать ли мысли ИИ.</summary>
        public bool Thoughts { get; private set; } = true;
        public bool HasModel(ModelKind k) => _brains.Has(k);

        public bool ShakeOn
        {
            get => PlayerPrefs.GetInt("EvoSwarm.Shake", 1) == 1;
            set => PlayerPrefs.SetInt("EvoSwarm.Shake", value ? 1 : 0);
        }

        private GameUi _ui;
        private Camera _cam;
        private Light _sun;
        private float _shake;
        private WavePlan _portrait;
        private NeuralNet _net;
        private readonly Brains _brains = new Brains();
        private IPlayer _agent;
        private float _scale = 1;
        private ModelKind? _watched; // какую модель смотрим в режиме «Смотреть ИИ»
        private ModelKind _agentKind;
        private Thought _seen;
        private TowerType? _pick;
        private Tower _selected;
        private bool _inGame, _paused, _ended;
        private float _acc, _evoTimer, _autoTimer, _forecast, _zoom = 24f, _zoomTarget = 24f;
        private int _autoSteps, _hoverCell = -2, _hoverVersion, _forecastKey = -1;
        private List<List<int>> _hoverPath;
        private readonly HashSet<EnemyKind> _met = new HashSet<EnemyKind>();
        private bool _hoverOk;
        private Vector3 _focus, _focusTarget;

        private void Awake()
        {
            Application.targetFrameRate = 60;
            Loc.Init();
            Endless = PlayerPrefs.GetInt("EvoSwarm.Endless", 0) == 1;
            _net = LoadNet("network");
            _brains.Ppo = LoadModel("policy"); _brains.Dqn = LoadModel("dqn"); _brains.Evolved = LoadModel("evolved");
            Agent.Typical = LoadTypical();
            Level = (Difficulty)Mathf.Clamp(PlayerPrefs.GetInt("EvoSwarm.Level", 1), 0, 2);
            Mind = (MindKind)Mathf.Clamp(PlayerPrefs.GetInt("EvoSwarm.Mind", 0), 0, SwarmMind.Count - 1);
            Size = (MapSize)Mathf.Clamp(PlayerPrefs.GetInt("EvoSwarm.Size", 0), 0, 3);
            Lanes = PlayerPrefs.GetInt("EvoSwarm.Lanes", 0);
            if (Lanes != 0) Lanes = Mathf.Clamp(Lanes, GameMap.MinLanes, GameMap.MaxLanes);
            Sfx = gameObject.AddComponent<Sfx>();
            SetupScene();
            Studio = new GameObject("Studio").AddComponent<Studio>();
            var ui = new GameObject("Interface");
            _ui = ui.AddComponent<GameUi>();
            Seed = UnityEngine.Random.Range(1, 1000);
            _ui.Init(this, _cam);
            MenuBackdrop();
        }

        private static NeuralNet LoadNet(string name)
        {
            var t = Resources.Load<TextAsset>("EvoSwarm/" + name);
            if (t == null) { Debug.LogWarning("Не найден файл сети " + name); return null; }
            return NeuralNet.Parse(t.text);
        }

        /// <summary>Модель, обученная на других входах, играть не может: лучше считать, что её нет.</summary>
        private static NeuralNet LoadModel(string name)
        {
            var n = LoadNet(name);
            if (n == null || n.Inputs == Agent.StateSize) return n;
            Debug.LogWarning("Модель " + name + " обучена на другой версии игры");
            return null;
        }

        /// <summary>Среднее состояние игры: с ним сравнивают, когда объясняют решение модели.</summary>
        private static float[] LoadTypical()
        {
            var t = Resources.Load<TextAsset>("EvoSwarm/typical");
            if (t == null) return null;
            return Array.ConvertAll(t.text.Trim().Split(' '), x => float.Parse(x, NumberStyles.Float, CultureInfo.InvariantCulture));
        }

        private void SetupScene()
        {
            _cam = Camera.main;
            if (_cam == null)
            {
                var go = new GameObject("Main Camera") { tag = "MainCamera" };
                _cam = go.AddComponent<Camera>();
            }
            if (_cam.GetComponent<AudioListener>() == null) _cam.gameObject.AddComponent<AudioListener>();
            _cam.clearFlags = CameraClearFlags.SolidColor;
            _cam.fieldOfView = 34;
            _cam.farClipPlane = 170;

            var sun = _sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = .6f;
            sun.transform.rotation = Quaternion.Euler(52, -38, 0);
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
        }

        // ----- Переходы -----

        /// <summary>За меню идёт настоящая партия, которую играет ИИ.</summary>
        private void MenuBackdrop()
        {
            _inGame = false;
            Cup = Rivals = null;
            CreateSession(Configure(Difficulty.Normal), null);
            SetAutopilot(true);
            Speed = 1;
            _focusTarget = _focus = new Vector3(-7.4f, 0, 0) * _scale;
            _zoom = _zoomTarget = 29.5f * _scale;
        }

        private SessionConfig Configure(Difficulty d)
        {
            var c = SessionConfig.For(d, Seed);
            c.Size = Size; c.Lanes = Lanes; c.Mind = Mind;
            return c;
        }

        private void CreateSession(SessionConfig c, ModelKind? player)
        {
            Show(new GameSession(c, _net));
            SetAgent(player ?? _brains.Best);
        }

        private void SetAgent(ModelKind k)
        {
            _agentKind = k;
            _agent = _brains.Create(k, Seed + 99);
        }

        /// <summary>Строит поле для партии. В турнире так переключается участник, на которого смотрят.</summary>
        private void Show(GameSession s)
        {
            if (Board != null) Destroy(Board.gameObject);
            Session = s;
            var c = s.Config;
            // Большая карта отодвигает камеру, а вместе с ней и туман.
            _scale = Mathf.Max(s.World.Map.W / 19f, s.World.Map.H / 13f);
            RenderSettings.fogStartDistance = 36 * Mathf.Max(1, _scale);
            RenderSettings.fogEndDistance = 78 * Mathf.Max(1, _scale);
            Board = new GameObject("BoardView").AddComponent<BoardView>();
            Board.Init(Session.World, Sfx, c.Seed);
            Board.Popup = _ui.Popup;
            Board.Shake = k => _shake = Mathf.Max(_shake, k);
            Scenery.ApplyLight(Theme.For(c.Seed), _sun, _cam);
            _pick = null; _selected = null; _ended = false; _paused = false;
            _acc = _evoTimer = _autoTimer = 0; _autoSteps = 0;
            _hoverCell = -2; _forecastKey = -1;
        }

        /// <summary>Новая партия. Если заданы соперники, они играют на такой же карте одновременно с человеком.</summary>
        public void NewGame(List<ModelKind> rivals)
        {
            Remember();
            Cup = Rivals = null;
            _watched = null;
            var config = Configure(Level);
            config.Endless = Endless && rivals == null;
            if (rivals == null) CreateSession(config, null);
            else
            {
                var all = new List<ModelKind>(rivals);
                all.Insert(0, ModelKind.Human);
                var t = new Tournament(all, 1, config, _net, _brains);
                Rivals = new CupRunner(t) { Ended = () => _ui.ShowCupEnd(t) };
                Show(t.Human.Session);
                SetAgent(_brains.Best);
            }
            Begin();
        }

        private void Remember()
        {
            PlayerPrefs.SetInt("EvoSwarm.Endless", Endless ? 1 : 0);
            PlayerPrefs.SetInt("EvoSwarm.Level", (int)Level);
            PlayerPrefs.SetInt("EvoSwarm.Mind", (int)Mind);
        }

        /// <summary>Обычная партия, но играет выбранная модель и показывает свои мысли.</summary>
        public void WatchModel(ModelKind k)
        {
            Remember();
            Cup = Rivals = null;
            _watched = k;
            CreateSession(Configure(Level), k);
            Begin();
            SetAutopilot(true);
        }

        private void Begin()
        {
            _inGame = true;
            Autopilot = false;
            Speed = 1;
            // Против моделей слева стоят карточки соперников, поэтому поле чуть дальше и правее.
            _focusTarget = (Rivals == null ? new Vector3(2.1f, 0, -1.15f) : new Vector3(.5f, 0, -1.2f)) * _scale;
            _zoomTarget = (Rivals == null ? 21.8f : 24.6f) * _scale;
            _met.Clear();
            _met.Add(EnemyKind.Crawler);
            Sfx.Play("click");
            _ui.ShowGame();
            _ui.Toast(Loc.T("msg.begin"), Art.Text);
        }

        public void NextSeed() { Seed = UnityEngine.Random.Range(1, 1000); MenuBackdrop(); }

        public void Restart()
        {
            if (_watched != null) WatchModel(_watched.Value);
            else NewGame(Rivals == null ? null : Players(Rivals.Cup));
        }

        private static List<ModelKind> Players(Tournament t)
        {
            var list = new List<ModelKind>();
            foreach (var c in t.All) if (!c.IsHuman) list.Add(c.Kind);
            return list;
        }

        /// <summary>То же самое на новой карте: и турнир, и партия против моделей.</summary>
        public void Again()
        {
            var t = (Cup ?? Rivals).Cup;
            bool versus = t.Human != null;
            var players = Players(t);
            Seed = UnityEngine.Random.Range(1, 1000);
            if (versus) NewGame(players); else StartCup(players, t.Maps);
        }

        public void SetMap(MapSize size, int lanes)
        {
            if (size == Size && lanes == Lanes) return;
            Size = size; Lanes = lanes;
            PlayerPrefs.SetInt("EvoSwarm.Size", (int)size);
            PlayerPrefs.SetInt("EvoSwarm.Lanes", lanes);
            Sfx.Play("click");
            MenuBackdrop();
        }

        // ----- Турнир моделей -----

        public void StartCup(List<ModelKind> models, int maps)
        {
            Remember();
            _inGame = false;
            Autopilot = false;
            Rivals = null;
            Cup = new CupRunner(new Tournament(models, maps, Configure(Level), _net, _brains)) { Explain = Thoughts };
            Cup.Changed = () => { Show(Cup.Session); CupCamera(); };
            Cup.Ended = () => { Sfx.Play("win"); _ui.ShowCupEnd(Cup.Cup); };
            Sfx.Play("wave");
            Cup.Watch(0);
            _focus = _focusTarget; _zoom = _zoomTarget;
            _ui.ShowCup();
        }

        private void CupCamera()
        {
            _focusTarget = new Vector3(3.1f, 0, -.7f) * _scale;
            _zoomTarget = 24f * _scale;
        }

        public void ToMenu() { MenuBackdrop(); _ui.ShowMenu(); }
        public void SetPaused(bool on) { _paused = on; if (Rivals != null) Rivals.Paused = on; _ui.ShowPause(on); }

        public void SetLanguage(Lang l)
        {
            if (l == Loc.Current) return;
            Loc.Set(l);
            Sfx.Play("click");
            _ui.Rebuild();
        }

        public void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        public void ContinueEndless()
        {
            _ended = false;
            Session.ContinueEndless();
            _ui.ShowGame();
        }

        // ----- Действия -----

        public void SetAutopilot(bool on)
        {
            if (on && _agent == null) { _ui.Toast(Loc.T("msg.noagent"), Art.Bad); return; }
            Autopilot = on;
            _autoSteps = 0;
            _seen = null;
            if (_agent is IThinker t) t.Explain = on && Thoughts;
            if (!on) _ui.HideThought();
            _pick = null; Select(null);
        }

        public void ToggleThoughts()
        {
            Thoughts = !Thoughts;
            if (Cup != null) Cup.Explain = Thoughts;
            if (Autopilot && _agent is IThinker t) t.Explain = Thoughts;
            _seen = null;
            if (!Thoughts) _ui.HideThought();
        }

        /// <summary>Показывает новое решение модели, за которой наблюдаем.</summary>
        private void ShowThoughts()
        {
            if (!Thoughts) return;
            var t = Cup != null ? Cup.Thought : _inGame && Autopilot && _agent is IThinker a ? a.Last : null;
            if (t == null || t == _seen) return;
            _seen = t;
            if (Cup != null) _ui.ShowThought(t, Cup.Cup.All[Cup.Watched].Kind, false, new Vector2(-212, 24), 0);
            else _ui.ShowThought(t, _agentKind, false, new Vector2(0, 24), 0);
        }

        /// <summary>Совет игроку: лучшая модель решает за него, но ничего не делает.</summary>
        public void Advise()
        {
            if (!_inGame || Autopilot || Session.Phase != Phase.Build) return;
            if (!(_brains.Create(_brains.Best, 1) is IThinker t)) return;
            Sfx.Play("click");
            _ui.ShowThought(t.Think(Session), _brains.Best, true, new Vector2(0, 180), 14);
        }

        public void PickBuild(TowerType t)
        {
            if (Autopilot) return;
            _pick = _pick == t ? (TowerType?)null : t;
            Select(null);
            _hoverCell = -2;
            Sfx.Play("click");
        }

        private void Select(Tower t) { _selected = t; if (Board != null) Board.Select(t); }

        public void UpgradeSelected()
        {
            if (_selected == null) return;
            bool ok = Session.TryUpgrade(_selected);
            Sfx.Play(ok ? "upgrade" : "deny");
            if (ok) Board.Select(_selected);
        }

        public void SellSelected()
        {
            if (_selected == null || !Session.Sell(_selected)) return;
            Sfx.Play("sell");
            Select(null);
        }

        public void CycleMode()
        {
            if (_selected == null) return;
            _selected.Mode = (TargetMode)(((int)_selected.Mode + 1) % 3);
            Sfx.Play("click");
        }

        public void StartWave()
        {
            if (Session.Phase != Phase.Build) return;
            if (!Autopilot) _ui.HideThought();
            Session.StartWave();
            _forecastKey = -1;
            Sfx.Play("wave");
            Board.KillGold = (int)(Balance.Bounty(Session.Wave) * Session.NextPlan.BountyMul);
            if (!_inGame) return;
            var plan = Session.NextPlan;
            _ui.Banner(Loc.F("wave", Session.Wave), plan.Modifier != WaveModifier.None ? Loc.T("mod." + (int)plan.Modifier) : plan.HasElite ? Loc.T("alpha") : "");
        }

        public void TogglePaths() { Board.ShowPaths = !Board.ShowPaths; Board.MarkDirty(); }
        public void ToggleHeat() { Board.ShowHeat = !Board.ShowHeat; Board.MarkDirty(); }

        // ----- Кадр -----

        private void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, .05f);
            if (_inGame) HandleInput();
            else if (InputX.Down(GameKey.Escape)) _ui.CloseTop();
            if (Cup != null) Cup.Advance(dt);
            else if (!_paused && !_ended) Advance(dt);
            if (Rivals != null) { if (!_ended) Rivals.Speed = Speed; Rivals.Follow(Session, dt); }
            ShowThoughts();
            MoveCamera(dt);
            if (Cup != null)
            {
                Board.KillGold = Balance.Bounty(Session.Wave);
                Board.Render(Cup.Alpha, Cup.Paused ? 0 : dt * (Cup.Speed == 0 ? 8 : Mathf.Min(Cup.Speed, 8)));
                _ui.RefreshCup(Cup, dt);
            }
            else Board.Render(_paused ? 1 : Mathf.Clamp01(_acc / Balance.Dt), _paused ? 0 : dt * Speed);
            UpdateForecast();
            if (Session.NextPlan != _portrait) { _portrait = Session.NextPlan; Studio.SetSwarm(_portrait); Board.SetPlan(_portrait); MeetNewKinds(); }
            _ui.Refresh(_inGame ? Session : null, _pick, _selected, _forecast, dt);
        }

        private void Advance(float dt)
        {
            switch (Session.Phase)
            {
                case Phase.Evolving:
                    _evoTimer += dt * Speed;
                    if (_evoTimer < .16f) break;
                    _evoTimer = 0;
                    Session.StepEvolution();
                    _autoSteps = 0; _autoTimer = -.5f;
                    break;
                case Phase.Build:
                    if (Autopilot) RunAutopilot(dt);
                    break;
                case Phase.Wave:
                    _acc += dt * Speed;
                    while (_acc >= Balance.Dt && Session.Phase == Phase.Wave)
                    {
                        _acc -= Balance.Dt;
                        Session.StepWave(Balance.Dt);
                    }
                    if (Session.Phase != Phase.Wave) WaveEnded();
                    break;
            }
        }

        private void RunAutopilot(float dt)
        {
            _autoTimer += dt * Speed;
            // На скорости ×1 с мыслями ИИ ходит медленнее, чтобы их можно было прочитать.
            if (_autoTimer < (_inGame && Thoughts && Speed == 1 ? 1.2f : .22f)) return;
            _autoTimer = 0;
            if (_autoSteps++ < 40 && _agent.Act(Session)) { Sfx.Play("build", _inGame ? 1 : .4f); return; }
            StartWave();
        }

        private void WaveEnded()
        {
            _acc = 0;
            if (Session.Phase == Phase.Won || Session.Phase == Phase.Lost)
            {
                if (!_inGame) { MenuBackdrop(); return; }
                _ended = true;
                _pick = null; Select(null);
                // В бесконечном режиме рекорд — пройденные волны, в кампании — очки.
                string key = Session.Endless ? "EvoSwarm.BestWave" : "EvoSwarm.Best";
                int result = Session.Endless ? Session.History.Count - 1 : Session.Score;
                bool record = !Autopilot && result > PlayerPrefs.GetInt(key, 0);
                if (record) { PlayerPrefs.SetInt(key, result); PlayerPrefs.Save(); }
                SaveCsv();
                Sfx.Play(Session.Phase == Phase.Won ? "win" : "lose");
                if (Rivals == null) _ui.ShowEnd(Session, record);
                else _ui.Banner(Loc.T(Session.Phase == Phase.Won ? "end.win" : "end.lose"), Loc.T("versus.wait"), 30);
            }
            else if (_inGame)
            {
                var h = Session.History[Session.History.Count - 1];
                _ui.Toast(h.Leaked == 0 ? Loc.T("msg.clean") : Loc.F("msg.leaked", h.Leaked), h.Leaked == 0 ? Art.Good : Art.Accent);
            }
        }

        /// <summary>Журнал партий игрока: его можно анализировать теми же скриптами, что и данные ботов.</summary>
        private void SaveCsv()
        {
            var sb = new StringBuilder();
            var ci = CultureInfo.InvariantCulture;
            var map = Session.World.Map;
            foreach (var h in Session.History)
            {
                sb.Append(DateTime.Now.ToString("s", ci)).Append(',').Append(Session.Config.Seed).Append(',').Append(map.Kind).Append(',').Append(map.Lanes.Length).Append(',').Append(Session.Config.Difficulty).Append(',').Append(Session.Config.Mind).Append(',').Append(Session.Endless ? 1 : 0)
                  .Append(',').Append(Autopilot ? 1 : 0).Append(',').Append(h.Modifier)
                  .Append(',').Append(h.Wave).Append(',').Append(h.Count);
                for (int k = 1; k < Balance.Kinds; k++) sb.Append(',').Append(h.Kinds[k]);
                sb.Append(',').Append(h.Leaked)
                  .Append(',').Append(h.Predicted.ToString("0.###", ci)).Append(',').Append(h.Budget.ToString("0.###", ci)).Append(',').Append(h.Multiplier.ToString("0.##", ci));
                foreach (float v in h.Shares) sb.Append(',').Append(v.ToString("0.###", ci));
                sb.Append(',').Append(h.Caution.ToString("0.###", ci)).Append('\n');
            }
            AppendCsv("evoswarm_log.csv", "date,seed,size,lanes,difficulty,mind,endless,autopilot,modifier,wave,count,flyers,diggers,splitters,healers,leaked,predicted,budget,multiplier,health,speed,res_kinetic,res_fire,res_cold,res_electric,caution", sb.ToString());
        }

        /// <summary>Дописывает строки в файл данных. Если столбцы с прошлой версии изменились, старый файл откладывается.</summary>
        public static void AppendCsv(string name, string header, string rows)
        {
            try
            {
                string path = Path.Combine(Application.persistentDataPath, name);
                if (File.Exists(path))
                {
                    string first;
                    using (var r = new StreamReader(path)) first = r.ReadLine();
                    if (first != header) File.Move(path, path + "." + DateTime.Now.ToString("yyyyMMddHHmmss") + ".old");
                }
                if (!File.Exists(path)) rows = header + "\n" + rows;
                File.AppendAllText(path, rows);
                Debug.Log("Данные сохранены: " + path);
            }
            catch (Exception e) { Debug.LogWarning("Не удалось сохранить данные партии: " + e.Message); }
        }

        /// <summary>Знакомит игрока с видом врага, когда тот впервые появился в разведке.</summary>
        private void MeetNewKinds()
        {
            if (!_inGame) return;
            foreach (var g in _portrait.Genomes)
            {
                if (!_met.Add(g.Kind)) continue;
                _ui.Meet(g.Kind);
                Sfx.Play("wave");
                return;
            }
        }

        private void UpdateForecast()
        {
            if (Session.Phase != Phase.Build) return;
            int key = Session.World.Version * 100 + Session.Wave;
            if (key == _forecastKey) return;
            _forecastKey = key;
            _forecast = Session.Forecast();
        }

        // ----- Ввод -----

        private void HandleInput()
        {
            if (InputX.Down(GameKey.Escape))
            {
                if (_ui.CloseTop()) { }
                else if (_pick != null || _selected != null) { _pick = null; Select(null); }
                else if (!_ended) SetPaused(!_paused);
            }
            if (_paused || _ended) { Board.HideHover(); return; }
            if (InputX.Down(GameKey.H)) ToggleHeat();
            if (InputX.Down(GameKey.P)) TogglePaths();
            if (InputX.Down(GameKey.M)) ToggleThoughts();
            if (InputX.Down(GameKey.Q)) Advise();
            if (Autopilot) { Board.HideHover(); return; }
            for (int i = 0; i < Balance.TowerKinds; i++) if (InputX.Down(GameKey.Num1 + i)) PickBuild((TowerType)i);
            if (InputX.Down(GameKey.Space)) StartWave();
            if (InputX.Down(GameKey.U)) UpgradeSelected();
            if (InputX.Down(GameKey.X)) SellSelected();
            if (InputX.Down(GameKey.T)) CycleMode();
            if (InputX.RightDown) { _pick = null; Select(null); }

            int cell = -1;
            if (!InputX.OverUi)
            {
                var ray = _cam.ScreenPointToRay(InputX.Mouse);
                if (new Plane(Vector3.up, Vector3.zero).Raycast(ray, out float d)) cell = Board.CellAt(ray.GetPoint(d));
            }
            if (_pick != null && cell >= 0) HoverBuild(cell); else { Board.HideHover(); _hoverCell = -2; }
            if (cell >= 0 && InputX.LeftDown) Click(cell);
        }

        private void HoverBuild(int cell)
        {
            var type = _pick.Value;
            var w = Session.World;
            // Во время волны враги двигаются, поэтому проверка повторяется каждый кадр.
            if (cell != _hoverCell || _hoverVersion != w.Version || Session.Phase == Phase.Wave)
            {
                bool newCell = cell != _hoverCell || _hoverVersion != w.Version;
                _hoverCell = cell; _hoverVersion = w.Version;
                _hoverOk = w.CanBuild(cell);
                if (newCell)
                {
                    _hoverPath = null;
                    if (_hoverOk)
                    {
                        // A* показывает дороги, которые изменятся, если построить здесь.
                        _hoverPath = new List<List<int>>();
                        foreach (int gate in w.Map.Gates)
                            foreach (var lane in w.Map.Lanes)
                            {
                                float before = LanePath(w.Map, gate, lane, null);
                                w.Map.Built[cell] = GameMap.Tower;
                                var path = new List<int>();
                                float after = LanePath(w.Map, gate, lane, path);
                                w.Map.Built[cell] = GameMap.None;
                                if (after > before + .01f) _hoverPath.Add(path);
                            }
                    }
                }
            }
            bool ok = _hoverOk && Session.Gold >= Balance.Cost(type);
            Board.Hover(cell, ok, Balance.Stats(type, 1).Range, Art.TowerColor(type), _hoverPath);
        }

        private static float LanePath(GameMap m, int gate, Lane lane, List<int> path)
        {
            var a = Pathfinder.AStar(m, null, 0, gate, lane.Enter, out float first, out _);
            var b = Pathfinder.AStar(m, null, 0, lane.Exit, m.Base, out float second, out _);
            if (path != null && a != null && b != null) { path.AddRange(a); if (!lane.IsTunnel) b.RemoveAt(0); path.AddRange(b); }
            return first + second;
        }

        private void Click(int cell)
        {
            var existing = Session.World.TowerAt(cell);
            if (_pick != null && existing == null)
            {
                if (Session.TryBuild(_pick.Value, cell) != null) { Sfx.Play("build"); _ui.HideThought(); return; }
                Sfx.Play("deny");
                _ui.Toast(Loc.T(Session.Phase == Phase.Evolving ? "msg.wait"
                    : Session.Gold < Balance.Cost(_pick.Value) ? "msg.gold"
                    : Session.World.Map.Buildable(cell) ? "msg.block"
                    : Session.World.Map.Reserved(cell) || Session.World.Map.IsCrossing(cell) ? "msg.zone" : "msg.busy"), Art.Bad);
                return;
            }
            _pick = null;
            Select(existing);
            if (existing != null) Sfx.Play("click");
        }

        private void MoveCamera(float dt)
        {
            if (_inGame && !_paused && !_ended)
            {
                var move = Vector3.zero;
                if (InputX.Held(GameKey.A)) move.x--;
                if (InputX.Held(GameKey.D)) move.x++;
                if (InputX.Held(GameKey.W)) move.z++;
                if (InputX.Held(GameKey.S)) move.z--;
                _focusTarget += move * 9 * dt;
                _focusTarget.x = Mathf.Clamp(_focusTarget.x, -9 * _scale, 9 * _scale);
                _focusTarget.z = Mathf.Clamp(_focusTarget.z, -7 * _scale, 7 * _scale);
                if (!InputX.OverUi) _zoomTarget = Mathf.Clamp(_zoomTarget - InputX.Scroll * 1.6f, 9, 30 * Mathf.Max(1, _scale));
            }
            float k = 1 - Mathf.Exp(-8 * dt);
            _focus = Vector3.Lerp(_focus, _focusTarget, k);
            _zoom = Mathf.Lerp(_zoom, _zoomTarget, k);
            var rot = Quaternion.Euler(56, 0, 0);
            _shake = Mathf.MoveTowards(_shake, 0, dt * 1.6f);
            var jolt = ShakeOn && _inGame ? new Vector3(Mathf.Sin(Time.time * 61), 0, Mathf.Sin(Time.time * 47)) * _shake * .35f : Vector3.zero;
            _cam.transform.position = _focus + jolt - rot * Vector3.forward * (_zoom * 1.25f);
            _cam.transform.rotation = rot;
        }
    }
}
