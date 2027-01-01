# Reviewing interactions that can remove software

A user should be able to answer three questions before starting an operation. Which installations are selected? What is about to happen to them? What can be cancelled or restored?

## Research and scope

* [MacKenzie, 1992, Fitts’ law as a research and design tool in human-computer interaction](https://www.yorku.ca/mack/hci1992.html) describes the relationship between pointing distance, target width and movement time. The check mark does not define the edge of the hit area. The row gives the pointer a larger target.
* [Microsoft, Guidelines for targeting](https://learn.microsoft.com/en-us/windows/apps/design/input/guidelines-for-targeting) gives an example of 40 × 40 pixels at 135 PPI and 100% scaling for touch. BCU uses 40 logical pixels as the minimum height for application rows and a 40-unit check area, then scales with the monitor. This is a design choice. Physical sizes depend on the display.
* [Shneiderman, 1983, Direct manipulation](https://www.cs.umd.edu/~ben/papers/Shneiderman1983Direct.pdf) describes visible objects, immediate feedback and reversible steps. Checking an application changes its highlight, the count, the estimated size and the enabled commands. Changing a check is reversible. Launching a third-party uninstaller can be irreversible.
* [Shneiderman, 1996, The eyes have it](https://www.cs.umd.edu/~ben/papers/Shneiderman1996eyes.pdf) describes starting with an overview, filtering and requesting details. Search is always visible. Secondary fields, the filter sidebar, grouping, the legend and the treemap remain available on demand.
* [Bravo-Lillo et al., SOUPS 2014, Harder to Ignore?](https://www.usenix.org/conference/soups2014/proceedings/presentation/bravo-lillo) found that repeated dialogs can make meaningful changes harder to notice. [Windows confirmation guidance](https://learn.microsoft.com/en-us/windows/win32/uxguide/mess-confirm) recommends concrete consequences and avoiding routine confirmations. A pending operation must still be reviewed even when routine startup and progress popups are removed.

These sources motivate design decisions. They do not measure BCU. Automated tests and synthetic benchmarks cannot establish how users perform in a usability study.

## Reviewing an uninstall

The first screen lists every chosen installation and the requested action. Use Space to include or exclude an item, Shift+Space for quiet mode and Alt+Up or Alt+Down to reorder. An unavailable action stays disabled. The count and estimated size reflect the active choices. Cancel has initial focus.

Open related applications or settings only when needed. Both tabs return to review before any uninstaller can run. Suggestions begin unchecked. Returning to review preserves ordering and exclusions. An empty selection disables the start command. Simulation skips restore, external commands, automation and cleanup. Cancelling a requested restore point stops the operation. The batch retains the external commands confirmed in the wizard. Editing a command skips that phase for this batch. Disabling external commands or enabling simulation cancels all remaining lines, even if re-enabled later. New commands take effect on the next confirmed batch.

## Reviewing leftovers

After a deep scan, present the full list for review by default. Preselect strong matches with direct ownership evidence. Keep uncertain results visible and unchecked, even when their score is high. Skipping review requires every result to qualify for an automatic cleanup option the user has enabled. If any item needs a decision, show all results together before removing anything.

A folder stands for its entire contents. The title shows the checked count. Click a checkbox or press Space to change a selection. Cancel has initial focus. Empty selections cannot be removed.

Before starting, offer the user a chance to close running programs. If a program is unresponsive, the user can pick eligible processes by name and PID. The force-close dialog starts with Cancel focused and no processes checked. Continuing without closing anything remains available. No force-close action runs in a simulation.

The separate manual search keeps its confidence filters. A hidden or unchecked descendant blocks removal of the enclosing folder. The conflict message identifies both paths. Windows screenshots use disposable examples and verify rendering. Only a usability study can establish how people perform the task.

## Where to make a change

* Set available fields and first-run visibility in the desktop configurator and `MainWindow.Commands.cs`. The saved layout takes precedence. Add translations in the matching resources.
* Define accessors on `ModelColumn<T>`. Sorting uses the underlying value, independent of the formatted text. The list never resolves a member name by reflection.
* Keep filtering, identity, ordering and check lifetime in `RowProjection<T>`. A filter removes hidden checks. Clearing the filter cannot restore those checks. A new inventory cannot inherit checks by name, hash or row number.
* Keep pointer and keyboard behavior in `CellInteraction.cs`. Leave safety and ownership decisions to the cleanup policy. A checkbox is a request to review a candidate, never proof of ownership.
* Keep state migration in `ColumnLayout.cs`. Validate the whole input before changing a column. Reject external entities, malformed counts, invalid positions and excessive input.

## Manual regression pass

Use an isolated Windows account with disposable fixtures. Stop at the confirmation screen for any real installation.

1. At 100%, 150% and 200% display scaling, check the first and last visible rows by clicking the edge of each check area. Check the same entries using the keyboard. Double-clicking a check must not activate a row command.
2. Select two entries, search for one, then clear the query. The total must drop to one and stay there. Change the sort order, group and ungroup, then refresh. A fresh inventory starts with zero checked entries.
3. Use two same-named installations. Verify their details, selected size and uninstall preview independently. Open a link, the ratings menu and a row context menu without activating an unrelated command.
4. Reorder the uninstall queue, change quiet mode, then cancel. Ensure no process is launched. Verify that a failed or unconfirmed operation never advances automatically to deletion.
5. Uncheck a file inside a removable folder and confirm that its ancestors are retained. Change a selected registry value after preview. Execution must refuse the changed target.
6. Open the GitHub report from Help. Verify the draft and selected archive. Do not submit a test issue. Confirm that a failed browser launch still leaves an accessible archive.
