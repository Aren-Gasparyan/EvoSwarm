using EvoSwarm.Core;
using UnityEngine;
using UnityEngine.UI;

namespace EvoSwarm.View
{
    /// <summary>Панель партии: золото и жизни, разведка роя, башни, соперники.</summary>
    public sealed partial class GameUi
    {
        private const float IntelShort = 462, IntelLong = 680, GeneWidth = 118;

        private RectTransform _hud, _tower, _boss, _bossFill, _bar, _intel, _genes, _forecastFill;
        private Text _gold, _lives, _wave, _intelTitle, _intelInfo, _intelMod, _forecast, _forecastNote, _caution, _towerTitle, _towerStats, _shown;
        private Button _start, _upgrade, _sell, _targetBtn, _auto, _pathBtn, _heatBtn, _advice, _moreBtn;
        private Image _startGlow;
        private Button[] _speed;
        private readonly Image[] _buildEdge = new Image[Balance.TowerKinds];
        private readonly Text[] _buildCost = new Text[Balance.TowerKinds];
        private readonly RectTransform[] _gene = new RectTransform[Genome.Shares];
        private readonly Text[] _geneText = new Text[Genome.Shares];
        private readonly Text[] _kindCount = new Text[Balance.Kinds];
        private readonly Image[] _kindChip = new Image[Balance.Kinds];
        private float _goldShown, _goldPunch;
        private int _livesShown = -1;
        private bool _more;

        private void BuildHud()
        {
            _hud = UiKit.Rect("Hud", transform, MC, Vector2.zero, Vector2.zero);
            UiKit.Stretch(_hud, 0);

            var top = UiKit.Card("Top", _hud, TL, new Vector2(28, -24), new Vector2(480, 64), Glass);
            _lives = Stat(top, 22, "heart", Art.Bad);
            _gold = Stat(top, 156, "coin", Art.Accent);
            _wave = Stat(top, 314, "flag", Art.Gene[4]);

            UiKit.IconBtn(_hud, "pause", null, Glass, Art.Text, TR, new Vector2(-28, -24), new Vector2(64, 64), () => _app.SetPaused(true));
            var speed = UiKit.Card("Speed", _hud, TR, new Vector2(-102, -24), new Vector2(188, 64), Glass);
            _speed = new Button[3];
            for (int i = 0; i < 3; i++)
            {
                int k = 1 << i;
                _speed[i] = UiKit.Btn(speed, "×" + k, 21, Color.clear, Art.Text, ML, new Vector2(8 + i * 58, 0), new Vector2(56, 48), () => _app.Speed = k);
            }
            _auto = UiKit.IconBtn(_hud, "brain", Loc.T("ai"), Glass, Art.Text, TR, new Vector2(-300, -24), new Vector2(188, 64), () => _app.SetAutopilot(!_app.Autopilot), 19);

            BuildIntel();
            BuildBoss();
            BuildTowers();
            _hud.gameObject.SetActive(false);
        }

        private static Text Stat(Transform p, float x, string icon, Color c)
        {
            UiKit.Icon(p, icon, c, ML, new Vector2(x, 0), 32);
            return UiKit.Label(p, "", 27, Art.Text, ML, new Vector2(x + 44, 0), new Vector2(130, 46), TextAnchor.MiddleLeft, true);
        }

