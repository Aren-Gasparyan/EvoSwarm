using System;
using System.Collections.Generic;

namespace EvoSwarm.Core
{
    /// <summary>Что означает оценка действия: у каждой модели своя величина.</summary>
    public enum ThoughtUnit { Probability, Reward, Score, Relief }

    /// <summary>На что смотрела сеть. Каждая тема — группа входов.</summary>
    public enum Topic { Gold, Wave, Lives, Forecast, Firepower, Path, Enemies, Resist, Caution, Alpha, Towers, Kinds, Lanes }

    /// <summary>Довод: тема и то, насколько она склонила выбор к сделанному ходу.</summary>
    public struct Reason { public Topic Topic; public float Effect; }

    /// <summary>Одно решение модели: все рассмотренные действия, их оценки, места и доводы.</summary>
    public sealed class Thought
    {
        public ThoughtUnit Unit;
        public int Chosen;
        public readonly bool[] Allowed = new bool[Agent.Actions];
        public readonly float[] Score = new float[Agent.Actions];
        /// <summary>Куда пришлось бы действие: клетка постройки или улучшаемой башни, −1 — никуда.</summary>
        public readonly int[] Cell = new int[Agent.Actions];
        /// <summary>Доводы за сделанный ход, от сильного к слабому. У расчётчика их нет: он сравнивает прогнозы.</summary>
        public readonly List<Reason> Reasons = new List<Reason>();
        /// <summary>Значения тем в момент решения: золото, номер волны, прогноз и так далее.</summary>
        public readonly float[] Facts = new float[13];
        /// <summary>Прогноз прорыва сейчас и после каждого действия. Считает только расчётчик, у остальных −1.</summary>
        public float Before = -1;
        public readonly float[] After = new float[Agent.Actions];

        /// <summary>Оценка от 0 до 1 для полоски: вероятность как есть, остальное — относительно худшего и лучшего.</summary>
        public float Bar(int action)
        {
            if (!Allowed[action]) return 0;
            if (Unit == ThoughtUnit.Probability) return Score[action];
            float lo = float.MaxValue, hi = float.MinValue;
            for (int i = 0; i < Score.Length; i++) if (Allowed[i]) { lo = Math.Min(lo, Score[i]); hi = Math.Max(hi, Score[i]); }
            return hi - lo < 1e-6f ? 1 : 0.08f + 0.92f * (Score[action] - lo) / (hi - lo);
        }

        /// <summary>Находит место для каждого доступного действия.</summary>
        internal void Locate(GameSession s, Planner plan)
        {
            for (int a = 0; a < Agent.Actions; a++)
            {
                Cell[a] = -1;
                if (!Allowed[a] || a == Agent.StartWave) continue;
                if (a >= 5) Cell[a] = plan.UpgradeTarget(s, (TowerType)(a - 5))?.Cell ?? -1;
                else Cell[a] = a == 4 ? plan.PlaceWall(s) : plan.Place(s, (TowerType)a);
                if (Cell[a] < 0) Allowed[a] = false;
            }
        }
    }

    /// <summary>Модель, которая умеет показать ход мыслей.</summary>
    public interface IThinker : IPlayer
    {
        /// <summary>Запоминать ли решения. Разбор дороже самого хода, поэтому включается только для того, на кого смотрят.</summary>
        bool Explain { get; set; }
        Thought Last { get; }
        /// <summary>Решить, но не делать: совет игроку.</summary>
        Thought Think(GameSession s);
    }
}
