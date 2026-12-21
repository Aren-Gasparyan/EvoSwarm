using System;

namespace EvoSwarm.Core
{
    /// <summary>Игрок-программа. За один ход строит или улучшает что-то одно; false — пора начинать волну.</summary>
    public interface IPlayer { bool Act(GameSession s); }

    /// <summary>Участники турнира. Первые три учились играть сами, четвёртый считает на ходу, остальные — для сравнения. Human — человек за компьютером.</summary>
    public enum ModelKind { Ppo = 0, Dqn = 1, Evolved = 2, Lookahead = 3, Maze = 4, Balanced = 5, Novice = 6, Human = 7 }

    /// <summary>Обученные сети участников.</summary>
    public sealed class Brains
    {
        public NeuralNet Ppo, Dqn, Evolved;

        public const int Count = 7;

        /// <summary>Кто играет по кнопке «ИИ за меня»: модель с наибольшей долей побед, а без её файла — кто есть.</summary>
        public ModelKind Best => Dqn != null ? ModelKind.Dqn : Ppo != null ? ModelKind.Ppo : ModelKind.Lookahead;

        public bool Has(ModelKind k) => k == ModelKind.Ppo ? Ppo != null : k == ModelKind.Dqn ? Dqn != null : k != ModelKind.Evolved || Evolved != null;

        public IPlayer Create(ModelKind k, int seed)
        {
            switch (k)
            {
                // PPO выдаёт вероятности действий, поэтому выбирает случайно; DQN и нейроэволюция берут лучшее.
                case ModelKind.Ppo: return new Agent(Ppo, new Rng(seed), false, ThoughtUnit.Probability);
                case ModelKind.Dqn: return new Agent(Dqn, new Rng(seed), true, ThoughtUnit.Reward);
                case ModelKind.Evolved: return new Agent(Evolved, new Rng(seed), true, ThoughtUnit.Score);
                case ModelKind.Lookahead: return new Lookahead();
                case ModelKind.Maze: return new Bot(seed, BotStyle.Maze);
                case ModelKind.Balanced: return new Bot(seed, BotStyle.Balanced);
                default: return new Novice(seed);
            }
        }
    }

    /// <summary>
    /// Расчётчик. Ничему не учился: мысленно пробует каждое действие на копии обороны,
    /// спрашивает сеть-предсказатель, насколько снизится прорыв, и берёт лучшее на единицу золота.
    /// </summary>
    public sealed class Lookahead : IThinker
    {
        public bool Explain { get; set; }
        public Thought Last { get; private set; }

        public bool Act(GameSession s)
        {
            if (s.Net == null) return false;
            var t = Think(s);
            if (Explain) Last = t;
            if (t.Chosen == Agent.StartWave) return false;
            int cell = t.Cell[t.Chosen];
            return t.Chosen >= 5 ? s.TryUpgrade(s.World.TowerAt(cell)) : s.TryBuild((TowerType)t.Chosen, cell) != null;
        }

        public Thought Think(GameSession s)
        {
            var t = new Thought { Unit = ThoughtUnit.Relief, Chosen = Agent.StartWave };
            Array.Copy(Agent.Mask(s), t.Allowed, Agent.Actions);
            t.Locate(s, new Planner(s));
            var f = Features.Extract(s.World, s.NextPlan);
            float now = s.Net.Forward(f)[0];
            t.Before = t.After[Agent.StartWave] = NeuralNet.Sigmoid(now);
            for (int a = 0; a < Agent.StartWave; a++)
            {
                t.After[a] = -1;
                if (!t.Allowed[a]) continue;
                var w = s.World.CloneLayout();
                int cost;
                if (a >= 5)
                {
                    var tower = w.TowerAt(t.Cell[a]);
                    cost = Balance.UpgradeCost(tower.Type, tower.Level);
                    w.Upgrade(tower);
                }
                else
                {
                    cost = Balance.Cost((TowerType)a);
                    w.Build((TowerType)a, t.Cell[a]);
                }
                // Логит, а не вероятность: у вероятности возле нуля разницы уже не видно.
                float after = s.Net.Forward(Features.Extract(w, s.NextPlan))[0];
                t.After[a] = NeuralNet.Sigmoid(after);
                t.Score[a] = 100 * (now - after) / cost;
                if (t.Score[a] > t.Score[t.Chosen]) t.Chosen = a;
            }
            return t;
        }
    }

    /// <summary>Новичок: каждый раз случайное доступное действие. Нижняя точка отсчёта.</summary>
    public sealed class Novice : IPlayer
    {
        private readonly Rng _rng;
        public Novice(int seed) { _rng = new Rng(seed * 31 + 5); }

        public bool Act(GameSession s)
        {
            var mask = Agent.Mask(s);
            var options = new int[Agent.Actions];
            int n = 0;
            for (int i = 0; i < mask.Length; i++) if (mask[i]) options[n++] = i;
            return Agent.Apply(s, options[_rng.Range(0, n)]);
        }
    }
}
