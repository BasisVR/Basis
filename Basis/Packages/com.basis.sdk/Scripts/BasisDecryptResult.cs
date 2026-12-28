using System;

public static partial class BasisEncryptionWrapper
{
    public readonly struct BasisDecryptResult
    {
        public readonly bool Success;
        public readonly byte[] Data;
        /// <summary>How many bytes of <see cref="Data"/> are the payload; more than that only when the caller asked for room.</summary>
        public readonly int Length;
        public readonly BasisDecryptError Error;
        public readonly string Message;
        public readonly Exception Exception;

        private BasisDecryptResult(bool success, byte[] data, int length, BasisDecryptError error, string message, Exception ex)
        {
            Success = success;
            Data = data;
            Length = length;
            Error = error;
            Message = message;
            Exception = ex;
        }

        public static BasisDecryptResult Ok(byte[] data) =>
            Ok(data, data == null ? 0 : data.Length);

        public static BasisDecryptResult Ok(byte[] data, int length) =>
            new BasisDecryptResult(true, data, length, BasisDecryptError.None, null, null);

        public static BasisDecryptResult Fail(BasisDecryptError error, string message, Exception ex = null) =>
            new BasisDecryptResult(false, null, 0, error, message, ex);
    }
}
