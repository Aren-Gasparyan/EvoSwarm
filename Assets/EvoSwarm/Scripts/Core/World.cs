using System;
using System.Collections.Generic;

namespace EvoSwarm.Core
{
    public sealed class Tower
    {
        public int Id, Cell, Level = 1;
        public TowerType Type;
        public TargetMode Mode;
        public float Cooldown;
        public V2 Pos;
        public TowerStats Stats;
        public V2 Aim;          // куда башня смотрит (для анимации)
        public float DamageDone;
        public int Kills;
    }

    /// <summary>Враг и его потомки (у делящегося). Волна считает такую семью за одного.</summary>
    public sealed class Family { public int Alive = 1; public bool Leaked, Counted; public float Progress, Healed; }

    public sealed class Enemy
    {
        public int Id, Cell, NextCell, Lambda, GenomeIndex, Route, Gate;
        public EnemyKind Kind;
        public Genome Genome;
        public Family Family;
        public V2 Pos, Prev;
        public float Hp, MaxHp, Speed, SlowTime, SlowFactor, Progress, Alive, Remaining, HealTimer;
        public readonly float[] Resist = new float[4];
        public bool Elite, Child, Dead, Leaked;
        /// <summary>Переход уже позади (или маршрут свободный).</summary>
        public bool Crossed;
        /// <summary>Идёт по тоннелю: башни его не видят.</summary>
        public bool Underground;
        /// <summary>Землекоп прямо сейчас под постройкой.</summary>
        public bool Digging;
        public bool Active => !Dead && !Leaked;
        public bool Flies => Kind == EnemyKind.Flyer;
        public bool Targetable => !Dead && !Leaked && !Underground;
    }

    public sealed class Projectile
    {
        public V2 From, Pos, Prev, Goal;
        public Enemy Target;
        public Tower Source;
        public float Damage, Splash, Speed, Total;
        public DamageType Type;
    }

    public enum SimEventKind { Shot, Hit, Explosion, FrostPulse, Lightning, EnemyDied, EnemyLeaked, Heal, Split, TunnelIn, TunnelOut }

    /// <summary>Событие симуляции; графика и звук только слушают их и на бой не влияют.</summary>
    public struct SimEvent
    {
        public SimEventKind Kind;
        public V2 A, B;
        public float Radius;
        public DamageType Type;
        public Enemy Enemy;
        public Tower Tower;
        /// <summary>Погиб последний из семьи: за него дают золото.</summary>
        public bool Final;
    }

    /// <summary>Как движется враг: по земле, под стенами или по воздуху.</summary>
    public enum MoveMode { Walk = 0, Dig = 1, Fly = 2 }

    /// <summary>Маршрут от входа до базы и то, что на нём ждёт врага.</summary>
    public sealed class RoutePlan
    {
        /// <summary>Клетки по порядку; у летуна — точки перелёта.</summary>
        public readonly List<int> Cells = new List<int>();
        /// <summary>Σ (время в клетке · урон башен в секунду) по видам урона для скорости 1.</summary>
        public readonly float[] Exposure = new float[4];
        public float Slow, Time;
        /// <summary>Номер перехода, через который идёт путь, или −1 у прямого перелёта.</summary>
        public int Lane = -1;
    }

    /// <summary>
    /// Бой: карта, башни, враги, снаряды. Шаг времени фиксированный.
    /// Класс ничего не знает о Unity, поэтому тот же самый код работает в игре,
    /// внутри генетического алгоритма и в массовых экспериментах.
    /// </summary>
    public sealed class World
    {
        public const int LambdaLevels = 5;

        public readonly GameMap Map;
        public readonly List<Tower> Towers = new List<Tower>();
        public readonly List<Enemy> Enemies = new List<Enemy>();
        /// <summary>Кто погиб или прорвался на последнем шаге.</summary>
        public readonly List<Enemy> Gone = new List<Enemy>();
        public readonly List<Projectile> Projectiles = new List<Projectile>();
        public readonly List<SimEvent> Events = new List<SimEvent>();
        public readonly float[] Danger;

