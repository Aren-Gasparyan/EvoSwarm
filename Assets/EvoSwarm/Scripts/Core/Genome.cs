using System;

namespace EvoSwarm.Core
{
    /// <summary>
    /// Геном врага. Первые шесть генов — доли общего бюджета (неотрицательны, сумма = 1),
    /// то есть точка на стандартном симплексе. Стать лучше сразу во всём нельзя:
    /// усиливая один признак, враг теряет в других. Остальные гены: осторожность λ ∈ [0, 1],
    /// вид врага, портал и маршрут (0 — кратчайший путь, k — обязательно через переход k).
    /// </summary>
    public sealed class Genome
    {
        public const int Shares = 6;
        public const int Health = 0, Speed = 1, ResKinetic = 2, ResFire = 3, ResCold = 4, ResElectric = 5;

        public readonly float[] W = new float[Shares];
        public float Caution;
        public EnemyKind Kind;
        public int Route, Gate;

        public Genome Clone()
        {
            var g = new Genome { Caution = Caution, Kind = Kind, Route = Route, Gate = Gate };
            Array.Copy(W, g.W, Shares);
            return g;
        }

        /// <summary>Случайный геном: распределение Дирихле(1,…,1), равномерное на симплексе.</summary>
        public static Genome Random(Rng rng, int wave, int lanes)
        {
            var g = new Genome { Caution = rng.Value(), Route = rng.Range(0, lanes + 1), Gate = rng.Range(0, GameMap.GateCount), Kind = RandomKind(rng, wave) };
            for (int i = 0; i < Shares; i++) g.W[i] = -(float)Math.Log(1.0 - rng.Value());
            g.Normalize();
            return g;
        }

        /// <summary>Половина врагов обычные, остальные — любые из уже появившихся видов.</summary>
        public static EnemyKind RandomKind(Rng rng, int wave)
        {
            if (rng.Value() < 0.5f) return EnemyKind.Crawler;
            var k = (EnemyKind)rng.Range(0, Balance.Kinds);
            return Balance.Unlocked(k, wave) ? k : EnemyKind.Crawler;
        }

        /// <summary>Возвращает гены на симплекс после мутации.</summary>
        public void Normalize()
        {
            float s = 0;
            for (int i = 0; i < Shares; i++) { if (W[i] < 0) W[i] = 0; s += W[i]; }
            if (s < 1e-6f) { for (int i = 0; i < Shares; i++) W[i] = 1f / Shares; }
            else for (int i = 0; i < Shares; i++) W[i] /= s;
            Caution = Caution < 0 ? 0 : Caution > 1 ? 1 : Caution;
        }

        // ----- Фенотип: во что гены превращаются в бою -----
        public float MaxHp(float budget) => budget * 22f * (0.5f + 3f * W[Health]) * Balance.HpOf(Kind);
        public float MoveSpeed() => 0.9f * (0.6f + 2.4f * W[Speed]) * Balance.SpeedOf(Kind);
        /// <summary>Доля урона, которую враг поглощает; насыщается, неуязвимых не бывает.</summary>
        public float Resist(int type) => 0.8f * (1f - (float)Math.Exp(-3.5 * W[ResKinetic + type]));
    }
}
