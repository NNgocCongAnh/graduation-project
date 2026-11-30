using System;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

/// <summary>
/// Client Integrity and Cryptographic Request Signing for Unsolved Case Files.
/// Protects the Cloud API backend against unauthorized curl, Postman, and scraping.
/// Uses HMAC-SHA256 with dynamic nonces, UTC timestamp window, and XOR-obfuscated secrets.
/// </summary>
public static class ClientSecurity
{
    private const string CLIENT_ID = "UnsolvedCaseFiles-v1";

    // Multi-byte XOR mask for binary obfuscation
    private static readonly byte[] MASK = new byte[] { 0x64, 0xa6, 0x3b, 0x8b, 0x63, 0xa7, 0xda, 0xf8 };

    // Obfuscated secret key bytes (resists static memory/binary inspection)
    private static readonly byte[] OBFUSCATED_SECRET = new byte[] {
        0x3e, 0xf4, 0x43, 0xbc, 0x0b, 0xe0, 0xa0, 0xd5,
        0x34, 0x90, 0x63, 0xdc, 0x54, 0xf7, 0x99, 0xad,
        0x25, 0xf6, 0x49, 0xfb, 0x1b, 0x91, 0x90, 0x91,
        0x27, 0x94, 0x4f, 0xf8, 0x14, 0xd1, 0xae, 0xae,
        0x26, 0xdc, 0x0c, 0xfb, 0x50, 0xe5, 0xef, 0x92,
        0x1e, 0x90, 0x69, 0xff, 0x5a, 0xc9, 0xaf, 0xc8
    };

    /// <summary>
    /// Reconstruct shared secret in memory dynamically.
    /// </summary>
    private static string GetSecret()
    {
        byte[] deobfuscated = new byte[OBFUSCATED_SECRET.Length];
        for (int i = 0; i < OBFUSCATED_SECRET.Length; i++)
        {
            deobfuscated[i] = (byte)(OBFUSCATED_SECRET[i] ^ MASK[i % MASK.Length]);
        }
        return Encoding.UTF8.GetString(deobfuscated);
    }

    /// <summary>
    /// Sign an outgoing UnityWebRequest with HMAC-SHA256 and anti-replay headers.
    /// </summary>
    public static void SignRequest(UnityWebRequest request, string path, string body = "")
    {
        string method = request.method.ToUpperInvariant();
        string timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString();
        string nonce = Guid.NewGuid().ToString("N");

        // Compute SHA-256 hash of body (empty string produces standard empty sha256)
        byte[] bodyBytes = string.IsNullOrEmpty(body) ? new byte[0] : Encoding.UTF8.GetBytes(body);
        string bodyHash = ComputeSha256Hex(bodyBytes);

        // Canonical request path (exclude query strings to match request.url.path)
        string normalizedPath = path.Contains("?") ? path.Split('?')[0] : path;

        // Canonical request representation
        string canonical = $"{method}\n{normalizedPath}\n{timestamp}\n{nonce}\n{bodyHash}";

        // Compute HMAC-SHA256 signature
        string signature = ComputeHmacSha256(GetSecret(), canonical);

        // Attach security headers
        request.SetRequestHeader("X-Game-Client", CLIENT_ID);
        request.SetRequestHeader("X-Game-Timestamp", timestamp);
        request.SetRequestHeader("X-Game-Nonce", nonce);
        request.SetRequestHeader("X-Game-Signature", signature);
    }

    private static string ComputeSha256Hex(byte[] data)
    {
        using (SHA256 sha = SHA256.Create())
        {
            byte[] hash = sha.ComputeHash(data);
            return ToLowerHex(hash);
        }
    }

    private static string ComputeHmacSha256(string secret, string message)
    {
        byte[] keyBytes = Encoding.UTF8.GetBytes(secret);
        byte[] msgBytes = Encoding.UTF8.GetBytes(message);

        using (HMACSHA256 hmac = new HMACSHA256(keyBytes))
        {
            byte[] hash = hmac.ComputeHash(msgBytes);
            return ToLowerHex(hash);
        }
    }

    private static string ToLowerHex(byte[] bytes)
    {
        StringBuilder sb = new StringBuilder(bytes.Length * 2);
        for (int i = 0; i < bytes.Length; i++)
        {
            sb.Append(bytes[i].ToString("x2"));
        }
        return sb.ToString();
    }
}
