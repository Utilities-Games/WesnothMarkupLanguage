using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace WesnothMarkupLanguage.Test;

public sealed class AddOnResolverTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("wml-addons-").FullName;
    private readonly FileSystemWmlSourceResolver _resolver;
    private string Data => Path.Combine(_root, "data");
    private string Campaign => Path.Combine(_root, "installed", "Visitors");
    private string Shared => Path.Combine(_root, "installed", "Shared");

    public AddOnResolverTests()
    {
        Directory.CreateDirectory(Data);
        Directory.CreateDirectory(Campaign);
        Directory.CreateDirectory(Shared);
        _resolver = new FileSystemWmlSourceResolver(Data);
        _resolver.RegisterAddOn("Visitors", Campaign);
        _resolver.RegisterAddOn("Shared", Shared);
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void Requires_a_unique_single_segment_id()
    {
        Assert.Throws<ArgumentException>(() => _resolver.RegisterAddOn("../Visitors", Campaign));
        Assert.Throws<ArgumentException>(() => _resolver.RegisterAddOn(@"nested\Visitors", Campaign));
        Assert.Throws<ArgumentException>(() => _resolver.RegisterAddOn("Visitors", Shared));
    }

    [Theory]
    [InlineData("~add-ons/")]
    [InlineData("add-ons/")]
    [InlineData("data/add-ons/")]
    public async Task Resolves_exact_add_on_and_dependency_roots(string prefix)
    {
        File.WriteAllText(Path.Combine(Campaign, "_main.cfg"), "{~add-ons/Visitors/parts}\n{core.cfg}\n");
        string parts = Directory.CreateDirectory(Path.Combine(Campaign, "parts")).FullName;
        File.WriteAllText(Path.Combine(parts, "_main.cfg"), "{./child.cfg}\n");
        string child = Path.Combine(parts, "child.cfg");
        File.WriteAllText(child, "[local][/local]\n#ifhave " + prefix + "Shared/rules.cfg\n{" + prefix + "Shared/rules.cfg}\n#endif\n");
        File.WriteAllText(Path.Combine(Shared, "rules.cfg"), "[shared][/shared]\n");
        File.WriteAllText(Path.Combine(Data, "core.cfg"), "[core][/core]\n");

        var options = new WmlPreprocessorOptions { SourceResolver = _resolver };
        var result = await WmlPreprocessor.ProcessAsync("{" + prefix + "Visitors}\n", options);
        Assert.False(result.HasErrors);
        Assert.Equal(new[] { "local", "shared", "core" }, result.Syntax.Document.Tags.Select(t => t.Name));
        Assert.Equal(child, result.Syntax.Document.Tags.First().Provenance?.LogicalSource);
        Assert.False(await _resolver.ExistsAsync("rules.cfg", child, default));
    }

    [Theory]
    [InlineData("~add-ons/shared/rules.cfg")]
    [InlineData("add-ons/Other/rules.cfg")]
    [InlineData("data/add-ons/SharedExtra/rules.cfg")]
    [InlineData("~add-ons/Shared/missing.cfg")]
    public async Task Unregistered_ids_and_missing_paths_never_fall_back_to_data(string path)
    {
        string shadow = Path.Combine(Data, path);
        Directory.CreateDirectory(Path.GetDirectoryName(shadow)!);
        File.WriteAllText(shadow, "shadow");
        File.WriteAllText(Path.Combine(Shared, "rules.cfg"), "shared");
        Assert.False(await _resolver.ExistsAsync(path, null, default));
        Assert.Null(await _resolver.ResolveAsync(path, null, default));
    }

    [Theory]
    [InlineData("~add-ons/Visitors/../Shared/rules.cfg")]
    [InlineData(@"data/add-ons/Visitors\..\Shared\rules.cfg")]
    [InlineData("add-ons/Visitors//rules.cfg")]
    [InlineData("../Shared/rules.cfg")]
    public async Task Traversal_cannot_switch_to_another_registered_root(string path)
    {
        File.WriteAllText(Path.Combine(Shared, "rules.cfg"), "shared");
        string source = Path.Combine(Campaign, "_main.cfg");
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => _resolver.ResolveAsync(path, source, default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => _resolver.ExistsAsync(path, source, default));
    }

    [Fact]
    public async Task A_shadow_add_on_in_the_data_root_cannot_bypass_registration()
    {
        string other = Directory.CreateDirectory(Path.Combine(Data, "add-ons", "Other")).FullName;
        string file = Path.Combine(other, "_main.cfg");
        File.WriteAllText(file, "shadow");
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => _resolver.ResolveAsync(file, null, default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => _resolver.ExistsAsync("core/../add-ons/Other", null, default));
        Assert.Null(await _resolver.ResolveAsync("_main.cfg", file, default));

        // Existing callers using only ordinary roots retain ordinary relative path behavior.
        var legacy = new FileSystemWmlSourceResolver(Data);
        Assert.True(await legacy.ExistsAsync("add-ons/Other", null, default));
    }

    [Fact]
    public async Task A_registered_root_is_not_a_search_path_or_an_absolute_include()
    {
        string entry = Path.Combine(Campaign, "_main.cfg");
        File.WriteAllText(entry, "a=b");
        Assert.Null(await _resolver.ResolveAsync("_main.cfg", null, default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => _resolver.ResolveAsync(entry, null, default));
        Assert.True(await _resolver.ExistsAsync("../_main.cfg", Path.Combine(Campaign, "sub", "entry.cfg"), default));
        Assert.False(await _resolver.ExistsAsync("../absent.cfg", Path.Combine(Campaign, "sub", "entry.cfg"), default));
    }

    [Fact]
    public async Task Publishing_files_are_hidden_from_aliases_and_nested_relative_lookups()
    {
        string source = Path.Combine(Campaign, "parts", "entry.cfg");
        File.WriteAllText(Path.Combine(Campaign, "_server.PBL"), "local publisher metadata");
        foreach (string path in new[] { "~add-ons/Visitors/_server.PBL", "../_server.PBL" })
        {
            Assert.Null(await _resolver.ResolveAsync(path, source, default));
            Assert.False(await _resolver.ExistsAsync(path, source, default));
        }
    }

    [Fact]
    public async Task Root_comparison_follows_platform_path_casing()
    {
        string file = Path.Combine(_root, "DATA", "entry.cfg");
        if (OperatingSystem.IsWindows())
        {
            File.WriteAllText(Path.Combine(Data, "entry.cfg"), "a=b");
            Assert.True(await _resolver.ExistsAsync(file, null, default));
        }
        else
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, "a=b");
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => _resolver.ExistsAsync(file, null, default));
        }
    }

    [Fact]
    public async Task Reparse_points_are_rejected_for_includes_and_conditional_checks()
    {
        File.WriteAllText(Path.Combine(Shared, "_main.cfg"), "a=b");
        try { Directory.CreateSymbolicLink(Path.Combine(Campaign, "linked"), Shared); }
        catch (UnauthorizedAccessException) when (OperatingSystem.IsWindows()) { return; }
        catch (IOException ex) when (OperatingSystem.IsWindows() && (ex.HResult & 0xffff) == 1314) { return; }

        const string path = "~add-ons/Visitors/linked/_main.cfg";
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => _resolver.ResolveAsync(path, null, default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => _resolver.ExistsAsync(path, null, default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => _resolver.ResolveAsync("~add-ons/Visitors", null, default));
    }
}
