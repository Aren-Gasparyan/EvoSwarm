using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using EvoSwarm.Core;
using UnityEngine;

namespace EvoSwarm.View
{
    /// <summary>
    /// Ведёт турнир в реальном времени. Все участники играют одновременно, каждый на своей копии карты;
    /// большое поле показывает одного из них, остальных видно на мини-картах.
    /// </summary>
    public sealed class CupRunner
    {
        /// <summary>Скорости: последняя считает так быстро, как успевает компьютер.</summary>
        public static readonly int[] Speeds = { 1, 4, 16, 0 };
        private const float EvolveTime = .16f, BuildTime = .2f, ReadTime = 1.1f, BetweenMaps = 1.6f;
        private const double FrameBudget = 13; // миллисекунды на расчёты в одном кадре

        public readonly Tournament Cup;
        public int Speed = 4;
        public bool Paused;
        public int Watched { get; private set; }
        /// <summary>Карта сменилась, поле надо построить заново.</summary>
        public Action Changed;
        public Action Ended;

        private readonly float[] _clock;
        private readonly System.Diagnostics.Stopwatch _watch = new System.Diagnostics.Stopwatch();
        private float _rest;
        private bool _explain;

        public CupRunner(Tournament cup) { Cup = cup; _clock = new float[cup.All.Length]; }

        public GameSession Session => Cup.All[Watched].Session;
        /// <summary>Доля такта, прошедшая с последнего шага боя: для плавного движения.</summary>
        public float Alpha => Speed == 0 ? 1 : Mathf.Clamp01(_clock[Watched] / Balance.Dt);

        /// <summary>Разбирать ли решения того, на кого смотрим. На скорости ×1 строительство при этом идёт медленнее, чтобы успеть прочитать.</summary>
        public bool Explain
        {
            get => _explain;
            set { _explain = value; if (Cup.All[Watched].Player is IThinker t) t.Explain = value; }
        }

        public Thought Thought => Cup.All[Watched].Player is IThinker t && t.Explain ? t.Last : null;

        public void Watch(int i)
        {
            if (Cup.All[Watched].Player is IThinker old) old.Explain = false;
            Session.World.RecordEvents = false;
            Session.World.Events.Clear();
            Watched = i;
            Session.World.RecordEvents = true;
            Explain = _explain;
            Changed?.Invoke();
        }

        /// <summary>Партия человека против моделей: они начинают волну не раньше него, а когда он закончил, быстро доигрывают.</summary>
        public void Follow(GameSession human, float dt)
        {
            bool over = human.Phase == Phase.Won || human.Phase == Phase.Lost;
            Cup.WaveLimit = over ? int.MaxValue : human.Phase == Phase.Wave ? human.Wave : human.Wave - 1;
            if (over) Speed = 0;
            Advance(dt);
        }

        public void Advance(float dt)
        {
            if (Paused || Cup.Finished) return;
            _watch.Restart();
            if (Speed == 0) while (!Cup.MapDone && _watch.Elapsed.TotalMilliseconds < FrameBudget)
                foreach (var c in Cup.All) for (int k = 0; k < 40 && !c.Done && !c.IsHuman; k++) { Cup.Step(c); if (c.Session.Phase != Phase.Wave) break; }
            else
                for (int i = 0; i < Cup.All.Length; i++)
                {
                    var c = Cup.All[i];
                    if (c.IsHuman || Cup.Waiting(c) && c.Session.Wave > Cup.WaveLimit) { _clock[i] = 0; continue; }
                    // Отставание не копится: на слабом компьютере турнир идёт медленнее, а не рывками.
                    _clock[i] = Mathf.Min(_clock[i] + dt * Speed, 1.3f);
                    while (!c.Done && _watch.Elapsed.TotalMilliseconds < FrameBudget)
                    {
                        var phase = c.Session.Phase;
                        float cost = phase == Phase.Evolving ? EvolveTime : phase != Phase.Build ? Balance.Dt : _explain && Speed == 1 ? ReadTime : BuildTime;
                        if (_clock[i] < cost) break;
                        _clock[i] -= cost;
                        Cup.Step(c);
                    }
                }
            if (!Cup.MapDone) return;
            _rest += dt;
            if (_rest < (Speed == 0 ? .35f : BetweenMaps)) return;
            _rest = 0;
            Cup.NextMap();
            Array.Clear(_clock, 0, _clock.Length);
            if (Cup.Finished) { Save(); Ended?.Invoke(); }
            else if (Cup.Human == null) Watch(Watched);
        }

