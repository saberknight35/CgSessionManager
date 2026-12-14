using System.Collections.ObjectModel;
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

    private readonly SnapshotStore _store = new(Path.Combine(AppFolder.Database, LocalData.Chats));
    private readonly MarkStore _markStore = new(Path.Combine(AppFolder.Database, LocalData.Marks));
    private readonly DeletedCopyStore _copyStore = new(Path.Combine(AppFolder.Database, LocalData.Copies));
    private readonly SemaphoreSlim _savingMarks = new(1);
    private readonly TimeZoneInfo _zone = TimeZoneInfo.Local;

    private ChatList? _list;
    private Dictionary<string, ChatRow> _rows = [];
    private ObservableCollection<ChatRow> _shownRows = [];
    private Conversation? _previewed;
    private DeletedMarks _marks = DeletedMarks.None;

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
        MarkedBox.ItemsSource = new Choice<MarkedFilter>[]
        {
            new("Show all", MarkedFilter.ShowAll),
            new("Hide marked", MarkedFilter.HideMarked),
            new("Only marked", MarkedFilter.OnlyMarked)
        };
        ProjectBox.SelectedIndex = ArchivedBox.SelectedIndex = OrderBox.SelectedIndex = MarkedBox.SelectedIndex = 0;
    }

    public event Action? SelectedChatChanged;

    public event Action? OpenSiteRequested;

    public event Action? RequestExportRequested;

    public event Action<Conversation>? OpenChatRequested;

    /// <summary>The user asks to review these checked chats of this list.</summary>
    public event Action<ChatList, IReadOnlyList<Conversation>>? ReviewRequested;

    /// <summary>A chat was marked as deleted, or a mark was undone.</summary>
    public event Action? MarksChanged;

    /// <summary>Another export took the place of the old one, so anything made from the old one is out of date.</summary>
    public event Action? Imported;

    /// <summary>False while the saved chats are loaded or an export is imported.</summary>
    public event Action<bool>? CanImportChanged;

    public Conversation? SelectedChat => (Chats.SelectedItem as ChatRow)?.Chat;

    /// <summary>The address of a chat on the site, or null if it has no valid link or is marked as deleted.</summary>
    public Uri? AddressOf(Conversation chat) => _list?.CanCheck(chat) == false ? null : SiteUrls.ForChat(chat.Id);

    /// <summary>When the chats on this page were imported, or null if there are none.</summary>
    public DateTimeOffset? ImportedAt { get; private set; }

    /// <summary>Shows the chats of the last import, or the first steps if there are none.</summary>
    public async Task LoadAsync()
    {
        SetCanImport(false);
        Busy.Visibility = Visibility.Visible;
        await LoadMarksAsync();
        try
        {
            if (await Task.Run(_store.Load) is { } snapshot)
            {
                Show(snapshot, await LoadCopiesAsync());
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

    private async Task LoadMarksAsync()
    {
        try
        {
            _marks = await Task.Run(_markStore.Load);
            return;
        }
        catch (InvalidDataException ex)
        {
            MarksWarning.Text = ex.Message;
        }
        catch (Exception ex)
        {
            MarksWarning.Text = "Your \"I deleted this\" marks cannot be opened, so no chat is shown as deleted. "
                + $"Restart the app to try again. {ex.Message}";
        }

        MarksWarning.Visibility = Visibility.Visible;
    }

    private async Task<IReadOnlyList<Conversation>> LoadCopiesAsync()
    {
        CopiesWarning.Visibility = Visibility.Collapsed;
        try
        {
            return await Task.Run(_copyStore.Load);
        }
        catch (Exception ex)
        {
            CopiesWarning.Text = $"Some deleted chats may be missing from this list. {ex.Message}";
            CopiesWarning.Visibility = Visibility.Visible;
            return [];
        }
    }

    /// <summary>Remembers that the user deleted this chat on the official site. Changes nothing in the account (D8).</summary>
    public Task MarkAsync(Conversation chat)
    {
        // Taken now, because an import can finish first. The mark is about the list that the user saw (D9).
        var list = _list;
        return list is null ? Task.CompletedTask : ChangeMarksAsync(marks => list.Mark(marks, chat));
    }

    /// <summary>The records for a run of bulk delete with the chats of this list (T13).</summary>
    public IDeletionRecords RecordsFor(DeletionLog log) =>
        new DeletionRecords(log, _copyStore, _markStore, ImportedAt ?? throw new InvalidOperationException("Nothing is imported."));

    /// <summary>
    /// Chats for which the app stopped between confirming a deletion and checking it. They are returned only once.
    /// </summary>
    public Task<IReadOnlyList<DeletionLogEntry>> RecoverAsync(DeletionLog log) =>
        Task.Run(() => log.Recover(_markStore.Load(), DateTimeOffset.Now));

    /// <summary>Shows the marks that a run of bulk delete has saved.</summary>
    public async Task ReloadMarksAsync()
    {
        await _savingMarks.WaitAsync();
        try
        {
            await LoadMarksAsync();
        }
        finally
        {
            _savingMarks.Release();
        }

        ShowMarks();
    }

    private async Task ChangeMarksAsync(Func<DeletedMarks, DeletedMarks> change)
    {
        // One at a time, so that quick clicks cannot undo each other.
        await _savingMarks.WaitAsync();
        try
        {
            _marks = await Task.Run(() => _markStore.Update(change));
        }
        catch (Exception ex)
        {
            Warn($"The mark was not changed, because it could not be saved.\n\n{ex.Message}");
            return;
        }
        finally
        {
            _savingMarks.Release();
        }

        // The marks in the file could be read, so an earlier problem is over.
        MarksWarning.Visibility = Visibility.Collapsed;
        ShowMarks();
    }

    private void ShowMarks()
    {
        if (_list is null)
        {
            return;
        }

        _list.SetMarks(_marks);

        // Changes only the rows that differ, because filling the list again would lose the scroll position. Rows can also
        // be added or removed, if the filter shows only marked chats or hides them.
        var shown = _list.Shown.Select(c => c.Id).ToHashSet();
        foreach (var row in _shownRows.Where(r => !shown.Contains(r.Chat.Id)).ToList())
        {
            _shownRows.Remove(row);
        }

        for (var i = 0; i < _list.Shown.Count; i++)
        {
            var row = _rows[_list.Shown[i].Id];
            if (i == _shownRows.Count || _shownRows[i] != row)
            {
                _shownRows.Insert(i, row);
            }
        }

        NoChats.Visibility = _shownRows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        ShowCounts();
        ShowMarkButtons();
        RefreshChecks();
        MarksChanged?.Invoke();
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
            var list = _list;
            var marks = _marks;
            var snapshot = await Task.Run(() =>
            {
                var imported = new Snapshot(ExportImporter.Read(path), DateTimeOffset.Now);

                // The new list takes the place of the old one, so the marked chats are copied first (D36).
                var marked = list?.All.Where(c => marks.Imports.ContainsKey(c.Id)).ToList() ?? [];
                if (marked.Count > 0)
                {
                    _copyStore.Save(marked);
                }

                _store.Save(imported);
                return imported;
            });
            Show(snapshot, await LoadCopiesAsync());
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

    /// <summary>
    /// Removes the imported chats, the marks, the kept copies and the log from this computer (D39), and starts again with
    /// what is left. That is nothing, unless a file could not be removed.
    /// </summary>
    public async Task ClearAsync()
    {
        SetCanImport(false);
        await _savingMarks.WaitAsync();
        try
        {
            await Task.Run(() => LocalData.Clear(AppFolder.Database));
        }
        catch (Exception ex)
        {
            Warn("Not everything was removed. Close other windows of this app, wait until no chats are being deleted, and try "
                + $"again.\n\n{ex.Message}");
        }
        finally
        {
            _savingMarks.Release();
        }

        Manager.Visibility = LoadError.Visibility = MarksWarning.Visibility = CopiesWarning.Visibility = Visibility.Collapsed;
        ImportedAt = null;
        _list = null;
        _marks = DeletedMarks.None;
        _rows = [];
        Chats.ItemsSource = _shownRows = [];
        _previewed = null;
        PreviewText.Clear();
        await LoadAsync();
    }

    private void SetCanImport(bool value)
    {
        WelcomeImport.IsEnabled = value;
        CanImportChanged?.Invoke(value);
    }

    private void Show(Snapshot snapshot, IReadOnlyList<Conversation> copies)
    {
        var list = new ChatList(snapshot.Export.Conversations, snapshot.ImportedAt, _zone, _marks, copies);
        if (_list is not null)
        {
            list.KeepChecks(_list);
        }

        _list = list;
        _rows = list.All.ToDictionary(c => c.Id, c => new ChatRow(c, list, _zone, UpdateActions));

        ImportResult.Text = Labels.ImportResult(snapshot, _zone);
        var warning = Labels.MissingParts(snapshot.Export);
        ImportWarning.Text = warning;
        ImportWarning.Visibility = warning is null ? Visibility.Collapsed : Visibility.Visible;
        ImportedAt = snapshot.ImportedAt;
        ShowCounts();

        Welcome.Visibility = Visibility.Collapsed;
        Manager.Visibility = Visibility.Visible;
        ApplyFilter();
    }

    private void ShowCounts()
    {
        if (_list is null)
        {
            return;
        }

        var counts = _list.Counts;
        CountsText.Text = $"Total: {counts.Total}   Project: {counts.Project}   No project: {counts.Standalone}   "
            + $"Unknown: {counts.Unknown}   Archived: {counts.Archived}   (project status is inferred from the export)   "
            + $"Marked as deleted: {_list.MarkedCount}";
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
        }, ((Choice<MarkedFilter>)MarkedBox.SelectedItem).Value);

        var selected = SelectedChat;
        _shownRows = new ObservableCollection<ChatRow>(_list.Shown.Select(c => _rows[c.Id]));
        Chats.ItemsSource = _shownRows;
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
        CheckedText.Text = $"{_list.Shown.Count} of {_list.Size} chats shown. {Labels.Checked(_list)}";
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

        ShowMarkButtons();
        SelectedChatChanged?.Invoke();
    }

    private void ShowMarkButtons()
    {
        if (_list is null || SelectedChat is not { } chat)
        {
            return;
        }

        var state = _list.StateOf(chat);
        MarkButton.Visibility = state == MarkState.Deleted ? Visibility.Collapsed : Visibility.Visible;
        UndoButton.Visibility = _list.CanUndoMark(chat) ? Visibility.Visible : Visibility.Collapsed;
        OpenButton.IsEnabled = AddressOf(chat) is not null;
        PreviewMark.Visibility = state == MarkState.StillInExport ? Visibility.Visible : Visibility.Collapsed;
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
            ReviewRequested?.Invoke(_list, _list.CheckedShown);
        }
    }

    private void OnMark(object sender, RoutedEventArgs e)
    {
        if (SelectedChat is { } chat)
        {
            _ = MarkAsync(chat);
        }
    }

    private void OnUndoMark(object sender, RoutedEventArgs e)
    {
        if (SelectedChat is { } chat)
        {
            _ = ChangeMarksAsync(marks => marks.Without(chat.Id));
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
