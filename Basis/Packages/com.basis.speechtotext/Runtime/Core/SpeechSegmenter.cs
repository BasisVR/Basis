#nullable disable
using System;

namespace Basis.SpeechToText
{
    /// <summary>
    /// Cuts the microphone's 48 kHz frames into sentences of 16 kHz audio: one starts when the level rises over the room's noise, a
    /// little before that so its first sound is kept, and ends after a pause.
    /// </summary>
    public sealed class SpeechSegmenter
    {
        public const int InputRate = 48000;
        private const int Ratio = InputRate / SpeechFeatures.SampleRate;
        private const int Taps = 63;

        private const int LeadSamples = SpeechFeatures.SampleRate * 3 / 10;
        private const int PauseSamples = SpeechFeatures.SampleRate * 7 / 10;
        private const int StartSamples = SpeechFeatures.SampleRate * 6 / 100;
        private const int LeastVoice = SpeechFeatures.SampleRate / 4;
        private const int LongestSamples = SpeechFeatures.SampleRate * 28;

        private const float QuietestVoice = 0.002f;
        private const float VoiceOverNoise = 3f;
        private const float NoiseRisePerSecond = 1.1f;

        private readonly float[] _filter = new float[Taps];
        private readonly float[] _audio = new float[SpeechFeatures.MaxSamples];
        private float[] _input = new float[Taps - 1 + InputRate / 50];
        private int _skip;
        private int _count;
        private int _voice;
        private int _quiet;
        private float _noise = QuietestVoice;

        /// <summary>A sentence is under way.</summary>
        public bool Speaking { get; private set; }

        public SpeechSegmenter()
        {
            double cutoff = 7200.0 / InputRate;
            double sum = 0.0;
            for (int i = 0; i < Taps; i++)
            {
                int from = i - Taps / 2;
                double sinc = from == 0 ? 2.0 * cutoff : Math.Sin(2.0 * Math.PI * cutoff * from) / (Math.PI * from);
                double window = 0.54 - 0.46 * Math.Cos(2.0 * Math.PI * i / (Taps - 1));
                _filter[i] = (float)(sinc * window);
                sum += sinc * window;
            }
            for (int i = 0; i < Taps; i++)
            {
                _filter[i] /= (float)sum;
            }
        }

        /// <summary>Takes a microphone frame. The finished sentence when this frame ended one, else null.</summary>
        public float[] Push(float[] samples, int count)
        {
            if (count <= 0)
            {
                return null;
            }
            float squares = 0f;
            for (int i = 0; i < count; i++)
            {
                squares += samples[i] * samples[i];
            }
            float level = (float)Math.Sqrt(squares / count);
            if (float.IsNaN(level) || float.IsInfinity(level))
            {
                return null;
            }
            bool loud = level > Math.Max(QuietestVoice, _noise * VoiceOverNoise);
            _noise = level < _noise ? _noise + (level - _noise) * 0.3f : Math.Min(level, _noise * (float)Math.Pow(NoiseRisePerSecond, (double)count / InputRate));
            _noise = Math.Max(_noise, 1e-5f);

            int before = _count;
            Append(samples, count);
            int added = _count - before;
            if (loud)
            {
                _voice += added;
                _quiet = 0;
            }
            else
            {
                _quiet += added;
            }

            if (!Speaking)
            {
                if (!loud)
                {
                    _voice = 0;
                }
                if (_voice < StartSamples)
                {
                    KeepLast(LeadSamples + _voice);
                    return null;
                }
                Speaking = true;
            }
            return _quiet >= PauseSamples || _count >= LongestSamples ? Finish() : null;
        }

        /// <summary>Ends the sentence under way, as when the microphone is muted: the sentence, or null when there is none.</summary>
        public float[] Finish()
        {
            float[] sentence = null;
            if (Speaking && _voice >= LeastVoice)
            {
                sentence = new float[_count];
                Array.Copy(_audio, sentence, _count);
            }
            Speaking = false;
            _count = 0;
            _voice = 0;
            _quiet = 0;
            return sentence;
        }

        private void KeepLast(int samples)
        {
            if (_count > samples)
            {
                Array.Copy(_audio, _count - samples, _audio, 0, samples);
                _count = samples;
            }
        }

        private void Append(float[] samples, int count)
        {
            int history = Taps - 1;
            if (_input.Length < history + count)
            {
                Array.Resize(ref _input, history + count);
            }
            Array.Copy(samples, 0, _input, history, count);
            int at = _skip;
            for (; at < count; at += Ratio)
            {
                float sum = 0f;
                for (int tap = 0; tap < Taps; tap++)
                {
                    sum += _input[at + tap] * _filter[tap];
                }
                if (_count < _audio.Length)
                {
                    _audio[_count++] = sum;
                }
            }
            _skip = at - count;
            Array.Copy(_input, count, _input, 0, history);
        }
    }
}
