using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using EvoSwarm.Core;

/// <summary>
/// Консольный симулятор: тот же код боя, что и в игре, но без графики.
///   test                      — проверки корректности
///   dataset  файл партий      — данные для обучения сети
///   compare  файл партий      — эксперимент: эволюция против случайных и одинаковых врагов
///   balance  партий [сеть]    — доля побед бота на каждой сложности
///   ga       файл             — сходимость генетического алгоритма
///   rl       минут журнал     — обучение агента с подкреплением (PPO)
///   dqn      минут журнал     — то же методом DQN
///   es       минут журнал     — нейроэволюция
///   cup      файл карт        — турнир всех моделей на новых картах
///   endless  партий           — сколько волн держится агент в бесконечном режиме
///   flank    файл             — находит ли рой незащищённый переход
///   kinds    файл партий      — какие виды и маршруты выбирает рой
///   sizes    партий [сложн] — как размер карты и число переходов влияют на победы
///   minds    файл партий      — какой разум роя опаснее при равном бюджете
///   matrix   файл карт        — каждая модель против каждого разума роя
///   typical  партий           — среднее состояние игры, нужно для разбора мыслей ИИ
///   bench                     — скорость: A* против Дейкстры, сеть против симуляции
/// </summary>
static class Program
{
    static string F(float x) => x.ToString("0.#####", CultureInfo.InvariantCulture);
    static string Net => Path.Combine(Root, "Assets/EvoSwarm/Resources/EvoSwarm/network.txt");
    static string Root
    {
        get
        {
            var d = new DirectoryInfo(Directory.GetCurrentDirectory());
            while (d != null && !Directory.Exists(Path.Combine(d.FullName, "Assets"))) d = d.Parent;
            return d?.FullName ?? ".";
        }
    }
    static string Policy => Path.Combine(Root, "Assets/EvoSwarm/Resources/EvoSwarm/policy.txt");
    static string Brain(string name) => Path.Combine(Root, "Assets/EvoSwarm/Resources/EvoSwarm/" + name + ".txt");
    static NeuralNet LoadNet() => File.Exists(Net) ? NeuralNet.Parse(File.ReadAllText(Net)) : null;

    static void Main(string[] a)
    {
        string cmd = a.Length > 0 ? a[0] : "test";
        var sw = Stopwatch.StartNew();
        if (cmd == "test") Test();
        if (cmd == "dataset") Dataset(a[1], int.Parse(a[2]));
        if (cmd == "compare") Compare(a[1], int.Parse(a[2]));
        if (cmd == "balance") BalanceRun(int.Parse(a[1]));
        if (cmd == "ga") Ga(a[1]);
        if (cmd == "bench") Bench();
        if (cmd == "flank") Flank(a[1]);
        if (cmd == "sizes") Sizes(int.Parse(a[1]), a.Length > 2 ? (Difficulty)int.Parse(a[2]) : Difficulty.Normal);
        if (cmd == "minds") Minds(a[1], int.Parse(a[2]));
        if (cmd == "matrix") Matrix(a[1], int.Parse(a[2]));
        if (cmd == "typical") Typical(int.Parse(a[1]));
        if (cmd == "kinds") KindStats(a[1], int.Parse(a[2]));
        if (cmd == "rl") RlTrainer.Train(Net, Policy, a[2], double.Parse(a[1], CultureInfo.InvariantCulture));
        if (cmd == "dqn") DqnTrainer.Train(Net, Brain("dqn"), a[2], double.Parse(a[1], CultureInfo.InvariantCulture));
        if (cmd == "es") EsTrainer.Train(Net, Brain("evolved"), a[2], double.Parse(a[1], CultureInfo.InvariantCulture));
        if (cmd == "endless") Endless(int.Parse(a[1]));
        if (cmd == "cup") Cup(a[1], int.Parse(a[2]));
        Console.Error.WriteLine($"[{cmd}] {sw.Elapsed.TotalSeconds:0.0} с");
    }

