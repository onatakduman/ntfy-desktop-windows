using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using NtfyDesktop.Models;
using NtfyDesktop.ViewModels;

namespace NtfyDesktop.Views;

/// <summary>"Connect an agent" dialog (see <see cref="AgentDialogViewModel"/>).</summary>
public sealed partial class AgentDialog : ContentDialog
{
    public AgentDialogViewModel ViewModel { get; }

    private bool _commit;

    public AgentDialog(Subscription? topic = null)
    {
        ViewModel = new AgentDialogViewModel(topic);
        InitializeComponent();
        PrimaryButtonClick += OnPrimaryButtonClick;
        SecondaryButtonClick += OnSecondaryButtonClick;
        Closed += OnClosed;
    }

    private void OnPrimaryButtonClick(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        // Validate only: subscribing changes the sidebar, which must wait until the
        // dialog is gone (see SubscribeDialog).
        if (ViewModel.Validate())
        {
            _commit = true;
        }
        else
        {
            args.Cancel = true;
        }
    }

    private async void OnSecondaryButtonClick(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        // "Send test" keeps the dialog open.
        args.Cancel = true;
        await ViewModel.SendTestAsync();
    }

    private async void OnClosed(ContentDialog sender, ContentDialogClosedEventArgs args)
    {
        if (_commit)
        {
            _commit = false;
            await ViewModel.CommitAsync();
        }
    }

    private void Copy_Click(object sender, RoutedEventArgs e) => ViewModel.CopySnippet();
}
