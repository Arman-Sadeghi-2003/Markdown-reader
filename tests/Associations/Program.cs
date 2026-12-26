using Microsoft.Win32;
using MarkdownReader;

var testKey = @"Software\MarkdownReader-AssociationTest-" + Guid.NewGuid().ToString("N");
try
{
    using var root = Registry.CurrentUser.CreateSubKey(testKey);
    var app = new FileAssociation(root);
    const string classes = @"Software\Classes\";
    const string settings = @"Software\MarkdownReader";
    const string handler = "MarkdownReader.md";
    const string path = @"C:\Reader builds\MarkdownReader.exe";
    const string moved = @"D:\New build\MarkdownReader.exe";

    object? Read(string key, string name)
    {
        using var entry = root.OpenSubKey(key);
        return entry?.GetValue(name);
    }
    void Write(string key, string name, object value)
    {
        using var entry = root.CreateSubKey(key);
        entry.SetValue(name, value);
    }
    void Check(bool success, string scenario)
    {
        if (!success) throw new InvalidOperationException(scenario);
    }

    Check(app.ReadScope() == AssociationScope.Undecided, "first launch");
    Write(settings, "FileAssociationConsent", 0);
    app.Refresh(path);
    Check(app.ReadScope() == AssociationScope.Declined && Read(classes + handler, "") == null, "legacy decline");
    Write(settings, "FileAssociationConsent", 1);
    Write(settings, "RegisteredExePath", path);
    Write(classes + ".md", "", handler);
    Check(app.ReadScope() == AssociationScope.Legacy, "upgrade prompt");
    app.Remember(AssociationScope.MarkdownOnly);
    app.Refresh(path);
    Check(app.ReadScope() == AssociationScope.MarkdownOnly &&
          Equals(Read(classes + ".md", ""), handler) &&
          Read(classes + @".md\OpenWithProgids", handler) != null &&
          Read(classes + @".mkd\OpenWithProgids", handler) == null, "decline expansion");
    app.Unregister(path);
    Check(Read(classes + ".md", "") == null, "owned legacy mapping removed");

    app.Remember(AssociationScope.Declined);
    app.Refresh(path);
    Check(Read(classes + handler, "") == null, "fresh decline");
    Write(classes + ".md", "", "Other.Editor");
    Write(classes + @".md\OpenWithProgids", "Other.Editor", "");
    app.Remember(AssociationScope.All);
    app.Refresh(path);
    var caps = Read(@"Software\RegisteredApplications", "Markdown Reader") as string;
    foreach (var ext in new[] { ".md", ".markdown", ".mdown", ".mkd" })
    {
        Check(Read(classes + ext + @"\OpenWithProgids", handler) != null, ext + " candidate");
        Check(Equals(Read(caps + @"\FileAssociations", ext), handler), ext + " capabilities");
    }
    Check(Read(classes + @".txt\OpenWithProgids", handler) == null &&
          Read(caps + @"\FileAssociations", ".txt") == null, "text excluded");
    app.Refresh(moved);
    Check(Equals(Read(classes + handler + @"\shell\open\command", ""), $"\"{moved}\" \"%1\"") &&
          Equals(Read(classes + handler + @"\DefaultIcon", ""), $"\"{moved}\",0"), "moved executable");
    Check(Equals(Read(classes + ".md", ""), "Other.Editor"), "existing default");
    app.Unregister(path);
    Check(app.ReadScope() == AssociationScope.All &&
          Equals(Read(settings, "RegisteredExePath"), moved) &&
          Equals(Read(classes + handler + @"\shell\open\command", ""), $"\"{moved}\" \"%1\"") &&
          Equals(Read(@"Software\RegisteredApplications", "Markdown Reader"), caps), "older copy uninstall");
    foreach (var ext in FileAssociation.Extensions)
        Check(Read(classes + ext + @"\OpenWithProgids", handler) != null &&
              Equals(Read(caps + @"\FileAssociations", ext), handler), ext + " survives older uninstall");
    app.Unregister(moved);
    app.Unregister(moved);
    foreach (var ext in FileAssociation.Extensions)
        Check(Read(classes + ext + @"\OpenWithProgids", handler) == null, ext + " cleanup");
    Check(Equals(Read(classes + ".md", ""), "Other.Editor") &&
          Read(classes + @".md\OpenWithProgids", "Other.Editor") != null &&
          Read(@"Software\RegisteredApplications", "Markdown Reader") == null &&
          Read(classes + handler, "") == null && app.ReadScope() == AssociationScope.Undecided, "uninstall");
    foreach (bool firstAnswer in new[] { true, false })
    {
        using var firstPrompt = new ManualResetEventSlim();
        using var secondStarted = new ManualResetEventSlim();
        using var finishPrompt = new ManualResetEventSlim();
        var secondInstance = new FileAssociation(root);
        var first = Task.Run(() => app.Configure(path, scope =>
        {
            firstPrompt.Set();
            Check(finishPrompt.Wait(TimeSpan.FromSeconds(10)), "first prompt timed out");
            return firstAnswer;
        }));
        Check(firstPrompt.Wait(TimeSpan.FromSeconds(10)), "first prompt opened");
        var second = Task.Run(() =>
        {
            secondStarted.Set();
            return secondInstance.Configure(path, scope =>
                throw new InvalidOperationException("second instance prompted"));
        });
        try
        {
            Check(secondStarted.Wait(TimeSpan.FromSeconds(10)), "second instance started");
            Check(!second.Wait(250), "second instance waits for decision");
        }
        finally { finishPrompt.Set(); }
        await Task.WhenAll(first, second);
        Check(first.Result == firstAnswer && !second.Result, "only accepting window offers Settings");
        Check(app.ReadScope() == (firstAnswer ? AssociationScope.All : AssociationScope.Declined),
              "saved first answer");
        foreach (var ext in FileAssociation.Extensions)
            Check((Read(classes + ext + @"\OpenWithProgids", handler) != null) == firstAnswer,
                  ext + " agrees with first answer");
        app.Unregister(path);
    }
    Console.WriteLine("All isolated registry checks passed.");
}
finally
{
    Registry.CurrentUser.DeleteSubKeyTree(testKey, false);
}

