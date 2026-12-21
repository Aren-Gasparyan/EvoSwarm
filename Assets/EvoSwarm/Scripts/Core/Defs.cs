namespace EvoSwarm.Core
{
    public enum DamageType { Kinetic = 0, Fire = 1, Cold = 2, Electric = 3 }

    public enum TowerType { Ballista = 0, Mortar = 1, Frost = 2, Tesla = 3, Wall = 4 }

    /// <summary>Вид врага. Как и остальные гены, он передаётся по наследству и мутирует.</summary>
    public enum EnemyKind { Crawler = 0, Flyer = 1, Digger = 2, Splitter = 3, Healer = 4 }

    /// <summary>Особые волны бесконечного режима.</summary>
    public enum WaveModifier { None = 0, Rush = 1, Giants = 2, Horde = 3, Bounty = 4 }

    public enum TargetMode { First = 0, Strongest = 1, Nearest = 2 }

    /// <summary>Характеристики башни на конкретном уровне.</summary>
    public struct TowerStats
    {
        public float Damage, Rate, Range, Splash, Slow, SlowTime;
        public int Chain;
        public DamageType Type;
        public float Dps => Damage * Rate;
    }

    /// <summary>Все числа баланса собраны в одном месте.</summary>
    public static class Balance
    {
        public const int TowerKinds = 5;
        public const int MaxLevel = 3;
        /// <summary>В бесконечном режиме башни улучшаются дальше.</summary>
        public const int EndlessMaxLevel = 5;
        public const int WavesToWin = 15;
        public const int StartLives = 20;
        public const float Dt = 1f / 30f;
        public const float ProjectileSpeed = 9f;
        public const float MortarSpeed = 5.5f;
        public const int EliteLives = 5;

        // ----- Виды врагов -----
        public const int Kinds = 5;
        private static readonly int[] UnlockWave = { 1, 3, 5, 7, 9 };
        private static readonly float[] KindHp = { 1f, 0.7f, 0.8f, 0.85f, 0.62f };
        private static readonly float[] KindSpeed = { 1f, 0.8f, 0.9f, 0.9f, 0.9f };
        /// <summary>Больше этой доли волны один особый вид занять не может.</summary>
        public const float KindCap = 0.3f;
        /// <summary>А меньше этой доли не бывает у вида, который уже появился.</summary>
        public const float KindFloor = 0.1f;
        /// <summary>Больше этой доли волны не может пойти через один переход. Чем их больше, тем шире расходится рой.</summary>
        public static float LaneCap(int lanes) => lanes <= 2 ? 0.65f : lanes == 3 ? 0.6f : lanes == 4 ? 0.5f : 0.45f;
        public const int Children = 2;
        public const float ChildHp = 0.3f, ChildSpeed = 1.25f;
        public const float HealRadius = 1.7f, HealShare = 0.05f, HealPeriod = 1f;
        public const float HillRange = 1.2f;

        public static int Unlocks(EnemyKind k) => UnlockWave[(int)k];
        public static bool Unlocked(EnemyKind k, int wave) => wave >= UnlockWave[(int)k];
        public static float HpOf(EnemyKind k) => KindHp[(int)k];
        public static float SpeedOf(EnemyKind k) => KindSpeed[(int)k];
        public static bool HitsAir(TowerType t) => t != TowerType.Mortar;

        private static readonly int[] BaseCost = { 50, 90, 70, 110, 10 };
        private static readonly float[] LevelDamage = { 1f, 1.75f, 3f, 4.8f, 7.5f };
        private static readonly float[] LevelCost = { 1f, 0.9f, 1.5f, 2.6f, 4f };

        public static int Cost(TowerType t) => BaseCost[(int)t];

        /// <summary>Цена перехода с уровня level на level + 1 (уровни с единицы).</summary>
        public static int UpgradeCost(TowerType t, int level) =>
            (int)(BaseCost[(int)t] * LevelCost[level] + 0.5f);

        public static int SellValue(TowerType t, int level)
        {
            int total = Cost(t);
            for (int l = 1; l < level; l++) total += UpgradeCost(t, l);
            return total * 7 / 10;
        }

        public static TowerStats Stats(TowerType t, int level)
        {
            float k = LevelDamage[level - 1];
            float r = 0.25f * (level - 1);
            switch (t)
            {
                case TowerType.Ballista:
                    return new TowerStats { Type = DamageType.Kinetic, Damage = 14 * k, Rate = 1.6f, Range = 2.9f + r };
                case TowerType.Mortar:
                    return new TowerStats { Type = DamageType.Fire, Damage = 17 * k, Rate = 0.7f, Range = 3.3f + r, Splash = 1.15f };
                case TowerType.Frost:
                    return new TowerStats { Type = DamageType.Cold, Damage = 5 * k, Rate = 1f, Range = 1.9f + r, Slow = 0.40f + 0.07f * (level - 1), SlowTime = 1.3f };
                case TowerType.Tesla:
                    return new TowerStats { Type = DamageType.Electric, Damage = 16 * k, Rate = 0.9f, Range = 2.5f + r, Chain = 2 + level };
                default:
                    return new TowerStats();
            }
        }

        // ----- Волны -----
        public static int WaveCount(int wave) => 8 + (int)(1.3f * wave);

        /// <summary>Бюджет одного врага: множитель здоровья, растёт по геометрической прогрессии.</summary>
        public static float WaveBudget(int wave) => 
            0.6f * (float)(System.Math.Pow(1.215, System.Math.Min(wave, WavesToWin) - 1) * System.Math.Pow(1.14, System.Math.Max(0, wave - WavesToWin)));

        public static bool IsEliteWave(int wave) => wave % 5 == 0;
        /// <summary>Вожаков больше одного бывает только после пятнадцатой волны.</summary>
        public static int EliteCount(int wave) => IsEliteWave(wave) ? 1 + System.Math.Max(0, wave - WavesToWin) / 10 : 0;

        /// <summary>Множители особой волны: здоровье, скорость, число врагов, награда.</summary>
        public static void Modifier(WaveModifier m, out float hp, out float speed, out float count, out float bounty)
        {
            hp = speed = count = bounty = 1f;
            switch (m)
            {
                case WaveModifier.Rush: speed = 1.3f; break;
                case WaveModifier.Giants: hp = 1.6f; count = 0.65f; break;
                case WaveModifier.Horde: hp = 0.6f; count = 1.6f; break;
                case WaveModifier.Bounty: hp = 1.2f; bounty = 2f; break;
            }
        }

        public static int Bounty(int wave) => 7 + wave / 2;
        public static int WaveReward(int wave) => 40 + 8 * wave;
        /// <summary>На большой карте башни дальше друг от друга, поэтому золота за волну и на старте там больше, а на малой меньше.</summary>
        public static float SizeGold(MapSize s) => s == MapSize.Small ? 0.75f : s == MapSize.Large ? 1.45f : 1f;
        public const float SpawnInterval = 0.9f;
    }
}
