# How BCU identifies leftovers

Choose the application once. Its registered uninstaller handles the installed
components. After a confirmed uninstall, BCU refreshes the inventory, then
offers directly related leftovers together. Clear any item you want to keep.
Cancelling the cleanup leaves the remaining items in place.

## What connects an item to an application?

| Evidence | How BCU uses it | Limits |
| --- | --- | --- |
| [Windows uninstall registration](https://learn.microsoft.com/windows/win32/msi/uninstall-registry-key) | Read the selected product's registration under `Software\Microsoft\Windows\CurrentVersion\Uninstall` in `HKCU` and `HKLM`, including 32-bit registrations. Check the publisher's command, product and location again before launch. | Missing, changed or unreadable registrations cannot stand in for a verified removal. |
| Windows Installer product code | Pass the exact code to [Windows Installer](https://learn.microsoft.com/windows-server/administration/windows-commands/msiexec) for removal. Query its state after exit. | Windows handles component sharing and rollback. BCU does not unpack the MSI or inspect every executable. |
| [Installer shortcut](https://learn.microsoft.com/windows/win32/api/msi/nf-msi-msigetshortcuttargetw) | Before launch, check the product code of an advertised link. After removal, require the same file ID, metadata and content digest. The registration can disappear before Windows can decode a link again. | Ordinary links require a direct executable target under the exclusive installation. Unrelated launchers and links with extra arguments are excluded. |
| Store and package records | The Store helper, Scoop, Chocolatey and game clients use their own identifiers and removal commands. | A successful handoff to a client alone does not confirm that the application was removed. |
| Installation directory | Compare the recorded folder with the current application's location and all remaining owners. Check protected locations, file identity and Windows Installer folder registrations. | A guessed folder, a shared root, a junction in the path or a matching name alone cannot establish ownership. |
| Settings and startup entries | Probe exact software keys, registered clients and existing startup references. Confirm the referenced path belongs to the selected installation. Recheck the specific value or object before acting. | A sibling program from the same vendor can keep its settings. Indirect or ambiguous references stay out of normal cleanup. |

The product name, publisher and folder name are lookup hints. The normal
path tries specific key and shortcut names in known locations. A renamed
shortcut or data in an unrelated directory can be missed. The optional
advanced search covers more locations and can show uncertain matches.

## Optional registry review after uninstall

In the uninstall wizard, open **Settings** and enable **Advanced registry review
after uninstall**. This desktop preference is off by default. It takes effect
when you agree to look for leftovers after removing a registered application.
The console and the separate manual search keep their existing behavior.

For example, after removing Northwind's ExampleEditor, BCU can show
`HKCU\Software\ExampleEditor` or `HKCU\Software\Northwind\ExampleEd` even
if neither key records an install path. Under the user and machine software
roots, including their 32-bit views, BCU probes exact product names. Only
inside a known publisher branch does it list immediate children and consider
product prefixes of at least five characters. It reads each publisher's list
once per batch. This option never starts a drive or registry-wide search.

A name match cannot establish ownership. Keys with subkeys, recognized
location fields or conflicting product names stay out of these suggestions.
**Name match only** rows start unchecked. Double-click the path to inspect a
key. Check it only if you want to remove the key and its values. Before
removing it BCU checks the original registration is still gone and the key
is unchanged. A name-only removal cannot delete child keys.

## One folder per confirmed installation

If the registration is gone, the installation path is confirmed and exclusive,
and any applicable MSI removal is verified, the review shows one folder.
BCU checks the folder identity again, rejects re-registration and asks Windows
to recycle it as one item. It does not count executables, inspect their headers
or open descendants for that decision. Windows or a vendor uninstaller may
still do work proportional to the amount of data.

**The whole folder includes settings, saves, user-created files and changes
made inside it while the review is open.** Clear the folder to keep them.
Windows may display additional prompts. A registry backup covers registry
data only. A manual selection of individual files uses a separate, bounded
review and verifies each selected file.

### Why check an advertised shortcut before uninstalling?

On the disposable Windows Installer fixture, Windows returned error 1627
(`ERROR_FUNCTION_FAILED`) for an unchanged shortcut copy after the product
was removed. BCU accepts only a successful product lookup before uninstall.
After removal it rechecks the file identity and contents and the missing
product. A changed shortcut stays in place.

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
