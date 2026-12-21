using System;
using System.Collections.Generic;

namespace EvoSwarm.Core
{
    /// <summary>Неизменный рельеф клетки.</summary>
    public enum Terrain : byte { Grass, Rock, Water, Ridge, Bridge, Pass, TunnelIn, TunnelOut, Hill }

    /// <summary>Размер поля: 15×11, 19×13 или 25×17 клеток. Any — выбирает номер карты.</summary>
    public enum MapSize { Any, Small, Medium, Large }

    /// <summary>Переход через реку или хребет. У моста и ущелья вход и выход — одна клетка.</summary>
    public struct Lane
    {
        public int Enter, Exit;
        public bool IsTunnel => Enter != Exit;
    }

    /// <summary>
    /// Клеточная карта. Посередине её делит река или горный хребет, перейти можно только
    /// по переходам, которых от двух до пяти. Игрок не может ни застроить переход, ни отрезать его от входа или базы,
    /// поэтому свести рой к одному маршруту нельзя. Порталов два, и возле них
    /// и возле базы строить нельзя: иначе все дороги простреливались бы из одной точки.
    /// </summary>
    public sealed class GameMap
    {
        public const byte None = 0, Tower = 1, Wall = 2;
        public const int MinLanes = 2, MaxLanes = 5, GateCount = 2;
        private const float GateZone = 2.1f, BaseZone = 2.3f;

        public readonly int W, H, Size, Base;
        public readonly int[] Gates;
        public readonly Terrain[] Ground;
        public readonly byte[] Built;
        public readonly Lane[] Lanes;
        public bool IsRiver;

        private readonly bool[] _crossing, _reserved;
        private readonly int[] _queue;
        private readonly bool[] _left, _right;

        public GameMap(int w, int h, int[] gates, int basis, int lanes)
        {
            Lanes = new Lane[lanes];
            W = w; H = h; Size = w * h; Gates = gates; Base = basis;
            Ground = new Terrain[Size];
            Built = new byte[Size];
            _crossing = new bool[Size];
            _reserved = new bool[Size];
            for (int c = 0; c < Size; c++)
            {
                if ((Center(c) - Center(basis)).Len < BaseZone) _reserved[c] = true;
                foreach (int g in gates) if ((Center(c) - Center(g)).Len < GateZone) _reserved[c] = true;
            }
            _queue = new int[Size];
            _left = new bool[Size];
            _right = new bool[Size];
        }

        public int Id(int x, int y) => y * W + x;
        public int X(int c) => c % W;
        public int Y(int c) => c / W;
        public bool Inside(int x, int y) => x >= 0 && y >= 0 && x < W && y < H;
        public V2 Center(int c) => new V2(c % W, c / W);

        public bool Solid(int c)
        {
            var g = Ground[c];
            return g == Terrain.Rock || g == Terrain.Water || g == Terrain.Ridge;
        }

        public bool Walkable(int c) => Built[c] == None && !Solid(c);
        /// <summary>Землекоп проходит ещё и под постройками: и под стенами, и под башнями.</summary>
        public bool Diggable(int c) => !Solid(c);
        public bool Buildable(int c) => Built[c] == None && (Ground[c] == Terrain.Grass || Ground[c] == Terrain.Hill) && !_reserved[c];
        /// <summary>Клетка рядом с порталом или базой, где строить нельзя.</summary>
        public bool Reserved(int c) => _reserved[c];
        /// <summary>Клетка перехода: через неё идут, но строить на ней нельзя.</summary>
        public bool IsCrossing(int c) => _crossing[c];

        /// <summary>Если в клетке вход в тоннель, возвращает клетку выхода, иначе −1.</summary>
        public int TunnelFrom(int c)
        {
            if (Ground[c] != Terrain.TunnelIn) return -1;
            foreach (var l in Lanes) if (l.Enter == c) return l.Exit;
            return -1;
        }

        public int TunnelTo(int c)
        {
            if (Ground[c] != Terrain.TunnelOut) return -1;
            foreach (var l in Lanes) if (l.Exit == c) return l.Enter;
            return -1;
        }

        public int CellAt(V2 p)
        {
            int x = (int)Math.Floor(p.X + 0.5f), y = (int)Math.Floor(p.Y + 0.5f);
            return Inside(x, y) ? Id(x, y) : -1;
        }

        public GameMap Clone()
        {
            var m = new GameMap(W, H, Gates, Base, Lanes.Length) { IsRiver = IsRiver };
            Array.Copy(Ground, m.Ground, Size);
            Array.Copy(Built, m.Built, Size);
            Array.Copy(Lanes, m.Lanes, Lanes.Length);
            Array.Copy(_crossing, m._crossing, Size);
            return m;
        }

        /// <summary>
        /// Все ли переходы открыты: от входа карты можно дойти до каждого, и от каждого — до базы.
        /// Через сами переходы поиск не идёт, так что каждый маршрут проверяется независимо.
        /// </summary>
        public bool LanesOpen()
        {
            Flood(Gates[0], _left);
            Flood(Base, _right);
            foreach (int g in Gates) if (!_left[g]) return false;
            foreach (var l in Lanes) if (!_left[l.Enter] || !_right[l.Exit]) return false;
            return true;
        }

        /// <summary>Достижима ли клетка после последней проверки <see cref="LanesOpen"/>.</summary>
        public bool Connected(int c) => _left[c] || _right[c];

