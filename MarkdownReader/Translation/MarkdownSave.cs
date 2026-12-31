using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Markdig;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using Microsoft.Win32.SafeHandles;

namespace MarkdownReader.Translation;

internal static class MarkdownSave
{
    internal static async Task SaveAsync(string source, string destination, string markdown,
        Func<int, bool> approveCopy, Func<bool> current)
    {
        source = Path.GetFullPath(source);
        destination = Path.GetFullPath(destination);
        var directory = Path.GetDirectoryName(destination)!;
        if (string.Equals(source, destination, StringComparison.OrdinalIgnoreCase) ||
            File.Exists(destination) && SameFile(source, destination))
            throw new IOException("Choose a filename different from the original.");
        if (!Path.GetExtension(destination).Equals(".md", StringComparison.OrdinalIgnoreCase))
            throw new IOException("Choose a Markdown (.md) filename.");
        var created = new List<string>();
        var temp = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            if (!string.Equals(Path.GetDirectoryName(source), directory, StringComparison.OrdinalIgnoreCase))
            {
                var references = Markdown.Parse(markdown).Descendants<LinkInline>()
                    .Where(link => link.IsImage).Select(link => link.Url ?? "")
                    .Where(url => !Uri.TryCreate(url, UriKind.Absolute, out _)).Distinct().ToArray();
                if (references.Length > 0 && !approveCopy(references.Length)) throw new OperationCanceledException();
                foreach (var reference in references)
                {
                    if (!current()) throw new OperationCanceledException();
                    var data = await DocumentImages.ReadDataUrlAsync(source, reference)
                        ?? throw new IOException("A referenced image cannot be copied. Save beside the original instead.");
                    var bytes = Convert.FromBase64String(data[(data.IndexOf(',') + 1)..]);
                    var relative = Uri.UnescapeDataString(reference.Split('?', '#')[0]);
                    var target = Path.GetFullPath(relative, directory);
                    if (!target.StartsWith(Path.TrimEndingDirectorySeparator(directory) + Path.DirectorySeparatorChar,
                        StringComparison.OrdinalIgnoreCase)) throw new IOException("Invalid asset destination.");
                    var parent = Path.GetDirectoryName(target)!;
                    for (var dir = new DirectoryInfo(parent); dir != null; dir = dir.Parent)
                        if (dir.Exists && dir.Attributes.HasFlag(FileAttributes.ReparsePoint))
                            throw new IOException("Choose an asset directory without linked folders.");
                    Directory.CreateDirectory(parent);
                    if (File.Exists(target))
                    {
                        if (File.GetAttributes(target).HasFlag(FileAttributes.ReparsePoint) ||
                            new FileInfo(target).Length != bytes.Length ||
                            !(await File.ReadAllBytesAsync(target)).SequenceEqual(bytes))
                            throw new IOException("A different asset already exists. Choose another directory.");
                        continue;
                    }
                    using var output = new FileStream(target, FileMode.CreateNew);
                    created.Add(target);
                    await output.WriteAsync(bytes);
                }
            }
            await File.WriteAllTextAsync(temp, markdown, new UTF8Encoding(false));
            if (!current()) throw new OperationCanceledException();
            File.Move(temp, destination, true);
        }
        catch
        {
            foreach (var path in created) File.Delete(path);
            throw;
        }
        finally { File.Delete(temp); }
    }

    private static bool SameFile(string first, string second)
    {
        using var a = File.OpenHandle(first);
        using var b = File.OpenHandle(second);
        if (!GetFileInformationByHandle(a, out var x) || !GetFileInformationByHandle(b, out var y))
            throw new IOException("Cannot verify destination identity.");
        return x.Volume == y.Volume && x.High == y.High && x.Low == y.Low;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FileIdentity
    {
        public uint Attributes;
        public System.Runtime.InteropServices.ComTypes.FILETIME Created, Accessed, Written;
        public uint Volume, SizeHigh, SizeLow, Links, High, Low;
    }
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetFileInformationByHandle(SafeFileHandle file, out FileIdentity info);
}

internal sealed class MarkdownSaveCommand
{
    private bool pending;

    internal async Task RunAsync(System.Windows.Threading.Dispatcher dispatcher, Func<bool> current,
        Func<string?> choose, Func<string, Task> save, Action<string> report)
    {
        if (pending) return;
        pending = true;
        try
        {
            // Queue the modal picker so WebView2 can finish dispatching its message first.
            var destination = await dispatcher.InvokeAsync(() => current() ? choose() : null);
            if (destination != null && current()) await save(destination);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
            or InvalidOperationException or System.Runtime.InteropServices.ExternalException or NotSupportedException)
        { report(ex.Message); }
        finally { pending = false; }
    }
}
