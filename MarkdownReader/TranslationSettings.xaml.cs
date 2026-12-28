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
    internal delegate MyMemoryTranslator CreateMyMemory(Func<MyMemoryDisclosure, CancellationToken, Task<bool>> consent, string? email);
    private readonly CreateMyMemory createMyMemory;
    private readonly Func<string, bool> confirm;
    private readonly string? file;
    private int coverageVersion;
    private CancellationTokenSource? job;
    private readonly record struct Choice(LanguagePair Pair)
    {
        public override string ToString() => $"{System.Globalization.CultureInfo.GetCultureInfo(Pair.Source).EnglishName} → {System.Globalization.CultureInfo.GetCultureInfo(Pair.Target).EnglishName}";
    }

    internal TranslationSettings(TranslationSession session, DocumentSnapshot? document, string? file,
        CreateMyMemory? createMyMemory = null, Func<string, bool>? confirm = null)
    {
        this.session = session;
        snapshot = document;
        this.file = file;
        this.createMyMemory = createMyMemory ?? ((ask, email) => new MyMemoryTranslator(ask, email));
        this.confirm = confirm ?? (message => MessageBox.Show(this, message, "Translation consent",
            MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes);
        InitializeComponent();
        UseCache.IsChecked = session.ReuseEnabled;
        PersistCache.IsChecked = session.PersistentEnabled;
        PersistCache.Click += (_, _) => CacheAction(() => session.SetPersistence(PersistCache.IsChecked == true));
        UseCache.Checked += (_, _) => session.ReuseEnabled = true;
        UseCache.Unchecked += (_, _) => session.ReuseEnabled = false;
        Provider.SelectionChanged += (_, _) => SelectProvider();
        SelectProvider();
        Translate.IsEnabled = false;
        RefreshStatus();
        Coverage.Text = document is null ? "Open a document to estimate translation coverage." : "Estimating coverage…";
        Loaded += (_, _) => EstimateCoverage();
        Closed += (_, _) => { lifetime.Cancel(); lifetime.Dispose(); };
    }

    private async void EstimateCoverage()
    {
        int version = ++coverageVersion;
        Translate.IsEnabled = false;
        if (snapshot == null) return;
        bool api = MyMemorySelected;
        Coverage.Text = "Estimating coverage…";
        var token = lifetime.Token;
        try
        {
            var plan = await Task.Run(() => TranslationPlan.Create(snapshot, token, api), token);
            if (version != coverageVersion || token.IsCancellationRequested) return;
            int units = plan.Edits.Sum(edit => edit.Text.Length);
            Coverage.Text = $"{plan.Edits.Count:N0} eligible segments · {units:N0} UTF-16 units before cache lookup\n" +
                $"{plan.Preserved.Count:N0} source ranges preserved";
            Translate.IsEnabled = job == null && plan.Edits.Count > 0;
        }
        catch (OperationCanceledException) { }
        catch (InvalidDataException ex) { if (version == coverageVersion) Coverage.Text = ex.Message; }
    }

    private bool MyMemorySelected => Provider.SelectedItem == MyMemoryItem;
    private bool GoogleSelected => Provider.SelectedIndex == 1;

    private void SelectProvider()
    {
        MyMemoryOptions.Visibility = MyMemorySelected ? Visibility.Visible : Visibility.Collapsed;
        AzureOptions.Visibility = MyMemorySelected ? Visibility.Collapsed : Visibility.Visible;
        if (IsLoaded) EstimateCoverage();
        GoogleOptions.Visibility = GoogleSelected ? Visibility.Visible : Visibility.Collapsed;
        UseCache.IsEnabled = PersistCache.IsEnabled = !GoogleSelected;
        var directions = MyMemorySelected ? MyMemoryTranslator.Directions : GoogleSelected ? GoogleDesktopWorkflow.Directions : PreviewProvider.Directions;
        Direction.ItemsSource = directions.OrderBy(pair => pair.Source).Select(pair => new Choice(pair)).ToArray();
        Direction.SelectedIndex = 0;
    }

    private async void Translate_Click(object sender, RoutedEventArgs e)
    {
        if (job != null || snapshot == null || !ReferenceEquals(session.CurrentDocument, snapshot) || Direction.SelectedItem is not Choice choice) return;
        bool google = GoogleSelected;
        bool api = MyMemorySelected;
        string? email = string.IsNullOrWhiteSpace(Email.Text) ? null : Email.Text.Trim();
        var project = GoogleProject.Text.Trim();
        if (google && !System.Text.RegularExpressions.Regex.IsMatch(project, @"\A[a-zA-Z0-9-]+\z"))
        {
            JobStatus.Text = "Enter a Google Cloud project ID or number.";
            return;
        }
        bool Consent() => confirm(
            (google ? $"Send eligible text from {file} to Google Cloud Translation using project {project}? Charges may apply."
                    : $"Try the offline demo on {file}? It matches whole sample phrases such as “Hello world”.") + $"\n{choice}\n{Coverage.Text}");
        using var operation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        job = operation;
        Email.IsEnabled = Provider.IsEnabled = GoogleProject.IsEnabled = Direction.IsEnabled = Translate.IsEnabled = false;
        CancelJob.IsEnabled = true;
        JobStatus.Text = "Planning translation…";
        using var mock = new PreviewProvider { Progress = (done, total) => Dispatcher.BeginInvoke(new Action(() =>
        {
            if (job == operation) JobStatus.Text = $"Translating {done} of {total} segments…";
        })) };
        try
        {
            async Task<bool> ConfirmApi(MyMemoryDisclosure disclosure, CancellationToken token) =>
                await Dispatcher.InvokeAsync(() => !token.IsCancellationRequested && ReferenceEquals(session.CurrentDocument, snapshot) &&
                    confirm($"Send uncached text from {file} to {MyMemoryDisclosure.Destination}?\n{choice}\n{Coverage.Text}\n" +
                        $"{disclosure.Units:N0} UTF-16 units across {disclosure.Requests:N0} requests. Each may be attempted up to {MyMemoryDisclosure.MaximumAttempts} times.\n" +
                        $"Local quota estimate: {disclosure.UsedUnits:N0} of {disclosure.DailyLimit:N0} units used in the past 24 hours. MyMemory enforces its own limit.\n" +
                        (disclosure.BudgetWarning ? "Estimated usage reaches 80% of the local limit.\n" : "") +
                        (disclosure.Email == null ? "No email will be sent." : $"Email sent with each request: {disclosure.Email}")));
            using var online = api ? createMyMemory(ConfirmApi, email) : null;
            if (online != null) online.Progress = (done,total) => Dispatcher.BeginInvoke(new Action(() =>
            {
                if (job == operation) JobStatus.Text = $"MyMemory: {done:N0} of {total:N0} text pieces received…";
            }));
            if (!api && !google && !Consent()) throw new OperationCanceledException();
            var result = online != null
                ? await session.TranslateAsync(online, choice.Pair, MyMemoryTranslator.Directions, operation.Token,
                    UseCache.IsChecked == true, snapshot)
                : google
                ? await new GoogleDesktopWorkflow().RunAsync(session, snapshot, project, choice.Pair, Consent, operation.Token)
                : await session.TranslateAsync(mock, choice.Pair, PreviewProvider.Directions, operation.Token,
                    UseCache.IsChecked == true, snapshot);
            if (!operation.IsCancellationRequested && ReferenceEquals(session.CurrentDocument, snapshot))
            {
                if (!ReferenceEquals(session.Variant, result)) return;
                DialogResult = true;
            }
        }
        catch (MyMemoryException ex)
        {
            JobStatus.Text = ex.Reason switch
            {
                MyMemoryFailure.Declined => "Request declined. Select Translate to review consent again.",
                MyMemoryFailure.Input => "Check the optional email and document size. Use a smaller document if necessary.",
                MyMemoryFailure.LocalBudget => "Local estimated budget reached. Try a smaller document or wait for older usage to expire.",
                MyMemoryFailure.ProviderQuota => "MyMemory reports quota exhaustion. Retry after the provider resets its allowance.",
                MyMemoryFailure.RateLimited => "MyMemory is limiting requests. Wait before retrying.",
                MyMemoryFailure.BudgetUnavailable => "Local usage storage is unavailable. Check disk space and Windows folder access, then retry.",
                MyMemoryFailure.Timeout or MyMemoryFailure.Transport => "MyMemory could not finish the request. Check your connection and retry.",
                _ => "MyMemory returned an unusable response. Retry later."
            };
        }
        catch (InvalidDataException) when (api) { JobStatus.Text = "Translation failed document validation. Keep the original or retry."; }
        catch (OperationCanceledException) { JobStatus.Text = "Translation cancelled."; }
        catch (Exception ex) when (google && ex is FileNotFoundException or DirectoryNotFoundException)
        { JobStatus.Text = "Google user credentials were unavailable. Run gcloud auth application-default login and retry."; }
        catch (System.Net.Http.HttpRequestException) when (google)
        { JobStatus.Text = "Google request failed. Check sign-in, project access, billing and network connectivity."; }
        catch (Exception) { JobStatus.Text = "The preview could not be completed. You can retry."; }
        finally
        {
            job = null;
            Email.IsEnabled = Provider.IsEnabled = GoogleProject.IsEnabled = Direction.IsEnabled = Translate.IsEnabled = true;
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
