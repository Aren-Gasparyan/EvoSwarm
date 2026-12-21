using System;
using System.Collections.Generic;
using EvoSwarm.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace EvoSwarm.View
{
    /// <summary>
    /// Интерфейс. Класс разделён по экранам: MenuUi — меню и подготовка партии, HudUi — панель игры,
    /// ThoughtUi — мысли ИИ, CupUi — турнир и соперники, EndUi — итоги. Здесь общее: сборка, сообщения, подсказки.
    /// </summary>
    public sealed partial class GameUi : MonoBehaviour
    {
        private static readonly Vector2 TL = new Vector2(0, 1), TR = new Vector2(1, 1), BL = Vector2.zero, BR = new Vector2(1, 0), BC = new Vector2(.5f, 0),
            TC = new Vector2(.5f, 1), MC = new Vector2(.5f, .5f), ML = new Vector2(0, .5f), MR = new Vector2(1, .5f);
        private static readonly Color Dim = new Color(.03f, .05f, .08f, .66f), Glass = new Color(.085f, .115f, .16f, .93f), Quiet = new Color(1, 1, 1, .07f);

        private sealed class Pop { public Text T; public Vector3 At; public float Age = 9; public Color C; }

        private GameApp _app;
        private Canvas _canvas;
        private Camera _cam;
        private RectTransform _pops, _banner, _tip;
        private Text _toast, _bannerTitle, _bannerNote, _tipTitle, _tipText;
        private CanvasGroup _bannerGroup;
        private readonly List<Pop> _pool = new List<Pop>();
        private readonly RectTransform[] _laneTag = new RectTransform[GameMap.MaxLanes];
        private readonly Text[] _laneText = new Text[GameMap.MaxLanes];
        private float _toastTime, _bannerTime = 9, _bannerLength = 1.7f;

        public void Init(GameApp app, Camera cam)
        {
            _app = app; _cam = cam;
            _canvas = gameObject.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            // На любых пропорциях экрана места не меньше, чем 1920×1080, и панели не наезжают друг на друга.
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            gameObject.AddComponent<GraphicRaycaster>();
            if (EventSystem.current == null)
            {
                var es = new GameObject("EventSystem");
                es.AddComponent<EventSystem>();
                InputX.AddModule(es);
            }
            Build();
            ShowMenu();
        }

        private void Build()
        {
            _pool.Clear();
            _end = null;
            _pops = UiKit.Rect("Popups", transform, BL, Vector2.zero, Vector2.zero);
            BuildLaneTags();
            BuildHud(); BuildCup(); BuildThought(); BuildBanner();
            _toast = UiKit.Label(transform, "", 30, Art.Text, TC, new Vector2(0, -118), new Vector2(1100, 50), TextAnchor.MiddleCenter, true);
            Shade(_toast);
            BuildMenu(); BuildSetup(); BuildPause(); BuildSettings(); BuildHelp(); BuildTip();
        }

        /// <summary>Пересобирает надписи на новом языке. Язык меняют в меню и в настройках поверх него.</summary>
        public void Rebuild()
        {
            bool settings = _settings.gameObject.activeSelf;
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                transform.GetChild(i).gameObject.SetActive(false);
                Destroy(transform.GetChild(i).gameObject);
            }
            Build();
            ShowMenu();
            _settings.gameObject.SetActive(settings);
        }

        // ----- Общие детали -----

        private static void Shade(Text t) { var s = t.gameObject.AddComponent<Shadow>(); s.effectDistance = new Vector2(2, -2); s.effectColor = new Color(0, 0, 0, .7f); }
        private static Image FaceOf(RectTransform card) => card.Find("face").GetComponent<Image>();

        private static RectTransform Modal(string name, Transform parent, Vector2 size, out RectTransform card)
        {
            var full = UiKit.Full(name, parent, Dim);
            full.gameObject.AddComponent<Appear>();
            card = UiKit.Card("Card", full, MC, Vector2.zero, size, Art.Panel);
            return full;
        }

        private static void Title(Transform p, string s) =>
            UiKit.Fit(UiKit.Label(p, s, 40, Art.Text, TL, new Vector2(44, -34), new Vector2(900, 56), TextAnchor.MiddleLeft, true), 20);

        private void Open(RectTransform modal)
        {
            modal.SetAsLastSibling();
            modal.gameObject.SetActive(true);
        }

        private static void Paint(Button b, bool on, bool quiet = false)
        {
            b.GetComponent<Image>().color = on ? Art.Accent : quiet ? Color.clear : Quiet;
            var fore = on ? Art.Ink : Art.Text;
            var t = b.transform.Find("text");
            if (t != null) t.GetComponent<Text>().color = fore;
            var i = b.transform.Find("icon");
            if (i != null) i.GetComponent<Image>().color = fore;
        }

        private static void Paint(Button[] row, int on) { for (int i = 0; i < row.Length; i++) Paint(row[i], i == on, true); }

        // ----- Подсказка у курсора -----

        private void BuildTip()
        {
            _tip = UiKit.Card("Tip", transform, BC, Vector2.zero, new Vector2(330, 96), new Color(.06f, .08f, .115f, .97f));
            _tipTitle = UiKit.Fit(UiKit.Label(_tip, "", 20, Art.Text, TL, new Vector2(18, -12), new Vector2(294, 28), TextAnchor.MiddleLeft, true), 13);
            _tipText = UiKit.Fit(UiKit.Label(_tip, "", 17, Art.Muted, TL, new Vector2(18, -42), new Vector2(294, 44)), 12);
            foreach (var i in _tip.GetComponentsInChildren<Image>()) i.raycastTarget = false;
            _tip.gameObject.SetActive(false);
        }

        /// <summary>Показывает подсказку над элементом, пока на нём курсор.</summary>
        private void Tip(Component owner, string title, string text, Vector2 at)
        {
            var h = owner.gameObject.AddComponent<HoverTip>();
            h.Changed = on =>
            {
                if (_tip == null) return;
                _tip.gameObject.SetActive(on);
                if (!on) return;
                _tip.SetAsLastSibling();
                _tip.anchoredPosition = at;
                _tip.sizeDelta = new Vector2(330, text == "" ? 52 : 96);
                _tipTitle.text = title; _tipText.text = text;
            };
        }

        // ----- Надписи над полем -----

        /// <summary>Таблички над переходами: какая доля волны пойдёт через каждый.</summary>
        private void BuildLaneTags()
        {
            for (int i = 0; i < _laneTag.Length; i++)
            {
                _laneTag[i] = UiKit.Panel("lane", _pops, BL, Vector2.zero, new Vector2(68, 34), new Color(.06f, .08f, .115f, .88f));
                _laneTag[i].pivot = MC;
                _laneTag[i].GetComponent<Image>().raycastTarget = false;
                _laneText[i] = UiKit.Label(_laneTag[i], "", 19, Art.Text, MC, Vector2.zero, new Vector2(68, 32), TextAnchor.MiddleCenter, true);
                _laneTag[i].gameObject.SetActive(false);
            }
        }

        private void RefreshLaneTags()
        {
            var s = _app.Session;
            bool playing = _app.Cup != null ? !_app.Cup.Cup.Finished : _hud.gameObject.activeSelf && _end == null;
            int lanes = s != null && playing && _app.Board.ShowPaths ? s.World.Map.Lanes.Length : 0;
            for (int i = 0; i < _laneTag.Length; i++)
            {
                if (_laneTag[i].gameObject.activeSelf != i < lanes) _laneTag[i].gameObject.SetActive(i < lanes);
                if (i >= lanes) continue;
                var p = _cam.WorldToScreenPoint(_app.Board.LanePoint(i));
                _laneTag[i].anchoredPosition = new Vector2(p.x, p.y) * (1f / _canvas.scaleFactor);
                float share = _app.Board.LaneShare(i);
                _laneText[i].text = Mathf.RoundToInt(share * 100) + "%";
                _laneText[i].color = Color.Lerp(Art.Muted, Art.Gene[1], Mathf.Clamp01(share * 2));
            }
        }

        private void BuildBanner()
        {
            _banner = UiKit.Rect("Banner", transform, MC, new Vector2(-120, 150), new Vector2(1100, 170));
            _bannerGroup = _banner.gameObject.AddComponent<CanvasGroup>();
            _bannerGroup.alpha = 0;
            _bannerGroup.blocksRaycasts = false;
            _bannerTitle = UiKit.Label(_banner, "", 76, Art.Text, TC, Vector2.zero, new Vector2(1100, 100), TextAnchor.MiddleCenter, true);
            UiKit.SetFont(_bannerTitle, true, false, "ExtraBold");
            _bannerNote = UiKit.Label(_banner, "", 26, Art.Accent, TC, new Vector2(0, -102), new Vector2(1000, 70), TextAnchor.UpperCenter, true);
            Shade(_bannerTitle); Shade(_bannerNote);
            _bannerTime = 9;
        }

        public void Toast(string s, Color c) { _toast.text = s; _toast.color = c; _toastTime = 2.4f; }

        public void Banner(string title, string note, float time = 1.7f)
        {
            _bannerLength = time;
            _bannerTitle.text = title; _bannerNote.text = note;
            _bannerTime = 0;
        }

        /// <summary>Показывает новый вид врага.</summary>
        public void Meet(EnemyKind k) => Banner(Loc.T("kind." + (int)k), Loc.T("kindinfo." + (int)k), 4.2f);

        /// <summary>Число, всплывающее над точкой поля.</summary>
        public void Popup(Vector3 at, string s, Color c)
        {
            if (!_hud.gameObject.activeSelf) return;
            Pop p = null;
            foreach (var x in _pool) if (x.Age > .9f) { p = x; break; }
            if (p == null)
            {
                if (_pool.Count > 40) return;
                p = new Pop { T = UiKit.Label(_pops, "", 24, c, BL, Vector2.zero, new Vector2(120, 34), TextAnchor.MiddleCenter, true) };
                p.T.rectTransform.pivot = MC;
                Shade(p.T);
                _pool.Add(p);
            }
            p.At = at; p.Age = 0; p.C = c; p.T.text = s;
        }

        private void Animate(float dt)
        {
            _toastTime -= dt;
            _toast.color = BoardView.Alpha(_toast.color, Mathf.Clamp01(_toastTime * 2));
            _bannerTime += dt;
            _bannerGroup.alpha = Mathf.Clamp01(_bannerTime * 6) * Mathf.Clamp01((_bannerLength - _bannerTime) * 3);
            float s = 1 + .25f * Mathf.Exp(-_bannerTime * 9);
            _banner.localScale = new Vector3(s, s, 1);
            foreach (var p in _pool)
            {
                p.Age += dt;
                bool on = p.Age < .9f;
                if (p.T.enabled != on) p.T.enabled = on;
                if (!on) continue;
                var screen = _cam.WorldToScreenPoint(p.At + Vector3.up * (p.Age * .9f));
                p.T.rectTransform.anchoredPosition = new Vector2(screen.x, screen.y) * (1f / _canvas.scaleFactor);
                p.T.color = BoardView.Alpha(p.C, Mathf.Clamp01((.9f - p.Age) * 3));
            }
        }

        /// <summary>Закрывает верхнее окно. Возвращает false, если открытых окон нет.</summary>
        public bool CloseTop()
        {
            foreach (var w in new[] { _help, _settings })
                if (w.gameObject.activeSelf) { w.gameObject.SetActive(false); return true; }
            if (_setup.gameObject.activeSelf) { ShowMenu(); return true; }
            return false;
        }

        // ----- Какой экран сейчас открыт -----

        private void Screens(bool menu, bool setup, bool hud, bool cup)
        {
            _menu.gameObject.SetActive(menu);
            _setup.gameObject.SetActive(setup);
            _hud.gameObject.SetActive(hud);
            _cup.gameObject.SetActive(cup);
            _pause.gameObject.SetActive(false);
            _settings.gameObject.SetActive(false);
            _tip.gameObject.SetActive(false);
            HideThought();
            CloseEnd();
        }

        public void ShowMenu() => Screens(true, false, false, false);
        public void ShowPause(bool on) => _pause.gameObject.SetActive(on);
    }
}
