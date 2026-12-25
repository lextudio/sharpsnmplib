# C# SNMP Library notes

One repository holds both supported lines of the `Lextm.SharpSnmpLib` package:

| Line | Branch | Supported platforms | Tests |
|---|---|---|---|
| v13 | `master` | .NET 10 and above (the library targets `net8.0`) | `Tests/Tests.csproj` |
| v12 | `release-12.5` | `net8.0`, `net471` | `Tests/CSharpCore/Tests.NetStandard.csproj` |

## Releasing to nuget.org

Releases are built, signed and pushed by hand on Windows. CI only builds and tests. The scripts work the same way on
both lines:

| Script | What it does |
|---|---|
| `dist.nuget.bat` | Deletes old packages, builds Release (each library DLL is signed after it is compiled), copies the packages to the repository root and signs them |
| `dist.publish2nugetdotorg.bat` | Pushes every `.nupkg` in the repository root |

### Before you start

- Get the maintainer's explicit yes for the version being published. A version on nuget.org can be unlisted, but never
  replaced or reused.
- The machine needs the .NET 10 SDK, `pwsh`, `signtool` (Windows SDK) and a code signing certificate.
- Only the maintainer enters signing and nuget.org credentials. Never ask for them in chat, print them, or put them in a
  command, a script or a file.

### Steps

1. **Use a separate worktree with a local branch at the release commit**, so that uncommitted files cannot get into the
   package. The branch name is recorded in the package; without a local branch, the name of some remote branch is
   recorded instead. `dist.nuget.bat` deletes every `*.nupkg` and `*.snupkg` in the folder it runs in, which is one more
   reason not to run it in the main checkout.

   ```powershell
   git worktree add -b <branch> ..\sharpsnmplib-<version> <commit>
   ```

2. **Check the release notes** (`changes.md`, v13 only) and that the version is not on nuget.org yet.

3. **Build without signing and run all tests.** `CI=true` makes the signing scripts do nothing.

   v13:

   ```powershell
   $env:CI = 'true'
   dotnet build Tests/Tests.csproj -c Release -f net10.0
   dotnet Tests/bin/Release/net10.0/SharpSnmpLib.Tests.dll
   Remove-Item Env:CI
   ```

   v12:

   ```powershell
   $env:CI = 'true'
   dotnet build SharpSnmpLib.NetStandard.sln -c Release
   dotnet test Tests/CSharpCore/Tests.NetStandard.csproj -c Release --no-build
   Remove-Item Env:CI
   ```

   Every v12 test target needs its own runtime (.NET 8, .NET 9 and .NET Framework). Stop if a test fails, and say so if a
   target could not be run.

4. **Tag the release commit locally.** GitVersion takes the package version from the tag, so tag before the signed
   build. v12 tags start with `v` (`v12.5.12`); v13 tags do not (`13.0.0`).

   ```powershell
   git tag -a <tag> -m <tag>
   ```

5. **Build and sign** in the worktree. Tell the maintainer first, because signing can ask for credentials more than once.

   ```powershell
   .\dist.nuget.bat
   ```

   The script builds the test projects too. If only a test project fails to compile, do not change the release commit:
   build, sign and pack `SharpSnmpLib/SharpSnmpLib.csproj` alone.

6. **Check the packages yourself.** A failed DLL signature is only a build warning, so the script can succeed with an
   unsigned DLL inside the package. Check that:
   - there is exactly one `.nupkg` and one `.snupkg`;
   - the file names and the `.nuspec` have the right version, and the `.nuspec` has the release commit;
   - every library DLL inside the package has a valid Authenticode signature (`Get-AuthenticodeSignature`);
   - `dotnet nuget verify --all <package>` succeeds;
   - a small console app can install the package and use it.

7. **Push** with `dist.publish2nugetdotorg.bat`. `nuget push` also uploads the `.snupkg` next to the package, so do not
   push it separately.

8. **Check nuget.org**: the new version can be downloaded. Indexing takes several minutes, and symbols can take longer.

9. **Push the branch and the tag to GitHub** when the maintainer says so, then publish the GitHub release. Source Link
   in the package points to the release commit, so stepping into the sources works only once that commit is public.

### Security fixes

Until the maintainer decides to publish, do not push the commits, open a pull request, or describe the problem in
public. Publishing the package makes the fix visible, so agree on the order of package, commits and advisory first.
