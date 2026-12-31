using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace WesnothMarkupLanguage.Test
{
    /// <summary>Optional comparisons with a local Wesnoth 1.18 executable.</summary>
    public class WesnothDifferentialTests
    {
        private static string? Executable => Environment.GetEnvironmentVariable("WESNOTH_EXECUTABLE")
            ?? Environment.GetEnvironmentVariable("WESNOTH_1_18_7_EXECUTABLE");

        [Fact]
        public async Task Adjacent_group_and_quoted_suffixes_match_official_1_18()
        {
            string? executable = Executable;
            if (string.IsNullOrWhiteSpace(executable)) return;
            const string input = """
                #define PROBE VALUE BLOCK
                [probe]
                value={VALUE}
                id="sample item"_1
                image="probe.png"~CS(2,-1,0)""
                {BLOCK}
                [/probe]
                #enddef
                {PROBE $other.id(
                [then][/then]
                )}

                """;
            string root = Directory.CreateTempSubdirectory("wml-differential-").FullName;
            try
            {
                string output = Directory.CreateDirectory(Path.Combine(root, "output")).FullName;
                string source = Path.Combine(root, "fixture.cfg");
                await File.WriteAllTextAsync(source, input);
                var start = new ProcessStartInfo(executable)
                {
                    ArgumentList = { "--preprocess", source, output },
                    UseShellExecute = false, RedirectStandardError = true, CreateNoWindow = true
                };
                using var process = Process.Start(start)!;
                string stderr = await process.StandardError.ReadToEndAsync();
                await process.WaitForExitAsync();
                Assert.True(process.ExitCode == 0, stderr);
                var official = WmlParser.Parse(await File.ReadAllTextAsync(Directory.GetFiles(output, "*.cfg").Single()));
                var ours = await WmlPreprocessor.ProcessAsync(input, sourceName: source);
                Assert.False(ours.HasErrors);
                var expected = Assert.Single(official.Document.Tags);
                var actual = Assert.Single(ours.Syntax.Document.Tags);
                foreach (string key in new[] { "id", "value", "image" }) Assert.Equal(expected.GetAttribute(key), actual.GetAttribute(key));
                Assert.Equal(Assert.Single(expected.Tags).Name, Assert.Single(actual.Tags).Name);
            }
            finally { Directory.Delete(root, true); }
        }

        [Fact]
        public async Task Output_matches_official_1_18_preprocessor_for_reference_fixture()
        {
            string? executable = Executable;
            if (string.IsNullOrWhiteSpace(executable)) return;
            const string input = "#define MAKE ID\n[unit]\nid=\"{ID}\"\n[/unit]\n#enddef\n#ifdef HARD\n{MAKE hard}\n#else\n{MAKE normal}\n#endif\n";
            string root = Path.Combine(Path.GetTempPath(), "wml-differential-" + Guid.NewGuid().ToString("N")); string output = Path.Combine(root, "output"); Directory.CreateDirectory(output); string source = Path.Combine(root, "fixture.cfg"); File.WriteAllText(source, input);
            try
            {
                var start = new ProcessStartInfo(executable!, $"--preprocess \"{source}\" \"{output}\" --preprocess-defines=HARD") { UseShellExecute = false, RedirectStandardError = true, CreateNoWindow = true };
                using var process = Process.Start(start)!; await process.WaitForExitAsync(); string stderr = await process.StandardError.ReadToEndAsync(); Assert.True(process.ExitCode == 0, stderr);
                string officialFile = Directory.GetFiles(output, "*.cfg").Single(); var oursOptions = new WmlPreprocessorOptions(); oursOptions.Defines["HARD"] = ""; var ours = await WmlPreprocessor.ProcessAsync(input, oursOptions, source);
                string officialCanonical = WmlWriter.Write(WmlParser.Parse(File.ReadAllText(officialFile)).Document); string oursCanonical = WmlWriter.Write(ours.Syntax.Document); Assert.Equal(officialCanonical, oursCanonical);
            }
            finally { Directory.Delete(root, true); }
        }

        [Fact]
        public async Task Inline_and_value_context_expansion_matches_official_1_18()
        {
            string? executable = Executable;
            if (string.IsNullOrWhiteSpace(executable)) return;
            const string input = "#define WORD VALUE\n{VALUE}#enddef\n#ifdef NORMAL\n#define CONDITIONAL VALUE\n{VALUE}#enddef\n#endif\n[fixture]\nargument={WORD \"quoted value\"}\nconditional={CONDITIONAL yes}\nformula=\"$(1 + {WORD 2})\"\nquoted=\"prefix-{WORD middle}-suffix\"\nstrong=<<prefix-{WORD literal}-suffix>>\n[/fixture]\n";
            string root = Path.Combine(Path.GetTempPath(), "wml-differential-context-" + Guid.NewGuid().ToString("N")); string output = Path.Combine(root, "output"); Directory.CreateDirectory(output); string source = Path.Combine(root, "fixture.cfg"); File.WriteAllText(source, input);
            try
            {
                var start = new ProcessStartInfo(executable!, $"--preprocess \"{source}\" \"{output}\" --preprocess-defines=NORMAL") { UseShellExecute = false, RedirectStandardError = true, CreateNoWindow = true };
                using var process = Process.Start(start)!; await process.WaitForExitAsync(); string stderr = await process.StandardError.ReadToEndAsync(); Assert.True(process.ExitCode == 0, stderr);
                string officialFile = Directory.GetFiles(output, "*.cfg").Single(); var oursOptions = new WmlPreprocessorOptions(); oursOptions.Defines["NORMAL"] = ""; var ours = await WmlPreprocessor.ProcessAsync(input, oursOptions, source);
                var officialTag = Assert.Single(WmlParser.Parse(File.ReadAllText(officialFile)).Document.Tags); var oursTag = Assert.Single(ours.Syntax.Document.Tags);
                foreach (string name in new[] { "argument", "conditional", "formula", "quoted", "strong" }) Assert.Equal(officialTag.GetAttribute(name), oursTag.GetAttribute(name));
            }
            finally { Directory.Delete(root, true); }
        }

        [Fact]
        public async Task Multiline_strong_quotes_and_nested_arguments_match_official_1_18()
        {
            string? executable = Executable;
            if (string.IsNullOrWhiteSpace(executable)) return;
            const string input = "#define INNER VALUE\n{VALUE}#enddef\n#define OUTER VALUE\n[fixture]\nnested={VALUE}\ncode=<<\nlocal probe = { id = \"probe\", location = { x = 1 } }\nformula = $(items[{index}])\n>>\n[/fixture]\n#enddef\n{OUTER {INNER 2}}\n";
            string root = Path.Combine(Path.GetTempPath(), "wml-differential-nested-" + Guid.NewGuid().ToString("N")); string output = Path.Combine(root, "output"); Directory.CreateDirectory(output); string source = Path.Combine(root, "fixture.cfg"); File.WriteAllText(source, input);
            try
            {
                var start = new ProcessStartInfo(executable!, $"--preprocess \"{source}\" \"{output}\"") { UseShellExecute = false, RedirectStandardError = true, CreateNoWindow = true };
                using var process = Process.Start(start)!; await process.WaitForExitAsync(); string stderr = await process.StandardError.ReadToEndAsync(); Assert.True(process.ExitCode == 0, stderr);
                string officialFile = Directory.GetFiles(output, "*.cfg").Single(); var ours = await WmlPreprocessor.ProcessAsync(input, sourceName: source);
                var officialTag = Assert.Single(WmlParser.Parse(File.ReadAllText(officialFile)).Document.Tags); var oursTag = Assert.Single(ours.Syntax.Document.Tags);
                Assert.Equal(officialTag.GetAttribute("nested"), oursTag.GetAttribute("nested")); Assert.Equal(officialTag.GetAttribute("code"), oursTag.GetAttribute("code"));
            }
            finally { Directory.Delete(root, true); }
        }

        [Fact]
        public async Task Adjacent_tags_grouped_arguments_and_multiline_concatenation_match_official_1_18()
        {
            string? executable = Executable;
            if (string.IsNullOrWhiteSpace(executable)) return;
            const string input = "#define WRAP WML\n{WML}\n#enddef\n[container]\n{WRAP (\n[tag]\nid=grouped\n[/tag]\n)}\nmessage= _ \"first\" +\n _ \"second\"\n[redraw][/redraw]\n[/container]\n";
            string root = Path.Combine(Path.GetTempPath(), "wml-differential-parser-" + Guid.NewGuid().ToString("N")); string output = Path.Combine(root, "output"); Directory.CreateDirectory(output); string source = Path.Combine(root, "fixture.cfg"); File.WriteAllText(source, input);
            try
            {
                var start = new ProcessStartInfo(executable!, $"--preprocess \"{source}\" \"{output}\"") { UseShellExecute = false, RedirectStandardError = true, CreateNoWindow = true };
                using var process = Process.Start(start)!; await process.WaitForExitAsync(); string stderr = await process.StandardError.ReadToEndAsync(); Assert.True(process.ExitCode == 0, stderr);
                string officialFile = Directory.GetFiles(output, "*.cfg").Single(); var official = WmlParser.Parse(File.ReadAllText(officialFile)); var ours = await WmlPreprocessor.ProcessAsync(input, sourceName: source);
                var officialContainer = Assert.Single(official.Document.Tags); var oursContainer = Assert.Single(ours.Syntax.Document.Tags);
                Assert.False(ours.HasErrors); Assert.Equal(officialContainer.GetAttribute("message"), oursContainer.GetAttribute("message")); Assert.Equal(officialContainer.Tags.Select(t => t.Name), oursContainer.Tags.Select(t => t.Name));
                Assert.Equal(officialContainer.Tags.First(t => t.Name == "tag").GetAttribute("id"), oursContainer.Tags.First(t => t.Name == "tag").GetAttribute("id"));
            }
            finally { Directory.Delete(root, true); }
        }

        [Fact]
        public async Task Grouped_attribute_arguments_and_first_additive_tags_match_official_1_18()
        {
            string? executable = Executable;
            if (string.IsNullOrWhiteSpace(executable)) return;
            const string input = "#define WRAP FILTER VALUE\n[event]\n[filter]\n{FILTER}\n[/filter]\nvalue={VALUE}\n[/event]\n#enddef\n{WRAP (id=probe) 7}\n[unit]\n[+modifications]\n[object]\nid=probe\n[/object]\n[/modifications]\n[/unit]\n";
            string root = Path.Combine(Path.GetTempPath(), "wml-differential-binding-" + Guid.NewGuid().ToString("N")); string output = Path.Combine(root, "output"); Directory.CreateDirectory(output); string source = Path.Combine(root, "fixture.cfg"); File.WriteAllText(source, input);
            try
            {
                var start = new ProcessStartInfo(executable!, $"--preprocess \"{source}\" \"{output}\"") { UseShellExecute = false, RedirectStandardError = true, CreateNoWindow = true };
                using var process = Process.Start(start)!; await process.WaitForExitAsync(); string stderr = await process.StandardError.ReadToEndAsync(); Assert.True(process.ExitCode == 0, stderr);
                string officialFile = Directory.GetFiles(output, "*.cfg").Single(); var official = WmlParser.Parse(File.ReadAllText(officialFile)); var ours = await WmlPreprocessor.ProcessAsync(input, sourceName: source);
                var officialEvent = official.Document.Tags.Single(t => t.Name == "event"); var oursEvent = ours.Syntax.Document.Tags.Single(t => t.Name == "event");
                Assert.False(ours.HasErrors); Assert.Equal(officialEvent.GetAttribute("value"), oursEvent.GetAttribute("value")); Assert.Equal(Assert.Single(officialEvent.Tags).GetAttribute("id"), Assert.Single(oursEvent.Tags).GetAttribute("id"));
                var officialUnit = official.Document.Tags.Single(t => t.Name == "unit"); var oursUnit = ours.Syntax.Document.Tags.Single(t => t.Name == "unit");
                Assert.Equal(Assert.Single(Assert.Single(officialUnit.Tags).Tags).GetAttribute("id"), Assert.Single(Assert.Single(oursUnit.Tags).Tags).GetAttribute("id"));
            }
            finally { Directory.Delete(root, true); }
        }
    }
}
