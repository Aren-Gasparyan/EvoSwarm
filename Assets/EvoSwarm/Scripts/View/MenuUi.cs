using System;
using System.Collections.Generic;
using EvoSwarm.Core;
using UnityEngine;
using UnityEngine.UI;

namespace EvoSwarm.View
{
    /// <summary>Во что играем: от этого зависит, что спрашивает экран подготовки.</summary>
    public enum PlayMode { Solo = 0, Versus = 1, Cup = 2, Watch = 3 }

    /// <summary>Главное меню, общий для всех режимов экран подготовки, настройки, пауза и справка.</summary>
    public sealed partial class GameUi
    {
        /// <summary>Цвета участников: одни и те же в списке, таблице и на графике. Последний — человек.</summary>
        public static readonly Color[] ModelColor =
        {
            Art.Hex("4DA3FF"), Art.Hex("FF8A4D"), Art.Hex("6EDB8F"), Art.Hex("C99BFF"), Art.Hex("FFE066"), Art.Hex("9FB0C2"), Art.Hex("FF6B9E"), Art.Hex("FFFFFF")
        };
        private static readonly int[] MapCounts = { 1, 3, 5, 10 };
        private static readonly string[] ModeIcon = { "play", "versus", "cup", "eye" };
        private const float Left = 112, Wide = 760;

        private RectTransform _menu, _setup, _settings, _pause, _help;
        private PlayMode _mode;
        private Button[] _waves, _level, _mindBtn, _sizeBtn, _laneBtn, _countBtn;
        private Button[] _modelBtn;
        private Text _wavesNote, _levelNote, _mindNote, _modelNote, _mapText;
        private Button _go;
        private ModelKind _told = ModelKind.Dqn;
        private int _count = 3;
        private ModelKind _watch = ModelKind.Dqn;
        private readonly List<ModelKind> _rivals = new List<ModelKind> { ModelKind.Ppo, ModelKind.Dqn, ModelKind.Evolved };
        private readonly List<ModelKind> _players = new List<ModelKind> { ModelKind.Ppo, ModelKind.Dqn, ModelKind.Evolved, ModelKind.Lookahead };

        // ----- Меню -----

        private void BuildMenu()
        {
            _menu = UiKit.Rect("Menu", transform, MC, Vector2.zero, Vector2.zero);
            UiKit.Stretch(_menu, 0);
            Backdrop(_menu, 1180);
            var logo = UiKit.Label(_menu, "Evo<color=#FFB84D>Swarm</color>", 112, Art.Text, TL, new Vector2(Left - 6, -108), new Vector2(760, 130), TextAnchor.MiddleLeft, true);
            UiKit.SetFont(logo, true, false, "ExtraBold", true);
            Shade(logo);
            UiKit.Fit(UiKit.Label(_menu, Loc.T("subtitle"), 25, Art.Muted, TL, new Vector2(Left, -240), new Vector2(620, 40), TextAnchor.MiddleLeft), 16);

            for (int i = 0; i < 4; i++)
            {
                var mode = (PlayMode)i;
                bool main = i == 0;
                var b = UiKit.Btn(_menu, null, 0, main ? Art.Accent : Glass, Art.Text, TL, new Vector2(Left, -326 - i * 108), new Vector2(520, 94), () => ShowSetup(mode));
                var well = UiKit.Panel("well", b.transform, ML, new Vector2(16, 0), new Vector2(62, 62), main ? new Color(0, 0, 0, .12f) : Quiet);
                UiKit.Icon(well, ModeIcon[i], main ? Art.Ink : Art.Accent, MC, Vector2.zero, 32);
                UiKit.Fit(UiKit.Label(b.transform, Loc.T("play." + i), 27, main ? Art.Ink : Art.Text, TL, new Vector2(98, -15), new Vector2(404, 36), TextAnchor.MiddleLeft, true), 16);
                UiKit.Fit(UiKit.Label(b.transform, Loc.T("play." + i + ".info"), 18, main ? new Color(.1f, .12f, .16f, .78f) : Art.Muted, TL, new Vector2(98, -50), new Vector2(404, 28), TextAnchor.MiddleLeft), 12);
            }

            UiKit.IconBtn(_menu, "gear", Loc.T("settings"), Glass, Art.Text, BL, new Vector2(Left, 84), new Vector2(184, 56), () => Open(_settings), 19);
            UiKit.IconBtn(_menu, "help", Loc.T("howto"), Glass, Art.Text, BL, new Vector2(Left + 192, 84), new Vector2(188, 56), () => Open(_help), 19);
            UiKit.IconBtn(_menu, "power", Loc.T("quit"), Glass, Art.Text, BL, new Vector2(Left + 388, 84), new Vector2(132, 56), _app.Quit, 19);
            Languages(_menu, TR, new Vector2(-36, -36), 270, 52);
        }