    static GameSession Play(SessionConfig c, NeuralNet net, BotStyle style, int botSeed, Action<GameSession> beforeWave = null)
    {
        var s = new GameSession(c, net);
        s.World.RecordEvents = false;
        var bot = new Bot(botSeed, style);
        while (s.Phase != Phase.Won && s.Phase != Phase.Lost && s.Wave <= 60)
        {
            if (s.Phase == Phase.Evolving) { s.StepEvolution(); continue; }
            bot.SpendGold(s);
            beforeWave?.Invoke(s);
            s.StartWave();
            while (s.Phase == Phase.Wave) s.StepWave(Balance.Dt);
        }
        return s;
    }

    static void Check(bool ok, string name)
    {
        Console.WriteLine((ok ? "  ok   " : "  FAIL ") + name);
        if (!ok) Environment.ExitCode = 1;
    }

    static void Test()
    {
        var rng = new Rng(5);
        // 1. A* и Дейкстра обязаны давать одинаковую цену на случайных взвешенных картах, в том числе с тоннелями.
        bool same = true, smaller = true, lanes = true;
        for (int i = 0; i < 400; i++)
        {
            var m = GameMap.Generate(i);
            if (!m.LanesOpen() || m.Lanes.Length < 2 || m.Lanes.Length > 5) lanes = false;
            var danger = new float[m.Size];
            for (int c = 0; c < m.Size; c++) danger[c] = rng.Value() * 3;
            float lam = rng.Value();
            var f = new FlowField(m.Size);
            Pathfinder.Dijkstra(m, m.Base, danger, lam, false, false, f, new MinHeap());
            Pathfinder.AStar(m, danger, lam, m.Gates[0], m.Base, out float cost, out int ex);
            if (Math.Abs(cost - f.Cost[m.Gates[0]]) > 1e-2f) same = false;
            if (ex > m.Size) smaller = false;
        }
        Check(same, "A* и Дейкстра дают одинаковую стоимость (400 карт с тоннелями)");
        Check(smaller, "A* раскрывает не больше клеток, чем есть на карте");
        Check(lanes, "на каждой карте открыты все переходы, их от 2 до 5");

        // Землекоп: постройки его не останавливают, но и выигрыш от них виден. Ряд башен он проходит насквозь.
        bool digs = true; int under = 0;
        for (int i = 0; i < 100; i++)
        {
            var m = GameMap.Generate(i);
            for (int c = 0; c < m.Size; c++) if (m.Buildable(c) && rng.Value() < .25f) m.Built[c] = rng.Value() < .5f ? GameMap.Tower : GameMap.Wall;
            var f = new FlowField(m.Size); var w = new FlowField(m.Size);
            Pathfinder.Dijkstra(m, m.Base, null, 0, true, false, f, new MinHeap());
            Pathfinder.Dijkstra(m, m.Base, null, 0, false, false, w, new MinHeap());
            foreach (int g in m.Gates)
            {
                if (float.IsInfinity(f.Cost[g]) || f.Cost[g] > w.Cost[g] + 1e-3f) digs = false;
                for (int c = g; c >= 0 && c != m.Base; c = f.Next[c]) if (m.Built[c] == GameMap.Tower) { under++; break; }
            }
        }
        Check(digs && under > 0, $"землекоп проходит под башнями и стенами и не дальше пешего ({under} путей из 200 под башней)");

        // 2. Геномы всегда на симплексе.
        var evo = new Evolution(rng, 5);
        var pop = evo.RandomPopulation(50, 9);
        bool simplex = true;
        for (int g = 0; g < 50; g++)
        {
            var fit = pop.Select(_ => rng.Value()).ToArray();
            pop = evo.Next(pop, fit, 50, 9);
            foreach (var x in pop)
                if (Math.Abs(x.W.Sum() - 1) > 1e-4 || x.W.Any(v => v < 0) || x.Caution < 0 || x.Caution > 1) simplex = false;
        }
        Check(simplex, "гены остаются на симплексе 50 поколений");
        Check(Enumerable.Range(1, 4).All(k => pop.Count(x => (int)x.Kind == k) <= 15), "ни один особый вид не занимает больше 30% роя");

        // 3. Путь нельзя перекрыть; каждый враг учтён; партия повторяется по seed.
        bool open = true, counted = true, spread = true;
        for (int i = 0; i < 12; i++)
        {
            var s = Play(SessionConfig.For(Difficulty.Normal, i), LoadNet(), (BotStyle)(i % 4), i,
                x =>
                {
                    if (!x.World.Map.LanesOpen()) open = false;
                    int n = x.NextPlan.Genomes.Length, top = x.NextPlan.Genomes.Select(g => x.World.RouteOf(g).Lane).Where(l => l >= 0).GroupBy(l => l).Max(g => g.Count());
                    if (top > Math.Max(2, (int)(n * Balance.LaneCap(x.World.Map.Lanes.Length)))) spread = false;
                });
            if (s.Phase == Phase.Won && s.Runner.Killed + s.Runner.Leaked != s.Runner.Plan.Genomes.Length) counted = false;
        }
        Check(open, "игрок не может закрыть ни один переход");
        Check(spread, "доля одного перехода не выше предела");
        Check(counted, "убитые + прошедшие = вся волна");
        string Sig(GameSession s) => s.Score + "/" + s.Gold + "/" + s.Wave + "/" + string.Join(",", s.History.Select(h => h.Leaked));
        var a = Play(SessionConfig.For(Difficulty.Hard, 77), LoadNet(), BotStyle.Maze, 3);
        var b = Play(SessionConfig.For(Difficulty.Hard, 77), LoadNet(), BotStyle.Maze, 3);
        // 4. Разбор мыслей ничего не меняет в игре, а другие разумы роя соблюдают те же правила.
        var brains = LoadBrains();
        if (brains.Ppo != null && brains.Dqn != null)
        {
            bool calm = true;
            foreach (var k in new[] { ModelKind.Ppo, ModelKind.Dqn, ModelKind.Lookahead })
            {
                var quiet = brains.Create(k, 5); var loud = brains.Create(k, 5);
                ((IThinker)loud).Explain = true;
                if (Sig(Run(SessionConfig.For(Difficulty.Hard, 31), LoadNet(), quiet)) != Sig(Run(SessionConfig.For(Difficulty.Hard, 31), LoadNet(), loud))) calm = false;
            }
            Check(calm, "объяснение решений не меняет партию");
        }
        bool fair = true, same2 = true;
        for (int m = 1; m < SwarmMind.Count; m++)
            for (int i = 0; i < 4; i++)
            {
                var one = Play(HardWith((MindKind)m, 60 + i), LoadNet(), BotStyle.Maze, i, x =>
                {
                    int n = x.NextPlan.Genomes.Length;
                    if (x.NextPlan.Genomes.Any(g => Math.Abs(g.W.Sum() - 1) > 1e-3 || g.Route > x.World.Map.Lanes.Length || !Balance.Unlocked(g.Kind, x.Wave))) fair = false;
                    for (int k = 1; k < Balance.Kinds; k++) if (x.NextPlan.CountKind((EnemyKind)k) > Math.Max(1, (int)(n * Balance.KindCap))) fair = false;
                    foreach (var l in x.NextPlan.Genomes.Select(g => x.World.RouteOf(g).Lane).Where(l => l >= 0).GroupBy(l => l))
                        if (l.Count() > Math.Max(2, (int)(n * Balance.LaneCap(x.World.Map.Lanes.Length)))) fair = false;
                });
                if (i == 0 && Sig(one) != Sig(Play(HardWith((MindKind)m, 60), LoadNet(), BotStyle.Maze, 0))) same2 = false;
            }
        Check(fair, "все разумы роя соблюдают бюджет, виды и пределы переходов");
        Check(same2, "партии с любым разумом роя повторяются по seed");
        Check(Sig(a) == Sig(b), "одинаковый seed даёт одинаковую партию: " + Sig(a));
    }

