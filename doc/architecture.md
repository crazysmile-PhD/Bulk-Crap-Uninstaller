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
the uninstaller fields that must travel with `UninstallerKind`. The merger
reuses trimmed names only for one operation and refreshes them after a name
change. It retains the existing scoring, first-match tie order and delayed
addition of unmatched entries.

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
allows callers to supply another sequence. Each `CommonDriveJunkScanner` owns
its search directories; another scan cannot overwrite them. `ProgramFilesOrphans`
remains separate through `FindProgramFilesJunk`, which receives custom program
directories explicitly. A leftover's `IJunkSource` identifies its category;
only an `IJunkCreator` also needs to scan applications.

## Uninstall task lifetime

Each `BulkUninstallConfiguration` supplies `AutomationDaemonOptions`. A task
owns the state of its daemon connection and a failure disables that task's
daemon only. A later task may retry if the setting is still enabled. This
changes the previous process-wide failure flag, which silently disabled the
feature for subsequent tasks. The helper path and availability are captured at
task creation. Simulated tests use a missing helper and never run uninstallers.

## Remaining note-store coupling

`ApplicationUninstallerEntry.CustomNote` still accesses the process-wide
`CustomNotesManager`. In particular, merging two entries can copy a note from
one cache ID to another and save the notes file. Reads and writes are synchronized,
but that persistence is still an implicit effect of merging. Replacing it needs a
data migration that preserves existing note IDs and merge behavior; this change
does not remove or rewrite that data. XML export skips properties marked
`XmlIgnore` so it no longer sanitizes and writes back the ignored note field.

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
