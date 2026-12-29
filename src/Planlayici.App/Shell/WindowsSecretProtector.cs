using System.Security.Cryptography;
using System.Text;
using Planlayici.Core;

namespace Planlayici.App;

/// <summary>Windows'un kullanıcı hesabına bağlı koruması (DPAPI); dosya başka hesapta ya da bilgisayarda açılmaz.</summary>
internal sealed class WindowsSecretProtector : ISecretProtector
{
    private static readonly byte[] Purpose = Encoding.UTF8.GetBytes("Planlayici/Google");

    public byte[] Protect(byte[] data) => ProtectedData.Protect(data, Purpose, DataProtectionScope.CurrentUser);

    public byte[] Unprotect(byte[] data) => ProtectedData.Unprotect(data, Purpose, DataProtectionScope.CurrentUser);
}
