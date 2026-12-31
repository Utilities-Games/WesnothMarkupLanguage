using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using WesnothMarkupLanguage.CampaignValidator;
using Xunit;

namespace WesnothMarkupLanguage.Test
{
    public sealed class CampaignValidatorTests
    {
        [Fact]
        public async Task Selected_campaign_builds_full_core_report_and_activates_defines()
        {
            using var installation = SyntheticInstallation.Create();
            installation.WriteCore("{core/macros/}\n[core_marker]\nid=loaded\n[/core_marker]\n");
            installation.WriteFile(Path.Combine("data", "core", "macros", "_main.cfg"), "#define SYNTHETIC_CORE_MACRO\n[macro_marker]\n[/macro_marker]\n#enddef\n{SYNTHETIC_CORE_MACRO}\n");
            installation.WriteCampaign("Alpha", Campaign("Alpha", "CAMPAIGN_ALPHA", "#ifdef CAMPAIGN_ALPHA\n#ifdef NORMAL\n{./units/}\n{./scenarios/}\n#endif\n#endif\n"));
            installation.WriteFile(Path.Combine("data", "campaigns", "Alpha", "scenarios", "01_Alpha.cfg"), "[scenario]\nid=active\nname= _ \"Active\"\nnext_scenario=null\n[side]\nside=1\n[/side]\n[event]\nname=prestart\n[/event]\n[/scenario]\n");
            installation.WriteFile(Path.Combine("data", "campaigns", "Alpha", "units", "Alpha_Unit.cfg"), "[unit_type]\nid=Alpha Unit\nname= _ \"Alpha Unit\"\nrace=human\nlevel=1\nhitpoints=32\nmovement=5\n[attack]\nname=sword\n[/attack]\n[/unit_type]\n");
            string reportPath = Path.Combine(installation.Root, "reports", "report.json");

            int exitCode = await Run(installation.Root, reportPath, "--campaign", "alpha");

            Assert.Equal(0, exitCode);
            using JsonDocument report = JsonDocument.Parse(File.ReadAllText(reportPath));
            JsonElement root = report.RootElement;
            Assert.Equal("1.3", root.GetProperty("schemaVersion").GetString());
            Assert.Equal("NORMAL", root.GetProperty("configuration").GetProperty("difficulty").GetString());
            Assert.Equal("LibraryDefault", root.GetProperty("configuration").GetProperty("versionSource").GetString());
            Assert.Equal("1.18.7", root.GetProperty("configuration").GetProperty("wesnothVersion").GetString());
            Assert.Equal(1, root.GetProperty("summary").GetProperty("passed").GetInt32());
            Assert.Equal(1, root.GetProperty("summary").GetProperty("scenarioFiles").GetInt32());
            Assert.Equal(1, root.GetProperty("summary").GetProperty("scenarioFilesPassed").GetInt32());
            Assert.Equal(1, root.GetProperty("summary").GetProperty("scenarios").GetInt32());
            Assert.Equal(1, root.GetProperty("summary").GetProperty("unitFiles").GetInt32());
            Assert.Equal(1, root.GetProperty("summary").GetProperty("unitFilesPassed").GetInt32());
            Assert.Equal(1, root.GetProperty("summary").GetProperty("unitTypes").GetInt32());
            JsonElement result = Assert.Single(root.GetProperty("campaigns").EnumerateArray());
            Assert.Equal("Alpha", result.GetProperty("name").GetString());
            Assert.Equal("Alpha", result.GetProperty("campaignId").GetString());
            Assert.Equal("CAMPAIGN_ALPHA", result.GetProperty("campaignDefine").GetString());
            Assert.Equal("Passed", result.GetProperty("status").GetString());
            Assert.True(result.GetProperty("totalTagCount").GetInt32() >= 3);
            Assert.Equal(1, result.GetProperty("scenarioFileCount").GetInt32());
            Assert.Equal(1, result.GetProperty("unitFileCount").GetInt32());
            Assert.Equal("active", Assert.Single(result.GetProperty("scenarioFiles").EnumerateArray()).GetProperty("primaryIds")[0].GetString());
            Assert.Equal("Alpha Unit", Assert.Single(result.GetProperty("unitFiles").EnumerateArray()).GetProperty("primaryIds")[0].GetString());
            JsonElement scenarioSummary = Assert.Single(result.GetProperty("scenarios").EnumerateArray());
            JsonElement unitSummary = Assert.Single(result.GetProperty("units").EnumerateArray());
            Assert.Equal("active", scenarioSummary.GetProperty("id").GetString());
            Assert.Equal("Alpha Unit", unitSummary.GetProperty("id").GetString());
            Assert.Equal("Exact", scenarioSummary.GetProperty("provenance").GetProperty("source").GetProperty("precision").GetString());
            Assert.Equal("Exact", unitSummary.GetProperty("provenance").GetProperty("source").GetProperty("precision").GetString());
            Assert.Equal("data/campaigns/Alpha/scenarios/01_Alpha.cfg", scenarioSummary.GetProperty("provenance").GetProperty("source").GetProperty("source").GetString());
            Assert.Equal("data/campaigns/Alpha/units/Alpha_Unit.cfg", unitSummary.GetProperty("provenance").GetProperty("source").GetProperty("source").GetString());
            Assert.Contains(result.GetProperty("sourceFiles").EnumerateArray().Select(item => item.GetString()), path => path == "data/core/_main.cfg");
            Assert.Contains(result.GetProperty("sourceFiles").EnumerateArray().Select(item => item.GetString()), path => path == "data/core/macros/_main.cfg");
            Assert.Equal(result.GetProperty("sourceFiles").GetArrayLength(), result.GetProperty("sourceFileCount").GetInt32());
            Assert.All(result.GetProperty("sourceFiles").EnumerateArray(), item => Assert.False(Path.IsPathRooted(item.GetString())));
        }

