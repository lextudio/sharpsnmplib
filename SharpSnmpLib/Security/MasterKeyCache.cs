using System;
using System.Security.Cryptography;

namespace Lextm.SharpSnmpLib.Security
{
    /// <summary>
    /// Localizes keys as defined in RFC 3414 appendix A.2, and caches the master keys.
    /// </summary>
    /// <remarks>
    /// Anyone can send messages with new engine IDs, so those must not repeat the expensive 1 MB password expansion.
    /// Callers must synchronize access.
    /// </remarks>
    internal sealed class MasterKeyCache
    {
        private const int ExpandedLength = 1048576;

        private readonly Cache<string, byte[]> _cache = new(100);

        internal byte[] Localize(HashAlgorithm hash, byte[] password, byte[] engineId)
        {
            var name = BitConverter.ToString(password);
            if (!_cache.TryGetValue(name, out var masterKey))
            {
                masterKey = Expand(hash, password);
                _cache.Add(name, masterKey);
            }

            var buffer = new byte[(masterKey!.Length * 2) + engineId.Length];
            Buffer.BlockCopy(masterKey, 0, buffer, 0, masterKey.Length);
            Buffer.BlockCopy(engineId, 0, buffer, masterKey.Length, engineId.Length);
            Buffer.BlockCopy(masterKey, 0, buffer, masterKey.Length + engineId.Length, masterKey.Length);
            return hash.ComputeHash(buffer);
        }

        private static byte[] Expand(HashAlgorithm hash, byte[] password)
        {
            var buffer = new byte[ExpandedLength];
            for (var i = 0; i < buffer.Length; i++)
            {
                buffer[i] = password[i % password.Length];
            }

            return hash.ComputeHash(buffer);
        }
    }
}
