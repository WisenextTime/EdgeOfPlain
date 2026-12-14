using System;
using System.IO;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Input;

namespace EdgeOfPlain.MapEditor.ViewModels;

/// <summary>One entry of the start page's recent-map list.</summary>
public sealed class RecentMapEntry(string filePath, Func<Task> openAction)
{
    public string FilePath { get; } = filePath;

    public string FileName { get; } = Path.GetFileName(filePath);

    public string Folder { get; } = Path.GetDirectoryName(filePath) ?? string.Empty;

    public IAsyncRelayCommand OpenCommand { get; } = new AsyncRelayCommand(openAction);
}
