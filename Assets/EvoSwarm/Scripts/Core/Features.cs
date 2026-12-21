using System;

namespace EvoSwarm.Core
{
    /// <summary>Описание пары «оборона + волна» числами — вход нейросети.</summary>
    public static class Features
    {
        public const int Count = 23;
        public static readonly string[] Names =
        {
            "exp_kinetic", "exp_fire", "exp_cold", "exp_electric", "slow_cover", "path_len",
            "count", "log_hp", "speed", "res_kinetic", "res_fire", "res_cold", "res_electric",
            "hp_cv", "caution", "elite", "log_ratio", "weak_share",
            "flyers", "diggers", "splitters", "healers", "log_ratio_min"
        };

        /// <summary>
        /// Для каждого врага берётся его собственный маршрут (вид, переход, осторожность)
        /// и урон, который он там получит, если будет идти со скоростью 1. Затем всё усредняется по волне.
        /// </summary>
        public static float[] Extract(World w, WavePlan plan)
        {
            var f = new float[Count];
            int n = plan.Genomes.Length;
            float hpSum = 0, hpSq = 0, worst = float.PositiveInfinity;
            for (int i = 0; i < n; i++)
            {
                var g = plan.Genomes[i];
                var r = w.RouteOf(g);
                float hp = plan.Hp(i), sp = plan.Speed(i), dmg = 0;
                for (int k = 0; k < 4; k++)
                {
                    f[k] += r.Exposure[k] / n;
                    float res = g.Resist(k);
                    f[9 + k] += res / n;
                    dmg += r.Exposure[k] * (1f - res);
                }
                f[4] += r.Slow / n;
                f[5] += r.Time / n;
                f[8] += sp / n;
                f[14] += g.Caution / n;
                hpSum += hp; hpSq += hp * hp;
                // Замедление растягивает время под огнём примерно в 1 / (1 − s) раз.
                float s = r.Time > 0 ? r.Slow / r.Time * (1f - g.Resist(2)) : 0;
                float all = g.Kind == EnemyKind.Splitter ? hp * (1f + Balance.Children * Balance.ChildHp) : hp;
                float ratio = dmg / (sp * (1f - s)) / all;
                float lg = (float)Math.Log(ratio + 0.01f);
                f[16] += lg / n;
                if (lg < worst) worst = lg;
                if (ratio < 1f) f[17] += 1f / n;
                if (g.Kind != EnemyKind.Crawler) f[17 + (int)g.Kind] += 1f / n;
            }
            for (int k = 0; k < 4; k++) f[k] = (float)Math.Log(1 + f[k]);
            f[5] /= 20f;
            f[6] = n / 30f;
            float mean = hpSum / n;
            f[7] = (float)Math.Log(mean / 30f);
            f[13] = (float)Math.Sqrt(Math.Max(0, hpSq / n - mean * mean)) / mean;
            f[15] = plan.HasElite ? 1 : 0;
            f[22] = worst;
            return f;
        }
    }
}
