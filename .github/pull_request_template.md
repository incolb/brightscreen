## Change

What problem does this solve? Describe the user-visible behavior before and after.
Link a related issue if one exists.

## Verification

List checks you ran and their results. Mark untested behavior explicitly.
For documentation-only changes, describe the links or instructions you checked.

For code changes, run the relevant tests on Windows from the repository root.

```powershell
dotnet build BrightScreen.sln -c Release
dotnet test BrightScreen.sln -c Release --no-build
```

For display changes, include the Windows build, connection type, HDR state and relevant display checks in `docs/display-testing.md`. Omit serial numbers, raw EDID, usernames and personal files.

## Compatibility and recovery

Which setups might be affected? How can a user restore their previous settings if something goes wrong?
For release changes, compare the tag, executable version and installer version, and check updates from the previous build.
