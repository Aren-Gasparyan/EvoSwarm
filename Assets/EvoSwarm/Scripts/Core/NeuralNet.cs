using System;
using System.Globalization;

namespace EvoSwarm.Core
{
    /// <summary>
    /// Полносвязная сеть (многослойный перцептрон): скрытые слои tanh, выход линейный или сигмоида.
    /// Предсказатель обучен в Python (Research/train.py), политика агента — в C# (Research/Simulator).
    /// Здесь только прямой проход, без сторонних библиотек.
    /// </summary>
    public sealed class NeuralNet
    {
        private readonly int[] _sizes;
        private readonly float[] _mean, _std;
        private readonly float[][] _w; // _w[слой][выход * входов + вход]
        private readonly float[][] _b;

        private NeuralNet(int[] sizes, float[] mean, float[] std, float[][] w, float[][] b)
        { _sizes = sizes; _mean = mean; _std = std; _w = w; _b = b; }

        public int Inputs => _sizes[0];

        /// <summary>Формат файла: размеры слоёв, средние, отклонения, затем веса и смещения слоёв.</summary>
        public static NeuralNet Parse(string text)
        {
            var lines = text.Replace("\r", "").Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
            var sizes = Array.ConvertAll(Split(lines[0]), s => int.Parse(s, CultureInfo.InvariantCulture));
            int layers = sizes.Length - 1;
            var w = new float[layers][];
            var b = new float[layers][];
            for (int l = 0; l < layers; l++) { w[l] = Row(lines[3 + 2 * l]); b[l] = Row(lines[4 + 2 * l]); }
            return new NeuralNet(sizes, Row(lines[1]), Row(lines[2]), w, b);
        }

        private static string[] Split(string s) => s.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        private static float[] Row(string s) =>
            Array.ConvertAll(Split(s), x => float.Parse(x, NumberStyles.Float, CultureInfo.InvariantCulture));

        /// <summary>Вероятность: сигмоида от единственного выхода.</summary>
        public float Predict(float[] input) => Sigmoid(Forward(input)[0]);
        public static float Sigmoid(float z) => (float)(1.0 / (1.0 + Math.Exp(-z)));

        /// <summary>Выходы последнего слоя без функции активации (логиты).</summary>
        public float[] Forward(float[] input)
        {
            var a = new float[_sizes[0]];
            for (int i = 0; i < a.Length; i++) a[i] = (input[i] - _mean[i]) / _std[i];
            for (int l = 0; l < _w.Length; l++)
            {
                int nIn = _sizes[l], nOut = _sizes[l + 1];
                var o = new float[nOut];
                for (int j = 0; j < nOut; j++)
                {
                    float s = _b[l][j];
                    for (int i = 0; i < nIn; i++) s += _w[l][j * nIn + i] * a[i];
                    o[j] = l == _w.Length - 1 ? s : (float)Math.Tanh(s);
                }
                a = o;
            }
            return a;
        }
    }
}