    static void Dataset(string file, int games)
    {
        var rows = new string[games];
        Parallel.For(0, games, i =>
        {
            var rng = new Rng(900000 + i);
            var sb = new StringBuilder();
            var c = SessionConfig.For((Difficulty)(i % 3), 100000 + i);
            c.UseDirector = false;
            c.StartGold = rng.Range(150, 700);
            c.Swarm = rng.Value() < 0.7f ? SwarmMode.Evolved : SwarmMode.Random;
            c.Generations = rng.Range(0, 9);
            Play(c, null, (BotStyle)(i % 4), i, s =>
            {
                // Одна и та же оборона проверяется при разных бюджетах волны.
                for (int k = 0; k < 2; k++)
                {
                    var plan = new WavePlan { Genomes = s.NextPlan.Genomes, Elites = s.NextPlan.Elites, Modifier = s.NextPlan.Modifier, HpMul = s.NextPlan.HpMul, SpeedMul = s.NextPlan.SpeedMul, Budget = s.NextPlan.Budget * 0.6f * (float)Math.Pow(8, rng.Value()) };
                    var run = new WaveRunner(s.World.CloneLayout(), plan, rng);
                    run.RunToEnd();
                    lock (sb) sb.Append(i).Append(',').Append(s.Wave).Append(',')
                        .Append(string.Join(",", Features.Extract(s.World, plan).Select(F))).Append(',').Append(F(run.LeakFraction)).Append('\n');
                }
            });
            rows[i] = sb.ToString();
        });
        File.WriteAllText(file, "game,wave," + string.Join(",", Features.Names) + ",leak\n" + string.Concat(rows));
    }

