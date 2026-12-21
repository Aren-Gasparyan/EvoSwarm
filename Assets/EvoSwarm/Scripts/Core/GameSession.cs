using System;
using System.Collections.Generic;

namespace EvoSwarm.Core
{
    public enum Difficulty { Easy = 0, Normal = 1, Hard = 2 }
    public enum Phase { Evolving, Build, Wave, Won, Lost }
    /// <summary>Откуда берутся враги. Random и Uniform нужны как контрольные группы эксперимента.</summary>
    public enum SwarmMode { Evolved, Random, Uniform }

    public sealed class SessionConfig
    {
        public int Seed = 1;
        public Difficulty Difficulty = Difficulty.Normal;
        /// <summary>Каким алгоритмом учится рой.</summary>
        public MindKind Mind = MindKind.Evolution;
        public SwarmMode Swarm = SwarmMode.Evolved;
        public bool UseDirector = true;
        /// <summary>Размер карты и число переходов; Any и 0 — выбирает номер карты.</summary>
        public MapSize Size;
        public int Lanes;
        /// <summary>Волны не кончаются, с шестой встречаются особые.</summary>
        public bool Endless;
        public int StartGold = 360;
        public int Generations = 4;
        public float TargetLeak = 0.20f;
        /// <summary>Границы, в которых режиссёр может менять бюджет волны.</summary>
        public float MinMultiplier = 0.80f, MaxMultiplier = 2.50f;

        /// <summary>Те же правила на карте с другим номером.</summary>
        public SessionConfig ForSeed(int seed) { var c = (SessionConfig)MemberwiseClone(); c.Seed = seed; return c; }

        public static SessionConfig For(Difficulty d, int seed)
        {
            var c = new SessionConfig { Seed = seed, Difficulty = d };
            if (d == Difficulty.Easy) { c.StartGold = 480; c.Generations = 2; c.TargetLeak = 0.10f; c.MinMultiplier = 0.65f; c.MaxMultiplier = 1.5f; }
            if (d == Difficulty.Hard) { c.StartGold = 300; c.Generations = 8; c.TargetLeak = 0.28f; c.MinMultiplier = 0.95f; c.MaxMultiplier = 3.0f; }
            return c;
        }
    }

    /// <summary>Итог волны — строка статистики для графиков и CSV.</summary>
    public sealed class WaveRecord
    {
        public int Wave, Count, Leaked, LivesLost, Gold;
        public float Budget, Multiplier, Predicted, MeanFitness, Caution;
        public float[] Shares;
        public WaveModifier Modifier;
        public int[] Kinds;
        public float LeakFraction => (float)Leaked / Count;
    }

    /// <summary>Правила партии: золото, жизни, волны, эволюция между ними.</summary>
    public sealed class GameSession
    {
        public readonly SessionConfig Config;
        public readonly World World;
        public readonly Rng Rng;
        public readonly SwarmMind Mind;
        public readonly NeuralNet Net;
        public readonly List<WaveRecord> History = new List<WaveRecord>();

        public int Gold { get; private set; }
        public int Lives { get; private set; } = Balance.StartLives;
        public int Wave { get; private set; } = 1;
        public int Score { get; private set; }
        public bool Endless { get; private set; }
        public Phase Phase { get; private set; } = Phase.Evolving;
        public int MaxLevel => Endless ? Balance.EndlessMaxLevel : Balance.MaxLevel;
        public WaveModifier Modifier { get; private set; }
        public WavePlan NextPlan { get; private set; }
        public WaveRunner Runner { get; private set; }
        public float Multiplier { get; private set; } = 1f;
        public int GenerationsDone { get; private set; }

        private Genome[] _pop;
        private float _predictedAtStart;
        private int _paidKills, _paidLives;

