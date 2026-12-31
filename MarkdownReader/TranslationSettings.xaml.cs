using System.IO;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using MarkdownReader.Translation;

namespace MarkdownReader;

public partial class TranslationSettings : Window
{
    private readonly AzureCredentialStore credentials = new(AzureFiles.DefaultDirectory);
    private static readonly string OllamaDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MarkdownReader", "OllamaCloud");
    private static readonly string OllamaSettingsPath = Path.Combine(OllamaDirectory, "settings.json");
    private readonly AzureCredentialStore ollamaCredentials = new(OllamaDirectory);
    private sealed record OllamaPreferences(string Model, int TokenBudget);
    private static readonly string LocalSettingsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MarkdownReader", "OllamaLocal", "settings.json");
    private sealed record LocalPreferences(string BaseUrl, string Model, int TimeoutSeconds);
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
        LoadOllamaPreferences();
        LoadLocalPreferences();
        UseCache.IsChecked = session.ReuseEnabled;
        PersistCache.IsChecked = session.PersistentEnabled;
        PersistCache.Click += (_, _) => CacheAction(() => session.SetPersistence(PersistCache.IsChecked == true));
        UseCache.Checked += (_, _) => session.ReuseEnabled = true;
        UseCache.Unchecked += (_, _) => session.ReuseEnabled = false;
        Provider.SelectionChanged += (_, _) => SelectProvider();
        SelectProvider();
        Translate.IsEnabled = false;
        Coverage.Text = document is null ? "Open a document to estimate translation coverage." : "Estimating coverage…";
        Loaded += (_, _) => EstimateCoverage();
        Closed += (_, _) => { lifetime.Cancel(); lifetime.Dispose(); };
    }

    private async void EstimateCoverage()
    {
        int version = ++coverageVersion;
        Translate.IsEnabled = false;
        if (snapshot == null) return;
        bool api = MyMemorySelected || OllamaSelected || OllamaLocalSelected;
        Coverage.Text = "Estimating coverage…";
        var token = lifetime.Token;
        try
        {
            var plan = await Task.Run(() => TranslationPlan.Create(snapshot, token, api), token);
            if (version != coverageVersion || token.IsCancellationRequested) return;
            int units = plan.Edits.Sum(edit => edit.Text.Length);
            Coverage.Text = $"{plan.Edits.Count:N0} eligible segments" +
                (OllamaSelected || OllamaLocalSelected ? "" : $" · {units:N0} UTF-16 units before cache lookup") + "\n" +
                $"{plan.Preserved.Count:N0} source ranges preserved";
            Translate.IsEnabled = job == null && plan.Edits.Count > 0;
        }
        catch (OperationCanceledException) { }
        catch (InvalidDataException ex) { if (version == coverageVersion) Coverage.Text = ex.Message; }
    }

    private bool MyMemorySelected => Provider.SelectedItem == MyMemoryItem;
    private bool GoogleSelected => Provider.SelectedIndex == 1;
    private bool OllamaSelected => Provider.SelectedItem == OllamaItem;
    private bool OllamaLocalSelected => Provider.SelectedItem == OllamaLocalItem;
    private AzureCredentialStore SelectedCredentials => OllamaSelected ? ollamaCredentials : credentials;

    private void SelectProvider()
    {
        MyMemoryOptions.Visibility = MyMemorySelected ? Visibility.Visible : Visibility.Collapsed;
        OllamaOptions.Visibility = OllamaSelected ? Visibility.Visible : Visibility.Collapsed;
        OllamaLocalOptions.Visibility = OllamaLocalSelected ? Visibility.Visible : Visibility.Collapsed;
        CredentialOptions.Visibility = MyMemorySelected || OllamaLocalSelected ? Visibility.Collapsed : Visibility.Visible;
        KeyInput.Clear();
        var keyName = OllamaSelected ? "Ollama Cloud API key" : "Azure Translator key";
        KeyLabel.Content = "_" + keyName;
        AutomationProperties.SetName(KeyInput, keyName);
        RefreshStatus();
        if (IsLoaded) EstimateCoverage();
        GoogleOptions.Visibility = GoogleSelected ? Visibility.Visible : Visibility.Collapsed;
        UseCache.IsEnabled = PersistCache.IsEnabled = !GoogleSelected;
        var directions = MyMemorySelected ? MyMemoryTranslator.Directions : OllamaSelected ? OllamaCloudTranslationProvider.Directions :
            OllamaLocalSelected ? OllamaLocalTranslationProvider.Directions : GoogleSelected ? GoogleDesktopWorkflow.Directions : PreviewProvider.Directions;
        Direction.ItemsSource = directions.OrderBy(pair => pair.Source).Select(pair => new Choice(pair)).ToArray();
        Direction.SelectedIndex = 0;
    }

    private async void Translate_Click(object sender, RoutedEventArgs e)
    {
        if (job != null || snapshot == null || !ReferenceEquals(session.CurrentDocument, snapshot) || Direction.SelectedItem is not Choice choice) return;
        bool google = GoogleSelected;
        bool api = MyMemorySelected;
        bool ollama = OllamaSelected;
        bool local = OllamaLocalSelected;
        Uri localEndpoint = null!;
        int localTimeout = 0;
        string localModel = LocalModel.Text.Trim();
        if (local)
        {
            if (!TryGetLocalConnection(out localEndpoint, out localTimeout)) return;
            if (!OllamaLocalTranslationProvider.ValidModel(localModel))
            {
                JobStatus.Text = "Select or enter an installed local model ID.";
                return;
            }
        }
        var model = OllamaModel.Text.Trim();
        int tokenBudget = 0;
        if (ollama && (!OllamaCloudTranslationProvider.ValidModel(model) ||
            !int.TryParse(OllamaBudget.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out tokenBudget) ||
            tokenBudget is < 1 or > OllamaCloudTranslationProvider.MaxJobBudget))
        {
            JobStatus.Text = $"Enter a cloud model ID and a token budget from 1 to {OllamaCloudTranslationProvider.MaxJobBudget:N0}.";
            return;
        }
        if (ollama && !ollamaCredentials.Exists)
        {
            JobStatus.Text = "Save your Ollama Cloud API key before translating.";
            return;
        }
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
        OllamaOptions.IsEnabled = OllamaLocalOptions.IsEnabled = CredentialOptions.IsEnabled = false;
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
            async Task<bool> ConfirmOllama(OllamaCloudDisclosure disclosure, CancellationToken token) =>
                await Dispatcher.InvokeAsync(() => !token.IsCancellationRequested && ReferenceEquals(session.CurrentDocument, snapshot) &&
                    confirm($"Send uncached text and nearby eligible prose from {file} to ollama.com?\n{choice}\n{Coverage.Text}\n" +
                        $"Model: {disclosure.Model}. {disclosure.Requests:N0} requests, estimated allowance " +
                        $"{disclosure.EstimatedTokens:N0} of {disclosure.TokenBudget:N0} tokens for this translation.\n" +
                        "Your saved Ollama API key authenticates these requests. Account limits and charges may apply."));
            using var cloudModel = ollama ? CreateOllama(model, tokenBudget, ConfirmOllama) : null;
            if (cloudModel != null) cloudModel.Progress = (done, total) => Dispatcher.BeginInvoke(new Action(() =>
            {
                if (job == operation) JobStatus.Text = $"Ollama Cloud: {done:N0} of {total:N0} segments received…";
            }));
            async Task<bool> ConfirmLocal(OllamaLocalDisclosure disclosure, CancellationToken token) =>
                await Dispatcher.InvokeAsync(() => !token.IsCancellationRequested && ReferenceEquals(session.CurrentDocument, snapshot) &&
                    confirm($"Send uncached text and nearby eligible prose from {file} to {disclosure.Endpoint}?\n" +
                        $"{choice}\n{Coverage.Text}\nLocal model {disclosure.Model} · {disclosure.Requests:N0} translation requests."));
            using var localProvider = local ? CreateLocal(localEndpoint, localModel, localTimeout, ConfirmLocal) : null;
            if (localProvider != null) localProvider.Progress = (done, total) => Dispatcher.BeginInvoke(new Action(() =>
            {
                if (job == operation) JobStatus.Text = $"Ollama Local: {done:N0} of {total:N0} segments received…";
            }));
            if (!api && !google && !ollama && !local && !Consent()) throw new OperationCanceledException();
            var result = online != null
                ? await session.TranslateAsync(online, choice.Pair, MyMemoryTranslator.Directions, operation.Token,
                    UseCache.IsChecked == true, snapshot)
                : cloudModel != null
                ? await session.TranslateAsync(cloudModel, choice.Pair, OllamaCloudTranslationProvider.Directions, operation.Token,
                    UseCache.IsChecked == true, snapshot)
                : localProvider != null
                ? await session.TranslateAsync(localProvider, choice.Pair, OllamaLocalTranslationProvider.Directions, operation.Token,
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
        catch (OllamaTranslationException ex) when (local) { JobStatus.Text = LocalFailureMessage(ex.Reason); }
        catch (OllamaTranslationException ex)
        {
            JobStatus.Text = ex.Reason switch
            {
                OllamaFailure.Declined => "Request declined. Select Translate to review consent again.",
                OllamaFailure.Input => "Ollama Cloud could not use this input. Check the model ID or try shorter paragraphs.",
                OllamaFailure.Budget => "This translation exceeds the local token budget. Increase the budget or use a smaller document.",
                OllamaFailure.Authentication => "Ollama Cloud rejected the API key. Save a valid key and retry.",
                OllamaFailure.Access => "Ollama Cloud denied access. Check your account and model permissions.",
                OllamaFailure.Quota => "Ollama Cloud reported an account usage or payment limit. Check your Ollama account.",
                OllamaFailure.RateLimited => "Ollama Cloud is limiting requests or usage. Check your account limits before retrying.",
                OllamaFailure.Model => "The Ollama Cloud model is unavailable. Check the hosted model ID.",
                OllamaFailure.Timeout => "The Ollama Cloud request timed out. You can retry.",
                OllamaFailure.Transport => "Ollama Cloud could not finish the request. Check your connection and retry.",
                _ => "Ollama Cloud returned an unusable translation. Try again or choose another cloud model."
            };
        }
        catch (InvalidDataException) when (api || ollama || local) { JobStatus.Text = "Translation failed document validation. Keep the original or retry."; }
        catch (Exception ex) when (local && ex is IOException or UnauthorizedAccessException)
        { JobStatus.Text = "Could not save Ollama Local settings. Check Windows folder access and retry."; }
        catch (Exception ex) when (ollama && ex is IOException or UnauthorizedAccessException or CryptographicException)
        { JobStatus.Text = "Could not read the saved Ollama Cloud key or write settings. Check Windows folder access and save your key."; }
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
            OllamaOptions.IsEnabled = OllamaLocalOptions.IsEnabled = CredentialOptions.IsEnabled = true;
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
        RemoveKey.IsEnabled = SelectedCredentials.Exists;
        Status.Text = RemoveKey.IsEnabled ? "A key is saved for this Windows user." : "No key saved.";
    }

    private void Save_Click(object sender, RoutedEventArgs e) => ChangeKey(true);
    private void Remove_Click(object sender, RoutedEventArgs e) => ChangeKey(false);

    private void ChangeKey(bool save)
    {
        try
        {
            if (save)
            {
                var key = OllamaSelected ? KeyInput.Password.Trim() : KeyInput.Password;
                if (OllamaSelected && !OllamaCloudTranslationProvider.ValidKey(key))
                    throw new ArgumentException("Invalid Ollama Cloud key.");
                SelectedCredentials.Save(key);
            }
            else SelectedCredentials.Remove();
            KeyInput.Clear();
            RefreshStatus();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException or ArgumentException)
        {
            Status.Text = "Could not update the saved key.";
        }
    }

    private void LoadOllamaPreferences()
    {
        var preferences = new OllamaPreferences("gemma4:31b", 100_000);
        try
        {
            if (File.Exists(OllamaSettingsPath))
                preferences = JsonSerializer.Deserialize<OllamaPreferences>(File.ReadAllBytes(OllamaSettingsPath)) ?? preferences;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { }
        OllamaModel.Text = preferences.Model;
        OllamaBudget.Text = preferences.TokenBudget.ToString(CultureInfo.InvariantCulture);
    }

    private OllamaCloudTranslationProvider CreateOllama(string model, int tokenBudget,
        Func<OllamaCloudDisclosure, CancellationToken, Task<bool>> consent)
    {
        var key = ollamaCredentials.Read();
        AzureFiles.Write(OllamaSettingsPath, JsonSerializer.SerializeToUtf8Bytes(new OllamaPreferences(model, tokenBudget)));
        return new(key, model, tokenBudget, consent);
    }

    private void LoadLocalPreferences()
    {
        var preferences = new LocalPreferences(OllamaLocalTranslationProvider.DefaultBaseUrl, "",
            OllamaLocalTranslationProvider.DefaultTimeoutSeconds);
        try
        {
            if (File.Exists(LocalSettingsPath))
                preferences = JsonSerializer.Deserialize<LocalPreferences>(File.ReadAllBytes(LocalSettingsPath)) ?? preferences;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { }
        LocalBaseUrl.Text = preferences.BaseUrl;
        LocalModel.Text = preferences.Model;
        LocalTimeout.Text = preferences.TimeoutSeconds.ToString(CultureInfo.InvariantCulture);
    }

    private OllamaLocalTranslationProvider CreateLocal(Uri endpoint, string model, int timeout,
        Func<OllamaLocalDisclosure, CancellationToken, Task<bool>> consent)
    {
        AzureFiles.Write(LocalSettingsPath, JsonSerializer.SerializeToUtf8Bytes(
            new LocalPreferences(endpoint.AbsoluteUri.TrimEnd('/'), model, timeout)));
        return new(endpoint, model, timeout, consent);
    }

    private bool TryGetLocalConnection(out Uri endpoint, out int timeout)
    {
        timeout = 0;
        if (!OllamaLocalTranslationProvider.TryNormalizeBaseUrl(LocalBaseUrl.Text.Trim(), out endpoint))
        {
            JobStatus.Text = "Enter an HTTP or HTTPS Ollama base URL ending in /v1. Use localhost or a private IP address.";
            return false;
        }
        if (!int.TryParse(LocalTimeout.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out timeout) ||
            timeout is < 1 or > OllamaLocalTranslationProvider.MaxTimeoutSeconds)
        {
            JobStatus.Text = $"Enter a request timeout from 1 to {OllamaLocalTranslationProvider.MaxTimeoutSeconds} seconds.";
            return false;
        }
        return true;
    }

    private async void DiscoverLocalModels_Click(object sender, RoutedEventArgs e)
    {
        if (job != null || !OllamaLocalSelected || !TryGetLocalConnection(out var endpoint, out int timeout)) return;
        using var operation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        job = operation;
        Provider.IsEnabled = OllamaLocalOptions.IsEnabled = Translate.IsEnabled = false;
        CancelJob.IsEnabled = true;
        JobStatus.Text = "Looking for installed Ollama models…";
        try
        {
            string previous = LocalModel.Text;
            var models = await OllamaLocalTranslationProvider.ListModelsAsync(endpoint, timeout, operation.Token);
            operation.Token.ThrowIfCancellationRequested();
            LocalModel.ItemsSource = models;
            LocalModel.Text = previous.Length == 0 && models.Count > 0 ? models[0] : previous;
            JobStatus.Text = models.Count == 0 ? "No local models were found. Install a model in Ollama, then search again."
                : $"Found {models.Count:N0} installed local models.";
        }
        catch (OllamaTranslationException ex) { JobStatus.Text = LocalFailureMessage(ex.Reason); }
        catch (OperationCanceledException) { JobStatus.Text = "Model discovery cancelled."; }
        finally
        {
            job = null;
            Provider.IsEnabled = OllamaLocalOptions.IsEnabled = true;
            CancelJob.IsEnabled = false;
            if (IsVisible) EstimateCoverage();
        }
    }

    private static string LocalFailureMessage(OllamaFailure reason) => reason switch
    {
        OllamaFailure.Input => "Ollama Local could not use this input. Check the model or try shorter paragraphs.",
        OllamaFailure.Declined => "Request declined. Select Translate to review consent again.",
        OllamaFailure.Model => "The selected model is unavailable as an installed local model. Check the server and model ID.",
        OllamaFailure.Timeout => "Ollama Local timed out. Check the server or increase the request timeout.",
        OllamaFailure.Authentication or OllamaFailure.Access => "The configured Ollama server denied access.",
        OllamaFailure.Redirect => "The configured Ollama server redirected the request. Enter the server's direct API URL.",
        OllamaFailure.Transport or OllamaFailure.RateLimited => "Ollama Local could not finish the request. Check that the configured server is running.",
        _ => "The configured Ollama server returned an unusable response."
    };
}
