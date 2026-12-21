using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using EvoSwarm.Core;

/// <summary>Небольшая сеть с обратным распространением ошибки и оптимизатором Adam.</summary>
sealed class TrainNet
{
    public readonly int[] Sizes;
    public readonly double[][] W, B;
    private readonly double[][] _mw, _vw, _mb, _vb;
    private int _t;

    public TrainNet(int[] sizes, Rng rng)
    {
        Sizes = sizes;
        int n = sizes.Length - 1;
        W = new double[n][]; B = new double[n][];
        _mw = new double[n][]; _vw = new double[n][]; _mb = new double[n][]; _vb = new double[n][];
        for (int l = 0; l < n; l++)
        {
            double scale = l == n - 1 ? 0.01 : Math.Sqrt(1.0 / sizes[l]);
            W[l] = Enumerable.Range(0, sizes[l] * sizes[l + 1]).Select(_ => rng.Gauss() * scale).ToArray();
            B[l] = new double[sizes[l + 1]];
            _mw[l] = new double[W[l].Length]; _vw[l] = new double[W[l].Length];
            _mb[l] = new double[B[l].Length]; _vb[l] = new double[B[l].Length];
        }
    }

    public double[][] Forward(float[] x)
    {
        var a = new double[Sizes.Length][];
        a[0] = Array.ConvertAll(x, v => (double)v);
        for (int l = 0; l < W.Length; l++)
        {
            int nIn = Sizes[l], nOut = Sizes[l + 1];
            a[l + 1] = new double[nOut];
            for (int j = 0; j < nOut; j++)
            {
                double s = B[l][j];
                for (int i = 0; i < nIn; i++) s += W[l][j * nIn + i] * a[l][i];
                a[l + 1][j] = l == W.Length - 1 ? s : Math.Tanh(s);
            }
        }
        return a;
    }

    public (double[][] w, double[][] b) ZeroGrad() =>
        (W.Select(x => new double[x.Length]).ToArray(), B.Select(x => new double[x.Length]).ToArray());

    /// <summary>outGrad — производная функции потерь по выходам сети.</summary>
    public void Backward(double[][] a, double[] outGrad, (double[][] w, double[][] b) g)
    {
        var d = outGrad;
        for (int l = W.Length - 1; l >= 0; l--)
        {
            int nIn = Sizes[l], nOut = Sizes[l + 1];
            var prev = new double[nIn];
            for (int j = 0; j < nOut; j++)
            {
                if (d[j] == 0) continue;
                g.b[l][j] += d[j];
                for (int i = 0; i < nIn; i++) { g.w[l][j * nIn + i] += d[j] * a[l][i]; prev[i] += d[j] * W[l][j * nIn + i]; }
            }
            if (l > 0) for (int i = 0; i < nIn; i++) prev[i] *= 1 - a[l][i] * a[l][i];
            d = prev;
        }
    }

    public void Adam((double[][] w, double[][] b) g, double lr)
    {
        _t++;
        double norm = Math.Sqrt(g.w.Sum(x => x.Sum(v => v * v)) + g.b.Sum(x => x.Sum(v => v * v)));
        double clip = norm > 1 ? 1 / norm : 1;
        for (int l = 0; l < W.Length; l++) { Upd(W[l], g.w[l], _mw[l], _vw[l], lr, clip); Upd(B[l], g.b[l], _mb[l], _vb[l], lr, clip); }
    }

    private void Upd(double[] p, double[] g, double[] m, double[] v, double lr, double clip)
    {
        double c1 = 1 - Math.Pow(.9, _t), c2 = 1 - Math.Pow(.999, _t);
        for (int i = 0; i < p.Length; i++)
        {
            double x = g[i] * clip;
            m[i] = .9 * m[i] + .1 * x; v[i] = .999 * v[i] + .001 * x * x;
            p[i] -= lr * (m[i] / c1) / (Math.Sqrt(v[i] / c2) + 1e-8);
        }
    }

    public string Export()
    {
        var sb = new StringBuilder();
        sb.Append(string.Join(" ", Sizes)).Append('\n');
        sb.Append(string.Join(" ", Enumerable.Repeat("0", Sizes[0]))).Append('\n');
        sb.Append(string.Join(" ", Enumerable.Repeat("1", Sizes[0]))).Append('\n');
        for (int l = 0; l < W.Length; l++)
            foreach (var arr in new[] { W[l], B[l] })
                sb.Append(string.Join(" ", arr.Select(x => x.ToString("G7", CultureInfo.InvariantCulture)))).Append('\n');
        return sb.ToString();
    }
}

/// <summary>
/// Обучение с подкреплением: PPO (градиент политики с ограничением шага) и критик-базовая линия.
/// Награда за волну: +1/15 за пройденную волну, минус доля потерянных жизней, +1 за победу.
/// </summary>
static class RlTrainer
{
    sealed class StepData { public float[] X; public bool[] M; public int A; public double P, R, Adv, Ret, V; }