        [Fact]
        public async Task Selected_difficulty_and_installed_release_apply_to_independent_achievement_files()
        {
            using var installation = SyntheticInstallation.Create();
            installation.WriteCore("");
            installation.WriteFile("data/tools/wesnoth/version.py", "major = 1\nminor = 18\nrelease = 8 # stable\nraise Exception()\n");
            installation.WriteCampaign("Alpha", Campaign("Alpha", "ALPHA",
                "#ifdef NORMAL\n#error wrong edition\n#endif\n#ifdef HARD\n#ifver WESNOTH_VERSION >= 1.18.8\n[scenario]\nid=selected\n[/scenario]\n#endif\n#endif\n"));
            installation.WriteFile("data/campaigns/Alpha/achievements.cfg",
                "#ifdef HARD\n[achievement_group]\ncontent_for=Alpha\n{./awards/one.cfg}\n[/achievement_group]\n#endif\n");
            installation.WriteFile("data/campaigns/Alpha/awards/one.cfg",
                "[achievement]\nid=award-{WESNOTH_VERSION_REVISION}\nmax_progress=2\n[sub_achievement][/sub_achievement]\n[/achievement]\n");
            string output = Path.Combine(installation.Root, "report.json");

            Assert.Equal(0, await Run(installation.Root, output, "--campaign", "Alpha", "--difficulty", "HARD"));
            using var report = JsonDocument.Parse(File.ReadAllText(output));
            var configuration = report.RootElement.GetProperty("configuration");
            Assert.Equal("1.18.8", configuration.GetProperty("wesnothVersion").GetString());
            Assert.Equal("data/tools/wesnoth/version.py", configuration.GetProperty("versionSource").GetString());
            Assert.Equal("HARD", configuration.GetProperty("difficulty").GetString());
            Assert.Equal(1, report.RootElement.GetProperty("summary").GetProperty("achievements").GetInt32());
            var campaign = report.RootElement.GetProperty("campaigns")[0];
            Assert.Equal(1, campaign.GetProperty("scenarioCount").GetInt32());
            var award = Assert.Single(campaign.GetProperty("achievements").EnumerateArray());
            Assert.Equal("Alpha", award.GetProperty("contentFor").GetString());
            Assert.Equal("award-8", award.GetProperty("id").GetString());
            Assert.Equal("2", award.GetProperty("maxProgress").GetString());
            Assert.Equal(1, award.GetProperty("subAchievementCount").GetInt32());
            Assert.Equal("data/campaigns/Alpha/awards/one.cfg", award.GetProperty("provenance").GetProperty("source").GetProperty("source").GetString());
        }

