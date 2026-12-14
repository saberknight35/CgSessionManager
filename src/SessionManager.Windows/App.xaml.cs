using System.Globalization;
using System.Windows;
using System.Windows.Markup;

namespace SessionManager.Windows;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        if (!AppFolder.TryUse(e.Args))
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
