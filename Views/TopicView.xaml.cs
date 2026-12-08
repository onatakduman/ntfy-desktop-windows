using System;
using System.Diagnostics;
using System.Linq;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using NtfyDesktop.Models;
using NtfyDesktop.Services;
using NtfyDesktop.ViewModels;
using Windows.ApplicationModel.DataTransfer;
using Windows.System;

namespace NtfyDesktop.Views;

/// <summary>
/// The main pane: top app bar of topic actions, the chronological notification
/// feed for the selected topic (rich cards), and a quick-publish compose bar at
/// the bottom. Mirrors the ntfy web app's content area.
/// </summary>
public sealed partial class TopicView : UserControl
{
    public MainViewModel ViewModel => App.Main;

    public TopicView()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            ViewModel.ScrollToNewestRequested += ScrollToNewest;
            if (ViewModel.CurrentMessages.Count > 0)
            {
                ScrollToNewest(App.Settings.NewestFirst
                    ? ViewModel.CurrentMessages[0]
                    : ViewModel.CurrentMessages[^1]);
            }
        };
        Unloaded += (_, _) => ViewModel.ScrollToNewestRequested -= ScrollToNewest;
    }

    /// <summary>Keeps the newest message in view (top or bottom, per Settings › Message order).</summary>
    private void ScrollToNewest(NtfyMessage message)
    {
        // Let the list realize the rebuilt items first.
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            if (ViewModel.CurrentMessages.Contains(message))
            {
                MessagesList.ScrollIntoView(message);
            }
        });
    }

    // --- Top app bar actions ---

    private async void Mute_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.SelectedSubscription is { } sub)
        {
            await App.Subscriptions.SetMutedAsync(sub, !sub.IsMuted);
            ViewModel.RefreshToolbar();
        }
    }

    private void Clear_Click(object sender, RoutedEventArgs e) => ViewModel.ClearCurrent();

    private async void SubscribeEmpty_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SubscribeDialog { XamlRoot = XamlRoot };
        await dialog.ShowAsync();
    }

    private void CopyExample_Click(object sender, RoutedEventArgs e) =>
        CopyToClipboard(ViewModel.ExampleCommand);

    // --- Message card interactions ---

    /// <summary>Renders a Markdown message body into the TextBlock once it's realized.</summary>
    private void MarkdownBody_Loaded(object sender, RoutedEventArgs e)
    {
        if (sender is TextBlock tb && tb.DataContext is NtfyMessage msg)
        {
            MarkdownRenderer.Render(tb, msg.DisplayBody);
        }
    }

    private void Attachment_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: NtfyMessage { AttachmentUri: { } uri } })
        {
            OpenUrl(uri.ToString());
        }
    }

    private async void Action_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: NtfyAction action })
        {
            return;
        }

        try
        {
            // The button's DataContext is the action; find the message that owns it
            // (needed for "clear", which removes the message's toast).
            var message = App.Subscriptions.Messages.FirstOrDefault(m => m.Actions?.Contains(action) == true);
            await ActionRunner.RunAsync(message, action);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Action failed: {ex.Message}");
        }
    }

    private void DeleteMessage_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: NtfyMessage msg })
        {
            App.Subscriptions.DeleteMessage(msg);
        }
    }

    // --- Compose bar ---

    private void ComposeBox_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        // Enter sends; Shift+Enter is not handled (single-line box).
        if (e.Key == VirtualKey.Enter)
        {
            var shift = (Microsoft.UI.Input.InputKeyboardSource
                .GetKeyStateForCurrentThread(VirtualKey.Shift) &
                Windows.UI.Core.CoreVirtualKeyStates.Down) != 0;
            if (!shift && ViewModel.SendComposeCommand.CanExecute(null))
            {
                e.Handled = true;
                ViewModel.SendComposeCommand.Execute(null);
            }
        }
    }

    // --- Helpers ---

    private static void CopyToClipboard(string text)
    {
        try
        {
            var data = new DataPackage();
            data.SetText(text);
            Clipboard.SetContent(data);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Clipboard copy failed: {ex.Message}");
        }
    }

    private static void OpenUrl(string url) => UrlLauncher.Open(url);
}