        [Fact]
        public async Task Inline_achievements_take_precedence_and_invalid_sidecars_are_reported()
        {
            using var installation = SyntheticInstallation.Create();
            installation.WriteCore("");
            installation.WriteFile("data/tools/wesnoth/version.py", "major=1\nminor=18\nrelease=7+1\n");
            installation.WriteCampaign("Alpha", Campaign("Alpha", "ALPHA", "[achievement_group]\n[achievement]\nid=inline\n[/achievement]\n[/achievement_group]\n"));
            installation.WriteCampaign("Bravo", Campaign("Bravo", "BRAVO"));
            foreach (string folder in new[] { "Alpha", "Bravo" })
                installation.WriteFile($"data/campaigns/{folder}/achievements.cfg", "[achievement_group]\n[/wrong]\n");
            string output = Path.Combine(installation.Root, "report.json");

            Assert.Equal(1, await Run(installation.Root, output, "--all"));
            using var report = JsonDocument.Parse(File.ReadAllText(output));
            Assert.Equal("LibraryDefault", report.RootElement.GetProperty("configuration").GetProperty("versionSource").GetString());
            var campaigns = report.RootElement.GetProperty("campaigns");
            Assert.Equal("Passed", campaigns[0].GetProperty("status").GetString());
            Assert.Equal("inline", campaigns[0].GetProperty("achievements")[0].GetProperty("id").GetString());
            Assert.Equal("Failed", campaigns[1].GetProperty("status").GetString());
            Assert.Equal("AchievementParser", campaigns[1].GetProperty("diagnostics")[0].GetProperty("phase").GetString());
        }

        [Fact]
        public async Task Add_on_selects_one_campaign_and_registers_only_its_dependency_graph()
        {
            using var installation = SyntheticInstallation.Create();
            installation.WriteCore("[unit_type]\nid=core\n[/unit_type]\n");
            installation.WriteFile("packs/Media/_info.cfg", "[info]\ntype=media\nversion=1.2\n[/info]\n");
            installation.WriteFile("packs/Shared/_info.cfg", "dependencies=Media\n");
            installation.WriteFile("packs/Shared/config.cfg", "#define SHARED\nsuccess#enddef\n");
            installation.WriteFile("packs/Hidden/private.cfg", "#error unrelated\n");
            installation.WriteFile("packs/Book/_info.cfg", "[info]\ndependencies=\"Shared, Media\"\nversion=2.0\n[/info]\n");
            installation.WriteFile("packs/Book/_main.cfg", Campaign("One", "FIRST") + """
                [campaign]
                    id=Two
                    define=SECOND
                    extra_defines=EXTRA, EXTRA_TWO
                [/campaign]
                #ifdef FIRST
                #error wrong campaign
                #endif
                #ifdef SECOND
                #ifhave ~add-ons/Hidden/private.cfg
                #error undeclared sibling
                #endif
                #ifdef EXTRA
                #ifdef EXTRA_TWO
                #ifhave ~add-ons/Media/_info.cfg
                {~add-ons/Shared/config.cfg}
                {./scenarios2}
                {./units}
                #endif
                #endif
                #endif
                #endif
                """);
            installation.WriteFile("packs/Book/scenarios1/one.cfg", "[scenario]\nid=other\n[/scenario]\n");
            installation.WriteFile("packs/Book/scenarios2/two.cfg", "[scenario]\nid={SHARED}\nmap_data=\"inline-payload\"\n[/scenario]\n");
            installation.WriteFile("packs/Book/units/unit.cfg", "[unit_type]\nid=local\n[/unit_type]\n");
            string output = Path.Combine(installation.Root, "report.json");
            string packs = Path.Combine(installation.Root, "packs");

            Assert.Equal(1, await Run(installation.Root, output, "--add-ons-root", packs, "--add-on", "Book"));
            Assert.Contains("VAL1001", File.ReadAllText(output));
            Assert.Equal(1, await Run(installation.Root, output, "--add-ons-root", packs, "--add-on", "Book", "--campaign-id", "Missing"));
            Assert.Equal(0, await Run(installation.Root, output, "--add-ons-root", packs, "--add-on", "Book", "--campaign-id", "Two"));
            string json = File.ReadAllText(output);
            Assert.DoesNotContain("inline-payload", json);
            using var report = JsonDocument.Parse(json);
            var campaign = report.RootElement.GetProperty("campaigns")[0];
            Assert.Equal("Two", campaign.GetProperty("campaignId").GetString());
            Assert.Equal("add-ons/Book/_main.cfg", campaign.GetProperty("entryPath").GetString());
            Assert.Equal(new[] { "Media", "Shared", "Book" }, campaign.GetProperty("addOns").EnumerateArray().Select(item => item.GetProperty("id").GetString()));
            Assert.Equal("1.2", campaign.GetProperty("addOns")[0].GetProperty("version").GetString());
            Assert.Equal(2, campaign.GetProperty("scenarioFileCount").GetInt32());
            var scenario = Assert.Single(campaign.GetProperty("scenarios").EnumerateArray());
            Assert.Equal("success", scenario.GetProperty("id").GetString());
            Assert.True(scenario.GetProperty("hasMapData").GetBoolean());
            Assert.Equal("add-ons/Book/scenarios2/two.cfg", scenario.GetProperty("source").GetString());
            Assert.Equal("local", Assert.Single(campaign.GetProperty("units").EnumerateArray()).GetProperty("id").GetString());
        }

