using System.Net;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using MarkdownReader;
using MarkdownReader.Translation;

internal static class MyMemoryUiChecks
{
    private sealed class Handler(Func<CancellationToken,Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) => send(token);
    }

    internal static Task<string> Run()
    {
        var result = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            var temp = Directory.CreateTempSubdirectory("reader-ui-");
            try { result.SetResult(Exercise(temp.FullName)); }
            catch (Exception ex) { result.SetException(ex); }
            finally { temp.Delete(true); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return result.Task;
    }

    private static string Exercise(string directory)
    {
        var doc = new DocumentSnapshot("test","# Guide\n\n[Hello](#guide)\n\nWorld\n\n![](local.png)\n\n```mermaid\nflowchart LR\nA[Start] --> B[End]\n```");
        var session = new TranslationSession();
        session.SetDocument(doc);
        int requests = 0;
        bool approve = false;
        string mode = "quota", prompt = "";
        var dialog = new TranslationSettings(session, doc, "guide.md", (ask,email) =>
            new MyMemoryTranslator(ask,email,new MyMemoryBudget(directory,TimeProvider.System),
                new Handler(async token =>
                {
                    Interlocked.Increment(ref requests);
                    if (mode == "cancel" && requests == 3) await Task.Delay(Timeout.Infinite,token);
                    var reply = mode == "quota" ? """{"quotaFinished":true}""" :
                        """{"responseStatus":200,"responseData":{"translatedText":"ترجمه"}}""";
                    return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(reply) };
                }),TimeSpan.Zero), message => { prompt = message; return approve; })
        { ShowActivated = false, ShowInTaskbar = false, Opacity = 0 };
        Exception? failure = null;
        static void Check(bool ok,string message) { if (!ok) throw new Exception(message); }
        static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static async Task Until(Func<bool> ready)
        {
            var limit = System.Diagnostics.Stopwatch.StartNew();
            while (!ready())
            {
                if (limit.Elapsed.TotalSeconds > 8) throw new TimeoutException("WPF state transition");
                await Task.Delay(10);
            }
        }
        dialog.Loaded += async (_,_) =>
        {
            try
            {
                var saveCommand = new MarkdownSaveCommand();
                int picks = 0, writes = 0;
                bool active = true;
                string? selection = null;
                Task Save() => saveCommand.RunAsync(dialog.Dispatcher, () => active, () => { picks++; return selection; },
                    _ => { writes++; return Task.CompletedTask; }, error => throw new Exception(error));
                var cancelled = Save();
                Check(picks == 0, "picker opened during message dispatch");
                await Save(); // Duplicate request before the picker opens.
                await cancelled;
                Check(picks == 1 && writes == 0, "cancel or duplicate save");
                selection = "translated.md";
                await Save();
                Check(picks == 2 && writes == 1, "confirmed save");
                var stale = Save();
                active = false;
                await stale;
                Check(picks == 2 && writes == 1, "stale picker");
                dialog.Provider.SelectedItem = dialog.OllamaLocalItem;
                await Until(() => dialog.Translate.IsEnabled);
                Check(dialog.Direction.Items.Count == 2 && dialog.OllamaLocalOptions.IsVisible && !dialog.CredentialOptions.IsVisible &&
                    dialog.LocalModel.IsEditable && dialog.UseCache.IsEnabled && requests == 0, "Ollama Local settings and coverage");
                dialog.Provider.SelectedItem = dialog.OllamaItem;
                await Until(() => dialog.Translate.IsEnabled);
                Check(dialog.Direction.Items.Count == 2 && dialog.CredentialOptions.IsVisible && dialog.OllamaOptions.IsVisible &&
                    !dialog.MyMemoryOptions.IsVisible && dialog.KeyLabel.Content.ToString()!.Contains("Ollama Cloud") &&
                    dialog.UseCache.IsEnabled && requests == 0, "Ollama settings and coverage");
                dialog.Provider.SelectedItem = dialog.MyMemoryItem;
                await Until(() => dialog.Translate.IsEnabled);
                Check(dialog.Direction.Items.Count == 2 && !dialog.CredentialOptions.IsVisible && !dialog.GoogleOptions.IsVisible &&
                    dialog.UseCache.IsEnabled && dialog.Coverage.Text.Contains("2 eligible"),"MyMemory controls");
                Click(dialog.Translate);
                await Until(() => dialog.JobStatus.Text.Contains("declined"));
                Check(requests == 0 && prompt.Contains("guide.md") && prompt.Contains("api.mymemory.translated.net")
                    && prompt.Contains("Local quota estimate") && prompt.Contains("No email"),"document disclosure");
                approve = true;
                Click(dialog.Translate);
                await Until(() => dialog.JobStatus.Text.Contains("quota exhaustion"));
                mode = "cancel";
                Click(dialog.Translate);
                await Until(() => dialog.JobStatus.Text.Contains("1 of 2") && Volatile.Read(ref requests) == 3);
                Click(dialog.CancelJob);
                await Until(() => dialog.JobStatus.Text.Contains("cancelled"));
                Check(session.Variant == null && dialog.Translate.IsEnabled,"cancel and retry");
                mode = "success";
                Click(dialog.Translate);
            }
            catch (Exception ex) { failure = ex; dialog.Close(); }
        };
        bool? accepted = dialog.ShowDialog();
        if (failure != null) throw failure;
        var variant = session.Variant ?? throw new InvalidOperationException();
        Check(accepted == true && variant.ProviderId == "mymemory" && requests == 5,"UI result");
        var original = Path.Combine(directory, "guide.md");
        File.WriteAllText(original, doc.Source);
        var originalBytes = File.ReadAllBytes(original);
        var image = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAusB9Y9ZlWQAAAAASUVORK5CYII=");
        File.WriteAllBytes(Path.Combine(directory,"local.png"), image);
        var target = Path.Combine(Directory.CreateDirectory(Path.Combine(directory,"export")).FullName,"guide.fa.md");
        var budget = new MyMemoryBudget(directory,TimeProvider.System);
        int used = budget.Used(default);
        Task.Run(() => MarkdownSave.SaveAsync(original,target,variant!.Markdown,n => n == 1,() => session.Variant == variant))
            .GetAwaiter().GetResult();
        Check(File.ReadAllText(target) == variant.Markdown && File.ReadAllBytes(original).SequenceEqual(originalBytes)
            && File.ReadAllBytes(Path.Combine(directory,"export","local.png")).SequenceEqual(image)
            && requests == 5 && budget.Used(default) == used,"separate Save As, assets and quota");
        return JsonSerializer.Serialize(new { original = doc.Source, markdown = variant!.Markdown, provider = variant.ProviderId,
            documentId = doc.Id, type = "translation-preview", target = variant.Pair.Target, source = variant.Pair.Source,
            changed = variant.ChangedSegments, total = variant.Coverage.Edits.Count });
    }
}
