using System;

namespace EvoSwarm.Core
{
    /// <summary>План волны: кто идёт и с каким бюджетом.</summary>
    public sealed class WavePlan
    {
        public Genome[] Genomes;
        public float Budget;
        /// <summary>Сколько последних врагов — вожаки: в 7 раз живучее, но медленнее.</summary>
        public int Elites;
        public bool HasElite => Elites > 0;
        public WaveModifier Modifier;
        public float HpMul = 1f, SpeedMul = 1f, BountyMul = 1f;

        public bool IsElite(int i) => i >= Genomes.Length - Elites;

        public float Hp(int i) => Genomes[i].MaxHp(Budget) * HpMul * (IsElite(i) ? 7f : 1f);
        public float Speed(int i) => Genomes[i].MoveSpeed() * SpeedMul * (IsElite(i) ? 0.75f : 1f);

        public float[] MeanShares()
        {
            var m = new float[Genome.Shares];
            foreach (var g in Genomes)
                for (int i = 0; i < m.Length; i++) m[i] += g.W[i] / Genomes.Length;
            return m;
        }

        public int CountKind(EnemyKind k)
        {
            int n = 0;
            foreach (var g in Genomes) if (g.Kind == k) n++;
            return n;
        }

        public float MeanCaution()
        {
            float s = 0;
            foreach (var g in Genomes) s += g.Caution;
            return s / Genomes.Length;
        }
    }

    /// <summary>Проводит одну волну: выпускает врагов по очереди и считает приспособленность.</summary>
    public sealed class WaveRunner
    {
        /// <summary>Предел для мысленных боёв. В настоящей игре волна идёт до последнего врага.</summary>
        private const float VirtualLimit = 240f;
        private readonly bool _limited;

        public readonly World World;
        public readonly WavePlan Plan;
        public readonly float[] Fitness;
        public int Spawned { get; private set; }
        public int Killed { get; private set; }
        public int Leaked { get; private set; }
        public int LivesLost { get; private set; }
        public float Time { get; private set; }
        public bool Finished { get; private set; }
        public float LeakFraction => (float)Leaked / Plan.Genomes.Length;

        private readonly int[] _order;
        private float _next;

        public WaveRunner(World world, WavePlan plan, Rng rng, bool limited = true)
        {
            _limited = limited;
            World = world; Plan = plan;
            int n = plan.Genomes.Length;
            Fitness = new float[n];
            _order = new int[n];
            for (int i = 0; i < n; i++) _order[i] = i;
            if (plan.HasElite)
            {
                int common = n - plan.Elites;
                var head = new int[common];
                Array.Copy(_order, head, common);
                rng.Shuffle(head);
                Array.Copy(head, _order, common); // вожаки всегда последние
            }
            else rng.Shuffle(_order);
        }

        public void Step(float dt)
        {
            if (Finished) return;
            Time += dt;
            _next -= dt;
            if (Spawned < _order.Length && _next <= 0)
            {
                int i = _order[Spawned++];
                World.Spawn(Plan.Genomes[i], Plan.Hp(i), Plan.Speed(i), Plan.IsElite(i), i);
                // Большие волны выходят плотнее, чтобы не растягиваться на минуты.
                _next += Balance.SpawnInterval * Math.Min(1f, 27f / _order.Length);
            }

            World.Step(dt);
            foreach (var e in World.Gone)
            {
                if (e.Leaked) LivesLost += e.Elite ? Balance.EliteLives : 1;
                if (e.Family.Alive > 0 || e.Family.Counted) continue; // ещё живы потомки делящегося
                e.Family.Counted = true;
                if (e.Family.Leaked) Leaked++; else Killed++;
                Score(e);
            }
            if (Spawned == _order.Length && World.Enemies.Count == 0) Finished = true;
            else if (_limited && Time > VirtualLimit)
            {
                foreach (var e in World.Enemies) { e.Family.Progress = Math.Max(e.Family.Progress, e.Progress); Score(e); }
                Finished = true;
            }
        }

        /// <summary>
        /// Приспособленность: пройденная доля пути (0…1) плюс единица за прорыв к базе.
        /// Доля пути даёт плавный сигнал даже тогда, когда не прошёл никто.
        /// Лекарю засчитывается и вылеченное, иначе отбор не видел бы его пользы.
        /// </summary>
        private void Score(Enemy e)
        {
            var f = e.Family;
            Fitness[e.GenomeIndex] = f.Progress + (f.Leaked ? 1f : 0f) + Math.Min(0.5f, 0.25f * f.Healed);
        }

        public void RunToEnd() { while (!Finished) Step(Balance.Dt); }
    }
}
