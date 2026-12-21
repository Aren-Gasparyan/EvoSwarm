using System;

namespace EvoSwarm.Core
{
    /// <summary>
    /// Агент, обученный с подкреплением, играет за защитника.
    /// Решение — что делать дальше: построить башню, стенку, улучшить или начать волну.
    /// Место для постройки выбирает <see cref="Planner"/>, чтобы пространство действий было небольшим.
    /// </summary>
    public sealed class Agent : IThinker
    {
        // Действия: 0–3 построить башню, 4 стенка, 5–8 улучшить башню, 9 начать волну.
        public const int Actions = 10, StartWave = 9, StateSize = 39;

        /// <summary>Какие входы сети относятся к какой теме. Порядок тем — как в <see cref="Topic"/>.</summary>
        private static readonly int[][] Inputs =
        {
            new[] { 0 }, new[] { 1 }, new[] { 2 }, new[] { 3, 19, 20, 32 }, new[] { 4, 5, 6, 7, 8 }, new[] { 9 }, new[] { 10, 11, 12 },
            new[] { 13, 14, 15, 16 }, new[] { 17 }, new[] { 18 }, new[] { 21, 22, 23, 24, 25, 26 }, new[] { 28, 29, 30, 31 }, new[] { 33, 34, 35, 36, 37, 38 }
        };

        /// <summary>Среднее состояние по многим партиям: им подменяют входы, чтобы понять их вклад.</summary>
        public static float[] Typical;

        private readonly NeuralNet _policy;
        private readonly Rng _rng;
        private readonly bool _greedy;
        private readonly ThoughtUnit _unit;

        public bool Explain { get; set; }
        public Thought Last { get; private set; }

        public Agent(NeuralNet policy, Rng rng, bool greedy, ThoughtUnit unit = ThoughtUnit.Probability)
        { _policy = policy; _rng = rng; _greedy = greedy; _unit = unit; }

        public static float[] State(GameSession s)
        {
            var x = new float[StateSize];
            x[0] = s.Gold / 500f;
            x[1] = s.Wave / 15f;
            x[2] = s.Lives / 20f;
            var f = Features.Extract(s.World, s.NextPlan);
            x[3] = s.Net == null ? 0f : s.Net.Predict(f);
            for (int i = 0; i < 4; i++) x[4 + i] = f[i] / 6f;  // простреливаемость маршрута по типам
            x[8] = f[4] / 10f; x[9] = f[5]; x[10] = f[6]; x[11] = f[7]; x[12] = f[8];
            for (int i = 0; i < 4; i++) x[13 + i] = f[9 + i];   // устойчивости врагов
            x[17] = f[14]; x[18] = f[15]; x[19] = f[16] / 3f; x[20] = f[17];
            foreach (var t in s.World.Towers)
            {
                x[21 + (int)t.Type] += 0.1f;
                if (t.Level > 1) x[26] += 0.1f;
            }
            x[27] = 1f;
            for (int i = 0; i < 4; i++) x[28 + i] = f[18 + i] * 3f; // доли особых видов
            x[32] = f[22] / 3f;
            var p = new Planner(s);
            for (int i = 0; i < GameMap.MaxLanes; i++) x[33 + i] = p.LaneShare[i];
            x[38] = s.World.Map.Lanes.Length / 5f;
            return x;
        }

        public static bool[] Mask(GameSession s)
        {
            var m = new bool[Actions];
            bool room = s.World.Towers.Count < 70;
            for (int i = 0; i < 4; i++) m[i] = room && s.Gold >= Balance.Cost((TowerType)i);
            m[4] = room && s.Gold >= Balance.Cost(TowerType.Wall);
            foreach (var t in s.World.Towers)
                if (t.Type != TowerType.Wall && t.Level < s.MaxLevel && Balance.UpgradeCost(t.Type, t.Level) <= s.Gold) m[5 + (int)t.Type] = true;
            m[StartWave] = true;
            return m;
        }

        public static float[] Softmax(float[] logits, bool[] mask)
        {
            float max = float.NegativeInfinity, sum = 0;
            for (int i = 0; i < logits.Length; i++) if (mask[i] && logits[i] > max) max = logits[i];
            var p = new float[logits.Length];
            for (int i = 0; i < p.Length; i++) if (mask[i]) { p[i] = (float)Math.Exp(logits[i] - max); sum += p[i]; }
            for (int i = 0; i < p.Length; i++) p[i] /= sum;
            return p;
        }

