using EvoSwarm.Core;
using UnityEngine;
using UnityEngine.UI;

namespace EvoSwarm.View
{
    /// <summary>Карточки участников: в турнире справа крупные, в игре против моделей слева маленькие.</summary>
    public sealed partial class GameUi
    {
        private const float CardStep = 146, RivalStep = 88;

        private sealed class Entry
        {
            public Contestant Who;
            public RectTransform Root, Lives;
            public Image Face, Edge;
            public Text Place, State, Points;
            public RawImage Picture;
            public MiniMap Map;
            public GameSession Session;
            public float Y, LivesWidth;
        }

        private RectTransform _cup, _rivalRoot;
        private Button[] _cupSpeed;
        private Button _cupPause, _cupThoughts;
        private Text _cupTitle, _cupInfo;
        private Entry[] _cards, _rivalCards;
        private int _cupFrame;

        private void BuildCup()
        {
            _cards = _rivalCards = null;
            _cup = UiKit.Rect("Cup", transform, MC, Vector2.zero, Vector2.zero);
            UiKit.Stretch(_cup, 0);
            var top = UiKit.Card("Top", _cup, TL, new Vector2(28, -24), new Vector2(560, 92), Glass);
            _cupTitle = UiKit.Fit(UiKit.Label(top, "", 26, Art.Text, TL, new Vector2(24, -12), new Vector2(512, 38), TextAnchor.MiddleLeft, true), 16);
            _cupInfo = UiKit.Fit(UiKit.Label(top, "", 17, Art.Muted, TL, new Vector2(24, -51), new Vector2(512, 28), TextAnchor.MiddleLeft), 12);

            UiKit.IconBtn(_cup, "power", null, Glass, Art.Text, TR, new Vector2(-28, -24), new Vector2(64, 64), _app.ToMenu);
            _cupPause = UiKit.IconBtn(_cup, "pause", null, Glass, Art.Text, TR, new Vector2(-102, -24), new Vector2(64, 64), () => _app.Cup.Paused = !_app.Cup.Paused);
            var ctl = UiKit.Card("Speed", _cup, TR, new Vector2(-176, -24), new Vector2(266, 64), Glass);
            _cupSpeed = new Button[CupRunner.Speeds.Length];
            for (int i = 0; i < _cupSpeed.Length; i++)
            {
                int speed = CupRunner.Speeds[i];
                _cupSpeed[i] = UiKit.Btn(ctl, speed == 0 ? Loc.T("cup.fast") : "×" + speed, 19, Color.clear, Art.Text, ML, new Vector2(8 + i * 58, 0), new Vector2(speed == 0 ? 76 : 56, 48), () => { _app.Cup.Speed = speed; _app.Cup.Paused = false; });
            }
            _cupThoughts = UiKit.IconBtn(_cup, "brain", Loc.T("thoughts"), Glass, Art.Text, TL, new Vector2(602, -24), new Vector2(190, 64), _app.ToggleThoughts, 18);
            _cup.gameObject.SetActive(false);
            _rivalRoot = UiKit.Rect("Rivals", _hud, TL, new Vector2(28, -108), Vector2.zero);
        }

        public void ShowCup()
        {
            Screens(false, false, false, true);
            Clear(_cards);
            var all = _app.Cup.Cup.All;
            _cards = new Entry[all.Length];
            for (int i = 0; i < all.Length; i++)
            {
                int who = i, kind = (int)all[i].Kind;
                var c = _cards[i] = new Entry { Who = all[i], Y = -108 - i * CardStep, LivesWidth = 226 };
                var b = UiKit.Btn(_cup, null, 0, Glass, Art.Text, TR, new Vector2(-28, c.Y), new Vector2(428, CardStep - 12), () => _app.Cup.Watch(who));
                c.Root = (RectTransform)b.transform;
                c.Face = b.GetComponent<Image>();
                c.Picture = Picture(c.Root, new Vector2(87, 0));
                UiKit.Panel("chip", c.Root, TL, new Vector2(178, -22), new Vector2(16, 16), ModelColor[kind], UiKit.Spot);
                UiKit.Fit(UiKit.Label(c.Root, Loc.T("model." + kind), 21, Art.Text, TL, new Vector2(203, -14), new Vector2(170, 32), TextAnchor.MiddleLeft, true), 12);
                c.Place = UiKit.Label(c.Root, "", 28, Art.Muted, TR, new Vector2(-18, -10), new Vector2(40, 38), TextAnchor.MiddleRight, true);
                c.State = UiKit.Fit(UiKit.Label(c.Root, "", 17, Art.Muted, TL, new Vector2(178, -47), new Vector2(232, 26), TextAnchor.MiddleLeft), 11);
                UiKit.Bar(c.Root, TL, new Vector2(178, -82), new Vector2(226, 7), Art.Bad, out c.Lives);
                c.Points = UiKit.Fit(UiKit.Label(c.Root, "", 17, Art.Text, TL, new Vector2(178, -96), new Vector2(232, 26), TextAnchor.MiddleLeft), 11);
                c.Edge = UiKit.Outline(c.Root, Color.clear);
            }
        }

        private static RawImage Picture(Transform parent, Vector2 centre)
        {
            var r = UiKit.Rect("map", parent, ML, centre, new Vector2(100, 70));
            r.pivot = MC;
            var raw = r.gameObject.AddComponent<RawImage>();
            raw.raycastTarget = false;
            return raw;
        }

