using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using Planlayici.Core;

namespace Planlayici.Mac;

/// <summary>
/// Dosyaları AES-GCM ile şifreler; anahtar kullanıcının macOS Anahtar Zinciri'nde durur ve dosyaya hiç yazılmaz.
/// </summary>
[SupportedOSPlatform("macos")]
internal sealed class KeychainSecretProtector(string account = "Google") : ISecretProtector
{
    private const string Security = "/System/Library/Frameworks/Security.framework/Security";
    private const string CoreFoundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    private const int ItemNotFound = -25300;
    private const int NonceSize = 12;
    private const int TagSize = 16;

    private static readonly byte[] Service = Encoding.UTF8.GetBytes("Planlayici");
    private readonly byte[] _account = Encoding.UTF8.GetBytes(account);

    public byte[] Protect(byte[] data)
    {
        var result = new byte[NonceSize + TagSize + data.Length];
        var nonce = result.AsSpan(0, NonceSize);
        RandomNumberGenerator.Fill(nonce);
        using var aes = new AesGcm(ReadKey() ?? CreateKey(), TagSize);
        aes.Encrypt(nonce, data, result.AsSpan(NonceSize + TagSize), result.AsSpan(NonceSize, TagSize));
        return result;
    }

    public byte[] Unprotect(byte[] data)
    {
        if (data.Length < NonceSize + TagSize || ReadKey() is not { } key)
        {
            throw new CryptographicException("Şifreli veri ya da anahtar yok.");
        }

        var result = new byte[data.Length - NonceSize - TagSize];
        using var aes = new AesGcm(key, TagSize);
        aes.Decrypt(data.AsSpan(0, NonceSize), data.AsSpan(NonceSize + TagSize), data.AsSpan(NonceSize, TagSize), result);
        return result;
    }

    /// <summary>Anahtarı siler; yalnız testler kullanır.</summary>
    internal void Forget()
    {
        if (Find(out _, out _, out var item) == 0)
        {
            _ = SecKeychainItemDelete(item);
            CFRelease(item);
        }
    }

    private byte[]? ReadKey()
    {
        var status = Find(out var length, out var password, out var item);
        if (status == ItemNotFound)
        {
            return null;
        }

        Check(status);
        try
        {
            var key = new byte[length];
            Marshal.Copy(password, key, 0, key.Length);
            return key;
        }
        finally
        {
            _ = SecKeychainItemFreeContent(0, password);
            CFRelease(item);
        }
    }

    private byte[] CreateKey()
    {
        var key = RandomNumberGenerator.GetBytes(32);
        Check(SecKeychainAddGenericPassword(
            0, (uint)Service.Length, Service, (uint)_account.Length, _account, (uint)key.Length, key, 0));
        return key;
    }

    private int Find(out uint length, out nint password, out nint item) => SecKeychainFindGenericPassword(
        0, (uint)Service.Length, Service, (uint)_account.Length, _account, out length, out password, out item);

    private static void Check(int status)
    {
        if (status != 0)
        {
            throw new CryptographicException($"Anahtar Zinciri hatası: {status}");
        }
    }

    [DllImport(Security)]
    private static extern int SecKeychainAddGenericPassword(
        nint keychain, uint serviceLength, byte[] service, uint accountLength, byte[] account, uint passwordLength, byte[] password, nint item);

    [DllImport(Security)]
    private static extern int SecKeychainFindGenericPassword(
        nint keychain, uint serviceLength, byte[] service, uint accountLength, byte[] account, out uint passwordLength, out nint password, out nint item);

    [DllImport(Security)]
    private static extern int SecKeychainItemFreeContent(nint attributes, nint data);

    [DllImport(Security)]
    private static extern int SecKeychainItemDelete(nint item);

    [DllImport(CoreFoundation)]
    private static extern void CFRelease(nint item);
}
