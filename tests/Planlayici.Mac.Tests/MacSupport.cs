using System.Security.Cryptography;
using Avalonia;
using Avalonia.Headless;
using Planlayici.Core;
using Planlayici.Mac.Tests;

[assembly: AvaloniaTestApplication(typeof(TestApp))]
[assembly: CollectionBehavior(DisableTestParallelization = true)] // Dil ve tema süreç genelindedir.

namespace Planlayici.Tests
{
    /// <summary>Ortak testler gerçek Anahtar Zinciri'ne yazmaz; o ayrıca denenir.</summary>
    internal static class TestSecrets
    {
        public static ISecretProtector Protector() => new Reversing();

        private sealed class Reversing : ISecretProtector
        {
            public byte[] Protect(byte[] data) => [42, .. data.Reverse()];

            public byte[] Unprotect(byte[] data) =>
                data is [42, .. var rest] ? rest.Reverse().ToArray() : throw new CryptographicException();
        }
    }
}

namespace Planlayici.Mac.Tests
{
    public static class TestApp
    {
        public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            .WithInterFont();
    }
}
