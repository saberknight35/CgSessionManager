using System.Globalization;
using System.Windows;
using System.Windows.Markup;

namespace SessionManager.Windows;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        // A tool for building bulk delete (T13b). It is not part of the normal app.
        const string siteCheck = "--site-check";
        if (e.Args.Contains(siteCheck))
        {
            StartupUri = new Uri("SiteCheckWindow.xaml", UriKind.Relative);
        }

        if (!AppFolder.TryUse([.. e.Args.Where(a => a != siteCheck)]))
        {
            MessageBox.Show(
                "Start the app without options, or with --data-folder and the full path of a folder for testing.",
                "ChatGPT Session Manager",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Environment.Exit(2);
        }

        base.OnStartup(e);
    }

    static App()
    {
        // Otherwise date boxes use the American order, whatever the Windows region is.
        FrameworkElement.LanguageProperty.OverrideMetadata(
            typeof(FrameworkElement),
            new FrameworkPropertyMetadata(XmlLanguage.GetLanguage(CultureInfo.CurrentCulture.IetfLanguageTag)));
    }
}
