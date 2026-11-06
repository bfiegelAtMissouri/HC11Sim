# Releasing HC11Sim

GitHub builds HC11Sim for you. You do not need Visual Studio, .NET, or any other software on your computer to make a
release: you only change files, commit, and push, as you already do.

## What happens automatically

Every time a commit reaches GitHub, GitHub Actions (GitHub's build service) **runs all the tests**, including the
comparisons with Wookie (about 290 tests). On a branch other than `main`, that is all. When the commit is on `main`, it
also does this, in about 5 minutes (if any test fails, it stops, and nothing is released):

1. **Builds** the Windows program, the Mac app, the Android app, and the browser version (a static website).
2. **Puts the browser version on GitHub Pages**, when that is set up (see "One-time setup" below).
3. **Publishes a release** on the repository's Releases page, named for the build date and time (Central time),
   for example "HC11Sim 2026-10-29 20:21", with these files:

| File | For |
|:--|:--|
| `HC11Sim-Windows.exe` | Windows. Double-click it; nothing to install |
| `HC11Sim-Mac.zip` | Macs with Apple silicon (M1 and later). Follow the "Open Anyway" steps in the README, once per version |
| `HC11Sim-Android.apk` | Android phones and tablets. Allow installing apps from that source when Android asks |
| `HC11Sim-Browser.zip` | The browser version, for any web server (it is also on GitHub Pages when that is set up) |

GitHub sends you an email when a build fails.

## Making a release

1. Commit and push your changes to `main`, as usual.
2. Wait about 5 minutes.
3. Open the repository on github.com and click **Releases** (right side of the main page).
4. Share the release's address, or download the files from it and share them.

To build again without changing anything (for example, to get a fresh release), go to the **Actions** tab, click
**HC11Sim** on the left, then **Run workflow**, then the green **Run workflow** button.

## If a build fails

On the **Actions** tab, a failed run has a red X. Click it to see which step failed. The message under
"Annotations" usually says why.

| Failed step | What it means | What to do |
|:--|:--|:--|
| Test | A change made HC11Sim give a different result from Wookie or from the Motorola manual | Click **Test**, then **Run all tests**, and look for lines starting with `failed`; each names the test and the difference. Undo the change |
| Android, "signing secrets are not set" | The one-time setup below was not done | Do the one-time setup. The Windows and Mac files are still released |
| Android, other errors | Usually a change in Google's or Microsoft's Android tools | The Windows and Mac files are still released; the release notes say the Android app is missing |
| Windows and Mac | Usually a problem in the code that the tests did not catch | Undo the last change |
| Browser | Usually a change in Microsoft's WebAssembly tools | The other files are still released |

## One-time setup (already done except where noted)

- **Build pipeline**: `.github/workflows/build.yml` in the repository (done).
- **Android signing key** (you must do this once): Android only installs a new version over an older one when both
  are signed with the same key. The key is in `hc11sim-release.keystore`, and GitHub needs it and its password as
  two "secrets" (values only the build can read):
  1. On github.com, open the repository, then **Settings > Secrets and variables > Actions**.
  2. Click **New repository secret**. Name: `HC11SIM_KEYSTORE_BASE64`. Secret: paste the long text from the
     `HC11SIM_KEYSTORE_BASE64` section of `android-signing-secrets.txt`. Click **Add secret**.
  3. Click **New repository secret** again. Name: `HC11SIM_KEYSTORE_PASSWORD`. Secret: the password from the same
     file. Click **Add secret**.
  4. Keep `hc11sim-release.keystore` and `android-signing-secrets.txt` somewhere safe outside the repository (for
     example, a private cloud folder). Never commit them (`.gitignore` excludes them). If they are lost,
     users must uninstall the old Android app before installing a new one.

- **Browser version on GitHub Pages** (free; needs a public repository):
  1. On github.com, open the repository, then **Settings > Pages**. Under "Build and deployment", set **Source** to
     **GitHub Actions**.
  2. Open **Settings > Secrets and variables > Actions**, choose the **Variables** tab, and click **New repository
     variable**. Name: `HC11SIM_GITHUB_PAGES`. Value: `true`. Click **Add variable**.
  3. Push to `main`, or use **Run workflow**. The browser version is then at
     `https://bfiegelatmissouri.github.io/HC11Sim/`, and every release on `main` updates it.

## Cost

For a public repository, GitHub Actions is free on GitHub's standard build machines. For a private repository,
GitHub's free plan includes about 2,000 build minutes a month and a limited amount of storage. A release build on
`main` uses about 10 minutes; a push to another branch only runs the tests, about 1 minute.

## Running the tests on a computer (optional)

With Visual Studio 2026 (Visual Studio 2022 cannot build .NET 10 projects): open `HC11Sim.sln` and use
Test > Test Explorer > Run All Tests. With the .NET 10 SDK installed: `dotnet test --project tests/HC11Sim.Tests` in
this folder. Neither is needed for releases.
