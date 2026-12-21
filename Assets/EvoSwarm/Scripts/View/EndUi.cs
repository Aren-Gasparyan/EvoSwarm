using EvoSwarm.Core;
using UnityEngine;
using UnityEngine.UI;

namespace EvoSwarm.View
{
    /// <summary>Итоги: обычной партии и турнира. Игра против моделей заканчивается той же таблицей, что и турнир.</summary>
    public sealed partial class GameUi
    {
        private RectTransform _end;

        private void CloseEnd() { if (_end != null) Destroy(_end.gameObject); _end = null; }

        public void ShowEnd(GameSession s, bool record)
        {
            CloseEnd();
            HideThought();
            bool won = s.Phase == Phase.Won;
            _end = Modal("End", transform, new Vector2(1180, 770), out var p);
            string head = won ? Loc.T("end.win") : s.Endless ? Loc.F("end.endless", s.History.Count - 1) : Loc.T("end.lose");
            UiKit.Label(p, head, 46, won ? Art.Good : s.Endless ? Art.Accent : Art.Bad, TL, new Vector2(44, -34), new Vector2(760, 64), TextAnchor.MiddleLeft, true);
            if (record)
            {
                UiKit.Icon(p, "star", Art.Accent, TR, new Vector2(-300, -48), 36);
                UiKit.Fit(UiKit.Label(p, Loc.T("end.record"), 25, Art.Accent, TR, new Vector2(-44, -44), new Vector2(246, 44), TextAnchor.MiddleLeft, true), 14);
            }
            int leaked = 0, total = 0, n = 0;
            float err = 0;
            foreach (var h in s.History) { leaked += h.Leaked; total += h.Count; if (h.Predicted >= 0) { err += Mathf.Abs(h.Predicted - h.LeakFraction); n++; } }
            Tile(p, 0, "end.score", s.Score.ToString());
            Tile(p, 1, "end.waves", (won ? s.History.Count : s.History.Count - 1).ToString());
            Tile(p, 2, "end.leaked", Loc.F("end.of", leaked, total));
            Tile(p, 3, "end.error", n > 0 ? Loc.F("end.pp", Mathf.RoundToInt(100 * err / n)) : "—");

            var genes = new float[Genome.Shares][];
            for (int g = 0; g < genes.Length; g++)
            {
                genes[g] = new float[s.History.Count];
                for (int i = 0; i < s.History.Count; i++) genes[g][i] = s.History[i].Shares[g];
            }
            UiKit.Label(p, Loc.T("end.genes"), 21, Art.Text, TL, new Vector2(46, -222), new Vector2(530, 30), TextAnchor.MiddleLeft, true);
            AddChart(p, new Vector2(44, -260), UiKit.Chart(536, 270, genes, Art.Gene, .6f), "60%");
            for (int g = 0; g < Genome.Shares; g++) Legend(p, new Vector2(46 + g % 3 * 182, -544 - g / 3 * 30), Art.Gene[g], Loc.Gene(g));

            var real = new float[s.History.Count]; var pred = new float[s.History.Count];
            for (int i = 0; i < real.Length; i++) { real[i] = s.History[i].LeakFraction; pred[i] = Mathf.Max(0, s.History[i].Predicted); }
            UiKit.Label(p, Loc.T("end.leaks"), 21, Art.Text, TL, new Vector2(602, -222), new Vector2(530, 30), TextAnchor.MiddleLeft, true);
            AddChart(p, new Vector2(600, -260), UiKit.Chart(536, 270, new[] { pred, real }, new[] { Art.Accent, Art.Bad }, 1f), "100%");
            Legend(p, new Vector2(602, -544), Art.Accent, Loc.T("end.predicted")); Legend(p, new Vector2(784, -544), Art.Bad, Loc.T("end.actual"));

            float x = 44;
            if (won) { UiKit.Btn(p, Loc.T("end.on"), 23, Art.Accent, Art.Ink, BL, new Vector2(x, 36), new Vector2(290, 66), _app.ContinueEndless); x += 304; }
            UiKit.Btn(p, Loc.T("end.new"), 23, won ? Quiet : Art.Accent, won ? Art.Text : Art.Ink, BL, new Vector2(x, 36), new Vector2(270, 66), _app.Restart); x += 284;
            UiKit.Btn(p, Loc.T("tomenu"), 23, Quiet, Art.Text, BL, new Vector2(x, 36), new Vector2(230, 66), _app.ToMenu);
        }

        private static void Tile(Transform p, int i, string key, string value)
        {
            var t = UiKit.Panel("tile", p, TL, new Vector2(44 + i * 275, -116), new Vector2(265, 86), new Color(0, 0, 0, .24f));
            UiKit.Fit(UiKit.Label(t, Loc.T(key), 17, Art.Muted, TL, new Vector2(18, -10), new Vector2(230, 26), TextAnchor.MiddleLeft), 11);
            UiKit.Label(t, value, 28, Art.Text, TL, new Vector2(18, -37), new Vector2(230, 40), TextAnchor.MiddleLeft, true);
        }

        private static void AddChart(Transform p, Vector2 pos, Texture2D t, string top)
        {
            var r = UiKit.Rect("chart", p, TL, pos, new Vector2(t.width, t.height));
            r.gameObject.AddComponent<RawImage>().texture = t;
            UiKit.Label(r, top, 14, Art.Muted, TR, new Vector2(-6, -4), new Vector2(60, 20), TextAnchor.UpperRight);
        }