        private void BuildTowers()
        {
            _bar = UiKit.Card("Towers", _hud, BC, new Vector2(0, 24), new Vector2(690, 142), Glass);
            for (int i = 0; i < Balance.TowerKinds; i++)
            {
                var type = (TowerType)i;
                var b = UiKit.Btn(_bar, null, 0, new Color(0, 0, 0, .26f), Art.Text, ML, new Vector2(13 + i * 134, 0), new Vector2(128, 118), () => _app.PickBuild(type));
                var pic = UiKit.Panel("pic", b.transform, TC, new Vector2(0, -8), new Vector2(76, 76), Art.Ink);
                var raw = UiKit.Rect("image", pic, MC, Vector2.zero, new Vector2(70, 70)).gameObject.AddComponent<RawImage>();
                raw.texture = _app.Studio.Towers[i];
                raw.raycastTarget = false;
                UiKit.Label(b.transform, (i + 1).ToString(), 15, Art.Muted, TL, new Vector2(10, -7), new Vector2(18, 20), TextAnchor.MiddleLeft);
                UiKit.Icon(b.transform, "coin", Art.Accent, BC, new Vector2(-22, 9), 18);
                _buildCost[i] = UiKit.Label(b.transform, Balance.Cost(type).ToString(), 20, Art.Accent, BC, new Vector2(18, 4), new Vector2(52, 28), TextAnchor.MiddleLeft, true);
                _buildEdge[i] = UiKit.Outline(b.transform, Color.clear);
                Tip(b, Loc.Tower(i), Loc.TowerInfo(i), new Vector2(-268 + i * 134, 180));
            }

            _pathBtn = UiKit.IconBtn(_hud, "path", null, Glass, Art.Text, BL, new Vector2(28, 24), new Vector2(64, 64), _app.TogglePaths);
            _heatBtn = UiKit.IconBtn(_hud, "fire", null, Glass, Art.Text, BL, new Vector2(102, 24), new Vector2(64, 64), _app.ToggleHeat);
            _advice = UiKit.IconBtn(_hud, "bulb", Loc.T("advice"), Glass, Art.Text, BL, new Vector2(176, 24), new Vector2(174, 64), _app.Advise, 20);
            Tip(_pathBtn, Loc.T("paths"), Loc.T("paths.info"), new Vector2(-760, 100));
            Tip(_heatBtn, Loc.T("danger"), Loc.T("danger.info"), new Vector2(-760, 100));
            Tip(_advice, Loc.T("advice"), Loc.T("advice.info"), new Vector2(-700, 100));

            _tower = UiKit.Card("Tower", _hud, BL, new Vector2(28, 102), new Vector2(322, 262), Glass);
            _towerTitle = UiKit.Fit(UiKit.Label(_tower, "", 23, Art.Text, TL, new Vector2(20, -14), new Vector2(284, 34), TextAnchor.MiddleLeft, true), 15);
            _towerStats = UiKit.Fit(UiKit.Label(_tower, "", 17, Art.Muted, TL, new Vector2(20, -50), new Vector2(284, 72)), 12);
            _upgrade = UiKit.Btn(_tower, "", 19, Art.Accent, Art.Ink, BL, new Vector2(14, 72), new Vector2(294, 50), _app.UpgradeSelected);
            _targetBtn = UiKit.Btn(_tower, "", 16, Quiet, Art.Text, BL, new Vector2(14, 14), new Vector2(150, 48), _app.CycleMode);
            _sell = UiKit.Btn(_tower, "", 16, Quiet, Art.Text, BL, new Vector2(172, 14), new Vector2(136, 48), _app.SellSelected);
            _tower.gameObject.SetActive(false);
        }

