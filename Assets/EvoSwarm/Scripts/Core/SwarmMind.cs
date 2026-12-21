using System;

namespace EvoSwarm.Core
{
    /// <summary>Алгоритм, по которому рой учится между волнами.</summary>
    public enum MindKind { Evolution = 0, Statistician = 1, Scout = 2, Strategist = 3 }

    /// <summary>
    /// Разум роя. Получает результаты боя и решает, какой будет следующая волна.
    /// Бюджет здоровья, ограничения разнообразия и число мысленных боёв у всех разумов одинаковы,
    /// отличается только способ поиска.
    /// </summary>
    public abstract class SwarmMind
    {
        public const int Count = 4;

        public float MutationRate = 0.35f;
        public float MutationSigma = 0.10f;
        public float KindMutation = 0.06f;
        public float RouteMutation = 0.10f;

        protected readonly Rng Rng;
        protected readonly int Lanes;

        /// <param name="lanes">Сколько на карте переходов: столько значений у гена маршрута.</param>
        protected SwarmMind(Rng rng, int lanes) { Rng = rng; Lanes = lanes; }

        public static SwarmMind Create(MindKind kind, Rng rng, int lanes, NeuralNet net)
        {
            switch (kind)
            {
                case MindKind.Statistician: return new Statistician(rng, lanes);
                case MindKind.Scout: return new Scout(rng, lanes);
                case MindKind.Strategist: return new Strategist(rng, lanes, net);
                default: return new Evolution(rng, lanes);
            }
        }

        /// <summary>Новая волна размера size по итогам боя: fitness[i] — насколько далеко прошёл враг i.</summary>
        public abstract Genome[] Next(Genome[] pop, float[] fitness, int size, int wave);

        /// <summary>Номера врагов от самого удачного к самому неудачному.</summary>
        protected static int[] Order(float[] fitness)
        {
            var order = new int[fitness.Length];
            for (int i = 0; i < order.Length; i++) order[i] = i;
            Array.Sort(order, (a, b) => { int c = fitness[b].CompareTo(fitness[a]); return c != 0 ? c : a.CompareTo(b); });
            return order;
        }

        public Genome[] RandomPopulation(int n, int wave)
        {
            var p = new Genome[n];
            for (int i = 0; i < n; i++) p[i] = Genome.Random(Rng, wave, Lanes);
            Diversify(p, wave);
            return p;
        }

        protected Genome Mutate(Genome g, int wave)
        {
            if (Rng.Value() < KindMutation) g.Kind = Genome.RandomKind(Rng, wave);
            if (Rng.Value() < RouteMutation) g.Route = Rng.Range(0, Lanes + 1);
            if (Rng.Value() < RouteMutation) g.Gate = Rng.Range(0, GameMap.GateCount);
            for (int i = 0; i < Genome.Shares; i++)
                if (Rng.Value() < MutationRate) g.W[i] += MutationSigma * Rng.Gauss();
            if (Rng.Value() < MutationRate) g.Caution += 0.2f * Rng.Gauss();
            g.Normalize();
            return g;
        }

        /// <summary>
        /// Ограничения разнообразия: ни один особый вид не занимает больше 30% волны.
        /// Каждому открытому виду гарантирована десятая часть волны.
        /// </summary>
        protected void Diversify(Genome[] pop, int wave)
        {
            for (int k = 1; k < Balance.Kinds; k++)
            {
                var kind = (EnemyKind)k;
                int have = 0, cap = Math.Max(1, (int)(pop.Length * Balance.KindCap));
                foreach (var g in pop) if (g.Kind == kind && ++have > cap) { g.Kind = EnemyKind.Crawler; have--; }
                if (!Balance.Unlocked(kind, wave)) continue;
                int floor = Math.Max(1, (int)Math.Round(pop.Length * Balance.KindFloor));
                for (int i = pop.Length - 1; i >= 0 && have < floor; i--)
                    if (pop[i].Kind == EnemyKind.Crawler) { pop[i].Kind = kind; have++; }
            }
            // Через каждый портал выходит хотя бы четверть волны.
            for (int gate = 0; gate < GameMap.GateCount; gate++)
            {
                int have = 0;
                foreach (var g in pop) if (g.Gate == gate) have++;
                for (int i = 0; i < pop.Length && have < pop.Length / 4; i++)
                    if (pop[i].Gate != gate) { pop[i].Gate = gate; have++; }
            }
        }

        /// <summary>
        /// Перед выходом волны: доля одного перехода ограничена (см. LaneCap), остальных разводим по другим.
        /// Считаем настоящие пути, а не гены: кратчайший путь тоже ведёт через какой-то переход.
        /// </summary>
        public void SpreadLanes(World w, Genome[] pop)
        {
            int cap = Math.Max(2, (int)(pop.Length * Balance.LaneCap(Lanes)));
            var used = new int[Lanes];
            foreach (var g in pop)
            {
                int l = w.RouteOf(g).Lane;
                if (l < 0 || ++used[l] <= cap) continue;
                used[l]--;
                int other = (l + 1 + Rng.Range(0, Lanes - 1)) % Lanes;
                while (used[other] >= cap) other = (other + 1) % Lanes; // мест всегда хватает: сумма пределов больше волны
                g.Route = other + 1;
                used[other]++;
            }
        }

        /// <summary>
        /// Одно «мысленное» поколение: популяция штурмует копию обороны игрока,
        /// получает оценки и даёт потомство.
        /// </summary>
        public virtual Genome[] VirtualGeneration(World layout, Genome[] pop, float budget, int size, int wave, out float meanFitness)
        {
            var run = new WaveRunner(layout.CloneLayout(), new WavePlan { Genomes = pop, Budget = budget }, Rng);
            run.RunToEnd();
            meanFitness = 0;
            foreach (float f in run.Fitness) meanFitness += f / pop.Length;
            return Next(pop, run.Fitness, size, wave);
        }
    }
}
