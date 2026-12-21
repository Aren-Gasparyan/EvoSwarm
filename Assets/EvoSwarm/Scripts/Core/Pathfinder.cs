using System;
using System.Collections.Generic;

namespace EvoSwarm.Core
{
    /// <summary>Двоичная куча с минимумом в корне — очередь с приоритетом для Дейкстры и A*.</summary>
    public sealed class MinHeap
    {
        private int[] _id = new int[256];
        private float[] _key = new float[256];
        public int Count { get; private set; }

        public void Clear() => Count = 0;

        public void Push(int id, float key)
        {
            if (Count == _id.Length) { Array.Resize(ref _id, Count * 2); Array.Resize(ref _key, Count * 2); }
            int i = Count++;
            while (i > 0)
            {
                int p = (i - 1) >> 1;
                if (_key[p] <= key) break;
                _id[i] = _id[p]; _key[i] = _key[p]; i = p;
            }
            _id[i] = id; _key[i] = key;
        }

        public int Pop(out float key)
        {
            int res = _id[0]; key = _key[0];
            int id = _id[--Count]; float k = _key[Count];
            int i = 0;
            while (true)
            {
                int c = 2 * i + 1;
                if (c >= Count) break;
                if (c + 1 < Count && _key[c + 1] < _key[c]) c++;
                if (_key[c] >= k) break;
                _id[i] = _id[c]; _key[i] = _key[c]; i = c;
            }
            _id[i] = id; _key[i] = k;
            return res;
        }
    }

    /// <summary>Поле потока: для каждой клетки цена пути до цели, следующая клетка и настоящая длина пути.</summary>
    public sealed class FlowField
    {
        public readonly float[] Cost, Length;
        public readonly int[] Next;
        public FlowField(int size) { Cost = new float[size]; Length = new float[size]; Next = new int[size]; }
    }

    /// <summary>
    /// Поиск пути на взвешенном графе. Вес ребра u→v:
    ///     w(u, v) = |uv| · (1 + λ · K · danger(v)),
    /// где λ — осторожность врага, danger — плотность огня башен в клетке.
    /// Тоннель — ребро от входа к выходу: его длина равна расстоянию между ними, а опасности под землёй нет.
    /// Дейкстра запускается один раз от цели и даёт маршрут сразу всем врагам;
    /// A* ищет один маршрут и нужен для предпросмотра пути при строительстве.
    /// </summary>
    public static class Pathfinder
    {
        public const float DangerScale = 2.5f;
        /// <summary>Во столько раз дольше землекоп проходит клетку под постройкой.</summary>
        public const float DigFactor = 2.2f;
        private const float Diag = 1.41421356f;
        private static readonly int[] Dx = { 1, -1, 0, 0, 1, 1, -1, -1 };
        private static readonly int[] Dy = { 0, 0, 1, -1, 1, -1, 1, -1 };

        private static bool Open(GameMap m, int c, bool dig) => dig ? m.Diggable(c) : m.Walkable(c);

        /// <summary>Можно ли шагнуть из (x, y) в направлении d; срезать углы построек нельзя.</summary>
        private static bool CanStep(GameMap m, int x, int y, int d, bool dig, out int cell)
        {
            int nx = x + Dx[d], ny = y + Dy[d];
            cell = -1;
            if (!m.Inside(nx, ny)) return false;
            cell = m.Id(nx, ny);
            if (!Open(m, cell, dig)) return false;
            return d < 4 || (Open(m, m.Id(nx, y), dig) && Open(m, m.Id(x, ny), dig));
        }

        private static float Enter(GameMap m, float[] danger, float lambda, bool dig, int v) =>
            (dig && m.Built[v] != GameMap.None ? DigFactor : 1f) * (1f + (danger == null ? 0f : lambda * DangerScale * danger[v]));

