using System;
using System.Collections.Generic;
using UnityEngine;

namespace EvoSwarm.View
{
    /// <summary>Звуки синтезируются при запуске, поэтому аудиофайлов в проекте нет.</summary>
    public sealed class Sfx : MonoBehaviour
    {
        private const int Rate = 44100;
        private readonly Dictionary<string, AudioClip> _clips = new Dictionary<string, AudioClip>();
        private readonly Dictionary<string, float> _last = new Dictionary<string, float>();
        private AudioSource _fx, _music;
        private System.Random _rnd;

        private const float FxBase = .5f, MusicBase = .16f;
        /// <summary>Громкость от 0 до 1, запоминается между запусками.</summary>
        public float FxVolume { get; private set; } = 1;
        public float MusicVolume { get; private set; } = 1;

        public void SetVolumes(float fx, float music)
        {
            FxVolume = Mathf.Clamp01(fx);
            MusicVolume = Mathf.Clamp01(music);
            _fx.volume = FxBase * FxVolume;
            _music.volume = MusicBase * MusicVolume;
            PlayerPrefs.SetFloat("EvoSwarm.Fx", FxVolume);
            PlayerPrefs.SetFloat("EvoSwarm.Music", MusicVolume);
        }

        private void Awake()
        {
            _rnd = new System.Random(1);
            _fx = gameObject.AddComponent<AudioSource>();
            _music = gameObject.AddComponent<AudioSource>();
            _fx.playOnAwake = _music.playOnAwake = false;

            Add("bolt", .10f, t => Noise() * Mathf.Exp(-t * 60) * .5f + Sin(700 - 3000 * t, t) * Mathf.Exp(-t * 40) * .4f);
            Add("mortar", .25f, t => Sin(150 - 250 * t, t) * Mathf.Exp(-t * 16) * .8f + Noise() * Mathf.Exp(-t * 40) * .3f);
            Add("boom", .5f, t => Sin(80 - 60 * t, t) * Mathf.Exp(-t * 8) * .8f + Noise() * Mathf.Exp(-t * 12) * .35f);
            Add("frost", .35f, t => (Sin(1400 + 500 * t, t) + Sin(2100, t) * .5f) * Mathf.Exp(-t * 14) * .16f);
            Add("zap", .16f, t => Mathf.Sign(Sin(220 + 900 * Mathf.Abs(Noise()), t)) * Mathf.Exp(-t * 26) * .22f);
            Add("die", .18f, t => Sin(420 - 1500 * t, t) * Mathf.Exp(-t * 20) * .45f + Noise() * Mathf.Exp(-t * 50) * .2f);
            Add("heal", .3f, t => (Sin(660 + 500 * t, t) + Sin(990 + 500 * t, t) * .5f) * Mathf.Min(1, t * 30) * Mathf.Exp(-t * 11) * .2f);
            Add("split", .25f, t => Sin(260 + 180 * Mathf.Sin(t * 60), t) * Mathf.Exp(-t * 14) * .4f);
            Add("leak", .6f, t => Sin(t < .25f ? 330 : 220, t) * Mathf.Exp(-(t % .25f) * 6) * .5f);
            Add("build", .22f, t => Sin(t < .08f ? 440 : 660, t) * Mathf.Exp(-t * 12) * .4f);
            Add("upgrade", .4f, t => Sin(t < .1f ? 440 : t < .2f ? 554 : 660, t) * Mathf.Exp(-t * 6) * .4f);
            Add("sell", .2f, t => Sin(t < .08f ? 520 : 390, t) * Mathf.Exp(-t * 14) * .4f);
            Add("click", .05f, t => Sin(900, t) * Mathf.Exp(-t * 90) * .4f);
            Add("deny", .2f, t => Sin(170, t) * Mathf.Exp(-t * 12) * .5f);
            Add("wave", .9f, t => (Sin(110, t) + Sin(165, t) * .6f) * Mathf.Min(1, t * 8) * Mathf.Exp(-t * 3) * .45f);
            Add("win", 1.4f, t => Arp(t, 523, 659, 784, 1046));
            Add("lose", 1.4f, t => Arp(t, 392, 330, 262, 196));

            _music.clip = Music();
            _music.loop = true;
            SetVolumes(PlayerPrefs.GetFloat("EvoSwarm.Fx", 1), PlayerPrefs.GetFloat("EvoSwarm.Music", 1));
            _music.Play();
        }

        private static float Sin(float f, float t) => Mathf.Sin(2 * Mathf.PI * f * t);
        private float Noise() => (float)_rnd.NextDouble() * 2 - 1;
        private static float Arp(float t, params float[] f)
        {
            int i = Mathf.Min(f.Length - 1, (int)(t / .18f));
            float local = t - i * .18f;
            return (Sin(f[i], t) + .4f * Sin(f[i] * 2, t)) * Mathf.Exp(-local * 4) * .35f;
        }

        private void Add(string name, float seconds, Func<float, float> wave)
        {
            var d = new float[(int)(seconds * Rate)];
            for (int i = 0; i < d.Length; i++)
            {
                float tail = Mathf.Min(1, (d.Length - i) / 400f); // без щелчка в конце
                d[i] = Mathf.Clamp(wave(i / (float)Rate) * tail, -1, 1);
            }
            var c = AudioClip.Create(name, d.Length, 1, Rate, false);
            c.SetData(d, 0);
            _clips[name] = c;
        }

        /// <summary>Спокойная петля из четырёх аккордов.</summary>
        private static AudioClip Music()
        {
            float[][] chords =
            {
                new[] { 110f, 220f, 261.6f, 329.6f }, new[] { 87.3f, 174.6f, 220f, 261.6f },
                new[] { 130.8f, 196f, 261.6f, 329.6f }, new[] { 98f, 196f, 246.9f, 293.7f }
            };
            const int rate = 22050;
            const float bar = 4f;
            var d = new float[(int)(rate * bar * 4)];
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)rate;
                int k = (int)(t / bar) % 4;
                float u = t % bar, env = Mathf.Clamp01(u * 1.5f) * Mathf.Clamp01((bar - u) * 1.5f);
                float s = 0;
                for (int n = 0; n < 4; n++) s += Sin(chords[k][n], t) * (n == 0 ? .5f : .25f) * (1 + .15f * Sin(.3f + .1f * n, t));
                int step = (int)(u / .5f);
                float v = u % .5f;
                s = s * env + Sin(chords[k][1 + step % 3] * 2, t) * Mathf.Exp(-v * 7) * Mathf.Min(1, v * 200) * .28f;
                d[i] = s * .45f;
            }
            var c = AudioClip.Create("music", d.Length, 1, rate, false);
            c.SetData(d, 0);
            return c;
        }

        public void Play(string name, float volume = 1f)
        {
            if (FxVolume <= 0 || !_clips.TryGetValue(name, out var c)) return;
            // Одинаковые звуки не чаще раза в 50 мс, иначе большая волна превращается в шум.
            if (_last.TryGetValue(name, out float t) && Time.unscaledTime - t < .05f) return;
            _last[name] = Time.unscaledTime;
            _fx.PlayOneShot(c, volume);
        }
    }
}
