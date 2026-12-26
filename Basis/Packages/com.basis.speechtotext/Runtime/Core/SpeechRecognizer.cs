#nullable disable
using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.ML.OnnxRuntime;

namespace Basis.SpeechToText
{
    public readonly struct SpeechResult
    {
        public readonly string Text;
        /// <summary>The spoken language's code, as chosen or as heard.</summary>
        public readonly string Language;
        /// <summary>The model's own estimate that the audio holds no speech, 0 to 1.</summary>
        public readonly float NoSpeech;
        /// <summary>The mean log probability of the written tokens; nearer 0 is surer.</summary>
        public readonly float Confidence;

        public SpeechResult(string text, string language, float noSpeech, float confidence)
        {
            Text = text;
            Language = language;
            NoSpeech = noSpeech;
            Confidence = confidence;
        }

        /// <summary>Noise and silence make the model write stock phrases: it says itself that it heard no speech, or it is unsure of every word.</summary>
        public bool IsSpeech => !string.IsNullOrEmpty(Text) && NoSpeech < 0.6f && Confidence > -1.2f;
    }

    /// <summary>
    /// Writes down speech with a multilingual model run in this process: in the language spoken, or translated to English.
    /// One sentence at a time, on the thread that calls it.
    /// </summary>
    public sealed class SpeechRecognizer : IDisposable
    {
        public const string EncoderFile = "encoder.onnx";
        public const string DecoderFile = "decoder.onnx";
        public const string VocabularyFile = "vocab.json";
        public const string GenerationFile = "generation_config.json";

        /// <summary>Written tokens per sentence; the model itself can write 448, a chat message far fewer.</summary>
        private const int MaxTokens = 200;

        private readonly InferenceSession _encoder;
        private readonly InferenceSession _decoder;
        private readonly SpeechVocabulary _vocabulary;
        private readonly SpeechFeatures _features = new SpeechFeatures();
        private readonly float[] _mel = new float[SpeechFeatures.Bands * SpeechFeatures.Frames];
        private readonly RunOptions _run = new RunOptions();
        private readonly string _encoderInput;
        private readonly string _encoderOutput;
        private readonly string[] _inputNames;
        private readonly string[] _outputNames;
        private readonly long[] _emptyPast;
        private readonly int _pastCount;