        private void Save()
        {
            var ci = CultureInfo.InvariantCulture;
            var sb = new StringBuilder();
            string now = DateTime.Now.ToString("s", ci);
            foreach (var c in Cup.All)
                foreach (var r in c.Results)
                    sb.Append(now).Append(',').Append(r.Seed).Append(',').Append(Cup.Rules.Size).Append(',').Append(Cup.Rules.Lanes).Append(',').Append(Cup.Rules.Difficulty).Append(',').Append(Cup.Rules.Mind).Append(',').Append(c.Kind)
                      .Append(',').Append(r.Waves).Append(',').Append(r.Won ? 1 : 0).Append(',').Append(r.Lives).Append(',').Append(r.Points).Append(',').Append(r.Towers).Append('\n');
            GameApp.AppendCsv("evoswarm_tournament.csv", "date,seed,size,lanes,difficulty,mind,model,waves,won,lives,points,towers", sb.ToString());
        }
    }

    /// <summary>Маленькая карта участника: земля, башни и враги цветными точками.</summary>
    public sealed class MiniMap
    {
        private const int Cell = 5;
        public readonly Texture2D Texture;
        private readonly Color32[] _base, _px;
        private readonly GameMap _map;
        private readonly int _w, _h;

        public MiniMap(GameMap m, Theme t)
        {
            _map = m; _w = m.W * Cell; _h = m.H * Cell;
            Texture = new Texture2D(_w, _h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            _base = new Color32[_w * _h]; _px = new Color32[_base.Length];
            for (int c = 0; c < m.Size; c++)
            {
                Color col;
                switch (m.Ground[c])
                {
                    case Core.Terrain.Water: col = t.Water; break;
                    case Core.Terrain.Rock: case Core.Terrain.Ridge: col = Color.Lerp(t.Rock, Color.white, .1f); break;
                    case Core.Terrain.Bridge: case Core.Terrain.Pass: col = Art.Wood; break;
                    case Core.Terrain.TunnelIn: case Core.Terrain.TunnelOut: col = Art.Ink; break;
                    default: col = t.Ground1 * .62f; break;
                }
                col.a = 1;
                Square(_base, m.X(c) * Cell, m.Y(c) * Cell, Cell, col);
            }
            foreach (int g in m.Gates) Square(_base, m.X(g) * Cell, m.Y(g) * Cell, Cell, Art.Hex("8A3FD0"));
            Square(_base, m.X(m.Base) * Cell, m.Y(m.Base) * Cell, Cell, Art.Accent);
        }

        private void Square(Color32[] px, int x0, int y0, int size, Color32 c)
        {
            for (int y = Mathf.Max(0, y0); y < Mathf.Min(_h, y0 + size); y++)
                for (int x = Mathf.Max(0, x0); x < Mathf.Min(_w, x0 + size); x++) px[y * _w + x] = c;
        }

        public void Draw(World w)
        {
            Array.Copy(_base, _px, _px.Length);
            foreach (var t in w.Towers)
            {
                int x = _map.X(t.Cell) * Cell, y = _map.Y(t.Cell) * Cell;
                Square(_px, x, y, Cell, Art.Ink);
                Square(_px, x + 1, y + 1, Cell - 2, Art.TowerColor(t.Type));
            }
            foreach (var e in w.Enemies)
            {
                if (!e.Active || e.Underground) continue;
                int s = e.Elite ? 5 : 3;
                Square(_px, (int)((e.Pos.X + .5f) * Cell) - s / 2, (int)((e.Pos.Y + .5f) * Cell) - s / 2, s, Art.Kind[(int)e.Kind]);
            }
            Texture.SetPixels32(_px);
            Texture.Apply();
        }
    }
}