        private static void Backdrop(RectTransform root, float width)
        {
            var f = UiKit.Panel("fade", root, ML, Vector2.zero, Vector2.zero, new Color(.045f, .065f, .095f, .94f), UiKit.Fade);
            f.anchorMin = Vector2.zero; f.anchorMax = new Vector2(0, 1); f.pivot = new Vector2(0, .5f);
            f.sizeDelta = new Vector2(width, 0); f.anchoredPosition = Vector2.zero;
        }

        private void Languages(Transform p, Vector2 anchor, Vector2 pos, float width, float height)
        {
            var holder = UiKit.Rect("languages", p, anchor, pos, new Vector2(width, height));
            var b = UiKit.Choice(holder, Vector2.zero, width, height, new[] { "Рус", "Eng", "Հայ" }, 19, i => _app.SetLanguage((Lang)i));
            UiKit.SetFont(b[2].transform.Find("text").GetComponent<Text>(), true, true);
            Paint(b, (int)Loc.Current);
        }

        // ----- Подготовка партии: один экран на все режимы -----

        private void BuildSetup()
        {
            _setup = UiKit.Rect("Setup", transform, MC, Vector2.zero, Vector2.zero);
            UiKit.Stretch(_setup, 0);
        }

        public void ShowSetup(PlayMode mode)
        {
            _mode = mode;
            Screens(false, true, false, false);
            for (int i = _setup.childCount - 1; i >= 0; i--) { _setup.GetChild(i).gameObject.SetActive(false); Destroy(_setup.GetChild(i).gameObject); }
            Backdrop(_setup, 1420);
            UiKit.IconBtn(_setup, "back", null, Glass, Art.Text, TL, new Vector2(Left - 74, -58), new Vector2(56, 56), () => ShowMenu());
            UiKit.Fit(UiKit.Label(_setup, Loc.T("play." + (int)mode), 46, Art.Text, TL, new Vector2(Left, -54), new Vector2(Wide, 64), TextAnchor.MiddleLeft, true), 24);

            float y = -146;
            if (mode == PlayMode.Solo)
            {
                Head("set.length", ref y);
                _waves = UiKit.Choice(_setup, new Vector2(Left, y), Wide, 58, new[] { Loc.T("mode.campaign"), Loc.T("mode.endless") }, 21, i => { _app.Endless = i == 1; RefreshSetup(); });
                _wavesNote = Note(ref y, 58);
            }
            else ChooseModels(mode, ref y);

            Head("set.level", ref y);
            _level = UiKit.Choice(_setup, new Vector2(Left, y), Wide, 58, new[] { Loc.T("diff.0"), Loc.T("diff.1"), Loc.T("diff.2") }, 21, i => { _app.Level = (Difficulty)i; RefreshSetup(); });
            _levelNote = Note(ref y, 58);

            Head("set.mind", ref y);
            _mindBtn = UiKit.Choice(_setup, new Vector2(Left, y), Wide, 58, new[] { Loc.T("mind.0"), Loc.T("mind.1"), Loc.T("mind.2"), Loc.T("mind.3") }, 21, i => { _app.Mind = (MindKind)i; RefreshSetup(); });
            _mindNote = Note(ref y, 58);

            Head("set.map", ref y);
            _sizeBtn = UiKit.Choice(_setup, new Vector2(Left, y), Wide, 54, new[] { Loc.T("size.0"), Loc.T("size.1"), Loc.T("size.2"), Loc.T("size.3") }, 19, i => { _app.SetMap((MapSize)i, _app.Lanes); RefreshSetup(); });
            y -= 62;
            UiKit.Label(_setup, Loc.T("map.lanes"), 19, Art.Muted, TL, new Vector2(Left + 4, y), new Vector2(130, 54), TextAnchor.MiddleLeft);
            _laneBtn = UiKit.Choice(_setup, new Vector2(Left + 140, y), Wide - 140, 54, new[] { Loc.T("size.0"), "2", "3", "4", "5" }, 19, i => { _app.SetMap(_app.Size, i == 0 ? 0 : i + 1); RefreshSetup(); });
            y -= 62;
            _mapText = UiKit.Fit(UiKit.Label(_setup, "", 19, Art.Muted, TL, new Vector2(Left + 4, y), new Vector2(Wide - 240, 50), TextAnchor.MiddleLeft), 13);
            UiKit.IconBtn(_setup, "dice", Loc.T("map.other"), Glass, Art.Text, TL, new Vector2(Left + Wide - 220, y), new Vector2(220, 50), () => { _app.NextSeed(); RefreshSetup(); }, 18);

            _go = UiKit.Btn(_setup, Loc.T("go." + (int)mode), 28, Art.Accent, Art.Ink, BL, new Vector2(Left, 44), new Vector2(Wide, 78), Go);
            RefreshSetup();
        }

