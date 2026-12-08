using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NtfyDesktop.Models;
using NtfyDesktop.Services;

namespace NtfyDesktop.ViewModels;

/// <summary>
/// "Connect an agent": gives coding agents (Claude Code, Codex) or any script a topic
/// to publish to, with a ready-to-paste setup snippet that works on Windows.
/// </summary>
public partial class AgentDialogViewModel : ObservableObject
{
    private static readonly Regex ValidTopic = new("^[-_A-Za-z0-9]{1,64}$", RegexOptions.CultureInvariant);

    private readonly Subscription? _fixed;
    private readonly List<string> _servers = new();
    private long? _testSentAt;

    public AgentDialogViewModel(Subscription? topic)
    {
        _fixed = topic;
        AddServer(App.Settings.DefaultServerUrl);
        foreach (var s in App.Subscriptions.Subscriptions)
        {
            AddServer(s.ServerUrl);
        }
        foreach (var c in App.Settings.Credentials)
        {
            AddServer(c.ServerUrl);
        }
        AddServer("https://ntfy.sh");
        ServerLabels = _servers.Select(HostLabel).ToList();

        Topic = topic?.Topic ?? NewTopicName();
        UpdateSnippet();
    }

    public bool HasFixedTopic => _fixed is not null;

    public bool CanChooseTopic => _fixed is null;

    public string FixedTopicText => _fixed is null ? string.Empty : $"{_fixed.DisplayLabel} · {HostLabel(_fixed.ServerUrl)}";

    public List<string> ServerLabels { get; }

    public List<string> AgentNames { get; } = new() { "Claude Code", "Codex", Loc.S("Agent_Other") };

    [ObservableProperty]
    public partial int SelectedServerIndex { get; set; }

    [ObservableProperty]
    public partial string Topic { get; set; } = string.Empty;

    /// <summary>0 = Claude Code, 1 = Codex, 2 = other scripts.</summary>
    [ObservableProperty]
    public partial int AgentIndex { get; set; }

    [ObservableProperty]
    public partial string Snippet { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Instructions { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool ShowAuthNote { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatus))]
    public partial string? Status { get; set; }

    [ObservableProperty]
    public partial bool StatusIsError { get; set; }

    public bool HasStatus => !string.IsNullOrEmpty(Status);

    partial void OnSelectedServerIndexChanged(int value) => UpdateSnippet();

    partial void OnTopicChanged(string value) => UpdateSnippet();

    partial void OnAgentIndexChanged(int value) => UpdateSnippet();

    private string ServerUrl =>
        _fixed?.ServerUrl ?? (SelectedServerIndex >= 0 && SelectedServerIndex < _servers.Count
            ? _servers[SelectedServerIndex]
            : "https://ntfy.sh");

    private string TrimmedTopic => (Topic ?? string.Empty).Trim();

    public bool TopicIsValid => ValidTopic.IsMatch(TrimmedTopic);

    private string TopicUrl => $"{ServerUrl.TrimEnd('/')}/{TrimmedTopic}";

    [RelayCommand]
    private void GenerateTopic() => Topic = NewTopicName();

    private static string NewTopicName()
    {
        const string alphabet = "abcdefghijklmnopqrstuvwxyz0123456789";
        var chars = new char[10];
        for (var i = 0; i < chars.Length; i++)
        {
            chars[i] = alphabet[Random.Shared.Next(alphabet.Length)];
        }
        return "agent-" + new string(chars);
    }

    private void UpdateSnippet()
    {
        var auth = App.Subscriptions.AuthorizationFor(ServerUrl, TrimmedTopic);
        ShowAuthNote = auth is not null;
        switch (AgentIndex)
        {
            case 0:
                Instructions = Loc.S("Agent_InstructionsClaude");
                Snippet = ClaudeCodeSnippet(auth);
                break;
            case 1:
                Instructions = Loc.S("Agent_InstructionsCodex");
                Snippet = CodexSnippet(auth);
                break;
            default:
                Instructions = Loc.S("Agent_InstructionsOther");
                Snippet = Curl("curl.exe", title: null, priority: null, tags: "white_check_mark", auth, "Done");
                break;
        }
    }

    /// <summary>A curl command line with double-quoted arguments (bash, PowerShell and cmd).</summary>
    private string Curl(string curl, string? title, string? priority, string? tags, string? auth, string message)
    {
        var parts = new List<string> { curl, "-s" };
        if (title is not null)
        {
            parts.Add($"-H \"Title: {title}\"");
        }
        if (priority is not null)
        {
            parts.Add($"-H \"Priority: {priority}\"");
        }
        if (tags is not null)
        {
            parts.Add($"-H \"Tags: {tags}\"");
        }
        if (auth is not null)
        {
            parts.Add($"-H \"Authorization: {auth}\"");
        }
        parts.Add($"-d \"{message}\"");
        parts.Add(TopicUrl);
        return string.Join(' ', parts);
    }

