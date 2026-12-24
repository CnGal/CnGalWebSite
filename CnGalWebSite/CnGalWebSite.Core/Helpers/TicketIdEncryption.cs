using System;
using System.Buffers.Text;
using CnGalWebSite.Core.Configuration;
using System.Security.Cryptography;
using System.Text;

namespace CnGalWebSite.Core.Helpers
{
    /// <summary>
    /// 票根ID加密与访问令牌签名工具类。
    /// 新版本使用 AES-256-GCM 认证加密票根 ID、HMAC-SHA256 签名访问令牌；
    /// 为兼容线上历史已发出的票根链接，解密路径支持受开关控制的旧版 AES-CBC 回退。
    /// </summary>
    public sealed class TicketIdEncryption
    {
        private const string Version2Prefix = "v2.";
        private const int NonceSize = 12;
        private const int TagSize = 16;

        // 历史版本硬编码密钥，仅用于兼容解密线上既有链接（当 AllowLegacyFallback = true 时）
        private static readonly byte[] LegacyEncryptionKeyBytes = DeriveKeyBytes("CnGalExpoTicket2024SecretKey!@#");

        private readonly byte[] _encryptionKeyBytes;
        private readonly byte[] _tokenSigningKeyBytes;
        private readonly bool _allowLegacyFallback;

        /// <summary>
        /// 旧密钥只允许读取历史链接，未配置独立密钥时禁用 v2。
        /// </summary>
        public TicketIdEncryption(string encryptionKey, bool allowLegacyFallback = true)
        {
            _allowLegacyFallback = allowLegacyFallback;
            if (string.IsNullOrWhiteSpace(encryptionKey))
                return;

            var key = DeriveKeyBytes(encryptionKey);
            if (CryptographicOperations.FixedTimeEquals(key, LegacyEncryptionKeyBytes))
                return;

            _encryptionKeyBytes = key;
            _tokenSigningKeyBytes = DeriveSubKey(key, "ticket-token-signing-v2");
        }

        private static byte[] DeriveKeyBytes(string keyString)
        {
            var keyBytes = Encoding.UTF8.GetBytes(keyString);
            if (keyBytes.Length < 32)
            {
                return SHA256.HashData(keyBytes);
            }

            if (keyBytes.Length > 32)
            {
                var result = new byte[32];
                Array.Copy(keyBytes, result, 32);
                return result;
            }

            return keyBytes;
        }

        private static byte[] DeriveSubKey(byte[] masterKey, string purpose)
        {
            return HMACSHA256.HashData(masterKey, Encoding.UTF8.GetBytes(purpose));
        }

        /// <summary>
        /// 使用 AES-256-GCM 认证加密票根ID（v2 格式）
        /// </summary>
        public string EncryptTicketId(long ticketId)
        {
            if (_encryptionKeyBytes is null)
                throw new ConfigurationException("ExpoTicket:EncryptionKey");

            var plainTextBytes = Encoding.UTF8.GetBytes(ticketId.ToString());
            var nonce = RandomNumberGenerator.GetBytes(NonceSize);
            var cipherBytes = new byte[plainTextBytes.Length];
            var tag = new byte[TagSize];

            using (var aesGcm = new AesGcm(_encryptionKeyBytes, TagSize))
            {
                aesGcm.Encrypt(nonce, plainTextBytes, cipherBytes, tag);
            }

            var payload = new byte[NonceSize + TagSize + cipherBytes.Length];
            Buffer.BlockCopy(nonce, 0, payload, 0, NonceSize);
            Buffer.BlockCopy(tag, 0, payload, NonceSize, TagSize);
            Buffer.BlockCopy(cipherBytes, 0, payload, NonceSize + TagSize, cipherBytes.Length);

            return Version2Prefix + Base64Url.EncodeToString(payload);
        }

        /// <summary>
        /// 解密票根ID；优先按 v2 AES-GCM 认证解密，若开启兼容开关则回退支持历史 AES-CBC 链接。
        /// </summary>
        public long DecryptTicketId(string encryptedTicketId)
        {
            if (string.IsNullOrWhiteSpace(encryptedTicketId))
            {
                return 0;
            }

            if (encryptedTicketId.StartsWith(Version2Prefix, StringComparison.Ordinal))
            {
                return _encryptionKeyBytes is null ? 0 : TryDecryptV2(encryptedTicketId.AsSpan(Version2Prefix.Length));
            }

            return _allowLegacyFallback ? TryDecryptLegacy(encryptedTicketId) : 0;
        }