        /// <summary>Писать ли события: в фоновых прогонах они не нужны.</summary>
        public bool RecordEvents = true;
        public int Version { get; private set; }

        private readonly MinHeap _heap = new MinHeap();
        private readonly List<Enemy> _chain = new List<Enemy>();
        // Полей и маршрутов много, но нужны не все, поэтому они считаются при первом обращении.
        private readonly FlowField[] _fields;
        private readonly RoutePlan[] _routes;
        private readonly int[] _fieldVersion, _routeVersion;
        private readonly int _targets; // база, каждый переход, база только со своей половины
        private int _nextId = 1;

        public World(GameMap map)
        {
            Map = map;
            Danger = new float[map.Size];
            _targets = map.Lanes.Length + 2;
            _fields = new FlowField[2 * _targets * LambdaLevels];
            _fieldVersion = new int[_fields.Length];
            _routes = new RoutePlan[GameMap.GateCount * 3 * (map.Lanes.Length + 1) * LambdaLevels];
            _routeVersion = new int[_routes.Length];
            Version = 1;
        }

        /// <summary>Копия карты и башен без врагов — «мысленный полигон» для эволюции.</summary>
        public World CloneLayout()
        {
            var w = new World(Map.Clone()) { RecordEvents = false };
            foreach (var t in Towers)
                w.Towers.Add(new Tower { Id = t.Id, Cell = t.Cell, Level = t.Level, Type = t.Type, Mode = t.Mode, Pos = t.Pos, Stats = t.Stats, Aim = t.Aim });
            Array.Copy(Danger, w.Danger, Danger.Length);
            return w;
        }

        // ----- Маршруты -----

        /// <summary>target: 0 — база, 1…n — переход, n + 1 — база, не возвращаясь через переходы.</summary>
        private FlowField Field(bool dig, int target, int lambda)
        {
            int id = ((dig ? _targets : 0) + target) * LambdaLevels + lambda;
            if (_fieldVersion[id] == Version) return _fields[id];
            var f = _fields[id] ?? (_fields[id] = new FlowField(Map.Size));
            bool lane = target >= 1 && target <= Map.Lanes.Length;
            Pathfinder.Dijkstra(Map, lane ? Map.Lanes[target - 1].Enter : Map.Base, Danger, lambda / (float)(LambdaLevels - 1), dig, target != 0, f, _heap);
            _fieldVersion[id] = Version;
            return f;
        }

        private FlowField FieldFor(Enemy e) =>
            Field(e.Kind == EnemyKind.Digger, e.Route == 0 ? 0 : e.Crossed ? _targets - 1 : e.Route, e.Lambda);

        public static MoveMode ModeOf(EnemyKind k) => k == EnemyKind.Flyer ? MoveMode.Fly : k == EnemyKind.Digger ? MoveMode.Dig : MoveMode.Walk;
        public static int LambdaOf(Genome g) => (int)Math.Round(g.Caution * (LambdaLevels - 1));
        public RoutePlan RouteOf(Genome g) => Route(ModeOf(g.Kind), g.Gate, g.Route, LambdaOf(g));

        public RoutePlan Route(MoveMode mode, int gate, int route, int lambda)
        {
            if (mode == MoveMode.Fly) lambda = 0;
            int id = ((gate * 3 + (int)mode) * (Map.Lanes.Length + 1) + route) * LambdaLevels + lambda;
            if (_routeVersion[id] == Version) return _routes[id];
            var r = _routes[id] = new RoutePlan();
            _routeVersion[id] = Version;
            if (mode == MoveMode.Fly) PlanFlight(r, gate, route); else PlanWalk(r, mode == MoveMode.Dig, gate, route, lambda);
            for (int l = 0; l < Map.Lanes.Length && r.Lane < 0; l++) if (r.Cells.Contains(Map.Lanes[l].Enter)) r.Lane = l;
            return r;
        }

