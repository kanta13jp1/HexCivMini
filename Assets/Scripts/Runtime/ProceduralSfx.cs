using System;
using UnityEngine;

namespace HexCivMini.Runtime
{
    public sealed class ProceduralSfx
    {
        private readonly AudioSource _source;
        private readonly AudioClip _select;
        private readonly AudioClip _move;
        private readonly AudioClip _hit;
        private readonly AudioClip _capture;
        private readonly AudioClip _victory;
        private readonly AudioClip _defeat;

        public bool Muted { get; set; }

        public ProceduralSfx(AudioSource source)
        {
            _source = source;
            _select = CreateTone("sfx_select", 520f, 660f, 0.06f, 0.16f);
            _move = CreateTone("sfx_move", 240f, 320f, 0.09f, 0.20f);
            _hit = CreateNoiseTone("sfx_hit", 160f, 0.12f, 0.28f);
            _capture = CreateChord("sfx_capture", 440f, 659f, 0.22f, 0.24f);
            _victory = CreateChord("sfx_victory", 523.25f, 783.99f, 0.36f, 0.26f);
            _defeat = CreateTone("sfx_defeat", 260f, 130f, 0.32f, 0.24f);
        }

        public void PlaySelect() => Play(_select);
        public void PlayMove() => Play(_move);
        public void PlayHit() => Play(_hit);
        public void PlayCapture() => Play(_capture);
        public void PlayVictory() => Play(_victory);
        public void PlayDefeat() => Play(_defeat);

        private void Play(AudioClip clip)
        {
            if (Muted || _source == null || clip == null) return;
            _source.PlayOneShot(clip);
        }

        private static AudioClip CreateTone(string name, float f0, float f1, float duration, float amp)
        {
            const int sr = 22050;
            int len = Math.Max(1, Mathf.RoundToInt(sr * duration));
            float[] samples = new float[len];
            double phase = 0.0;
            for (int i = 0; i < len; i++)
            {
                float t = (float)i / len;
                float freq = Mathf.Lerp(f0, f1, t);
                phase += (2.0 * Math.PI * freq) / sr;
                float env = (1f - t) * Mathf.Min(1f, i / 120f);
                samples[i] = Mathf.Sin((float)phase) * env * amp;
            }
            var clip = AudioClip.Create(name, len, 1, sr, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private static AudioClip CreateChord(string name, float f1, float f2, float duration, float amp)
        {
            const int sr = 22050;
            int len = Math.Max(1, Mathf.RoundToInt(sr * duration));
            float[] samples = new float[len];
            for (int i = 0; i < len; i++)
            {
                float t = (float)i / len;
                float env = (1f - t) * Mathf.Min(1f, i / 160f);
                float v = 0.5f * Mathf.Sin(2f * Mathf.PI * f1 * i / sr) + 0.5f * Mathf.Sin(2f * Mathf.PI * f2 * i / sr);
                samples[i] = v * env * amp;
            }
            var clip = AudioClip.Create(name, len, 1, sr, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private static AudioClip CreateNoiseTone(string name, float f0, float duration, float amp)
        {
            const int sr = 22050;
            int len = Math.Max(1, Mathf.RoundToInt(sr * duration));
            float[] samples = new float[len];
            var rng = new System.Random(1337);
            for (int i = 0; i < len; i++)
            {
                float t = (float)i / len;
                float env = (1f - t) * (1f - t);
                float tone = Mathf.Sin(2f * Mathf.PI * f0 * (1f - 0.4f * t) * i / sr);
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0) * 0.45f;
                samples[i] = (tone * 0.65f + noise) * env * amp;
            }
            var clip = AudioClip.Create(name, len, 1, sr, false);
            clip.SetData(samples, 0);
            return clip;
        }
    }
}
