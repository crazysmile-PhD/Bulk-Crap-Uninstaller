# Discovery and cleanup architecture

The desktop application owns its windows, including the startup manager and its
localized resources. `UninstallTools` owns application discovery, entry merging,
startup data and leftover detection. It no longer needs `ObjectListView`; the
desktop application uses that UI library directly. Shared icon extraction lives
in `KlocTools`.

## Discovery and enrichment

`ApplicationUninstallerFactory` coordinates registry and drive discovery with
independent sources. Each scan receives `ApplicationDiscoveryOptions`, a
snapshot of which sources to enable. The GUI and console explicitly capture
the current settings before starting the scan. `CreateDefaultIndependentFactories`
maps those options to the built-in sources and their merge order. A caller can
pass an explicit sequence to the `GetUninstallerEntries` overload, for example
by appending a custom source to the default sequence. Every supplied source is
run, and the sequence is enumerated on the discovery worker thread. Discovery
sources receive a non-null progress callback; their reports are nested beneath
the current source, and cancellation propagates to the scan coordinator.

The scan's cache is also supplied through `ApplicationDiscoveryOptions` as an
`IApplicationInfoCache`; a caller that constructs options directly chooses a
cache explicitly, or leaves it null to disable caching for that scan. Capturing
global settings supplies the currently configured cache. Disabling that built-in
cache retires it, so an in-progress scan holding an older reference cannot write
it back after deletion. Cache operations synchronize their storage and lifetime;
the returned mutable entries and all other settings are not made thread-safe by
this boundary.

Directory discovery also receives the custom-directory and removable-drive
settings captured for that scan. Removable drives are considered only while
custom program-directory detection is enabled. `DirectoryFactory` callers
provide both choices in its constructor; changes to global settings during a
scan do not change those choices.

`InfoAdderManager` runs its configured `IMissingInfoAdder` instances in priority
order and retries unmet requirements when another adder produces information.
The default constructor uses the explicitly registered built-ins; its other
constructor accepts an explicit sequence. Use `CreateDefaultInfoAdders` to
extend the built-ins. Equal-priority built-ins retain their previous order.
`FastSizeGenerator` initializes its shared size providers only when an eligible
entry actually needs a size. It still tries Everything first and falls back to
the Windows filesystem provider if Everything is unavailable.

`ApplicationEntryMerger` combines matching entries independently of the scan
orchestrator or the enrichment manager. `ApplicationEntryPropertyMetadata`
lists the properties used by both operations, their copy order, and the
uninstaller fields that must travel with `UninstallerKind`. When adding a
property, decide explicitly whether it participates and whether it belongs to
the uninstaller group; setters can update other properties.
The merger reuses trimmed names only for one merge operation, checking for name
changes after every earlier merge. It retains the existing score, first-match
tie order, and delayed addition of unmatched entries.

## Leftover scanning

`JunkManager.CreateDefaultJunkScanners` lists the application-specific
scanners in order. The `FindJunk` overload can instead receive a caller-supplied
sequence. `ProgramFilesOrphans` remains a separate operation through
`FindProgramFilesJunk`: it does not return application-specific results and is
not initialized in that scan. A leftover's `IJunkSource` supplies its display
category; only an `IJunkCreator` additionally needs to scan applications. The
orphan scanner can therefore report its results without implementing a no-op
application scanner.

## Extension and migration

Independent discovery sources and leftover scanners are no longer found merely
because their assembly happens to be loaded. Existing integrations that relied
on that behavior must supply their `IIndependantUninstallerFactory` or
`IJunkCreator` objects explicitly, using the overloads above. Discovery now
requires `ApplicationDiscoveryOptions`; `IsEnabled` was removed from the
independent-source interface, so callers choose which sources to supply. The startup
manager window moved from `UninstallTools.Dialogs` to
`BulkCrapUninstaller.Forms` in the desktop assembly; integrations referring
to the old window type must update their reference. `IJunkResult.Source` and
the built-in result constructors now accept the narrower `IJunkSource`
contract; implementations of `IJunkResult` need to update the property type.

`UninstallerRatingManager` takes a factory for its HTTP client. The desktop
application supplies the home-server client; tests supply an in-memory handler,
so rating behavior can be verified without depending on an external server.

These boundaries follow the principle of hiding independently changeable design
decisions, rather than adding modules for their own sake ([Parnas, 1972](https://ckrybus.com/static/papers/decomposing_systems_into_modules_1972.pdf)).
Dependency and cochange counts can suggest where to investigate, but neither
alone proves a defect ([Geipel and Schweitzer, 2012](https://www.sg.ethz.ch/publications/2012/geipel2012the-link-between/06363462.pdf)).
Faster execution is also not a direct measurement of energy consumption
([Weber et al., 2023](https://sws.informatik.uni-leipzig.de/wp-content/uploads/2023/01/icse23-Twins_or_False_Friends.pdf)).

This boundary cleanup does not remove every coupling.
In particular, `UninstallToolsGlobalConfig` still holds mutable process-wide
scan settings and paths, and `UninstallTools` still contains other Windows
dialogs and controls. Separating those requires further changes and validation.