        public GameSession(SessionConfig config, NeuralNet net)
        {
            Config = config; Net = net;
            Endless = config.Endless;
            Rng = new Rng(config.Seed * 7919 + 13);
            World = new World(GameMap.Generate(config.Seed, config.Size, config.Lanes));
            Mind = SwarmMind.Create(config.Mind, Rng, World.Map.Lanes.Length, net);
            Gold = (int)(config.StartGold * Balance.SizeGold(World.Map.Kind));
            _pop = Mind.RandomPopulation(Balance.WaveCount(1), 1);
            // Перед первой волной обороны ещё нет, эволюционировать не против чего.
            FinishEvolution();
        }

        // ----- Действия игрока -----

        public bool CanAct => Phase == Phase.Build || Phase == Phase.Wave;

        public Tower TryBuild(TowerType type, int cell)
        {
            if (!CanAct || Gold < Balance.Cost(type) || !World.CanBuild(cell)) return null;
            Gold -= Balance.Cost(type);
            var t = World.Build(type, cell);
            SpreadLanes(); // стена могла увести весь рой на один переход
            return t;
        }

        private void SpreadLanes()
        {
            if (Phase == Phase.Build && Config.Swarm != SwarmMode.Uniform) Mind.SpreadLanes(World, NextPlan.Genomes);
        }

        public bool TryUpgrade(Tower t)
        {
            if (!CanAct || t.Type == TowerType.Wall || t.Level >= MaxLevel) return false;
            int cost = Balance.UpgradeCost(t.Type, t.Level);
            if (Gold < cost) return false;
            Gold -= cost;
            World.Upgrade(t);
            SpreadLanes();
            return true;
        }

        public bool Sell(Tower t)
        {
            if (!CanAct) return false;
            Gold += Balance.SellValue(t.Type, t.Level);
            World.Remove(t);
            SpreadLanes();
            return true;
        }

        public void StartWave()
        {
            if (Phase != Phase.Build) return;
            _predictedAtStart = Forecast();
            Runner = new WaveRunner(World, NextPlan, Rng, false);
            _paidKills = _paidLives = 0;
            Phase = Phase.Wave;
        }

        public void ContinueEndless()
        {
            if (Phase != Phase.Won) return;
            Endless = true;
            BeginEvolution();
        }

        // ----- Ход игры -----

        public void StepWave(float dt)
        {
            if (Phase != Phase.Wave) return;
            Runner.Step(dt);
            int kills = Runner.Killed - _paidKills;
            if (kills > 0)
            {
                Gold += (int)(kills * Balance.Bounty(Wave) * NextPlan.BountyMul);
                Score += kills * 10 * Wave;
                _paidKills = Runner.Killed;
            }
            int lost = Runner.LivesLost - _paidLives;
            if (lost > 0)
            {
                Lives = Math.Max(0, Lives - lost);
                _paidLives = Runner.LivesLost;
            }
            if (Lives <= 0) { Record(); Phase = Phase.Lost; return; }
            if (Runner.Finished) EndWave();
        }

        private void Record()
        {
            float mean = 0;
            foreach (float f in Runner.Fitness) mean += f / Runner.Fitness.Length;
            History.Add(new WaveRecord
            {
                Wave = Wave, Count = NextPlan.Genomes.Length, Leaked = Runner.Leaked, LivesLost = Runner.LivesLost,
                Gold = Gold, Budget = NextPlan.Budget, Multiplier = Multiplier, Predicted = _predictedAtStart,
                MeanFitness = mean, Shares = NextPlan.MeanShares(), Caution = NextPlan.MeanCaution(), Modifier = NextPlan.Modifier,
                Kinds = new[] { NextPlan.CountKind(EnemyKind.Crawler), NextPlan.CountKind(EnemyKind.Flyer), NextPlan.CountKind(EnemyKind.Digger), NextPlan.CountKind(EnemyKind.Splitter), NextPlan.CountKind(EnemyKind.Healer) }
            });
        }

        private void EndWave()
        {
            Record();
            Gold += (int)(Balance.WaveReward(Wave) * Balance.SizeGold(World.Map.Kind));
            Score += 100 * Wave + (Runner.Leaked == 0 ? 50 * Wave : 0);
            World.Projectiles.Clear();
            Wave++;
            if (Wave > Balance.WavesToWin && !Endless) { Phase = Phase.Won; return; }
            BeginEvolution();
        }

