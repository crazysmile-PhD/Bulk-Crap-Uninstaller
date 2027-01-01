# Discovery and cleanup architecture

The desktop application owns its windows, filter editors, icon lists, their
localized resources, and the choice of how to present errors. `UninstallTools`
owns application discovery, entry merging, startup data, uninstallation and
leftover detection. It no longer implements WinForms controls or calls dialog
helpers. Shared icon extraction lives in `KlocTools`.

The supported desktop is Windows 11 build 26100 or newer on x64 and ARM64.
Discovery and cleanup use Windows APIs, registry data, COM, `System.Drawing`, and
shared utilities in `KlocTools`, which itself includes Windows UI components.

## How BCU itself is installed

The `Installer` target in `publish.proj` packages the same directory as the
portable build. `PackageBuilder` runs only during development. Windows MakeCab
compresses its file list and Windows Installer stores the cabinet in one MSI.
`InstallerDatabase` owns the MSI schema and bound records. `PackageLayout`
owns install conditions, upgrades and the Start menu shortcut. Its only custom
action is a [type 51 property assignment](https://learn.microsoft.com/windows/win32/msi/custom-action-type-51)
for the registered install location. Windows handles setup, repair and removal.

Each package build has a new product code. Components keep their identity for
the same architecture and destination path. The upgrade family stays fixed.
Windows Installer compares the first three version fields. Same-version builds
can replace each other. Installations from the old EXE must be removed first.

`BcuInstallation` uses the main executable's component ID to look up the
product and its machine-wide key path. The desktop app compares the full path
to its running copy and rechecks the product before requesting removal. The
other application discovery rules do not participate in self-removal.

## Settings, discovery and enrichment

The desktop application translates its current settings into an
`ApplicationDiscoveryOptions` for each scan. The console constructs its own
options. Scan choices, custom program directories, quiet-command generation
settings, startup sources, and the optional application-info cache are explicit
inputs. The scanner snapshots mutable collections before using them. Source,
directory and command-generation choices stay fixed for the scan; a cache can
still be retired when the user disables or clears it.

`ApplicationUninstallerFactory` coordinates registry and drive discovery with
independent sources. `CreateDefaultIndependentFactories` maps the options to
built-in sources and their merge order; callers can supply another sequence.
Each source receives a non-null progress callback, and cancellation propagates.
Startup discovery likewise accepts named `StartupDiscoverySource` objects;
`StartupManager.CreateDefaultSources` creates the built-ins in order. Callers
can replace or extend the list without mutating a process-wide registry.

Windows Update management belongs to Windows Settings. A link on the detection
tab opens `ms-settings:windowsupdate` only when clicked. Neither client queries
the Windows Update Agent or requires an update helper for cleanup. Windows
optional features and the filter for application patches remain independent.

Each scan waits for its independent sources and its registry, directory and
enrichment workers before returning. Workers report progress one at a time.
A failed or cancelled worker stops further items from starting in that stage.
The caller receives the original exception after in-flight operations finish. A provider
blocked in a Windows call can delay cancellation until it returns.

Directory discovery and enrichment share one physical disk map per scan. They
read the WMI associations when a stage first spans multiple logical roots.
Unmapped roots share a final bucket, and an unavailable map puts all items in
one bucket. Each bucket has at most two workers, whose results are merged in
partition order.

Registry discovery queues key names and opens each child for the duration of its read.
Progress includes names that disappear between enumeration and reading.
Windows Installer exposes registered products and their properties directly.
Inventory never opens a cached MSI database or enumerates its components.
The explicit portable program search owns the executable finder. Registered
applications do not need a directory listing to be shown or uninstalled.

Discovery, startup enumeration and leftover scanning receive an error callback.
The desktop supplies a dialog handler and the console writes to standard error.
Failures that were displayed directly by discovery helpers are reported through
that boundary; some best-effort operations still log or skip errors as before.

`ApplicationInfoCacheSession` owns one cache lifetime. The desktop owns its
session and passes a captured `IApplicationInfoCache` to discovery. Disabling or
clearing the session retires old snapshots, preventing a running scan from
recreating a deleted cache. Clearing an enabled session creates a fresh cache
without switching off the user's setting. The cache is an atomic JSON snapshot of the
last inventory. Only display metadata can be restored. A matching ID, location
and version are required. Duplicate identities are rejected. Commands, product
codes, notes, paths to remove and ownership are always obtained independently.
Full scans and background size updates both check cancellation before publishing
the built-in cache. The desktop scans at startup and on refresh (F5).

`InfoAdderManager` accepts a per-scan `GenerateQuietCommands` choice or a supplied
sequence of adders. `CreateDefaultInfoAdders` preserves equal-priority ordering.
The opt-in installer rule recognizes bare NSIS or Inno Setup executables and
adds documented silent switches. Each independent source contributes a working
copy so a merge cannot change the factory's input for the next scan. Every scan
recomputes inferred commands, installer types and command-derived locations.
Existing vendor commands and confirmed installation paths take precedence.
Retry compares resolved executable paths and preserves argument spelling.
A quiet-only command can identify a product during discovery, but is never
copied to the ordinary command. Review and interactive retries require a
separate action or a command built from a validated Windows Installer product.
For a Notepad++ registration requiring a profile prompt, accept only the plain
interactive executable. If unavailable, use the vendor's uninstaller.
Steam and Oculus require their own client confirmation. Ordinary lists use
reported sizes. An explicit size request measures each eligible directory
once per scan and skips reparse points.

`ApplicationEntryMerger` combines entries independently of the orchestrator or
enrichment manager. `ApplicationEntryPropertyMetadata` defines copy order and
the uninstaller fields that must travel with `UninstallerKind`. Each entry caches its
version-trimmed name alongside the effective display name, including the
registry fallback. A changed name invalidates the cached value on the next read.

`EntryMatchIndex` looks up install paths and uninstall commands before comparing
metadata. For orphan directories it also indexes full ancestors of the parsed
uninstaller directory. UNC paths retain both leading separators. The walk stops
below a drive or share root. A prefix such as `Foo` in `FooBar` or a path in an argument
does not establish ownership. Original inventory positions break ties across
all three lookups. A merge removes the old keys and indexes the updated entry.
Unmatched entries join the inventory only after the batch finishes.

## Paths, startup matching and leftovers

Program roots are supplied to install-location validation, startup assignment
and leftover scanners. They include the user's custom program directories:
protecting a shared program root is necessary to avoid treating it as an
individual application's install directory. Directory discovery receives its
own custom-directory snapshot. The inventory also captures the source options
and a read-only copy of the roots so later caller changes cannot weaken an
existing review. The legacy `UninstallToolsGlobalConfig` name now
holds environment paths and safety policies rather than mutable UI settings.
Known folders and leftover-search locations are initialized independently when
needed; obtaining settings or program roots does not enumerate leftover paths.

Startup associations use executable paths and the most specific matching
installation. A tie provides no exclusive owner. Application services come
from the Service Control Manager and scheduled program actions from Task
Scheduler. Names alone cannot authorize removing a startup entry.

`JunkManager.CreateDefaultJunkScanners` follows the selected application's
known locations, registrations, startup entries, shortcuts and vendor IDs.
The [evidence map](cleanup.md) describes the lookups, exclusions and work
limits. The desktop deep scan also checks app data folders, registry
names, shell registrations and shortcuts. `FindProgramFilesJunk` is a separate
orphan search. Scanners propose candidates. `RemovalPolicy` checks protected
paths and the current inventory before showing or executing them.

Preselection requires direct ownership evidence, a good score and no conflict.
The review includes uncertain matches even when the scan also finds verified items. Automatic cleanup is
opt-in and can skip review only when every candidate qualifies for an enabled
category. A high score alone never authorizes unattended removal.

`CleanupSelection` groups checked descendants under the outermost checked
action. A conflict identifies both the selected parent and the unchecked row,
including hidden rows. `CleanupReview` rechecks the identity of each selected
path and registration before each action, including covered rows. A verified
whole installation is one folder. Its contents can change independently of
the folder's timestamp, so the confirmation covers the entire current tree.
Manual file selections retain a per-entry review plan.
`RegistryReview` compares a selected value's type and data. For recursive key
removal it compares names, modification times, child counts and value counts
across the entire subtree in stable order. These checks cannot prevent changes
between validation and deletion.

## Uninstall task lifetime

`BulkUninstallConfiguration` captures the requested quiet mode, simulation and
retry policy. Simulation uses no external processes. Dispatch is signalled by
queue changes. A worker sleeps only while it cannot dispatch another entry.
The queue groups installers symmetrically and checks whole path components to
avoid running two uninstallers against overlapping directories.

`UninstallProcessWatch` tracks the launcher and its children, excludes
pre-existing processes and releases duplicate handles between polls.
Processes found only by installation directory are observation-only. The
worker can wake on the launcher's exit when it is the only watched process.
No timer or CPU sample triggers automatic termination.

The desktop's separate preflight uses process paths and Windows Restart
Manager to identify potential file owners. Closing an eligible process
requires explicit selection. The process handle, start time, name, owner,
session and critical status are checked before termination. This action
does not change the uninstall worker's process tracking.

## Notes, identity and persistence

The desktop passes a `CustomNotesManager` for `CustomNotes.xml` to discovery.
`CustomNote` holds an in-memory value. The optional store loads a snapshot at
the start of a scan. Merges record both input identities against the final entry ID. The
desktop keeps these transfers pending through icon loading and commits them
only when accepting the result for publication. Cancellation, failure or
invalidation before publication discards them. Direct discovery callers
commit at the end of discovery and can cancel while waiting for the write
lock. The final file replacement is the commit point.

A registration uses its complete case-normalized registry path for the cache
and note key. An explicit CacheIdOverride still takes precedence. A leaf name
alone cannot identify an owner across hives or registry views. Unscoped XML
records stay in the store without automatic reassignment. When an actual merge
connects a name-and-location fallback to one unique final entry, the XML can
store both IDs on a single note using the optional Alias attribute. Subsequent
edits through either ID update the same record. Conflicting manual notes stay
separate. The UserEdited attribute protects edits and explicit clears. Only
unedited values compete by length. A cleared record keeps its identifiers
and marker. Load omits it. The store normalizes CRLF and CR to LF before
comparing or writing text.

A saved user note takes precedence over a transient factory note for the
same ID. If there is no saved note, the factory value remains visible. Cache enrichment never copies
an old note value. After a saved note is deleted, a factory value hidden by it
may reappear on the next scan. A factory that wants to persist a note must do so
explicitly through the store. `GetCacheId` can return null when there is not
enough information for an ID; such entries cannot have persisted notes until an
ID is available. Passing a null or empty note to `SetNotes` removes it.

An unchanged editor performs no write. An explicit edit checks the selected
values again under the writer lock. A conflict leaves the draft open and
prevents the entire selection from being committed.

Writers using this version coordinate with a persistent `.lock` file, reload the
latest XML under that lock, and replace the file only after successful
serialization. Before applying a queued transfer, both the source and target
must still have the values seen by that transfer; a later edit or deletion wins,
and a dependent transfer cannot copy the old value. Locking does not coordinate
with older versions or other writers that ignore the lock. Comparing values also
cannot detect a change that was later reverted to the exact original value.
The writer holds the temporary file through the rename. A blocked replacement
can retry only while the destination identity and contents still match. A
cancelled size measurement uses the same check before publishing its cache.
The file check and rename cannot exclude a separate uncoordinated writer
in the interval between them.
Malformed existing XML is reported without overwriting it. XML export skips
properties marked `XmlIgnore`.

## Migration notes

- Filter controls and `UninstallerIconGetter` moved from `UninstallTools.Controls`
  to `BulkCrapUninstaller.Controls.Filtering`; the startup manager window lives
  in `BulkCrapUninstaller.Forms`.
- Construct `ApplicationDiscoveryOptions` explicitly and pass error handlers to
  discovery, startup enumeration and junk scanning. The old global scan settings
  and mutable startup factory dictionary were removed.
- Supply the quiet command choice to `InfoAdderManager`, program roots to location
  validation and startup association, and custom roots to directory and orphan
  scanning.
- The desktop owns an `ApplicationInfoCacheSession`; callers can own separate
  sessions or supply their own `IApplicationInfoCache`.
- Construct a `CustomNotesManager` with an explicit file path and pass it via
  `ApplicationDiscoveryOptions.CustomNotes`. Updating `CustomNote` alone no
  longer persists it; call `SetNotes` for explicit user edits.
- Independent discovery sources and leftover scanners are no longer discovered
  merely because their assembly is loaded. Supply custom implementations
  explicitly. `IJunkResult.Source` uses the narrower `IJunkSource` contract.

These changes apply information hiding to independently changeable decisions
([Parnas, 1972](https://ckrybus.com/static/papers/decomposing_systems_into_modules_1972.pdf)).
Cochange can suggest where to investigate but does not prove a defect
([Geipel and Schweitzer, 2012](https://www.sg.ethz.ch/publications/2012/geipel2012the-link-between/06363462.pdf)).
Faster execution is not a direct measurement of energy consumption
([Weber et al., 2023](https://sws.informatik.uni-leipzig.de/wp-content/uploads/2023/01/icse23-Twins_or_False_Friends.pdf)).
