using System.Threading.Tasks;
using Avalonia.Controls;
using EdgeOfPlain.MapEditor.ViewModels;

namespace EdgeOfPlain.MapEditor.Views;

public partial class MainWindow : Window
{
    private bool _closeConfirmed;
    private bool _closeRequestInFlight;

    public MainWindow()
    {
        InitializeComponent();
    }

    protected override async void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);

        if (e.Cancel || _closeConfirmed
            || DataContext is not MainViewModel viewModel
            || !viewModel.HasUnsavedChanges)
        {
            return;
        }

        e.Cancel = true;
        if (_closeRequestInFlight)
        {
            return;
        }

        _closeRequestInFlight = true;
        try
        {
            if (await viewModel.ConfirmCloseAsync())
            {
                _closeConfirmed = true;
                Close();
            }
        }
        finally
        {
            _closeRequestInFlight = false;
        }
    }
}
