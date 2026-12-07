# Releasing

WinNewsReader is packaged with [Velopack](https://velopack.io). The installer and the update feed are served from
`winnewsreader.com/releases/`, which is where the app looks for updates (`src/App/UpdateService.cs`).

## Cut a release

1. Bump `<Version>` in `src/App/WinNewsReader.App.csproj`, and add an entry to `site/feed.xml` and `site/news/index.html`. Give the entry's `<article>` the id `v<version>` (for example `id="v1.0.0"`): the GitHub Release notes link to `https://winnewsreader.com/news/#v<version>`.
2. Tag the commit and push the tag: `git tag v1.0.0 && git push origin v1.0.0`. A tag with a hyphen, such as `v1.0.0-test.1`, goes to
   the test channel, which only people who chose "Test builds" in Preferences → Advanced follow.
3. The **Release** workflow tests, publishes and packs, attaches the installer and portable zip to a GitHub Release (public, on the
   repository's Releases page), and deploys the site with the new files in `releases/`. The **Pages** workflow
   carries those files along whenever the rest of the site changes.

The workflow accepts only complete `v<major>.<minor>.<patch>` tags with an optional prerelease suffix (such as `-test.1`). It validates the tag before building and passes tag/version values to commands through environment variables.

The release workflow pins the `vpk` CLI to **1.2.161**, matching the app's `Velopack` package reference. Update that workflow pin and the manual command below when upgrading that package. Pages copies the published feeds and every referenced package directly, because running `vpk download` on Linux filters out Windows packages. A missing stable feed or failed download stops deployment so a site update cannot erase the updater files; the test channel may be absent (HTTP 404).

## Republish a completed release site

Pages uploads the assembled site in a preparation job, then deploys it in a separate dependent job to avoid the Pages action’s immediate artifact lookup race. Each preparation attempt uses a distinct artifact name, passed to deployment through job outputs. A failed-jobs-only retry reuses the successful preparation job’s artifact; rerunning all jobs creates a new name without duplicate matches. Both normal site updates and release-site recovery use this deployment job.

When intentionally replacing a release with the same version, merge the replacement through a PR, then move and push its version tag to that commit. The Release workflow excludes the old package for that version before packing and replaces the GitHub download assets. Existing installations of that version will not detect a newer update; use a new version when those users need an automatic update.

If Pages reports success but the update feed is missing or stale, run **Pages → Run workflow** and set `release-run-id` to the successful **Release** workflow run ID. This validates the source run and restores the signed packages and update feed from its `github-pages` artifact alongside the current site content, without rebuilding or signing again. Leave the input blank for the normal site update. The source artifact must still be retained by GitHub Actions.

After deployment, check `https://winnewsreader.com/releases/releases.release.json` contains the expected version and that the installer and portable downloads respond successfully. A green deployment alone does not prove the update feed is being served.

For a Store-only rebuild of the current app version, run **Actions → Store MSIX → Run workflow** on `main`. Download the `WinNewsReader-Store-MSIX-<version>` artifact and extract its unsigned `-store.msix` for Partner Center. This does not republish the installer or update feed. See [Windows packaging](../packaging/windows/README.md) for validation and certification limits.

## Build one by hand

```
dotnet publish src/App -c Release -r win-x64 --self-contained -p:Platform=x64 -o artifacts/publish
dotnet tool install -g vpk --version 1.2.161
vpk pack -u WinNewsReaderApp -v 1.0.0 -c release -p artifacts/publish -e WinNewsReader.exe -o artifacts/releases --packTitle WinNewsReader --framework webview2 --icon src/App/Assets/AppIcon.ico
```

`artifacts/releases/WinNewsReaderApp-release-Setup.exe` installs it for the current user, with no administrator rights, and the
`-Portable.zip` runs from any folder. On the GitHub Release they are attached as `WinNewsReader-<version>-Setup.exe` and `WinNewsReader-<version>-Portable.zip`; the feed keeps Velopack's names. Both install the WebView2 runtime first if the PC lacks it.

## Size

The app is self-contained, so the installer carries the .NET runtime and the Windows App SDK: about 80 MB (the app itself is a few
megabytes). The project references only the Windows App SDK parts it uses (`Base`, `Foundation`, `InteractiveExperiences`, `WinUI`,
`DWrite`, `Runtime`) rather than the `Microsoft.WindowsAppSDK` metapackage, which also brings AI, ML, Search and Widgets (ONNX
Runtime, DirectML and more) and added about 27 MB to the installer. Updates after the first install are deltas, so much smaller.

## Notes

- The install folder is `%LOCALAPPDATA%\WinNewsReaderApp`. The reader's data lives in `%LOCALAPPDATA%\WinNewsReader`, so
  uninstalling leaves feeds and settings alone.
- The installer runs the app with `--veloapp-install`, which registers `feed:`, `feeds:` and `winnewsreader:` links, the
  `.nnwtheme` file type and a Default apps entry (`ShellRegistration`); uninstalling reverses it.
- The Apps and Features uninstall command first launches WinNewsReader to request graceful shutdown of same-install instances,
  then starts Velopack's uninstaller so tray icons are disposed before the install directory is removed.
- A second launch, such as clicking a `feed:` link, hands its arguments to the copy already running (`SingleInstance`).

## Signing and the Microsoft Store

Without signing, SmartScreen warns about the installer. The workflow signs with a Certum certificate through SimplySign when the
`CERTUM_USERNAME`, `CERTUM_OTP_URI` and `CERTUM_KEY_ID` repository secrets are all set, and publishes unsigned otherwise. It also
builds an unsigned MSIX for the Microsoft Store and uploads it as a workflow artifact. Both follow the sibling bunyi-app project; how
they work, the Partner Center identity, and what to test before submitting are in
[packaging/windows/README.md](../packaging/windows/README.md). Testing the package on a clean VM and submitting it are the open items in PLAN.md.