        private void PlanWalk(RoutePlan r, bool dig, int gate, int route, int lambda)
        {
            int c = Map.Gates[gate];
            r.Cells.Add(c);
            bool crossed = route == 0;
            for (int guard = 0; c != Map.Base && guard < Map.Size * 2; guard++)
            {
                int next;
                if (!crossed && c == Map.Lanes[route - 1].Enter)
                {
                    crossed = true;
                    var l = Map.Lanes[route - 1];
                    next = l.IsTunnel ? l.Exit : Field(dig, _targets - 1, lambda).Next[c];
                }
                else next = Field(dig, route == 0 ? 0 : crossed ? _targets - 1 : route, lambda).Next[c];
                if (next < 0) break;
                if (Map.TunnelFrom(c) == next) r.Time += Pathfinder.Octile(Map, c, next);
                else
                {
                    float step = (Map.Center(next) - Map.Center(c)).Len * (dig && Map.Built[next] != GameMap.None ? Pathfinder.DigFactor : 1f);
                    Expose(r, Map.Center(next), step, false);
                }
                r.Cells.Add(next);
                c = next;
            }
        }

        private void PlanFlight(RoutePlan r, int gate, int route)
        {
            r.Cells.Add(Map.Gates[gate]);
            if (route > 0) r.Cells.Add(Map.Lanes[route - 1].Enter);
            r.Cells.Add(Map.Base);
            for (int i = 1; i < r.Cells.Count; i++)
            {
                V2 a = Map.Center(r.Cells[i - 1]), d = Map.Center(r.Cells[i]) - a;
                int n = Math.Max(1, (int)(d.Len + 0.5f));
                for (int k = 1; k <= n; k++) Expose(r, a + d * (k / (float)n), d.Len / n, true);
            }
        }

        private void Expose(RoutePlan r, V2 p, float time, bool air)
        {
            r.Time += time;
            float slow = 0;
            for (int i = 0; i < Towers.Count; i++)
            {
                var t = Towers[i];
                if (t.Stats.Rate <= 0 || air && !Balance.HitsAir(t.Type)) continue;
                if ((p - t.Pos).SqrLen > t.Stats.Range * t.Stats.Range) continue;
                r.Exposure[(int)t.Stats.Type] += time * t.Stats.Dps;
                if (t.Stats.Slow > slow) slow = t.Stats.Slow;
            }
            r.Slow += time * slow;
        }

        // ----- Строительство -----

        public Tower TowerAt(int cell)
        {
            for (int i = 0; i < Towers.Count; i++) if (Towers[i].Cell == cell) return Towers[i];
            return null;
        }

        /// <summary>Башня на холме стреляет дальше.</summary>
        public TowerStats StatsAt(TowerType type, int level, int cell)
        {
            var s = Balance.Stats(type, level);
            if (Map.Ground[cell] == Terrain.Hill) s.Range *= Balance.HillRange;
            return s;
        }

        public bool CanBuild(int cell)
        {
            if (cell < 0 || !Map.Buildable(cell)) return false;
            foreach (var e in Enemies)
                if (e.Active && !e.Flies && (e.Cell == cell || e.NextCell == cell)) return false;
            Map.Built[cell] = GameMap.Tower;
            bool ok = Map.LanesOpen();
            if (ok)
                foreach (var e in Enemies)
                    if (e.Active && !e.Flies && !e.Underground && Map.Walkable(e.Cell) && !Map.Connected(e.Cell)) { ok = false; break; }
            Map.Built[cell] = GameMap.None;
            return ok;
        }

        public Tower Build(TowerType type, int cell)
        {
            var t = new Tower { Id = _nextId++, Type = type, Cell = cell, Pos = Map.Center(cell), Stats = StatsAt(type, 1, cell) };
            t.Aim = t.Pos + new V2(-1, 0);
            Map.Built[cell] = type == TowerType.Wall ? GameMap.Wall : GameMap.Tower;
            Towers.Add(t);
            Changed();
            return t;
        }

