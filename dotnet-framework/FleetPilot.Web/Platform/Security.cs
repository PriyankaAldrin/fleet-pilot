using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Org.BouncyCastle.Crypto;
using Org.BouncyCastle.Crypto.Engines;
using Org.BouncyCastle.Crypto.Modes;
using Org.BouncyCastle.Crypto.Parameters;

namespace FleetPilot.Web.Platform
{
    /// <summary>AES-256-GCM. The result is base64 of nonce + tag + ciphertext, the same as the .NET 8 version writes.</summary>
    public static class Secrets
    {
        private const int NonceSize = 12;
        private const int TagSize = 16;

        public static string Protect(string plain)
        {
            var nonce = RandomBytes(NonceSize);
            var sealedData = Run(true, nonce, Encoding.UTF8.GetBytes(plain)); // ciphertext + tag
            var cipherLength = sealedData.Length - TagSize;
            var output = new byte[NonceSize + sealedData.Length];
            Buffer.BlockCopy(nonce, 0, output, 0, NonceSize);
            Buffer.BlockCopy(sealedData, cipherLength, output, NonceSize, TagSize);
            Buffer.BlockCopy(sealedData, 0, output, NonceSize + TagSize, cipherLength);
            return Convert.ToBase64String(output);
        }

        public static string Unprotect(string cipher)
        {
            var input = Convert.FromBase64String(cipher);
            var nonce = input.Take(NonceSize).ToArray();
            var sealedData = input.Skip(NonceSize + TagSize).Concat(input.Skip(NonceSize).Take(TagSize)).ToArray();
            try
            {
                return Encoding.UTF8.GetString(Run(false, nonce, sealedData));
            }
            catch (InvalidCipherTextException)
            {
                throw AppError.Rule("This client's connection was saved with a different EncryptionKey. Put the old key back in Web.config, or enter the connection again.");
            }
        }

        public static byte[] RandomBytes(int count)
        {
            var bytes = new byte[count];
            using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(bytes);
            return bytes;
        }

        private static byte[] Run(bool encrypt, byte[] nonce, byte[] data)
        {
            byte[] key;
            using (var sha = SHA256.Create()) key = sha.ComputeHash(Encoding.UTF8.GetBytes(Settings.EncryptionKey));
            var gcm = new GcmBlockCipher(new AesEngine());
            gcm.Init(encrypt, new AeadParameters(new KeyParameter(key), TagSize * 8, nonce));
            var output = new byte[gcm.GetOutputSize(data.Length)];
            var written = gcm.ProcessBytes(data, 0, data.Length, output, 0);
            gcm.DoFinal(output, written);
            return output;
        }
    }

    public static class Tokens
    {
        public static string Create(int bytes) =>
            Convert.ToBase64String(Secrets.RandomBytes(bytes)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

        public static string Hash(string token)
        {
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(token.Trim()))).Replace("-", "");
        }
    }

    public static class Passwords
    {
        public static string Hash(string password) => BCrypt.Net.BCrypt.HashPassword(password, 11);

        public static bool Verify(string password, string hash)
        {
            if (string.IsNullOrEmpty(hash)) return false; // no password set yet
            try { return BCrypt.Net.BCrypt.Verify(password ?? "", hash); }
            catch (BCrypt.Net.SaltParseException) { return false; }
        }

        public static void EnsureStrong(string password)
        {
            if (password == null || password.Length < 8 || password.Length > 72 || !password.Any(char.IsLetter) || !password.Any(char.IsDigit))
                throw AppError.Rule("Passwords need at least 8 characters with a letter and a number.");
        }
    }

    /// <summary>Slows down password guessing: a fixed number of sign ins per address each minute.</summary>
    public static class LoginLimiter
    {
        private static readonly Dictionary<string, int> Counts = new Dictionary<string, int>();
        private static DateTime _window;

        public static bool Allow(string address)
        {
            lock (Counts)
            {
                var now = DateTime.UtcNow;
                if (now - _window >= TimeSpan.FromMinutes(1))
                {
                    Counts.Clear();
                    _window = now;
                }
                Counts.TryGetValue(address ?? "", out var n);
                Counts[address ?? ""] = n + 1;
                return n < Settings.LoginsPerMinute;
            }
        }
    }
}