        private void Head(string key, ref float y)
        {
            UiKit.Label(_setup, Loc.T(key), 20, Art.Text, TL, new Vector2(Left + 4, y), new Vector2(Wide, 30), TextAnchor.MiddleLeft, true);
            y -= 36;
        }

        /// <summary>Строка пояснения под выбором: рассказывает только о выбранном варианте.</summary>
        private Text Note(ref float y, float control)
        {
            var t = UiKit.Fit(UiKit.Label(_setup, "", 18, Art.Muted, TL, new Vector2(Left + 4, y - control - 5), new Vector2(Wide - 8, 28), TextAnchor.MiddleLeft), 12);
            y -= control + 46;
            return t;
        }

        private List<ModelKind> Chosen => _mode == PlayMode.Versus ? _rivals : _players;
        private int MostModels => _mode == PlayMode.Versus ? 4 : 6;

        private void ChooseModels(PlayMode mode, ref float y)
        {
            _rivals.RemoveAll(k => !_app.HasModel(k)); _players.RemoveAll(k => !_app.HasModel(k));
            if (!_app.HasModel(_watch)) _watch = ModelKind.Lookahead;
            Head(mode == PlayMode.Versus ? "set.rivals" : mode == PlayMode.Cup ? "set.players" : "set.watch", ref y);
            _modelBtn = new Button[Brains.Count];
            for (int i = 0; i < Brains.Count; i++)
            {
                var kind = (ModelKind)i;
                // Четыре в верхнем ряду, три в нижнем.
                int col = i < 4 ? i : i - 4, row = i / 4;
                float w = row == 0 ? (Wide - 24) / 4 : (Wide - 16) / 3;
                var b = _modelBtn[i] = UiKit.Btn(_setup, null, 0, Quiet, Art.Text, TL, new Vector2(Left + col * (w + 8), y - row * 64), new Vector2(w, 56), () => Pick(kind));
                UiKit.Panel("chip", b.transform, ML, new Vector2(16, 0), new Vector2(16, 16), ModelColor[i], UiKit.Spot);
                var t = UiKit.Fit(UiKit.Label(b.transform, Loc.T("model." + i), 19, Art.Text, ML, new Vector2(42, 0), new Vector2(w - 52, 46), TextAnchor.MiddleLeft, true), 11);
                t.gameObject.name = "text";
                b.interactable = _app.HasModel(kind);
            }
            _modelNote = UiKit.Fit(UiKit.Label(_setup, "", 18, Art.Muted, TL, new Vector2(Left + 4, y - 125), new Vector2(Wide - 8, 42), TextAnchor.MiddleLeft), 12);
            y -= 178;
            if (mode != PlayMode.Cup) return;
            UiKit.Label(_setup, Loc.T("cup.maps"), 19, Art.Muted, TL, new Vector2(Left + 4, y), new Vector2(130, 50), TextAnchor.MiddleLeft);
            _countBtn = UiKit.Choice(_setup, new Vector2(Left + 140, y), Wide - 140, 50, new[] { "1", "3", "5", "10" }, 19, i => { _count = MapCounts[i]; RefreshSetup(); });
            y -= 66;
        }

        private void Pick(ModelKind k)
        {
            _told = k;
            if (_mode == PlayMode.Watch) _watch = k;
            else if (!Chosen.Remove(k) && Chosen.Count < MostModels) Chosen.Add(k);
            Chosen.Sort();
            RefreshSetup();
        }

