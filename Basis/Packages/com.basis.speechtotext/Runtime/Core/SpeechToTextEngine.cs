#nullable disable
using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace Basis.SpeechToText
{
    public enum SpeechToTextState
    {
        Downloading,
        Loading,
        Ready,
        Failed,
        Stopped,
    }

    /// <summary>
    /// Speech recognition from microphone frames to text: fetches the model when it is missing, then writes down one sentence after
    /// another on a thread of its own. Frames go in from the microphone's thread, results come out on the caller's.
    /// </summary>
    public sealed class SpeechToTextEngine : IDisposable
    {
        /// <summary>Sentences waiting for a slow machine; past these the oldest is dropped, so the chat stays near the talk.</summary>
        private const int MaxWaiting = 3;

        private readonly struct Sentence
        {
            public readonly float[] Audio;
            public readonly string Language;
            public readonly bool ToEnglish;

            public Sentence(float[] audio, string language, bool toEnglish)
            {
                Audio = audio;
                Language = language;
                ToEnglish = toEnglish;
            }
        }

        private readonly string _root;
        private readonly object _gate = new object();
        private readonly object _segmenting = new object();
        private readonly SpeechSegmenter _segmenter = new SpeechSegmenter();
        private readonly Queue<Sentence> _waiting = new Queue<Sentence>();
        private readonly Queue<SpeechResult> _results = new Queue<SpeechResult>();
        private readonly CancellationTokenSource _cancel = new CancellationTokenSource();
        private readonly Task _work;
        private SpeechRecognizer _recognizer;
        private int _state;
        private float _progress;
        private int _busy;

        public SpeechModel Model { get; }
        public SpeechToTextState State => (SpeechToTextState)Volatile.Read(ref _state);
        /// <summary>The download, 0 to 1.</summary>
        public float Progress => Volatile.Read(ref _progress);
        /// <summary>Why it failed; null while it has not.</summary>
        public Exception Error { get; private set; }
        /// <summary>A sentence is being written down.</summary>
        public bool Busy => Volatile.Read(ref _busy) != 0;

        public SpeechToTextEngine(SpeechModel model, string root)
        {
            Model = model;
            _root = root;
            _state = (int)(model.IsInstalled(root) ? SpeechToTextState.Loading : SpeechToTextState.Downloading);
            _work = Task.Run(RunAsync);
        }

        /// <summary>A quarter of the machine's threads, two to eight, and one where there is only one: the game keeps the rest.</summary>
        public static int ThreadsFor(int processors)
        {
            return Math.Min(processors, Math.Max(2, Math.Min(8, processors / 4)));
        }

        /// <summary>Takes a processed 48 kHz microphone frame, on the thread that made it.</summary>
        /// <param name="language">The spoken language's code, or null to detect it for each sentence.</param>
        public void Push(float[] samples, int count, string language, bool toEnglish)
        {
            if (State != SpeechToTextState.Ready)
            {
                return;
            }
            lock (_segmenting)
            {
                Enqueue(_segmenter.Push(samples, count), language, toEnglish);
            }
        }

        /// <summary>The microphone closed: the sentence under way ends here. Any thread.</summary>
        public void EndSentence(string language, bool toEnglish)
        {
            lock (_segmenting)
            {
                Enqueue(_segmenter.Finish(), language, toEnglish);
            }
        }

        /// <summary>Forgets the sentence under way and every one not yet handed out, as when the player starts talking in private.</summary>
        public void Discard()
        {
            lock (_segmenting)
            {
                _segmenter.Finish();
            }
            lock (_gate)
            {
                _waiting.Clear();
                _results.Clear();
                _discards++;
            }
        }

        private int _discards;

        public bool TryTake(out SpeechResult result)
        {
            lock (_gate)
            {
                if (_results.Count == 0)
                {
                    result = default;
                    return false;
                }
                result = _results.Dequeue();
                return true;
            }
        }

        /// <summary>Stops the worker, which then frees the model. Does not wait.</summary>
        public void Stop()
        {
            _cancel.Cancel();
            lock (_gate)
            {
                _recognizer?.Cancel();
                Monitor.PulseAll(_gate);
            }
        }

        /// <summary><see cref="Stop"/>, then waits until the model is freed: ONNX Runtime must not be torn down under it at exit.</summary>
        public void Dispose()
        {
            Stop();
            _work.Wait(TimeSpan.FromSeconds(5));
        }

        private void Enqueue(float[] audio, string language, bool toEnglish)
        {
            if (audio == null)
            {
                return;
            }
            lock (_gate)
            {
                while (_waiting.Count >= MaxWaiting)
                {
                    _waiting.Dequeue();
                }
                _waiting.Enqueue(new Sentence(audio, language, toEnglish));
                Monitor.PulseAll(_gate);
            }
        }

        private async Task RunAsync()
        {
            try
            {
                if (!Model.IsInstalled(_root))
                {
                    using HttpClient client = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
                    await Model.InstallAsync(_root, client, value => Volatile.Write(ref _progress, value), _cancel.Token).ConfigureAwait(false);
                    Volatile.Write(ref _state, (int)SpeechToTextState.Loading);
                }
                await Task.Factory.StartNew(Listen, _cancel.Token, TaskCreationOptions.LongRunning, TaskScheduler.Default).ConfigureAwait(false);
                Volatile.Write(ref _state, (int)SpeechToTextState.Stopped);
            }
            catch (Exception) when (_cancel.IsCancellationRequested)
            {
                Volatile.Write(ref _state, (int)SpeechToTextState.Stopped);
            }
            catch (Exception exception)
            {
                Error = exception;
                Volatile.Write(ref _state, (int)SpeechToTextState.Failed);
            }
        }

        private void Listen()
        {
            using SpeechRecognizer recognizer = new SpeechRecognizer(Model.FolderIn(_root), ThreadsFor(Environment.ProcessorCount));
            try
            {
                lock (_gate)
                {
                    _recognizer = recognizer;
                }
                Volatile.Write(ref _state, (int)SpeechToTextState.Ready);
                while (true)
                {
                    Sentence next;
                    int discards;
                    lock (_gate)
                    {
                        while (_waiting.Count == 0 && !_cancel.IsCancellationRequested)
                        {
                            Monitor.Wait(_gate);
                        }
                        if (_cancel.IsCancellationRequested)
                        {
                            return;
                        }
                        next = _waiting.Dequeue();
                        discards = _discards;
                        _busy = 1;
                    }
                    SpeechResult result = recognizer.Recognize(next.Audio, next.Audio.Length, next.Language, next.ToEnglish);
                    lock (_gate)
                    {
                        _busy = 0;
                        if (result.IsSpeech && discards == _discards)
                        {
                            _results.Enqueue(result);
                        }
                    }
                }
            }
            finally
            {
                lock (_gate)
                {
                    _recognizer = null;
                }
            }
        }
    }
}