        [Theory]
        [InlineData("Absent")]
        [InlineData("shared")]
        [InlineData("../Other")]
        [InlineData("Shared")]
        public async Task Invalid_missing_or_cyclic_dependencies_fail_before_processing(string dependency)
        {
            using var installation = SyntheticInstallation.Create();
            installation.WriteCore("#error must not run\n");
            installation.WriteFile("packs/Single/_main.cfg", Campaign("Single", "SINGLE"));
            installation.WriteFile("packs/Single/_info.cfg", $"dependencies={dependency}\n");
            installation.WriteFile("packs/Shared/_info.cfg", "dependencies=Single\n");
            string output = Path.Combine(installation.Root, "report.json");
            Assert.Equal(1, await Run(installation.Root, output, "--add-ons-root", Path.Combine(installation.Root, "packs"), "--add-on", "Single"));
            using var report = JsonDocument.Parse(File.ReadAllText(output));
            var error = Assert.Single(report.RootElement.GetProperty("campaigns")[0].GetProperty("diagnostics").EnumerateArray());
            Assert.Equal("VAL1003", error.GetProperty("code").GetString());
            Assert.Contains(dependency == "Shared" ? "Circular" : dependency, error.GetProperty("message").GetString());
        }

        [Fact]
        public async Task The_standard_data_add_ons_folder_is_isolated_and_diagnostics_use_logical_paths()
        {
            using var installation = SyntheticInstallation.Create();
            installation.WriteCore("");
            installation.WriteFile("data/add-ons/Book/_main.cfg", Campaign("Book", "BOOK", "{MISSING arg}\n{add-ons/Hidden/rules.cfg}\n"));
            installation.WriteFile("data/add-ons/Hidden/rules.cfg", "[scenario]\nid=hidden\n[/scenario]\n");
            string output = Path.Combine(installation.Root, "report.json");
            string directory = Path.Combine(installation.Root, "data", "add-ons");
            Assert.Equal(1, await Run(installation.Root, output, "--add-ons-root", directory, "--add-on", "Book"));
            using var report = JsonDocument.Parse(File.ReadAllText(output));
            var campaign = report.RootElement.GetProperty("campaigns")[0];
            Assert.Equal(0, campaign.GetProperty("scenarioCount").GetInt32());
            var diagnostics = campaign.GetProperty("diagnostics");
            Assert.Equal(new[] { "WML2014", "WML2012" }, diagnostics.EnumerateArray().Select(d => d.GetProperty("code").GetString()));
            Assert.DoesNotContain(installation.Root, diagnostics[0].GetProperty("message").GetString());
            Assert.Equal(2, await Run(installation.Root, output, "--add-ons-root", Path.Combine(installation.Root, "data", "core"), "--add-on", "Book"));
        }

        [Fact]
        public async Task All_continues_after_failure_and_orders_campaigns()
        {
            using var installation = SyntheticInstallation.Create();
            installation.WriteCore(string.Empty);
            installation.WriteCampaign("Zulu", Campaign("Zulu", "ZULU", "[broken]\n[/different]\n"));
            installation.WriteCampaign("Alpha", Campaign("Alpha", "ALPHA", "[ok]\n[/ok]\n"));
            string reportPath = Path.Combine(installation.Root, "report.json");

            int exitCode = await Run(installation.Root, reportPath, "--all");

            Assert.Equal(1, exitCode);
            using JsonDocument report = JsonDocument.Parse(File.ReadAllText(reportPath));
            Assert.Equal(new[] { "Alpha", "Zulu" }, report.RootElement.GetProperty("campaigns").EnumerateArray().Select(item => item.GetProperty("name").GetString()));
            Assert.Equal(1, report.RootElement.GetProperty("summary").GetProperty("passed").GetInt32());
            Assert.Equal(1, report.RootElement.GetProperty("summary").GetProperty("failed").GetInt32());
            JsonElement failure = report.RootElement.GetProperty("campaigns")[1];
            Assert.Equal("Diagnostics", failure.GetProperty("failureKind").GetString());
            JsonElement parserDiagnostic = Assert.Single(failure.GetProperty("diagnostics").EnumerateArray(), item => item.GetProperty("phase").GetString() == "Parser");
            string? source = parserDiagnostic.GetProperty("span").GetProperty("source").GetString();
            Assert.Equal("data/campaign-validator.cfg", source);
            Assert.False(Path.IsPathRooted(source));
        }