        private void RefreshSetup()
        {
            if (_mode == PlayMode.Solo)
            {
                Paint(_waves, _app.Endless ? 1 : 0);
                int score = PlayerPrefs.GetInt("EvoSwarm.Best", 0), wave = PlayerPrefs.GetInt("EvoSwarm.BestWave", 0);
                string record = _app.Endless ? wave > 0 ? Loc.F("best.endless", wave) : "" : score > 0 ? Loc.F("best", score) : "";
                _wavesNote.text = Loc.T(_app.Endless ? "mode.endless.info" : "mode.campaign.info") + (record == "" ? "" : "  •  " + record);
            }
            else
            {
                for (int i = 0; i < _modelBtn.Length; i++)
                {
                    var kind = (ModelKind)i;
                    bool on = _mode == PlayMode.Watch ? _watch == kind : Chosen.Contains(kind);
                    _modelBtn[i].GetComponent<Image>().color = on ? Color.Lerp(Art.Panel, ModelColor[i], .34f) : Quiet;
                    _modelBtn[i].transform.Find("text").GetComponent<Text>().color = on ? Art.Text : Art.Muted;
                }
                var told = _mode == PlayMode.Watch ? _watch : _told;
                _modelNote.text = Loc.T(_app.HasModel(told) ? "model." + (int)told + ".info" : "model.none");
                if (_mode == PlayMode.Cup) Paint(_countBtn, Array.IndexOf(MapCounts, _count));
            }
            Paint(_level, (int)_app.Level);
            _levelNote.text = Loc.T("diff." + (int)_app.Level + ".info");
            Paint(_mindBtn, (int)_app.Mind);
            _mindNote.text = Loc.T("mind." + (int)_app.Mind + ".info");
            Paint(_sizeBtn, (int)_app.Size);
            Paint(_laneBtn, _app.Lanes == 0 ? 0 : _app.Lanes - 1);
            _mapText.text = _app.Session == null ? "" : MapText(_app.Seed, _app.Session.World.Map);
            _go.interactable = _mode == PlayMode.Solo || _mode == PlayMode.Watch || Chosen.Count >= (_mode == PlayMode.Cup ? 2 : 1);
        }

        private static string MapText(int seed, GameMap m) =>
            Loc.F("map", seed, Loc.T(Theme.For(seed).Key) + ", " + Loc.T(m.IsRiver ? "map.river" : "map.ridge") + ", " + Loc.F("map.count", m.Lanes.Length));

        private void Go()
        {
            switch (_mode)
            {
                case PlayMode.Solo: _app.NewGame(null); break;
                case PlayMode.Versus: _app.NewGame(_rivals); break;
                case PlayMode.Cup: _app.StartCup(new List<ModelKind>(_players), _count); break;
                default: _app.WatchModel(_watch); break;
            }
        }

        // ----- Настройки, пауза, справка -----

        private void BuildSettings()
        {
            _settings = Modal("Settings", transform, new Vector2(680, 470), out var p);
            Title(p, Loc.T("settings"));
            Volume(p, -116, "music", () => _app.Sfx.MusicVolume, v => _app.Sfx.SetVolumes(_app.Sfx.FxVolume, v));
            Volume(p, -180, "sounds", () => _app.Sfx.FxVolume, v => { _app.Sfx.SetVolumes(v, _app.Sfx.MusicVolume); _app.Sfx.Play("build"); });
            Switch(p, -244, "shake", () => _app.ShakeOn, v => _app.ShakeOn = v);
            Switch(p, -308, "fullscreen", () => Screen.fullScreen, v => Screen.fullScreen = v);
            UiKit.Btn(p, Loc.T("done"), 24, Art.Accent, Art.Ink, BC, new Vector2(0, 32), new Vector2(592, 62), () => _settings.gameObject.SetActive(false));
            _settings.gameObject.SetActive(false);
        }