        /// <summary>
        /// Дейкстра от цели назад. При stopAtCrossings путь не продолжается через переходы,
        /// то есть поле покрывает только свою половину карты.
        /// </summary>
        public static void Dijkstra(GameMap m, int target, float[] danger, float lambda, bool dig, bool stopAtCrossings, FlowField f, MinHeap heap)
        {
            for (int i = 0; i < m.Size; i++) { f.Cost[i] = f.Length[i] = float.PositiveInfinity; f.Next[i] = -1; }
            heap.Clear();
            f.Cost[target] = f.Length[target] = 0;
            heap.Push(target, 0);
            while (heap.Count > 0)
            {
                int v = heap.Pop(out float key);
                if (key > f.Cost[v]) continue; // устаревшая запись
                if (!stopAtCrossings)
                {
                    int from = m.TunnelTo(v);
                    if (from >= 0)
                    {
                        float len = Octile(m, from, v);
                        if (key + len < f.Cost[from] - 1e-5f) { f.Cost[from] = key + len; f.Length[from] = f.Length[v] + len; f.Next[from] = v; heap.Push(from, key + len); }
                    }
                }
                else if (v != target && m.IsCrossing(v)) continue;
                int x = m.X(v), y = m.Y(v);
                // Идём от цели назад, поэтому платим за вход в клетку v.
                float enter = Enter(m, danger, lambda, dig, v);
                for (int d = 0; d < 8; d++)
                {
                    if (!CanStep(m, x, y, d, dig, out int u)) continue;
                    float step = d < 4 ? 1f : Diag, c = key + step * enter;
                    if (c < f.Cost[u] - 1e-5f) { f.Cost[u] = c; f.Length[u] = f.Length[v] + step; f.Next[u] = v; heap.Push(u, c); }
                }
            }
        }

        /// <summary>
        /// A* с октильной эвристикой. Вес любого ребра, включая тоннель, не меньше октильного расстояния
        /// между его концами, поэтому эвристика допустима и найденный путь оптимален.
        /// </summary>
        public static List<int> AStar(GameMap m, float[] danger, float lambda, int from, int to, out float cost, out int expanded)
        {
            var g = new float[m.Size];
            var prev = new int[m.Size];
            for (int i = 0; i < m.Size; i++) { g[i] = float.PositiveInfinity; prev[i] = -1; }
            var closed = new bool[m.Size];
            var heap = new MinHeap();
            g[from] = 0;
            heap.Push(from, Octile(m, from, to));
            expanded = 0;
            while (heap.Count > 0)
            {
                int u = heap.Pop(out _);
                if (closed[u]) continue;
                closed[u] = true;
                expanded++;
                if (u == to) break;
                int exit = m.TunnelFrom(u);
                if (exit >= 0 && !closed[exit])
                {
                    float c = g[u] + Octile(m, u, exit);
                    if (c < g[exit] - 1e-5f) { g[exit] = c; prev[exit] = u; heap.Push(exit, c + Octile(m, exit, to)); }
                }
                int x = m.X(u), y = m.Y(u);
                for (int d = 0; d < 8; d++)
                {
                    if (!CanStep(m, x, y, d, false, out int v) || closed[v]) continue;
                    float c = g[u] + (d < 4 ? 1f : Diag) * Enter(m, danger, lambda, false, v);
                    if (c < g[v] - 1e-5f) { g[v] = c; prev[v] = u; heap.Push(v, c + Octile(m, v, to)); }
                }
            }
            cost = g[to];
            if (float.IsInfinity(cost)) return null;
            var path = new List<int>();
            for (int c = to; c != -1; c = prev[c]) path.Add(c);
            path.Reverse();
            return path;
        }

        /// <summary>Средняя по порталам длина пути через заданный переход (для предпросмотра и выбора места под стену).</summary>
        public static float LaneLength(GameMap m, int lane)
        {
            var l = m.Lanes[lane];
            float a = 0;
            foreach (int g in m.Gates) { AStar(m, null, 0, g, l.Enter, out float x, out _); a += x / m.Gates.Length; }
            AStar(m, null, 0, l.Exit, m.Base, out float b, out _);
            return a + Octile(m, l.Enter, l.Exit) + b;
        }

        public static float Octile(GameMap m, int a, int b)
        {
            int dx = Math.Abs(m.X(a) - m.X(b)), dy = Math.Abs(m.Y(a) - m.Y(b));
            return Math.Max(dx, dy) + (Diag - 1f) * Math.Min(dx, dy);
        }
    }
}