        [Fact]
        public async Task Ambiguous_campaign_metadata_is_a_validation_failure_with_a_report()
        {
            using var installation = SyntheticInstallation.Create();
            installation.WriteCore(string.Empty);
            installation.WriteCampaign("Ambiguous", "[campaign]\nid=One\ndefine=ONE\n[/campaign]\n[campaign]\nid=Two\ndefine=TWO\n[/campaign]\n");
            string reportPath = Path.Combine(installation.Root, "report.json");

            int exitCode = await Run(installation.Root, reportPath, "--campaign", "Ambiguous");

            Assert.Equal(1, exitCode);
            using JsonDocument report = JsonDocument.Parse(File.ReadAllText(reportPath));
            JsonElement result = Assert.Single(report.RootElement.GetProperty("campaigns").EnumerateArray());
            Assert.Equal("CampaignMetadata", result.GetProperty("failureKind").GetString());
            Assert.Equal("VAL1001", Assert.Single(result.GetProperty("diagnostics").EnumerateArray()).GetProperty("code").GetString());
        }

        [Fact]
        public async Task Scenario_and_unit_file_diagnostics_are_reported_as_child_failures()
        {
            using var installation = SyntheticInstallation.Create();
            installation.WriteCore(string.Empty);
            installation.WriteCampaign("ChildFailure", Campaign("ChildFailure", "CHILD_FAILURE"));
            installation.WriteFile(Path.Combine("data", "campaigns", "ChildFailure", "scenarios", "broken.cfg"), "[scenario]\nid=broken\n[/different]\n");
            installation.WriteFile(Path.Combine("data", "campaigns", "ChildFailure", "units", "ok.cfg"), "[unit_type]\nid=Okay\n[/unit_type]\n");
            string reportPath = Path.Combine(installation.Root, "report.json");

            int exitCode = await Run(installation.Root, reportPath, "--campaign", "ChildFailure");

            Assert.Equal(1, exitCode);
            using JsonDocument report = JsonDocument.Parse(File.ReadAllText(reportPath));
            Assert.Equal(1, report.RootElement.GetProperty("summary").GetProperty("scenarioFilesFailed").GetInt32());
            Assert.Equal(1, report.RootElement.GetProperty("summary").GetProperty("unitFilesPassed").GetInt32());
            JsonElement result = Assert.Single(report.RootElement.GetProperty("campaigns").EnumerateArray());
            Assert.Equal("ChildDiagnostics", result.GetProperty("failureKind").GetString());
            JsonElement scenario = Assert.Single(result.GetProperty("scenarioFiles").EnumerateArray());
            Assert.Equal("Failed", scenario.GetProperty("status").GetString());
            Assert.Contains(scenario.GetProperty("diagnostics").EnumerateArray(), diagnostic => diagnostic.GetProperty("phase").GetString() == "Parser");
        }

        [Fact]
        public async Task Output_limit_returns_three_and_still_writes_report()
        {
            using var installation = SyntheticInstallation.Create();
            installation.WriteCore("[payload]\nvalue=<<" + new string('x', 1_100_000) + ">>\n[/payload]\n");
            installation.WriteCampaign("Large", Campaign("Large", "LARGE"));
            string reportPath = Path.Combine(installation.Root, "report.json");

            int exitCode = await Run(installation.Root, reportPath, "--campaign", "Large", "--max-output-mib", "1");

            Assert.Equal(3, exitCode);
            using JsonDocument report = JsonDocument.Parse(File.ReadAllText(reportPath));
            Assert.Equal(1, report.RootElement.GetProperty("summary").GetProperty("resourceLimited").GetInt32());
            JsonElement result = Assert.Single(report.RootElement.GetProperty("campaigns").EnumerateArray());
            Assert.Equal("ResourceLimit", result.GetProperty("status").GetString());
            Assert.Equal("OutputLimit", result.GetProperty("failureKind").GetString());
        }