        private void BuildIntel()
        {
            _intel = UiKit.Card("Intel", _hud, TR, new Vector2(-28, -108), new Vector2(330, IntelShort), Glass);
            var p = _intel;
            _intelTitle = UiKit.Fit(UiKit.Label(p, "", 29, Art.Text, TL, new Vector2(22, -18), new Vector2(180, 40), TextAnchor.MiddleLeft, true), 15);
            _intelInfo = UiKit.Fit(UiKit.Label(p, "", 17, Art.Muted, TL, new Vector2(22, -60), new Vector2(182, 62)), 12);
            var pic = UiKit.Panel("pic", p, TR, new Vector2(-16, -16), new Vector2(104, 104), Art.Ink);
            var raw = UiKit.Rect("image", pic, MC, Vector2.zero, new Vector2(96, 96)).gameObject.AddComponent<RawImage>();
            raw.texture = _app.Studio.Swarm;
            raw.raycastTarget = false;
            _shown = UiKit.Fit(UiKit.Label(pic, "", 14, Art.Text, BC, new Vector2(0, 3), new Vector2(96, 20), TextAnchor.MiddleCenter, true), 9);
            _shown.gameObject.AddComponent<Shadow>();
            for (int i = 0; i < Balance.Kinds; i++)
            {
                _kindChip[i] = UiKit.Panel("kind", p, TL, new Vector2(22 + i * 60, -143), new Vector2(16, 16), Art.Kind[i], UiKit.Spot).GetComponent<Image>();
                _kindCount[i] = UiKit.Label(p, "", 18, Art.Text, TL, new Vector2(43 + i * 60, -138), new Vector2(36, 26), TextAnchor.MiddleLeft, true);
            }
            _intelMod = UiKit.Fit(UiKit.Label(p, "", 17, Art.Gene[5], TL, new Vector2(22, -170), new Vector2(288, 26), TextAnchor.MiddleLeft, true), 11);
            UiKit.Panel("line", p, TL, new Vector2(22, -204), new Vector2(286, 1), new Color(1, 1, 1, .1f), false);
            UiKit.Fit(UiKit.Label(p, Loc.T("forecast"), 17, Art.Muted, TL, new Vector2(22, -214), new Vector2(286, 26), TextAnchor.MiddleLeft), 11);
            _forecast = UiKit.Label(p, "", 42, Art.Good, TL, new Vector2(20, -240), new Vector2(120, 54), TextAnchor.MiddleLeft, true);
            _forecastNote = UiKit.Fit(UiKit.Label(p, "", 16, Art.Muted, TL, new Vector2(134, -242), new Vector2(174, 50), TextAnchor.MiddleRight), 11);
            UiKit.Bar(p, TL, new Vector2(22, -302), new Vector2(286, 8), Art.Good, out _forecastFill);
            _moreBtn = UiKit.IconBtn(p, "down", Loc.T("genes"), Color.clear, Art.Muted, TL, new Vector2(10, -322), new Vector2(310, 38), () => { _more = !_more; LayIntel(); }, 17);

            _genes = UiKit.Rect("Genes", p, TL, new Vector2(0, -366), new Vector2(330, 216));
            for (int i = 0; i < Genome.Shares; i++)
            {
                float y = -i * 31;
                UiKit.Fit(UiKit.Label(_genes, Loc.Gene(i), 16, Art.Text, TL, new Vector2(22, y), new Vector2(132, 24), TextAnchor.MiddleLeft), 11);
                UiKit.Bar(_genes, TL, new Vector2(156, y - 8), new Vector2(GeneWidth, 9), Art.Gene[i], out _gene[i]);
                _geneText[i] = UiKit.Label(_genes, "", 15, Art.Muted, TR, new Vector2(-18, y), new Vector2(40, 24), TextAnchor.MiddleRight);
            }
            _caution = UiKit.Fit(UiKit.Label(_genes, "", 16, Art.Muted, TL, new Vector2(22, -188), new Vector2(286, 24), TextAnchor.MiddleLeft), 11);

            _startGlow = UiKit.Panel("glow", p, BC, new Vector2(0, 9), new Vector2(312, 82), BoardView.Alpha(Art.Accent, .2f)).GetComponent<Image>();
            _start = UiKit.Btn(p, "", 24, Art.Accent, Art.Ink, BC, new Vector2(0, 16), new Vector2(298, 68), _app.StartWave);
            LayIntel();
        }

        private void LayIntel()
        {
            _genes.gameObject.SetActive(_more);
            _intel.sizeDelta = new Vector2(330, _more ? IntelLong : IntelShort);
            _moreBtn.transform.Find("icon").localEulerAngles = new Vector3(0, 0, _more ? 180 : 0);
        }

        private void BuildBoss()
        {
            _boss = UiKit.Card("Boss", _hud, TC, new Vector2(0, -24), new Vector2(360, 64), Glass);
            UiKit.Label(_boss, Loc.T("alpha"), 18, Art.Accent, TC, new Vector2(0, -7), new Vector2(320, 26), TextAnchor.MiddleCenter, true);
            UiKit.Bar(_boss, BC, new Vector2(0, 14), new Vector2(316, 10), Art.Bad, out _bossFill);
            _boss.gameObject.SetActive(false);
        }

