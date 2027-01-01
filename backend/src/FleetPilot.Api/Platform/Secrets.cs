using System.Security.Cryptography;
using System.Text;
using FleetPilot.Api.Options;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace FleetPilot.Api.Platform;

public interface ISecretProtector
{
    string Protect(string plain);
    string Unprotect(string cipher);
}

/// <summary>AES-256-GCM. Output is base64 of nonce + tag + ciphertext.</summary>
public sealed class AesSecretProtector(IOptions<MasterOptions> options) : ISecretProtector
{
    private const int NonceSize = 12;
    private const int TagSize = 16;
    private readonly byte[] _key = SHA256.HashData(Encoding.UTF8.GetBytes(options.Value.EncryptionKey));

    public string Protect(string plain)
    {
        var data = Encoding.UTF8.GetBytes(plain);
        var output = new byte[NonceSize + TagSize + data.Length];
        var nonce = output.AsSpan(0, NonceSize);
        RandomNumberGenerator.Fill(nonce);
        using var aes = new AesGcm(_key, TagSize);
        aes.Encrypt(nonce, data, output.AsSpan(NonceSize + TagSize), output.AsSpan(NonceSize, TagSize));
        return Convert.ToBase64String(output);
    }

    public string Unprotect(string cipher)
    {
        var input = Convert.FromBase64String(cipher);
        var plain = new byte[input.Length - NonceSize - TagSize];
        using var aes = new AesGcm(_key, TagSize);
        try
        {
            aes.Decrypt(input.AsSpan(0, NonceSize), input.AsSpan(NonceSize + TagSize), input.AsSpan(NonceSize, TagSize), plain);
        }
        catch (AuthenticationTagMismatchException ex)
        {
            throw new InvalidOperationException(
                "A client's connection could not be decrypted. Master:EncryptionKey is not the one it was saved with.", ex);
        }
        return Encoding.UTF8.GetString(plain);
    }
}

public static class ApiKeys
{
    public static string Create() => "fp_" + Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(32));
    public static string Hash(string key) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key.Trim())));
}
