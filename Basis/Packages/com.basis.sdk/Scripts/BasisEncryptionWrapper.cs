using System;
using System.Buffers;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Org.BouncyCastle.Crypto.Digests;
using Org.BouncyCastle.Crypto.Generators;
using Org.BouncyCastle.Crypto.Parameters;

public static partial class BasisEncryptionWrapper
{
    private const int SaltSize = 16;
    private const int KeySize = 32;
    private const int IvSize = 16;
    private const int DecryptChunkSize = 64 * 1024;
    private const int AesBlockSize = 16;
    private const int ParallelDecryptReadSize = 1024 * 1024;
    private const long ParallelDecryptMinChunk = 1024L * 1024L;
    private const long ParallelDecryptThreshold = 4L * 1024L * 1024L;
    private static readonly int ParallelDecryptWorkers = Math.Max(1, Math.Min(8, Environment.ProcessorCount / 2));
    public const int IterationSize = 10000;
    /// <summary>
    /// Largest single-dimension byte[] the runtime will allocate (0x7FFFFFC7), and therefore the
    /// hard ceiling on one decrypted section. AssetBundle.LoadFromMemoryAsync takes a byte[] too,
    /// so this is the real limit on one platform section regardless of how it is read.
    /// A .bee file as a whole is not bound by it — only one section at a time is decrypted.
    /// </summary>
    public const long MaxPlaintextBytes = 2147483591L;

    // Format-compatible drop-in for `new Rfc2898DeriveBytes(password, salt, iters).GetBytes(outputBytes)`.
    // Same algorithm (PBKDF2-HMAC-SHA1, UTF-8 password encoding), so output is byte-identical and existing
    // bundles still decrypt. BouncyCastle's managed PBKDF2 is significantly faster on Mono/IL2CPP than
    // .NET's Rfc2898DeriveBytes and avoids the multi-MB garbage the managed iteration loop produces.
    private static byte[] DeriveKeyPbkdf2Sha1(string password, byte[] salt, int iterations, int outputBytes)
    {
        if (password != null && password.Length > 0 && password[0] == '\u0001')
        {
            if (IsKeyGrant(password)) return GrantKeyFor(password, salt, outputBytes);
            if (IsKeyRequest(password)) throw new CryptographicException("The keys for this content have not been received yet.");
        }
        byte[] passwordBytes = Encoding.UTF8.GetBytes(password);
        try
        {
            string cacheKey = DerivedKeyCacheKey(passwordBytes, salt, iterations, outputBytes);
            if (derivedKeyCache.TryGetValue(cacheKey, out byte[] cached)) return (byte[])cached.Clone();
            var gen = new Pkcs5S2ParametersGenerator(new Sha1Digest());
            gen.Init(passwordBytes, salt, iterations);
            var keyParam = (KeyParameter)gen.GenerateDerivedMacParameters(outputBytes * 8);
            byte[] derived = keyParam.GetKey();
            if (derivedKeyCache.Count >= MaxCachedDerivedKeys) derivedKeyCache.Clear();
            derivedKeyCache[cacheKey] = (byte[])derived.Clone();
            return derived;
        }
        finally
        {
            Array.Clear(passwordBytes, 0, passwordBytes.Length);
        }
    }
    private const int MaxCachedDerivedKeys = 512;
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, byte[]> derivedKeyCache = new System.Collections.Concurrent.ConcurrentDictionary<string, byte[]>(StringComparer.Ordinal);
    private static string DerivedKeyCacheKey(byte[] passwordBytes, byte[] salt, int iterations, int outputBytes)
    {
        using (SHA256 sha = SHA256.Create())
        {
            sha.TransformBlock(passwordBytes, 0, passwordBytes.Length, null, 0);
            byte[] separator = BitConverter.GetBytes(passwordBytes.Length);
            sha.TransformBlock(separator, 0, separator.Length, null, 0);
            sha.TransformFinalBlock(salt ?? Array.Empty<byte>(), 0, salt?.Length ?? 0);
            return Convert.ToBase64String(sha.Hash) + ":" + iterations + ":" + outputBytes;
        }
    }