        public void ShowGame()
        {
            Screens(false, false, true, false);
            bool versus = _app.Rivals != null;
            _auto.gameObject.SetActive(!versus);
            BuildRivals(versus ? _app.Rivals.Cup : null);
            _livesShown = -1;
            _goldShown = -1;
        }

        // ----- Обновление -----

        public void Refresh(GameSession s, TowerType? pick, Tower selected, float forecast, float dt)
        {
            Animate(dt);
            RefreshLaneTags();
            RefreshThought(dt);
            if (s == null) return;
            // Золото не прыгает, а быстро докручивается до нужного числа.
            if (_goldShown < 0) _goldShown = s.Gold;
            if (Mathf.Abs(s.Gold - _goldShown) > .5f) _goldPunch = 1;
            _goldShown = Mathf.Abs(s.Gold - _goldShown) < 1 ? s.Gold : Mathf.Lerp(_goldShown, s.Gold, 1 - Mathf.Exp(-14 * dt));
            _goldPunch = Mathf.MoveTowards(_goldPunch, 0, dt * 5);
            _gold.text = Mathf.RoundToInt(_goldShown).ToString();
            _gold.color = Color.Lerp(Art.Text, Art.Accent, _goldPunch);
            if (_livesShown != s.Lives) { _livesShown = s.Lives; _lives.text = s.Lives.ToString(); }
            _lives.color = s.Lives <= 5 ? Color.Lerp(Art.Bad, Art.Text, .5f + .5f * Mathf.Sin(Time.time * 6)) : Art.Text;
            _wave.text = s.Endless ? s.Wave.ToString() : Mathf.Min(s.Wave, Balance.WavesToWin) + " / " + Balance.WavesToWin;
            for (int i = 0; i < 3; i++) Paint(_speed[i], _app.Speed == 1 << i, true);
            PaintGlass(_auto, _app.Autopilot); PaintGlass(_pathBtn, _app.Board.ShowPaths); PaintGlass(_heatBtn, _app.Board.ShowHeat);
            bool ai = _app.Autopilot;
            if (_bar.gameObject.activeSelf == ai) { _bar.gameObject.SetActive(!ai); _advice.gameObject.SetActive(!ai); }
            _advice.interactable = s.Phase == Phase.Build;
            for (int i = 0; i < _buildEdge.Length; i++)
            {
                _buildEdge[i].color = pick == (TowerType)i ? Art.Accent : Color.clear;
                _buildCost[i].color = s.Gold >= Balance.Cost((TowerType)i) ? Art.Accent : Art.Bad;
            }
            RefreshIntel(s, forecast);
            RefreshBoss(s);
            RefreshRivals(dt);
            _tower.gameObject.SetActive(selected != null);
            if (selected != null) RefreshTower(s, selected);
        }

        private static void PaintGlass(Button b, bool on)
        {
            Paint(b, on);
            if (!on) b.GetComponent<Image>().color = Glass;
        }

        private void RefreshBoss(GameSession s)
        {
            float hp = 0, max = 0;
            foreach (var e in s.World.Enemies) if (e.Elite && e.Active) { hp += e.Hp; max += e.MaxHp; }
            if (_boss.gameObject.activeSelf != max > 0) _boss.gameObject.SetActive(max > 0);
            if (max > 0) _bossFill.sizeDelta = new Vector2(Mathf.Max(0, 316 * hp / max), 10);
        }