        public static int Sample(float[] p, Rng rng)
        {
            float r = rng.Value(), c = 0;
            int last = 0;
            for (int i = 0; i < p.Length; i++) { if (p[i] <= 0) continue; last = i; c += p[i]; if (r < c) return i; }
            return last;
        }

        private int Choose(float[] output, bool[] mask)
        {
            if (!_greedy) return Sample(Softmax(output, mask), _rng);
            int best = StartWave;
            for (int i = 0; i < output.Length; i++) if (mask[i] && output[i] > output[best]) best = i;
            return best;
        }

        /// <summary>Один ход агента. Возвращает false, когда пора начинать волну.</summary>
        public bool Act(GameSession s)
        {
            var mask = Mask(s);
            var state = State(s);
            var output = _policy.Forward(state);
            var thought = Explain ? Describe(s, state, output, mask) : null;
            while (true)
            {
                int a = Choose(output, mask);
                if (a != StartWave && !Apply(s, a)) { mask[a] = false; continue; } // для этого места не нашлось, выбираем другое действие
                if (thought != null) { thought.Chosen = a; Justify(thought, state, output); Last = thought; }
                return a != StartWave;
            }
        }

        public Thought Think(GameSession s)
        {
            var state = State(s);
            var output = _policy.Forward(state);
            var t = Describe(s, state, output, Mask(s));
            t.Chosen = StartWave;
            for (int i = 0; i < Actions; i++) if (t.Allowed[i] && output[i] > output[t.Chosen]) t.Chosen = i;
            Justify(t, state, output);
            return t;
        }

        private Thought Describe(GameSession s, float[] state, float[] output, bool[] mask)
        {
            var t = new Thought { Unit = _unit };
            Array.Copy(mask, t.Allowed, Actions);
            t.Locate(s, new Planner(s));
            var shown = _unit == ThoughtUnit.Probability ? Softmax(output, t.Allowed) : output;
            Array.Copy(shown, t.Score, Actions);
            Remember(t, state);
            return t;
        }

        private static void Remember(Thought t, float[] x)
        {
            var f = t.Facts;
            f[(int)Topic.Gold] = x[0] * 500; f[(int)Topic.Wave] = x[1] * 15; f[(int)Topic.Lives] = x[2] * 20;
            f[(int)Topic.Forecast] = x[3]; f[(int)Topic.Caution] = x[17]; f[(int)Topic.Alpha] = x[18];
            for (int i = 21; i < 26; i++) f[(int)Topic.Towers] += x[i] * 10;
            for (int i = 28; i < 32; i++) f[(int)Topic.Kinds] += x[i] / 3;
            for (int i = 33; i < 38; i++) f[(int)Topic.Lanes] = Math.Max(f[(int)Topic.Lanes], x[i]);
        }

        /// <summary>
        /// Доводы методом заслонения: группа входов заменяется средними значениями, и смотрим,
        /// насколько уменьшился отрыв выбранного действия от лучшего из остальных.
        /// </summary>
        private void Justify(Thought t, float[] state, float[] output)
        {
            if (Typical == null || Typical.Length != StateSize) return;
            float Lead(float[] o)
            {
                float rest = float.NegativeInfinity;
                for (int i = 0; i < Actions; i++) if (i != t.Chosen && t.Allowed[i] && o[i] > rest) rest = o[i];
                return float.IsNegativeInfinity(rest) ? 0 : o[t.Chosen] - rest;
            }
            float lead = Lead(output);
            for (int k = 0; k < Inputs.Length; k++)
            {
                var x = (float[])state.Clone();
                foreach (int i in Inputs[k]) x[i] = Typical[i];
                float effect = lead - Lead(_policy.Forward(x));
                if (effect > 1e-4f) t.Reasons.Add(new Reason { Topic = (Topic)k, Effect = effect });
            }
            t.Reasons.Sort((a, b) => b.Effect.CompareTo(a.Effect));
        }

        public static bool Apply(GameSession s, int action)
        {
            if (action == StartWave) return false;
            var plan = new Planner(s);
            if (action >= 5)
            {
                var t = plan.UpgradeTarget(s, (TowerType)(action - 5));
                return t != null && s.TryUpgrade(t);
            }
            int cell = action == 4 ? plan.PlaceWall(s) : plan.Place(s, (TowerType)action);
            return cell >= 0 && s.TryBuild((TowerType)action, cell) != null;
        }
    }
}