    public const string KeyRequestPrefix = "\u0001basis-keyreq-v1:", KeyGrantPrefix = "\u0001basis-keys-v1:";
    public const int GrantSaltBytes = SaltSize, GrantKeyBytes = KeySize, GrantEntryBytes = SaltSize + KeySize, MaxGrantEntries = 64;
    private const int MaxCachedGrants = 256;
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, byte[]> grantCache = new System.Collections.Concurrent.ConcurrentDictionary<string, byte[]>();
    public static bool IsKeyRequest(string password) => password != null && password.StartsWith(KeyRequestPrefix, StringComparison.Ordinal);
    public static bool IsKeyGrant(string password) => password != null && password.StartsWith(KeyGrantPrefix, StringComparison.Ordinal);
    public static byte[] DeriveSectionKey(string password, byte[] salt) => DeriveKeyPbkdf2Sha1(password, salt, IterationSize, KeySize);
    public static bool IsValidGrant(byte[] grant)
    {
        if (grant == null || grant.Length < 2) return false;
        int count = grant[0] | grant[1] << 8;
        return count > 0 && count <= MaxGrantEntries && grant.Length == 2 + count * GrantEntryBytes;
    }
    public static string GrantToken(byte[] grant) => IsValidGrant(grant) ? KeyGrantPrefix + Convert.ToBase64String(grant) : null;
    public static byte[] GrantBytes(string token)
    {
        if (!IsKeyGrant(token)) return null;
        try
        {
            byte[] grant = Convert.FromBase64String(token.Substring(KeyGrantPrefix.Length));
            return IsValidGrant(grant) ? grant : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }
    /// <summary>An entered password as it is used: a key token that a text field or a chat cut is made whole, everything else is unchanged.</summary>
    public static string RestoreGrantToken(string password)
    {
        if (string.IsNullOrEmpty(password) || !password.StartsWith(KeyGrantPrefix.Substring(1), StringComparison.Ordinal))
        {
            return password;
        }
        string token = KeyGrantPrefix[0] + password;
        return GrantToken(GrantBytes(token)) == token ? token : password;
    }
    private static byte[] GrantKeyFor(string token, byte[] salt, int outputBytes)
    {
        if (!grantCache.TryGetValue(token, out byte[] grant))
        {
            grant = GrantBytes(token);
            if (grant == null) throw new CryptographicException("The received content keys are damaged.");
            if (grantCache.Count >= MaxCachedGrants) grantCache.Clear();
            grantCache[token] = grant;
        }
        if (salt == null || salt.Length != SaltSize || outputBytes != KeySize) throw new CryptographicException("The received content keys do not fit this section.");
        int count = grant[0] | grant[1] << 8;
        for (int entry = 0, offset = 2; entry < count; entry++, offset += GrantEntryBytes)
        {
            if (!new ReadOnlySpan<byte>(grant, offset, SaltSize).SequenceEqual(salt)) continue;
            byte[] key = new byte[KeySize];
            Buffer.BlockCopy(grant, offset + SaltSize, key, 0, KeySize);
            return key;
        }
        throw new CryptographicException("The keys received for this content do not include this part of it.");
    }

    // Progress/Status Messages
    private const string ProgressInitEncryption = "Initializing Encryption";
    private const string ProgressEncryptionComplete = "Encryption Complete";
    private const float DecryptReportStep = 0.25f;
    private const string ProgressWritingData = "Writing Data";

    public struct BasisPassword
    {
        public string VP;
    }

    private static int CalculateBufferSize(long dataLength)
    {
        if (dataLength > 1024L * 1024L * 1024L) // > 1 GB
            return 32 * 1024 * 1024; // 32 MB buffer
        if (dataLength > 100L * 1024L * 1024L) // > 100 MB
            return 16 * 1024 * 1024; // 16 MB buffer
        if (dataLength > 1L * 1024L * 1024L) // > 1 MB
            return 4 * 1024 * 1024; // 4 MB buffer
        if (dataLength > 8192)
            return 8192; // 8 KB buffer
        return (int)dataLength;
    }

    // Threshold to decide when to offload encryption to a separate thread
    private const long LargeFileThreshold = 10L * 1024L * 1024L; // 10 MB

    public static Task EncryptFileAsync(string UniqueID, BasisPassword password, string inputPath, string outputPath, BasisProgressReport reportProgress)
    {
        var inputFileInfo = new FileInfo(inputPath);

        if (inputFileInfo.Length > LargeFileThreshold)
        {
            // Offload to background thread for large files
            return BasisTasks.Run(() => EncryptFileInternalAsync(UniqueID, password, inputPath, outputPath, reportProgress));
        }
        else
        {
            // Run directly (async IO) for small files
            return EncryptFileInternalAsync(UniqueID, password, inputPath, outputPath, reportProgress);
        }
    }

    private static async Task EncryptFileInternalAsync(string UniqueID, BasisPassword password, string inputPath, string outputPath, BasisProgressReport reportProgress)
    {
        reportProgress?.ReportProgress(UniqueID, 0, ProgressInitEncryption);

        FileInfo inputFileInfo = new FileInfo(inputPath);
        int bufferSize = CalculateBufferSize(inputFileInfo.Length);

        byte[] salt = new byte[SaltSize];
        byte[] iv = new byte[IvSize];
        using (var rng = RandomNumberGenerator.Create())
        {
            rng.GetBytes(salt);
            rng.GetBytes(iv);
        }

        byte[] keyBytes = DeriveKeyPbkdf2Sha1(password.VP, salt, IterationSize, KeySize);

        using var aes = Aes.Create();
        aes.Key = keyBytes;
        aes.IV = iv;

        using var input = new FileStream(inputPath, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize, useAsync: true);
        using var output = new FileStream(outputPath, FileMode.Create, FileAccess.Write, FileShare.None, bufferSize, useAsync: true);

        reportProgress?.ReportProgress(UniqueID, 5, "Writing Salt & IV");
        await output.WriteAsync(salt, 0, salt.Length);
        await output.WriteAsync(iv, 0, iv.Length);

        using var cryptoStream = new CryptoStream(output, aes.CreateEncryptor(), CryptoStreamMode.Write);

        // Rent buffer from pool to reduce allocations
        byte[] buffer = ArrayPool<byte>.Shared.Rent(bufferSize);
        try
        {
            long totalRead = 0;
            long totalLength = input.Length;

            float lastReportedProgress = 0;

            int bytesRead;
            while ((bytesRead = await input.ReadAsync(buffer.AsMemory(0, bufferSize))) > 0)
            {
                await cryptoStream.WriteAsync(buffer.AsMemory(0, bytesRead));
                totalRead += bytesRead;

                float progress = (float)totalRead / totalLength * 90f + 5f;
                if (progress - lastReportedProgress >= 1)
                {
                    reportProgress?.ReportProgress(UniqueID, progress, ProgressWritingData);
                    lastReportedProgress = progress;
                }            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }

        cryptoStream.FlushFinalBlock();

        reportProgress?.ReportProgress(UniqueID, 100, ProgressEncryptionComplete);
    }

    public static Task<BasisDecryptResult> DecryptFromBytesAsync(
        string UniqueID,
        BasisPassword password,
        byte[] encryptedData,
        BasisProgressReport reportProgress,
        CancellationToken ct = default,
        int room = 0)
    {
        return BasisTasks.Run(() => DecryptFromBytesInternalAsync(UniqueID, password, encryptedData, reportProgress, ct, room), ct);
    }

    /// <summary>
    /// Decrypts a section straight off disk. The bytes entry point has to be handed the whole
    /// encrypted payload and then takes a defensive copy of it, because a caller's buffer can be
    /// rewritten by a concurrent download mid-decrypt; a file on disk cannot, so both of those
    /// bundle-sized arrays go away and only the plaintext is allocated. With <paramref name="room"/>
    /// the plaintext comes back untrimmed with at least that many bytes free after it, see
    /// <see cref="BasisDecryptResult.Length"/>.
    /// </summary>
    public static Task<BasisDecryptResult> DecryptFromFileAsync(
        string UniqueID,
        BasisPassword password,
        string filePath,
        long offset,
        long length,
        BasisProgressReport reportProgress,
        CancellationToken ct = default,
        int room = 0)
    {
        return BasisTasks.Run(() => DecryptFromFileInternalAsync(UniqueID, password, filePath, offset, length, reportProgress, ct, room), ct);
    }

    private static async Task<BasisDecryptResult> DecryptFromFileInternalAsync(
        string UniqueID,
        BasisPassword password,
        string filePath,
        long offset,
        long length,
        BasisProgressReport reportProgress,
        CancellationToken ct,
        int room)
    {
        try
        {
            reportProgress?.ReportProgress(UniqueID, 0, BasisLoadStage.Decrypting);

            if (ct.IsCancellationRequested)
            {
                return BasisDecryptResult.Fail(BasisDecryptError.Cancelled, "Decryption cancelled.");
            }

            if (string.IsNullOrWhiteSpace(password.VP))
            {
                return BasisDecryptResult.Fail(BasisDecryptError.InvalidPassword, "Password was null/empty.");
            }

            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            {
                return BasisDecryptResult.Fail(BasisDecryptError.DataNullOrEmpty, $"Encrypted file missing: {filePath}");
            }

            int minLen = SaltSize + IvSize + 1;
            if (length < minLen)
            {
                return BasisDecryptResult.Fail(
                    BasisDecryptError.HeaderTooShort,
                    $"Encrypted section too short. Length={length}, minimum={minLen}.");
            }

            // Answered from the requested length alone, ahead of anything that touches the file:
            // a section this large cannot be decrypted whatever the file turns out to contain, and
            // "too large to load" is the actionable answer rather than a range complaint.
            if (length - SaltSize - IvSize > MaxPlaintextBytes)
            {
                return BasisDecryptResult.Fail(BasisDecryptError.Unknown, OversizedMessage(length));
            }

            using var fileStream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 96 * 1024, useAsync: BasisTasks.ThreadsAvailable);
            if (offset < 0 || offset + length > fileStream.Length)
            {
                return BasisDecryptResult.Fail(
                    BasisDecryptError.WrongFormatOrCorruptHeader,
                    $"Section range {offset}..{offset + length} lies outside {filePath} ({fileStream.Length} bytes).");
            }

            long cipherLength = length - SaltSize - IvSize;
            int chunks = ParallelDecryptChunkCount(cipherLength);
            if (chunks > 1)
            {
                byte[] header = new byte[SaltSize + IvSize];
                fileStream.Seek(offset, SeekOrigin.Begin);
                int readHeader = ReadExactly(fileStream, header, header.Length);
                if (readHeader != header.Length)
                {
                    return BasisDecryptResult.Fail(
                        BasisDecryptError.WrongFormatOrCorruptHeader,
                        $"Failed to read header (salt/iv). Read={readHeader}/{header.Length}.");
                }
                long cipherStart = offset + SaltSize + IvSize;
                return await DecryptParallelAsync(UniqueID, password, header, cipherLength, chunks, at => OpenFileAt(filePath, cipherStart + at), reportProgress, ct, room);
            }

            fileStream.Seek(offset, SeekOrigin.Begin);
            using var bounded = new BoundedReadStream(fileStream, length);
            return await DecryptStreamInternalAsync(UniqueID, password, bounded, length, reportProgress, ct, room);
        }
        catch (Exception ex)
        {
            return FailFromException(ex);
        }
    }

    private static async Task<BasisDecryptResult> DecryptFromBytesInternalAsync(
        string UniqueID,
        BasisPassword password,
        byte[] encryptedData,
        BasisProgressReport reportProgress,
        CancellationToken ct,
        int room)
    {
        try
        {
            reportProgress?.ReportProgress(UniqueID, 0, BasisLoadStage.Decrypting);

            if (ct.IsCancellationRequested)
            {
                return BasisDecryptResult.Fail(BasisDecryptError.Cancelled, "Decryption cancelled.");
            }

            if (string.IsNullOrWhiteSpace(password.VP))
            {
                return BasisDecryptResult.Fail(BasisDecryptError.InvalidPassword, "Password was null/empty.");
            }

            if (encryptedData == null || encryptedData.Length == 0)
            {
                return BasisDecryptResult.Fail(BasisDecryptError.DataNullOrEmpty, "Encrypted data was null/empty.");
            }

            int minLen = SaltSize + IvSize + 1; // need at least 1 byte of ciphertext
            if (encryptedData.Length < minLen)
            {
                return BasisDecryptResult.Fail(
                    BasisDecryptError.HeaderTooShort,
                    $"Encrypted data too short. Length={encryptedData.Length}, minimum={minLen}.");
            }

            // Defensive copy — the caller's buffer may be pooled/reused by concurrent downloads.
            // Without this, another async download completing between our awaits can overwrite the
            // ciphertext mid-decryption, causing PKCS7 padding failures under load.
            byte[] localCopy = new byte[encryptedData.Length];
            Buffer.BlockCopy(encryptedData, 0, localCopy, 0, encryptedData.Length);

            long cipherLength = localCopy.Length - SaltSize - IvSize;
            int chunks = ParallelDecryptChunkCount(cipherLength);
            if (chunks > 1)
            {
                return await DecryptParallelAsync(UniqueID, password, localCopy, cipherLength, chunks, at => new MemoryStream(localCopy, (int)(SaltSize + IvSize + at), (int)(cipherLength - at), writable: false), reportProgress, ct, room);
            }

            using var msInput = new MemoryStream(localCopy, writable: false);
            return await DecryptStreamInternalAsync(UniqueID, password, msInput, encryptedData.Length, reportProgress, ct, room);
        }
        catch (Exception ex)
        {
            return FailFromException(ex);
        }
    }

    private static string OversizedMessage(long totalLength)
    {
        return $"Section is {totalLength} bytes; the decrypted payload would exceed the {MaxPlaintextBytes} byte array limit.";
    }

    private static BasisDecryptResult FailFromException(Exception ex)
    {
        if (ex is OperationCanceledException oce)
        {
            return BasisDecryptResult.Fail(BasisDecryptError.Cancelled, "Decryption cancelled.", oce);
        }

        // Treat all crypto failures the same (wrong password OR corrupt data)
        // NOTE: avoid referencing CryptographicException in a catch clause.
        if (ex.GetType().FullName == "System.Security.Cryptography.CryptographicException")
        {
            return BasisDecryptResult.Fail( BasisDecryptError.WrongPasswordOrCorruptedData, "Decryption failed: wrong password or data corrupted (unauthenticated ciphertext).", ex);
        }

        return BasisDecryptResult.Fail(BasisDecryptError.Unknown, "Decryption failed with an unexpected error.", ex);
    }

    /// <summary>
    /// Shared decrypt body. <paramref name="source"/> must be positioned at the salt and must end
    /// exactly at the end of the ciphertext: PKCS7 trims the plaintext, so the read loop relies on
    /// the stream reporting EOF to finish the final block.
    /// </summary>
    private static async Task<BasisDecryptResult> DecryptStreamInternalAsync(
        string UniqueID,
        BasisPassword password,
        Stream source,
        long totalLength,
        BasisProgressReport reportProgress,
        CancellationToken ct,
        int room)
    {
        // The plaintext is handed back as a byte[], so a section past the runtime's array ceiling
        // cannot be decrypted here however it was read. Say so, rather than throwing an
        // OverflowException out of the int cast further down.
        if (totalLength - SaltSize - IvSize > MaxPlaintextBytes)
        {
            return BasisDecryptResult.Fail(BasisDecryptError.Unknown, OversizedMessage(totalLength));
        }

        byte[] salt = new byte[SaltSize];
        byte[] iv = new byte[IvSize];

        // Read exactly salt+iv; if not, it's not your format or truncated.
        int readSalt = await ReadExactlyAsync(source, salt, SaltSize, ct);
        int readIv = await ReadExactlyAsync(source, iv, IvSize, ct);

        if (readSalt != SaltSize || readIv != IvSize)
        {
            return BasisDecryptResult.Fail(
                BasisDecryptError.WrongFormatOrCorruptHeader,
                $"Failed to read header (salt/iv). ReadSalt={readSalt}/{SaltSize}, ReadIv={readIv}/{IvSize}.");
        }

        byte[] keyBytes = DeriveKeyPbkdf2Sha1(password.VP, salt, IterationSize, KeySize);

        using var aes = Aes.Create();
        aes.Key = keyBytes;
        aes.IV = iv;
        aes.Mode = CipherMode.CBC;
        aes.Padding = PaddingMode.PKCS7;

        using var cryptoStream = new CryptoStream(source, aes.CreateDecryptor(), CryptoStreamMode.Read, leaveOpen: true);

        // CBC + PKCS7 plaintext is always shorter than the ciphertext, so decrypt
        // straight into one upper-bound buffer and trim once at the end. The old
        // rented-chunk -> pooled-stream -> ToArray path copied the payload an
        // extra time and churned the LOH growing the stream under large sections.
        int cipherLength = checked((int)(totalLength - SaltSize - IvSize));
        byte[] plain = new byte[WithRoom(cipherLength, room)];
        int totalRead = 0;
        float lastReportedProgress = 0;

        while (totalRead < cipherLength)
        {
            ct.ThrowIfCancellationRequested();

            int bytesRead = BasisTasks.ThreadsAvailable
                ? await cryptoStream.ReadAsync(plain.AsMemory(totalRead, Math.Min(DecryptChunkSize, cipherLength - totalRead)), ct)
                : cryptoStream.Read(plain, totalRead, Math.Min(DecryptChunkSize, cipherLength - totalRead));
            if (bytesRead <= 0) break;

            totalRead += bytesRead;

            float progress = (float)totalRead / cipherLength * 100f;
            if (progress - lastReportedProgress >= DecryptReportStep)
            {
                reportProgress?.ReportBytes(UniqueID, totalRead, cipherLength, BasisLoadStage.Decrypting);
                lastReportedProgress = progress;
            }
        }

        byte[] result;
        if (room > 0 || totalRead == plain.Length)
        {
            result = plain;
        }
        else
        {
            result = new byte[totalRead];
            Buffer.BlockCopy(plain, 0, result, 0, totalRead);
        }

        reportProgress?.ReportBytes(UniqueID, cipherLength, cipherLength, BasisLoadStage.Decrypting);
        return BasisDecryptResult.Ok(result, totalRead);
    }

    private static async Task<int> ReadExactlyAsync(Stream source, byte[] buffer, int count, CancellationToken ct)
    {
        int read = 0;
        while (read < count)
        {
            int n = BasisTasks.ThreadsAvailable ? await source.ReadAsync(buffer.AsMemory(read, count - read), ct) : source.Read(buffer, read, count - read);
            if (n <= 0) break;
            read += n;
        }
        return read;
    }

    private static int ReadExactly(Stream source, byte[] buffer, int count)
    {
        int read = 0;
        while (read < count)
        {
            int n = source.Read(buffer, read, count - read);
            if (n <= 0) break;
            read += n;
        }
        return read;
    }

    // The padding of the last block is part of the room, and the largest arrays get what is left.
    private static int WithRoom(int cipherLength, int room)
    {
        return (int)Math.Min(MaxPlaintextBytes, (long)cipherLength + room);
    }

    private static int ParallelDecryptChunkCount(long cipherLength)
    {
        if (cipherLength < ParallelDecryptThreshold || cipherLength > MaxPlaintextBytes || cipherLength % AesBlockSize != 0)
        {
            return 1;
        }
        return (int)Math.Min(ParallelDecryptWorkers, cipherLength / ParallelDecryptMinChunk);
    }

    private static Stream OpenFileAt(string filePath, long position)
    {
        var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 4096, useAsync: false);
        stream.Seek(position, SeekOrigin.Begin);
        return stream;
    }

