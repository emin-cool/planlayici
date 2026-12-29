using System.IO;
using System.Windows;
using Microsoft.Win32;
using Planlayici.Core;

namespace Planlayici.App;

/// <summary>Windows'un dosya pencereleri.</summary>
internal sealed class FilePicker(Func<Window> owner) : IFilePicker
{
    public Task<string?> OpenAsync(string title, string kind, IReadOnlyList<string> extensions, string? folder = null) => Show(new OpenFileDialog
    {
        Title = title,
        Filter = Filter(kind, extensions),
        InitialDirectory = Directory.Exists(folder) ? folder : "",
    });

    public Task<string?> SaveAsync(string title, string name, string kind, string extension) => Show(new SaveFileDialog
    {
        Title = title,
        FileName = name,
        DefaultExt = extension,
        Filter = Filter(kind, [extension]),
    });

    private static string Filter(string kind, IEnumerable<string> extensions) =>
        $"{kind}|{string.Join(';', extensions.Select(e => "*." + e))}|{L.T("Tüm dosyalar")}|*.*";

    private Task<string?> Show(FileDialog dialog) =>
        Task.FromResult(dialog.ShowDialog(owner()) == true ? dialog.FileName : null);
}
