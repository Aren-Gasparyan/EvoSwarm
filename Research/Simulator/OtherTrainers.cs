using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using EvoSwarm.Core;

/// <summary>Партия как среда обучения: состояние, доступные действия, награда. Правила те же, что у PPO.</summary>
static class Env
{
    public delegate int Choice(float[] state, bool[] mask);
    public delegate void Seen(float[] state, bool[] mask, int action, double reward);

    public static GameSession Play(SessionConfig cfg, NeuralNet forecast, Choice choose, Seen seen, out double total)
    {
        var s = new GameSession(cfg, forecast);
        s.World.RecordEvents = false;
        total = 0;
        while (s.Phase != Phase.Won && s.Phase != Phase.Lost)
        {
            if (s.Phase == Phase.Evolving) { s.StepEvolution(); continue; }
            for (int moves = 0; s.Phase == Phase.Build; moves++)
            {
                var x = Agent.State(s);
                var m = Agent.Mask(s);
                int a;
                while (true)
                {
                    a = moves >= 39 ? Agent.StartWave : choose(x, m);
                    if (a == Agent.StartWave || Agent.Apply(s, a)) break;
                    m[a] = false; // места нет, действие недоступно
                }
                double r = 0;
                if (a == Agent.StartWave)
                {
                    int lives = s.Lives;
                    s.StartWave();
                    while (s.Phase == Phase.Wave) s.StepWave(Balance.Dt);
                    r = (s.Phase == Phase.Lost ? 0 : 1.0 / Balance.WavesToWin) - (lives - s.Lives) / 20.0 + (s.Phase == Phase.Won ? 1 : 0);
                    total += r;
                }
                seen?.Invoke(x, m, a, r);
            }
        }
        return s;
    }

    public static int Best(double[] q, bool[] mask)
    {
        int best = -1;
        for (int i = 0; i < q.Length; i++) if (mask[i] && (best < 0 || q[i] > q[best])) best = i;
        return best;
    }

    public static void Report(string name, double minutes, int games, GameSession[] end) =>
        Console.WriteLine($"{name} {minutes:0.0} мин  партий {games}  побед {end.Count(s => s.Phase == Phase.Won) * 100.0 / end.Length:0} %  волн {end.Average(s => s.History.Count):0.0}");
}

/// <summary>
/// Двойной DQN: сеть оценивает, сколько награды принесёт каждое действие до конца партии.
/// Буфер опыта, медленная целевая сеть, возврат на пять шагов вперёд, ε-жадная разведка.
/// </summary>
static class DqnTrainer
{
    sealed class Memory { public float[] X, Next; public bool[] NextMask; public int A; public double R, Gamma; }

    const double Gamma = 0.995;
    const int Steps = 5;

    static List<Memory> Episode(SessionConfig cfg, NeuralNet forecast, TrainNet q, double eps, Rng rng, out GameSession end)
    {
        var x = new List<float[]>(); var m = new List<bool[]>(); var a = new List<int>(); var r = new List<double>();
        end = Env.Play(cfg, forecast, (s, mask) =>
        {
            if (rng.Value() < eps)
            {
                var ok = Enumerable.Range(0, mask.Length).Where(i => mask[i]).ToArray();
                return ok[rng.Range(0, ok.Length)];
            }
            return Env.Best(q.Forward(s)[^1], mask);
        }, (s, mask, act, rew) => { x.Add(s); m.Add(mask); a.Add(act); r.Add(rew); }, out _);
        var list = new List<Memory>();
        for (int i = 0; i < x.Count; i++)
        {
            double sum = 0, g = 1;
            int j = i;
            for (; j < x.Count && j < i + Steps; j++) { sum += g * r[j]; g *= Gamma; }
            list.Add(new Memory { X = x[i], A = a[i], R = sum, Gamma = g, Next = j < x.Count ? x[j] : null, NextMask = j < x.Count ? m[j] : null });
        }
        return list;
    }