        [Fact]
        public async Task Missing_or_conflicting_selection_and_unknown_campaign_are_usage_errors()
        {
            using var installation = SyntheticInstallation.Create();
            installation.WriteCore(string.Empty);
            installation.WriteCampaign("Known", Campaign("Known", "KNOWN"));
            string reportPath = Path.Combine(installation.Root, "report.json");

            Assert.Equal(2, await Run(installation.Root, reportPath));
            Assert.Equal(2, await Run(installation.Root, reportPath, "--all", "--campaign", "Known"));
            Assert.Equal(2, await Run(installation.Root, reportPath, "--campaign", "Missing"));
            Assert.Equal(2, await Run(installation.Root, reportPath, "--add-on", "Known"));
            Assert.Equal(2, await Run(installation.Root, reportPath, "--all", "--add-on", "Known", "--add-ons-root", installation.Root));
            Assert.Equal(2, await Run(installation.Root, reportPath, "--all", "--campaign-id", "Known"));
            Assert.Equal(2, await Run(installation.Root, reportPath, "--all", "--difficulty", "EASY,HARD"));
            Assert.False(File.Exists(reportPath));
        }

        [Fact]
        public void Discovery_requires_main_file_and_is_deterministic()
        {
            using var installation = SyntheticInstallation.Create();
            installation.WriteCampaign("zeta", Campaign("zeta", "ZETA"));
            installation.WriteCampaign("Alpha", Campaign("Alpha", "ALPHA"));
            Directory.CreateDirectory(Path.Combine(installation.Root, "data", "campaigns", "Ignored"));

            Assert.Equal(new[] { "Alpha", "zeta" }, CampaignValidationRunner.DiscoverCampaigns(installation.Root));
        }

        [Fact]
        public void PowerShell_wrapper_requires_explicit_selection_without_game_files()
        {
            string script = FindRepositoryFile(Path.Combine("scripts", "Validate-WesnothCampaigns.ps1"));
            using var process = Process.Start(new ProcessStartInfo
            {
                FileName = "pwsh",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                ArgumentList = { "-NoProfile", "-File", script, "-InstallationRoot", Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")) }
            })!;
            process.WaitForExit(30_000);
            Assert.True(process.HasExited);
            Assert.Equal(2, process.ExitCode);
            Assert.Contains("Specify -All or", process.StandardError.ReadToEnd());
        }

        private static async Task<int> Run(string root, string output, params string[] selection)
        {
            string[] arguments = new[] { "--installation-root", root, "--output", output }.Concat(selection).ToArray();
            return await CampaignValidatorApplication.RunAsync(arguments, TextWriter.Null, TextWriter.Null);
        }

        private static string Campaign(string id, string define, string content = "") => $"[campaign]\nid={id}\ndefine={define}\n[/campaign]\n{content}";

        private static string FindRepositoryFile(string relativePath)
        {
            DirectoryInfo? directory = new(AppContext.BaseDirectory);
            while (directory != null)
            {
                string candidate = Path.Combine(directory.FullName, relativePath);
                if (File.Exists(candidate)) return candidate;
                directory = directory.Parent;
            }
            throw new FileNotFoundException(relativePath);
        }

        private sealed class SyntheticInstallation : IDisposable
        {
            public string Root { get; }

            private SyntheticInstallation(string root) { Root = root; }

            public static SyntheticInstallation Create()
            {
                string root = Path.Combine(Path.GetTempPath(), "WmlCampaignValidatorTests", Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(Path.Combine(root, "data", "core"));
                Directory.CreateDirectory(Path.Combine(root, "data", "campaigns"));
                return new SyntheticInstallation(root);
            }

            public void WriteCore(string source) => File.WriteAllText(Path.Combine(Root, "data", "core", "_main.cfg"), source);

            public void WriteFile(string relativePath, string source)
            {
                string path = Path.Combine(Root, relativePath);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, source);
            }

            public void WriteCampaign(string name, string source)
            {
                string directory = Path.Combine(Root, "data", "campaigns", name);
                Directory.CreateDirectory(directory);
                File.WriteAllText(Path.Combine(directory, "_main.cfg"), source);
            }

            public void Dispose()
            {
                if (Directory.Exists(Root)) Directory.Delete(Root, true);
            }
        }
    }
}
