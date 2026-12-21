using System;
using System.Collections.Generic;

namespace EvoSwarm.Core
{
    /// <summary>Итог одной карты для одного участника.</summary>
    public sealed class MatchResult
    {
        public int Seed, Waves, Lives, Points, Towers;
        public bool Won;
        /// <summary>Сколько жизней оставалось после каждой волны.</summary>
        public int[] LivesByWave;
    }

    public sealed class Contestant
    {
        public ModelKind Kind;
        public GameSession Session;
        /// <summary>Кто принимает решения. У человека пусто: за него действует интерфейс.</summary>
        public IPlayer Player;
        public readonly List<MatchResult> Results = new List<MatchResult>();
        public int Points, Wins, Firsts;
        internal int Moves;
        internal bool Ready;

        public bool IsHuman => Kind == ModelKind.Human;
        public bool Done => Session.Phase == Phase.Won || Session.Phase == Phase.Lost;
        public int WavesPassed => Session.History.Count - (Session.Phase == Phase.Lost ? 1 : 0);
        /// <summary>Очки за карту: пройденные волны плюс жизни, оставшиеся после победы.</summary>
        public int MapPoints => WavesPassed + (Session.Phase == Phase.Won ? Session.Lives : 0);

        internal int[] LivesByWave()
        {
            var v = new int[Session.History.Count];
            int lives = Balance.StartLives;
            for (int i = 0; i < v.Length; i++) v[i] = lives = Math.Max(0, lives - Session.History[i].LivesLost);
            return v;
        }
    }

    /// <summary>
    /// Соревнование на одинаковых картах. У всех одни и те же поле, золото и первая волна,
    /// дальше рой учится у каждого своим путём, потому что оборона у всех разная.
    /// Один из участников может быть человеком: его партию ведёт игра, а не турнир.
    /// Класс не знает о графике, поэтому один и тот же турнир идёт и в игре, и в симуляторе.
    /// </summary>
    public sealed class Tournament
    {
        private const int MaxMoves = 40;

        public readonly Contestant[] All;
        public readonly int Maps;
        /// <summary>Правила, общие для всех карт; Seed — номер первой карты.</summary>
        public readonly SessionConfig Rules;
        /// <summary>Номер текущей карты, с нуля.</summary>
        public int Map { get; private set; }
        public int Seed => Rules.Seed + Map;
        public bool Finished { get; private set; }
        /// <summary>Волны с большим номером модели пока не начинают: ждут человека.</summary>
        public int WaveLimit = int.MaxValue;

        private readonly NeuralNet _net;
        private readonly Brains _brains;

        public Tournament(IList<ModelKind> models, int maps, SessionConfig rules, NeuralNet net, Brains brains)
        {
            Maps = maps; Rules = rules;
            _net = net; _brains = brains;
            All = new Contestant[models.Count];
            for (int i = 0; i < All.Length; i++) All[i] = new Contestant { Kind = models[i] };
            Begin();
        }

        public Contestant Human { get { foreach (var c in All) if (c.IsHuman) return c; return null; } }

        private void Begin()
        {
            foreach (var c in All)
            {
                c.Session = new GameSession(Rules.ForSeed(Seed), _net);
                c.Session.World.RecordEvents = c.IsHuman;
                c.Player = c.IsHuman ? null : _brains.Create(c.Kind, Seed * 7 + 1);
                c.Moves = 0; c.Ready = false;
            }
        }

        /// <summary>Наименьший шаг участника: одно поколение роя, одно строительство или один такт боя.</summary>
        public void Step(Contestant c)
        {
            var s = c.Session;
            if (c.IsHuman) return;
            switch (s.Phase)
            {
                case Phase.Evolving: s.StepEvolution(); break;
                case Phase.Build:
                    if (!c.Ready && c.Moves++ < MaxMoves && c.Player.Act(s)) break;
                    c.Ready = true;
                    if (s.Wave > WaveLimit) break;
                    c.Moves = 0; c.Ready = false;
                    s.StartWave();
                    break;
                case Phase.Wave: s.StepWave(Balance.Dt); break;
            }
        }

        /// <summary>Участник всё построил и ждёт, пока волну начнёт человек.</summary>
        public bool Waiting(Contestant c) => c.Ready && c.Session.Phase == Phase.Build && c.Session.Wave > WaveLimit;

        public bool MapDone
        {
            get { foreach (var c in All) if (!c.Done) return false; return true; }
        }

        /// <summary>Записывает итоги карты и начинает следующую. Вызывать, когда закончили все.</summary>
        public void NextMap()
        {
            if (Finished) return;
            int top = 0;
            foreach (var c in All) top = Math.Max(top, c.MapPoints);
            foreach (var c in All)
            {
                bool won = c.Session.Phase == Phase.Won;
                c.Results.Add(new MatchResult { Seed = Seed, Waves = c.WavesPassed, Lives = c.Session.Lives, Points = c.MapPoints, Won = won, Towers = c.Session.World.Towers.Count, LivesByWave = c.LivesByWave() });
                c.Points += c.MapPoints;
                if (won) c.Wins++;
                if (c.MapPoints == top) c.Firsts++;
            }
            if (Map + 1 >= Maps) { Finished = true; return; }
            Map++;
            Begin();
        }

        /// <summary>Участники по местам: очки за прошлые карты плюс то, что набрано на текущей.</summary>
        public List<Contestant> Standings()
        {
            var list = new List<Contestant>(All);
            int Total(Contestant c) => c.Points + (Finished ? 0 : c.MapPoints);
            list.Sort((a, b) =>
            {
                int k = Total(b).CompareTo(Total(a));
                if (k == 0) k = b.Session.Lives.CompareTo(a.Session.Lives);
                return k != 0 ? k : Array.IndexOf(All, a).CompareTo(Array.IndexOf(All, b));
            });
            return list;
        }
    }
}
