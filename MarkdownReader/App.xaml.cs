using Microsoft.Win32;
using System.Diagnostics;
using System.Text;
using System.Windows;

namespace MarkdownReader;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var associations = new FileAssociation(Registry.CurrentUser);
        if (e.Args is ["--unregister-file-associations"])
        {
            try
            {
                associations.Unregister(FileAssociation.CurrentExePath());
                Shutdown(0);
            }
            catch (Exception ex)
            {
                Trace.TraceError(ex.Message);
                Shutdown(1);
            }
            return;
        }

        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var window = new MainWindow();
        window.ContentRendered += OnFirstRender;
        window.Show();
        if (e.Args.Length > 0 && !string.IsNullOrEmpty(e.Args[0]))
            window.OpenFile(e.Args[0]);

        async void OnFirstRender(object? sender, EventArgs args)
        {
            window.ContentRendered -= OnFirstRender;
            try
            {
                await ConfigureAssociations(window, associations);
            }
            catch (Exception ex)
            {
                Trace.TraceError(ex.Message);
                MessageBox.Show(window, "Windows file association settings could not be updated. " +
                    "You can still use Open File to read documents.", "Markdown Reader");
            }
        }
    }

    private static async Task ConfigureAssociations(Window owner, FileAssociation associations)
    {
        var offerSettings = await Task.Run(() => associations.Configure(FileAssociation.CurrentExePath(),
            scope => owner.Dispatcher.Invoke(() =>
        {
            var question = scope == AssociationScope.Legacy
                ? "Also show Markdown Reader in Open with for .markdown, .mdown, and .mkd files?"
                : $"Show Markdown Reader in Open with for {string.Join(", ", FileAssociation.Extensions)} files?";
            var answer = MessageBox.Show(owner, question, "Markdown Reader", MessageBoxButton.YesNo);
            return answer == MessageBoxResult.Yes;
        })));
        if (offerSettings &&
            MessageBox.Show(owner, "Open Windows Default apps to choose which file types open " +
                "in Markdown Reader by default?", "Markdown Reader", MessageBoxButton.YesNo) == MessageBoxResult.Yes)
            Process.Start(new ProcessStartInfo("ms-settings:defaultapps") { UseShellExecute = true });
    }
}