    /// <summary>
    /// Claude Code hooks. On Windows Claude Code runs hook commands in Git Bash, so
    /// they can name the project folder with <c>$(basename "$PWD")</c>.
    /// </summary>
    private string ClaudeCodeSnippet(string? auth)
    {
        const string folder = "$(basename \"$PWD\")";
        var stop = Curl("curl", "Claude Code", null, "white_check_mark", auth, $"Finished in {folder}");
        var needs = Curl("curl", "Claude Code", "high", "bell", auth, $"Needs your input in {folder}");

        static JsonArray Hook(string command) => new()
        {
            new JsonObject
            {
                ["hooks"] = new JsonArray
                {
                    new JsonObject { ["command"] = command, ["type"] = "command" },
                },
            },
        };

        var config = new JsonObject
        {
            ["hooks"] = new JsonObject
            {
                ["Notification"] = Hook(needs),
                ["Stop"] = Hook(stop),
            },
        };
        return config.ToJsonString(new JsonSerializerOptions
        {
            WriteIndented = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        });
    }

    /// <summary>
    /// Codex <c>notify</c>. Codex runs the program directly (no shell) and appends a
    /// JSON argument; ending with curl's <c>-w</c> makes curl print that argument
    /// as its output format instead of treating it as another URL.
    /// </summary>
    private string CodexSnippet(string? auth)
    {
        var args = new List<string> { "curl.exe", "-s", "-H", "Title: Codex", "-H", "Tags: robot" };
        if (auth is not null)
        {
            args.Add("-H");
            args.Add($"Authorization: {auth}");
        }
        args.AddRange(new[] { "-d", "Codex finished a turn", TopicUrl, "-w" });
        var list = string.Join(", ", args.Select(a => "\"" + a.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\""));
        return "# Codex appends a JSON argument; the final \"-w\" makes curl print it instead of sending it.\n"
            + $"notify = [{list}]";
    }

    public void CopySnippet()
    {
        var package = new Windows.ApplicationModel.DataTransfer.DataPackage();
        package.SetText(Snippet);
        Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(package);
        Status = Loc.S("Agent_Copied");
        StatusIsError = false;
    }

    /// <summary>Publishes a test message to the topic (subscribing happens on Done).</summary>
    public async Task SendTestAsync()
    {
        if (!TopicIsValid)
        {
            Status = Loc.S("Subscribe_ErrorTopicChars");
            StatusIsError = true;
            return;
        }
        _testSentAt ??= DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 5;
        Status = Loc.S("Agent_TestSending");
        StatusIsError = false;
        var (ok, error) = await App.Subscriptions.PublishQuickAsync(
            ServerUrl, TrimmedTopic,
            Loc.S("Agent_TestMessage"),
            title: Loc.S("Agent_TestTitle"), priority: 3, tags: "robot", notifySelf: true);
        var subscribed = _fixed is not null || App.Subscriptions.Subscriptions.Any(s =>
            s.Topic == TrimmedTopic && ServerCredential.SameServer(s.ServerUrl, ServerUrl));
        Status = ok
            ? Loc.S(subscribed ? "Agent_TestSentSubscribed" : "Agent_TestSent")
            : Loc.F("Agent_TestFailed", error);
        StatusIsError = !ok;
    }

    /// <summary>Synchronous check for the Done button.</summary>
    public bool Validate()
    {
        if (_fixed is not null || TopicIsValid)
        {
            return true;
        }
        Status = Loc.S("Subscribe_ErrorTopicChars");
        StatusIsError = true;
        return false;
    }

    /// <summary>Subscribes to the topic if needed. Call after the dialog has closed.</summary>
    public async Task CommitAsync()
    {
        if (_fixed is not null)
        {
            return;
        }
        var server = ServerUrl.TrimEnd('/');
        var topic = TrimmedTopic;
        if (App.Subscriptions.Subscriptions.Any(s =>
                s.Topic == topic && ServerCredential.SameServer(s.ServerUrl, server)))
        {
            return;
        }
        var sub = new Subscription
        {
            ServerUrl = server,
            Topic = topic,
            Label = Loc.S("Agent_TopicLabel"),
            Symbol = "terminal.fill",
        };
        if (_testSentAt is { } since)
        {
            // ntfy's since= also takes a unix time: fetch the test sent before subscribing.
            sub.LastMessageId = since.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
        await App.Subscriptions.AddSubscriptionAsync(sub);
    }

    private void AddServer(string? url)
    {
        var u = (url ?? string.Empty).Trim().TrimEnd('/');
        if (u.Length > 0 && !_servers.Any(s => ServerCredential.SameServer(s, u)))
        {
            _servers.Add(u);
        }
    }

    private static string HostLabel(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri.Authority : url;
}
