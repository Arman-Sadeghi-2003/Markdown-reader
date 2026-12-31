using Microsoft.Web.WebView2.Core;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows;

namespace MarkdownReader
{
	/// <summary>
	/// Interaction logic for MainWindow.xaml
	/// </summary>
	public partial class MainWindow : Window
	{
		// Base directory of our bundled web assets
		private static readonly string WebRoot =
			Path.Combine(AppContext.BaseDirectory, "Web");

		private const string ViewerOrigin = "https://app.local/";
		private const string ViewerUrl = ViewerOrigin + "viewer.html";

		// Extensions we are willing to open. Anything else gets an explanation
		// rather than silence.
		private static readonly string[] SupportedExtensions =
			[.. FileAssociation.Extensions, ".txt"];

		// The viewer is only scriptable once the page has loaded. Until then any
		// requested file is parked in _pendingPath and opened on ready.
		private bool _webViewReady;
		private string? _pendingPath;

		// The document on screen. Reloading the page (F5) throws away all of its
		// state, so we re-open this from disk once the fresh page is ready.
		private string? _currentPath;
		private string? _imageDocumentId;
        private readonly Translation.MarkdownSaveCommand saveMarkdown = new();
		private int _openRequest;
		private readonly Translation.TranslationSession _translation = new(Translation.PersistentCache.ForUser());

		private static readonly JsonSerializerOptions WebMessageJson = new(JsonSerializerDefaults.Web);
		private sealed record ImageRequest(string? Type, string? DocumentId, int Id, string? Path);

		// Set by ContentLoading, which fires only for a genuinely new document.
		// Jumping to an anchor inside the page must not trigger a re-render — that
		// would throw away the reader's scroll position.
		private bool _freshDocument;

		public MainWindow()
		{
			InitializeComponent();
			Closed += (_, _) =>
			{
				_translation.SetDocument(null);
				_imageDocumentId = null;
				_openRequest++;
			};
			InitializeWebViewAsync();
		}

		/// <summary>
		/// Reads a text file without assuming UTF-8.
		///
		/// A BOM decides it outright. Otherwise the bytes are decoded as UTF-8 with
		/// strict validation, and only if that fails do we fall back to the system's
		/// ANSI code page — which is what legacy editors on a Persian or Arabic
		/// Windows install (Windows-1256) actually wrote.
		/// </summary>
		private static async Task<string> ReadTextAsync(string path)
		{
			var bytes = await File.ReadAllBytesAsync(path);

			// Byte order marks are unambiguous — trust them
			if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
				return new UTF8Encoding(false).GetString(bytes, 3, bytes.Length - 3);

			if (bytes.Length >= 4 && bytes[0] == 0xFF && bytes[1] == 0xFE && bytes[2] == 0x00 && bytes[3] == 0x00)
				return new UTF32Encoding(false, false).GetString(bytes, 4, bytes.Length - 4);

			if (bytes.Length >= 4 && bytes[0] == 0x00 && bytes[1] == 0x00 && bytes[2] == 0xFE && bytes[3] == 0xFF)
				return new UTF32Encoding(true, false).GetString(bytes, 4, bytes.Length - 4);

			if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
				return new UnicodeEncoding(false, false).GetString(bytes, 2, bytes.Length - 2);

			if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
				return new UnicodeEncoding(true, false).GetString(bytes, 2, bytes.Length - 2);

			// No BOM: valid UTF-8 is overwhelmingly the common case, and strict
			// decoding tells us for certain whether these bytes are UTF-8 at all.
			try
			{
				return new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes);
			}
			catch (DecoderFallbackException)
			{
				return DecodeLegacy(bytes);
			}
		}

		/// <summary>
		/// Decodes bytes that are definitely not UTF-8, choosing between Windows-1256
		/// (Persian / Arabic) and the system's ANSI code page.
		///
		/// The system code page alone is not enough: a Persian file opened on a
		/// Western install would decode as Latin mojibake. The tell is run length —
		/// in Arabic-script text whole words are high bytes, so runs are long, while
		/// Western text has isolated accented characters between ASCII letters.
		/// </summary>
		private static string DecodeLegacy(byte[] bytes)
		{
			return LooksLikeArabicCodePage(bytes)
				? GetEncodingOrFallback(1256).GetString(bytes)
				: GetEncodingOrFallback(CultureInfo.CurrentCulture.TextInfo.ANSICodePage)
					.GetString(bytes);
		}

		private const int ArabicRunThreshold = 3;

