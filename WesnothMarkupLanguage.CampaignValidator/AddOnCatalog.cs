namespace WesnothMarkupLanguage.CampaignValidator;

internal sealed record AddOnSource(string Id, string Directory, string? Version, string? Type, IReadOnlyList<string> Dependencies);

internal static class AddOnCatalog
{
    private const int MaxDepth = 16;
    private const int MaxSources = 32;

    internal static async Task<IReadOnlyList<AddOnSource>> ResolveAsync(string addOnsRoot, string id, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(addOnsRoot)) throw new InvalidDataException("An add-ons directory is required.");

        DirectoryInfo root;
        try
        {
            root = new DirectoryInfo(addOnsRoot);
            var parents = new Stack<DirectoryInfo>();
            for (var current = root; current != null; current = current.Parent) parents.Push(current);
            foreach (var directory in parents)
                CheckDirectory(directory, "add-ons root");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            throw new InvalidDataException("Unable to read the add-ons directory.", ex);
        }

        var resolver = new FileSystemWmlSourceResolver(root.FullName);
        var sources = new List<AddOnSource>();
        var visiting = new HashSet<string>(StringComparer.Ordinal);
        var complete = new HashSet<string>(StringComparer.Ordinal);
        await VisitAsync(id);
        return sources;

        async Task VisitAsync(string name)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (string.IsNullOrEmpty(name) || name.Length > 96 || name.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '_' && c != '-'))
                throw new InvalidDataException($"Invalid add-on ID '{name}'.");
            if (complete.Contains(name)) return;
            if (!visiting.Add(name)) throw new InvalidDataException($"Circular add-on dependency at '{name}'.");
            if (visiting.Count > MaxDepth || visiting.Count + complete.Count > MaxSources)
                throw new InvalidDataException($"Add-on dependency limit exceeded at '{name}' (depth {MaxDepth}, {MaxSources} folders).");

            AddOnSource source;
            try
            {
                // Verify the actual spelling even on case-insensitive filesystems.
                var folder = root.EnumerateDirectories(name).FirstOrDefault(d => d.Name == name)
                    ?? throw new InvalidDataException($"Missing add-on '{name}'. Check the folder name and capitalization.");
                CheckDirectory(folder, name);
                if (!CheckFile(folder, "_main.cfg") && name == id)
                    throw new InvalidDataException($"Selected add-on '{name}' is missing _main.cfg.");
                source = await ReadMetadataAsync(folder, resolver, cancellationToken);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                throw new InvalidDataException($"Unable to read add-on '{name}'.", ex);
            }

            foreach (var dependency in source.Dependencies) await VisitAsync(dependency);
            visiting.Remove(name);
            complete.Add(name);
            sources.Add(source);
        }
    }

    private static async Task<AddOnSource> ReadMetadataAsync(DirectoryInfo folder, IWmlSourceResolver resolver, CancellationToken cancellationToken)
    {
        if (!CheckFile(folder, "_info.cfg")) return new AddOnSource(folder.Name, folder.FullName, null, null, []);
        var descriptor = await resolver.ResolveAsync(Path.Combine(folder.FullName, "_info.cfg"), null, cancellationToken)
            ?? throw new InvalidDataException($"Cannot read _info.cfg for add-on '{folder.Name}'.");
        var syntax = WmlParser.Parse(descriptor.Text, descriptor.Path);
        var info = syntax.Document.FindTags("info", recursive: false).ToArray();
        if (syntax.HasErrors || info.Length > 1)
            throw new InvalidDataException($"Invalid _info.cfg for add-on '{folder.Name}'.");
        var attributes = info.SingleOrDefault()?.Attributes ?? syntax.Document.Attributes;
        string? Value(string key) => attributes.LastOrDefault(a => a.Key == key)?.Value.Text.Trim();
        var dependencies = (Value("dependencies") ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Distinct(StringComparer.Ordinal).ToArray();
        return new AddOnSource(folder.Name, folder.FullName, Value("version"), Value("type"), dependencies);
    }

    private static void CheckDirectory(DirectoryInfo directory, string label)
    {
        if (!directory.Exists || directory.Attributes.HasFlag(FileAttributes.ReparsePoint))
            throw new InvalidDataException($"The directory for '{label}' is missing or linked.");
    }

    private static bool CheckFile(DirectoryInfo directory, string name)
    {
        var file = new FileInfo(Path.Combine(directory.FullName, name));
        if (file.LinkTarget != null || Directory.Exists(file.FullName))
            throw new InvalidDataException($"'{directory.Name}/{name}' must be a regular file.");
        if (!file.Exists) return false;
        if (file.Attributes.HasFlag(FileAttributes.ReparsePoint) || file.Length > 4 * 1024 * 1024)
            throw new InvalidDataException($"'{directory.Name}/{name}' is linked or exceeds 4 MiB.");
        return true;
    }
}
