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

    public MainWindow()
    {
        InitializeComponent();
        HomePage.CanImportChanged += value => ImportButton.IsEnabled = value;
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
    }

    private void ShowReview(ChatList list, IReadOnlyList<Conversation> chats)
    {
        CloseReview();
        _review = new ReviewPage(list, chats);
        _review.SelectedChatChanged += UpdateAddressButtons;
        _review.OpenChatRequested += OpenChat;
        _review.MarkRequested += chat => _ = HomePage.MarkAsync(chat);
        _reviewTab = AddTab("Deletion review", new TabPage(_review, null, null));
    }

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

    private void OnCanCloseTab(object sender, CanExecuteRoutedEventArgs e) => e.CanExecute = ActivePage is not null;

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