        private static void Volume(Transform p, float y, string key, Func<float> get, Action<float> set)
        {
            UiKit.Label(p, Loc.T(key), 22, Art.Text, TL, new Vector2(46, y), new Vector2(260, 50), TextAnchor.MiddleLeft);
            UiKit.Bar(p, TL, new Vector2(400, y - 19), new Vector2(172, 12), Art.Accent, out var fill);
            void Show() => fill.sizeDelta = new Vector2(Mathf.Max(0, 172 * get()), 12);
            void Step(float d) { set(Mathf.Round((get() + d) * 10) / 10); Show(); }
            UiKit.Btn(p, "−", 28, Quiet, Art.Text, TL, new Vector2(338, y), new Vector2(50, 50), () => Step(-.1f));
            UiKit.Btn(p, "+", 28, Quiet, Art.Text, TL, new Vector2(586, y), new Vector2(50, 50), () => Step(.1f));
            Show();
        }

        private static void Switch(Transform p, float y, string key, Func<bool> get, Action<bool> set)
        {
            UiKit.Label(p, Loc.T(key), 22, Art.Text, TL, new Vector2(46, y), new Vector2(290, 50), TextAnchor.MiddleLeft);
            bool on = get();
            Button[] b = null;
            b = UiKit.Choice(p, new Vector2(338, y), 298, 50, new[] { Loc.T("off"), Loc.T("on") }, 19, i => { on = i == 1; set(on); Paint(b, i); });
            Paint(b, on ? 1 : 0);
        }

        private void BuildPause()
        {
            _pause = Modal("Pause", transform, new Vector2(440, 478), out var p);
            UiKit.Label(p, Loc.T("pause"), 40, Art.Text, TC, new Vector2(0, -32), new Vector2(360, 56), TextAnchor.MiddleCenter, true);
            string[] keys = { "resume", "restart", "settings", "howto", "tomenu" };
            Action[] acts = { () => _app.SetPaused(false), _app.Restart, () => Open(_settings), () => Open(_help), _app.ToMenu };
            for (int i = 0; i < keys.Length; i++)
                UiKit.Btn(p, Loc.T(keys[i]), 23, i == 0 ? Art.Accent : Quiet, i == 0 ? Art.Ink : Art.Text, TC, new Vector2(0, -108 - i * 68), new Vector2(360, 60), acts[i]);
            _pause.gameObject.SetActive(false);
        }

        private void BuildHelp()
        {
            _help = Modal("Help", transform, new Vector2(1180, 860), out var p);
            Title(p, Loc.T("howto"));
            string[] icons = { "heart", "path", "brain", "up" };
            for (int i = 0; i < icons.Length; i++)
            {
                var at = new Vector2(44 + i % 2 * 552, -112 - i / 2 * 138);
                var well = UiKit.Panel("well", p, TL, at, new Vector2(64, 64), Quiet);
                UiKit.Icon(well, icons[i], Art.Accent, MC, Vector2.zero, 32);
                UiKit.Label(p, Loc.T("help." + i + ".title"), 22, Art.Text, TL, at + new Vector2(82, 0), new Vector2(450, 30), TextAnchor.MiddleLeft, true);
                UiKit.Fit(UiKit.Label(p, Loc.T("help." + i), 18, Art.Muted, TL, at + new Vector2(82, -32), new Vector2(450, 92)), 13);
            }
            for (int k = 1; k < Balance.Kinds; k++)
            {
                var card = UiKit.Panel("kind", p, TL, new Vector2(44 + (k - 1) % 2 * 552, -400 - (k - 1) / 2 * 102), new Vector2(540, 92), new Color(0, 0, 0, .22f));
                UiKit.Panel("chip", card, TL, new Vector2(20, -19), new Vector2(18, 18), Art.Kind[k], UiKit.Spot);
                UiKit.Label(card, Loc.F("kind.from", Loc.T("kind." + k), Balance.Unlocks((EnemyKind)k)), 19, Art.Text, TL, new Vector2(48, -12), new Vector2(470, 30), TextAnchor.MiddleLeft, true);
                UiKit.Fit(UiKit.Label(card, Loc.T("kindinfo." + k), 17, Art.Muted, TL, new Vector2(20, -44), new Vector2(500, 42)), 12);
            }
            UiKit.Fit(UiKit.Label(p, Loc.T("help.keys"), 18, Art.Muted, TL, new Vector2(48, -616), new Vector2(1090, 100)), 13);
            UiKit.Btn(p, Loc.T("ok"), 24, Art.Accent, Art.Ink, BC, new Vector2(0, 32), new Vector2(360, 62), () => _help.gameObject.SetActive(false));
            _help.gameObject.SetActive(false);
        }
    }
}