		private static bool LooksLikeArabicCodePage(byte[] bytes)
		{
			var run = 0;
			var longRuns = 0;
			var highBytes = 0;

			foreach (var b in bytes)
			{
				if (b >= 0x80)
				{
					highBytes++;
					if (++run == ArabicRunThreshold) longRuns++;
				}
				else
				{
					run = 0;
				}
			}

			// Needs enough high bytes to judge at all, and most of them should sit
			// in runs long enough to be words rather than stray accents.
			return highBytes >= 8 && longRuns >= 2;
		}

		private static Encoding GetEncodingOrFallback(int codePage)
		{
			try
			{
				return Encoding.GetEncoding(codePage);
			}
			catch (Exception)
			{
				return Encoding.Latin1;
			}
		}

		private static bool IsSupported(string path) =>
			SupportedExtensions.Contains(
				Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

		// ── WebView2 initialization ───────────────────────────────────────────────

		private async void InitializeWebViewAsync()
		{
			try
			{
				var userDataFolder = Path.Combine(
					Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
					"MarkdownReader");

				var env = await CoreWebView2Environment.CreateAsync(
					browserExecutableFolder: null,
					userDataFolder: userDataFolder);

				await WebView.EnsureCoreWebView2Async(env);

				WebView.CoreWebView2.SetVirtualHostNameToFolderMapping(
					"app.local",
					WebRoot,
					CoreWebView2HostResourceAccessKind.Allow);

				// The WebView covers the whole window and, left to itself, swallows
				// external drops — Chromium would try to navigate to the file. Turning
				// it off lets the drop reach the WPF window, which gets the real path.
				WebView.AllowExternalDrop = false;

				WebView.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;

				// The web layer logs diagnostics to the console, which is unreachable
				// with DevTools off — so keep them for development builds only.
#if DEBUG
				WebView.CoreWebView2.Settings.AreDevToolsEnabled = true;
#else
				WebView.CoreWebView2.Settings.AreDevToolsEnabled = false;
#endif

				// Wait for the page to finish loading before declaring ready
				WebView.CoreWebView2.NavigationCompleted += OnNavigationCompleted;
				WebView.CoreWebView2.WebMessageReceived += OnWebMessageReceived;

				// Anchor links and link-following both change history without
				// necessarily completing a navigation, so track them separately
				WebView.CoreWebView2.HistoryChanged += (_, _) => UpdateNavigationState();

				// Only raised when a new document starts loading, never for an
				// in-page anchor jump
				WebView.CoreWebView2.ContentLoading += (_, _) =>
				{
					_translation.SetDocument(null);
					_freshDocument = true;
				};

				WebView.CoreWebView2.Navigate(ViewerUrl);
			}
			catch (Exception ex)
			{
				MessageBox.Show(
					$"The viewer could not be started.\n\n{ex.Message}",
					"Markdown Reader",
					MessageBoxButton.OK,
					MessageBoxImage.Error);
			}
		}

		/// <summary>
		/// True when the WebView is showing our own viewer rather than a page the
		/// user reached by following a link. Nothing may be scripted into a page we
		/// do not own.
		/// </summary>
		private bool IsViewerPage() =>
			IsViewerLocation(WebView.CoreWebView2?.Source);

		private static bool IsViewerLocation(string? source) =>
			Uri.TryCreate(source, UriKind.Absolute, out var uri) &&
			uri.GetLeftPart(UriPartial.Path).Equals(ViewerUrl, StringComparison.Ordinal);

		private async void OnWebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
		{
			if (!IsViewerLocation(e.Source) || !IsViewerPage() || _currentPath is not string path)
				return;

			if (e.WebMessageAsJson.Length > 16384) return;
            ImageRequest? request;
			try
			{
				request = JsonSerializer.Deserialize<ImageRequest>(e.WebMessageAsJson, WebMessageJson);
			}
			catch (JsonException)
			{
				return;
			}

			if (request is { Type: "save-translation" } && request.DocumentId == _imageDocumentId &&
                _translation.Variant is { } variant && variant.OperationId.ToString() == request.Path)
            {
                bool Current() => IsLoaded && IsViewerPage() && _currentPath == path &&
                    _imageDocumentId == variant.Original.Id && ReferenceEquals(_translation.Variant, variant);
                await saveMarkdown.RunAsync(Dispatcher, Current, () => ChooseMarkdownDestination(path, variant),
                    destination => Translation.MarkdownSave.SaveAsync(path, destination, variant.Markdown,
                        count => MessageBox.Show(this, $"Copy {count} referenced images into the destination folder?",
                            "Save translated Markdown", MessageBoxButton.YesNo) == MessageBoxResult.Yes, Current),
                    message => MessageBox.Show(this, message, "Save translated Markdown"));
                return;
            }

            if (request is not { Type: "document-image", DocumentId: not null, Id: > 0, Path: not null } ||
				request.DocumentId != _imageDocumentId)
				return;

			var dataUrl = await DocumentImages.ReadDataUrlAsync(path, request.Path);
			if (request.DocumentId != _imageDocumentId || !IsViewerPage()) return;

			var response = JsonSerializer.Serialize(new
			{
				type = "document-image",
				documentId = request.DocumentId,
				id = request.Id,
				dataUrl
			});
			WebView.CoreWebView2!.PostWebMessageAsJson(response);
		}

		private void UpdateNavigationState()
		{
			var core = WebView.CoreWebView2;

			BackButton.IsEnabled = core?.CanGoBack == true;
			ForwardButton.IsEnabled = core?.CanGoForward == true;

			// Useful either to come home from a link, or to re-render the document
			DocumentButton.IsEnabled =
				core is not null && (_currentPath is not null || !IsViewerPage());
		}

		private void OnNavigationCompleted(
			object? sender, CoreWebView2NavigationCompletedEventArgs e)
		{
			UpdateNavigationState();

			if (!e.IsSuccess)
			{
				SubtitleLabel.Text = "That page could not be loaded.";
				return;
			}

			// The user followed a link out of the document. Show where they are and
			// touch nothing else — in particular, never inject the document into a
			// page we do not own.
			if (!IsViewerPage())
			{
				SubtitleLabel.Text = WebView.CoreWebView2!.Source;
				return;
			}

			// A second successful navigation to the viewer means the page was
			// reloaded (F5) or the user came back from a link, not that we started up.
			var reloaded = _webViewReady;
			var fresh = _freshDocument;
			_freshDocument = false;
			_webViewReady = true;

			// Anything the user asked for while we were still loading
			if (_pendingPath is not null)
			{
				var path = _pendingPath;
				_pendingPath = null;
				OpenFile(path);
				return;
			}

			// A fresh page is blank, so put the document back — read from disk, so
			// this also picks up edits made to the file since it was opened.
			if (reloaded && fresh && _currentPath is not null)
				OpenFile(_currentPath);
		}

		// ── Browser navigation ────────────────────────────────────────────────────

		private void BackButton_Click(object sender, RoutedEventArgs e)
		{
			if (WebView.CoreWebView2?.CanGoBack == true)
				WebView.CoreWebView2.GoBack();
		}

		private void ForwardButton_Click(object sender, RoutedEventArgs e)
		{
			if (WebView.CoreWebView2?.CanGoForward == true)
				WebView.CoreWebView2.GoForward();
		}

		private void DocumentButton_Click(object sender, RoutedEventArgs e)
		{
			if (WebView.CoreWebView2 is null) return;

			// Away on a linked page: come home. The document is restored by
			// OnNavigationCompleted once the viewer has loaded.
			if (!IsViewerPage())
			{
				WebView.CoreWebView2.Navigate(ViewerUrl);
				return;
			}

			// Already home: re-render from disk, which doubles as a reset
			if (_currentPath is not null)
				OpenFile(_currentPath);
		}

		// ── Public API: open a file ───────────────────────────────────────────────

		private async void TranslationSettings_Click(object sender, RoutedEventArgs e)
        {
            var core = WebView.CoreWebView2;
            var document = IsViewerPage() ? _translation.CurrentDocument : null;
            if (document != null && core != null)
            {
                string mode;
                try { mode = await core.ExecuteScriptAsync("document.getElementById('previewMode')?.value"); }
                catch (Exception) { return; }
                if (!IsViewerPage() || _translation.CurrentDocument != document) return;
                if (mode == "\"compatibility\"")
                {
                    MessageBox.Show(this, "Select Markdown or Plain text preview to translate this document.", "Translation");
                    return;
                }
                var sourceMode = mode == "\"plain\"" ? Translation.SourceMode.PlainText : Translation.SourceMode.Markdown;
                if (document.Mode != sourceMode)
                {
                    document = document with { Mode = sourceMode };
                    _translation.SetDocument(document);
                }
            }
            if (new TranslationSettings(_translation, document, Path.GetFileName(_currentPath)) { Owner = this }.ShowDialog() == true &&
                _translation.Variant is { } variant) ShowTranslation(variant.ChangedSegments);
        }

        internal string? ActivePath => _currentPath;

        internal void ShowTranslation(int changed)
        {
            var variant = _translation.Variant;
            if (variant == null || !IsViewerPage() || variant.Original.Id != _imageDocumentId) return;
            WebView.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(new
            {
                type = "translation-preview", documentId = variant.Original.Id, operationId = variant.OperationId,
                markdown = variant.Markdown, target = variant.Pair.Target, source = variant.Pair.Source,
                provider = variant.ProviderId, changed, total = variant.Coverage.Edits.Count
            }));
        }

