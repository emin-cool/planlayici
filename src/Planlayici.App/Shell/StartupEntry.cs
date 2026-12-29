using System.IO;
using System.Security;
using Microsoft.Win32;

namespace Planlayici.App;

/// <summary>"Windows ile başlat". Testler gerçek kayıt defterine dokunmadan başka bir uygulama verir.</summary>
public interface IStartupEntry
{
    bool IsEnabled { get; }

    /// <summary>Windows izin vermezse false.</summary>
    bool TrySet(bool enabled);
}

/// <summary>Yalnız bu kullanıcının açılış listesi; yönetici izni gerekmez.</summary>
public sealed class RunKeyStartup(string executable) : IStartupEntry
{
    private const string KeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "Planlayici";

    private string Command => $"\"{executable}\" {AppShell.TrayArgument}";

    public bool IsEnabled
    {
        get
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(KeyPath);
                return string.Equals(key?.GetValue(ValueName) as string, Command, StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception e) when (e is SecurityException or UnauthorizedAccessException or IOException)
            {
                return false;
            }
        }
    }

    public bool TrySet(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(KeyPath);
            if (enabled)
            {
                key.SetValue(ValueName, Command);
            }
            else
            {
                key.DeleteValue(ValueName, throwOnMissingValue: false);
            }

            return true;
        }
        catch (Exception e) when (e is SecurityException or UnauthorizedAccessException or IOException)
        {
            return false;
        }
    }
}