        private void RefreshIntel(GameSession s, float forecast)
        {
            var plan = s.NextPlan;
            bool evolving = s.Phase == Phase.Evolving, wave = s.Phase == Phase.Wave;
            string mind = Loc.F("mind", Loc.T("mind." + (int)s.Config.Mind));
            _intelTitle.text = Loc.F("wave", s.Endless ? s.Wave : Mathf.Min(s.Wave, Balance.WavesToWin));
            _intelInfo.text = (evolving ? Loc.F("evolving", s.GenerationsDone)
                : wave ? Loc.F("wave.info", s.Runner.Killed, plan.Genomes.Length, s.Runner.Leaked)
                : Loc.F("plan.info", plan.Genomes.Length)) + "\n" + (wave ? "" : mind);
            _intelMod.text = evolving ? "" : plan.Modifier != WaveModifier.None ? Loc.T("mod." + (int)plan.Modifier) : plan.HasElite ? Loc.T("plan.alpha") : "";
            for (int i = 0; i < Balance.Kinds; i++)
            {
                int n = plan.CountKind((EnemyKind)i);
                _kindCount[i].text = n.ToString();
                _kindCount[i].color = n > 0 ? Art.Text : BoardView.Alpha(Art.Muted, .45f);
                _kindChip[i].color = BoardView.Alpha(Art.Kind[i], n > 0 ? 1 : .25f);
            }
            _shown.text = Loc.T("kind." + (int)_app.Studio.Shown);
            _shown.color = Art.Kind[(int)_app.Studio.Shown];
            if (_more)
            {
                var m = plan.MeanShares();
                for (int i = 0; i < m.Length; i++)
                {
                    _gene[i].sizeDelta = new Vector2(Mathf.Lerp(_gene[i].sizeDelta.x, Mathf.Max(9, GeneWidth * Mathf.Clamp01(m[i] * 1.8f)), .15f), 9);
                    _geneText[i].text = Mathf.RoundToInt(m[i] * 100) + "%";
                }
                float c = plan.MeanCaution();
                _caution.text = Loc.F("caution", Mathf.RoundToInt(c * 100), Loc.T(c > .6f ? "caution.hi" : c < .35f ? "caution.lo" : "caution.mid"));
            }
            if (forecast >= 0)
            {
                var col = forecast < .12f ? Art.Good : forecast < .4f ? Art.Accent : Art.Bad;
                _forecast.text = Mathf.RoundToInt(forecast * 100) + "%"; _forecast.color = col;
                _forecastNote.text = Loc.T(wave ? "fc.start" : forecast < .12f ? "fc.good" : forecast < .4f ? "fc.mid" : "fc.bad");
                _forecastFill.sizeDelta = new Vector2(Mathf.Lerp(_forecastFill.sizeDelta.x, Mathf.Max(8, 286 * forecast), .2f), 8);
                _forecastFill.GetComponent<Image>().color = col;
            }
            bool ready = s.Phase == Phase.Build && !_app.Autopilot;
            _start.interactable = ready;
            _startGlow.color = BoardView.Alpha(Art.Accent, ready ? .16f + .12f * Mathf.Sin(Time.time * 3.5f) : 0);
            UiKit.SetText(_start, Loc.T(evolving ? "start.wait" : wave ? "start.on" : "start"));
        }

        private void RefreshTower(GameSession s, Tower t)
        {
            var st = t.Stats;
            bool wall = t.Type == TowerType.Wall;
            string name = Loc.Tower((int)t.Type);
            _towerTitle.text = wall ? name : Loc.F("tw.level", name, t.Level);
            _towerStats.text = wall ? Loc.T("tw.wall")
                : Loc.F("tw.damage", st.Damage.ToString("0"), st.Range.ToString("0.0"))
                  + (st.Slow > 0 ? Loc.F("tw.slow", Mathf.RoundToInt(st.Slow * 100)) : st.Chain > 0 ? Loc.F("tw.chain", st.Chain) : st.Splash > 0 ? Loc.F("tw.splash", st.Splash.ToString("0.0")) : "")
                  + "\n" + Loc.F("tw.done", t.Kills);
            bool canUp = !wall && t.Level < s.MaxLevel;
            _upgrade.gameObject.SetActive(!wall);
            _targetBtn.gameObject.SetActive(!wall && t.Type != TowerType.Frost);
            int cost = canUp ? Balance.UpgradeCost(t.Type, t.Level) : 0;
            _upgrade.interactable = canUp && s.Gold >= cost;
            UiKit.SetText(_upgrade, canUp ? Loc.F("tw.upgrade", cost) : Loc.T("tw.max"));
            UiKit.SetText(_targetBtn, Loc.F("tw.target", Loc.T("tg." + (int)t.Mode)));
            UiKit.SetText(_sell, Loc.F("tw.sell", Balance.SellValue(t.Type, t.Level)));
        }
    }
}
