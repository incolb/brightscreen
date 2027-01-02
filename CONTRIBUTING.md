# Contributing to BrightScreen

Bug reports, hardware observations, translation corrections and small code changes are welcome. You can write in English, Uzbek or Russian.

## Reproduce a problem

Search [existing issues](https://github.com/incolb/brightscreen/issues) and add details to a matching report. For a new display problem, use the [display checklist](docs/display-testing.md). If a check fails, record what happened before attempting a reset. Do not repeat a test that makes the screen difficult to use.

Include the Windows build, app version, package type, monitor connection, HDR state and any dock. A useful reproduction distinguishes a change in the physical backlight from a change in the rendered image. Report only what you can observe. Remove identifiers and customer data.

## Submit a change

1. Start a branch from the current main branch. Keep each pull request focused on one behavior.
2. For a bug fix, add a test that reproduces the problem when practical. Keep tests independent of connected displays and live network calls. Use sample metadata for release tests.
3. Follow the [Windows build instructions](README.md#build-from-source). Record the commands you ran, results and any manual checks still needed.
4. For UI text, check English, Uzbek and Russian at normal and enlarged Windows scaling. For display changes, list tested connections and what happened on the other monitors.
5. Link the issue in the pull request when applicable. Check the Windows workflow before merging.

## Maintainer release checks

- Use a stable tag in the form `vMAJOR.MINOR.PATCH`. Pushing a release tag starts publication. Use an ordinary branch for tests.
- For a local version check, open a fresh PowerShell session on Windows. The sample tag below only sets environment variables for the build. It does not publish a release.

```powershell
$env:GITHUB_REF_TYPE = 'tag'
$env:GITHUB_REF_NAME = 'v2.3.4'
dotnet build src/BrightScreen/BrightScreen.csproj -c Release
if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
$dll = Resolve-Path 'src/BrightScreen/bin/Release/net8.0-windows/BrightScreen.dll'
$version = [Reflection.AssemblyName]::GetAssemblyName($dll.Path).Version
if ($version.ToString(3) -ne '2.3.4') { throw "Unexpected assembly version $version" }
```

- Close that session before building a normal package. Check the installer, portable executable, ZIP and exact file names in `SHA256SUMS.txt`.
- In a disposable Windows profile, test upgrading from the prior release. Check that settings survive, that the app still starts, and that a second check does not offer the same version again.
- Record which steps were performed and which remain untested. Keep unreleased changes separate from published notes.