        private static void Clear(Entry[] cards)
        {
            if (cards == null) return;
            foreach (var c in cards)
            {
                if (c.Map != null) Destroy(c.Map.Texture);
                if (c.Root != null) Destroy(c.Root.gameObject);
            }
        }

        /// <summary>Мини-карта меняется вместе с партией участника.</summary>
        private static void Attach(Entry c, int seed, float w, float h)
        {
            var s = c.Who.Session;
            if (c.Session == s) return;
            c.Session = s;
            if (c.Map != null) Destroy(c.Map.Texture);
            c.Map = new MiniMap(s.World.Map, Theme.For(seed));
            c.Picture.texture = c.Map.Texture;
            float k = Mathf.Min(w / s.World.Map.W, h / s.World.Map.H);
            c.Picture.rectTransform.sizeDelta = new Vector2(s.World.Map.W * k, s.World.Map.H * k);
            c.Map.Draw(s.World);
        }

        private void Describe(Entry c, bool waiting)
        {
            var s = c.Session;
            c.State.text = s.Phase == Phase.Won ? Loc.F("cup.won", s.Lives) : s.Phase == Phase.Lost ? Loc.F("cup.lost", s.Wave)
                : waiting ? Loc.F("cup.waits", s.Lives) : Loc.F("cup.wave", s.Wave, s.Lives);
            c.State.color = s.Phase == Phase.Won ? Art.Good : s.Phase == Phase.Lost ? Art.Bad : Art.Muted;
            c.Lives.sizeDelta = new Vector2(Mathf.Lerp(c.Lives.sizeDelta.x, c.LivesWidth * s.Lives / Balance.StartLives, .25f), 7);
        }

        public void RefreshCup(CupRunner run, float dt)
        {
            if (!_cup.gameObject.activeSelf) return;
            var t = run.Cup;
            _cupTitle.text = Loc.F("cup.map", Mathf.Min(t.Map + 1, t.Maps), t.Maps) + ": " + Loc.T("model." + (int)t.All[run.Watched].Kind);
            _cupInfo.text = MapText(t.Seed, run.Session.World.Map);
            PaintGlass(_cupPause, run.Paused);
            PaintGlass(_cupThoughts, _app.Thoughts);
            for (int i = 0; i < _cupSpeed.Length; i++) Paint(_cupSpeed[i], run.Speed == CupRunner.Speeds[i], true);

            var order = t.Standings();
            for (int i = 0; i < _cards.Length; i++)
            {
                var c = _cards[i];
                Attach(c, t.Seed, 150, 106);
                Describe(c, false);
                int place = order.IndexOf(c.Who);
                c.Y = Mathf.Lerp(c.Y, -108 - place * CardStep, 1 - Mathf.Exp(-9 * dt));
                c.Root.anchoredPosition = new Vector2(-28, c.Y);
                c.Edge.color = i == run.Watched ? ModelColor[(int)c.Who.Kind] : Color.clear;
                c.Place.text = (place + 1).ToString();
                c.Place.color = place == 0 ? Art.Accent : Art.Muted;
                c.Points.text = Loc.F("cup.points", t.Finished ? c.Who.Points : c.Who.Points + c.Who.MapPoints);
            }
            // За кадр перерисовывается одна мини-карта: на глаз они идут вместе, а работы вшестеро меньше.
            var next = _cards[_cupFrame++ % _cards.Length];
            next.Map.Draw(next.Session.World);
        }

        // ----- Соперники в партии человека -----

        private void BuildRivals(Tournament t)
        {
            Clear(_rivalCards);
            _rivalCards = null;
            if (t == null) return;
            _rivalCards = new Entry[t.All.Length - 1];
            int n = 0;
            foreach (var who in t.All)
            {
                if (who.IsHuman) continue;
                int kind = (int)who.Kind;
                var c = _rivalCards[n] = new Entry { Who = who, Y = -n * RivalStep, LivesWidth = 152 };
                c.Root = UiKit.Card("rival", _rivalRoot, TL, new Vector2(0, c.Y), new Vector2(290, RivalStep - 10), Glass);
                c.Face = FaceOf(c.Root);
                c.Picture = Picture(c.Root, new Vector2(60, 0));
                UiKit.Panel("chip", c.Root, TL, new Vector2(118, -15), new Vector2(13, 13), ModelColor[kind], UiKit.Spot);
                UiKit.Fit(UiKit.Label(c.Root, Loc.T("model." + kind), 17, Art.Text, TL, new Vector2(138, -8), new Vector2(136, 26), TextAnchor.MiddleLeft, true), 11);
                c.State = UiKit.Fit(UiKit.Label(c.Root, "", 14, Art.Muted, TL, new Vector2(118, -33), new Vector2(160, 22), TextAnchor.MiddleLeft), 10);
                UiKit.Bar(c.Root, TL, new Vector2(118, -60), new Vector2(152, 7), Art.Bad, out c.Lives);
                n++;
            }
        }

        private void RefreshRivals(float dt)
        {
            if (_rivalCards == null || _app.Rivals == null) return;
            var t = _app.Rivals.Cup;
            foreach (var c in _rivalCards) { Attach(c, t.Seed, 96, 62); Describe(c, t.Waiting(c.Who)); }
            var next = _rivalCards[_cupFrame++ % _rivalCards.Length];
            next.Map.Draw(next.Session.World);
        }
    }
}
