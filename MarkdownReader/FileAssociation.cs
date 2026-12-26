using Microsoft.Win32;
using System.IO;
using System.Runtime.InteropServices;

namespace MarkdownReader;

internal enum AssociationScope { Undecided, Declined, Legacy, MarkdownOnly, All }

internal sealed class FileAssociation(RegistryKey root)
{
    internal static readonly IReadOnlyList<string> Extensions =
        Array.AsReadOnly(new[] { ".md", ".markdown", ".mdown", ".mkd" });

    private const string ProgId = "MarkdownReader.md";
    private const string AppName = "Markdown Reader";
    private const string Settings = @"SOFTWARE\MarkdownReader";
    private const string Capabilities = Settings + @"\Capabilities";
    private const string RegisteredApps = @"SOFTWARE\RegisteredApplications";
    private const string Classes = @"SOFTWARE\Classes\";
    private const string Version = "RegistrationVersion";
    private const string RegisteredPath = "RegisteredExePath";
    private const int CurrentVersion = 2;

    internal AssociationScope ReadScope()
    {
        using var settings = root.OpenSubKey(Settings);
        return settings?.GetValue("MarkdownAssociationScope") switch
        {
            "All" => AssociationScope.All,
            "MarkdownOnly" => AssociationScope.MarkdownOnly,
            "Declined" => AssociationScope.Declined,
            _ => settings?.GetValue("FileAssociationConsent") switch
            {
                1 => AssociationScope.Legacy,
                0 => AssociationScope.Declined,
                _ => AssociationScope.Undecided
            }
        };
    }

    // Keep ownership on one worker thread while the UI dispatcher shows the prompt.
    private T WithRegistrationLock<T>(Func<T> operation)
    {
        using var mutex = new Mutex(false, "MarkdownReader.FileAssociations",
            new NamedWaitHandleOptions { CurrentUserOnly = true, CurrentSessionOnly = false });
        try
        {
            mutex.WaitOne();
        }
        catch (AbandonedMutexException)
        {
            // The previous process exited. This thread now owns the mutex.
        }
        try { return operation(); }
        finally { mutex.ReleaseMutex(); }
    }

    internal bool Configure(string? exePath, Func<AssociationScope, bool> ask) =>
        WithRegistrationLock(() =>
        {
            var scope = ReadScope();
            bool accepted = false;
            if (scope is AssociationScope.Undecided or AssociationScope.Legacy)
            {
                accepted = ask(scope);
                Remember(accepted ? AssociationScope.All :
                    scope == AssociationScope.Legacy ? AssociationScope.MarkdownOnly : AssociationScope.Declined);
            }
            Refresh(exePath);
            return accepted && exePath != null;
        });

    internal void Remember(AssociationScope scope)
    {
        using var settings = root.CreateSubKey(Settings);
        settings.SetValue("MarkdownAssociationScope", scope.ToString());
    }

    internal void Refresh(string? exePath)
    {
        var scope = ReadScope();
        if (exePath is null || scope is AssociationScope.Declined or AssociationScope.Undecided)
            return;

        using var settings = root.CreateSubKey(Settings);
        var all = scope == AssociationScope.All;
        var count = all ? Extensions.Count : 1;
        if (Equals(settings.GetValue(Version), CurrentVersion) &&
            Equals(settings.GetValue("RegisteredExtensionCount"), count) &&
            string.Equals(settings.GetValue(RegisteredPath) as string, exePath, StringComparison.OrdinalIgnoreCase))
            return;

        using var handler = root.CreateSubKey(Classes + ProgId);
        handler.SetValue("", "Markdown File");
        using var icon = handler.CreateSubKey("DefaultIcon");
        icon.SetValue("", $"\"{exePath}\",0");
        using var command = handler.CreateSubKey(@"shell\open\command");
        command.SetValue("", $"\"{exePath}\" \"%1\"");

        using var capabilities = root.CreateSubKey(Capabilities);
        capabilities.SetValue("ApplicationName", AppName);
        capabilities.SetValue("ApplicationDescription", "Read Markdown documents.");
        using var formats = capabilities.CreateSubKey("FileAssociations");
        foreach (var extension in Extensions.Take(count))
        {
            using var candidates = root.CreateSubKey(Classes + extension + @"\OpenWithProgids");
            candidates.SetValue(ProgId, Array.Empty<byte>(), RegistryValueKind.None);
            formats.SetValue(extension, ProgId);
        }
        using var apps = root.CreateSubKey(RegisteredApps);
        apps.SetValue(AppName, Capabilities);
        settings.SetValue(RegisteredPath, exePath);
        settings.SetValue("RegisteredExtensionCount", count);
        settings.SetValue(Version, CurrentVersion);
        NotifyShell();
    }

    internal void Unregister(string? exePath) => WithRegistrationLock(() =>
    {
        using var ownership = root.OpenSubKey(Settings);
        var owner = ownership?.GetValue(RegisteredPath) as string;
        if (exePath == null || (owner != null && !string.Equals(owner, exePath, StringComparison.OrdinalIgnoreCase)))
            return false;

        foreach (var extension in Extensions)
        {
            using var candidates = root.OpenSubKey(Classes + extension + @"\OpenWithProgids", true);
            candidates?.DeleteValue(ProgId, false);
        }
        using var legacy = root.OpenSubKey(Classes + ".md", true);
        if (Equals(legacy?.GetValue(""), ProgId))
            legacy!.DeleteValue("", false);

        using var apps = root.OpenSubKey(RegisteredApps, true);
        if (Equals(apps?.GetValue(AppName), Capabilities))
            apps!.DeleteValue(AppName, false);

        root.DeleteSubKeyTree(Classes + ProgId, false);
        root.DeleteSubKeyTree(Capabilities, false);
        using var settings = root.OpenSubKey(Settings, true);
        foreach (var name in new[] { "FileAssociationConsent", "MarkdownAssociationScope", RegisteredPath,
                                     Version, "RegisteredExtensionCount" })
            settings?.DeleteValue(name, false);
        NotifyShell();
        return true;
    });

    internal static string? CurrentExePath()
    {
        var path = Environment.ProcessPath;
        if (path != null && !string.Equals(Path.GetFileNameWithoutExtension(path), "dotnet",
                                           StringComparison.OrdinalIgnoreCase))
            return path;

        var appHost = Path.ChangeExtension(typeof(FileAssociation).Assembly.Location, ".exe");
        return File.Exists(appHost) ? appHost : null;
    }

    private static void NotifyShell() => SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);

    [DllImport("shell32.dll")]
    private static extern void SHChangeNotify(uint eventId, uint flags, IntPtr item1, IntPtr item2);
}
