using System;

namespace EvoSwarm.Core
{
    /// <summary>
    /// Генетический алгоритм с вещественным кодированием:
    /// турнирный отбор, арифметическое скрещивание, гауссова мутация, элитизм, иммигранты.
    /// Вид и маршрут — дискретные гены: наследуются от одного из родителей и изредка меняются.
    /// </summary>
    public sealed class Evolution : SwarmMind
    {
        public int Tournament = 3;
        public int EliteCount = 2;
        public float ImmigrantRate = 0.05f;

        public Evolution(Rng rng, int lanes) : base(rng, lanes) { }

        /// <summary>Новое поколение размера size из оценённой популяции.</summary>
        public override Genome[] Next(Genome[] pop, float[] fitness, int size, int wave)
        {
            var order = Order(fitness);

            var next = new Genome[size];
            for (int i = 0; i < size; i++)
            {
                if (i < EliteCount && i < pop.Length) { next[i] = pop[order[i]].Clone(); continue; }
                if (Rng.Value() < ImmigrantRate) { next[i] = Genome.Random(Rng, wave, Lanes); continue; }
                next[i] = Mutate(Cross(Select(pop, fitness), Select(pop, fitness)), wave);
            }
            Diversify(next, wave);
            return next;
        }

        private Genome Select(Genome[] pop, float[] fitness)
        {
            int best = Rng.Range(0, pop.Length);
            for (int k = 1; k < Tournament; k++)
            {
                int c = Rng.Range(0, pop.Length);
                if (fitness[c] > fitness[best]) best = c;
            }
            return pop[best];
        }

        /// <summary>Выпуклая комбинация родителей: ребёнок снова лежит на симплексе.</summary>
        private Genome Cross(Genome a, Genome b)
        {
            float t = Rng.Value();
            var g = new Genome
            {
                Caution = a.Caution + (b.Caution - a.Caution) * Rng.Value(),
                Kind = Rng.Value() < 0.5f ? a.Kind : b.Kind,
                Route = Rng.Value() < 0.5f ? a.Route : b.Route,
                Gate = Rng.Value() < 0.5f ? a.Gate : b.Gate
            };
            for (int i = 0; i < Genome.Shares; i++) g.W[i] = a.W[i] + (b.W[i] - a.W[i]) * t;
            return g;
        }
    }
}