        private string? ChooseMarkdownDestination(string path, Translation.DocumentVariant variant)
        {
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                FileName = $"{Path.GetFileNameWithoutExtension(path)}.{variant.Pair.Target}.md",
                InitialDirectory = Path.GetDirectoryName(Path.GetFullPath(path)),
                Filter = "Markdown (*.md)|*.md", DefaultExt = ".md", OverwritePrompt = true
            };
            return dialog.ShowDialog(this) == true ? dialog.FileName : null;
        }

        public async void OpenFile(string path)
		{
			if (!IsSupported(path))
			{
				MessageBox.Show(
					$"“{Path.GetFileName(path)}” is not a Markdown file.\n\n" +
					$"Supported types: {string.Join(", ", SupportedExtensions)}",
					"Markdown Reader",
					MessageBoxButton.OK,
					MessageBoxImage.Information);
				return;
			}

			_translation.SetDocument(null);
			var openRequest = ++_openRequest;

			// The page cannot be scripted yet — remember it and open on ready
			if (!_webViewReady || WebView.CoreWebView2 is null)
			{
				_pendingPath = path;
				return;
			}

			// The user is off on a linked page. Go back to the viewer first and let
			// the navigation handler open the file there; scripting it into someone
			// else's page would hand them the document.
			if (!IsViewerPage())
			{
				_pendingPath = path;
				WebView.CoreWebView2.Navigate(ViewerUrl);
				return;
			}

			string markdown;
			try
			{
				markdown = await ReadTextAsync(path);
			}
			catch (Exception ex)
			{
				if (openRequest != _openRequest) return;
				MessageBox.Show(
					$"“{Path.GetFileName(path)}” could not be opened.\n\n{ex.Message}",
					"Markdown Reader",
					MessageBoxButton.OK,
					MessageBoxImage.Warning);
				return;
			}

			if (openRequest != _openRequest || !IsViewerPage()) return;

			var fileName = Path.GetFileName(path);

			// Remembered so a page reload, or a trip out to a link, can restore it
			var sameDocument = string.Equals(_currentPath, path, StringComparison.OrdinalIgnoreCase);
			_currentPath = path;
			_imageDocumentId = Guid.NewGuid().ToString("N");
			_translation.SetDocument(new(_imageDocumentId, markdown,
				Path.GetExtension(path).Equals(".txt", StringComparison.OrdinalIgnoreCase)
					? Translation.SourceMode.PlainText : Translation.SourceMode.Markdown));
			UpdateNavigationState();

			// Update title bar
			TitleLabel.Text = fileName;
			SubtitleLabel.Text = path;
			Title = $"{fileName} — Markdown Reader";

			// Send the content and an opaque ID so image replies from an earlier
			// document cannot appear in the newly opened one.
			var payload = JsonSerializer.Serialize(markdown);
			var sameDocumentJson = JsonSerializer.Serialize(sameDocument);
			var imageDocumentJson = JsonSerializer.Serialize(_imageDocumentId);
			await WebView.CoreWebView2.ExecuteScriptAsync(
				$"window.__renderMarkdown({payload}, {sameDocumentJson}, {imageDocumentJson});");
		}

		// ── Drag & Drop ───────────────────────────────────────────────────────────

		private void Window_DragOver(object sender, DragEventArgs e)
		{
			if (e.Data.GetDataPresent(DataFormats.FileDrop))
			{
				var files = (string[])e.Data.GetData(DataFormats.FileDrop)!;
				if (files.Any(IsSupported))
				{
					e.Effects = DragDropEffects.Copy;
					DropOverlay.Visibility = Visibility.Visible;
					e.Handled = true;
					return;
				}
			}
			e.Effects = DragDropEffects.None;
			e.Handled = true;
		}

		private void Window_Drop(object sender, DragEventArgs e)
		{
			DropOverlay.Visibility = Visibility.Collapsed;

			if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;

			var files = (string[])e.Data.GetData(DataFormats.FileDrop)!;
			var mdFile = files.FirstOrDefault(IsSupported);

			if (mdFile != null)
				OpenFile(mdFile);
		}

		// Hide the overlay when the drag leaves the window
		protected override void OnDragLeave(DragEventArgs e)
		{
			base.OnDragLeave(e);
			DropOverlay.Visibility = Visibility.Collapsed;
		}

		// ── Open File dialog ──────────────────────────────────────────────────────

		private void OpenButton_Click(object sender, RoutedEventArgs e)
		{
			var patterns = string.Join(";", SupportedExtensions.Select(extension => "*" + extension));
			var dialog = new Microsoft.Win32.OpenFileDialog
			{
				Title = "Open Markdown File",
				Filter = $"Markdown Files ({patterns})|{patterns}|All Files (*.*)|*.*",
				CheckFileExists = true
			};

			if (dialog.ShowDialog() == true)
				OpenFile(dialog.FileName);
		}
	}
}