    private static async Task<BasisDecryptResult> DecryptParallelAsync(
        string UniqueID,
        BasisPassword password,
        byte[] header,
        long cipherLength,
        int chunkCount,
        Func<long, Stream> openAt,
        BasisProgressReport reportProgress,
        CancellationToken ct,
        int room)
    {
        byte[] salt = new byte[SaltSize];
        byte[] iv = new byte[IvSize];
        Buffer.BlockCopy(header, 0, salt, 0, SaltSize);
        Buffer.BlockCopy(header, SaltSize, iv, 0, IvSize);
        byte[] keyBytes = DeriveKeyPbkdf2Sha1(password.VP, salt, IterationSize, KeySize);

        int length = checked((int)cipherLength);
        byte[] plain = new byte[WithRoom(length, room)];
        long blocks = cipherLength / AesBlockSize;
        long[] decrypted = new long[1];
        int[] starts = new int[chunkCount];
        int[] counts = new int[chunkCount];
        var workers = new Task<int>[chunkCount];
        for (int i = 0; i < chunkCount; i++)
        {
            int start = (int)(blocks * i / chunkCount * AesBlockSize);
            int end = (int)(blocks * (i + 1) / chunkCount * AesBlockSize);
            bool last = i == chunkCount - 1;
            starts[i] = start;
            counts[i] = end - start;
            workers[i] = BasisTasks.Run(() => DecryptChunk(openAt, keyBytes, iv, plain, start, end - start, last, decrypted, ct), ct);
        }

        Task<int[]> all = Task.WhenAll(workers);
        float lastReportedProgress = 0;
        while (!all.IsCompleted)
        {
            await Task.WhenAny(all, BasisTasks.Delay(50));
            long done = Interlocked.Read(ref decrypted[0]);
            float progress = (float)done / length * 100f;
            if (progress - lastReportedProgress >= DecryptReportStep)
            {
                reportProgress?.ReportBytes(UniqueID, done, length, BasisLoadStage.Decrypting);
                lastReportedProgress = progress;
            }
        }

        int[] written = await all;
        for (int i = 0; i < chunkCount - 1; i++)
        {
            if (written[i] != counts[i])
            {
                return BasisDecryptResult.Fail(BasisDecryptError.Unknown, $"Parallel decrypt chunk {i} produced {written[i]} of {counts[i]} bytes.");
            }
        }

        int total = starts[chunkCount - 1] + written[chunkCount - 1];
        byte[] result;
        if (room > 0 || total == plain.Length)
        {
            result = plain;
        }
        else
        {
            result = new byte[total];
            Buffer.BlockCopy(plain, 0, result, 0, total);
        }

        reportProgress?.ReportBytes(UniqueID, cipherLength, cipherLength, BasisLoadStage.Decrypting);
        return BasisDecryptResult.Ok(result, total);
    }

