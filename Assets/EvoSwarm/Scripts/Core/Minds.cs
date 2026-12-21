using System;

namespace EvoSwarm.Core
{
    /// <summary>
    /// Статистик: метод перекрёстной энтропии. Вместо самих врагов хранит распределение —
    /// среднее и разброс каждого гена и вероятности вида, портала и маршрута.
    /// После боя распределение сдвигается к лучшей четверти, следующая волна — новая выборка из него.
    /// </summary>
    public sealed class Statistician : SwarmMind
    {
        private const float Elite = 0.25f, Rate = 0.6f, MinSpread = 0.05f, Smooth = 0.04f;

        private readonly float[] _mean = new float[Genome.Shares], _spread = new float[Genome.Shares];
        private readonly float[] _kind = new float[Balance.Kinds], _route;
        private float _caution = 0.5f, _cautionSpread = 0.3f;

        public Statistician(Rng rng, int lanes) : base(rng, lanes)
        {
            for (int i = 0; i < Genome.Shares; i++) { _mean[i] = 1f / Genome.Shares; _spread[i] = 0.15f; }
            for (int i = 0; i < _kind.Length; i++) _kind[i] = 1f / _kind.Length;
            _route = new float[GameMap.GateCount * (lanes + 1)];
            for (int i = 0; i < _route.Length; i++) _route[i] = 1f / _route.Length;
        }

        public override Genome[] Next(Genome[] pop, float[] fitness, int size, int wave)
        {
            var order = Order(fitness);
            int n = Math.Max(2, (int)(pop.Length * Elite));
            for (int i = 0; i < Genome.Shares; i++)
            {
                float m = 0, v = 0;
                for (int k = 0; k < n; k++) m += pop[order[k]].W[i] / n;
                for (int k = 0; k < n; k++) { float d = pop[order[k]].W[i] - m; v += d * d / n; }
                _mean[i] += Rate * (m - _mean[i]);
                _spread[i] = Math.Max(MinSpread, _spread[i] + Rate * ((float)Math.Sqrt(v) - _spread[i]));
            }
            float c = 0, cv = 0;
            for (int k = 0; k < n; k++) c += pop[order[k]].Caution / n;
            for (int k = 0; k < n; k++) { float d = pop[order[k]].Caution - c; cv += d * d / n; }
            _caution += Rate * (c - _caution);
            _cautionSpread = Math.Max(0.1f, _cautionSpread + Rate * ((float)Math.Sqrt(cv) - _cautionSpread));
            Pull(_kind, k => (int)pop[order[k]].Kind, n);
            Pull(_route, k => pop[order[k]].Gate * (Lanes + 1) + pop[order[k]].Route, n);

            var next = new Genome[size];
            for (int i = 0; i < size; i++)
            {
                var g = new Genome { Caution = _caution + _cautionSpread * Rng.Gauss() };
                for (int k = 0; k < Genome.Shares; k++) g.W[k] = _mean[k] + _spread[k] * Rng.Gauss();
                g.Normalize();
                var kind = (EnemyKind)Draw(_kind);
                g.Kind = Balance.Unlocked(kind, wave) ? kind : EnemyKind.Crawler;
                int r = Draw(_route);
                g.Gate = r / (Lanes + 1); g.Route = r % (Lanes + 1);
                next[i] = g;
            }
            Diversify(next, wave);
            return next;
        }

        private static void Pull(float[] p, Func<int, int> of, int n)
        {
            var f = new float[p.Length];
            for (int k = 0; k < n; k++) f[of(k)] += 1f / n;
            for (int i = 0; i < p.Length; i++) p[i] = (1 - Smooth) * (p[i] + Rate * (f[i] - p[i])) + Smooth / p.Length;
        }

        private int Draw(float[] p)
        {
            float r = Rng.Value();
            for (int i = 0; i < p.Length; i++) { r -= p[i]; if (r < 0) return i; }
            return p.Length - 1;
        }
    }

    /// <summary>
    /// Разведчик: многорукие бандиты с выборкой Томпсона. Не скрещивает врагов, а ведёт учёт:
    /// насколько далеко проходят каждый вид, каждая дорога, каждый уклон в развитии и каждая степень осторожности.
    /// Чем меньше о варианте известно, тем чаще он пробуется. Старый опыт постепенно забывается, потому что оборона меняется.
    /// </summary>
    public sealed class Scout : SwarmMind
    {
        private const float Forget = 0.85f, Noise = 0.25f;
        private const int Builds = Genome.Shares + 1, Cautions = 3;

        /// <summary>Один бандит: по каждому варианту число проб и средний результат.</summary>
        private sealed class Arms
        {
            public readonly float[] N, Sum;
            public Arms(int n) { N = new float[n]; Sum = new float[n]; }
            public void Fade() { for (int i = 0; i < N.Length; i++) { N[i] *= Forget; Sum[i] *= Forget; } }
            public void Add(int i, float v) { N[i]++; Sum[i] += v; }

            public int Pick(Rng rng, int count, float prior)
            {
                int best = 0; float top = float.NegativeInfinity;
                for (int i = 0; i < count; i++)
                {
                    // Апостериорное нормальное распределение с одним воображаемым наблюдением prior.
                    float v = (Sum[i] + prior) / (N[i] + 1) + Noise / (float)Math.Sqrt(N[i] + 1) * rng.Gauss();
                    if (v > top) { top = v; best = i; }
                }
                return best;
            }
        }

        private readonly Arms _kind = new Arms(Balance.Kinds), _build = new Arms(Builds), _caution = new Arms(Cautions), _route;