        private void Flood(int from, bool[] seen)
        {
            Array.Clear(seen, 0, Size);
            int head = 0, tail = 0;
            _queue[tail++] = from; seen[from] = true;
            while (head < tail)
            {
                int c = _queue[head++];
                if (_crossing[c]) continue;
                int x = X(c), y = Y(c);
                Visit(x + 1, y, seen, ref tail); Visit(x - 1, y, seen, ref tail);
                Visit(x, y + 1, seen, ref tail); Visit(x, y - 1, seen, ref tail);
            }
        }

        private void Visit(int x, int y, bool[] seen, ref int tail)
        {
            if (!Inside(x, y)) return;
            int n = Id(x, y);
            if (seen[n] || !Walkable(n)) return;
            seen[n] = true; _queue[tail++] = n;
        }

        // ----- Генератор -----

        /// <summary>
        /// Карта полностью определяется номером. Размер и число переходов можно задать,
        /// иначе их тоже выбирает номер. От номера зависит и преграда: река или горы.
        /// </summary>
        public static GameMap Generate(int seed, MapSize size = MapSize.Any, int lanes = 0)
        {
            var pick = new Rng(seed * 17 + 3);
            int s = pick.Range(0, 3), n = MinLanes + pick.Range(0, MaxLanes - MinLanes + 1);
            if (size != MapSize.Any) s = (int)size - 1;
            if (lanes != 0) n = Math.Max(MinLanes, Math.Min(MaxLanes, lanes));
            for (int attempt = 0; ; attempt++)
            {
                var m = TryGenerate(new Rng(seed + attempt * 100003), seed / 4 % 2 == 0, Widths[s], Heights[s], n);
                if (m != null) return m;
            }
        }

        private static readonly int[] Widths = { 15, 19, 25 }, Heights = { 11, 13, 17 };
        public MapSize Kind => W == Widths[0] ? MapSize.Small : W == Widths[1] ? MapSize.Medium : MapSize.Large;

        private static GameMap TryGenerate(Rng rng, bool river, int w, int h, int lanes)
        {
            int near = Math.Max(3, h / 4), far = near + (h > 13 ? 3 : 2);
            int[] gates = { (h / 2 - rng.Range(near, far)) * w, (h / 2 + rng.Range(near, far)) * w };
            var m = new GameMap(w, h, gates, (h / 2) * w + w - 1, lanes) { IsRiver = river };

            // Переходы раскиданы по высоте: каждый в своей полосе, между соседними хотя бы одна строка.
            var rows = new int[lanes];
            float band = (h - 2) / (float)lanes;
            for (int i = 0; i < lanes; i++)
            {
                rows[i] = 1 + (int)(band * (i + rng.Range(.15f, .85f)));
                if (i > 0 && rows[i] - rows[i - 1] < 2) return null;
            }

            // Русло: прямое возле переходов, между ними может сместиться на клетку.
            var bed = new int[h];
            int x = w / 2 + rng.Range(-1, 2), swing = w > 19 ? 2 : 1;
            for (int y = 0; y < h; y++)
            {
                bool nearLane = false;
                foreach (int r in rows) if (Math.Abs(r - y) <= 1) nearLane = true;
                int prev = x;
                if (!nearLane) x = Math.Max(w / 2 - swing, Math.Min(w / 2 + swing, x + rng.Range(-1, 2)));
                bed[y] = x;
                m.Ground[m.Id(x, y)] = river ? Terrain.Water : Terrain.Ridge;
                if (x != prev && y > 0) m.Ground[m.Id(prev, y)] = river ? Terrain.Water : Terrain.Ridge;
            }

            // У реки больше мостов, в горах больше тоннелей, но всегда есть и то и другое.
            int rare = rng.Range(1, Math.Max(1, lanes / 2) + 1);
            var order = new int[lanes];
            for (int i = 0; i < lanes; i++) order[i] = i;
            rng.Shuffle(order);
            for (int k = 0; k < lanes; k++)
            {
                int i = order[k], y = rows[i];
                if ((k < rare) == river)
                {
                    int a = m.Id(bed[y] - rng.Range(2, 4), y);
                    int b = m.Id(bed[y] + rng.Range(2, 5), Math.Max(1, Math.Min(h - 2, y + rng.Range(-1, 2))));
                    if (m.Ground[a] != Terrain.Grass || m.Ground[b] != Terrain.Grass || m.Reserved(a) || m.Reserved(b)) return null;
                    m.Ground[a] = Terrain.TunnelIn; m.Ground[b] = Terrain.TunnelOut;
                    m.Lanes[i] = new Lane { Enter = a, Exit = b };
                }
                else
                {
                    int c = m.Id(bed[y], y);
                    m.Ground[c] = river ? Terrain.Bridge : Terrain.Pass;
                    m.Lanes[i] = new Lane { Enter = c, Exit = c };
                }
                m._crossing[m.Lanes[i].Enter] = m._crossing[m.Lanes[i].Exit] = true;
            }

            int hills = m.Size / 49, rocks = m.Size / 24;
            for (int n = 0, tries = 0; n < hills && tries < 300; tries++)
            {
                int c = m.Id(rng.Range(2, w - 2), rng.Range(0, h));
                if (m.Ground[c] != Terrain.Grass || m.Reserved(c)) continue;
                m.Ground[c] = Terrain.Hill; n++;
            }
            for (int n = 0, tries = 0; n < rocks && tries < 600; tries++)
            {
                int c = m.Id(rng.Range(2, w - 2), rng.Range(0, h));
                if (m.Ground[c] != Terrain.Grass || m.Reserved(c)) continue;
                m.Ground[c] = Terrain.Rock;
                if (m.LanesOpen()) n++; else m.Ground[c] = Terrain.Grass;
            }
            return m.LanesOpen() ? m : null;
        }
    }
}