    static GameSession Episode(SessionConfig cfg, NeuralNet forecast, TrainNet pi, TrainNet vf, Rng rng, List<StepData> steps)
    {
        var s = new GameSession(cfg, forecast);
        s.World.RecordEvents = false;
        while (s.Phase != Phase.Won && s.Phase != Phase.Lost)
        {
            if (s.Phase == Phase.Evolving) { s.StepEvolution(); continue; }
            for (int guard = 0; guard < 40 && s.Phase == Phase.Build; guard++)
            {
                var d = new StepData { X = Agent.State(s), M = Agent.Mask(s) };
                var o = pi.Forward(d.X);
                var p = Agent.Softmax(Array.ConvertAll(o[o.Length - 1], v => (float)v), d.M);
                d.A = guard == 39 ? Agent.StartWave : Agent.Sample(p, rng);
                d.P = Math.Max(p[d.A], 1e-8);
                var vo = vf.Forward(d.X);
                d.V = vo[vo.Length - 1][0];
                steps.Add(d);
                if (Agent.Apply(s, d.A)) continue;
                if (d.A != Agent.StartWave && guard < 39) { d.R -= 0.01; continue; } // место не нашлось
                int lives = s.Lives;
                s.StartWave();
                while (s.Phase == Phase.Wave) s.StepWave(Balance.Dt);
                d.R += (s.Phase == Phase.Lost ? 0 : 1.0 / Balance.WavesToWin) - (lives - s.Lives) / 20.0 + (s.Phase == Phase.Won ? 1 : 0);
            }
            if (s.Phase == Phase.Build) { s.StartWave(); while (s.Phase == Phase.Wave) s.StepWave(Balance.Dt); }
        }
        const double gamma = 0.995, lambda = 0.95;
        double adv = 0, next = 0;
        for (int i = steps.Count - 1; i >= 0; i--)
        {
            var d = steps[i];
            adv = d.R + gamma * next - d.V + gamma * lambda * adv;
            d.Adv = adv; d.Ret = adv + d.V; next = d.V;
        }
        return s;
    }

    public static void Train(string netFile, string policyFile, string logFile, double minutes)
    {
        var forecast = NeuralNet.Parse(File.ReadAllText(netFile));
        var rng = new Rng(2026);
        var pi = new TrainNet(new[] { Agent.StateSize, 64, 32, Agent.Actions }, rng);
        var vf = new TrainNet(new[] { Agent.StateSize, 64, 32, 1 }, rng);
        var log = new StringBuilder("iter,games,win,waves,ret,entropy\n");
        var clock = System.Diagnostics.Stopwatch.StartNew();
        int games = 0;
        const int batchGames = 96;
        for (int it = 0; clock.Elapsed.TotalMinutes < minutes; it++)
        {
            var all = new List<StepData>[batchGames];
            var end = new GameSession[batchGames];
            int baseSeed = 1000000 + it * batchGames;
            Parallel.For(0, batchGames, k =>
            {
                all[k] = new List<StepData>();
                end[k] = Episode(SessionConfig.For((Difficulty)(k % 3), baseSeed + k), forecast, pi, vf, new Rng(baseSeed + k), all[k]);
            });
            games += batchGames;
            var data = all.SelectMany(x => x).ToArray();
            double mean = data.Average(d => d.Adv), std = Math.Sqrt(data.Average(d => (d.Adv - mean) * (d.Adv - mean))) + 1e-8;
            foreach (var d in data) d.Adv = (d.Adv - mean) / std;
            double frac = clock.Elapsed.TotalMinutes / minutes, lr = 1e-3 * (1 - 0.8 * frac), entK = 0.01 * (1 - 0.8 * frac), ent = 0;
            int seen = 0;
            for (int epoch = 0; epoch < 4; epoch++)
            {
                rng.Shuffle(data);
                for (int b = 0; b + 512 <= data.Length || b == 0; b += 512)
                {
                    int n = Math.Min(512, data.Length - b);
                    var gp = pi.ZeroGrad(); var gv = vf.ZeroGrad();
                    for (int i = b; i < b + n; i++)
                    {
                        var d = data[i];
                        var a = pi.Forward(d.X);
                        var p = Agent.Softmax(Array.ConvertAll(a[a.Length - 1], v => (float)v), d.M);
                        double ratio = p[d.A] / d.P, h = 0;
                        foreach (var q in p) if (q > 0) h -= q * Math.Log(q);
                        ent += h; seen++;
                        bool clipped = d.Adv > 0 ? ratio > 1.2 : ratio < 0.8;
                        var g = new double[p.Length];
                        for (int j = 0; j < p.Length; j++)
                        {
                            if (!d.M[j]) continue;
                            if (!clipped) g[j] -= d.Adv * ratio * ((j == d.A ? 1 : 0) - p[j]) / n;
                            if (p[j] > 0) g[j] += entK * p[j] * (Math.Log(p[j]) + h) / n; // бонус за разнообразие
                        }
                        pi.Backward(a, g, gp);
                        var va = vf.Forward(d.X);
                        vf.Backward(va, new[] { (va[va.Length - 1][0] - d.Ret) / n }, gv);
                    }
                    pi.Adam(gp, lr); vf.Adam(gv, lr * 2);
                }
            }
            double win = end.Count(s => s.Phase == Phase.Won) / (double)batchGames, waves = end.Average(s => s.History.Count);
            log.Append(string.Format(CultureInfo.InvariantCulture, "{0},{1},{2:0.###},{3:0.##},{4:0.###},{5:0.###}\n", it, games, win, waves, all.Average(x => x.Sum(d => d.R)), ent / seen));
            if (it % 20 == 0)
            {
                Console.WriteLine($"{clock.Elapsed.TotalMinutes:0.0} мин  партий {games}  побед {win:P0}  волн {waves:0.0}  энтропия {ent / seen:0.00}");
                File.WriteAllText(policyFile, pi.Export()); File.WriteAllText(logFile, log.ToString());
            }
        }
        File.WriteAllText(policyFile, pi.Export());
        File.WriteAllText(logFile, log.ToString());
    }
}
