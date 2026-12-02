using QuaiPdf.Core.Models;
using QuaiPdf.Core.Storage;
using QuaiPdf.Core.Tests.Support;

namespace QuaiPdf.Core.Tests.Storage;

public sealed class RecentFilesServiceTests
{
    [Fact]
    public void Remember_PutsFileFirstWithItsPage_AndSurvivesReload()
    {
        using var temp = new TempDirectory();
        var store = temp.File("recent.json");
        var a = temp.File("a.pdf");
        var b = temp.File("b.pdf");
        var recent = new RecentFilesService(store);

        recent.Remember(a, 3);
        recent.Remember(b, 1);
        recent.Remember(a, 5);

        var reloaded = new RecentFilesService(store);
        Assert.Equal([a, b], reloaded.Files.Select(f => f.Path));
        Assert.Equal(5, reloaded.LastPage(a));
        Assert.Equal(5, reloaded.LastPage(a.ToUpperInvariant()));
        Assert.Null(reloaded.LastPage(temp.File("inconnu.pdf")));
    }

    [Fact]
    public void Remember_KeepsOnlyTheMostRecent()
    {
        using var temp = new TempDirectory();
        var recent = new RecentFilesService(temp.File("recent.json"));

        for (var i = 0; i < RecentFilesService.Capacity + 3; i++)
        {
            recent.Remember(temp.File($"{i}.pdf"), 1);
        }

        Assert.Equal(RecentFilesService.Capacity, recent.Files.Count);
        Assert.Equal(temp.File($"{RecentFilesService.Capacity + 2}.pdf"), recent.Files[0].Path);
    }

    [Fact]
    public void ForgetAndClear_RemoveEntries()
    {
        using var temp = new TempDirectory();
        var store = temp.File("recent.json");
        var recent = new RecentFilesService(store);
        recent.Remember(temp.File("a.pdf"), 1);
        recent.Remember(temp.File("b.pdf"), 1);

        recent.Forget(temp.File("a.pdf"));
        Assert.Equal([temp.File("b.pdf")], recent.Files.Select(f => f.Path));

        recent.Clear();
        Assert.Empty(recent.Files);
        Assert.False(File.Exists(store));
    }

    [Fact]
    public void Disabled_KeepsNothingAndClearsTheList()
    {
        using var temp = new TempDirectory();
        var settings = new JsonSettingsService(temp.File("settings.json"));
        var store = temp.File("recent.json");
        var recent = new RecentFilesService(store, settings);
        recent.Remember(temp.File("a.pdf"), 2);
        var changes = 0;
        recent.Changed += (_, _) => changes++;

        settings.Update(s => s.RememberRecentFiles = false);

        Assert.False(File.Exists(store));
        Assert.True(changes > 0);
        recent.Remember(temp.File("b.pdf"), 1);
        Assert.Empty(recent.Files);
        Assert.Null(recent.LastPage(temp.File("a.pdf")));
        Assert.False(File.Exists(store));
    }

    [Fact]
    public void DamagedFile_GivesEmptyList()
    {
        using var temp = new TempDirectory();
        var store = temp.File("recent.json");
        File.WriteAllText(store, "{ pas du json");

        Assert.Empty(new RecentFilesService(store).Files);
    }

    [Fact]
    public void EditedFile_DropsRelativeAndDuplicateEntries()
    {
        using var temp = new TempDirectory();
        var store = temp.File("recent.json");
        var a = temp.File("a.pdf");
        File.WriteAllText(store, $$"""
            { "files": [
                { "path": {{System.Text.Json.JsonSerializer.Serialize(a)}}, "page": 4 },
                { "path": "relatif.pdf", "page": 1 },
                { "path": {{System.Text.Json.JsonSerializer.Serialize(a.ToUpperInvariant())}}, "page": 9 },
                { "path": "", "page": 1 }
            ] }
            """);

        var files = new RecentFilesService(store).Files;

        Assert.Equal((a, 4), (Assert.Single(files).Path, files[0].Page));
    }

    [Fact]
    public void WindowPlacement_RoundTripsAndImplausibleOneIsDropped()
    {
        using var temp = new TempDirectory();
        var path = temp.File("settings.json");
        new JsonSettingsService(path).Update(s => s.Window = new WindowPlacement(-8, 20, 1200, 800, Maximized: true));

        Assert.Equal(new WindowPlacement(-8, 20, 1200, 800, true), new JsonSettingsService(path).Current.Window);

        new JsonSettingsService(path).Update(s => s.Window = new WindowPlacement(0, 0, 10, 10, false));
        Assert.Null(new JsonSettingsService(path).Current.Window);
    }
}
