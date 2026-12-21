using System;
using System.Collections.Generic;

namespace EvoSwarm.Core
{
    /// <summary>
    /// Общие правила выбора места для ботов и обученного агента.
    /// Главное — «движение»: сколько врагов следующей волны пройдёт через каждую клетку.
    /// </summary>
    public sealed class Planner
    {
        public readonly float[] Ground, Air;
        public readonly float[] LaneShare = new float[GameMap.MaxLanes];

        public Planner(GameSession s)
        {
            var w = s.World;
            Ground = new float[w.Map.Size];
            Air = new float[w.Map.Size];
            int n = s.NextPlan.Genomes.Length;
            foreach (var g in s.NextPlan.Genomes)
            {
                var r = w.RouteOf(g);
                if (g.Kind == EnemyKind.Flyer)
                {
                    for (int i = 1; i < r.Cells.Count; i++)
                    {
                        V2 a = w.Map.Center(r.Cells[i - 1]), d = w.Map.Center(r.Cells[i]) - a;
                        int m = Math.Max(1, (int)(d.Len + .5f));
                        for (int k = 1; k <= m; k++) Air[w.Map.CellAt(a + d * (k / (float)m))] += 1f / n;
                    }
                    continue;
                }
                foreach (int c in r.Cells) Ground[c] += 1f / n;
                if (r.Lane >= 0) LaneShare[r.Lane] += 1f / n;
            }
        }

        /// <summary>Сколько «враго-клеток» маршрутов простреливает башня из этой точки.</summary>
        public float Coverage(World w, TowerType type, int cell, int level = 1)
        {
            var st = w.StatsAt(type, level, cell);
            float r2 = st.Range * st.Range, sum = 0;
            int x0 = w.Map.X(cell), y0 = w.Map.Y(cell), r = (int)st.Range;
            bool air = Balance.HitsAir(type);
            for (int y = Math.Max(0, y0 - r); y <= Math.Min(w.Map.H - 1, y0 + r); y++)
                for (int x = Math.Max(0, x0 - r); x <= Math.Min(w.Map.W - 1, x0 + r); x++)
                {
                    if ((x - x0) * (x - x0) + (y - y0) * (y - y0) > r2) continue;
                    int c = w.Map.Id(x, y);
                    sum += Ground[c];
                    if (air) sum += Air[c];
                }
            return sum;
        }

        /// <summary>На сколько в среднем удлинится дорога роя, если занять клетку.</summary>
        public float Detour(World w, int cell)
        {
            if (Ground[cell] <= 0.02f) return 0;
            float before = 0, after = 0;
            for (int l = 0; l < w.Map.Lanes.Length; l++)
            {
                if (LaneShare[l] <= 0.02f) continue;
                before += LaneShare[l] * Pathfinder.LaneLength(w.Map, l);
                w.Map.Built[cell] = GameMap.Tower;
                after += LaneShare[l] * Pathfinder.LaneLength(w.Map, l);
                w.Map.Built[cell] = GameMap.None;
            }
            return after - before;
        }

        /// <summary>Лучшее место для башни. Шум делает решения ботов разными.</summary>
        public int Place(GameSession s, TowerType type, Rng noise = null, float amount = 0)
        {
            var w = s.World;
            int best = -1;
            float bestScore = float.NegativeInfinity;
            for (int c = 0; c < w.Map.Size; c++)
            {
                if (!w.Map.Buildable(c)) continue;
                float score = Coverage(w, type, c) - 0.6f * Ground[c];
                if (noise != null) score += amount * noise.Value();
                if (score > bestScore && w.CanBuild(c)) { bestScore = score; best = c; }
            }
            return best;
        }

        /// <summary>Стена на самую людную клетку, где она сильнее всего удлиняет дорогу.</summary>
        public int PlaceWall(GameSession s)
        {
            var w = s.World;
            var cells = new List<int>();
            for (int c = 0; c < w.Map.Size; c++) if (Ground[c] > 0.1f && w.Map.Buildable(c)) cells.Add(c);
            cells.Sort((a, b) => { int k = Ground[b].CompareTo(Ground[a]); return k != 0 ? k : a.CompareTo(b); });
            int best = -1;
            float bestGain = 0.15f;
            for (int i = 0; i < cells.Count && i < 14; i++)
            {
                if (!w.CanBuild(cells[i])) continue;
                float gain = Detour(w, cells[i]);
                if (gain > bestGain) { bestGain = gain; best = cells[i]; }
            }
            return best;
        }

        public Tower UpgradeTarget(GameSession s, TowerType type)
        {
            Tower best = null;
            float bestScore = -1;
            foreach (var t in s.World.Towers)
            {
                if (t.Type != type || t.Level >= s.MaxLevel || Balance.UpgradeCost(type, t.Level) > s.Gold) continue;
                float score = Coverage(s.World, type, t.Cell, t.Level);
                if (score > bestScore) { bestScore = score; best = t; }
            }
            return best;
        }
    }
}
