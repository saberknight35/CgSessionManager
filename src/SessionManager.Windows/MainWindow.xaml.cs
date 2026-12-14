using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using SessionManager.Core;

namespace SessionManager.Windows;

public partial class MainWindow : Window
{
    // Every tab except the chat list, which cannot be closed.
    private readonly Dictionary<TabItem, TabPage> _pages = [];
    private TabItem? _exportTab;
    private TabItem? _reviewTab;
    private ReviewPage? _review;

    /// <summary>The run of bulk delete that is going on, or null. Nothing else can be done in this window meanwhile.</summary>
    private BulkDeletePage? _run;
    private bool _closeAfterRun;

    public MainWindow()
    {
        InitializeComponent();
        HomePage.CanImportChanged += value => ImportButton.IsEnabled = ClearDataButton.IsEnabled = value;
        HomePage.SelectedChatChanged += UpdateAddressButtons;
        HomePage.OpenSiteRequested += OpenSite;
        HomePage.RequestExportRequested += RequestExport;
        HomePage.OpenChatRequested += OpenChat;
        HomePage.ReviewRequested += ShowReview;
        HomePage.Imported += CloseReview;
        HomePage.Imported += ShowImportAge;
        HomePage.MarksChanged += () =>
        {
            _review?.Refresh();
            UpdateAddressButtons();
        };
        Loaded += async (_, _) =>
        {
            await HomePage.LoadAsync();
            ShowImportAge();
            await ShowUnclearDeletionsAsync();
        };
        // The app can stay open for days.
        Activated += (_, _) => ShowImportAge();
        Closed += (_, _) =>
        {
            foreach (var page in _pages.Values)
            {
                page.Viewer?.Dispose();
            }
        };
    }

    // The Close button asks for this while the window is still loading, before the tabs exist.
    private TabPage? ActivePage =>
        Tabs?.SelectedItem is TabItem tab && _pages.TryGetValue(tab, out var page) ? page : null;

    /// <summary>
    /// The chat being viewed or selected, the front page if there is none, or null if the chat cannot be opened (D11, D23).
    /// </summary>
    private Uri? ActiveAddress
    {
        get
        {
            if (ActivePage?.Viewer is { } viewer)
            {
                return viewer.ChatOrHome;
            }

            var list = ActivePage?.Content as IChatPage ?? HomePage;
            return list.SelectedChat is { } chat ? HomePage.AddressOf(chat) : SiteUrls.Home;
        }
    }

    private void OnImport(object sender, RoutedEventArgs e)
    {
        Tabs.SelectedItem = HomeTab;
        _ = HomePage.ImportAsync();
    }