    public static void Train(string netFile, string outFile, string logFile, double minutes)
    {
        var forecast = NeuralNet.Parse(File.ReadAllText(netFile));
        var rng = new Rng(4051);
        var sizes = new[] { Agent.StateSize, 64, 32, Agent.Actions };
        var q = new TrainNet(sizes, rng); var target = new TrainNet(sizes, rng);
        Copy(q, target);
        const int capacity = 250000, batchGames = 32, batch = 128;
        var memory = new List<Memory>();
        int at = 0, games = 0, updates = 0;
        var log = new StringBuilder("iter,games,win,waves,eps\n");
        var clock = System.Diagnostics.Stopwatch.StartNew();
        for (int it = 0; clock.Elapsed.TotalMinutes < minutes; it++)
        {
            double frac = clock.Elapsed.TotalMinutes / minutes, eps = Math.Max(0.03, 1 - frac / 0.35), lr = 7e-4 * (1 - 0.85 * frac);
            var got = new List<Memory>[batchGames]; var end = new GameSession[batchGames];
            int seed = 3000000 + games;
            Parallel.For(0, batchGames, k => got[k] = Episode(SessionConfig.For((Difficulty)(k % 3), seed + k), forecast, q, eps, new Rng(seed + k), out end[k]));
            games += batchGames;
            int fresh = 0;
            foreach (var e in got.SelectMany(z => z)) { if (memory.Count < capacity) memory.Add(e); else { memory[at] = e; at = (at + 1) % capacity; } fresh++; }
            if (memory.Count < 5000) continue;
            for (int u = 0; u < fresh * 8 / batch; u++)
            {
                var pick = new Memory[batch];
                for (int i = 0; i < batch; i++) pick[i] = memory[rng.Range(0, memory.Count)];
                // Половины пакета считаются на двух ядрах, затем градиенты складываются.
                var g = new[] { q.ZeroGrad(), q.ZeroGrad() };
                Parallel.For(0, 2, h =>
                {
                    for (int i = h * batch / 2; i < (h + 1) * batch / 2; i++)
                    {
                        var e = pick[i];
                        double y = e.R;
                        if (e.Next != null) y += e.Gamma * target.Forward(e.Next)[^1][Env.Best(q.Forward(e.Next)[^1], e.NextMask)];
                        var o = q.Forward(e.X);
                        var d = new double[Agent.Actions];
                        d[e.A] = Math.Max(-1, Math.Min(1, o[^1][e.A] - y)) / batch; // функция потерь Хьюбера
                        q.Backward(o, d, g[h]);
                    }
                });
                for (int l = 0; l < g[0].w.Length; l++)
                {
                    for (int i = 0; i < g[0].w[l].Length; i++) g[0].w[l][i] += g[1].w[l][i];
                    for (int i = 0; i < g[0].b[l].Length; i++) g[0].b[l][i] += g[1].b[l][i];
                }
                q.Adam(g[0], lr);
                if (++updates % 800 == 0) Copy(q, target);
            }
            log.Append(string.Format(CultureInfo.InvariantCulture, "{0},{1},{2:0.###},{3:0.##},{4:0.###}\n", it, games, end.Count(s => s.Phase == Phase.Won) / (double)batchGames, end.Average(s => s.History.Count), eps));
            if (it % 40 == 0) { Env.Report("DQN", clock.Elapsed.TotalMinutes, games, end); File.WriteAllText(outFile, q.Export()); File.WriteAllText(logFile, log.ToString()); }
        }
        File.WriteAllText(outFile, q.Export()); File.WriteAllText(logFile, log.ToString());
    }

    static void Copy(TrainNet a, TrainNet b)
    {
        for (int l = 0; l < a.W.Length; l++) { Array.Copy(a.W[l], b.W[l], a.W[l].Length); Array.Copy(a.B[l], b.B[l], a.B[l].Length); }
    }
}