        public SpeechRecognizer(string folder, int threads)
        {
            _vocabulary = new SpeechVocabulary(File.ReadAllText(Path.Combine(folder, VocabularyFile)), File.ReadAllText(Path.Combine(folder, GenerationFile)));
            using SessionOptions options = new SessionOptions();
            options.LogSeverityLevel = OrtLoggingLevel.ORT_LOGGING_LEVEL_ERROR;
            options.GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL;
            options.ExecutionMode = ExecutionMode.ORT_SEQUENTIAL;
            options.InterOpNumThreads = 1;
            options.IntraOpNumThreads = Math.Max(1, threads);
            // Waiting threads sleep: the game needs the cores between sentences and during them.
            options.AddSessionConfigEntry("session.intra_op.allow_spinning", "0");
            try
            {
                _encoder = new InferenceSession(Path.Combine(folder, EncoderFile), options);
                _decoder = new InferenceSession(Path.Combine(folder, DecoderFile), options);
                _encoderInput = First(_encoder.InputMetadata.Keys);
                _encoderOutput = First(_encoder.OutputMetadata.Keys);

                List<string> past = new List<string>();
                foreach (KeyValuePair<string, NodeMetadata> input in _decoder.InputMetadata)
                {
                    if (input.Key.StartsWith("past_key_values.", StringComparison.Ordinal))
                    {
                        past.Add(input.Key);
                        int[] shape = input.Value.Dimensions;
                        _emptyPast = new long[] { 1, shape[1], 0, shape[3] };
                    }
                }
                _pastCount = past.Count;
                if (_pastCount == 0)
                {
                    throw new InvalidDataException("The speech model's decoder keeps no state.");
                }
                _inputNames = new string[_pastCount + 3];
                _outputNames = new string[_pastCount + 1];
                _inputNames[0] = "input_ids";
                _inputNames[1] = "encoder_hidden_states";
                _inputNames[2] = "use_cache_branch";
                _outputNames[0] = "logits";
                for (int i = 0; i < _pastCount; i++)
                {
                    _inputNames[i + 3] = past[i];
                    _outputNames[i + 1] = "present." + past[i].Substring("past_key_values.".Length);
                }
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        /// <param name="audio">16 kHz mono samples, 30 seconds at most.</param>
        /// <param name="language">The spoken language's code, or null to detect it.</param>
        /// <param name="toEnglish">Translate to English instead of writing the language spoken.</param>
        public SpeechResult Recognize(float[] audio, int count, string language, bool toEnglish)
        {
            _features.Compute(audio, count, _mel);
            using OrtValue mel = OrtValue.CreateTensorValueFromMemory(_mel, new long[] { 1, SpeechFeatures.Bands, SpeechFeatures.Frames });
            using IDisposableReadOnlyCollection<OrtValue> encoded = _encoder.Run(_run, new[] { _encoderInput }, new[] { mel }, new[] { _encoderOutput });
            OrtValue hidden = encoded[0];

            int languageToken = language == null ? -1 : SpeechVocabulary.LanguageToken(language);
            float noSpeech;
            using (State probe = new State(this, hidden))
            {
                ReadOnlySpan<float> first = probe.Step(new long[] { SpeechVocabulary.StartOfTranscript });
                noSpeech = Probability(first, SpeechVocabulary.NoSpeech);
                if (languageToken < 0)
                {
                    languageToken = Highest(first, SpeechVocabulary.FirstLanguage, SpeechVocabulary.FirstLanguage + SpeechVocabulary.Languages.Length);
                }
            }

            List<int> written = new List<int>();
            double sum = 0.0;
            using (State state = new State(this, hidden))
            {
                long[] next =
                {
                    SpeechVocabulary.StartOfTranscript, languageToken,
                    toEnglish ? SpeechVocabulary.Translate : SpeechVocabulary.Transcribe, SpeechVocabulary.NoTimestamps,
                };
                float[] scores = null;
                while (written.Count < MaxTokens)
                {
                    ReadOnlySpan<float> logits = state.Step(next);
                    scores ??= new float[SpeechVocabulary.EndOfText + 1];
                    logits.Slice(0, scores.Length).CopyTo(scores);
                    for (int i = 0; i < _vocabulary.Suppressed.Count; i++)
                    {
                        if (_vocabulary.Suppressed[i] < SpeechVocabulary.EndOfText)
                        {
                            scores[_vocabulary.Suppressed[i]] = float.NegativeInfinity;
                        }
                    }
                    if (written.Count == 0)
                    {
                        scores[SpeechVocabulary.EndOfText] = float.NegativeInfinity;
                    }
                    int token = Highest(scores, 0, scores.Length);
                    sum += Math.Log(Math.Max(Probability(scores, token), 1e-12f));
                    if (token == SpeechVocabulary.EndOfText)
                    {
                        break;
                    }
                    written.Add(token);
                    if (CutRepeats(written))
                    {
                        break;
                    }
                    next = new long[] { token };
                }
            }
            string heard = SpeechVocabulary.Languages[languageToken - SpeechVocabulary.FirstLanguage];
            return new SpeechResult(_vocabulary.Decode(written), heard, noSpeech, (float)(sum / (written.Count + 1)));
        }

        /// <summary>Ends a sentence under way, from any thread: <see cref="Recognize"/> throws, and the recognizer is done for.</summary>
        public void Cancel()
        {
            _run.Terminate = true;
        }

        public void Dispose()
        {
            _encoder?.Dispose();
            _decoder?.Dispose();
            _run.Dispose();
        }

        /// <summary>A model that lost the thread writes one phrase over and over: three in a row end the sentence with one of them.</summary>
        private static bool CutRepeats(List<int> tokens)
        {
            for (int length = 2; length * 3 <= tokens.Count; length++)
            {
                bool same = true;
                for (int i = tokens.Count - length * 2; i < tokens.Count && same; i++)
                {
                    same = tokens[i] == tokens[i - length];
                }
                if (same)
                {
                    tokens.RemoveRange(tokens.Count - length * 2, length * 2);
                    return true;
                }
            }
            return false;
        }

        private static string First(IEnumerable<string> names)
        {
            foreach (string name in names)
            {
                return name;
            }
            throw new InvalidDataException("The speech model has no inputs or outputs.");
        }

        private static int Highest(ReadOnlySpan<float> values, int from, int to)
        {
            int best = from;
            for (int i = from + 1; i < to; i++)
            {
                if (values[i] > values[best])
                {
                    best = i;
                }
            }
            return best;
        }

        private static float Probability(ReadOnlySpan<float> logits, int token)
        {
            float peak = logits[Highest(logits, 0, logits.Length)];
            double total = 0.0;
            for (int i = 0; i < logits.Length; i++)
            {
                total += Math.Exp(logits[i] - peak);
            }
            return (float)(Math.Exp(logits[token] - peak) / total);
        }

        /// <summary>One pass over the audio: the decoder's cached state, handed from step to step.</summary>
        private sealed class State : IDisposable
        {
            private readonly SpeechRecognizer _owner;
            private readonly OrtValue _hidden;
            private readonly OrtValue[] _values;
            private readonly OrtValue[] _audioPast;
            private IDisposableReadOnlyCollection<OrtValue> _first;
            private IDisposableReadOnlyCollection<OrtValue> _last;
            private readonly OrtValue _empty;
            private bool _started;

            public State(SpeechRecognizer owner, OrtValue hidden)
            {
                _owner = owner;
                _hidden = hidden;
                _values = new OrtValue[owner._pastCount + 3];
                _audioPast = new OrtValue[owner._pastCount];
                _empty = OrtValue.CreateTensorValueFromMemory(Array.Empty<float>(), owner._emptyPast);
            }

            /// <summary>Feeds <paramref name="tokens"/>; the scores for the token after the last, valid until the next step.</summary>
            public ReadOnlySpan<float> Step(long[] tokens)
            {
                using OrtValue ids = OrtValue.CreateTensorValueFromMemory(tokens, new long[] { 1, tokens.Length });
                using OrtValue cached = OrtValue.CreateTensorValueFromMemory(new[] { _started }, new long[] { 1 });
                _values[0] = ids;
                _values[1] = _hidden;
                _values[2] = cached;
                for (int i = 0; i < _owner._pastCount; i++)
                {
                    // The audio's keys and values are made by the first step only; later steps return them empty.
                    bool audio = _owner._inputNames[i + 3].Contains(".encoder.");
                    _values[i + 3] = !_started ? _empty : audio ? _audioPast[i] : _last[i + 1];
                }
                IDisposableReadOnlyCollection<OrtValue> outputs = _owner._decoder.Run(_owner._run, _owner._inputNames, _values, _owner._outputNames);
                if (!_started)
                {
                    _first = outputs;
                    for (int i = 0; i < _owner._pastCount; i++)
                    {
                        _audioPast[i] = outputs[i + 1];
                    }
                }
                else if (_last != _first)
                {
                    _last.Dispose();
                }
                _last = outputs;
                _started = true;
                long[] shape = outputs[0].GetTensorTypeAndShape().Shape;
                int width = (int)shape[2];
                return outputs[0].GetTensorDataAsSpan<float>().Slice(((int)shape[1] - 1) * width, width);
            }

            public void Dispose()
            {
                if (_last != _first)
                {
                    _last?.Dispose();
                }
                _first?.Dispose();
                _empty.Dispose();
            }
        }
    }
}
