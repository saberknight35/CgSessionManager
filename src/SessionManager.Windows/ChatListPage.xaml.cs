using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;
using SessionManager.Core;

namespace SessionManager.Windows;

/// <summary>The imported chats: import, filters, preview and the actions on checked chats.</summary>
public partial class ChatListPage : UserControl, IChatPage
{
    // Laying out a longer text would freeze the window.
    private const int LongestPreview = 200_000;

    private readonly SnapshotStore _store = new(Path.Combine(AppFolder.Location, "Database", "sessions.db"));
    private readonly TimeZoneInfo _zone = TimeZoneInfo.Local;

    private ChatList? _list;
    private Dictionary<string, ChatRow> _rows = [];
    private Conversation? _previewed;

    public ChatListPage()
    {
        InitializeComponent();
        ProjectBox.ItemsSource = new Choice<Membership?>[]
        {
            new("No project", Membership.InferredStandalone),
            new("Project", Membership.InferredProject),
            new("Unknown", Membership.Unknown),
            new("All", null)
        };
        ArchivedBox.ItemsSource = new Choice<ArchivedFilter>[]
        {
            new("Hide archived", ArchivedFilter.HideArchived),
            new("Show all", ArchivedFilter.ShowAll),
            new("Only archived", ArchivedFilter.OnlyArchived)
        };
        OrderBox.ItemsSource = new Choice<bool>[] { new("Oldest first", false), new("Newest first", true) };
        ProjectBox.SelectedIndex = ArchivedBox.SelectedIndex = OrderBox.SelectedIndex = 0;
    }

    public event Action? SelectedChatChanged;

    public event Action? OpenSiteRequested;

    public event Action? RequestExportRequested;

    public event Action<Conversation>? OpenChatRequested;

    public event Action<DeletionReview>? ReviewRequested;

    /// <summary>Another export took the place of the old one, so anything made from the old one is out of date.</summary>
    public event Action? Imported;

    /// <summary>False while the saved chats are loaded or an export is imported.</summary>
    public event Action<bool>? CanImportChanged;

    public Conversation? SelectedChat => (Chats.SelectedItem as ChatRow)?.Chat;

    /// <summary>Shows the chats of the last import, or the first steps if there are none.</summary>
    public async Task LoadAsync()
    {
        SetCanImport(false);
        Busy.Visibility = Visibility.Visible;
        try
        {
            if (await Task.Run(_store.Load) is { } snapshot)
            {
                Show(snapshot);
                return;
            }
        }
        catch (Exception ex)
        {
            LoadError.Text = ex.Message;
            LoadError.Visibility = Visibility.Visible;
        }
        finally
        {
            Busy.Visibility = Visibility.Collapsed;
            SetCanImport(true);
        }

        Welcome.Visibility = Visibility.Visible;
    }