        public void Upgrade(Tower t)
        {
            t.Level++;
            t.Stats = StatsAt(t.Type, t.Level, t.Cell);
            Changed();
        }

        public void Remove(Tower t)
        {
            Towers.Remove(t);
            Map.Built[t.Cell] = GameMap.None;
            Changed();
        }

        private void Changed()
        {
            Array.Clear(Danger, 0, Danger.Length);
            foreach (var t in Towers)
            {
                if (t.Stats.Range <= 0) continue;
                float r2 = t.Stats.Range * t.Stats.Range, d = t.Stats.Dps / 40f;
                for (int c = 0; c < Map.Size; c++) if ((Map.Center(c) - t.Pos).SqrLen <= r2) Danger[c] += d;
            }
            Version++;
        }

        // ----- Бой -----

        public Enemy Spawn(Genome g, float hp, float speed, bool elite, int genomeIndex)
        {
            var e = Create(g, hp, speed, genomeIndex, new Family());
            e.Elite = elite;
            e.Cell = Map.Gates[g.Gate];
            e.Pos = e.Prev = Map.Center(e.Cell);
            e.Crossed = e.Route == 0;
            e.Remaining = PathLeft(e);
            Enemies.Add(e);
            return e;
        }

        private Enemy Create(Genome g, float hp, float speed, int index, Family family)
        {
            var e = new Enemy
            {
                Id = _nextId++, Genome = g, Kind = g.Kind, GenomeIndex = index, Family = family, NextCell = -1,
                Speed = speed, Lambda = LambdaOf(g), Route = g.Route, Gate = g.Gate, Hp = hp, MaxHp = hp, HealTimer = Balance.HealPeriod
            };
            for (int i = 0; i < 4; i++) e.Resist[i] = g.Resist(i);
            return e;
        }

        public void Step(float dt)
        {
            for (int i = 0; i < Enemies.Count; i++)
            {
                var e = Enemies[i];
                e.Prev = e.Pos;
                e.Alive += dt;
                float speed = e.Speed;
                if (e.SlowTime > 0) { e.SlowTime -= dt; speed *= 1f - e.SlowFactor; }
                if (e.Flies) Fly(e, speed * dt); else Walk(e, speed * dt);
                if (e.Active && e.Kind == EnemyKind.Healer) Heal(e, dt);
            }
            for (int i = 0; i < Towers.Count; i++) UpdateTower(Towers[i], dt);
            MoveProjectiles(dt);
            Gone.Clear();
            for (int i = Enemies.Count - 1; i >= 0; i--) if (!Enemies[i].Active) { Gone.Add(Enemies[i]); Enemies.RemoveAt(i); }
        }

        private void Walk(Enemy e, float move)
        {
            for (int guard = 0; move > 0 && e.Active && guard < 50; guard++)
            {
                if (e.NextCell < 0 || !e.Underground && !Passable(e, e.NextCell))
                {
                    e.NextCell = ChooseNext(e);
                    if (Map.TunnelFrom(e.Cell) == e.NextCell)
                    {
                        e.Underground = true;
                        Emit(new SimEvent { Kind = SimEventKind.TunnelIn, A = e.Pos, Enemy = e });
                    }
                }
                e.Digging = !e.Underground && (Map.Built[e.NextCell] != GameMap.None || Map.Built[e.Cell] != GameMap.None);
                float k = e.Digging ? 1f / Pathfinder.DigFactor : 1f;
                V2 to = Map.Center(e.NextCell) - e.Pos;
                float d = to.Len;
                if (d > move * k) { e.Pos = e.Pos + to * (move * k / d); break; }
                move -= d / k;
                e.Pos = Map.Center(e.NextCell);
                e.Cell = e.NextCell;
                e.NextCell = -1;
                if (e.Underground)
                {
                    e.Underground = false; e.Crossed = true;
                    Emit(new SimEvent { Kind = SimEventKind.TunnelOut, A = e.Pos, Enemy = e });
                }
                else if (!e.Crossed && e.Cell == Map.Lanes[e.Route - 1].Enter && !Map.Lanes[e.Route - 1].IsTunnel) e.Crossed = true;
                Advance(e);
                if (e.Cell == Map.Base) Leak(e);
            }
        }

