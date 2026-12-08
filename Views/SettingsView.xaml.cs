using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using NtfyDesktop.Models;
using NtfyDesktop.Services;
using NtfyDesktop.ViewModels;

namespace NtfyDesktop.Views;

/// <summary>
/// The settings pane shown in the content area (server default, notifications,
/// tray, theme, history, subscribed topics, and authentication).
/// </summary>
public sealed partial class SettingsView : UserControl
{
    public SettingsPageViewModel ViewModel { get; } = new();

    public SettingsView()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            ViewModel.RefreshNotificationPermission();
            App.Window.Activated += Window_Activated;
        };
        Unloaded += (_, _) => App.Window.Activated -= Window_Activated;
    }

    private void Window_Activated(object sender, WindowActivatedEventArgs args)
    {
        if (args.WindowActivationState != WindowActivationState.Deactivated)
        {
            ViewModel.RefreshNotificationPermission();
        }
    }

    private async void AddSound_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var picker = new Windows.Storage.Pickers.FileOpenPicker
            {
                SuggestedStartLocation = Windows.Storage.Pickers.PickerLocationId.MusicLibrary,
            };
            foreach (var ext in SoundLibrary.Extensions)
            {
                picker.FileTypeFilter.Add(ext);
            }
            // Pickers in a desktop app need the owner window.
            WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(App.Window));
            if (await picker.PickSingleFileAsync() is { } file)
            {
                await ViewModel.AddCustomSoundAsync(file);
            }
        }
        catch (System.Exception ex)
        {
            ViewModel.SoundError = Loc.F("Sound_ErrorImport", ex.Message);
        }
    }

    private void PreviewCustomSound_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is CustomSound sound)
        {
            ViewModel.PreviewCustomSound(sound);
        }
    }

    private void RemoveCustomSound_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is CustomSound sound)
        {
            ViewModel.RemoveCustomSound(sound);
        }
    }

    private async void OpenNotificationSettings_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            await Windows.System.Launcher.LaunchUriAsync(new System.Uri("ms-settings:notifications"));
        }
        catch (System.Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Opening notification settings failed: {ex.Message}");
        }
    }

    private void Unsubscribe_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: Subscription sub })
        {
            ViewModel.UnsubscribeCommand.Execute(sub);
        }
    }

    private void RemoveCredential_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: ServerCredential cred })
        {
            ViewModel.RemoveCredentialCommand.Execute(cred);
        }
    }

    private async void AddCredential_Click(object sender, RoutedEventArgs e)
    {
        ViewModel.BeginAddCredentialCommand.Execute(null);
        await new CredentialDialog(ViewModel) { XamlRoot = XamlRoot }.ShowAsync();
    }

    private async void EditCredential_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: ServerCredential cred })
        {
            ViewModel.EditCredentialCommand.Execute(cred);
            await new CredentialDialog(ViewModel) { XamlRoot = XamlRoot }.ShowAsync();
        }
    }
}
