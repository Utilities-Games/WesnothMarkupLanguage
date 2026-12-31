# WesnothMarkupLanguage

A `.NET Standard 2.0` library for reading, writing, preprocessing, and mapping [Battle for Wesnoth](https://www.wesnoth.org/) WML configuration files.

> Version 2 targets Wesnoth 1.18. Local compatibility checks cover 1.18.7 and 1.18.8.

## Parse and edit WML

```csharp
var tree = WmlParser.Parse(File.ReadAllText("unit.cfg"), "unit.cfg");
var units = tree.Document.FindTags("unit_type");

// An unchanged syntax tree round-trips byte-for-byte.
string unchanged = WmlWriter.Write(tree, WmlWriteMode.Lossless);

// Semantic documents can be emitted in a stable canonical style.
string canonical = WmlWriter.Write(tree.Document);
```

The parser understands nested and amended tags, top-level and multiple attributes, quoted/translatable/raw multiline values, concatenation, variables, formulas, comments, directives, and macro calls. Diagnostics carry source spans and parsing recovers where possible.

## Map C# objects

```csharp
[WmlTag("unit_type")]
public sealed class UnitType
{
    [WmlAttribute("id")] public string Id { get; set; }
    [WmlAttribute("cost")] public int Cost { get; set; }
    [WmlChild("attack")] public List<Attack> Attacks { get; set; }
}

UnitType unit = WmlSerializer.Deserialize<UnitType>(tree.Document);
WmlDocument document = WmlSerializer.Serialize(unit);
```

`[WmlExtensionData]` can retain attributes that are not represented by declared properties.

## Preprocess safely

Use the installation's `data` directory for `{core/}` and `{campaigns/...}` includes. Register each local add-on and its dependencies explicitly before processing.

```csharp
var resolver = new FileSystemWmlSourceResolver(dataDirectory);
resolver.RegisterAddOn("Visitors", Path.Combine(addOnsDirectory, "Visitors"));
resolver.RegisterAddOn("Shared", Path.Combine(addOnsDirectory, "Shared"));

var options = new WmlPreprocessorOptions { SourceResolver = resolver };
options.SetWesnothVersion("1.18.8");
options.Defines["CAMPAIGN_VISITORS"] = "";
options.Defines["HARD"] = "";

var result = await WmlPreprocessor.ProcessAsync(
    "{core/}\n{~add-ons/Visitors/}\n", options, "entry.cfg");
```

`RegisterAddOn` accepts an exact, case-sensitive ID and the approved directory for that ID. It supports `~add-ons/ID/`, `add-ons/ID/` and `data/add-ons/ID/` in includes, `#ifhave` and `#ifnhave`. Path macros such as `{~{ROOT}/about.cfg}` expand before lookup. Relative includes stay within the owning add-on or use the ordinary data roots. Registered folders are excluded from global search. Keep the parent add-ons directory out of the ordinary roots. Reparse points are rejected by default and registered add-on lookups exclude publisher files (`.pbl`).

The library defaults to Wesnoth 1.18.7. `SetWesnothVersion` updates `WESNOTH_VERSION` and the major, minor and revision defines together. `MaxOutputBytes` limits expanded UTF-8 output, counting nested replacements once. Include and macro depth limits also apply.

## Changes in 2.1.0

- The preprocessor supports registered add-ons, nested include paths and grouped arguments immediately after scalars. Source lookup uses an index to preserve expansion provenance on large campaigns.
- Quoted fragments with suffixes now produce the same identifiers and image values as Wesnoth. For example, `id="sample item"_1` yields `sample item_1`. A leading underscore in an ordinary identifier is preserved. Consumers that fingerprint parsed values should review the new results before upgrading.
- The validator detects the installed version, accepts a difficulty symbol and a selected add-on campaign, and includes achievement metadata. Report schema 1.3 replaces the inline `mapData` payload with `hasMapData`. The parsed document still exposes the full attribute.

## Local compatibility checks

The 2.1.0 survey ran with full `{core/}` preprocessing and `NORMAL` on local Wesnoth 1.18.7 and 1.18.8 installations. Each installation produced the following counts.

| Check | Result |
| --- | ---: |
| Campaign folders with ordinary single-player metadata | 18 passed |
| Raw scenario files | 294 of 294 passed |
| Raw campaign unit files | 196 of 196 passed |
| Expanded scenarios | 293 |
| Campaign-specific unit types | 280 |
| Achievements | 35 |

The 19th folder, `World_Conquest`, is multiplayer/resource-oriented and lacks the ordinary campaign metadata this workflow requires. It remains a visible `VAL1001` failure in `-All`.

The local 1.18.8 add-on survey expanded 46 scenarios in `A_New_Order` with its declared `Akladian_Music` dependency and 95 and 115 scenarios in the two `Legend_of_the_Invincibles` campaigns respectively. All three selections passed with deprecation warnings. Local game and add-on data are excluded from Git and NuGet.

These checks cover preprocessing, parsing and DOM inspection. They do not execute Lua, evaluate formulas, simulate gameplay or verify media files. `WmlExpansionProvenance` links nodes and diagnostics to their source, macro definitions and invocation frames. After substitution, a generated macro body maps to its definition block.

## Test an installed Wesnoth campaign

The integration tests can deserialize campaign metadata directly from an installed copy of Wesnoth. Set `WESNOTH_INSTALLATION_PATH` to the game directory; the current fixture validates the main `Heir_To_The_Throne` campaign.

```powershell
$env:WESNOTH_INSTALLATION_PATH = 'I:\SteamLibrary\steamapps\common\wesnoth'
dotnet test --filter 'Category=InstalledGameIntegration'
```

For persistent local configuration, create the ignored file `WesnothMarkupLanguage.Test/.env`. Set `WESNOTH_EXECUTABLE` to run differential tests against the local preprocessor. The previous `WESNOTH_1_18_7_EXECUTABLE` variable remains a fallback.

```dotenv
WESNOTH_INSTALLATION_PATH=I:\SteamLibrary\steamapps\common\wesnoth
WESNOTH_EXECUTABLE=I:\SteamLibrary\steamapps\common\wesnoth\wesnoth.exe
```

Values already supplied by the shell or CI take precedence over `.env` values.

When the installation variable is absent, installed-game integration tests are inert so ordinary builds and pull requests do not depend on a local game installation.

## Validate local campaigns

The repository includes a .NET 8 campaign validator for repeatable local compatibility surveys. Place a local installation beneath `References/Wesnoth-Installation` (or pass another installation root), then select one or more exact campaign directory names:

```powershell
# One campaign
.\scripts\Validate-WesnothCampaigns.ps1 -Campaign Heir_To_The_Throne

# Several campaigns
.\scripts\Validate-WesnothCampaigns.ps1 -Campaign tutorial,Sceptre_of_Fire

# Every campaign that contains _main.cfg
.\scripts\Validate-WesnothCampaigns.ps1 -All

# Test a particular edition
.\scripts\Validate-WesnothCampaigns.ps1 -Campaign Two_Brothers -Difficulty HARD

# Local add-on, with one campaign selected from a multi-campaign folder
$packs = Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'My Games/Wesnoth1.18/data/add-ons'
.\scripts\Validate-WesnothCampaigns.ps1 -AddOnsRoot $packs -AddOn Legend_of_the_Invincibles `
  -CampaignId Legend_of_the_Invincibles_VI -Difficulty NORMAL
```

The wrapper supports `-InstallationRoot`, `-OutputPath`, `-MaxOutputMiB`, `-Configuration`, and `-NoBuild`. The console application can also be used directly:

```powershell
dotnet run --project WesnothMarkupLanguage.CampaignValidator -- `
  --installation-root 'I:\SteamLibrary\steamapps\common\wesnoth' `
  --campaign Heir_To_The_Throne `
  --output artifacts/validation/campaign-validation.json
```

Each run uses `{core/}`, the selected campaign's `define` and `extra_defines`, and one difficulty symbol (`--difficulty`, default `NORMAL`). Choose a symbol the campaign actually uses. The validator reads numeric version fields from `data/tools/wesnoth/version.py` as text. When unavailable, it reports `LibraryDefault` and uses 1.18.7.

For an add-on use `--add-ons-root PATH --add-on FOLDER` and, when needed, `--campaign-id ID`. Use a separate add-ons directory or the installation's `data/add-ons` folder. Only the selected add-on and its transitive `_info.cfg` dependencies are registered. Missing, circular or invalid dependencies produce `VAL1003`. Dependency discovery allows up to 32 folders, 16 levels and 4 MiB per descriptor or entry file. A media dependency can omit `_main.cfg`.

The default report is `artifacts/validation/campaign-validation.json`. It contains normalized source locations, structured provenance, diagnostics, source-map and DOM counts, raw parser results for scenario and unit files, expanded scenario and campaign unit summaries, and achievement IDs and progress metadata. Numbered add-on directories such as `scenarios2` are included in the folder-wide raw scan. Expanded counts use the selected campaign and difficulty. When no inline `[achievement_group]` exists, the validator preprocesses `achievements.cfg` independently with the same options. Each selection receives a status of `Passed`, `Failed` or `ResourceLimit`.

`-All` discovers every folder under `data/campaigns` that contains `_main.cfg`. Folders that are multiplayer/resource-only rather than ordinary single-player campaigns, such as a file set with no matching `[campaign]` metadata, are retained in the report as validation failures with `VAL1001`.

Exit codes are `0` when all campaigns pass, `1` for validation failures, `2` for usage or input errors, `3` when any campaign exceeds the expanded-output limit, `4` for unexpected tool or report failures, and `130` for cancellation. Validation and resource-limit exits still produce a report. Local Wesnoth files are ignored and are not required by GitHub Actions; automated validator tests build temporary synthetic installations instead.

Licensed under the [MIT License](LICENSE).