/// <summary>
/// Нейроэволюция: веса сети меняет не градиент, а эволюционная стратегия.
/// Вокруг текущих весов θ пробуются пары θ ± σε, шаг делается в сторону тех ε, что сыграли лучше.
/// </summary>
static class EsTrainer
{
    public static void Train(string netFile, string outFile, string logFile, double minutes)
    {
        var forecast = NeuralNet.Parse(File.ReadAllText(netFile));
        var rng = new Rng(777);
        var sizes = new[] { Agent.StateSize, 24, Agent.Actions };
        var net = new TrainNet(sizes, rng);
        for (int i = 0; i < net.W[^1].Length; i++) net.W[^1][i] *= 20; // иначе у всех действий почти равные оценки
        var theta = Flat(net);
        int n = theta.Length, games = 0;
        const int pairs = 20, perNet = 3;
        double[] m = new double[n], v = new double[n];
        var log = new StringBuilder("iter,games,win,waves,ret\n");
        var clock = System.Diagnostics.Stopwatch.StartNew();
        for (int it = 0; clock.Elapsed.TotalMinutes < minutes; it++)
        {
            double frac = clock.Elapsed.TotalMinutes / minutes, sigma = 0.12 * (1 - 0.6 * frac), lr = 0.06 * (1 - 0.7 * frac);
            var noise = new double[pairs][];
            for (int p = 0; p < pairs; p++) { noise[p] = new double[n]; for (int i = 0; i < n; i++) noise[p][i] = rng.Gauss(); }
            var score = new double[pairs * 2]; var end = new GameSession[pairs * 2 * perNet];
            int seed = 5000000 + it * perNet;
            Parallel.For(0, pairs * 2, k =>
            {
                double sign = k % 2 == 0 ? 1 : -1;
                var t = new double[n];
                for (int i = 0; i < n; i++) t[i] = theta[i] + sign * sigma * noise[k / 2][i];
                var candidate = Build(sizes, t);
                for (int g = 0; g < perNet; g++)
                {
                    end[k * perNet + g] = Env.Play(SessionConfig.For((Difficulty)(g % 3), seed + g), forecast, (s, mask) => Env.Best(candidate.Forward(s)[^1], mask), null, out double r);
                    score[k] += r;
                }
            });
            games += end.Length;
            // Вместо самих наград берутся места: один удачный выброс не перетянет шаг на себя.
            var rank = new double[score.Length];
            var order = Enumerable.Range(0, score.Length).OrderBy(i => score[i]).ToArray();
            for (int i = 0; i < order.Length; i++) rank[order[i]] = i / (order.Length - 1.0) - 0.5;
            double c1 = 1 - Math.Pow(.9, it + 1), c2 = 1 - Math.Pow(.999, it + 1);
            for (int i = 0; i < n; i++)
            {
                double g = 0;
                for (int p = 0; p < pairs; p++) g += (rank[2 * p] - rank[2 * p + 1]) * noise[p][i];
                g /= 2 * pairs * sigma;
                m[i] = .9 * m[i] + .1 * g; v[i] = .999 * v[i] + .001 * g * g;
                theta[i] += lr * (m[i] / c1) / (Math.Sqrt(v[i] / c2) + 1e-8);
            }
            log.Append(string.Format(CultureInfo.InvariantCulture, "{0},{1},{2:0.###},{3:0.##},{4:0.###}\n", it, games, end.Count(s => s.Phase == Phase.Won) / (double)end.Length, end.Average(s => s.History.Count), score.Average() / perNet));
            if (it % 8 == 0) { Env.Report("ЭС", clock.Elapsed.TotalMinutes, games, end); File.WriteAllText(outFile, Build(sizes, theta).Export()); File.WriteAllText(logFile, log.ToString()); }
        }
        File.WriteAllText(outFile, Build(sizes, theta).Export()); File.WriteAllText(logFile, log.ToString());
    }

    static double[] Flat(TrainNet t) => t.W.Zip(t.B, (w, b) => w.Concat(b)).SelectMany(x => x).ToArray();

    static TrainNet Build(int[] sizes, double[] t)
    {
        var net = new TrainNet(sizes, new Rng(1));
        int k = 0;
        for (int l = 0; l < net.W.Length; l++)
        {
            Array.Copy(t, k, net.W[l], 0, net.W[l].Length); k += net.W[l].Length;
            Array.Copy(t, k, net.B[l], 0, net.B[l].Length); k += net.B[l].Length;
        }
        return net;
    }
}