        private bool Passable(Enemy e, int c) => e.Kind == EnemyKind.Digger ? Map.Diggable(c) : Map.Walkable(c);

        private int ChooseNext(Enemy e)
        {
            if (!e.Crossed)
            {
                var l = Map.Lanes[e.Route - 1];
                if (e.Cell == l.Enter && l.IsTunnel) return l.Exit;
            }
            int n = FieldFor(e).Next[e.Cell];
            if (n >= 0) return n;
            // Запасной случай: если пути вдруг нет, враг идёт прямо к базе, чтобы волна не зависла.
            int dx = Math.Sign(Map.X(Map.Base) - Map.X(e.Cell)), dy = dx != 0 ? 0 : Math.Sign(Map.Y(Map.Base) - Map.Y(e.Cell));
            return Map.Id(Map.X(e.Cell) + dx, Map.Y(e.Cell) + dy);
        }

        private void Fly(Enemy e, float move)
        {
            while (move > 0 && e.Active)
            {
                int goal = e.Crossed ? Map.Base : Map.Lanes[e.Route - 1].Enter;
                V2 to = Map.Center(goal) - e.Pos;
                float d = to.Len;
                if (d > move) { e.Pos = e.Pos + to * (move / d); e.Cell = Math.Max(0, Map.CellAt(e.Pos)); Advance(e); return; }
                move -= d;
                e.Pos = Map.Center(goal);
                e.Cell = goal;
                if (!e.Crossed) e.Crossed = true; else Leak(e);
            }
        }

        /// <summary>Сколько ещё идти по своему маршруту.</summary>
        private float PathLeft(Enemy e)
        {
            if (e.Flies)
            {
                V2 b = Map.Center(Map.Base);
                if (e.Crossed) return (b - e.Pos).Len;
                V2 m = Map.Center(Map.Lanes[e.Route - 1].Enter);
                return (m - e.Pos).Len + (b - m).Len;
            }
            float left = FieldFor(e).Length[e.Cell];
            if (!e.Crossed)
            {
                var l = Map.Lanes[e.Route - 1];
                left += Pathfinder.Octile(Map, l.Enter, l.Exit) + Field(e.Kind == EnemyKind.Digger, _targets - 1, e.Lambda).Length[l.Exit];
            }
            return float.IsInfinity(left) ? (Map.Center(Map.Base) - e.Pos).Len : left;
        }

        private void Advance(Enemy e)
        {
            e.Remaining = PathLeft(e);
            float p = 1f - e.Remaining / TotalLength(e);
            if (p > e.Progress) e.Progress = Math.Min(p, 1f);
        }

        private float TotalLength(Enemy e)
        {
            if (e.Flies)
            {
                V2 s = Map.Center(Map.Gates[e.Gate]), b = Map.Center(Map.Base);
                if (e.Route == 0) return (b - s).Len;
                V2 m = Map.Center(Map.Lanes[e.Route - 1].Enter);
                return (m - s).Len + (b - m).Len;
            }
            bool dig = e.Kind == EnemyKind.Digger;
            if (e.Route == 0) return Field(dig, 0, e.Lambda).Length[Map.Gates[e.Gate]];
            var l = Map.Lanes[e.Route - 1];
            return Field(dig, e.Route, e.Lambda).Length[Map.Gates[e.Gate]] + Pathfinder.Octile(Map, l.Enter, l.Exit) + Field(dig, _targets - 1, e.Lambda).Length[l.Exit];
        }

        private void Leak(Enemy e)
        {
            e.Leaked = true; e.Progress = 1f; e.Remaining = 0;
            e.Family.Alive--; e.Family.Leaked = true; e.Family.Progress = 1f;
            Emit(new SimEvent { Kind = SimEventKind.EnemyLeaked, A = e.Pos, Enemy = e });
        }