        private long TryDecryptV2(ReadOnlySpan<char> encodedPayload)
        {
            try
            {
                var payload = Base64Url.DecodeFromChars(encodedPayload);
                if (payload.Length <= NonceSize + TagSize)
                {
                    return 0;
                }

                var nonce = payload.AsSpan(0, NonceSize);
                var tag = payload.AsSpan(NonceSize, TagSize);
                var cipherBytes = payload.AsSpan(NonceSize + TagSize);
                var plainBytes = new byte[cipherBytes.Length];

                using (var aesGcm = new AesGcm(_encryptionKeyBytes, TagSize))
                {
                    aesGcm.Decrypt(nonce, cipherBytes, tag, plainBytes);
                }

                var decryptedText = Encoding.UTF8.GetString(plainBytes);
                return long.TryParse(decryptedText, out var ticketId) && ticketId > 0 ? ticketId : 0;
            }
            catch (Exception ex) when (ex is FormatException or CryptographicException or ArgumentException)
            {
                return 0;
            }
        }

        private static long TryDecryptLegacy(string encryptedTicketId)
        {
            try
            {
                var encryptedBytes = Convert.FromBase64String(encryptedTicketId);
                using var aes = Aes.Create();
                var ivLength = aes.BlockSize / 8;
                if (encryptedBytes.Length <= ivLength)
                {
                    return 0;
                }

                aes.Key = LegacyEncryptionKeyBytes;
                aes.Mode = CipherMode.CBC;
                aes.Padding = PaddingMode.PKCS7;

                var iv = new byte[ivLength];
                var cipherBytes = new byte[encryptedBytes.Length - ivLength];
                Buffer.BlockCopy(encryptedBytes, 0, iv, 0, ivLength);
                Buffer.BlockCopy(encryptedBytes, ivLength, cipherBytes, 0, cipherBytes.Length);
                aes.IV = iv;

                using var decryptor = aes.CreateDecryptor();
                var decryptedBytes = decryptor.TransformFinalBlock(cipherBytes, 0, cipherBytes.Length);
                var decryptedText = Encoding.UTF8.GetString(decryptedBytes);
                return long.TryParse(decryptedText, out var ticketId) && ticketId > 0 ? ticketId : 0;
            }
            catch (Exception ex) when (ex is FormatException or CryptographicException or ArgumentException)
            {
                return 0;
            }
        }

        /// <summary>
        /// 生成带 HMAC-SHA256 签名的票根访问令牌（防伪造、限时有效）
        /// </summary>
        public string GenerateTicketToken(long ticketId, long activityId)
        {
            if (_tokenSigningKeyBytes is null)
                throw new ConfigurationException("ExpoTicket:EncryptionKey");

            var combined = $"{ticketId}:{activityId}:{DateTime.UtcNow.Ticks}";
            var payloadBytes = Encoding.UTF8.GetBytes(combined);
            var signatureBytes = HMACSHA256.HashData(_tokenSigningKeyBytes, payloadBytes);
            return $"{Version2Prefix}{Base64Url.EncodeToString(payloadBytes)}.{Base64Url.EncodeToString(signatureBytes)}";
        }

        /// <summary>
        /// 验证带 HMAC-SHA256 签名的票根访问令牌
        /// </summary>
        public bool ValidateTicketToken(string token, long ticketId, long activityId, int maxAgeMinutes = 60)
        {
            if (_tokenSigningKeyBytes is null || string.IsNullOrWhiteSpace(token) || !token.StartsWith(Version2Prefix, StringComparison.Ordinal))
            {
                return false;
            }

            try
            {
                var body = token.AsSpan(Version2Prefix.Length);
                var dotIndex = body.IndexOf('.');
                if (dotIndex <= 0 || dotIndex >= body.Length - 1)
                {
                    return false;
                }

                var payloadBytes = Base64Url.DecodeFromChars(body[..dotIndex]);
                var providedSignature = Base64Url.DecodeFromChars(body[(dotIndex + 1)..]);
                var expectedSignature = HMACSHA256.HashData(_tokenSigningKeyBytes, payloadBytes);

                if (!CryptographicOperations.FixedTimeEquals(providedSignature, expectedSignature))
                {
                    return false;
                }

                var combined = Encoding.UTF8.GetString(payloadBytes);
                var parts = combined.Split(':');
                if (parts.Length != 3)
                {
                    return false;
                }

                if (!long.TryParse(parts[0], out var tokenTicketId) || tokenTicketId != ticketId)
                {
                    return false;
                }

                if (!long.TryParse(parts[1], out var tokenActivityId) || tokenActivityId != activityId)
                {
                    return false;
                }

                if (!long.TryParse(parts[2], out var ticks))
                {
                    return false;
                }

                var tokenTime = new DateTime(ticks, DateTimeKind.Utc);
                var age = DateTime.UtcNow - tokenTime;
                return age >= TimeSpan.Zero && age <= TimeSpan.FromMinutes(maxAgeMinutes);
            }
            catch (Exception ex) when (ex is FormatException or ArgumentException or ArgumentOutOfRangeException)
            {
                return false;
            }
        }
    }
}
