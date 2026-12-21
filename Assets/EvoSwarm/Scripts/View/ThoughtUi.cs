using EvoSwarm.Core;
using UnityEngine;
using UnityEngine.UI;

namespace EvoSwarm.View
{
    /// <summary>Панель «о чём думает ИИ»: все рассмотренные ходы с оценками и доводы за выбранный.</summary>
    public sealed partial class GameUi
    {
        private const float ColumnWidth = 66, BarHeight = 70, ReasonWidth = 120;

        private RectTransform _thought;
        private Text _thinker, _decision, _unit;
        private readonly Text[] _reason = new Text[3];
        private readonly RectTransform[] _reasonBar = new RectTransform[3];
        private readonly RectTransform[] _option = new RectTransform[Agent.Actions];
        private readonly Text[] _optionValue = new Text[Agent.Actions];
        private readonly CanvasGroup[] _optionGroup = new CanvasGroup[Agent.Actions];
        private readonly Image[] _optionEdge = new Image[Agent.Actions];
        private readonly float[] _optionTo = new float[Agent.Actions];
        private float _thoughtLeft;

        private void BuildThought()
        {
            _thought = UiKit.Card("Thought", transform, BC, Vector2.zero, new Vector2(1150, 196), Glass);
            _thinker = UiKit.Fit(UiKit.Label(_thought, "", 17, Art.Muted, TL, new Vector2(24, -14), new Vector2(390, 26), TextAnchor.MiddleLeft), 12);
            _decision = UiKit.Fit(UiKit.Label(_thought, "", 25, Art.Text, TL, new Vector2(24, -40), new Vector2(390, 38), TextAnchor.MiddleLeft, true), 15);
            for (int i = 0; i < 3; i++)
            {
                UiKit.Bar(_thought, TL, new Vector2(24, -99 - i * 29), new Vector2(40, 7), Art.Accent, out _reasonBar[i]);
                _reason[i] = UiKit.Fit(UiKit.Label(_thought, "", 17, Art.Text, TL, new Vector2(76, -89 - i * 29), new Vector2(350, 26), TextAnchor.MiddleLeft), 11);
            }
            for (int a = 0; a < Agent.Actions; a++)
            {
                float x = 446 + a * ColumnWidth + (a > 4 ? 10 : 0) + (a == 9 ? 10 : 0);
                var col = UiKit.Rect("option", _thought, TL, new Vector2(x, -12), new Vector2(ColumnWidth - 6, 146));
                _optionGroup[a] = col.gameObject.AddComponent<CanvasGroup>();
                var tile = UiKit.Panel("tile", col, BC, Vector2.zero, new Vector2(50, 50), Art.Ink);
                if (a == Agent.StartWave) UiKit.Icon(tile, "flag", Art.Gene[4], MC, Vector2.zero, 26);
                else
                {
                    var raw = UiKit.Rect("image", tile, MC, Vector2.zero, new Vector2(44, 44)).gameObject.AddComponent<RawImage>();
                    raw.texture = _app.Studio.Towers[a % 5];
                    raw.raycastTarget = false;
                    if (a > 4) UiKit.Icon(tile, "up", Art.Accent, TR, new Vector2(1, 1), 18);
                }
                _optionEdge[a] = UiKit.Outline(tile, Color.clear);
                _option[a] = UiKit.Panel("bar", col, BC, new Vector2(0, 56), new Vector2(26, 8), Art.Line);
                _optionValue[a] = UiKit.Fit(UiKit.Label(col, "", 15, Art.Text, BC, new Vector2(0, 66), new Vector2(ColumnWidth, 20), TextAnchor.MiddleCenter, true), 10);
            }
            _unit = UiKit.Fit(UiKit.Label(_thought, "", 15, Art.Muted, BR, new Vector2(-24, 8), new Vector2(680, 24), TextAnchor.MiddleRight), 11);
            foreach (var i in _thought.GetComponentsInChildren<Image>()) i.raycastTarget = false;
            _thought.gameObject.SetActive(false);
        }