        public Scout(Rng rng, int lanes) : base(rng, lanes) { _route = new Arms(GameMap.GateCount * (lanes + 1)); }

        private static int BuildOf(Genome g)
        {
            int top = 0;
            for (int i = 1; i < Genome.Shares; i++) if (g.W[i] > g.W[top]) top = i;
            return g.W[top] > 0.3f ? top : Genome.Shares;
        }

        public override Genome[] Next(Genome[] pop, float[] fitness, int size, int wave)
        {
            float mean = 0;
            foreach (float f in fitness) mean += f / fitness.Length;
            _kind.Fade(); _build.Fade(); _caution.Fade(); _route.Fade();
            for (int i = 0; i < pop.Length; i++)
            {
                var g = pop[i];
                _kind.Add((int)g.Kind, fitness[i]);
                _build.Add(BuildOf(g), fitness[i]);
                _caution.Add(Math.Min(Cautions - 1, (int)(g.Caution * Cautions)), fitness[i]);
                _route.Add(g.Gate * (Lanes + 1) + g.Route, fitness[i]);
            }
            int kinds = 1;
            while (kinds < Balance.Kinds && Balance.Unlocked((EnemyKind)kinds, wave)) kinds++;
            var next = new Genome[size];
            for (int i = 0; i < size; i++)
            {
                var g = new Genome { Kind = (EnemyKind)_kind.Pick(Rng, kinds, mean) };
                int b = _build.Pick(Rng, Builds, mean), r = _route.Pick(Rng, _route.N.Length, mean);
                for (int k = 0; k < Genome.Shares; k++) g.W[k] = (k == b ? 1.1f : 0.2f) * (0.7f + 0.6f * Rng.Value());
                g.Caution = (_caution.Pick(Rng, Cautions, mean) + Rng.Value()) / Cautions;
                g.Gate = r / (Lanes + 1); g.Route = r % (Lanes + 1);
                g.Normalize();
                next[i] = g;
            }
            Diversify(next, wave);
            return next;
        }
    }

    /// <summary>
    /// Стратег: имитация отжига по нейросети-предсказателю. Меняет состав волны понемногу и спрашивает сеть,
    /// стал ли прорыв вероятнее; плохие изменения иногда принимает, чтобы не застрять.
    /// Сеть может ошибаться, поэтому итог проверяется мысленным боем и без пользы отбрасывается.
    /// </summary>
    public sealed class Strategist : SwarmMind
    {
        private const int Moves = 160;
        private const float Hot = 0.35f, Cold = 0.02f;
        private readonly NeuralNet _net;
        private int _wave = -1;
        private float _best;

        public Strategist(Rng rng, int lanes, NeuralNet net) : base(rng, lanes) { _net = net; }

        /// <summary>После настоящего боя: лучшая половина остаётся, остальные — её изменённые копии.</summary>
        public override Genome[] Next(Genome[] pop, float[] fitness, int size, int wave)
        {
            var order = Order(fitness);
            int keep = Math.Max(1, pop.Length / 2);
            var next = new Genome[size];
            for (int i = 0; i < size; i++)
            {
                var g = pop[order[i % keep]].Clone();
                next[i] = i < keep ? g : Mutate(g, wave);
            }
            Diversify(next, wave);
            return next;
        }

        public override Genome[] VirtualGeneration(World layout, Genome[] pop, float budget, int size, int wave, out float meanFitness)
        {
            if (_wave != wave) { _wave = wave; _best = Try(layout, pop, budget); }
            var found = _net == null ? Perturb(pop, wave) : Anneal(layout, pop, budget, wave);
            Diversify(found, wave);
            float f = Try(layout, found, budget);
            if (f >= _best) { _best = f; pop = found; }
            meanFitness = _best;
            return pop;
        }

        private float Try(World layout, Genome[] pop, float budget)
        {
            var run = new WaveRunner(layout.CloneLayout(), new WavePlan { Genomes = pop, Budget = budget }, Rng);
            run.RunToEnd();
            float sum = 0;
            foreach (float f in run.Fitness) sum += f / pop.Length;
            return sum;
        }

        private Genome[] Perturb(Genome[] pop, int wave)
        {
            var p = new Genome[pop.Length];
            for (int i = 0; i < p.Length; i++) p[i] = Mutate(pop[i].Clone(), wave);
            return p;
        }

        private Genome[] Anneal(World layout, Genome[] pop, float budget, int wave)
        {
            var now = new Genome[pop.Length];
            for (int i = 0; i < now.Length; i++) now[i] = pop[i].Clone();
            var plan = new WavePlan { Genomes = now, Budget = budget };
            float Value() => _net.Forward(Features.Extract(layout, plan))[0]; // логит прорыва
            float value = Value(), top = value;
            var best = (Genome[])now.Clone();
            for (int step = 0; step < Moves; step++)
            {
                float heat = Hot * (float)Math.Pow(Cold / Hot, step / (Moves - 1.0));
                int i = Rng.Range(0, now.Length);
                var old = now[i];
                now[i] = Rng.Value() < 0.3f ? Genome.Random(Rng, wave, Lanes) : Mutate(Rng.Value() < 0.5f ? now[Rng.Range(0, now.Length)].Clone() : old.Clone(), wave);
                float v = Value();
                if (v >= value || Rng.Value() < Math.Exp((v - value) / heat))
                {
                    value = v;
                    if (v > top) { top = v; best = (Genome[])now.Clone(); }
                }
                else now[i] = old;
            }
            for (int i = 0; i < best.Length; i++) best[i] = best[i].Clone();
            return best;
        }
    }
}
