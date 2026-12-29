using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Planlayici.App;

namespace Planlayici.Mac;

/// <summary>Sistemin dosya pencereleri.</summary>
internal sealed class FilePicker(Func<TopLevel> owner) : IFilePicker
{
    public async Task<string?> OpenAsync(string title, string kind, IReadOnlyList<string> extensions, string? folder = null)
    {
        var storage = owner().StorageProvider;
        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title,
            FileTypeFilter = [Kind(kind, extensions)],
            SuggestedStartLocation = Directory.Exists(folder) ? await storage.TryGetFolderFromPathAsync(folder) : null,
        });
        return files.FirstOrDefault()?.TryGetLocalPath();
    }

    public async Task<string?> SaveAsync(string title, string name, string kind, string extension) =>
        (await owner().StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = title,
            SuggestedFileName = name,
            DefaultExtension = extension,
            FileTypeChoices = [Kind(kind, [extension])],
        }))?.TryGetLocalPath();

    private static FilePickerFileType Kind(string name, IEnumerable<string> extensions) =>
        new(name) { Patterns = extensions.Select(e => "*." + e).ToList() };
}