    private static int DecryptChunk(Func<long, Stream> openAt, byte[] key, byte[] headerIv, byte[] plain, int start, int count, bool last, long[] decrypted, CancellationToken ct)
    {
        byte[] buffer = ArrayPool<byte>.Shared.Rent(ParallelDecryptReadSize);
        try
        {
            using Stream source = openAt(start == 0 ? 0 : start - AesBlockSize);
            byte[] iv = headerIv;
            if (start != 0)
            {
                iv = new byte[AesBlockSize];
                if (ReadExactly(source, iv, AesBlockSize) != AesBlockSize)
                {
                    throw new EndOfStreamException($"Encrypted section ended before chunk {start}.");
                }
            }

            using var aes = Aes.Create();
            aes.Mode = CipherMode.CBC;
            aes.Padding = last ? PaddingMode.PKCS7 : PaddingMode.None;
            using ICryptoTransform decryptor = aes.CreateDecryptor(key, iv);

            int consumed = 0;
            int written = 0;
            while (consumed < count)
            {
                ct.ThrowIfCancellationRequested();
                int want = Math.Min(ParallelDecryptReadSize, count - consumed);
                if (ReadExactly(source, buffer, want) != want)
                {
                    throw new EndOfStreamException($"Encrypted section ended inside chunk {start}.");
                }
                written += decryptor.TransformBlock(buffer, 0, want, plain, start + written);
                consumed += want;
                Interlocked.Add(ref decrypted[0], want);
            }

            byte[] tail = decryptor.TransformFinalBlock(buffer, 0, 0);
            Buffer.BlockCopy(tail, 0, plain, start + written, tail.Length);
            return written + tail.Length;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <summary>
    /// Read-only window over a stream. CryptoStream drains its source to EOF, so a section that is
    /// not the last thing in the file has to report its own end or the decryptor keeps chewing.
    /// </summary>
    private sealed class BoundedReadStream : Stream
    {
        private readonly Stream inner;
        private long remaining;

        public BoundedReadStream(Stream inner, long length)
        {
            this.inner = inner;
            remaining = length;
        }

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override int Read(byte[] buffer, int offset, int count)
        {
            if (remaining <= 0) return 0;
            int toRead = (int)Math.Min(count, remaining);
            int read = inner.Read(buffer, offset, toRead);
            remaining -= read;
            return read;
        }

        public override async Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            if (remaining <= 0) return 0;
            int toRead = (int)Math.Min(count, remaining);
            int read = await inner.ReadAsync(buffer.AsMemory(offset, toRead), cancellationToken);
            remaining -= read;
            return read;
        }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (remaining <= 0) return 0;
            int toRead = (int)Math.Min(buffer.Length, remaining);
            int read = await inner.ReadAsync(buffer.Slice(0, toRead), cancellationToken);
            remaining -= read;
            return read;
        }
    }
    public static async Task<byte[]> EncryptToBytesAsync(string UniqueID, BasisPassword password, byte[] data, BasisProgressReport reportProgress)
    {
        reportProgress?.ReportProgress(UniqueID, 0, ProgressInitEncryption);

        int bufferSize = CalculateBufferSize(data.Length);

        byte[] salt = new byte[SaltSize];
        byte[] iv = new byte[IvSize];
        using (var rng = RandomNumberGenerator.Create())
        {
            rng.GetBytes(salt);
            rng.GetBytes(iv);
        }

        byte[] keyBytes = DeriveKeyPbkdf2Sha1(password.VP, salt, IterationSize, KeySize);

        using var aes = Aes.Create();
        aes.Key = keyBytes;
        aes.IV = iv;

        using var msOut = new MemoryStream();
        reportProgress?.ReportProgress(UniqueID, 5, "Writing Salt & IV");
        await msOut.WriteAsync(salt, 0, salt.Length);
        await msOut.WriteAsync(iv, 0, iv.Length);

        using var cryptoStream = new CryptoStream(msOut, aes.CreateEncryptor(), CryptoStreamMode.Write);

        // Rent buffer
        byte[] buffer = ArrayPool<byte>.Shared.Rent(bufferSize);
        try
        {
            long totalRead = 0;
            long totalLength = data.Length;

            int bytesRead;
            float lastReportedProgress = 0;

            using var msIn = new MemoryStream(data, writable: false);
            while ((bytesRead = await msIn.ReadAsync(buffer.AsMemory(0, bufferSize))) > 0)
            {
                await cryptoStream.WriteAsync(buffer.AsMemory(0, bytesRead));
                totalRead += bytesRead;

                float progress = (float)totalRead / totalLength * 90f + 5f;
                if (progress - lastReportedProgress >= 1)
                {
                    reportProgress?.ReportProgress(UniqueID, progress, ProgressWritingData);
                    lastReportedProgress = progress;
                }
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }

        cryptoStream.FlushFinalBlock();

        reportProgress?.ReportProgress(UniqueID, 100, ProgressEncryptionComplete);

        return msOut.ToArray();
    }
}