    /// <summary>Парный эксперимент: одна карта, один бот, одинаковый бюджет, разные рои.</summary>
    static void Compare(string file, int games)
    {
        var rows = new string[games];
        Parallel.For(0, games, i =>
        {
            var sb = new StringBuilder();
            foreach (SwarmMode mode in new[] { SwarmMode.Evolved, SwarmMode.Random, SwarmMode.Uniform })
            {
                var c = new SessionConfig { Seed = 500000 + i, Swarm = mode, UseDirector = false, Generations = 4 };
                var style = (BotStyle)(i % 4);
                var s = Play(c, null, style, i);
                foreach (var h in s.History)
                    sb.Append($"{i},{style},{mode},{h.Wave},{h.Count},{h.Leaked},{h.LivesLost},{F(h.MeanFitness)},{F(h.Caution)},{string.Join(",", h.Shares.Select(F))},{(s.Phase == Phase.Won ? 1 : 0)}\n");
            }
            rows[i] = sb.ToString();
        });
        File.WriteAllText(file, "game,style,mode,wave,count,leaked,lives,fitness,caution,health,speed,res_kinetic,res_fire,res_cold,res_electric,won\n" + string.Concat(rows));
    }

    static void BalanceRun(int games)
    {
        var net = LoadNet();
        Console.WriteLine("сеть: " + (net != null));
        foreach (Difficulty d in Enum.GetValues(typeof(Difficulty)))
            foreach (BotStyle st in Enum.GetValues(typeof(BotStyle)))
            {
                var r = new GameSession[games];
                Parallel.For(0, games, i => r[i] = Play(SessionConfig.For(d, 3000 + i), net, st, i));
                Console.WriteLine($"{d,-7}{st,-9} побед {r.Count(x => x.Phase == Phase.Won) * 100 / games,3}%  волна {r.Average(x => x.History.Count):0.0}  жизней {r.Average(x => x.Lives):0.0}  множитель {r.Average(x => x.History.Average(h => h.Multiplier)):0.00}  прорыв {r.Average(x => x.History.Average(h => h.LeakFraction)):0.00}  прогноз {r.Average(x => x.History.Average(h => h.Predicted)):0.00}");
            }
    }

