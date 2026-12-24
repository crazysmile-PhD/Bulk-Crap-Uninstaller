# Discovery and cleanup architecture

The desktop application owns its windows, filter editors, icon lists, their
localized resources, and the choice of how to present errors. `UninstallTools`
owns application discovery, entry merging, startup data, uninstallation and
leftover detection. It no longer implements WinForms controls or calls dialog
helpers. Shared icon extraction lives in `KlocTools`.

This is a boundary around presentation, not a cross-platform claim. Discovery
and cleanup still use Windows APIs, registry data, COM, `System.Drawing`, and
shared utilities in `KlocTools`, which itself includes Windows UI components.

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
Progress includes names that disappear between enumeration and reading. MSI
component lookups initialize when an entry first needs them.

Discovery, startup enumeration and leftover scanning receive an error callback.
The desktop supplies a dialog handler and the console writes to standard error.
Failures that were displayed directly by discovery helpers are reported through
that boundary; some best-effort operations still log or skip errors as before.

`ApplicationInfoCacheSession` owns one cache lifetime. The desktop owns its
session and passes a captured `IApplicationInfoCache` to discovery. Disabling or
clearing the session retires old snapshots, preventing a running scan from
recreating a deleted cache. Clearing an enabled session creates a fresh cache
without switching off the user's setting. Cache operations synchronize storage
and lifetime; returned entries remain mutable.

`InfoAdderManager` takes explicit `UninstallAutomationOptions` or a supplied
sequence of adders. `CreateDefaultInfoAdders` builds the built-ins in their
equal-priority order. Steam, Inno Setup and NSIS command generators use the
captured automation choices rather than rereading settings per entry.
`FastSizeGenerator` initializes its shared providers only when an eligible entry
needs a size; it still tries Everything first and falls back to the Windows
filesystem provider.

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
own custom-directory snapshot. The legacy `UninstallToolsGlobalConfig` name now
holds environment paths and safety policies rather than mutable UI settings.
Known folders and leftover-search locations are initialized independently when
needed; obtaining settings or program roots does not enumerate leftover paths.

Startup matching retains name matches, the original path-prefix rules, ties at
the most specific path, and existing associations when no match is found. It
calculates names and deepest matching paths once per assignment instead of
rechecking mutable global roots for every pair.

`JunkManager.CreateDefaultJunkScanners` receives protected program roots and
creates application-specific scanners in order. Its custom-scanner overload
allows callers to supply another sequence. The common directory and software registry
scanners read their trees on the first target and share metadata across the
batch. Calling `Setup` again discards that metadata. Progress reports include
the current path at most once per 100 ms during traversal. Read errors allow
other branches to be previewed and prevent deletion for that review. Registry
hives are matched independently. A shared relative key name alone cannot
transfer confidence between hives. Drive roots and shared program roots cannot
establish direct ownership. A location belonging to another
installed product protects the enclosing key. The normal search stops at three
levels under each Software root. If a candidate covers deeper or excluded
branches, scan those branches on demand for conflicts only. Reuse this
evidence across the batch. Unattributed conflicting
paths keep the key out of the default selection. Subkey evidence never promotes
a vendor parent to a match.

`CleanupOwnership` indexes installed locations, uninstallers, executables and
registrations together with their ancestors. The index protects both a shared
parent and a path within another installation. Nested installations retain
their own subtree and Steam can identify per-game caches. Protected roots
and their ancestors are filtered even for additional helper results.
`ProgramFilesOrphans` has a separate entry point through `FindProgramFilesJunk`.

`CleanupSelection` groups checked descendants under the outermost checked
action. A conflict identifies both the selected parent and the unchecked row,
including hidden rows. `CleanupReview` rechecks filesystem identities and
reviewed registry entries before each action, including covered rows.
`RegistryReview` compares a selected value's type and data. For recursive key
removal it compares names, modification times, child counts and value counts
across the entire subtree in stable order. These checks cannot prevent changes
between validation and deletion.

## Uninstall task lifetime

