using System.Threading.Tasks;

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