    /// <summary>Одна и та же модель на картах разного размера и с разным числом переходов.</summary>
    static void Sizes(int games, Difficulty d)
    {
        var net = LoadNet();
        foreach (var kind in new[] { ModelKind.Maze, ModelKind.Lookahead })
            foreach (var size in new[] { MapSize.Small, MapSize.Medium, MapSize.Large })
            {
                var line = new StringBuilder($"{kind,-10}{size,-7}");
                for (int lanes = 2; lanes <= 5; lanes++)
                {
                    var r = new GameSession[games];
                    Parallel.For(0, games, i =>
                    {
                        var c = SessionConfig.For(d, 4000 + i);
                        c.Size = size; c.Lanes = lanes;
                        r[i] = Run(c, net, new Brains().Create(kind, i));
                    });
                    line.Append($"   {lanes}: {r.Count(x => x.Phase == Phase.Won) * 100 / games,3}% волн {r.Average(x => x.History.Count),4:0.0} прорыв {r.Average(x => x.History.Average(h => h.LeakFraction)):0.00}");
                }
                Console.WriteLine(line);
            }
    }

    /// <summary>Партия от начала до конца, играет любая модель.</summary>
    static GameSession Run(SessionConfig c, NeuralNet net, IPlayer player)
    {
        var s = new GameSession(c, net);
        s.World.RecordEvents = false;
        while (s.Phase != Phase.Won && s.Phase != Phase.Lost && s.Wave <= 100)
        {
            if (s.Phase == Phase.Evolving) { s.StepEvolution(); continue; }
            for (int k = 0; k < 40 && player.Act(s); k++) { }
            s.StartWave();
            while (s.Phase == Phase.Wave) s.StepWave(Balance.Dt);
        }
        return s;
    }

    /// <summary>Как рой приспосабливается к четырём разным оборонам за 40 поколений.</summary>
    static void Ga(string file)
    {
        var sb = new StringBuilder("layout,run,gen,fitness,caution,health,speed,res_kinetic,res_fire,res_cold,res_electric,flyer,digger,splitter,healer,lane_top\n");
        var layouts = new Dictionary<string, TowerType[]>
        {
            ["Баллисты"] = new[] { TowerType.Ballista }, ["Мортиры"] = new[] { TowerType.Mortar },
            ["Тесла"] = new[] { TowerType.Tesla }, ["Смешанная"] = new[] { TowerType.Ballista, TowerType.Mortar, TowerType.Tesla, TowerType.Frost }
        };
        foreach (var l in layouts)
            for (int run = 0; run < 20; run++)
            {
                var rng = new Rng(run + 1);
                var w = new World(GameMap.Generate(run + 40));
                for (int n = 0; n < 14; n++)
                {
                    for (int t = 0; t < 200; t++)
                    {
                        int c = w.Map.Id(rng.Range(2, w.Map.W - 2), rng.Range(0, w.Map.H));
                        if (!w.CanBuild(c)) continue;
                        w.Build(l.Value[n % l.Value.Length], c); break;
                    }
                }
                var evo = new Evolution(rng, w.Map.Lanes.Length);
                var pop = evo.RandomPopulation(30, 9);
                for (int g = 0; g <= 40; g++)
                {
                    var p = new WavePlan { Genomes = pop };
                    var sh = p.MeanShares();
                    float ca = p.MeanCaution();
                    var kinds = Enumerable.Range(1, 4).Select(k => F(p.CountKind((EnemyKind)k) / 30f)).ToArray();
                    float lane = Enumerable.Range(1, w.Map.Lanes.Length).Max(k => pop.Count(x => x.Route == k)) / 30f;
                    pop = evo.VirtualGeneration(w, pop, 1.2f, 30, 9, out float fit);
                    sb.Append($"{l.Key},{run},{g},{F(fit)},{F(ca)},{string.Join(",", sh.Select(F))},{string.Join(",", kinds)},{F(lane)}\n");
                }
            }
        File.WriteAllText(file, sb.ToString());
    }

