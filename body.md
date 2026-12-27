Fixes #519

Adds `Brewlet.Tool`, a local .NET tool run as `dotnet brewlet`, next to the Maven plugin. It knows how `dotnet publish` lays out an application; every OCI step is the matching `brewlet` CLI's, run through an argv list.

```sh
dotnet publish App/App.csproj -c Release -o published --self-contained false
dotnet brewlet build registry.example.com/apps/api:v1 --publish-dir published --platform linux/amd64 --platform linux/arm64
dotnet brewlet push registry.example.com/apps/api:v1
```

**build**

- Finds the entry assembly from the single `*.runtimeconfig.json` (`--entry` when there are several).
- Refuses self-contained output (`includedFrameworks`) and output with no runtime config (Native AOT, single-file), pointing Native AOT to native workloads.
- Copies every file byte for byte into two `/app` layers: NuGet package assets from `*.deps.json` (runtime, native, resources, runtimeTargets) and everything else, so packages cache separately. Symlinks are refused; files become 0644/0755 and directories get a fixed time, so the same publish output gives the same digest.
- Writes `launch.json` with an empty `command` and `args` starting with `/app/<Entry>.dll` (the runtime `ENTRYPOINT` is `dotnet`). `--command`, `--arg`, `--working-dir` and `--env` adjust it; `--launch` passes a hand-written descriptor unchanged.
- Runs `brewlet build` with explicit platforms; `--store` and `--result` pass through.

**push** checks the layout exists and runs `brewlet push`, adding `--source REF` with `--store` like the Maven plugin. `--insecure` passes through for a local registry.

Refusals exit 1 before the CLI runs, usage errors exit 2, and a CLI failure passes its status through.

**Distribution**: the package version comes from `release.json`, and `make dotnet-tool` packs `dist/dotnet-tool/Brewlet.Tool.<version>.nupkg`. `docs/dotnet-tool.md` documents installing it from a GitHub release asset with `--add-source`, and compares that with GitHub Packages (a `read:packages` token for every consumer). I didn't wire the package into the release workflow, because that touches the release policy, notices and attestations. Happy to add it here or in a follow-up, whichever you prefer.

**CI**: `make test-dotnet-tool` builds `bin/brewlet` and runs the tests against it. `pr.yml` gets a `dotnet` scope for `dotnet-tool/*`, and `checks.yml` runs it in the contracts job with the SDK pinned by the .NET fixture's `global.json`.

**Tests** (48): publish layouts (console app with project and package references, ASP.NET Core with two shared frameworks, several apps, self-contained, Native AOT, broken JSON), layer staging (split, modes, directory times, symlinks, empty directories), the launch descriptor and its refusals, CLI argument composition, and command exit codes with a stand-in CLI. One test publishes `integration-tests/fixtures/dotnet`, builds it with the real CLI for two platforms, runs `brewlet verify` and `brewlet inspect`, and checks that a rebuild gives the same digest.

Also checked by hand: the built image ran on `mcr.microsoft.com/dotnet/runtime:10.0-noble-chiseled` with `brewlet run` (the sample's `--probe` reported uid 1654 and `"dependency":"shared-contract"`), and `push` uploaded it to a local registry. `make test-python` and the site build pass.

Questions:

1. Package ID `Brewlet.Tool` and the command `dotnet brewlet`: OK, or would you like another ID?
2. Should Go changes also run the .NET tool check? Today only `dotnet-tool/*` selects it.
