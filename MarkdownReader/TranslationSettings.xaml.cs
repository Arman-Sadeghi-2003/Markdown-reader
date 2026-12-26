using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using MarkdownReader.Translation;

namespace MarkdownReader;

public partial class TranslationSettings : Window
{
    private readonly AzureCredentialStore credentials = new(AzureFiles.DefaultDirectory);
    private readonly CancellationTokenSource lifetime = new();

    private readonly TranslationSession session;
    private readonly DocumentSnapshot? snapshot;
    private CancellationTokenSource? job;
    private readonly record struct Choice(LanguagePair Pair)
    {
        public override string ToString() => $"{System.Globalization.CultureInfo.GetCultureInfo(Pair.Source).EnglishName} → {System.Globalization.CultureInfo.GetCultureInfo(Pair.Target).EnglishName}";
    }

    internal TranslationSettings(TranslationSession session, DocumentSnapshot? document)
    {
        this.session = session;
        snapshot = document;
        InitializeComponent();
        UseCache.IsChecked = session.ReuseEnabled;
        PersistCache.IsChecked = session.PersistentEnabled;
        PersistCache.Click += (_, _) => CacheAction(() => session.SetPersistence(PersistCache.IsChecked == true));
        UseCache.Checked += (_, _) => session.ReuseEnabled = true;
        UseCache.Unchecked += (_, _) => session.ReuseEnabled = false;
        Direction.ItemsSource = PreviewProvider.Directions.Select(pair => new Choice(pair)).ToArray();
        Direction.SelectedIndex = 0;
        Translate.IsEnabled = false;
        RefreshStatus();
        Coverage.Text = document is null ? "Open a document to estimate translation coverage." : "Estimating coverage…";
        Loaded += async (_, _) =>
        {
            if (document is null) return;
            try
            {
                var token = lifetime.Token;
                var plan = await Task.Run(() => TranslationPlan.Create(document, token), token);
                if (token.IsCancellationRequested) return;
                int count = plan.Edits.Sum(edit => edit.Text.EnumerateRunes().Count());
                Translate.IsEnabled = plan.Edits.Count > 0;
                Coverage.Text = $"{plan.Edits.Count:N0} eligible segments · {count:N0} estimated characters\n" +
                    $"{plan.Preserved.Count:N0} source ranges preserved";
            }
            catch (OperationCanceledException) { }
            catch (InvalidDataException ex) { Coverage.Text = ex.Message; }
        };
        Closed += (_, _) => { lifetime.Cancel(); lifetime.Dispose(); };
    }

    private async void Translate_Click(object sender, RoutedEventArgs e)
    {
        if (job != null || snapshot == null || session.CurrentDocument != snapshot || Direction.SelectedItem is not Choice choice) return;
        if (MessageBox.Show(this, $"Translate {System.IO.Path.GetFileName(((MainWindow)Owner).ActivePath)} using the offline mock?\n{choice}\n{Coverage.Text}",
            "Translation consent", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        using var operation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        job = operation;
        Direction.IsEnabled = Translate.IsEnabled = false;
        CancelJob.IsEnabled = true;
        JobStatus.Text = "Planning translation…";
        using var mock = new PreviewProvider { Progress = (done, total) => Dispatcher.BeginInvoke(new Action(() =>
        {
            if (job == operation) JobStatus.Text = $"Translating {done} of {total} segments…";
        })) };
        try
        {
            var result = await session.TranslateAsync(mock, choice.Pair, PreviewProvider.Directions, operation.Token,
                UseCache.IsChecked == true);
            if (!operation.IsCancellationRequested && session.CurrentDocument == snapshot)
            {
                ((MainWindow)Owner).ShowTranslation(result.ChangedSegments);
                DialogResult = true;
            }
        }
        catch (OperationCanceledException) { JobStatus.Text = "Translation cancelled."; }
        catch (Exception) { JobStatus.Text = "The preview could not be completed. You can retry."; }
        finally
        {
            job = null;
            Direction.IsEnabled = Translate.IsEnabled = true;
            CancelJob.IsEnabled = false;
        }
    }

    private void CacheAction(Action action)
    {
        try { action(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            PersistCache.IsChecked = session.PersistentEnabled;
            JobStatus.Text = "Windows could not update the translation cache.";
        }
    }

    private void ClearCache_Click(object sender, RoutedEventArgs e) => CacheAction(() =>
    {
        session.ClearCache();
        JobStatus.Text = "Cached translations cleared.";
    });

    private void Cancel_Click(object sender, RoutedEventArgs e) => job?.Cancel();

    private void KeyChanged(object sender, RoutedEventArgs e)
    {
        using var entry = KeyInput.SecurePassword;
        SaveKey.IsEnabled = entry.Length > 0;
    }

    private void RefreshStatus()
    {
        RemoveKey.IsEnabled = credentials.Exists;
        Status.Text = RemoveKey.IsEnabled ? "A key is saved for this Windows user." : "No key saved.";
    }

    private void Save_Click(object sender, RoutedEventArgs e) => ChangeKey(true);
    private void Remove_Click(object sender, RoutedEventArgs e) => ChangeKey(false);

    private void ChangeKey(bool save)
    {
        try
        {
            if (save) credentials.Save(KeyInput.Password);
            else credentials.Remove();
            KeyInput.Clear();
            RefreshStatus();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException or ArgumentException)
        {
            Status.Text = "Could not update the saved key.";
        }
    }
}
