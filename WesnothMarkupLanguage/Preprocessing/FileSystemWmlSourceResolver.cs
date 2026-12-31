using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace WesnothMarkupLanguage
{
    /// <summary>Resolves includes beneath explicitly allowed roots.</summary>
    public sealed class FileSystemWmlSourceResolver : IWmlSourceResolver
    {
        private static readonly StringComparison PathComparison = Path.DirectorySeparatorChar == '\\'
            ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        private static readonly string[] AddOnPrefixes = { "~add-ons/", "add-ons/", "data/add-ons/" };
        private readonly string[] _roots;
        private readonly Dictionary<string, string> _addOns = new Dictionary<string, string>(StringComparer.Ordinal);

        public FileSystemWmlSourceResolver(params string[] roots)
        {
            if (roots == null || roots.Length == 0) throw new ArgumentException("At least one root is required.", nameof(roots));
            _roots = roots.Select(NormalizeRoot).ToArray();
        }

        /// <summary>
        /// Maps an exact, case-sensitive add-on ID to an approved directory. Register the selected
        /// add-on and its dependencies before processing. These directories are never global search roots.
        /// Local publishing files (.pbl) are excluded from add-on includes and existence checks.
        /// </summary>
        public void RegisterAddOn(string id, string directory)
        {
            if (string.IsNullOrWhiteSpace(id) || id == "." || id == ".." || id.IndexOfAny(new[] { '/', '\\', ':', '\0' }) >= 0)
                throw new ArgumentException("An add-on ID must be a single directory name.", nameof(id));
            if (string.IsNullOrWhiteSpace(directory)) throw new ArgumentException("An add-on directory is required.", nameof(directory));
            _addOns.Add(id, NormalizeRoot(directory));
        }

        public bool RejectReparsePoints { get; set; } = true;
        public async Task<WmlSource?> ResolveAsync(string path, string? includingSource, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string? resolved = ResolvePath(path, includingSource);
            if (resolved == null) return null;
            if (File.Exists(resolved)) return new WmlSource(resolved, await ReadAsync(resolved, cancellationToken).ConfigureAwait(false));
            if (!Directory.Exists(resolved)) return null;
            var files = SelectDirectoryFiles(resolved); var builder = new StringBuilder(); var segments = new List<WmlSourceSegment>(); int textLine = 1;
            foreach (string file in files)
            {
                EnsureSafe(file);
                string fileText = await ReadAsync(file, cancellationToken).ConfigureAwait(false);
                segments.Add(new WmlSourceSegment(builder.Length, fileText.Length, file, 0, 1, 1, textLine));
                builder.Append(fileText);
                textLine += CountLineBreaks(fileText);
            }
            string directorySource = resolved.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            return new WmlSource(directorySource, builder.ToString(), segments);
        }
        public Task<bool> ExistsAsync(string path, string? includingSource, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(ResolvePath(path, includingSource) != null);
        }

        private static string NormalizeRoot(string directory) =>
            Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;

        private static bool ContainsPath(string root, string full) =>
            full.StartsWith(root, PathComparison) || string.Equals(full + Path.DirectorySeparatorChar, root, PathComparison);

        private static bool IsPublishingFile(string full) =>
            Path.GetFileName(full).Split(':')[0].TrimEnd(' ', '.').EndsWith(".pbl", StringComparison.OrdinalIgnoreCase);

        private static string? AddOnPath(string path)
        {
            string normalized = path.Replace('\\', '/');
            foreach (string prefix in AddOnPrefixes)
            {
                if (normalized.StartsWith(prefix, PathComparison)) return normalized.Substring(prefix.Length);
                if (normalized.Length == prefix.Length - 1 && prefix.StartsWith(normalized, PathComparison)) return string.Empty;
            }
            return null;
        }

        private bool IsDataPath(string full)
        {
            if (!_roots.Any(root => ContainsPath(root, full))) return false;
            if (_addOns.Count == 0) return true;
            // A normalized relative or absolute path must not bypass an exact ID lookup.
            return !_addOns.Values.Any(root => ContainsPath(root, full))
                && !_roots.Any(root => full.StartsWith(root, PathComparison) && AddOnPath(full.Substring(root.Length)) != null);
        }

        private string? ExistingPath(string full)
        {
            if (!File.Exists(full) && !Directory.Exists(full)) return null;
            EnsureSafe(full);
            return full;
        }

        private string? ResolvePath(string path, string? includingSource)
        {
            if (_addOns.Count > 0 && AddOnPath(path) is string alias)
            {
                int slash = alias.IndexOf('/');
                string id = slash < 0 ? alias : alias.Substring(0, slash);
                if (!_addOns.TryGetValue(id, out var root)) return null;
                string relative = slash < 0 ? "" : alias.Substring(slash + 1);
                if (relative.StartsWith("/", StringComparison.Ordinal) || relative.IndexOf(':') >= 0 || relative.Split('/').Contains(".."))
                    throw OutsideRoots();
                string full = Path.GetFullPath(Path.Combine(root, relative));
                if (!ContainsPath(root, full)) throw OutsideRoots();
                return IsPublishingFile(full) ? null : ExistingPath(full);
            }

            if (Path.IsPathRooted(path))
            {
                string full = Path.GetFullPath(path);
                if (!IsDataPath(full)) throw OutsideRoots();
                return ExistingPath(full);
            }

            bool allowed = false;
            if (includingSource != null && Path.IsPathRooted(includingSource))
            {
                string source = Path.GetFullPath(includingSource);
                string local = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(source) ?? "", path));
                string? owner = _addOns.Values.FirstOrDefault(root => ContainsPath(root, source));
                if (owner != null && !ContainsPath(owner, local)) throw OutsideRoots();
                if (owner != null && IsPublishingFile(local)) return null;
                if (owner != null || IsDataPath(local))
                {
                    allowed = true;
                    if (ExistingPath(local) is string match) return match;
                }
            }

            foreach (string root in _roots)
            {
                string full = Path.GetFullPath(Path.Combine(root, path));
                if (!IsDataPath(full)) continue;
                allowed = true;
                if (ExistingPath(full) is string match) return match;
            }
            if (!allowed) throw OutsideRoots();
            return null;

            UnauthorizedAccessException OutsideRoots() => new UnauthorizedAccessException($"Path '{path}' is outside the configured WML roots.");
        }

        private void EnsureSafe(string path)
        {
            if (!RejectReparsePoints) return;
            string current = Path.GetPathRoot(path) ?? "";
            var separators = new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar };
            foreach (var part in path.Substring(current.Length).Split(separators, StringSplitOptions.RemoveEmptyEntries))
            {
                current = Path.Combine(current, part);
                if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                    throw new UnauthorizedAccessException($"Reparse point '{current}' is not permitted.");
            }
        }

        private IEnumerable<string> SelectDirectoryFiles(string directory)
        {
            string main = Path.Combine(directory, "_main.cfg"); if (File.Exists(main)) return new[] { main };
            string initial = Path.Combine(directory, "_initial.cfg"), final = Path.Combine(directory, "_final.cfg");
            var files = Directory.GetFiles(directory, "*.cfg", SearchOption.TopDirectoryOnly)
                .Where(f => !string.Equals(f, initial, PathComparison) && !string.Equals(f, final, PathComparison)).ToList();
            bool isDataDirectory = IsDataPath(directory);
            foreach (var sub in Directory.GetDirectories(directory))
            {
                if (isDataDirectory && !IsDataPath(sub)) continue;
                string subMain = Path.Combine(sub, "_main.cfg");
                if (File.Exists(subMain)) files.Add(subMain);
            }
            files = files.OrderBy(f => f.Substring(directory.Length).TrimStart(Path.DirectorySeparatorChar), StringComparer.Ordinal).ToList(); if (File.Exists(initial)) files.Insert(0, initial); if (File.Exists(final)) files.Add(final); return files;
        }
        private static int CountLineBreaks(string text) { int lines = 0; foreach (char c in text) if (c == '\n') lines++; return lines; }
        private static async Task<string> ReadAsync(string path, CancellationToken cancellationToken) { using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, true)) using (var reader = new StreamReader(stream, new UTF8Encoding(false), true)) { cancellationToken.ThrowIfCancellationRequested(); return await reader.ReadToEndAsync().ConfigureAwait(false); } }
    }
}