Each `BulkUninstallConfiguration` supplies `AutomationDaemonOptions`. A task
owns the state of its daemon connection and a failure disables that task's
daemon only. A later task may retry if the setting is still enabled. This
changes the previous process-wide failure flag, which silently disabled the
feature for subsequent tasks. The helper path and availability are captured at
task creation. Simulated tests use a missing helper and never run uninstallers.

`UninstallProcessWatch` tracks the launcher and its children, excludes
pre-existing processes and releases duplicate handles between polls.
Processes found only by installation directory are observation-only. The
worker can wake on the launcher's exit when it is the only watched process.
Missing samples or ambiguous process names cannot establish an idle timeout.

## Notes, identity and persistence

The desktop and console construct a `CustomNotesManager` for the existing
`CustomNotes.xml` location and pass it to discovery. `CustomNote` is an in-memory
value: getting or setting the property does not access a file. The optional store
loads a snapshot at the start of a scan. Merges explicitly record transfers at
the previous note-copy position, after name copying and before subsequent fields
can change an entry's ID. A successful scan commits those transfers in order,
then populates the returned entries from the stored notes. A cancelled or failed
scan does not commit its pending transfers; previously each merge wrote them
immediately.

The file format and existing IDs remain unchanged. If a factory provides a
transient note, a saved user note for the same ID takes precedence; if there is
no saved note, the factory value remains visible. Cache enrichment never copies
an old note value. After a saved note is deleted, a factory value hidden by it
may reappear on the next scan. A factory that wants to persist a note must do so
explicitly through the store. `GetCacheId` can return null when there is not
enough information for an ID; such entries cannot have persisted notes until an
ID is available. Passing a null or empty note to `SetNotes` removes it.

Writers using this version coordinate with a persistent `.lock` file, reload the
latest XML under that lock, and replace the file only after successful
serialization. Before applying a queued transfer, both the source and target
must still have the values seen by that transfer; a later edit or deletion wins,
and a dependent transfer cannot copy the old value. Locking does not coordinate
with older versions or other writers that ignore the lock. Comparing values also
cannot detect a change that was later reverted to the exact original value.
Malformed existing XML is reported rather than overwritten. XML export skips
properties marked `XmlIgnore`.

## Migration notes

- Filter controls and `UninstallerIconGetter` moved from `UninstallTools.Controls`
  to `BulkCrapUninstaller.Controls.Filtering`; the startup manager window lives
  in `BulkCrapUninstaller.Forms`.
- Construct `ApplicationDiscoveryOptions` explicitly and pass error handlers to
  discovery, startup enumeration and junk scanning. The old global scan settings,
  mutable startup factory dictionary and global daemon flag were removed.
- Supply automation options to `InfoAdderManager`, program roots to location
  validation and startup association, and custom roots to directory and orphan
  scanning. `BulkUninstallConfiguration` now also needs daemon options.
- The desktop owns an `ApplicationInfoCacheSession`; callers can own separate
  sessions or supply their own `IApplicationInfoCache`.
- Construct a `CustomNotesManager` with an explicit file path and pass it via
  `ApplicationDiscoveryOptions.CustomNotes`. Updating `CustomNote` alone no
  longer persists it; call `SetNotes` for explicit user edits.
- `NotSendableException` moved from the dialog helper to `Klocman.Tools`, keeping
  the error-reporting marker independent of the presentation layer.
- Independent discovery sources and leftover scanners are no longer discovered
  merely because their assembly is loaded. Supply custom implementations
  explicitly. `IJunkResult.Source` uses the narrower `IJunkSource` contract.

These changes apply information hiding to independently changeable decisions
([Parnas, 1972](https://ckrybus.com/static/papers/decomposing_systems_into_modules_1972.pdf)).
Cochange can suggest where to investigate but does not prove a defect
([Geipel and Schweitzer, 2012](https://www.sg.ethz.ch/publications/2012/geipel2012the-link-between/06363462.pdf)).
Faster execution is not a direct measurement of energy consumption
([Weber et al., 2023](https://sws.informatik.uni-leipzig.de/wp-content/uploads/2023/01/icse23-Twins_or_False_Friends.pdf)).
