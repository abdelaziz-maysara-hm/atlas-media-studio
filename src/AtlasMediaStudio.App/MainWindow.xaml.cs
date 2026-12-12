using System.Windows;
using System.Windows.Controls;

namespace AtlasMediaStudio;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        // Clicking a tool raises RequestBringIntoView. Marking it handled keeps the sidebar from jumping.
        NavScroller.AddHandler(FrameworkElement.RequestBringIntoViewEvent, new RequestBringIntoViewEventHandler(SuppressBringIntoView), handledEventsToo: true);
    }

    private void SuppressBringIntoView(object sender, RequestBringIntoViewEventArgs e)
    {
        e.Handled = true;
    }
}