        // ----- Эволюция между волнами -----

        /// <summary>Каждая третья волна бесконечного режима, начиная с шестой, особая.</summary>
        private WaveModifier PickModifier()
        {
            if (!Endless || Wave < 6 || Wave % 3 != 0) return WaveModifier.None;
            // Отдельный генератор: особые волны не сдвигают случайность основной партии.
            return (WaveModifier)new Rng(Config.Seed * 131 + Wave).Range(1, 5);
        }

        private int WaveSize()
        {
            Balance.Modifier(Modifier, out _, out _, out float count, out _);
            return Math.Min(70, (int)(Balance.WaveCount(Wave) * count));
        }

        private void BeginEvolution()
        {
            Modifier = PickModifier();
            int size = WaveSize();
            GenerationsDone = 0;
            if (Config.Swarm == SwarmMode.Evolved)
                _pop = Mind.Next(NextPlan.Genomes, Runner.Fitness, size, Wave); // урок настоящего боя
            else if (Config.Swarm == SwarmMode.Random)
                _pop = Mind.RandomPopulation(size, Wave);
            else
            {
                _pop = new Genome[size];
                for (int i = 0; i < size; i++) { _pop[i] = new Genome { Caution = 0 }; _pop[i].Normalize(); }
            }
            Phase = Phase.Evolving;
        }

        /// <summary>Одно поколение за вызов, чтобы игра не замирала. Вызывать, пока фаза Evolving.</summary>
        public void StepEvolution()
        {
            if (Phase != Phase.Evolving) return;
            if (Config.Swarm == SwarmMode.Evolved && GenerationsDone < Math.Min(Config.Generations, Wave - 1))
            {
                _pop = Mind.VirtualGeneration(World, _pop, Balance.WaveBudget(Wave), WaveSize(), Wave, out _);
                GenerationsDone++;
                return;
            }
            FinishEvolution();
        }

        private void FinishEvolution()
        {
            // Вожаком может быть не всякий: летающий или делящийся великан сделал бы волну непроходимой.
            for (int i = _pop.Length - Balance.EliteCount(Wave); i < _pop.Length; i++)
                if (_pop[i].Kind == EnemyKind.Flyer || _pop[i].Kind == EnemyKind.Splitter) _pop[i].Kind = EnemyKind.Crawler;
            if (Config.Swarm != SwarmMode.Uniform) Mind.SpreadLanes(World, _pop);
            NextPlan = new WavePlan { Genomes = _pop, Elites = Balance.EliteCount(Wave), Modifier = Modifier };
            Balance.Modifier(Modifier, out NextPlan.HpMul, out NextPlan.SpeedMul, out _, out NextPlan.BountyMul);
            Multiplier = Config.UseDirector && Net != null && Wave > 1 ? ChooseMultiplier() : 1f;
            NextPlan.Budget = Balance.WaveBudget(Wave) * Multiplier;
            Phase = Phase.Build;
        }

        /// <summary>
        /// Режиссёр сложности: перебирает множители бюджета и берёт тот,
        /// при котором предсказанная сетью доля прорвавшихся ближе всего к цели.
        /// </summary>
        private float ChooseMultiplier()
        {
            float best = 1f, bestErr = float.PositiveInfinity;
            for (float m = Config.MinMultiplier; m <= Config.MaxMultiplier + 0.001f; m += 0.05f)
            {
                NextPlan.Budget = Balance.WaveBudget(Wave) * m;
                float err = Math.Abs(Net.Predict(Features.Extract(World, NextPlan)) - Config.TargetLeak);
                if (err < bestErr - 1e-4f) { bestErr = err; best = m; }
            }
            return best;
        }

        /// <summary>Прогноз нейросети: какая доля следующей волны прорвётся при текущей обороне.</summary>
        public float Forecast() =>
            Net == null ? -1f : Net.Predict(Features.Extract(World, NextPlan));
    }
}
