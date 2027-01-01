# How BCU identifies leftovers

Choose the application once. Its registered uninstaller handles the installed
components. After a confirmed uninstall, BCU refreshes the inventory and
checks which leftover files it can safely recycle. Keep the Recycle Bin
intact until you have checked the result.

## What connects an item to an application?

| Evidence | How BCU uses it | Limits |
| --- | --- | --- |
| [Windows uninstall registration](https://learn.microsoft.com/windows/win32/msi/uninstall-registry-key) | Read the selected product's registration under `Software\Microsoft\Windows\CurrentVersion\Uninstall` in `HKCU` and `HKLM`, including 32-bit registrations. Check the publisher's command, product and location again before launch. | Missing, changed or unreadable registrations cannot stand in for a verified removal. |
| Windows Installer product code | Pass the exact code to [Windows Installer](https://learn.microsoft.com/windows-server/administration/windows-commands/msiexec) for removal. Query its state after exit. | Windows handles component sharing and rollback. BCU does not unpack the MSI or inspect every executable. |
| [Installer shortcut](https://learn.microsoft.com/windows/win32/api/msi/nf-msi-msigetshortcuttargetw) | Before launch, check the product code of an advertised link. After removal, require the same file ID, metadata and content digest. The registration can disappear before Windows can decode a link again. | Ordinary links require a direct executable target under the exclusive installation. Unrelated launchers and links with extra arguments are excluded. |
| Store and package records | The Store helper, Scoop, Chocolatey and game clients use their own identifiers and removal commands. | A successful handoff to a client alone does not confirm that the application was removed. |
| Installation directory | Compare the recorded folder with the current application's location and all remaining owners. Check protected locations, file identity and Windows Installer folder registrations. | A guessed folder, a shared root, a junction in the path or a matching name alone cannot establish ownership. |
| Settings and startup entries | Probe exact software keys, registered clients and existing startup references. Confirm the referenced path belongs to the selected installation. Recheck the specific value or object before acting. | A sibling program from the same vendor can keep its settings. Indirect or ambiguous references require review. |

## Default desktop deep scan

The uninstall wizard's **Settings** tab has **Deep scan for leftover
folders and registry keys after uninstall** on by default. Turn it off for
the narrower direct checks. An existing preference to skip leftover searches
still takes precedence. The console, separate manual search and simulation
do not silently opt in to additional deletions.

The desktop shows all candidates for review by default. A matching product
name or publisher can raise an item's score. Evidence of another possible
owner can lower it. Scores of 2 to 4 are Good and scores of 5 or more
are Very Good. BCU preselects an item only when it scores at least Good
and has direct ownership evidence without conflicting claims. A name match
alone stays unchecked even when the score is high. An unchecked child
also keeps its parent directories and registry keys unchecked. Inspect folders and
registry keys before confirming the selection. Cancel to keep everything
on the list.

A protected draft can rule out an entire directory. BCU can still offer
its separate cache folders, configuration files, logs and named default
resource bundles. These suggestions stay unchecked. Inspect their contents
before selecting them, as folders can include files you put there yourself.
Directories named with a cache suffix can appear alongside known cache
folders. Extended and deep review both allow manual selection of suspected
cache data, including a damaged database or unrecognized Chromium record.
When a database has a journal, shared memory or write-ahead log, select
the whole group through its parent folder. The file cannot be removed
individually. Both reviews recheck cache contents before accepting and
executing a selection. Locked files and changed contents invalidate that review.
Chromium record names and folders are matched without regard to case.
Conflicting Firefox registrations, including alternate paths to the same
package, require manual selection even when one registration is valid.

Automatic file recycling and automatic registry cleanup are off by default.
Upgrading from an earlier build also starts with review enabled. The new
opt-in preferences are separate from the old automatic cleanup defaults.
You can enable either one. BCU skips review only when every candidate
qualifies for an enabled option. If one item requires a decision, you can
review all the results together before BCU removes anything. A high score
alone never authorizes automatic removal.

Under Local AppData, BCU checks the exact product's `-updater` folder for
`installer.exe` and `setup.exe`. It compares the PE product and company
fields with the uninstall entry without executing the file. For updater folders
named after a package ID, the ID must start with the previously confirmed
executable stem (after an optional @). Only updater files are eligible through
that alias. These fields
are evidence of ownership, not a digital signature. Other recognized
files include versioned Electron app archives, Chromium blockfile caches,
SumatraPDF thumbnail images and Audacity's last run log. Each rule checks
the layout and file contents. New files, backups, preferences and session
databases do not qualify just because they are in the same folder.

### Downloads and caches after repeated use

* For Electron updates, a staged installer in `pending` must match the
  filename and SHA-512 in [the updater's local metadata](https://github.com/electron-userland/electron-builder/blob/master/packages/electron-updater/src/DownloadedUpdateHelper.ts)
  and the registered company and product. The metadata is recycled with
  the verified download. A recognized single-file block map must cover
  the installer size in the same folder. The local metadata check does
  not authenticate the publisher. BCU never runs a cached installer.
* For the stable Microsoft Visual Studio Code registration, check
  `%APPDATA%\Code\CachedExtensionVSIXs`. Require a bounded VSIX archive
  whose filename, XML identity and package.json agree. Recognize Chromium
  code cache entries in both the current and earlier version directories
  under `CachedData`. A separate rule recognizes the exact complete
  [bundled computer-use component](https://github.com/microsoft/vscode/blob/1.151.1/src/vs/platform/agentHost/node/copilot/copilotComputerUsePlugin.ts#L42-L53)
  at version 0.1.102 for Windows x64. Any extra or modified file excludes
  this component. With profile cleanup enabled, compare [installed extensions](https://code.visualstudio.com/docs/configure/extensions/extension-marketplace#_where-are-extensions-installed),
  against their matching downloaded VSIX. Keep unverified or modified
  files, extensions shared by profiles, workspaces and local history.
  Recheck the default and sibling extension registries at confirmation and
  before recycling each installed file. If a registry changes, appears,
  disappears or cannot be verified, the old selection requires a new scan.
* Chromium-based apps can leave compiled JavaScript or WebAssembly files.
  Verify the [entry format](https://github.com/chromium/chromium/blob/main/net/disk_cache/simple/simple_entry_format.h)
  and the key-derived filename. Ignore incomplete files and unknown formats.
* For Firefox and Firefox Developer Edition, match both application paths
  in the roaming profile's `compatibility.ini` to the uninstall location.
  In the matching local profile, recognize individual HTTP(S) entries in
  `cache2\entries` and known binary startup, script and URL caches in
  `startupCache` by name, signature and header length. For web content
  check the [Mozilla record layout](https://github.com/mozilla-firefox/firefox/blob/main/netwerk/cache2/CacheFileMetadata.cpp)
  and key-derived filename. Skip pinned, encrypted and unrecognized entries.
  Never remove bookmarks, passwords or session history using this rule.

These checks are limited to known locations under the current account.
The profile checkbox includes verified preferences, usage records and
extensions in the scan even when automatic recycling is off. The download
folder, personal documents and unrelated profiles are outside these rules.
Recycle Bin contents continue to occupy disk space.

### Original files in a user profile

Before launching a registered uninstaller, BCU records a small, local list
of known files, their Windows file identities and SHA-256 digests. It checks
them after uninstall and at removal time. Changed or shared copies are
excluded. No folder is deleted by this rule. Database journals, WAL or SHM
files block removal of the associated database.

* **Notepad++** stores its language and style models in the installation
  folder. Compare the actual user XML with those models before they vanish.
  Allow the [generated model date](https://github.com/notepad-plus-plus/notepad-plus-plus/blob/v8.9.9.1/PowerEditor/src/Parameters.cpp#L2195-L2300)
  and indentation, retaining user text, comments, attributes and unknown
  nodes. Two exact model/output digest pairs account for serialization
  differences. Other recognized files are the four shipped examples and
  the two built-in XML defaults from the
  [8.9.9.1 release](https://github.com/notepad-plus-plus/notepad-plus-plus/releases/tag/v8.9.9.1).
  BCU avoids the [silent command that discards the profile](https://github.com/notepad-plus-plus/notepad-plus-plus/blob/v8.9.9.1/PowerEditor/installer/nsisInclude/uninstall.nsh#L146-L152).
  Keep the settings in the publisher's dialog to protect session backups.
* **Audacity 3.7.9** can leave the initial plug-in registry, an empty plug-in
  settings file and a cloud database with only its migration metadata.
  Any changed byte excludes the affected file, including a pending project.
* **ShareX 22.5.0** can leave a blank history database and unchanged hotkey
  and uploader defaults. Only these specific paths and validated program logs
  inside the standard ShareX folder are checked. Screenshots, configuration
  backups, actual history, personalized uploaders and credentials stay put.

To refresh the digest list in `FactoryFile.cs`, use checksum-verified release
files or independent first launches in disposable Windows environments.
Compare the entire file, identify its role and check all tables of a new
database for history, queued work and user content. The
[clean reference run](https://github.com/crazysmile-PhD/Bulk-Crap-Uninstaller/actions/runs/51882457430)
records the inspected template pairs, fresh defaults and database row counts.
Keep a modified-profile test for each rule. A changed file, a different
database schema or an unfamiliar release can reduce the number of matches.

In addition to the direct checks, BCU looks for renamed Start menu or
desktop shortcuts and shell registrations pointing inside a confirmed
installation. When the original registration is gone, it also checks
Roaming, Local, LocalLow and ProgramData for product folders, including
those under a publisher's folder. The registered name and its version-trimmed
form help identify possible matches. A match may contain settings, saves
or personal files. Before recycling, BCU rechecks the missing registration
and the reviewed contents. The deep scan skips inaccessible individual shell
records and omits optional data folders it cannot fully review within the
file-tree limits. This search does not cover all products with
unrelated data folder names or data under other users' profiles.

### Automatic registry backup and removal

After the registered uninstaller finishes, the desktop checks ownership
again. The scope includes application-specific protocol and open commands,
App Paths entries, simple installation metadata and orphan COM servers.
BCU checks the original application, exclusive installation directory and
the permitted fields of each registration. Executable references must
match the application and point to a file that is now missing. For an
installer without a location, a registered icon executable and a separate
uninstaller in the same verified folder can establish the registry search
root. This evidence cannot authorize deleting the folder.

Even when you select items manually, the deep scan backs up each registry
key before removing it. Each gets a dated Unicode `.reg` file in
`%LOCALAPPDATA%\BCUninstaller\Registry Backups`. BCU flushes the backup,
compares it with a fresh export and rechecks the key before removal. If any
check fails it leaves that key alone. Overlapping ownership, unrecognized
values, unexpected children and registry redirects are excluded from automatic
selection. Windows' own current-user Classes mount is verified against
the account SID. An incomplete scan disables the entire automatic selection.

To restore a key, inspect the dated file and import it with Windows Registry
Editor under the same account. A backup stores values and subkeys only.
Check for changes from a reinstallation before importing it.

### Registry suggestions

For example, after removing Northwind's ExampleEditor, BCU can show
`HKCU\Software\ExampleEditor` or `HKCU\Software\Northwind\ExampleEd` even
if neither key records an install path. Under the user and machine software
roots, including their 32-bit views, BCU checks product names and looks
under known publisher branches. The deep scan can also suggest related
file associations for review.

Double-click the path to inspect a key. Check the values and any subkeys
before selecting it. Removing a key removes its entire branch. BCU checks
that the original registration is still gone and the reviewed key is
unchanged before removal.

## Folder review and recovery files

BCU inspects the contents of confirmed installation folders as well as
optional data folders. It omits folders containing recognized recovery
files, backups, projects, common document formats or links, and skips
trees it cannot fully inspect. It checks the registration, file identities
and directory entries again before recycling a selected folder. Adding
a file during review invalidates that selection.

Names and extensions cannot identify every personal file. Inspect any
folder you select manually because Windows recycles its entire contents.
Save your work before uninstalling. BCU cannot recover edits that exist
only in memory or protect data deleted by the publisher's own uninstaller.

### Why check an advertised shortcut before uninstalling?

On the disposable Windows Installer fixture, Windows returned error 1627
(`ERROR_FUNCTION_FAILED`) for an unchanged shortcut copy after the product
was removed. BCU accepts only a successful product lookup before uninstall.
After removal it rechecks the file identity and contents and the missing
product. A changed shortcut stays in place.

## Running programs and files in use

Before uninstalling, before an interactive retry after a batch ends and
before removing selected files, BCU checks for running programs. It can
ask Windows Restart Manager which processes hold files that could not be
opened for deletion. The read-only check looks at up to 4,096 entries,
4 MiB of path text and 256 locked files per pass. It may miss other
locks, including inaccessible files and locks acquired after the check.

Save your work and exit the programs normally when possible. The separate
force-close dialog starts with nothing selected. It only offers eligible
processes in the current user's session. BCU rechecks the creation time
and process identity before terminating each selection. It never closes
a process tree or an arbitrary file handle. System processes, services
and the desktop shell are excluded. If a process cannot be ended, close it
manually and retry. Changes to reviewed data can require a fresh scan.

## Reproduce the Windows Installer comparison

Build the Release tests on Windows and run
`dotnet source\BulkCrapUninstallerTests\bin\TestProbe.dll deep-cleanup-fixture`
from the repository root in an interactive desktop session. This explicitly
installs and removes a unique per-user MSI. The probe adds a renamed shortcut,
a roaming data folder and an HKCU key, runs Windows Installer removal, compares
the two scans and explicitly selects only the three verified test items.
It checks the neighboring folder and key remain intact. In a noninteractive
service session the probe reports when Windows recycling cannot be tested.
The fixture measures known leftovers and cannot predict results for every app.

## Limits on optional work

- Portable discovery is off by default. When requested, it searches at most
  two levels below a candidate directory and stops considering a directory
  as a portable product once it encounters its 41st eligible executable.
- A file-tree pass has a budget of 100,000 entries, 2,048 directories, 32
  levels and 32 MiB of path text. A folder review that cannot finish cannot
  authorize deletion. Reported sizes are used unless measurement is requested.
- The Chocolatey reader prefers the installed `.nuspec`. If only a `.nupkg`
  exists it reads one matching top-level manifest. The archive must fit in
  8 MiB with at most 1,024 entries. The manifest is limited to 1 MiB and a
  64-to-1 expansion ratio. Actual output is checked. Nested archives stay
  closed. Each local package source also has a shared work budget.
- BCU reads an NSIS stub only when quiet-command generation is enabled and
  a bare executable needs a quiet command. The read stops at 1 MiB.

These are application limits. See the [.NET archive guidance](https://learn.microsoft.com/dotnet/standard/io/zip-tar-best-practices)
and [Fifield's study of ZIP expansion](https://www.usenix.org/conference/woot19/presentation/fifield).

## Where the idea comes from

[Morgenstern and Brosch](https://www.av-test.org/fileadmin/pdf/publications/vb_2007_avtest_paper_malware_removal-beyond_content_and_context_scanning.pdf)
describe identifying primary components and applying relationships to related
files and registry entries. [Hsu and colleagues](https://rist.tech.cornell.edu/papers/bttf.pdf)
describe a different source of evidence, a history recorded while the program
ran. Managed security products can record [file events](https://learn.microsoft.com/defender-xdr/advanced-hunting-devicefileevents-table)
and [registry events](https://learn.microsoft.com/defender-xdr/advanced-hunting-deviceregistryevents-table)
with an initiating process. An [NTFS change journal record](https://learn.microsoft.com/windows/win32/api/winioctl/ns-winioctl-usn_record_v2)
alone does not identify the writer. BCU uses existing registrations and
references. It does not install a monitoring agent or replay applications.
