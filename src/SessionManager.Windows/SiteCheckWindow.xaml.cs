using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using SessionManager.Core;

namespace SessionManager.Windows;

/// <summary>
/// Finds out how the controls of the site can be recognized, for bulk delete (T13b). Only opens with <c>--site-check</c>.
/// The user does every click on the site, and reads the report before sharing it.
/// </summary>
public partial class SiteCheckWindow : Window
{
    // Long enough to open a menu. A click on a button of this window would close the menu again.
    private const int Seconds = 8;

    // An ID in the usual form that no chat has.
    private static readonly Uri MissingChat = SiteUrls.ForChat("00000000-0000-4000-8000-000000000000")!;

    private SiteDeleter? _site;
    private bool _closed;

    public SiteCheckWindow()
    {
        InitializeComponent();
        Steps.ItemsSource = new Step[]
        {
            new("1. Open a test chat that is not in a project."),
            new("2. Click the title of that chat, above the messages, so that its menu opens."),
            new("3. Choose Delete in that menu, and leave the question open. Then choose Cancel, not Delete."),
            new("4. Open the test chat that is in a project."),
            new("5. Click the title of that chat, above the messages, so that its menu opens."),
            new("6. Choose \"Open a chat that does not exist\" below, and wait for the page.")
        };
        Steps.SelectedIndex = 0;
        Loaded += async (_, _) => await StartAsync();
        Closed += (_, _) =>
        {
            _closed = true;
            Viewer.Dispose();
        };
    }

    private async Task StartAsync()
    {
        if (await Viewer.PrepareAsync() is { } core)
        {
            _site = new SiteDeleter(core);
            CheckButton.IsEnabled = true;
            Viewer.GoTo(SiteUrls.Home);
        }
    }

    private void OnStepChanged(object sender, SelectionChangedEventArgs e) => MissingButton.IsEnabled = Steps.SelectedIndex == 5;

    private void OnOpenMissing(object sender, RoutedEventArgs e) => Viewer.GoTo(MissingChat);

    private async void OnCheck(object sender, RoutedEventArgs e)
    {
        if (_site is null || Steps.SelectedItem is not Step step)
        {
            return;
        }

        CheckButton.IsEnabled = Steps.IsEnabled = ClearButton.IsEnabled = false;
        try
        {
            for (var left = Seconds; left > 0 && !_closed; left--)
            {
                Status.Text = $"Get the page ready. Checking in {left}...";
                await Task.Delay(1000);
            }

            if (_closed)
            {
                return;
            }

            Report.AppendText($"== {step.Text}\n{await _site.DescribeAsync()}\n\n");
            Report.ScrollToEnd();
            var isLast = Steps.SelectedIndex == Steps.Items.Count - 1;
            Status.Text = isLast ? "All steps are done. Read the report, then copy it." : "Done. Go on with the next step.";
            Steps.SelectedIndex += isLast ? 0 : 1;
        }
        catch (Exception) when (_closed)
        {
            // Closing the window interrupts the check.
        }
        catch (Exception ex)
        {
            Status.Text = $"The page could not be checked. Try this step again. {ex.Message}";
        }

        CheckButton.IsEnabled = Steps.IsEnabled = true;
        CopyButton.IsEnabled = ClearButton.IsEnabled = Report.Text.Length > 0;
    }

    private void OnCopy(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(Report.Text);
            Status.Text = "The report is copied.";
        }
        catch (ExternalException)
        {
            Status.Text = "Another program is using the clipboard. Try again.";
        }
    }

    private void OnClear(object sender, RoutedEventArgs e)
    {
        Report.Clear();
        Steps.SelectedIndex = 0;
        CopyButton.IsEnabled = ClearButton.IsEnabled = false;
        Status.Text = "";
    }

    private sealed record Step(string Text)
    {
        public override string ToString() => Text;
    }
}