    /// <summary>Asks first, because the copies of deleted chats cannot be made again (D39).</summary>
    private async void OnClearData(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show(this, "Remove everything that this app has saved about your chats from this computer?\n\n"
                + "This removes the imported chats, the red marks, the copies of deleted chats and the log of bulk delete. It "
                + "cannot be undone. A deleted chat can then only be read again by importing an export that still contains it, and "
                + "it will not be marked as deleted.\n\n"
                + "Nothing changes in your ChatGPT account. Your sign-in and your settings stay.",
                "Clear saved data", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
        {
            return;
        }

        // These show the old chats. Tabs with the site stay open.
        CloseReview();
        foreach (var tab in _pages.Where(p => p.Value.Content is BulkDeletePage).Select(p => p.Key).ToList())
        {
            CloseTab(tab);
        }

        Tabs.SelectedItem = HomeTab;
        await HomePage.ClearAsync();
        ShowImportAge();
        UpdateAddressButtons();
    }

    private void OnOpenSite(object sender, RoutedEventArgs e) => OpenSite();

    private void OpenSite() => AddViewerTab("ChatGPT", SiteUrls.Home);

    private void OnRequestExport(object sender, RoutedEventArgs e) => RequestExport();

    private void RequestExport()
    {
        if (_exportTab is not null)
        {
            Tabs.SelectedItem = _exportTab;
            return;
        }

        var page = new ExportPage();
        _exportTab = AddTab("Request export", new TabPage(page, page.Viewer, SiteUrls.Home));
        _ = page.Viewer.OpenAsync(SiteUrls.Home);
    }

    /// <summary>Opens an imported chat on the site, or goes to its tab if it is already open.</summary>
    private void OpenChat(Conversation chat)
    {
        // The preview says why nothing opens.
        if (HomePage.AddressOf(chat) is not { } address)
        {
            return;
        }

        var tabs = _pages.Where(p => p.Key != _exportTab && p.Value.Viewer is { HasFailed: false }).ToList();
        var tab = tabs.Find(p => p.Value.Viewer!.ChatOrHome == address).Key;
        if (tab is null)
        {
            // Without a sign-in, the site shows another page instead of the chat. That tab is used again for the same chat,
            // but a page where the user may be signing in is left alone.
            (tab, var page) = tabs.Find(p => p.Value.Address == address && p.Value.Viewer!.ChatOrHome == SiteUrls.Home);
            if (page?.Viewer is { ShowsHome: true } viewer)
            {
                viewer.GoTo(address);
            }
        }

        if (tab is null)
        {
            AddViewerTab(Labels.Title(chat), address);
        }
        else
        {
            Tabs.SelectedItem = tab;
        }
    }

    private void ShowImportAge()
    {
        if (HomePage.ImportedAt is { } importedAt)
        {
            ImportAge.Text = Labels.ImportAge(importedAt, DateTimeOffset.Now, TimeZoneInfo.Local);
            ImportAge.Visibility = Visibility.Visible;
        }
        else
        {
            ImportAge.Visibility = Visibility.Collapsed;
        }
    }

    private void ShowReview(ChatList list, IReadOnlyList<Conversation> chats)
    {
        CloseReview();
        _review = new ReviewPage(list, chats);
        _review.SelectedChatChanged += UpdateAddressButtons;
        _review.OpenChatRequested += OpenChat;
        _review.MarkRequested += chat => _ = HomePage.MarkAsync(chat);
        _review.DeleteRequested += (chosen, settings) => _ = DeleteAsync(chosen, settings);
        _reviewTab = AddTab("Deletion review", new TabPage(_review, null, null));
    }

    private static string LogPath => Path.Combine(AppFolder.Database, LocalData.Log);

    /// <summary>Tells about deletions that were not checked, because the app stopped in the middle of a run.</summary>
    private async Task ShowUnclearDeletionsAsync()
    {
        if (!File.Exists(LogPath))
        {
            return;
        }

        try
        {
            // Without the log, another window of the app is deleting now.
            using var log = DeletionLog.TryOpen(LogPath);
            if (log is not null)
            {
                await ShowUnclearDeletionsAsync(log);
            }
        }
        catch (Exception ex)
        {
            Warn($"The log of deleted chats cannot be read. {ex.Message}");
        }
    }

    /// <returns>Whether there were any.</returns>
    private async Task<bool> ShowUnclearDeletionsAsync(DeletionLog log)
    {
        var unclear = await HomePage.RecoverAsync(log);
        if (unclear.Count == 0)
        {
            return false;
        }

        Warn("The app stopped while it was deleting a chat, before it could check the result. Check on the site whether it is "
            + "deleted. If it is, select it in the list and choose \"I deleted this\".\n\n"
            + string.Join("\n", unclear.Select(e => e.Title)));
        return true;
    }

    /// <summary>Asks for confirmation, and then deletes the chats one by one on the site (T13).</summary>
    private async Task DeleteAsync(IReadOnlyList<Conversation> chats, BulkDeleteSettings settings)
    {
        if (_run is not null || chats.Count == 0 || HomePage.ImportedAt is not { } importedAt)
        {
            return;
        }

        // The import would replace the list that the chats are from.
        if (!ImportButton.IsEnabled)
        {
            Warn("Wait until the import is done.");
            return;
        }

        BulkDeletePage? page = null;
        try
        {
            using var log = DeletionLog.TryOpen(LogPath);
            if (log is null)
            {
                Warn("Another window of this app is deleting chats. Wait until it is done.");
                return;
            }

            if (await ShowUnclearDeletionsAsync(log)
                || new ConfirmDeleteWindow(chats, importedAt) { Owner = this }.ShowDialog() != true)
            {
                return;
            }

            _run = page = new BulkDeletePage();
            var tab = AddTab("Deleting chats", new TabPage(page, null, null));
            SetLocked(true);
            try
            {
                await page.RunAsync(chats, settings, HomePage.RecordsFor(log));
                SetTitle(tab, "Deletion result");
            }
            catch
            {
                CloseTab(tab);
                throw;
            }
        }
        catch (Exception ex)
        {
            Warn($"The run has ended. {ex.Message}");
        }
        finally
        {
            if (page is not null)
            {
                page.Dispose();
                _run = null;
                SetLocked(false);
                await HomePage.ReloadMarksAsync();
                if (_closeAfterRun)
                {
                    Close();
                }
            }
        }
    }

    // Also keeps the tab of the run in front, because the site can stand still while it is hidden.
    private void SetLocked(bool locked)
    {
        Toolbar.IsEnabled = Tabs.IsEnabled = !locked;
        CommandManager.InvalidateRequerySuggested();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (_run is null)
        {
            return;
        }

        // The window closes by itself when the run has written down its last result.
        e.Cancel = true;
        if (!_closeAfterRun && MessageBox.Show(this, "The app is deleting chats. Stop and close the app?", Title,
                MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes)
        {
            if (_run is { } run)
            {
                _closeAfterRun = true;
                run.Stop();
            }
            else
            {
                // The run ended while the question was open.
                _ = Dispatcher.BeginInvoke(Close);
            }
        }
    }

    private static void Warn(string text) =>
        MessageBox.Show(text, "ChatGPT Session Manager", MessageBoxButton.OK, MessageBoxImage.Warning);

    private void CloseReview()
    {
        if (_reviewTab is not null)
        {
            CloseTab(_reviewTab);
        }
    }

    private void OnNewWindow(object sender, RoutedEventArgs e)
    {
        if (ActiveAddress is { } address)
        {
            var window = new ViewerWindow();
            window.Show();
            _ = window.Viewer.OpenAsync(address);
        }
    }

    private void OnBrowser(object sender, RoutedEventArgs e)
    {
        if (ActiveAddress is { } address)
        {
            SystemBrowser.Open(address);
        }
    }

    private void UpdateAddressButtons() =>
        NewWindowButton.IsEnabled = BrowserButton.IsEnabled = ActiveAddress is not null;

    private void OnCanCloseTab(object sender, CanExecuteRoutedEventArgs e) => e.CanExecute = ActivePage is not null && _run is null;

    private void OnCloseTab(object sender, ExecutedRoutedEventArgs e)
    {
        if (Tabs.SelectedItem is TabItem tab)
        {
            CloseSoon(tab);
        }
    }

    private void OnTabChanged(object sender, SelectionChangedEventArgs e)
    {
        // Runs once while the window loads, before the pages exist.
        if (HomePage is null)
        {
            return;
        }

        HomePage.Visibility = HomeTab.IsSelected ? Visibility.Visible : Visibility.Hidden;
        foreach (var (tab, page) in _pages)
        {
            page.Content.Visibility = tab.IsSelected ? Visibility.Visible : Visibility.Hidden;
        }

        UpdateAddressButtons();
        CommandManager.InvalidateRequerySuggested();
    }

    private void AddViewerTab(string title, Uri address)
    {
        var viewer = new SiteViewer();
        var tab = AddTab(title, new TabPage(viewer, viewer, address));
        viewer.TitleChanged += text => SetTitle(tab, string.IsNullOrWhiteSpace(text) ? title : text);
        _ = viewer.OpenAsync(address);
    }

    private TabItem AddTab(string title, TabPage page)
    {
        var tab = new TabItem();
        SetTitle(tab, title);
        if (page.Viewer is { } viewer)
        {
            viewer.CloseRequested += () => CloseSoon(tab);
        }

        _pages.Add(tab, page);
        Pages.Children.Add(page.Content);
        Tabs.Items.Add(tab);
        Tabs.SelectedItem = tab;
        return tab;
    }

    private static void SetTitle(TabItem tab, string title) =>
        tab.Header = new TextBlock { Text = title, MaxWidth = 180, TextTrimming = TextTrimming.CharacterEllipsis };

    // The request can come from inside a browser event, where the browser must not be disposed.
    private void CloseSoon(TabItem tab) => Dispatcher.BeginInvoke(() => CloseTab(tab));

    private void CloseTab(TabItem tab)
    {
        if (!_pages.Remove(tab, out var page))
        {
            return;
        }

        if (tab == _exportTab)
        {
            _exportTab = null;
        }
        else if (tab == _reviewTab)
        {
            _reviewTab = null;
            _review = null;
        }

        Tabs.Items.Remove(tab);
        Pages.Children.Remove(page.Content);
        page.Viewer?.Dispose();
    }

    /// <param name="Viewer">The site on this page, or null for a page with imported data.</param>
    /// <param name="Address">What was first opened in the viewer.</param>
    private sealed record TabPage(FrameworkElement Content, SiteViewer? Viewer, Uri? Address);
}
