#nullable disable
using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace Basis.SpeechToText
{
    /// <summary>
    /// A speech model the player can choose, and its files: fetched once from a fixed revision, checked against the checksums here,
    /// and kept on the device. No audio or text is ever sent anywhere.
    /// </summary>
    public sealed class SpeechModel
    {
        public readonly struct ModelFile
        {
            public readonly string Name;
            public readonly string Remote;
            public readonly long Bytes;
            public readonly string Sha256;

            public ModelFile(string name, string remote, long bytes, string sha256)
            {
                Name = name;
                Remote = remote;
                Bytes = bytes;
                Sha256 = sha256;
            }
        }

        public const string BaseId = "base";
        public const string SmallId = "small";

        public static readonly SpeechModel Base = new SpeechModel(BaseId, "https://huggingface.co/onnx-community/whisper-base/resolve/27a07b4b52b3a4c5886134bb4320e93e1a4bbc7c/",
            new ModelFile(SpeechRecognizer.EncoderFile, "onnx/encoder_model_quantized.onnx", 23201314, "5862993336bf33acd23736071aae2b32261d3b1b2f37780194460d4ef974dd46"),
            new ModelFile(SpeechRecognizer.DecoderFile, "onnx/decoder_model_merged_quantized.onnx", 53693315, "fa3ef9902734ce5ae6f9ef2bdb2ba9a6c4b5785b09f4f420ce036573dc9d090b"),
            new ModelFile(SpeechRecognizer.VocabularyFile, "vocab.json", 1036584, "50d6a919f0a0601d56a04eb583c780d18553aa388254ba3158eb6a00f13e2c1a"),
            new ModelFile(SpeechRecognizer.GenerationFile, "generation_config.json", 3832, "61070cf8de25b1e9256e8e102ded49d8d24a8369ed36ef84fdf21549e68125a0"));

        public static readonly SpeechModel Small = new SpeechModel(SmallId, "https://huggingface.co/onnx-community/whisper-small/resolve/36050c46d777d46dc4b5f43f6d90574fc38f8732/",
            new ModelFile(SpeechRecognizer.EncoderFile, "onnx/encoder_model_quantized.onnx", 92326160, "a43a83f3c5361cd591cfa7c36f14b43cf7cb22f47a415cc14a8d557be800fa92"),
            new ModelFile(SpeechRecognizer.DecoderFile, "onnx/decoder_model_merged_quantized.onnx", 156750845, "ec07c3cbb64172c39791e26ee870a65ac22b458c36722bfe2776b3dbf741e0c9"),
            new ModelFile(SpeechRecognizer.VocabularyFile, "vocab.json", 1036584, "50d6a919f0a0601d56a04eb583c780d18553aa388254ba3158eb6a00f13e2c1a"),
            new ModelFile(SpeechRecognizer.GenerationFile, "generation_config.json", 3893, "f538b28220c6a6d6f1af1458d4141cacb4ef4963df3de98a19490440c412ddf0"));

        public string Id { get; }
        public string Source { get; }
        public IReadOnlyList<ModelFile> Files { get; }
        public long Bytes { get; }

        public SpeechModel(string id, string source, params ModelFile[] files)
        {
            Id = id;
            Source = source;
            Files = files;
            foreach (ModelFile file in files)
            {
                Bytes += file.Bytes;
            }
        }

        public static SpeechModel Find(string id)
        {
            return id == BaseId ? Base : Small;
        }

        public string FolderIn(string root)
        {
            return Path.Combine(root, Id);
        }

        /// <summary>Every file is there at its full size; the checksum was held against each when it was fetched.</summary>
        public bool IsInstalled(string root)
        {
            foreach (ModelFile file in Files)
            {
                if (!IsPresent(root, file))
                {
                    return false;
                }
            }
            return true;
        }

        private bool IsPresent(string root, ModelFile file)
        {
            FileInfo info = new FileInfo(Path.Combine(FolderIn(root), file.Name));
            return info.Exists && info.Length == file.Bytes;
        }

        /// <summary>Fetches the files that are missing. <paramref name="progress"/> gets 0 to 1.</summary>
        public async Task InstallAsync(string root, HttpClient client, Action<float> progress, CancellationToken cancel)
        {
            Directory.CreateDirectory(FolderIn(root));
            long done = 0;
            byte[] buffer = new byte[1 << 17];
            foreach (ModelFile file in Files)
            {
                if (!IsPresent(root, file))
                {
                    await FetchAsync(root, file, client, buffer, done, progress, cancel).ConfigureAwait(false);
                }
                done += file.Bytes;
                progress((float)((double)done / Bytes));
            }
        }

        private async Task FetchAsync(string root, ModelFile file, HttpClient client, byte[] buffer, long before, Action<float> progress, CancellationToken cancel)
        {
            string target = Path.Combine(FolderIn(root), file.Name);
            string partial = target + ".part";
            try
            {
                using HttpResponseMessage response = await client.GetAsync(Source + file.Remote, HttpCompletionOption.ResponseHeadersRead, cancel).ConfigureAwait(false);
                response.EnsureSuccessStatusCode();
                using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                long written = 0;
                using (Stream from = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                using (FileStream to = new FileStream(partial, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    int read;
                    while ((read = await from.ReadAsync(buffer, 0, buffer.Length, cancel).ConfigureAwait(false)) > 0)
                    {
                        written += read;
                        if (written > file.Bytes)
                        {
                            break;
                        }
                        hash.AppendData(buffer, 0, read);
                        await to.WriteAsync(buffer, 0, read, cancel).ConfigureAwait(false);
                        progress((float)((double)(before + written) / Bytes));
                    }
                }
                string sum = BitConverter.ToString(hash.GetHashAndReset()).Replace("-", string.Empty);
                if (written != file.Bytes || !string.Equals(sum, file.Sha256, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidDataException("The downloaded speech model file " + file.Name + " is damaged.");
                }
                if (File.Exists(target))
                {
                    File.Delete(target);
                }
                File.Move(partial, target);
            }
            finally
            {
                if (File.Exists(partial))
                {
                    File.Delete(partial);
                }
            }
        }
    }
}
