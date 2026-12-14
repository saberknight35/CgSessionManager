using System.Windows;
using System.Windows.Controls;
using SessionManager.Core;

namespace SessionManager.Windows;

/// <summary>Shows one run of bulk delete: the site while it runs, and one result for every chat after that.</summary>
public partial class BulkDeletePage : UserControl, IDisposable
{
    private readonly CancellationTokenSource _stop = new();

    public BulkDeletePage()
    {
        InitializeComponent();
    }

    /// <summary>Deletes the chats that the user confirmed. Run it only once.</summary>
    /// <exception cref="InvalidOperationException">The site could not be shown. Nothing was deleted.</exception>
    public async Task RunAsync(IReadOnlyList<Conversation> chats, BulkDeleteSettings settings, IDeletionRecords records)
    {
        Bar.Maximum = chats.Count;
        var progress = new Progress<DeletionProgress>(p =>
        {
            Bar.Value = p.Number - 1;
            ProgressText.Text = p.IsPause
                ? $"Waiting {settings.PauseSeconds} seconds before chat {p.Number} of {p.Total}: {Labels.Title(p.Chat)}"
                : $"{p.Number} of {p.Total}: {Labels.Title(p.Chat)}";
        });

        if (await Viewer.PrepareAsync() is not { } core)
        {
            throw new InvalidOperationException("The site could not be shown, so nothing was deleted.");
        }

        var run = new BulkDeleteRun(new SiteDeleter(core), records, BulkDeleteTiming.For(settings));
        Show(await run.RunAsync(chats, settings.MaximumPerRun, progress, _stop.Token));
    }

    /// <summary>Deletes no other chat. The run still checks a deletion that was already confirmed.</summary>
    public void Stop()
    {
        StopButton.IsEnabled = false;
        StopButton.Content = "Stopping...";
        _stop.Cancel();
    }

    public void Dispose()
    {
        Viewer.Dispose();
        _stop.Dispose();
        GC.SuppressFinalize(this);
    }

    private void OnStop(object sender, RoutedEventArgs e) => Stop();

    private void Show(IReadOnlyList<DeletionResult> results)
    {
        Running.Visibility = Viewer.Visibility = Visibility.Collapsed;
        Finished.Visibility = Results.Visibility = Visibility.Visible;
        Summary.Text = Labels.Results(results);
        UnclearText.Visibility = results.Any(r => r.Outcome == DeletionOutcome.Unclear) ? Visibility.Visible : Visibility.Collapsed;
        Results.ItemsSource = results.Select(r => new ResultRow(Labels.Title(r.Chat), Labels.Outcome(r.Outcome), r.Reason)).ToList();
    }

    private sealed record ResultRow(string Title, string Outcome, string Reason)
    {
        // Screen readers use this as the name of the row.
        public override string ToString() => $"{Title}: {Outcome}. {Reason}";
    }
}
