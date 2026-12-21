using System;

namespace EvoSwarm.Core
{
    /// <summary>
    /// Генератор псевдослучайных чисел xorshift128+.
    /// Свой, а не System.Random, чтобы партия с одним seed повторялась одинаково на любой платформе.
    /// </summary>
    public sealed class Rng
    {
        private ulong _a, _b;

        public Rng(int seed)
        {
            // SplitMix64 разводит близкие seed далеко друг от друга.
            ulong z = (ulong)(uint)seed + 0x9E3779B97F4A7C15UL;
            _a = Mix(ref z);
            _b = Mix(ref z);
            if (_a == 0 && _b == 0) _b = 1;
        }

        private static ulong Mix(ref ulong z)
        {
            z += 0x9E3779B97F4A7C15UL;
            ulong r = z;
            r = (r ^ (r >> 30)) * 0xBF58476D1CE4E5B9UL;
            r = (r ^ (r >> 27)) * 0x94D049BB133111EBUL;
            return r ^ (r >> 31);
        }

        private ulong NextU()
        {
            ulong x = _a, y = _b;
            _a = y;
            x ^= x << 23;
            _b = x ^ y ^ (x >> 17) ^ (y >> 26);
            return _b + y;
        }

        /// <summary>Равномерно на [0, 1).</summary>
        public float Value() => (float)((NextU() >> 11) * (1.0 / 9007199254740992.0) * 0.99999994);

        public float Range(float min, float max) => min + (max - min) * Value();

        /// <summary>Целое на [min, max).</summary>
        public int Range(int min, int max) => max <= min ? min : min + (int)(NextU() % (ulong)(max - min));

        /// <summary>Нормальное распределение N(0, 1), преобразование Бокса — Мюллера.</summary>
        public float Gauss()
        {
            double u = 1.0 - Value();
            double v = Value();
            return (float)(Math.Sqrt(-2.0 * Math.Log(u)) * Math.Cos(2.0 * Math.PI * v));
        }

        public void Shuffle<T>(T[] a)
        {
            for (int i = a.Length - 1; i > 0; i--)
            {
                int j = Range(0, i + 1);
                T t = a[i]; a[i] = a[j]; a[j] = t;
            }
        }
    }

    /// <summary>Двумерный вектор. Ядро не зависит от Unity, поэтому тип свой.</summary>
    public struct V2
    {
        public float X, Y;
        public V2(float x, float y) { X = x; Y = y; }
        public static V2 operator +(V2 a, V2 b) => new V2(a.X + b.X, a.Y + b.Y);
        public static V2 operator -(V2 a, V2 b) => new V2(a.X - b.X, a.Y - b.Y);
        public static V2 operator *(V2 a, float k) => new V2(a.X * k, a.Y * k);
        public float SqrLen => X * X + Y * Y;
        public float Len => (float)Math.Sqrt(X * X + Y * Y);
    }
}