    static void Bench()
    {
        long ea = 0, all = 0; int reps = 2000;
        for (int i = 0; i < reps; i++)
        {
            var m = GameMap.Generate(i);
            Pathfinder.AStar(m, null, 0, m.Gates[0], m.Base, out _, out int ex);
            ea += ex;
            for (int c = 0; c < m.Size; c++) if (m.Walkable(c)) all++;
        }
        Console.WriteLine($"A* раскрывает {ea / (double)reps:0.0} клеток, Дейкстра {all / (double)reps:0.0}");
        var net = LoadNet();
        if (net == null) return;
        var s = new GameSession(SessionConfig.For(Difficulty.Normal, 9), net);
        var bot = new Bot(1, BotStyle.Balanced);
        for (int k = 0; k < 7; k++)
        {
            while (s.Phase == Phase.Evolving) s.StepEvolution();
            bot.SpendGold(s); s.StartWave(); while (s.Phase == Phase.Wave) s.StepWave(Balance.Dt);
        }
        while (s.Phase == Phase.Evolving) s.StepEvolution();
        var sw = Stopwatch.StartNew();
        for (int i = 0; i < 200; i++) new WaveRunner(s.World.CloneLayout(), s.NextPlan, new Rng(i)).RunToEnd();
        double sim = sw.Elapsed.TotalMilliseconds / 200;
        sw.Restart();
        for (int i = 0; i < 5000; i++) s.Forecast();
        double nn = sw.Elapsed.TotalMilliseconds / 5000;
        Console.WriteLine($"симуляция волны {sim:0.000} мс, прогноз сети {nn:0.0000} мс, быстрее в {sim / nn:0} раз");
    }

    /// <summary>Парный эксперимент, как Compare, но вместо контрольных групп — четыре разума роя.</summary>
    static void Minds(string file, int games)
    {
        var net = LoadNet();
        var rows = new string[games];
        var won = new int[SwarmMind.Count];
        Parallel.For(0, games, i =>
        {
            var sb = new StringBuilder();
            for (int m = 0; m < SwarmMind.Count; m++)
            {
                var c = new SessionConfig { Seed = 500000 + i, Mind = (MindKind)m, UseDirector = false, Generations = 4 };
                var s = Play(c, net, (BotStyle)(i % 4), i);
                if (s.Phase == Phase.Won) System.Threading.Interlocked.Increment(ref won[m]);
                sb.Append($"{i},{(BotStyle)(i % 4)},{(MindKind)m},{s.History.Count},{s.Lives},{(s.Phase == Phase.Won ? 1 : 0)}\n");
            }
            rows[i] = sb.ToString();
        });
        for (int m = 0; m < won.Length; m++) Console.WriteLine($"{(MindKind)m,-13} боты выиграли {won[m] * 100.0 / games:0}%");
        File.WriteAllText(file, "game,style,mind,waves,lives,won\n" + string.Concat(rows));
    }

    static SessionConfig HardWith(MindKind mind, int seed) { var c = SessionConfig.For(Difficulty.Hard, seed); c.Mind = mind; return c; }

    /// <summary>Платёжная матрица: модели-игроки по строкам, разумы роя по столбцам. Сложная игра, общие карты.</summary>
    static void Matrix(string file, int maps)
    {
        var net = LoadNet();
        var brains = LoadBrains();
        var models = new[] { ModelKind.Ppo, ModelKind.Dqn, ModelKind.Evolved, ModelKind.Lookahead, ModelKind.Maze };
        var sb = new StringBuilder("mind,seed,model,waves,won,lives,points\n");
        for (int m = 0; m < SwarmMind.Count; m++)
        {
            var all = new Contestant[maps][];
            Parallel.For(0, maps, i =>
            {
                var t = new Tournament(models, 1, HardWith((MindKind)m, 8500000 + i), net, brains);
                foreach (var c in t.All) while (!c.Done) t.Step(c);
                t.NextMap();
                all[i] = t.All;
            });
            foreach (var one in all) foreach (var c in one) { var r = c.Results[0]; sb.Append($"{(MindKind)m},{r.Seed},{c.Kind},{r.Waves},{(r.Won ? 1 : 0)},{r.Lives},{r.Points}\n"); }
            Console.WriteLine($"{(MindKind)m,-13}" + string.Join("  ", models.Select((k, j) => $"{k} {all.Count(x => x[j].Wins > 0) * 100.0 / maps:0}%")));
        }
        File.WriteAllText(file, sb.ToString());
    }