        /// <summary>Лекарь раз в секунду лечит соседей; лечение нескольких лекарей складывается.</summary>
        private void Heal(Enemy h, float dt)
        {
            h.HealTimer -= dt;
            if (h.HealTimer > 0 || h.Underground) return;
            h.HealTimer += Balance.HealPeriod;
            bool any = false;
            for (int i = 0; i < Enemies.Count; i++)
            {
                var e = Enemies[i];
                if (e == h || !e.Targetable || e.Hp >= e.MaxHp || (e.Pos - h.Pos).SqrLen > Balance.HealRadius * Balance.HealRadius) continue;
                float add = Math.Min(e.MaxHp - e.Hp, Math.Min(e.MaxHp, h.MaxHp * 2f) * Balance.HealShare);
                e.Hp += add;
                h.Family.Healed += add / h.MaxHp;
                any = true;
            }
            if (any) Emit(new SimEvent { Kind = SimEventKind.Heal, A = h.Pos, Radius = Balance.HealRadius, Enemy = h });
        }

        private Enemy PickTarget(Tower t)
        {
            float r2 = t.Stats.Range * t.Stats.Range;
            bool air = Balance.HitsAir(t.Type);
            Enemy best = null;
            float bestScore = float.PositiveInfinity;
            for (int i = 0; i < Enemies.Count; i++)
            {
                var e = Enemies[i];
                if (!e.Targetable || e.Flies && !air) continue;
                float d2 = (e.Pos - t.Pos).SqrLen;
                if (d2 > r2) continue;
                float score;
                switch (t.Mode)
                {
                    case TargetMode.Strongest: score = -e.Hp; break;
                    case TargetMode.Nearest: score = d2; break;
                    default: score = e.Remaining; break;
                }
                if (score < bestScore) { bestScore = score; best = e; }
            }
            return best;
        }

        private void UpdateTower(Tower t, float dt)
        {
            if (t.Stats.Rate <= 0) return;
            if (t.Cooldown > 0) t.Cooldown -= dt;
            if (t.Cooldown > 0) return;
            var target = PickTarget(t);
            if (target == null) { t.Cooldown = 0; return; }
            t.Aim = target.Pos;
            t.Cooldown += 1f / t.Stats.Rate;

            switch (t.Type)
            {
                case TowerType.Frost:
                    Emit(new SimEvent { Kind = SimEventKind.FrostPulse, A = t.Pos, Radius = t.Stats.Range, Tower = t });
                    float r2 = t.Stats.Range * t.Stats.Range;
                    for (int i = 0, n = Enemies.Count; i < n; i++)
                    {
                        var e = Enemies[i];
                        if (!e.Targetable || (e.Pos - t.Pos).SqrLen > r2) continue;
                        float slow = t.Stats.Slow * (1f - e.Resist[2]);
                        e.SlowFactor = e.SlowTime > 0 ? Math.Max(e.SlowFactor, slow) : slow;
                        e.SlowTime = t.Stats.SlowTime;
                        Damage(e, t.Stats.Damage, DamageType.Cold, t);
                    }
                    break;
                case TowerType.Tesla:
                    FireChain(t, target);
                    break;
                default:
                    bool mortar = t.Type == TowerType.Mortar;
                    Projectiles.Add(new Projectile
                    {
                        From = t.Pos, Pos = t.Pos, Prev = t.Pos, Goal = target.Pos, Target = target, Source = t,
                        Damage = t.Stats.Damage, Splash = t.Stats.Splash, Type = t.Stats.Type,
                        Speed = mortar ? Balance.MortarSpeed : Balance.ProjectileSpeed,
                        Total = (target.Pos - t.Pos).Len
                    });
                    Emit(new SimEvent { Kind = SimEventKind.Shot, A = t.Pos, B = target.Pos, Tower = t, Type = t.Stats.Type });
                    break;
            }
        }