        public void HideThought()
        {
            _thoughtLeft = 0;
            _thought.gameObject.SetActive(false);
            if (_app.Board != null) _app.Board.ShowIdeas(null);
        }

        private static string Act(int a) => a == Agent.StartWave ? Loc.T("act.wave") : Loc.F(a > 4 ? "act.up" : "act.build", Loc.Tower(a % 5));

        /// <summary>Показывает решение. seconds — через сколько панель спрячется сама, 0 — не прятать.</summary>
        public void ShowThought(Thought t, ModelKind who, bool advice, Vector2 at, float seconds)
        {
            _thought.gameObject.SetActive(true);
            _thought.anchoredPosition = at;
            _thoughtLeft = seconds;
            string name = Loc.T("model." + (int)who);
            _thinker.text = Loc.F(advice ? "think.advice" : "think.who", name);
            _decision.text = Act(t.Chosen);

            float most = t.Reasons.Count > 0 ? t.Reasons[0].Effect : 1;
            for (int i = 0; i < 3; i++)
            {
                bool on = i < t.Reasons.Count;
                _reason[i].text = on ? ReasonText(t, t.Reasons[i].Topic) : "";
                _reasonBar[i].parent.gameObject.SetActive(on);
                if (on) _reasonBar[i].sizeDelta = new Vector2(Mathf.Max(7, 40 * t.Reasons[i].Effect / most), 7);
            }
            if (t.Unit == ThoughtUnit.Relief) _reason[0].text = t.Chosen == Agent.StartWave ? Loc.F("topic.3", Percent(t.Before)) : Loc.F("think.relief", Percent(t.Before), Percent(t.After[t.Chosen]));
            else if (t.Reasons.Count == 0)
            {
                int free = 0;
                foreach (bool a in t.Allowed) if (a) free++;
                _reason[0].text = Loc.T(free > 1 ? "think.equal" : "think.only");
            }

            for (int a = 0; a < Agent.Actions; a++)
            {
                bool on = t.Allowed[a];
                _optionGroup[a].alpha = on ? 1 : .28f;
                _optionTo[a] = on ? 8 + (BarHeight - 8) * t.Bar(a) : 3;
                _optionValue[a].text = !on ? "" : t.Unit == ThoughtUnit.Probability ? Percent(t.Score[a])
                    : t.Unit == ThoughtUnit.Relief ? Percent(t.After[a]) : t.Score[a].ToString(Mathf.Abs(t.Score[a]) < 10 ? "0.00" : "0.0");
                bool chosen = a == t.Chosen;
                _option[a].GetComponent<Image>().color = chosen ? Art.Accent : Art.Hex("5B6B80");
                _optionEdge[a].color = chosen ? Art.Accent : Color.clear;
                _optionValue[a].color = chosen ? Art.Accent : Art.Text;
            }
            _unit.text = Loc.T("unit." + (int)t.Unit);
            _app.Board.ShowIdeas(t);
        }

        private static string Percent(float v) => Mathf.RoundToInt(v * 100) + "%";

        private static string ReasonText(Thought t, Topic topic)
        {
            float v = t.Facts[(int)topic];
            string key = "topic." + (int)topic;
            switch (topic)
            {
                case Topic.Forecast: case Topic.Caution: case Topic.Kinds: case Topic.Lanes: return Loc.F(key, Percent(v));
                case Topic.Alpha: return Loc.T(v > .5f ? key : key + ".no");
                default: return Loc.F(key, Mathf.RoundToInt(v));
            }
        }

        private void RefreshThought(float dt)
        {
            if (!_thought.gameObject.activeSelf) return;
            float k = 1 - Mathf.Exp(-12 * dt);
            for (int a = 0; a < Agent.Actions; a++)
            {
                float h = Mathf.Lerp(_option[a].sizeDelta.y, _optionTo[a], k);
                _option[a].sizeDelta = new Vector2(26, h);
                _optionValue[a].rectTransform.anchoredPosition = new Vector2(0, 58 + h);
            }
            if (_thoughtLeft <= 0) return;
            _thoughtLeft -= dt;
            if (_thoughtLeft <= 0) HideThought();
        }
    }
}