    static void Typical(int games)
    {
        var net = LoadNet();
        var brains = LoadBrains();
        var sum = new double[Agent.StateSize]; long n = 0;
        Parallel.For(0, games, i =>
        {
            var local = new double[Agent.StateSize]; int k = 0;
            Env.Play(SessionConfig.For((Difficulty)(i % 3), 7000000 + i), net, Follow(brains), (x, m, a, r) => { for (int j = 0; j < x.Length; j++) local[j] += x[j]; k++; }, out _);
            lock (sum) { for (int j = 0; j < sum.Length; j++) sum[j] += local[j]; n += k; }
        });
        File.WriteAllText(Brain("typical"), string.Join(" ", sum.Select(x => F((float)(x / n)))));
        Console.WriteLine("решений: " + n);
    }

    static Env.Choice Follow(Brains b) => (x, m) => Env.Best(Array.ConvertAll(b.Dqn.Forward(x), v => (double)v), m);

    static Brains LoadBrains()
    {
        NeuralNet Load(string path) => File.Exists(path) ? NeuralNet.Parse(File.ReadAllText(path)) : null;
        return new Brains { Ppo = Load(Policy), Dqn = Load(Brain("dqn")), Evolved = Load(Brain("evolved")) };
    }

    /// <summary>Большой турнир на картах, которых не было при обучении. Тот же класс Tournament, что и в игре.</summary>
    static void Cup(string file, int maps)
    {
        var net = LoadNet();
        var brains = LoadBrains();
        var models = ((ModelKind[])Enum.GetValues(typeof(ModelKind))).Where(k => k != ModelKind.Human && brains.Has(k)).ToArray();
        var sb = new StringBuilder("difficulty,seed,size,lanes,model,waves,won,lives,points\n");
        foreach (Difficulty d in Enum.GetValues(typeof(Difficulty)))
        {
            var all = new Contestant[maps][];
            Parallel.For(0, maps, i =>
            {
                var t = new Tournament(models, 1, SessionConfig.For(d, 8000000 + i), net, brains);
                foreach (var c in t.All) while (!c.Done) t.Step(c);
                t.NextMap();
                all[i] = t.All;
            });
            foreach (var one in all)
                foreach (var c in one)
                {
                    var m = c.Session.World.Map; var r = c.Results[0];
                    sb.Append($"{d},{r.Seed},{m.Kind},{m.Lanes.Length},{c.Kind},{r.Waves},{(r.Won ? 1 : 0)},{r.Lives},{r.Points}\n");
                }
            for (int k = 0; k < models.Length; k++)
                Console.WriteLine($"{d,-7}{models[k],-10} побед {all.Count(x => x[k].Wins > 0) * 100.0 / maps,3:0}%  очков {all.Average(x => x[k].Points),5:0.0}  волн {all.Average(x => x[k].Results[0].Waves),4:0.0}  первых мест {all.Count(x => x[k].Firsts > 0)}");
        }
        File.WriteAllText(file, sb.ToString());
    }

    static void Endless(int games)
    {
        var net = LoadNet();
        var brains = LoadBrains();
        Console.WriteLine("играет " + brains.Best);
        foreach (Difficulty d in Enum.GetValues(typeof(Difficulty)))
        {
            var r = new int[games];
            var err = new List<float>();
            Parallel.For(0, games, i =>
            {
                var c = SessionConfig.For(d, 9000000 + i);
                c.Endless = true;
                var s = new GameSession(c, net);
                s.World.RecordEvents = false;
                var agent = brains.Create(brains.Best, i);
                while (s.Phase != Phase.Lost && s.Wave <= 100)
                {
                    if (s.Phase == Phase.Evolving) { s.StepEvolution(); continue; }
                    for (int k = 0; k < 40 && agent.Act(s); k++) { }
                    s.StartWave();
                    while (s.Phase == Phase.Wave) s.StepWave(Balance.Dt);
                }
                r[i] = s.Wave;
                lock (err) foreach (var h in s.History) if (h.Wave > 15) err.Add(Math.Abs(h.Predicted - h.LeakFraction));
            });
            Array.Sort(r);
            Console.WriteLine($"{d,-7} волна: медиана {r[games / 2]}, от {r[games / 10]} до {r[games * 9 / 10]}, максимум {r[games - 1]}; ошибка прогноза после 15-й волны {err.Average() * 100:0.0} п. п.");
        }
    }

