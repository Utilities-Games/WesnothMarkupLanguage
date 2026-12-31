# Local Wesnoth installation

Copy a local Battle for Wesnoth installation into this directory, or pass its location with `-InstallationRoot`. The resolver rejects linked files and directories. The mainline campaign validator uses the following paths.

- `data/core/_main.cfg` and the rest of `data/core`
- `data/campaigns/<CampaignName>/_main.cfg` and the selected campaign files
- `data/tools/wesnoth/version.py` when available for version detection

Fonts, images, and sounds may be retained for other local workflows, but the validator reads WML configuration only. The game-data subdirectories are intentionally ignored by Git so builds and GitHub Actions never depend on licensed local installation content.

Run these examples from the repository root.

```powershell
.\scripts\Validate-WesnothCampaigns.ps1 -Campaign Heir_To_The_Throne
.\scripts\Validate-WesnothCampaigns.ps1 -Campaign tutorial,Sceptre_of_Fire
.\scripts\Validate-WesnothCampaigns.ps1 -Campaign Two_Brothers -Difficulty EASY
.\scripts\Validate-WesnothCampaigns.ps1 -All
```

For a local add-on, keep its files in the user data directory. Pass `-AddOnsRoot` pointing at the directory containing the add-on folders and `-AddOn` with the exact folder name. Use `-CampaignId` to select one of several campaigns within a folder. The [project README](../../README.md) describes the available options and report fields.

`-All` includes every `_main.cfg` folder under `data/campaigns`. Multiplayer/resource-only folders without ordinary `[campaign]` metadata are reported as `VAL1001` validation failures rather than silently skipped.

The default report is `artifacts/validation/campaign-validation.json`. Schema `1.3` includes raw scenario and unit file checks, expanded scenario and campaign unit summaries, achievement metadata and normalized provenance for diagnostics and expanded nodes. It records the presence of inline map data without copying the map.