        private static void Legend(Transform p, Vector2 pos, Color c, string name)
        {
            UiKit.Panel("chip", p, TL, pos + new Vector2(0, -6), new Vector2(14, 14), c, UiKit.Spot);
            UiKit.Fit(UiKit.Label(p, name, 16, Art.Text, TL, pos + new Vector2(22, 0), new Vector2(156, 26), TextAnchor.MiddleLeft), 11);
        }

        /// <summary>Таблица мест и график жизней. Человека, если он играл, видно по рамке.</summary>
        public void ShowCupEnd(Tournament t)
        {
            CloseEnd();
            HideThought();
            var order = t.Standings();
            var human = t.Human;
            float tall = 560 + order.Count * 54;
            _end = Modal("Cup end", transform, new Vector2(1180, tall), out var p);
            string head = human == null ? Loc.F("cup.winner", Loc.T("model." + (int)order[0].Kind))
                : order[0] == human ? Loc.T("versus.first") : Loc.F("versus.place", order.IndexOf(human) + 1, order.Count);
            UiKit.Fit(UiKit.Label(p, head, 44, human == null || order[0] == human ? Art.Accent : Art.Text, TL, new Vector2(44, -32), new Vector2(1090, 64), TextAnchor.MiddleLeft, true), 22);

            string[] cols = t.Maps > 1 ? new[] { "cup.col.points", "cup.col.wins", "cup.col.waves", "cup.col.lives" } : new[] { "cup.col.points", "end.waves", "cup.col.left" };
            for (int i = 0; i < cols.Length; i++) UiKit.Fit(UiKit.Label(p, Loc.T(cols[i]), 16, Art.Muted, TL, new Vector2(ColX(i, cols.Length), -104), new Vector2(150, 30), TextAnchor.MiddleRight), 10);
            for (int r = 0; r < order.Count; r++)
            {
                var c = order[r];
                var row = UiKit.Panel("row", p, TL, new Vector2(44, -138 - r * 54), new Vector2(1092, 48), c.IsHuman ? Color.Lerp(Art.Panel, Art.Accent, .22f) : new Color(0, 0, 0, .22f));
                UiKit.Label(row, (r + 1).ToString(), 22, r == 0 ? Art.Accent : Art.Muted, ML, new Vector2(20, 0), new Vector2(30, 40), TextAnchor.MiddleLeft, true);
                UiKit.Panel("chip", row, ML, new Vector2(58, 0), new Vector2(16, 16), ModelColor[(int)c.Kind], UiKit.Spot);
                UiKit.Fit(UiKit.Label(row, Loc.T("model." + (int)c.Kind), 20, Art.Text, ML, new Vector2(86, 0), new Vector2(320, 40), TextAnchor.MiddleLeft, true), 13);
                float waves = 0, lives = 0;
                foreach (var m in c.Results) { waves += m.Waves / (float)c.Results.Count; lives += m.Lives / (float)c.Results.Count; }
                string[] cell = t.Maps > 1 ? new[] { c.Points.ToString(), Loc.F("end.of", c.Wins, t.Maps), waves.ToString("0.0"), lives.ToString("0.0") } : new[] { c.Points.ToString(), waves.ToString("0"), lives.ToString("0") };
                for (int i = 0; i < cell.Length; i++) UiKit.Label(row, cell[i], 20, i == 0 ? Art.Text : Art.Muted, TL, new Vector2(ColX(i, cell.Length) - 44, -4), new Vector2(150, 40), TextAnchor.MiddleRight, i == 0);
            }
            float y = -138 - order.Count * 54 - 16;
            UiKit.Fit(UiKit.Label(p, Loc.T(t.Maps > 1 ? "cup.chart" : "cup.chart1"), 20, Art.Text, TL, new Vector2(46, y), new Vector2(1080, 30), TextAnchor.MiddleLeft, true), 13);
            var lines = new float[order.Count][]; var colors = new Color[order.Count];
            for (int r = 0; r < order.Count; r++)
            {
                // Среднее по картам; после поражения жизней ноль.
                var v = lines[r] = new float[Balance.WavesToWin + 1];
                v[0] = Balance.StartLives;
                foreach (var m in order[r].Results)
                    for (int w = 0; w < Balance.WavesToWin && w < m.LivesByWave.Length; w++) v[w + 1] += m.LivesByWave[w] / (float)order[r].Results.Count;
                colors[r] = ModelColor[(int)order[r].Kind];
            }
            AddChart(p, new Vector2(44, y - 38), UiKit.Chart(1092, 200, lines, colors, Balance.StartLives), Balance.StartLives.ToString());
            UiKit.Fit(UiKit.Label(p, Loc.T("cup.note"), 16, Art.Muted, TL, new Vector2(46, y - 246), new Vector2(1088, 26), TextAnchor.MiddleLeft), 11);
            UiKit.Btn(p, Loc.T(human == null ? "cup.again" : "versus.again"), 23, Art.Accent, Art.Ink, BL, new Vector2(44, 32), new Vector2(300, 64), _app.Again);
            UiKit.Btn(p, Loc.T("tomenu"), 23, Quiet, Art.Text, BL, new Vector2(358, 32), new Vector2(230, 64), _app.ToMenu);
        }

        private static float ColX(int i, int count) => 1136 - 24 - 150 - (count - 1 - i) * 160;
    }
}