    public async Task ImportAsync()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Choose the ZIP file from OpenAI",
            Filter = "ChatGPT export|*.zip;conversations*.json"
        };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true)
        {
            return;
        }

        SetCanImport(false);
        Importing.Visibility = WelcomeImporting.Visibility = Visibility.Visible;
        try
        {
            var path = dialog.FileName;
            var snapshot = await Task.Run(() =>
            {
                var imported = new Snapshot(ExportImporter.Read(path), DateTimeOffset.Now);
                _store.Save(imported);
                return imported;
            });
            Show(snapshot);
            Imported?.Invoke();
        }
        catch (Exception ex)
        {
            Warn($"The export was not imported. Nothing was changed.\n\n{ex.Message}");
        }
        finally
        {
            Importing.Visibility = WelcomeImporting.Visibility = Visibility.Collapsed;
            SetCanImport(true);
        }
    }

    private void SetCanImport(bool value)
    {
        WelcomeImport.IsEnabled = value;
        CanImportChanged?.Invoke(value);
    }

    private void Show(Snapshot snapshot)
    {
        var list = new ChatList(snapshot.Export.Conversations, _zone);
        if (_list is not null)
        {
            list.KeepChecks(_list);
        }

        _list = list;
        _rows = snapshot.Export.Conversations.ToDictionary(c => c.Id, c => new ChatRow(c, list, _zone, UpdateActions));

        ImportResult.Text = Labels.ImportResult(snapshot, _zone);
        var warning = Labels.MissingParts(snapshot.Export);
        ImportWarning.Text = warning;
        ImportWarning.Visibility = warning is null ? Visibility.Collapsed : Visibility.Visible;
        var counts = _list.Counts;
        CountsText.Text = $"Total: {counts.Total}   Project: {counts.Project}   No project: {counts.Standalone}   "
            + $"Unknown: {counts.Unknown}   Archived: {counts.Archived}   (project status is inferred from the export)";

        Welcome.Visibility = Visibility.Collapsed;
        Manager.Visibility = Visibility.Visible;
        ApplyFilter();
    }

    private void OnFilterChanged(object sender, RoutedEventArgs e) => ApplyFilter();

    private void ApplyFilter()
    {
        // The boxes also report their first values, before there is a list.
        if (_list is null)
        {
            return;
        }

        _list.Apply(new ChatFilter
        {
            Title = TitleBox.Text,
            Membership = ((Choice<Membership?>)ProjectBox.SelectedItem).Value,
            Archived = ((Choice<ArchivedFilter>)ArchivedBox.SelectedItem).Value,
            LastMessageBefore = BeforeBox.SelectedDate is { } day ? DateOnly.FromDateTime(day) : null,
            NewestFirst = ((Choice<bool>)OrderBox.SelectedItem).Value
        });

        var selected = SelectedChat;
        Chats.ItemsSource = _list.Shown.Select(c => _rows[c.Id]).ToList();
        Chats.SelectedItem = selected is not null && _rows.TryGetValue(selected.Id, out var row) ? row : null;
        NoChats.Visibility = _list.Shown.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        UpdateActions();
    }

    private void UpdateActions()
    {
        if (_list is null)
        {
            return;
        }

        var hasActionable = _list.CheckedShown.Count > 0;
        CheckedText.Text = $"{_list.Shown.Count} of {_list.Counts.Total} chats shown. {Labels.Checked(_list)}";
        CheckAll.IsEnabled = _list.Shown.Count > 0;
        ClearChecks.IsEnabled = hasActionable || _list.HiddenChecked > 0;
        Review.IsEnabled = hasActionable;
        SaveCsv.IsEnabled = hasActionable;
    }

    private void OnSelected(object sender, SelectionChangedEventArgs e)
    {
        var chat = SelectedChat;
        NoPreview.Visibility = chat is null ? Visibility.Visible : Visibility.Collapsed;
        Preview.Visibility = chat is null ? Visibility.Collapsed : Visibility.Visible;

        // A filter change selects the same chat again. Keep its text and scroll position then.
        if (chat is not null && chat != _previewed)
        {
            _previewed = chat;
            ShowPreview(chat);
        }

        SelectedChatChanged?.Invoke();
    }

    private void ShowPreview(Conversation chat)
    {
        PreviewTitle.Text = Labels.Title(chat);
        PreviewFacts.Text = $"Created: {Labels.Time(chat.Created, _zone)}\nUpdated: {Labels.Time(chat.Updated, _zone)}\n"
            + $"Last message: {Labels.Time(chat.LastMessage, _zone)}";

        var hasLink = SiteUrls.ForChat(chat.Id) is not null;
        var isLong = chat.Transcript.Length > LongestPreview;
        string?[] notes =
        [
            chat.BranchComplete ? null : "Part of this chat is missing or damaged in the export.",
            isLong ? "Only the start of this long chat is shown here." : null,
            hasLink ? null : "This chat has no valid link, so it cannot be opened from here."
        ];
        PreviewNote.Text = string.Join("\n", notes.OfType<string>());
        PreviewNote.Visibility = PreviewNote.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        OpenButton.IsEnabled = hasLink;
        PreviewText.Text = isLong ? chat.Transcript[..LongestPreview] : chat.Transcript;
        PreviewText.ScrollToHome();
    }

    private void OnDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (ListClicks.Row<ChatRow>(Chats, e) is { } row)
        {
            OpenChatRequested?.Invoke(row.Chat);
        }
    }

    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        // A check box in the row handles its own keys.
        if (e.OriginalSource is not ListViewItem { Content: ChatRow row })
        {
            return;
        }

        if (e.Key == Key.Space)
        {
            row.IsChecked = !row.IsChecked;
            e.Handled = true;
        }
        else if (e.Key == Key.Enter)
        {
            OpenChatRequested?.Invoke(row.Chat);
            e.Handled = true;
        }
    }

    private void OnCheckAll(object sender, RoutedEventArgs e)
    {
        _list?.CheckAllShown();
        RefreshChecks();
    }

    private void OnClearChecks(object sender, RoutedEventArgs e)
    {
        _list?.ClearChecks();
        RefreshChecks();
    }

    private void RefreshChecks()
    {
        foreach (var row in _rows.Values)
        {
            row.Refresh();
        }

        UpdateActions();
    }

    private void OnReview(object sender, RoutedEventArgs e)
    {
        if (_list is not null)
        {
            ReviewRequested?.Invoke(DeletionReview.Of(_list.CheckedShown));
        }
    }

    private void OnSaveCsv(object sender, RoutedEventArgs e)
    {
        if (_list is null)
        {
            return;
        }

        // Taken now, because an import can finish and replace the list while the dialog is open.
        var chats = _list.CheckedShown;
        var dialog = new SaveFileDialog
        {
            Title = "Save the checked chats",
            Filter = "CSV file|*.csv",
            FileName = $"chatgpt-chats-{DateTime.Now:yyyy-MM-dd}.csv"
        };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true)
        {
            return;
        }

        try
        {
            CsvExport.Save(dialog.FileName, chats, _zone);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Warn($"The CSV file was not saved. Close it if it is open in another program, and try again.\n\n{ex.Message}");
        }
    }

    private static void Warn(string text) =>
        MessageBox.Show(text, "ChatGPT Session Manager", MessageBoxButton.OK, MessageBoxImage.Warning);

    private void OnOpenChat(object sender, RoutedEventArgs e)
    {
        if (SelectedChat is { } chat)
        {
            OpenChatRequested?.Invoke(chat);
        }
    }

    private void OnImport(object sender, RoutedEventArgs e) => _ = ImportAsync();

    private void OnOpenSite(object sender, RoutedEventArgs e) => OpenSiteRequested?.Invoke();

    private void OnRequestExport(object sender, RoutedEventArgs e) => RequestExportRequested?.Invoke();

    private sealed record Choice<T>(string Label, T Value);
}
