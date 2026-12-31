using System.Windows;
using System.Windows.Controls;
using MarkdownReader;
using MarkdownReader.Translation;

internal static class TranslationSettingsChecks
{
    internal static Task RunAsync()
    {
        var result = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try { Exercise(); result.SetResult(); }
            catch (Exception ex) { result.SetException(ex); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return result.Task;
    }

    private static void Exercise()
    {
        var document = new DocumentSnapshot("test", "Hello world");
        var session = new TranslationSession();
        session.SetDocument(document);
        bool approve = false;
        var dialog = new TranslationSettings(session, document, "guide.md", _ => approve)
            { ShowActivated = false, ShowInTaskbar = false, Opacity = 0 };
        Exception? failure = null;

        dialog.Loaded += async (_, _) =>
        {
            try
            {
                var choices = dialog.Provider.Items.OfType<ComboBoxItem>().ToArray();
                Check(choices.Select(item => item.Content.ToString()).SequenceEqual(
                    ["Ollama Local", "Ollama Cloud (online API)", "Offline demo (sample phrases only)", "Google Cloud Translation"]),
                    "release provider list");
                Check(dialog.Provider.SelectedItem == dialog.OllamaLocalItem && dialog.OllamaLocalOptions.IsVisible &&
                    !dialog.CredentialOptions.IsVisible && dialog.LocalModel.IsEditable, "Ollama Local defaults");
                foreach (var provider in new[] { dialog.OllamaItem, dialog.GoogleItem })
                {
                    dialog.Provider.SelectedItem = provider;
                    await Until(() => dialog.Translate.IsEnabled);
                    bool google = provider == dialog.GoogleItem;
                    Check(dialog.Direction.Items.Count == 2 && dialog.GoogleOptions.IsVisible == google &&
                        dialog.OllamaOptions.IsVisible != google && dialog.UseCache.IsEnabled != google,
                        "provider controls routed to the selected item");
                }

                await CheckSaveCommand(dialog);
                dialog.Provider.SelectedItem = choices.Single(item => item.Content.ToString()!.StartsWith("Offline demo"));
                await Until(() => dialog.Translate.IsEnabled);
                dialog.Translate.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Until(() => dialog.JobStatus.Text.Contains("cancelled"));
                Check(session.Variant == null, "declined offline preview");
                approve = true;
                dialog.Translate.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }
            catch (Exception ex) { failure = ex; dialog.Close(); }
        };

        bool? accepted = dialog.ShowDialog();
        if (failure != null) throw failure;
        Check(accepted == true && session.Variant is { ProviderId: "offline-preview", ChangedSegments: 1 }, "offline preview result");
    }

    private static async Task CheckSaveCommand(TranslationSettings dialog)
    {
        var saveCommand = new MarkdownSaveCommand();
        int picks = 0, writes = 0;
        bool active = true;
        string? selection = null;
        Task Save() => saveCommand.RunAsync(dialog.Dispatcher, () => active, () => { picks++; return selection; },
            _ => { writes++; return Task.CompletedTask; }, error => throw new Exception(error));
        var cancelled = Save();
        Check(picks == 0, "picker opened during message dispatch");
        await Save();
        await cancelled;
        Check(picks == 1 && writes == 0, "cancel or duplicate save");
        selection = "translated.md";
        await Save();
        Check(picks == 2 && writes == 1, "confirmed save");
        var stale = Save();
        active = false;
        await stale;
        Check(picks == 2 && writes == 1, "stale picker");
    }

    private static async Task Until(Func<bool> ready)
    {
        var limit = System.Diagnostics.Stopwatch.StartNew();
        while (!ready())
        {
            if (limit.Elapsed.TotalSeconds > 8) throw new TimeoutException("WPF state transition");
            await Task.Delay(10);
        }
    }

    private static void Check(bool condition, string description)
    {
        if (!condition) throw new Exception(description);
    }
}
