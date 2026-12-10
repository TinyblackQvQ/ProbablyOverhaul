# REV13 story and crate parity

This manual suite compares the bundled visitors, dialogue, story schedules, and crate contents with stable `100-rev13`. Run it from the repository root with the game references configured.

```sh
dotnet msbuild checks/Validation.csproj -restore -t:RunChecks -p:CheckSuite=general/temp-parity/rev13-story -p:Configuration=Release
```

The persistent story, cassette playback, and actor settlement checks run in `hosts/story`, `hosts/shop`, and `gameplay/trade` respectively. `general/temp-parity/Rev13CatalogItems.cs` keeps the REV13 cassette catalogue comparison.
