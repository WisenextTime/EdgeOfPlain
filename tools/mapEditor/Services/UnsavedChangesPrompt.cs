using System.Threading.Tasks;
using Avalonia.Controls;
using EdgeOfPlain.MapEditor.Views;

namespace EdgeOfPlain.MapEditor.Services;

/// <summary>What the user chose when asked about unsaved edits.</summary>
public enum UnsavedChangesChoice
{
    Save,
    Discard,
    Cancel,
}

public interface IUnsavedChangesPrompt
{
    Task<UnsavedChangesChoice> AskAsync(string documentName, double uiScale = 1);
}

/// <summary>Shows the modal confirmation dialog owned by the main window.</summary>
public sealed class UnsavedChangesPrompt(Window owner) : IUnsavedChangesPrompt
{
    public async Task<UnsavedChangesChoice> AskAsync(string documentName, double uiScale = 1)
    {
        var dialog = new UnsavedChangesDialog(documentName, uiScale);
        await dialog.ShowDialog(owner);

        // Closing the dialog with its title-bar X leaves no explicit choice; treat that as Cancel.
        return dialog.Choice ?? UnsavedChangesChoice.Cancel;
    }
}