        /// <summary>Цепная молния: каждый скачок бьёт ближайшую новую цель и слабеет.</summary>
        private void FireChain(Tower t, Enemy first)
        {
            _chain.Clear();
            V2 from = t.Pos;
            float dmg = t.Stats.Damage;
            var cur = first;
            for (int hop = 0; hop < t.Stats.Chain && cur != null; hop++)
            {
                _chain.Add(cur);
                Emit(new SimEvent { Kind = SimEventKind.Lightning, A = from, B = cur.Pos, Tower = t, Enemy = cur });
                from = cur.Pos;
                Damage(cur, dmg, DamageType.Electric, t);
                dmg *= 0.75f;
                Enemy next = null;
                float best = 1.8f * 1.8f;
                for (int i = 0; i < Enemies.Count; i++)
                {
                    var e = Enemies[i];
                    if (!e.Targetable || _chain.Contains(e)) continue;
                    float d2 = (e.Pos - from).SqrLen;
                    if (d2 < best) { best = d2; next = e; }
                }
                cur = next;
            }
        }

        private void MoveProjectiles(float dt)
        {
            for (int i = Projectiles.Count - 1; i >= 0; i--)
            {
                var p = Projectiles[i];
                p.Prev = p.Pos;
                // Мина летит в точку, болт ведёт цель, пока та видна.
                if (p.Splash <= 0 && p.Target.Targetable) p.Goal = p.Target.Pos;
                V2 to = p.Goal - p.Pos;
                float d = to.Len, move = p.Speed * dt;
                if (d > move) { p.Pos = p.Pos + to * (move / d); continue; }
                p.Pos = p.Goal;
                Projectiles.RemoveAt(i);
                if (p.Splash > 0)
                {
                    Emit(new SimEvent { Kind = SimEventKind.Explosion, A = p.Goal, Radius = p.Splash, Type = p.Type });
                    float r2 = p.Splash * p.Splash;
                    for (int k = 0, n = Enemies.Count; k < n; k++)
                    {
                        var e = Enemies[k];
                        if (e.Targetable && !e.Flies && (e.Pos - p.Goal).SqrLen <= r2) Damage(e, p.Damage, p.Type, p.Source);
                    }
                }
                else if (p.Target.Targetable)
                {
                    Emit(new SimEvent { Kind = SimEventKind.Hit, A = p.Goal, Type = p.Type, Enemy = p.Target });
                    Damage(p.Target, p.Damage, p.Type, p.Source);
                }
            }
        }

        private void Damage(Enemy e, float amount, DamageType type, Tower source)
        {
            float d = amount * (1f - e.Resist[(int)type]);
            source.DamageDone += Math.Min(d, e.Hp);
            e.Hp -= d;
            if (e.Hp > 0) return;
            e.Dead = true;
            source.Kills++;
            var f = e.Family;
            f.Alive--;
            if (e.Progress > f.Progress) f.Progress = e.Progress;
            if (e.Kind == EnemyKind.Splitter && !e.Child) Split(e);
            Emit(new SimEvent { Kind = SimEventKind.EnemyDied, A = e.Pos, Enemy = e, Type = type, Final = f.Alive == 0 && !f.Leaked });
        }

        private void Split(Enemy e)
        {
            for (int i = 0; i < Balance.Children; i++)
            {
                var c = Create(e.Genome, e.MaxHp * Balance.ChildHp, e.Speed * Balance.ChildSpeed, e.GenomeIndex, e.Family);
                c.Child = true;
                c.Cell = e.Cell; c.NextCell = i == 0 ? e.NextCell : -1;
                c.Crossed = e.Crossed; c.Progress = e.Progress; c.Remaining = e.Remaining;
                // Второй чуть отстаёт, чтобы дети не шли одной точкой.
                c.Pos = c.Prev = i == 0 ? e.Pos : Map.Center(e.Cell);
                e.Family.Alive++;
                Enemies.Add(c);
            }
            Emit(new SimEvent { Kind = SimEventKind.Split, A = e.Pos, Enemy = e });
        }

        private void Emit(SimEvent e) { if (RecordEvents) Events.Add(e); }
    }
}
