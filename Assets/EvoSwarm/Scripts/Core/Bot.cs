using System.Collections.Generic;

namespace EvoSwarm.Core
{
    public enum BotStyle { Balanced, Mono, Random, Maze }

    /// <summary>
    /// Игрок-бот для массовых экспериментов. Ставит башни туда, где они простреливают
    /// больше всего врагов следующей волны, часть золота тратит на улучшения.
    /// </summary>
    public sealed class Bot : IPlayer
    {
        private readonly Rng _rng;
        private readonly BotStyle _style;
        private readonly TowerType _mono;

        public Bot(int seed, BotStyle style)
        {
            _rng = new Rng(seed * 104729 + 7);
            _style = style;
            _mono = new[] { TowerType.Ballista, TowerType.Mortar, TowerType.Tesla }[_rng.Range(0, 3)];
        }

        /// <summary>Бот тратит всё золото за один ход.</summary>
        public bool Act(GameSession s) { SpendGold(s); return false; }

        public void SpendGold(GameSession s)
        {
            var plan = new Planner(s);
            int version = s.World.Version;
            for (int guard = 0; guard < 60; guard++)
            {
                if (s.World.Version != version) { plan = new Planner(s); version = s.World.Version; }
                if (_style == BotStyle.Maze && guard < 6 && _rng.Value() < 0.6f && s.Gold >= Balance.Cost(TowerType.Wall) + 60)
                {
                    int wall = plan.PlaceWall(s);
                    if (wall >= 0) { s.TryBuild(TowerType.Wall, wall); continue; }
                }
                if (s.World.Towers.Count > 3 && _rng.Value() < 0.45f && TryUpgrade(s)) continue;
                var type = PickType();
                if (s.Gold < Balance.Cost(type)) return;
                int cell = _style == BotStyle.Random ? RandomCell(s) : plan.Place(s, type, _rng, 0.8f);
                if (cell < 0 || s.TryBuild(type, cell) == null) return;
            }
        }

        private TowerType PickType()
        {
            if (_style == BotStyle.Mono) return _rng.Value() < 0.8f ? _mono : TowerType.Frost;
            float r = _rng.Value();
            return r < 0.35f ? TowerType.Ballista : r < 0.6f ? TowerType.Mortar : r < 0.8f ? TowerType.Tesla : TowerType.Frost;
        }

        private bool TryUpgrade(GameSession s)
        {
            var options = new List<Tower>();
            foreach (var t in s.World.Towers)
                if (t.Type != TowerType.Wall && t.Level < s.MaxLevel && Balance.UpgradeCost(t.Type, t.Level) <= s.Gold) options.Add(t);
            return options.Count > 0 && s.TryUpgrade(options[_rng.Range(0, options.Count)]);
        }

        private int RandomCell(GameSession s)
        {
            for (int i = 0; i < 200; i++)
            {
                int c = _rng.Range(0, s.World.Map.Size);
                if (s.World.CanBuild(c)) return c;
            }
            return -1;
        }
    }
}
