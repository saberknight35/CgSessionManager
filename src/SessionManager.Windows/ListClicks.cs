using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace SessionManager.Windows;

internal static class ListClicks
{
    /// <summary>The row that was double-clicked, or null for a heading, a check box or an empty area.</summary>
    public static T? Row<T>(ListView list, MouseButtonEventArgs e) where T : class
    {
        if (e.ChangedButton != MouseButton.Left || e.OriginalSource is not Visual source)
        {
            return null;
        }

        for (DependencyObject? part = source; part is not null && part != list; part = VisualTreeHelper.GetParent(part))
        {
            if (part is ToggleButton)
            {
                return null;
            }
        }

        return (ItemsControl.ContainerFromElement(list, source) as ListViewItem)?.Content as T;
    }
}