    static void KindStats(string file, int games)
    {
        var net = LoadNet();
        var rows = new string[games];
        Parallel.For(0, games, i =>
        {
            var sb = new StringBuilder();
            WavePlan plan = null; WaveRunner run = null; int[] lane = null;
            void Flush()
            {
                if (run == null || !run.Finished) return;
                for (int k = 0; k < plan.Genomes.Length; k++)
                    sb.Append($"{i},{plan.Genomes[k].Kind},{lane[k]},{plan.Genomes[k].Gate},{(run.Fitness[k] >= 1 ? 1 : 0)},{F(run.Fitness[k])},{plan.Genomes.Length}\n");
            }
            Play(SessionConfig.For(Difficulty.Normal, 700000 + i), net, i % 2 == 0 ? BotStyle.Maze : BotStyle.Balanced, i, s => { run = s.Runner; Flush(); plan = s.NextPlan; lane = plan.Genomes.Select(g => s.World.RouteOf(g).Lane).ToArray(); });
            rows[i] = sb.ToString();
        });
        File.WriteAllText(file, "game,kind,lane,gate,leaked,fitness,n\n" + string.Concat(rows));
    }

    /// <summary>Все переходы, кроме одного, прикрыты башнями. Какая доля роя выберет открытый?</summary>
    static void Flank(string file)
    {
        const int runs = 120, gens = 25;
        var rows = new string[runs];
        Parallel.For(0, runs, run =>
        {
            var rng = new Rng(run + 5);
            var w = new World(GameMap.Generate(run + 300)) { RecordEvents = false };
            int open = run % w.Map.Lanes.Length;
            var types = new[] { TowerType.Ballista, TowerType.Tesla, TowerType.Frost, TowerType.Ballista, TowerType.Mortar, TowerType.Ballista };
            for (int l = 0; l < w.Map.Lanes.Length; l++)
            {
                if (l == open) continue;
                // Башен всегда двенадцать: чем больше переходов, тем меньше достаётся каждому.
                for (int k = 0; k < 12 / (w.Map.Lanes.Length - 1); k++)
                {
                    var t = types[k % types.Length];
                    // Ближайшая к переходу клетка, где можно строить и откуда не достать до открытого.
                    int best = -1; float bd = 1e9f;
                    for (int c = 0; c < w.Map.Size; c++)
                    {
                        float d = (w.Map.Center(c) - w.Map.Center(w.Map.Lanes[l].Enter)).SqrLen;
                        bool far = (w.Map.Center(c) - w.Map.Center(w.Map.Lanes[open].Enter)).Len > 3.6f && (w.Map.Center(c) - w.Map.Center(w.Map.Lanes[open].Exit)).Len > 3.6f;
                        if (far && d < bd && w.CanBuild(c)) { bd = d; best = c; }
                    }
                    if (best < 0) continue;
                    var tower = w.Build(t, best);
                    w.Upgrade(tower);
                }
            }
            var evo = new Evolution(rng, w.Map.Lanes.Length);
            var pop = evo.RandomPopulation(30, 1);
            var sb = new StringBuilder();
            for (int g = 0; g <= gens; g++)
            {
                int through = pop.Count(x => w.RouteOf(x).Cells.Contains(w.Map.Lanes[open].Enter));
                pop = evo.VirtualGeneration(w, pop, 2.2f, 30, 1, out float fit);
                sb.Append($"{run},{g},{F(through / 30f)},{F(fit)},{w.Map.Lanes.Length}\n");
            }
            rows[run] = sb.ToString();
        });
        File.WriteAllText(file, "run,gen,open_share,fitness,lanes\n" + string.Concat(rows));
    }
}
