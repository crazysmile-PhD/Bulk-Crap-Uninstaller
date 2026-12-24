/*
 * ObjectListView - A listview to show various aspects of a collection of objects
 *
 * Author: Phillip Piper
 * Date: 9/10/2006 11:15 AM
 *
 * Change log
 * v2.9.1
 * 2015-12-30  JPP  - Added CellRendererGetter to allow each cell to have a different renderer.
 *                  - Obsolete properties are no longer code-gen'ed.
 *
 * v2.9.0
 * 2015-08-22  JPP  - Allow selected row back/fore colours to be specified for each row
 *                  - Renamed properties related to selection colours:
 *                       - HighlightBackgroundColor -> SelectedBackColor
 *                       - HighlightForegroundColor -> SelectedForeColor
 *                       - UnfocusedHighlightBackgroundColor -> UnfocusedSelectedBackColor
 *                       - UnfocusedHighlightForegroundColor -> UnfocusedSelectedForeColor
 *                  - UseCustomSelectionColors is no longer used
 * 2015-08-03  JPP  - Added ObjectListView.CellEditFinished event
 *                  - Added EditorRegistry.Unregister()
 * 2015-07-08  JPP  - All ObjectListViews are now OwnerDrawn by default. This allows all the great features
 *                    of ObjectListView to work correctly at the slight cost of more processing at render time.
 *                    It also avoids the annoying "hot item background ignored in column 0" behaviour that native
 *                    ListView has. Programmers can still turn it back off if they wish.
 * 2015-06-27  JPP  - Yet another attempt to disable ListView's "shift click toggles checkboxes" behaviour.
 *                    The last strategy (fake right click) worked, but had nasty side effects. This one works
 *                    by intercepting a HITTEST message so that it fails. It no longer creates fake right mouse events.
 *                  - Trigger SelectionChanged when filter is changed
 * 2015-06-23  JPP  - [BIG] Added support for Buttons
 * 2015-06-22  JPP  - Added OLVColumn.SearchValueGetter to allow the text used when text filtering to be customised
 *                  - The default DefaultRenderer is now a HighlightTextRenderer, since that seems more generally useful
 * 2015-06-17  JPP  - Added FocusedObject property
 *                  - Hot item is now always applied to the row even if FullRowSelect is false
 * 2015-06-11  JPP  - Added DefaultHotItemStyle property
 * 2015-06-07  JPP  - Added HeaderMinimumHeight property
 *                  - Added ObjectListView.CellEditUsesWholeCell and OLVColumn.CellEditUsesWholeCell properties.
 * 2015-05-15  JPP  - Allow ImageGetter to return an Image (which I can't believe didn't work from the beginning!)
 * 2015-04-27  JPP  - Fix bug where setting View to LargeIcon in the designer was not persisted
 * 2015-04-07  JPP  - Ensure changes to row.Font in FormatRow are not wiped out by FormatCell (SF #141)
 * 
 * v2.8.1
 * 2014-10-15  JPP  - Added CellEditActivateMode.SingleClickAlways mode
 *                  - Fire Filter event event if ModelFilter and ListFilter are null (SF #126)
 *                  - Fixed issue where single-click editing didn't work (SF #128)
 * v2.8.0
 * 2014-10-11  JPP  - Fixed some XP-only flicker issues
 * 2014-09-26  JPP  - Fixed intricate bug involving checkboxes on non-owner-drawn virtual lists.
 *                  - Fixed long standing (but previously unreported) error on non-details virtual lists where
 *                    users could not click on checkboxes.
 * 2014-09-07  JPP  - (Major) Added ability to have checkboxes in headers
 *                  - CellOver events are raised when the mouse moves over the header. Set TriggerCellOverEventsWhenOverHeader
 *                    to false to disable this behaviour.
 *                  - Freeze/Unfreeze now use BeginUpdate/EndUpdate to disable Window level drawing
 *                  - Changed default value of ObjectListView.HeaderUsesThemes from true to false. Too many people were
 *                    being confused, trying to make something interesting appear in the header and nothing showing up
 * 2014-08-04  JPP  - Final attempt to fix the multiple hyperlink events being raised. This involves turning
 *                    a NM_CLICK notification into a NM_RCLICK.
 * 2014-05-21  JPP  - (Major) Added ability to disable rows. DisabledObjects, DisableObjects(), DisabledItemStyle.
 * 2014-04-25  JPP  - Fixed issue where virtual lists containing a single row didn't update hyperlinks on MouseOver
 *                  - Added sanity check before BuildGroups()
 * 2014-03-22  JPP  - Fixed some subtle bugs resulting from misuse of TryGetValue()
 * 2014-03-09  JPP  - Added CollapsedGroups property
 *                  - Several minor Resharper complaints quiesced.
 * v2.7
 * 2014-02-14  JPP  - Fixed issue with ShowHeaderInAllViews (another one!) where setting it to false caused the list to lose
 *                    its other extended styles, leading to nasty flickering and worse.
 * 2014-02-06  JPP  - Fix issue on virtual lists where the filter was not correctly reapplied after columns were added or removed.
 *                  - Made disposing of cell editors optional (defaults to true). This allows controls to be cached and reused.
 *                  - Bracketed column resizing with BeginUpdate/EndUpdate to smooth redraws (thanks to Davide)
 * 2014-02-01  JPP  - Added static property ObjectListView.GroupTitleDefault to allow the default group title to be localised.
 * 2013-09-24  JPP  - Fixed issue in RefreshObjects() when model objects overrode the Equals()/GetHashCode() methods.
 *                  - Made sure get state checker were used when they should have been
 * 2013-04-21  JPP  - Clicking on a non-groupable column header when showing groups will now sort
 *                    the group contents by that column.
 * v2.6
 * 2012-08-16  JPP  - Added ObjectListView.EditModel() -- a convenience method to start an edit operation on a model
 * 2012-08-10  JPP  - Don't trigger selection changed events during sorting/grouping or add/removing columns
 * 2012-08-06  JPP  - Don't start a cell edit operation when the user clicks on the background of a checkbox cell.
 *                  - Honor values from the BeforeSorting event when calling a CustomSorter
 * 2012-08-02  JPP  - Added CellVerticalAlignment and CellPadding properties.
 * 2012-07-04  JPP  - Fixed issue with cell editing where the cell editing didn't finish until the first idle event.
 *                    This meant that if you clicked and held on the scroll thumb to finish a cell edit, the editor
 *                    wouldn't be removed until the mouse was released.
 * 2012-07-03  JPP  - Fixed issue with SingleClick cell edit mode where the cell editing would not begin until the
 *                    mouse moved after the click.
 * 2012-06-25  JPP  - Fixed bug where removing a column from a LargeIcon or SmallIcon view would crash the control. 
 * 2012-06-15  JPP  - Added Reset() method, which definitively removes all rows *and* columns from an ObjectListView.
 * 2012-06-11  JPP  - Added FilteredObjects property which returns the collection of objects that survives any installed filters.
 * 2012-06-04  JPP  - [Big] Added UseNotifyPropertyChanged to allow OLV to listen for INotifyPropertyChanged events on models.
 * 2012-05-30  JPP  - Added static property ObjectListView.IgnoreMissingAspects. If this is set to true, all 
 *                    ObjectListViews will silently ignore missing aspect errors. Read the remarks to see why this would be useful.
 * 2012-05-23  JPP  - Setting UseFilterIndicator to true now sets HeaderUsesTheme to false. 
 *                    Also, changed default value of UseFilterIndicator to false. Previously, HeaderUsesTheme and UseFilterIndicator
 *                    defaulted to true, which was pointless since when the HeaderUsesTheme is true, UseFilterIndicator does nothing.  
 * v2.5.1
 * 2012-05-06  JPP  - Fix bug where collapsing the first group would cause decorations to stop being drawn (SR #3502608)
 * 2012-04-23  JPP  - Trigger GroupExpandingCollapsing event to allow the expand/collapse to be cancelled
 *                  - Fixed SetGroupSpacing() so it corrects updates the space between all groups.
 *                  - ResizeLastGroup() now does nothing since it was broken and I can't remember what it was
 *                    even supposed to do :)
 * 2012-04-18  JPP  - Upgraded hit testing to include hits on groups. 
 *                  - HotItemChanged is now correctly recalculated on each mouse move. Includes "hot" group information.
 * 2012-04-14  JPP  - Added GroupStateChanged event. Useful for knowing when a group is collapsed/expanded.
 *                  - Added AdditionalFilter property. This filter is combined with the Excel-like filtering that
 *                    the end user might enact at runtime.
 * 2012-04-10  JPP  - Added PersistentCheckBoxes property to allow primary checkboxes to remember their values
 *                    across list rebuilds.
 * 2012-04-05  JPP  - Reverted some code to .NET 2.0 standard.
 *                  - Tweaked some code
 * 2012-02-05  JPP  - Fixed bug when selecting a separator on a drop down menu
 * 2011-06-24  JPP  - Added CanUseApplicationIdle property to cover cases where Application.Idle events
 *                    are not triggered. For example, when used within VS (and probably Office) extensions
 *                    Application.Idle is never triggered. Set CanUseApplicationIdle to false to handle 
 *                    these cases.
 *                  - Handle cases where a second tool tip is installed onto the ObjectListView.
 *                  - Correctly recolour rows after an Insert or Move
 *                  - Removed m.LParam cast which could cause overflow issues on Win7/64 bit.
 * v2.5.0
 * 2011-05-31  JPP  - SelectObject() and SelectObjects() no longer deselect all other rows.
                      Set the SelectedObject or SelectedObjects property to do that.
 *                  - Added CheckedObjectsEnumerable
 *                  - Made setting CheckedObjects more efficient on large collections
 *                  - Deprecated GetSelectedObject() and GetSelectedObjects()
 * 2011-04-25  JPP  - Added SubItemChecking event
 *                  - Fixed bug in handling of NewValue on CellEditFinishing event
 * 2011-04-12  JPP  - Added UseFilterIndicator 
 *                  - Added some more localizable messages
 * 2011-04-10  JPP  - FormatCellEventArgs now has a CellValue property, which is the model value displayed
 *                    by the cell. For example, for the Birthday column, the CellValue might be 
 *                    DateTime(1980, 12, 31), whereas the cell's text might be 'Dec 31, 1980'.
 * 2011-04-04  JPP  - Tweaked UseTranslucentSelection and UseTranslucentHotItem to look (a little) more
 *                    like Vista/Win7.
 *                  - Alternate colours are now only applied in Details view (as they always should have been)
 *                  - Alternate colours are now correctly recalculated after removing objects
 * 2011-03-29  JPP  - Added SelectColumnsOnRightClickBehaviour to allow the selecting of columns mechanism 
 *                    to be changed. Can now be InlineMenu (the default), SubMenu, or ModelDialog.
 *                  - ColumnSelectionForm was moved from the demo into the ObjectListView project itself.
 *                  - Ctrl-C copying is now able to use the DragSource to create the data transfer object.
 * 2011-03-19  JPP  - All model object comparisons now use Equals rather than == (thanks to vulkanino)
 *                  - [Small Break] GetNextItem() and GetPreviousItem() now accept and return OLVListView
 *                    rather than ListViewItems.
 * 2011-03-07  JPP  - [Big] Added Excel-style filtering. Right click on a header to show a Filtering menu.
 *                  - Added CellEditKeyEngine to allow key handling when cell editing to be completely customised.
 *                    Add CellEditTabChangesRows and CellEditEnterChangesRows to show some of these abilities.
 * 2011-03-06  JPP  - Added OLVColumn.AutoCompleteEditorMode in preference to AutoCompleteEditor 
 *                    (which is now just a wrapper). Thanks to Clive Haskins 
 *                  - Added lots of docs to new classes
 * 2011-02-25  JPP  - Preserve word wrap settings on TreeListView
 *                  - Resize last group to keep it on screen (thanks to ?)
 * 2010-11-16  JPP  - Fixed (once and for all) DisplayIndex problem with Generator
 *                  - Changed the serializer used in SaveState()/RestoreState() so that it resolves on
 *                    class name alone.
 *                  - Fixed bug in GroupWithItemCountSingularFormatOrDefault
 *                  - Fixed strange flickering in grouped, owner drawn OLV's using RefreshObject()
 * v2.4.1
 * 2010-08-25  JPP  - Fixed bug where setting OLVColumn.CheckBoxes to false gave it a renderer
 *                    specialized for checkboxes. Oddly, this made Generator created owner drawn
 *                    lists appear to be completely empty.
 *                  - In IDE, all ObjectListView properties are now in a single "ObjectListView" category,
 *                    rather than splitting them between "Appearance" and "Behavior" categories.
 *                  - Added GroupingParameters.GroupComparer to allow groups to be sorted in a customizable fashion.
 *                  - Sorting of items within a group can be disabled by setting 
 *                    GroupingParameters.PrimarySortOrder to None.
 * 2010-08-24  JPP  - Added OLVColumn.IsHeaderVertical to make a column draw its header vertical.
 *                  - Added OLVColumn.HeaderTextAlign to control the alignment of a column's header text.
 *                  - Added HeaderMaximumHeight to limit how tall the header section can become
 * 2010-08-18  JPP  - Fixed long standing bug where having 0 columns caused a InvalidCast exception.
 *                  - Added IncludeAllColumnsInDataObject property
 *                  - Improved BuildList(bool) so that it preserves scroll position even when
 *                    the listview is grouped.
 * 2010-08-08  JPP  - Added OLVColumn.HeaderImageKey to allow column headers to have an image.
 *                  - CellEdit validation and finish events now have NewValue property.
 * 2010-08-03  JPP  - Subitem checkboxes improvements: obey IsEditable, can be hot, can be disabled.
 *                  - No more flickering of selection when tabbing between cells
 *                  - Added EditingCellBorderDecoration to make it clearer which cell is being edited.
 * 2010-08-01  JPP  - Added ObjectListView.SmoothingMode to control the smoothing of all graphics
 *                    operations
 *                  - Columns now cache their group item format strings so that they still work as 
 *                    grouping columns after they have been removed from the listview. This cached
 *                    value is only used when the column is not part of the listview.
 * 2010-07-25  JPP  - Correctly trigger a Click event when the mouse is clicked.
 * 2010-07-16  JPP  - Invalidate the control before and after cell editing to make sure it looks right
 * 2010-06-23  JPP  - Right mouse clicks on checkboxes no longer confuse them
 * 2010-06-21  JPP  - Avoid bug in underlying ListView control where virtual lists in SmallIcon view
 *                    generate GETTOOLINFO msgs with invalid item indices.
 *                  - Fixed bug where FastObjectListView would throw an exception when showing hyperlinks
 *                    in any view except Details.
 * 2010-06-15  JPP  - Fixed bug in ChangeToFilteredColumns() that resulted in column display order
 *                    being lost when a column was hidden.
 *                  - Renamed IsVista property to IsVistaOrLater which more accurately describes its function.
 * v2.4
 * 2010-04-14  JPP  - Prevent object disposed errors when mouse event handlers cause the
 *                    ObjectListView to be destroyed (e.g. closing a form during a 
 *                    double click event).
 *                  - Avoid checkbox munging bug in standard ListView when shift clicking on non-primary
 *                    columns when FullRowSelect is true.
 * 2010-04-12  JPP  - Fixed bug in group sorting (thanks Mike).
 * 2010-04-07  JPP  - Prevent hyperlink processing from triggering spurious MouseUp events.
 *                    This showed itself by launching the same url multiple times.
 * 2010-04-06  JPP  - Space filling columns correctly resize upon initial display
 *                  - ShowHeaderInAllViews is better but still not working reliably.
 *                    See comments on property for more details.
 * 2010-03-23  JPP  - Added ObjectListView.HeaderFormatStyle and OLVColumn.HeaderFormatStyle.
 *                    This makes HeaderFont and HeaderForeColor properties unnecessary -- 
 *                    they will be marked obsolete in the next version and removed after that.
 * 2010-03-16  JPP  - Changed object checking so that objects can be pre-checked before they
 *                    are added to the list. Normal ObjectListViews managed "checkedness" in
 *                    the ListViewItem, so this won't work for them, unless check state getters
 *                    and putters have been installed. It will work on on virtual lists (thus fast lists and
 *                    tree views) since they manage their own check state.
 * 2010-03-06  JPP  - Hide "Items" and "Groups" from the IDE properties grid since they shouldn't be set like that.
 *                    They can still be accessed through "Custom Commands" and there's nothing we can do
 *                    about that.
 * 2010-03-05  JPP  - Added filtering
 * 2010-01-18  JPP  - Overlays can be turned off. They also only work on 32-bit displays
 * v2.3
 * 2009-10-30  JPP  - Plugged possible resource leak by using using() with CreateGraphics()
 * 2009-10-28  JPP  - Fix bug when right clicking in the empty area of the header
 * 2009-10-20  JPP  - Redraw the control after setting EmptyListMsg property
 * v2.3
 * 2009-09-30  JPP  - Added Dispose() method to properly release resources
 * 2009-09-16  JPP  - Added OwnerDrawnHeader, which you can set to true if you want to owner draw
 *                    the header yourself.
 * 2009-09-15  JPP  - Added UseExplorerTheme, which allow complete visual compliance with Vista explorer.
 *                    But see property documentation for its many limitations.
 *                  - Added ShowHeaderInAllViews. To make this work, Columns are no longer
 *                    changed when switching to/from Tile view.
 * 2009-09-11  JPP  - Added OLVColumn.AutoCompleteEditor to allow the autocomplete of cell editors
 *                    to be disabled.
 * 2009-09-01  JPP  - Added ObjectListView.TextRenderingHint property which controls the
 *                    text rendering hint of all drawn text.
 * 2009-08-28  JPP  - [BIG] Added group formatting to supercharge what is possible with groups
 *                  - [BIG] Virtual groups now work
 *                  - Extended MakeGroupies() to handle more aspects of group creation
 * 2009-08-19  JPP  - Added ability to show basic column commands when header is right clicked
 *                  - Added SelectedRowDecoration, UseTranslucentSelection and UseTranslucentHotItem.
 *                  - Added PrimarySortColumn and PrimarySortOrder
 * 2009-08-15  JPP  - Correct problems with standard hit test and subitems
 * 2009-08-14  JPP  - [BIG] Support Decorations
 *                  - [BIG] Added header formatting capabilities: font, color, word wrap
 *                  - Gave ObjectListView its own designer to hide unwanted properties
 *                  - Separated design time stuff into separate file
 *                  - Added FormatRow and FormatCell events
 * 2009-08-09  JPP  - Get around bug in HitTest when not FullRowSelect
 *                  - Added OLVListItem.GetSubItemBounds() method which works correctly
 *                    for all columns including column 0
 * 2009-08-07  JPP  - Added Hot* properties that track where the mouse is
 *                  - Added HotItemChanged event
 *                  - Overrode TextAlign on columns so that column 0 can have something other
 *                    than just left alignment. This is only honored when owner drawn.
 * v2.2.1
 * 2009-08-03  JPP  - Subitem edit rectangles always allowed for an image in the cell, even if there was none.
 *                    Now they only allow for an image when there actually is one.
 *                  - Added Bounds property to OLVListItem which handles items being part of collapsed groups.
 * 2009-07-29  JPP  - Added GetSubItem() methods to ObjectListView and OLVListItem
 * 2009-07-26  JPP  - Avoided bug in .NET framework involving column 0 of owner drawn listviews not being
 *                    redrawn when the listview was scrolled horizontally (this was a LOT of work to track
 *                    down and fix!)
 *                  - The cell edit rectangle is now correctly calculated when the listview is scrolled
 *                    horizontally.
 * 2009-07-14  JPP  - If the user clicks/double clicks on a tree list cell, an edit operation will no longer begin
 *                    if the click was to the left of the expander. This is implemented in such a way that
 *                    other renderers can have similar "dead" zones.
 * 2009-07-11  JPP  - CalculateCellBounds() messed with the FullRowSelect property, which confused the
 *                    tooltip handling on the underlying control. It no longer does this.
 *                  - The cell edit rectangle is now correctly calculated for owner-drawn, non-Details views.
 * 2009-07-08  JPP  - Added Cell events (CellClicked, CellOver, CellRightClicked)
 *                  - Made BuildList(), AddObject() and RemoveObject() thread-safe
 * 2009-07-04  JPP  - Space bar now properly toggles checkedness of selected rows
 * 2009-07-02  JPP  - Fixed bug with tooltips when the underlying Windows control was destroyed.
 *                  - CellToolTipShowing events are now triggered in all views.
 * v2.2
 * 2009-06-02  JPP  - BeforeSortingEventArgs now has a Handled property to let event handlers do
 *                    the item sorting themselves.
 *                  - AlwaysGroupByColumn works again, as does SortGroupItemsByPrimaryColumn and all their
 *                    various permutations.
 *                  - SecondarySortOrder and SecondarySortColumn are now "null" by default
 * 2009-05-15  JPP  - Fixed bug so that KeyPress events are again triggered
 * 2009-05-10  JPP  - Removed all unsafe code
 * 2009-05-07  JPP  - Don't use glass panel for overlays when in design mode. It's too confusing.
 * 2009-05-05  JPP  - Added Scroll event (thanks to Christophe Hosten for the complete patch to implement this)
 *                  - Added Unfocused foreground and background colors (also thanks to Christophe Hosten)
 * 2009-04-29  JPP  - Added SelectedColumn property, which puts a slight tint on that column. Combine
 *                    this with TintSortColumn property and the sort column is automatically tinted.
 *                  - Use an overlay to implement "empty list" msg. Default empty list msg is now prettier.
 * 2009-04-28  JPP  - Fixed bug where DoubleClick events were not triggered when CheckBoxes was true
 * 2009-04-23  JPP  - Fixed various bugs under Vista.
 *                  - Made groups collapsible - Vista only. Thanks to Crustyapplesniffer.
 *                  - Forward events from DropSink to the control itself. This allows handlers to be defined
 *                    within the IDE for drop events
 * 2009-04-16  JPP  - Made several properties localizable.
 * 2009-04-11  JPP  - Correctly renderer checkboxes when RowHeight is non-standard
 * 2009-04-11  JPP  - Implemented overlay architecture, based on CustomDraw scheme.
 *                    This unified drag drop feedback, empty list msgs and overlay images.
 *                  - Added OverlayImage and friends, which allows an image to be drawn
 *                    transparently over the listview
 * 2009-04-10  JPP  - Fixed long-standing annoying flicker on owner drawn virtual lists!
 *                    This means, amongst other things, that grid lines no longer get confused,
 *                    and drag-select no longer flickers.
 * 2009-04-07  JPP  - Calculate edit rectangles more accurately
 * 2009-04-06  JPP  - Double-clicking no longer toggles the checkbox
 *                  - Double-clicking on a checkbox no longer confuses the checkbox
 * 2009-03-16  JPP  - Optimized the build of autocomplete lists
 * v2.1
 * 2009-02-24  JPP  - Fix bug where double-clicking VERY quickly on two different cells
 *                    could give two editors
 *                  - Maintain focused item when rebuilding list (SF #2547060)
 * 2009-02-22  JPP  - Reworked checkboxes so that events are triggered for virtual lists
 * 2009-02-15  JPP  - Added ObjectListView.ConfigureAutoComplete utility method
 * 2009-02-02  JPP  - Fixed bug with AlwaysGroupByColumn where column header clicks would not resort groups.
 * 2009-02-01  JPP  - OLVColumn.CheckBoxes and TriStateCheckBoxes now work.
 * 2009-01-28  JPP  - Complete overhaul of renderers!
 *                       - Use IRenderer
 *                       - Added ObjectListView.ItemRenderer to draw whole items
 * 2009-01-23  JPP  - Simple Checkboxes now work properly
 *                  - Added TriStateCheckBoxes property to control whether the user can
 *                    set the row checkbox to have the Indeterminate value
 *                  - CheckState property is now just a wrapper around the StateImageIndex property
 * 2009-01-20  JPP  - Changed to always draw columns when owner drawn, rather than falling back on DrawDefault.
 *                    This simplified several owner drawn problems
 *                  - Added DefaultRenderer property to help with the above
 *                  - HotItem background color is applied to all cells even when FullRowSelect is false
 *                  - Allow grouping by CheckedAspectName columns
 *                  - Commented out experimental animations. Still needs work.
 * 2009-01-17  JPP  - Added HotItemStyle and UseHotItem to highlight the row under the cursor
 *                  - Added UseCustomSelectionColors property
 *                  - Owner draw mode now honors ForeColor and BackColor settings on the list
 * 2009-01-16  JPP  - Changed to use EditorRegistry rather than hard coding cell editors
 * 2009-01-10  JPP  - Changed to use Equals() method rather than == to compare model objects.
 * v2.0.1
 * 2009-01-08  JPP  - Fixed long-standing "multiple columns generated" problem.
 *                    Thanks to pinkjones for his help with solving this one!
 *                  - Added EnsureGroupVisible()
 * 2009-01-07  JPP  - Made all public and protected methods virtual
 *                  - FinishCellEditing, PossibleFinishCellEditing and CancelCellEditing are now public
 * 2008-12-20  JPP  - Fixed bug with group comparisons when a group key was null (SF#2445761)
 * 2008-12-19  JPP  - Fixed bug with space filling columns and layout events
 *                  - Fixed RowHeight so that it only changes the row height, not the width of the images.
 * v2.0
 * 2008-12-10  JPP  - Handle Backspace key. Resets the search-by-typing state without delay
 *                  - Made some changes to the column collection editor to try and avoid
 *                    the multiple column generation problem.
 *                  - Updated some documentation
 * 2008-12-07  JPP  - Search-by-typing now works when showing groups
 *                  - Added BeforeSearching and AfterSearching events which are triggered when the user types
 *                    into the list.
 *                  - Added secondary sort information to Before/AfterSorting events
 *                  - Reorganized group sorting code. Now triggers Sorting events.
 *                  - Added GetItemIndexInDisplayOrder()
 *                  - Tweaked in the interaction of the column editor with the IDE so that we (normally)
 *                    don't rely on a hack to find the owning ObjectListView
 *                  - Changed all 'DefaultValue(typeof(Color), "Empty")' to 'DefaultValue(typeof(Color), "")'
 *                    since the first does not given Color.Empty as I thought, but the second does.
 * 2008-11-28  JPP  - Fixed long standing bug with horizontal scrollbar when shrinking the window.
 *                    (thanks to Bartosz Borowik)
 * 2008-11-25  JPP  - Added support for dynamic tooltips
 *                  - Split out comparers and header controls stuff into their own files
 * 2008-11-21  JPP  - Fixed bug where enabling grouping when there was not a sort column would not
 *                    produce a grouped list. Grouping column now defaults to column 0.
 *                  - Preserve selection on virtual lists when sorting
 * 2008-11-20  JPP  - Added ability to search by sort column to ObjectListView. Unified this with
 *                    ability that was already in VirtualObjectListView
 * 2008-11-19  JPP  - Fixed bug in ChangeToFilteredColumns() where DisplayOrder was not always restored correctly.
 * 2008-10-29  JPP  - Event argument blocks moved to directly within the namespace, rather than being
 *                    nested inside ObjectListView class.
 *                  - Removed OLVColumn.CellEditor since it was never used.
 *                  - Marked OLVColumn.AspectGetterAutoGenerated as obsolete (it has not been used for
 *                    several versions now).
 * 2008-10-28  JPP  - SelectedObjects is now an IList, rather than an ArrayList. This allows
 *                    it to accept generic list (eg List<File>).
 * 2008-10-09  JPP  - Support indeterminate checkbox values.
 *                    [BREAKING CHANGE] CheckStateGetter/CheckStatePutter now use CheckState types only.
 *                    BooleanCheckStateGetter and BooleanCheckStatePutter added to ease transition.
 * 2008-10-08  JPP  - Added setFocus parameter to SelectObject(), which allows focus to be set
 *                    at the same time as selecting.
 * 2008-09-27  JPP  - BIG CHANGE: Fissioned this file into separate files for each component
 * 2008-09-24  JPP  - Corrected bug with owner drawn lists where a column 0 with a renderer
 *                    would draw at column 0 even if column 0 was dragged to another position.
 *                  - Correctly handle space filling columns when columns are added/removed
 * 2008-09-16  JPP  - Consistently use try..finally for BeginUpdate()/EndUpdate() pairs
 * 2008-08-24  JPP  - If LastSortOrder is None when adding objects, don't force a resort.
 * 2008-08-22  JPP  - Catch and ignore some problems with setting TopIndex on FastObjectListViews.
 * 2008-08-05  JPP  - In the right-click column select menu, columns are now sorted by display order, rather than alphabetically
 * v1.13
 * 2008-07-23  JPP  - Consistently use copy-on-write semantics with Add/RemoveObject methods
 * 2008-07-10  JPP  - Enable validation on cell editors through a CellEditValidating event.
 *                    (thanks to Artiom Chilaru for the initial suggestion and implementation).
 * 2008-07-09  JPP  - Added HeaderControl.Handle to allow OLV to be used within UserControls.
 *                    (thanks to Michael Coffey for tracking this down).
 * 2008-06-23  JPP  - Split the more generally useful CopyObjectsToClipboard() method
 *                    out of CopySelectionToClipboard()
 * 2008-06-22  JPP  - Added AlwaysGroupByColumn and AlwaysGroupBySortOrder, which
 *                    force the list view to always be grouped by a particular column.
 * 2008-05-31  JPP  - Allow check boxes on FastObjectListViews
 *                  - Added CheckedObject and CheckedObjects properties
 * 2008-05-11  JPP  - Allow selection foreground and background colors to be changed.
 *                    Windows doesn't allow this, so we can only make it happen when owner
 *                    drawing. Set the HighlightForegroundColor and  HighlightBackgroundColor
 *                    properties and then call EnableCustomSelectionColors().
 * v1.12
 * 2008-05-08  JPP  - Fixed bug where the column select menu would not appear if the
 *                    ObjectListView has a context menu installed.
 * 2008-05-05  JPP  - Non detail views can now be owner drawn. The renderer installed for
 *                    primary column is given the chance to render the whole item.
 *                    See BusinessCardRenderer in the demo for an example.
 *                  - BREAKING CHANGE: RenderDelegate now returns a bool to indicate if default
 *                    rendering should be done. Previously returned void. Only important if your
 *                    code used RendererDelegate directly. Renderers derived from BaseRenderer
 *                    are unchanged.
 * 2008-05-03  JPP  - Changed cell editing to use values directly when the values are Strings.
 *                    Previously, values were always handed to the AspectToStringConverter.
 *                  - When editing a cell, tabbing no longer tries to edit the next subitem
 *                    when not in details view!
 * 2008-05-02  JPP  - MappedImageRenderer can now handle a Aspects that return a collection
 *                    of values. Each value will be drawn as its own image.
 *                  - Made AddObjects() and RemoveObjects() work for all flavours (or at least not crash)
 *                  - Fixed bug with clearing virtual lists that has been scrolled vertically
 *                  - Made TopItemIndex work with virtual lists.
 * 2008-05-01  JPP  - Added AddObjects() and RemoveObjects() to allow faster mods to the list
 *                  - Reorganised public properties. Now alphabetical.
 *                  - Made the class ObjectListViewState internal, as it always should have been.
 * v1.11
 * 2008-04-29  JPP  - Preserve scroll position when building the list or changing columns.
 *                  - Added TopItemIndex property. Due to problems with the underlying control, this
 *                    property is not always reliable. See property docs for info.
 * 2008-04-27  JPP  - Added SelectedIndex property.
 *                  - Use a different, more general strategy to handle Invoke(). Removed all delegates
 *                    that were only declared to support Invoke().
 *                  - Check all native structures for 64-bit correctness.
 * 2008-04-25  JPP  - Released on SourceForge.
 * 2008-04-13  JPP  - Added ColumnRightClick event.
 *                  - Made the assembly CLS-compliant. To do this, our cell editors were made internal, and
 *                    the constraint on FlagRenderer template parameter was removed (the type must still
 *                    be an IConvertible, but if it isn't, the error will be caught at runtime, not compile time).
 * 2008-04-12  JPP  - Changed HandleHeaderRightClick() to have a columnIndex parameter, which tells
 *                    exactly which column was right-clicked.
 * 2008-03-31  JPP  - Added SaveState() and RestoreState()
 *                  - When cell editing, scrolling with a mouse wheel now ends the edit operation.
 * v1.10
 * 2008-03-25  JPP  - Added space filling columns. See OLVColumn.FreeSpaceProportion property for details.
 *                    A space filling columns fills all (or a portion) of the width unoccupied by other columns.
 * 2008-03-23  JPP  - Finished tinkering with support for Mono. Compile with conditional compilation symbol 'MONO'
 *                    to enable. On Windows, current problems with Mono:
 *                    - grid lines on virtual lists crashes
 *                    - when grouped, items sometimes are not drawn when any item is scrolled out of view
 *                    - i can't seem to get owner drawing to work
 *                    - when editing cell values, the editing controls always appear behind the listview,
 *                      where they function fine -- the user just can't see them :-)
 * 2008-03-16  JPP  - Added some methods suggested by Chris Marlowe (thanks for the suggestions Chris)
 *                    - ClearObjects()
 *                    - GetCheckedObject(), GetCheckedObjects()
 *                    - GetItemAt() variation that gets both the item and the column under a point
 * 2008-02-28  JPP  - Fixed bug with subitem colors when using OwnerDrawn lists and a RowFormatter.
 * v1.9.1
 * 2008-01-29  JPP  - Fixed bug that caused owner-drawn virtual lists to use 100% CPU
 *                  - Added FlagRenderer to help draw bitwise-OR'ed flag values
 * 2008-01-23  JPP  - Fixed bug (introduced in v1.9) that made alternate row colour with groups not quite right
 *                  - Ensure that DesignerSerializationVisibility.Hidden is set on all non-browsable properties
 *                  - Make sure that sort indicators are shown after changing which columns are visible
 * 2008-01-21  JPP  - Added FastObjectListView
 * v1.9
 * 2008-01-18  JPP  - Added IncrementalUpdate()
 * 2008-01-16  JPP  - Right clicking on column header will allow the user to choose which columns are visible.
 *                    Set SelectColumnsOnRightClick to false to prevent this behaviour.
 *                  - Added ImagesRenderer to draw more than one images in a column
 *                  - Changed the positioning of the empty list m to use all the client area. Thanks to Matze.
 * 2007-12-13  JPP  - Added CopySelectionToClipboard(). Ctrl-C invokes this method. Supports text
 *                    and HTML formats.
 * 2007-12-12  JPP  - Added support for checkboxes via CheckStateGetter and CheckStatePutter properties.
 *                  - Made ObjectListView and OLVColumn into partial classes so that others can extend them.
 * 2007-12-09  JPP  - Added ability to have hidden columns, i.e. columns that the ObjectListView knows
 *                    about but that are not visible to the user. Controlled by OLVColumn.IsVisible.
 *                    Added ColumnSelectionForm to the project to show how it could be used in an application.
 *
 * v1.8
 * 2007-11-26  JPP  - Cell editing fully functional
 * 2007-11-21  JPP  - Added SelectionChanged event. This event is triggered once when the
 *                    selection changes, no matter how many items are selected or deselected (in
 *                    contrast to SelectedIndexChanged which is called once for every row that
 *                    is selected or deselected). Thanks to lupokehl42 (Daniel) for his suggestions and
 *                    improvements on this idea.
 * 2007-11-19  JPP  - First take at cell editing
 * 2007-11-17  JPP  - Changed so that items within a group are not sorted if lastSortOrder == None
 *                  - Only call MakeSortIndicatorImages() if we haven't already made the sort indicators
 *                    (Corrected misspelling in the name of the method too)
 * 2007-11-06  JPP  - Added ability to have secondary sort criteria when sorting
 *                    (SecondarySortColumn and SecondarySortOrder properties)
 *                  - Added SortGroupItemsByPrimaryColumn to allow group items to be sorted by the
 *                    primary column. Previous default was to sort by the grouping column.
 * v1.7
 * No big changes to this version but made to work with ListViewPrinter and released with it.
 *
 * 2007-11-05  JPP  - Changed BaseRenderer to use DrawString() rather than TextRenderer, since TextRenderer
 *                    does not work when printing.
 * v1.6
 * 2007-11-03  JPP  - Fixed some bugs in the rebuilding of DataListView.
 * 2007-10-31  JPP  - Changed to use builtin sort indicators on XP and later. This also avoids alignment
 *                    problems on Vista. (thanks to gravybod for the suggestion and example implementation)
 * 2007-10-21  JPP  - Added MinimumWidth and MaximumWidth properties to OLVColumn.
 *                  - Added ability for BuildList() to preserve selection. Calling BuildList() directly
 *                    tries to preserve selection; calling SetObjects() does not.
 *                  - Added SelectAll() and DeselectAll() methods. Useful for working with large lists.
 * 2007-10-08  JPP  - Added GetNextItem() and GetPreviousItem(), which walk sequentially through the
 *                    listview items, even when the view is grouped.
 *                  - Added SelectedItem property
 * 2007-09-28  JPP  - Optimized aspect-to-string conversion. BuildList() 15% faster.
 *                  - Added empty implementation of RefreshObjects() to VirtualObjectListView since
 *                    RefreshObjects() cannot work on virtual lists.
 * 2007-09-13  JPP  - Corrected bug with custom sorter in VirtualObjectListView (thanks for mpgjunky)
 * 2007-09-07  JPP  - Corrected image scaling bug in DrawAlignedImage() (thanks to krita970)
 * 2007-08-29  JPP  - Allow item count labels on groups to be set per column (thanks to cmarlow for idea)
 * 2007-08-14  JPP  - Major rework of DataListView based on Ian Griffiths's great work
 * 2007-08-11  JPP  - When empty, the control can now draw a "List Empty" m
 *                  - Added GetColumn() and GetItem() methods
 * v1.5
 * 2007-08-03  JPP  - Support animated GIFs in ImageRenderer
 *                  - Allow height of rows to be specified - EXPERIMENTAL!
 * 2007-07-26  JPP  - Optimised redrawing of owner-drawn lists by remembering the update rect
 *                  - Allow sort indicators to be turned off
 * 2007-06-30  JPP  - Added RowFormatter delegate
 *                  - Allow a different label when there is only one item in a group (thanks to cmarlow)
 * v1.4
 * 2007-04-12  JPP  - Allow owner drawn on steriods!
 *                  - Column headers now display sort indicators
 *                  - ImageGetter delegates can now return ints, strings or Images
 *                    (Images are only visible if the list is owner drawn)
 *                  - Added OLVColumn.MakeGroupies to help with group partitioning
 *                  - All normal listview views are now supported
 *                  - Allow dotted aspect names, e.g. Owner.Workgroup.Name (thanks to OlafD)
 *                  - Added SelectedObject and SelectedObjects properties
 * v1.3
 * 2007-03-01  JPP  - Added DataListView
 *                  - Added VirtualObjectListView
 * 					- Added Freeze/Unfreeze capabilities
 *                  - Allowed sort handler to be installed
 *                  - Simplified sort comparisons: handles 95% of cases with only 6 lines of code!
 *                  - Fixed bug with alternative line colors on unsorted lists (thanks to cmarlow)
 * 2007-01-13  JPP  - Fixed bug with lastSortOrder (thanks to Kwan Fu Sit)
 *                  - Non-OLVColumns are no longer allowed
 * 2007-01-04  JPP  - Clear sorter before rebuilding list. 10x faster! (thanks to aaberg)
 *                  - Include GetField in GetAspectByName() so field values can be Invoked too.
 * 					- Fixed subtle bug in RefreshItem() that erased background colors.
 * 2006-11-01  JPP  - Added alternate line colouring
 * 2006-10-20  JPP  - Refactored all sorting comparisons and made it extendable. See ComparerManager.
 *                  - Improved IDE integration
 *                  - Made control DoubleBuffered
 *                  - Added object selection methods
 * 2006-10-13  JPP  Implemented grouping and column sorting
 * 2006-10-09  JPP  Initial version
 *
 * TO DO:
 * - Support undocumented group features: subseted groups, group footer items
 *
 * Copyright (C) 2006-2016 Phillip Piper
 *
 * This program is free software: you can redistribute it and/or modify
 * it under the terms of the GNU General Public License as published by
 * the Free Software Foundation, either version 3 of the License, or
 * (at your option) any later version.
 *
 * This program is distributed in the hope that it will be useful,
 * but WITHOUT ANY WARRANTY; without even the implied warranty of
 * MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
 * GNU General Public License for more details.
 *
 * You should have received a copy of the GNU General Public License
 * along with this program.  If not, see <http://www.gnu.org/licenses/>.
 *
 * If you wish to use this code in a closed source application, please contact phillip.piper@gmail.com.
 */

using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Serialization.Formatters.Binary;
using System.Windows.Forms;
using System.Windows.Forms.VisualStyles;
using System.Runtime.Serialization.Formatters;
using System.Threading;
using System.Xml.Serialization;
using MethodInvoker = System.Windows.Forms.MethodInvoker;

namespace BrightIdeasSoftware
{



















































    [Designer(typeof(Design.ObjectListViewDesigner))]
    public partial class ObjectListView : ListView, ISupportInitialize
    {

        #region Life and death




        public ObjectListView()
        {
            ColumnClick += new ColumnClickEventHandler(HandleColumnClick);
            Layout += new LayoutEventHandler(HandleLayout);
            ColumnWidthChanging += new ColumnWidthChangingEventHandler(HandleColumnWidthChanging);
            ColumnWidthChanged += new ColumnWidthChangedEventHandler(HandleColumnWidthChanged);

            base.View = View.Details;


            OwnerDraw = true;

            // ReSharper disable DoNotCallOverridableMethodsInConstructor
            DoubleBuffered = true;
            ShowSortIndicators = true;


            InitializeStandardOverlays();
            InitializeEmptyListMsgOverlay();
            // ReSharper restore DoNotCallOverridableMethodsInConstructor
        }





        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);

            if (!disposing)
                return;

            foreach (GlassPanelForm glassPanel in glassPanels)
            {
                glassPanel.Unbind();
                glassPanel.Dispose();
            }
            glassPanels.Clear();

            UnsubscribeNotifications(null);
        }

        #endregion







        #region Static properties




        public static bool IsLeftMouseDown
        {
            get { return (MouseButtons & MouseButtons.Left) == MouseButtons.Left; }
        }




        public static bool IsVistaOrLater
        {
            get
            {
                if (!sIsVistaOrLater.HasValue)
                    sIsVistaOrLater = Environment.OSVersion.Version.Major >= 6;
                return sIsVistaOrLater.Value;
            }
        }
        private static bool? sIsVistaOrLater;




        public static bool IsWin7OrLater
        {
            get
            {
                if (!sIsWin7OrLater.HasValue)
                {

                    Version version = Environment.OSVersion.Version;
                    sIsWin7OrLater = version.Major > 6 || (version.Major == 6 && version.Minor > 0);
                }
                return sIsWin7OrLater.Value;
            }
        }
        private static bool? sIsWin7OrLater;




        public static System.Drawing.Drawing2D.SmoothingMode SmoothingMode
        {
            get { return sSmoothingMode; }
            set { sSmoothingMode = value; }
        }
        private static System.Drawing.Drawing2D.SmoothingMode sSmoothingMode =
            System.Drawing.Drawing2D.SmoothingMode.HighQuality;




        public static System.Drawing.Text.TextRenderingHint TextRenderingHint
        {
            get { return sTextRendereringHint; }
            set { sTextRendereringHint = value; }
        }
        private static System.Drawing.Text.TextRenderingHint sTextRendereringHint =
            System.Drawing.Text.TextRenderingHint.SystemDefault;





        public static string GroupTitleDefault
        {
            get { return sGroupTitleDefault; }
            set { sGroupTitleDefault = value ?? "{null}"; }
        }
        private static string sGroupTitleDefault = "{null}";











        public static ArrayList EnumerableToArray(IEnumerable collection, bool alwaysCreate)
        {
            if (collection == null)
                return new ArrayList();

            if (!alwaysCreate)
            {
                if (collection is ArrayList array)
                    return array;

                if (collection is IList iList)
                    return ArrayList.Adapter(iList);
            }

            if (collection is ICollection iCollection)
                return new ArrayList(iCollection);

            ArrayList newObjects = new ArrayList();
            foreach (object x in collection)
                newObjects.Add(x);
            return newObjects;
        }








        public static int EnumerableCount(IEnumerable collection)
        {
            if (collection == null)
                return 0;

            if (collection is ICollection iCollection)
                return iCollection.Count;

            int i = 0;
            // ReSharper disable once UnusedVariable
            foreach (object x in collection)
                i++;
            return i;
        }










        public static bool IsEnumerableEmpty(IEnumerable collection)
        {
            return collection == null || (collection is string) || !collection.GetEnumerator().MoveNext();
        }
















        public static bool IgnoreMissingAspects
        {
            get { return Munger.IgnoreMissingAspects; }
            set { Munger.IgnoreMissingAspects = value; }
        }










        public static bool ShowCellPaddingBounds
        {
            get { return sShowCellPaddingBounds; }
            set { sShowCellPaddingBounds = value; }
        }
        private static bool sShowCellPaddingBounds;




        public static SimpleItemStyle DefaultDisabledItemStyle
        {
            get
            {
                if (sDefaultDisabledItemStyle == null)
                {
                    sDefaultDisabledItemStyle = new SimpleItemStyle();
                    sDefaultDisabledItemStyle.ForeColor = Color.DarkGray;
                }
                return sDefaultDisabledItemStyle;
            }
        }
        private static SimpleItemStyle sDefaultDisabledItemStyle;




        public static HotItemStyle DefaultHotItemStyle
        {
            get
            {
                if (sDefaultHotItemStyle == null)
                {
                    sDefaultHotItemStyle = new HotItemStyle();
                    sDefaultHotItemStyle.BackColor = Color.FromArgb(224, 235, 253);
                }
                return sDefaultHotItemStyle;
            }
        }
        private static HotItemStyle sDefaultHotItemStyle;

        #endregion

        #region Public properties






        [Browsable(false),
        DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public virtual IModelFilter AdditionalFilter
        {
            get { return additionalFilter; }
            set
            {
                if (additionalFilter == value)
                    return;
                additionalFilter = value;
                UpdateColumnFiltering();
            }
        }
        private IModelFilter additionalFilter;














        [Browsable(false),
        DesignerSerializationVisibility(DesignerSerializationVisibility.Content)]
        public virtual List<OLVColumn> AllColumns
        {
            get { return allColumns; }
            set { allColumns = value ?? new List<OLVColumn>(); }
        }
        private List<OLVColumn> allColumns = new();




        [Category("ObjectListView"),
         Description("If using alternate colors, what color should the background of alterate rows be?"),
         DefaultValue(typeof(Color), "")]
        public Color AlternateRowBackColor
        {
            get { return alternateRowBackColor; }
            set { alternateRowBackColor = value; }
        }
        private Color alternateRowBackColor = Color.Empty;




        [Browsable(false)]
        public virtual Color AlternateRowBackColorOrDefault
        {
            get
            {
                return alternateRowBackColor == Color.Empty ? Color.LemonChiffon : alternateRowBackColor;
            }
        }




        [Browsable(false),
        DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public virtual OLVColumn AlwaysGroupByColumn
        {
            get { return alwaysGroupByColumn; }
            set { alwaysGroupByColumn = value; }
        }
        private OLVColumn alwaysGroupByColumn;






        [Browsable(false),
        DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public virtual SortOrder AlwaysGroupBySortOrder
        {
            get { return alwaysGroupBySortOrder; }
            set { alwaysGroupBySortOrder = value; }
        }
        private SortOrder alwaysGroupBySortOrder = SortOrder.None;








        [Browsable(false),
        DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public virtual ImageList BaseSmallImageList
        {
            get { return base.SmallImageList; }
            set { base.SmallImageList = value; }
        }






        [Category("ObjectListView"),
         Description("How does the user indicate that they want to edit a cell?"),
         DefaultValue(CellEditActivateMode.None)]
        public virtual CellEditActivateMode CellEditActivation
        {
            get { return cellEditActivation; }
            set
            {
                cellEditActivation = value;
                if (Created)
                    Invalidate();
            }
        }
        private CellEditActivateMode cellEditActivation = CellEditActivateMode.None;


















        [Category("ObjectListView"),
         Description("When a cell is edited, should the whole cell be used?"),
         DefaultValue(true)]
        public virtual bool CellEditUseWholeCell
        {
            get { return cellEditUseWholeCell; }
            set { cellEditUseWholeCell = value; }
        }
        private bool cellEditUseWholeCell;





        [Browsable(false),
         DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public CellEditKeyEngine CellEditKeyEngine
        {
            get { return cellEditKeyEngine ?? (cellEditKeyEngine = new CellEditKeyEngine()); }
            set { cellEditKeyEngine = value; }
        }
        private CellEditKeyEngine cellEditKeyEngine;





        [Browsable(false)]
        public Control CellEditor
        {
            get
            {
                return cellEditor;
            }
        }








        [Category("ObjectListView"),
        Description("Should Tab/Shift-Tab change rows while cell editing?"),
        DefaultValue(false)]
        public virtual bool CellEditTabChangesRows
        {
            get { return cellEditTabChangesRows; }
            set
            {
                cellEditTabChangesRows = value;
                if (cellEditTabChangesRows)
                {
                    CellEditKeyEngine.SetKeyBehaviour(Keys.Tab, CellEditCharacterBehaviour.ChangeColumnRight, CellEditAtEdgeBehaviour.ChangeRow);
                    CellEditKeyEngine.SetKeyBehaviour(Keys.Tab | Keys.Shift, CellEditCharacterBehaviour.ChangeColumnLeft, CellEditAtEdgeBehaviour.ChangeRow);
                }
                else
                {
                    CellEditKeyEngine.SetKeyBehaviour(Keys.Tab, CellEditCharacterBehaviour.ChangeColumnRight, CellEditAtEdgeBehaviour.Wrap);
                    CellEditKeyEngine.SetKeyBehaviour(Keys.Tab | Keys.Shift, CellEditCharacterBehaviour.ChangeColumnLeft, CellEditAtEdgeBehaviour.Wrap);
                }
            }
        }
        private bool cellEditTabChangesRows;







        [Category("ObjectListView"),
        Description("Should Enter change rows while cell editing?"),
        DefaultValue(false)]
        public virtual bool CellEditEnterChangesRows
        {
            get { return cellEditEnterChangesRows; }
            set
            {
                cellEditEnterChangesRows = value;
                if (cellEditEnterChangesRows)
                {
                    CellEditKeyEngine.SetKeyBehaviour(Keys.Enter, CellEditCharacterBehaviour.ChangeRowDown, CellEditAtEdgeBehaviour.ChangeColumn);
                    CellEditKeyEngine.SetKeyBehaviour(Keys.Enter | Keys.Shift, CellEditCharacterBehaviour.ChangeRowUp, CellEditAtEdgeBehaviour.ChangeColumn);
                }
                else
                {
                    CellEditKeyEngine.SetKeyBehaviour(Keys.Enter, CellEditCharacterBehaviour.EndEdit, CellEditAtEdgeBehaviour.EndEdit);
                    CellEditKeyEngine.SetKeyBehaviour(Keys.Enter | Keys.Shift, CellEditCharacterBehaviour.EndEdit, CellEditAtEdgeBehaviour.EndEdit);
                }
            }
        }
        private bool cellEditEnterChangesRows;




        [Browsable(false)]
        public ToolTipControl CellToolTip
        {
            get
            {
                if (cellToolTip == null)
                {
                    CreateCellToolTip();
                }
                return cellToolTip;
            }
        }
        private ToolTipControl cellToolTip;























        [Category("ObjectListView"),
         Description("How much padding will be applied to each cell in this control?"),
         DefaultValue(null)]
        public Rectangle? CellPadding
        {
            get { return cellPadding; }
            set { cellPadding = value; }
        }
        private Rectangle? cellPadding;






        [Category("ObjectListView"),
         Description("How will cell values be vertically aligned?"),
         DefaultValue(StringAlignment.Center)]
        public virtual StringAlignment CellVerticalAlignment
        {
            get { return cellVerticalAlignment; }
            set { cellVerticalAlignment = value; }
        }
        private StringAlignment cellVerticalAlignment = StringAlignment.Center;




        [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
        public new bool CheckBoxes
        {
            get { return base.CheckBoxes; }
            set
            {



                if (VirtualMode)
                {

                    StateImageList = null;
                    VirtualListSize = 0;
                    VirtualMode = false;


                    base.CheckBoxes = value;


                    VirtualMode = true;


                    ShowGroups = ShowGroups;
                    BuildList(true);
                }
                else
                {
                    base.CheckBoxes = value;

                    InitializeStateImageList();
                }
            }
        }





        [Browsable(false),
        DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public virtual Object CheckedObject
        {
            get
            {
                IList checkedObjects = CheckedObjects;
                return checkedObjects.Count == 1 ? checkedObjects[0] : null;
            }
            set
            {
                CheckedObjects = new ArrayList(new Object[] { value });
            }
        }























        [Browsable(false),
         DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public virtual IList CheckedObjects
        {
            get
            {
                ArrayList list = new ArrayList();
                if (CheckBoxes)
                {
                    if (!VirtualMode)
                    {

                        foreach (OLVListItem olvi in Items)
                        {
                            if (olvi.CheckState == CheckState.Checked)
                                list.Add(olvi.RowObject);
                        }
                    }
                    else
                    {
                        for (int i = 0; i < GetItemCount(); i++)
                        {
                            OLVListItem olvi = GetItem(i);
                            if (olvi.CheckState == CheckState.Checked)
                                list.Add(olvi.RowObject);
                        }
                    }
                }
                return list;
            }
            set
            {
                if (!CheckBoxes)
                    return;

                Stopwatch sw = Stopwatch.StartNew();


                Hashtable table = new Hashtable(GetItemCount());
                if (value != null)
                {
                    foreach (object x in value)
                        table[x] = true;
                }

                BeginUpdate();
                foreach (Object x in Objects)
                {
                    SetObjectCheckedness(x, table.ContainsKey(x) ? CheckState.Checked : CheckState.Unchecked);
                }
                EndUpdate();

                Debug.WriteLine(String.Format("PERF - Setting CheckedObjects on {2} objects took {0}ms / {1} ticks", sw.ElapsedMilliseconds, sw.ElapsedTicks, GetItemCount()));

            }
        }










        [Browsable(false),
        DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public virtual IEnumerable CheckedObjectsEnumerable
        {
            get
            {
                return CheckedObjects;
            }
            set
            {
                CheckedObjects = EnumerableToArray(value, true);
            }
        }





        [Editor("BrightIdeasSoftware.Design.OLVColumnCollectionEditor", "System.Drawing.Design.UITypeEditor")]
        public new ColumnHeaderCollection Columns
        {
            get
            {
                return base.Columns;
            }
        }




        [Browsable(false),
        Obsolete("Use GetFilteredColumns() and OLVColumn.IsTileViewColumn instead"),
        DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public List<OLVColumn> ColumnsForTileView
        {
            get { return GetFilteredColumns(View.Tile); }
        }




        [Browsable(false)]
        public virtual List<OLVColumn> ColumnsInDisplayOrder
        {
            get
            {
                OLVColumn[] columnsInDisplayOrder = new OLVColumn[Columns.Count];
                foreach (OLVColumn col in Columns)
                {
                    columnsInDisplayOrder[col.DisplayIndex] = col;
                }
                return new List<OLVColumn>(columnsInDisplayOrder);
            }
        }





        [Browsable(false)]
        public Rectangle ContentRectangle
        {
            get
            {
                Rectangle r = ClientRectangle;


                if ((View == View.Details || ShowHeaderInAllViews) && HeaderControl != null)
                {
                    Rectangle hdrBounds = new Rectangle();
                    NativeMethods.GetClientRect(HeaderControl.Handle, ref hdrBounds);
                    r.Y = hdrBounds.Height;
                    r.Height -= hdrBounds.Height;
                }

                return r;
            }
        }




        [Category("ObjectListView"),
        Description("Should the control copy the selection to the clipboard when the user presses Ctrl-C?"),
        DefaultValue(true)]
        public virtual bool CopySelectionOnControlC
        {
            get { return copySelectionOnControlC; }
            set { copySelectionOnControlC = value; }
        }
        private bool copySelectionOnControlC = true;








        [Category("ObjectListView"),
        Description("Should the Ctrl-C copy process use the DragSource to create the Clipboard data object?"),
        DefaultValue(true)]
        public bool CopySelectionOnControlCUsesDragSource
        {
            get { return copySelectionOnControlCUsesDragSource; }
            set { copySelectionOnControlCUsesDragSource = value; }
        }
        private bool copySelectionOnControlCUsesDragSource = true;

        /// <summary>
        /// Gets the list of decorations that will be drawn the ListView
        /// </summary>
        /// <remarks>
        /// <para>
        /// Do not modify the contents of this list directly. Use the AddDecoration() and RemoveDecoration() methods.
        /// </para>
        /// <para>
        /// A decoration scrolls with the list contents. An overlay is fixed in place.
        /// </para>
        /// </remarks>
        [Browsable(false)]
        protected IList<IDecoration> Decorations
        {
            get { return decorations; }
        }
        private readonly List<IDecoration> decorations = new();






        [Browsable(false),
         DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public IRenderer DefaultRenderer
        {
            get { return defaultRenderer; }
            set { defaultRenderer = value ?? new HighlightTextRenderer(); }
        }
        private IRenderer defaultRenderer = new HighlightTextRenderer();







        public IRenderer GetCellRenderer(object model, OLVColumn column)
        {
            IRenderer renderer = CellRendererGetter == null ? null : CellRendererGetter(model, column);
            return renderer ?? column.Renderer ?? DefaultRenderer;
        }





        [Category("ObjectListView"),
        Description("The style that will be applied to disabled items"),
        DefaultValue(null)]
        public SimpleItemStyle DisabledItemStyle
        {
            get { return disabledItemStyle; }
            set { disabledItemStyle = value; }
        }
        private SimpleItemStyle disabledItemStyle;





        [Browsable(false),
        DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public virtual IEnumerable DisabledObjects
        {
            get
            {
                return disabledObjects.Keys;
            }
            set
            {
                disabledObjects.Clear();
                DisableObjects(value);
            }
        }
        private readonly Hashtable disabledObjects = new();






        public bool IsDisabled(object model)
        {
            return model != null && disabledObjects.ContainsKey(model);
        }






        public void DisableObject(object model)
        {
            ArrayList list = new ArrayList();
            list.Add(model);
            DisableObjects(list);
        }





        public void DisableObjects(IEnumerable models)
        {
            if (models == null)
                return;
            ArrayList list = EnumerableToArray(models, false);
            foreach (object model in list)
            {
                if (model == null)
                    continue;

                disabledObjects[model] = true;
                int modelIndex = IndexOf(model);
                if (modelIndex >= 0)
                    NativeMethods.DeselectOneItem(this, modelIndex);
            }
            RefreshObjects(list);
        }





        public void EnableObject(object model)
        {
            disabledObjects.Remove(model);
            RefreshObject(model);
        }





        public void EnableObjects(IEnumerable models)
        {
            if (models == null)
                return;
            ArrayList list = EnumerableToArray(models, false);
            foreach (object model in list)
            {
                if (model != null)
                    disabledObjects.Remove(model);
            }
            RefreshObjects(list);
        }




        protected void ClearDisabledObjects()
        {
            disabledObjects.Clear();
        }




        [Browsable(false),
         DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public IDragSource DragSource
        {
            get { return dragSource; }
            set { dragSource = value; }
        }
        private IDragSource dragSource;













        [Browsable(false),
         DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public IDropSink DropSink
        {
            get { return dropSink; }
            set
            {
                if (dropSink == value)
                    return;


                if (dropSink is SimpleDropSink oldSink)
                {
                    oldSink.CanDrop -= new EventHandler<OlvDropEventArgs>(DropSinkCanDrop);
                    oldSink.Dropped -= new EventHandler<OlvDropEventArgs>(DropSinkDropped);
                    oldSink.ModelCanDrop -= new EventHandler<ModelDropEventArgs>(DropSinkModelCanDrop);
                    oldSink.ModelDropped -= new EventHandler<ModelDropEventArgs>(DropSinkModelDropped);
                }

                dropSink = value;
                AllowDrop = (value != null);
                if (dropSink != null)
                    dropSink.ListView = this;


                if (value is SimpleDropSink newSink)
                {
                    newSink.CanDrop += new EventHandler<OlvDropEventArgs>(DropSinkCanDrop);
                    newSink.Dropped += new EventHandler<OlvDropEventArgs>(DropSinkDropped);
                    newSink.ModelCanDrop += new EventHandler<ModelDropEventArgs>(DropSinkModelCanDrop);
                    newSink.ModelDropped += new EventHandler<ModelDropEventArgs>(DropSinkModelDropped);
                }
            }
        }
        private IDropSink dropSink;


        private void DropSinkCanDrop(object sender, OlvDropEventArgs e) { OnCanDrop(e); }

        private void DropSinkDropped(object sender, OlvDropEventArgs e) { OnDropped(e); }

        private void DropSinkModelCanDrop(object sender, ModelDropEventArgs e) { OnModelCanDrop(e); }

        private void DropSinkModelDropped(object sender, ModelDropEventArgs e) { OnModelDropped(e); }

        /// <summary>
        /// This registry decides what control should be used to edit what cells, based
        /// on the type of the value in the cell.
        /// </summary>
        /// <see cref="EditorRegistry"/>
        /// <remarks>All instances of ObjectListView share the same editor registry.</remarks>
// ReSharper disable FieldCanBeMadeReadOnly.Global
        public static EditorRegistry EditorRegistry = new();
        // ReSharper restore FieldCanBeMadeReadOnly.Global

        /// <summary>
        /// Gets or sets the text that should be shown when there are no items in this list view.
        /// </summary>
        /// <remarks>If the EmptyListMsgOverlay has been changed to something other than a TextOverlay,
        /// this property does nothing</remarks>
        [Category("ObjectListView"),
         Description("When the list has no items, show this message in the control"),
         DefaultValue(null),
         Localizable(true)]
        public virtual String EmptyListMsg
        {
            get
            {
                return EmptyListMsgOverlay is not TextOverlay overlay ? null : overlay.Text;
            }
            set
            {
                if (EmptyListMsgOverlay is TextOverlay overlay)
                {
                    overlay.Text = value;
                    Invalidate();
                }
            }
        }






        [Category("ObjectListView"),
        Description("What font should the 'list empty' message be drawn in?"),
        DefaultValue(null)]
        public virtual Font EmptyListMsgFont
        {
            get
            {
                return EmptyListMsgOverlay is not TextOverlay overlay ? null : overlay.Font;
            }
            set
            {
                if (EmptyListMsgOverlay is TextOverlay overlay)
                    overlay.Font = value;
            }
        }




        [Browsable(false)]
        public virtual Font EmptyListMsgFontOrDefault
        {
            get
            {
                return EmptyListMsgFont ?? new Font("Tahoma", 14);
            }
        }




        [Browsable(false),
         DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public virtual IOverlay EmptyListMsgOverlay
        {
            get { return emptyListMsgOverlay; }
            set
            {
                if (emptyListMsgOverlay != value)
                {
                    emptyListMsgOverlay = value;
                    Invalidate();
                }
            }
        }
        private IOverlay emptyListMsgOverlay;














        [Browsable(false),
         DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public virtual IEnumerable FilteredObjects
        {
            get
            {
                if (UseFiltering)
                    return FilterObjects(Objects, ModelFilter, ListFilter);

                return Objects;
            }
        }





        [Browsable(false),
        DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public FilterMenuBuilder FilterMenuBuildStrategy
        {
            get { return filterMenuBuilder; }
            set { filterMenuBuilder = value; }
        }
        private FilterMenuBuilder filterMenuBuilder = new();













        [Browsable(false),
         DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public virtual Object FocusedObject
        {
            get { return FocusedItem == null ? null : ((OLVListItem)FocusedItem).RowObject; }
            set
            {
                OLVListItem item = ModelToItem(value);
                if (item != null)
                    item.Focused = true;
            }
        }




        [Browsable(false),
         DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public new ListViewGroupCollection Groups
        {
            get { return base.Groups; }
        }





        [Category("ObjectListView"),
         Description("The image list from which group header will take their images"),
         DefaultValue(null)]
        public new ImageList GroupImageList
        {
            get { return groupImageList; }
            set
            {
                groupImageList = value;
                if (Created)
                {
                    NativeMethods.SetGroupImageList(this, value);
                }
            }
        }
        private ImageList groupImageList;













        [Category("ObjectListView"),
         Description("The format to use when suffixing item counts to group titles"),
         DefaultValue(null),
         Localizable(true)]
        public virtual string GroupWithItemCountFormat
        {
            get { return groupWithItemCountFormat; }
            set { groupWithItemCountFormat = value; }
        }
        private string groupWithItemCountFormat;




        [Browsable(false)]
        public virtual string GroupWithItemCountFormatOrDefault
        {
            get
            {
                return String.IsNullOrEmpty(GroupWithItemCountFormat) ? "{0} [{1} items]" : GroupWithItemCountFormat;
            }
        }












        [Category("ObjectListView"),
         Description("The format to use when suffixing item counts to group titles"),
         DefaultValue(null),
         Localizable(true)]
        public virtual string GroupWithItemCountSingularFormat
        {
            get { return groupWithItemCountSingularFormat; }
            set { groupWithItemCountSingularFormat = value; }
        }
        private string groupWithItemCountSingularFormat;




        [Browsable(false)]
        public virtual string GroupWithItemCountSingularFormatOrDefault
        {
            get
            {
                return String.IsNullOrEmpty(GroupWithItemCountSingularFormat) ? "{0} [{1} item]" : GroupWithItemCountSingularFormat;
            }
        }







        [Browsable(true),
         Category("ObjectListView"),
         Description("Should the groups in this control be collapsible (Vista and later only)."),
         DefaultValue(true)]
        public bool HasCollapsibleGroups
        {
            get { return hasCollapsibleGroups; }
            set { hasCollapsibleGroups = value; }
        }
        private bool hasCollapsibleGroups = true;




        [Browsable(false)]
        public virtual bool HasEmptyListMsg
        {
            get { return !String.IsNullOrEmpty(EmptyListMsg); }
        }




        [Browsable(false)]
        public bool HasOverlays
        {
            get
            {
                return (Overlays.Count > 2 ||
                    imageOverlay.Image != null ||
                    !String.IsNullOrEmpty(textOverlay.Text));
            }
        }




        [Browsable(false)]
        public HeaderControl HeaderControl
        {
            get { return headerControl ?? (headerControl = new HeaderControl(this)); }
        }
        private HeaderControl headerControl;





        [DefaultValue(null)]
        [Browsable(false)]
        [Obsolete("Use a HeaderFormatStyle instead", false)]
        public Font HeaderFont
        {
            get { return HeaderFormatStyle == null ? null : HeaderFormatStyle.Normal.Font; }
            set
            {
                if (value == null && HeaderFormatStyle == null)
                    return;

                if (HeaderFormatStyle == null)
                    HeaderFormatStyle = new HeaderFormatStyle();

                HeaderFormatStyle.SetFont(value);
            }
        }












        [Category("ObjectListView"),
         Description("What style will be used to draw the control's header"),
         DefaultValue(null)]
        public HeaderFormatStyle HeaderFormatStyle
        {
            get { return headerFormatStyle; }
            set { headerFormatStyle = value; }
        }
        private HeaderFormatStyle headerFormatStyle;




        [Category("ObjectListView"),
         Description("What is the maximum height of the header? -1 means no maximum"),
         DefaultValue(-1)]
        public int HeaderMaximumHeight
        {
            get { return headerMaximumHeight; }
            set { headerMaximumHeight = value; }
        }
        private int headerMaximumHeight = -1;




        [Category("ObjectListView"),
         Description("What is the minimum height of the header? -1 means no minimum"),
         DefaultValue(-1)]
        public int HeaderMinimumHeight
        {
            get { return headerMinimumHeight; }
            set { headerMinimumHeight = value; }
        }
        private int headerMinimumHeight = -1;



















        [Category("ObjectListView"),
         Description("Will the column headers be drawn strictly according to OS theme?"),
         DefaultValue(false)]
        public bool HeaderUsesThemes
        {
            get { return headerUsesThemes; }
            set { headerUsesThemes = value; }
        }
        private bool headerUsesThemes;












        [Category("ObjectListView"),
         Description("Will the text of the column headers be word wrapped?"),
         DefaultValue(false)]
        public bool HeaderWordWrap
        {
            get { return headerWordWrap; }
            set
            {
                headerWordWrap = value;
                if (headerControl != null)
                    headerControl.WordWrap = value;
            }
        }
        private bool headerWordWrap;




        [Browsable(false)]
        public ToolTipControl HeaderToolTip
        {
            get
            {
                return HeaderControl.ToolTip;
            }
        }




        [Browsable(false),
         DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public virtual int HotRowIndex
        {
            get { return hotRowIndex; }
            protected set { hotRowIndex = value; }
        }
        private int hotRowIndex;




        [Browsable(false),
         DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public virtual int HotColumnIndex
        {
            get { return hotColumnIndex; }
            protected set { hotColumnIndex = value; }
        }
        private int hotColumnIndex;




        [Browsable(false),
         DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public virtual HitTestLocation HotCellHitLocation
        {
            get { return hotCellHitLocation; }
            protected set { hotCellHitLocation = value; }
        }
        private HitTestLocation hotCellHitLocation;




        [Browsable(false),
         DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public virtual HitTestLocationEx HotCellHitLocationEx
        {
            get { return hotCellHitLocationEx; }
            protected set { hotCellHitLocationEx = value; }
        }
        private HitTestLocationEx hotCellHitLocationEx;




        [Browsable(false),
         DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public OLVGroup HotGroup
        {
            get { return hotGroup; }
            internal set { hotGroup = value; }
        }
        private OLVGroup hotGroup;




        [Browsable(false),
         Obsolete("Use HotRowIndex instead", false)]
        public virtual int HotItemIndex
        {
            get { return HotRowIndex; }
        }











        [Category("ObjectListView"),
         Description("How should the row under the cursor be highlighted"),
         DefaultValue(null)]
        public virtual HotItemStyle HotItemStyle
        {
            get { return hotItemStyle; }
            set
            {
                if (HotItemStyle != null)
                    RemoveOverlay(HotItemStyle.Overlay);
                hotItemStyle = value;
                if (HotItemStyle != null)
                    AddOverlay(HotItemStyle.Overlay);
            }
        }
        private HotItemStyle hotItemStyle;




        [Browsable(false),
        DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public virtual HotItemStyle HotItemStyleOrDefault
        {
            get { return HotItemStyle ?? DefaultHotItemStyle; }
        }




        [Category("ObjectListView"),
         Description("How should hyperlinks be drawn"),
         DefaultValue(null)]
        public virtual HyperlinkStyle HyperlinkStyle
        {
            get { return hyperlinkStyle; }
            set { hyperlinkStyle = value; }
        }
        private HyperlinkStyle hyperlinkStyle;




        [Category("ObjectListView"),
         Description("The background of selected rows when the control is owner drawn"),
         DefaultValue(typeof(Color), "")]
        public virtual Color SelectedBackColor
        {
            get { return selectedBackColor; }
            set { selectedBackColor = value; }
        }
        private Color selectedBackColor = Color.Empty;




        [Browsable(false)]
        public virtual Color SelectedBackColorOrDefault
        {
            get
            {
                return SelectedBackColor.IsEmpty ? SystemColors.Highlight : SelectedBackColor;
            }
        }




        [Category("ObjectListView"),
         Description("The foreground color of selected rows (when the control is owner drawn)"),
         DefaultValue(typeof(Color), "")]
        public virtual Color SelectedForeColor
        {
            get { return selectedForeColor; }
            set { selectedForeColor = value; }
        }
        private Color selectedForeColor = Color.Empty;




        [Browsable(false)]
        public virtual Color SelectedForeColorOrDefault
        {
            get
            {
                return SelectedForeColor.IsEmpty ? SystemColors.HighlightText : SelectedForeColor;
            }
        }

        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        [Obsolete("Use SelectedBackColor instead")]
        public virtual Color HighlightBackgroundColor { get { return SelectedBackColor; } set { SelectedBackColor = value; } }

        [Obsolete("Use SelectedBackColorOrDefault instead")]
        public virtual Color HighlightBackgroundColorOrDefault { get { return SelectedBackColorOrDefault; } }

        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        [Obsolete("Use SelectedForeColor instead")]
        public virtual Color HighlightForegroundColor { get { return SelectedForeColor; } set { SelectedForeColor = value; } }

        [Obsolete("Use SelectedForeColorOrDefault instead")]
        public virtual Color HighlightForegroundColorOrDefault { get { return SelectedForeColorOrDefault; } }

        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        [Obsolete("Use UnfocusedSelectedBackColor instead")]
        public virtual Color UnfocusedHighlightBackgroundColor { get { return UnfocusedSelectedBackColor; } set { UnfocusedSelectedBackColor = value; } }

        [Obsolete("Use UnfocusedSelectedBackColorOrDefault instead")]
        public virtual Color UnfocusedHighlightBackgroundColorOrDefault { get { return UnfocusedSelectedBackColorOrDefault; } }

        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        [Obsolete("Use UnfocusedSelectedForeColor instead")]
        public virtual Color UnfocusedHighlightForegroundColor { get { return UnfocusedSelectedForeColor; } set { UnfocusedSelectedForeColor = value; } }

        [Obsolete("Use UnfocusedSelectedForeColorOrDefault instead")]
        public virtual Color UnfocusedHighlightForegroundColorOrDefault { get { return UnfocusedSelectedForeColorOrDefault; } }






        [Category("ObjectListView"),
        Description("When rows are copied or dragged, will data in hidden columns be included in the text? If this is false, only visible columns will be included."),
        DefaultValue(false)]
        public virtual bool IncludeHiddenColumnsInDataTransfer
        {
            get { return includeHiddenColumnsInDataTransfer; }
            set { includeHiddenColumnsInDataTransfer = value; }
        }
        private bool includeHiddenColumnsInDataTransfer;






        [Category("ObjectListView"),
        Description("When rows are copied, will column headers be in the text?."),
        DefaultValue(false)]
        public virtual bool IncludeColumnHeadersInCopy
        {
            get { return includeColumnHeadersInCopy; }
            set { includeColumnHeadersInCopy = value; }
        }
        private bool includeColumnHeadersInCopy;




        [Browsable(false)]
        public virtual bool IsCellEditing
        {
            get { return cellEditor != null; }
        }




        [Browsable(false)]
        public virtual bool IsDesignMode
        {
            get { return DesignMode; }
        }




        [Browsable(false),
        DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public virtual bool IsFiltering
        {
            get { return UseFiltering && (ModelFilter != null || ListFilter != null); }
        }






        [Category("ObjectListView"),
        Description("When the user types into a list, should the values in the current sort column be searched to find a match?"),
        DefaultValue(true)]
        public virtual bool IsSearchOnSortColumn
        {
            get { return isSearchOnSortColumn; }
            set { isSearchOnSortColumn = value; }
        }
        private bool isSearchOnSortColumn = true;














        [Category("ObjectListView"),
        Description("Should this control will use a SimpleDropSink to receive drops."),
        DefaultValue(false)]
        public virtual bool IsSimpleDropSink
        {
            get { return DropSink != null; }
            set
            {
                DropSink = value ? new SimpleDropSink() : null;
            }
        }





        [Category("ObjectListView"),
        Description("Should this control use a SimpleDragSource to initiate drags out from this control"),
        DefaultValue(false)]
        public virtual bool IsSimpleDragSource
        {
            get { return DragSource != null; }
            set
            {
                DragSource = value ? new SimpleDragSource() : null;
            }
        }




        [Browsable(false),
         DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public new ListViewItemCollection Items
        {
            get { return base.Items; }
        }





        [Category("ObjectListView"),
        Description("The owner drawn renderer that draws items when the list is in non-Details view."),
        DefaultValue(null)]
        public IRenderer ItemRenderer
        {
            get { return itemRenderer; }
            set { itemRenderer = value; }
        }
        private IRenderer itemRenderer;





        [Browsable(false),
        DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public virtual OLVColumn LastSortColumn
        {
            get { return PrimarySortColumn; }
            set { PrimarySortColumn = value; }
        }





        [Browsable(false),
        DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public virtual SortOrder LastSortOrder
        {
            get { return PrimarySortOrder; }
            set { PrimarySortOrder = value; }
        }







        [Browsable(false),
        DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public virtual IListFilter ListFilter
        {
            get { return listFilter; }
            set
            {
                listFilter = value;
                if (UseFiltering)
                    UpdateFiltering();
            }
        }
        private IListFilter listFilter;












        [Browsable(false),
        DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public virtual IModelFilter ModelFilter
        {
            get { return modelFilter; }
            set
            {
                modelFilter = value;
                NotifyNewModelFilter();
                if (UseFiltering)
                {
                    UpdateFiltering();




                    OnSelectedIndexChanged(EventArgs.Empty);
                }
            }
        }
        private IModelFilter modelFilter;





        [Browsable(false),
        DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public virtual OlvListViewHitTestInfo MouseMoveHitTest
        {
            get { return mouseMoveHitTest; }
            private set { mouseMoveHitTest = value; }
        }
        private OlvListViewHitTestInfo mouseMoveHitTest;













        [Browsable(false),
        DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public IList<OLVGroup> OLVGroups
        {
            get { return olvGroups; }
            set { olvGroups = value; }
        }
        private IList<OLVGroup> olvGroups;




        [Browsable(false),
        DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public IEnumerable<OLVGroup> CollapsedGroups
        {
            get
            {
                if (OLVGroups != null)
                {
                    foreach (OLVGroup group in OLVGroups)
                    {
                        if (group.Collapsed)
                            yield return group;
                    }
                }
            }
            set
            {
                if (OLVGroups == null)
                    return;

                Hashtable shouldCollapse = new Hashtable();
                if (value != null)
                {
                    foreach (OLVGroup group in value)
                        shouldCollapse[group.Key] = true;
                }
                foreach (OLVGroup group in OLVGroups)
                {
                    group.Collapsed = shouldCollapse.ContainsKey(group.Key);
                }

            }
        }










        [Category("ObjectListView"),
         Description("Should the DrawColumnHeader event be triggered"),
         DefaultValue(false)]
        public bool OwnerDrawnHeader
        {
            get { return ownerDrawnHeader; }
            set { ownerDrawnHeader = value; }
        }
        private bool ownerDrawnHeader;

















        [Browsable(false),
         DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public virtual IEnumerable Objects
        {
            get { return objects; }
            set { SetObjects(value, true); }
        }
        private IEnumerable objects;





        [Browsable(false),
        DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public virtual IEnumerable ObjectsForClustering
        {
            get { return Objects; }
        }




        [Category("ObjectListView"),
         Description("The image that will be drawn over the top of the ListView"),
         DesignerSerializationVisibility(DesignerSerializationVisibility.Content)]
        public ImageOverlay OverlayImage
        {
            get { return imageOverlay; }
            set
            {
                if (imageOverlay == value)
                    return;

                RemoveOverlay(imageOverlay);
                imageOverlay = value;
                AddOverlay(imageOverlay);
            }
        }
        private ImageOverlay imageOverlay;




        [Category("ObjectListView"),
         Description("The text that will be drawn over the top of the ListView"),
         DesignerSerializationVisibility(DesignerSerializationVisibility.Content)]
        public TextOverlay OverlayText
        {
            get { return textOverlay; }
            set
            {
                if (textOverlay == value)
                    return;

                RemoveOverlay(textOverlay);
                textOverlay = value;
                AddOverlay(textOverlay);
            }
        }
        private TextOverlay textOverlay;








        [Browsable(false),
         DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public int OverlayTransparency
        {
            get { return overlayTransparency; }
            set { overlayTransparency = Math.Min(255, Math.Max(0, value)); }
        }
        private int overlayTransparency = 128;








        [Browsable(false)]
        protected IList<IOverlay> Overlays
        {
            get { return overlays; }
        }
        private readonly List<IOverlay> overlays = new();












        [Category("Appearance"),
         Description("Should the ListView do its own rendering"),
         DefaultValue(true)]
        public new bool OwnerDraw
        {
            get { return base.OwnerDraw; }
            set { base.OwnerDraw = value; }
        }
















        [Category("ObjectListView"),
         Description("Will primary checkboxes persistent their values across list rebuilds"),
         DefaultValue(true)]
        public virtual bool PersistentCheckBoxes
        {
            get { return persistentCheckBoxes; }
            set
            {
                if (persistentCheckBoxes == value)
                    return;
                persistentCheckBoxes = value;
                ClearPersistentCheckState();
            }
        }
        private bool persistentCheckBoxes = true;





        protected Dictionary<Object, CheckState> CheckStateMap
        {
            get { return checkStateMap ?? (checkStateMap = new Dictionary<object, CheckState>()); }
            set { checkStateMap = value; }
        }
        private Dictionary<Object, CheckState> checkStateMap;





        public IEnumerable GetAllObjectsWithMappedCheckState(CheckState state)
        {
            return CheckStateMap.Where(x => x.Value == state).Select(x => x.Key);
        }




        [Browsable(false),
        DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public virtual OLVColumn PrimarySortColumn
        {
            get { return primarySortColumn; }
            set
            {
                primarySortColumn = value;
                if (TintSortColumn)
                    SelectedColumn = value;
            }
        }
        private OLVColumn primarySortColumn;




        [Browsable(false),
        DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public virtual SortOrder PrimarySortOrder
        {
            get { return primarySortOrder; }
            set { primarySortOrder = value; }
        }
        private SortOrder primarySortOrder;







        [Category("ObjectListView"),
         Description("Should non-editable checkboxes be drawn as disabled?"),
         DefaultValue(false)]
        public virtual bool RenderNonEditableCheckboxesAsDisabled
        {
            get { return renderNonEditableCheckboxesAsDisabled; }
            set { renderNonEditableCheckboxesAsDisabled = value; }
        }
        private bool renderNonEditableCheckboxesAsDisabled;











        [Category("ObjectListView"),
         Description("Specify the height of each row in pixels. -1 indicates default height"),
         DefaultValue(-1)]
        public virtual int RowHeight
        {
            get { return rowHeight; }
            set
            {
                if (value < 1)
                    rowHeight = -1;
                else
                    rowHeight = value;
                if (DesignMode)
                    return;
                SetupBaseImageList();
                if (CheckBoxes)
                    InitializeStateImageList();
            }
        }
        private int rowHeight = -1;




        [Browsable(false)]
        public virtual int RowHeightEffective
        {
            get
            {
                switch (View)
                {
                    case View.List:
                    case View.SmallIcon:
                    case View.Details:
                        return Math.Max(SmallImageSize.Height, Font.Height);

                    case View.Tile:
                        return TileSize.Height;

                    case View.LargeIcon:
                        if (LargeImageList == null)
                            return Font.Height;

                        return Math.Max(LargeImageList.ImageSize.Height, Font.Height);

                    default:

                        return 0;
                }
            }
        }




        [Browsable(false)]
        public virtual int RowsPerPage
        {
            get
            {
                return NativeMethods.GetCountPerPage(this);
            }
        }





        [Browsable(false),
         DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public virtual OLVColumn SecondarySortColumn
        {
            get { return secondarySortColumn; }
            set { secondarySortColumn = value; }
        }
        private OLVColumn secondarySortColumn;




        [Browsable(false),
        DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public virtual SortOrder SecondarySortOrder
        {
            get { return secondarySortOrder; }
            set { secondarySortOrder = value; }
        }
        private SortOrder secondarySortOrder = SortOrder.None;




        [Category("ObjectListView"),
        Description("Should the control select all rows when the user presses Ctrl-A?"),
        DefaultValue(true)]
        public virtual bool SelectAllOnControlA
        {
            get { return selectAllOnControlA; }
            set { selectAllOnControlA = value; }
        }
        private bool selectAllOnControlA = true;







        [Category("ObjectListView"),
        Description("When the user right clicks on the column headers, should a menu be presented which will allow them to choose which columns will be shown in the view?"),
        DefaultValue(true)]
        public virtual bool SelectColumnsOnRightClick
        {
            get { return SelectColumnsOnRightClickBehaviour != ColumnSelectBehaviour.None; }
            set
            {
                if (value)
                {
                    if (SelectColumnsOnRightClickBehaviour == ColumnSelectBehaviour.None)
                        SelectColumnsOnRightClickBehaviour = ColumnSelectBehaviour.InlineMenu;
                }
                else
                {
                    SelectColumnsOnRightClickBehaviour = ColumnSelectBehaviour.None;
                }
            }
        }




        [Category("ObjectListView"),
        Description("When the user right clicks on the column headers, how will the user be able to select columns?"),
        DefaultValue(ColumnSelectBehaviour.InlineMenu)]
        public virtual ColumnSelectBehaviour SelectColumnsOnRightClickBehaviour
        {
            get { return selectColumnsOnRightClickBehaviour; }
            set { selectColumnsOnRightClickBehaviour = value; }
        }
        private ColumnSelectBehaviour selectColumnsOnRightClickBehaviour = ColumnSelectBehaviour.InlineMenu;







        [Category("ObjectListView"),
        Description("When the column select inline menu is open, should it stay open after an item is selected?"),
        DefaultValue(true)]
        public virtual bool SelectColumnsMenuStaysOpen
        {
            get { return selectColumnsMenuStaysOpen; }
            set { selectColumnsMenuStaysOpen = value; }
        }
        private bool selectColumnsMenuStaysOpen = true;













        [Browsable(false),
        DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public OLVColumn SelectedColumn
        {
            get { return selectedColumn; }
            set
            {
                selectedColumn = value;
                if (value == null)
                {
                    RemoveDecoration(selectedColumnDecoration);
                }
                else
                {
                    if (!HasDecoration(selectedColumnDecoration))
                        AddDecoration(selectedColumnDecoration);
                }
            }
        }
        private OLVColumn selectedColumn;
        private readonly TintedColumnDecoration selectedColumnDecoration = new();




        [Browsable(false),
        DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public virtual IDecoration SelectedRowDecoration
        {
            get { return selectedRowDecoration; }
            set { selectedRowDecoration = value; }
        }
        private IDecoration selectedRowDecoration;








        [Category("ObjectListView"),
         Description("The color that will be used to tint the selected column"),
         DefaultValue(typeof(Color), "")]
        public virtual Color SelectedColumnTint
        {
            get { return selectedColumnTint; }
            set
            {
                selectedColumnTint = value.A == 255 ? Color.FromArgb(15, value) : value;
                selectedColumnDecoration.Tint = selectedColumnTint;
            }
        }
        private Color selectedColumnTint = Color.Empty;





        [Browsable(false),
         DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public virtual int SelectedIndex
        {
            get { return SelectedIndices.Count == 1 ? SelectedIndices[0] : -1; }
            set
            {
                SelectedIndices.Clear();
                if (value >= 0 && value < Items.Count)
                    SelectedIndices.Add(value);
            }
        }




        [Browsable(false),
         DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public virtual OLVListItem SelectedItem
        {
            get
            {
                return SelectedIndices.Count == 1 ? GetItem(SelectedIndices[0]) : null;
            }
            set
            {
                SelectedIndices.Clear();
                if (value != null)
                    SelectedIndices.Add(value.Index);
            }
        }







        [Browsable(false),
         DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public virtual Object SelectedObject
        {
            get
            {
                return SelectedIndices.Count == 1 ? GetModelObject(SelectedIndices[0]) : null;
            }
            set
            {

                object selectedObject = SelectedObject;
                if (selectedObject != null && selectedObject.Equals(value))
                    return;

                SelectedIndices.Clear();
                SelectObject(value, true);
            }
        }





        [Browsable(false),
         DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public virtual IList SelectedObjects
        {
            get
            {
                ArrayList list = new ArrayList();
                foreach (int index in SelectedIndices)
                    list.Add(GetModelObject(index));
                return list;
            }
            set
            {
                SelectedIndices.Clear();
                SelectObjects(value);
            }
        }





        [Category("ObjectListView"),
        Description("When the user right clicks on the column headers, should a menu be presented which will allow them to perform common tasks on the listview?"),
        DefaultValue(false)]
        public virtual bool ShowCommandMenuOnRightClick
        {
            get { return showCommandMenuOnRightClick; }
            set { showCommandMenuOnRightClick = value; }
        }
        private bool showCommandMenuOnRightClick;





        [Category("ObjectListView"),
         Description("If this is true, right clicking on a column header will show a Filter menu option"),
         DefaultValue(true)]
        public bool ShowFilterMenuOnRightClick
        {
            get { return showFilterMenuOnRightClick; }
            set { showFilterMenuOnRightClick = value; }
        }
        private bool showFilterMenuOnRightClick = true;




        [Category("Appearance"),
         Description("Should the list view show items in groups?"),
         DefaultValue(true)]
        public new virtual bool ShowGroups
        {
            get { return base.ShowGroups; }
            set
            {
                GroupImageList = GroupImageList;
                base.ShowGroups = value;
            }
        }










        [Category("ObjectListView"),
         Description("Should the list view show sort indicators in the column headers?"),
         DefaultValue(true)]
        public virtual bool ShowSortIndicators
        {
            get { return showSortIndicators; }
            set { showSortIndicators = value; }
        }
        private bool showSortIndicators;







        [Category("ObjectListView"),
         Description("Should the list view show images on subitems?"),
         DefaultValue(false)]
        public virtual bool ShowImagesOnSubItems
        {
            get { return showImagesOnSubItems; }
            set
            {
                showImagesOnSubItems = value;
                if (Created)
                    ApplyExtendedStyles();
                if (value && VirtualMode)
                    OwnerDraw = true;
            }
        }
        private bool showImagesOnSubItems;







        [Category("ObjectListView"),
         Description("Will group titles be suffixed with a count of the items in the group?"),
         DefaultValue(false)]
        public virtual bool ShowItemCountOnGroups
        {
            get { return showItemCountOnGroups; }
            set { showItemCountOnGroups = value; }
        }
        private bool showItemCountOnGroups;























        [Category("ObjectListView"),
        Description("Will the control will show column headers in all views?"),
        DefaultValue(true)]
        public bool ShowHeaderInAllViews
        {
            get { return IsVistaOrLater && showHeaderInAllViews; }
            set
            {
                if (showHeaderInAllViews == value)
                    return;

                showHeaderInAllViews = value;


                if (!Created)
                    return;



                if (showHeaderInAllViews)
                    ApplyExtendedStyles();
                else
                    RecreateHandle();


                if (View != View.Details)
                {
                    View temp = View;
                    View = View.Details;
                    View = temp;
                }
            }
        }
        private bool showHeaderInAllViews = true;










        [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
        public new ImageList SmallImageList
        {
            get { return shadowedImageList; }
            set
            {
                shadowedImageList = value;
                if (UseSubItemCheckBoxes)
                    SetupSubItemCheckBoxes();
                SetupBaseImageList();
            }
        }
        private ImageList shadowedImageList;




        [Browsable(false)]
        public virtual Size SmallImageSize
        {
            get
            {
                return BaseSmallImageList == null ? new Size(16, 16) : BaseSmallImageList.ImageSize;
            }
        }





        [Category("ObjectListView"),
         Description("When the listview is grouped, should the items be sorted by the primary column? If this is false, the items will be sorted by the same column as they are grouped."),
         DefaultValue(true)]
        public virtual bool SortGroupItemsByPrimaryColumn
        {
            get { return sortGroupItemsByPrimaryColumn; }
            set { sortGroupItemsByPrimaryColumn = value; }
        }
        private bool sortGroupItemsByPrimaryColumn = true;





        [Category("ObjectListView"),
         Description("How many pixels of space will be between groups"),
         DefaultValue(0)]
        public virtual int SpaceBetweenGroups
        {
            get { return spaceBetweenGroups; }
            set
            {
                if (spaceBetweenGroups == value)
                    return;

                spaceBetweenGroups = value;
                SetGroupSpacing();
            }
        }
        private int spaceBetweenGroups;

        private void SetGroupSpacing()
        {
            if (!IsHandleCreated)
                return;

            NativeMethods.LVGROUPMETRICS metrics = new NativeMethods.LVGROUPMETRICS();
            metrics.cbSize = ((uint)Marshal.SizeOf(typeof(NativeMethods.LVGROUPMETRICS)));
            metrics.mask = (uint)GroupMetricsMask.LVGMF_BORDERSIZE;
            metrics.Bottom = (uint)SpaceBetweenGroups;
            NativeMethods.SetGroupMetrics(this, metrics);
        }




        [Category("ObjectListView"),
         Description("Should the sort column show a slight tinting?"),
         DefaultValue(false)]
        public virtual bool TintSortColumn
        {
            get { return tintSortColumn; }
            set
            {
                tintSortColumn = value;
                if (value && PrimarySortColumn != null)
                    SelectedColumn = PrimarySortColumn;
                else
                    SelectedColumn = null;
            }
        }
        private bool tintSortColumn;









        [Category("ObjectListView"),
         Description("Should the primary column have a checkbox that behaves as a tri-state checkbox?"),
         DefaultValue(false)]
        public virtual bool TriStateCheckBoxes
        {
            get { return triStateCheckBoxes; }
            set
            {
                triStateCheckBoxes = value;
                if (value && !CheckBoxes)
                    CheckBoxes = true;
                InitializeStateImageList();
            }
        }
        private bool triStateCheckBoxes;














        [Browsable(false),
        DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public virtual int TopItemIndex
        {
            get
            {
                if (View == View.Details && IsHandleCreated)
                    return NativeMethods.GetTopIndex(this);

                return -1;
            }
            set
            {
                int newTopIndex = Math.Min(value, GetItemCount() - 1);
                if (View != View.Details || newTopIndex < 0)
                    return;

                try
                {
                    TopItem = Items[newTopIndex];



                    if (TopItem != null && TopItem.Index != newTopIndex)
                        TopItem = GetItem(newTopIndex);
                }
                catch (NullReferenceException)
                {



                }
            }
        }











        [Category("ObjectListView"),
         Description("Should moving the mouse over the header trigger CellOver events?"),
         DefaultValue(true)]
        public bool TriggerCellOverEventsWhenOverHeader
        {
            get { return triggerCellOverEventsWhenOverHeader; }
            set { triggerCellOverEventsWhenOverHeader = value; }
        }
        private bool triggerCellOverEventsWhenOverHeader = true;



















        [Category("ObjectListView"),
        Description("When resizing a column by dragging its divider, should any space filling columns be resized at each mouse move?"),
        DefaultValue(true)]
        public virtual bool UpdateSpaceFillingColumnsWhenDraggingColumnDivider
        {
            get { return updateSpaceFillingColumnsWhenDraggingColumnDivider; }
            set { updateSpaceFillingColumnsWhenDraggingColumnDivider = value; }
        }
        private bool updateSpaceFillingColumnsWhenDraggingColumnDivider = true;




        [Category("ObjectListView"),
         Description("The background color of selected rows when the control doesn't have the focus"),
         DefaultValue(typeof(Color), "")]
        public virtual Color UnfocusedSelectedBackColor
        {
            get { return unfocusedSelectedBackColor; }
            set { unfocusedSelectedBackColor = value; }
        }
        private Color unfocusedSelectedBackColor = Color.Empty;




        [Browsable(false)]
        public virtual Color UnfocusedSelectedBackColorOrDefault
        {
            get
            {
                return UnfocusedSelectedBackColor.IsEmpty ? SystemColors.Control : UnfocusedSelectedBackColor;
            }
        }




        [Category("ObjectListView"),
         Description("The foreground color of selected rows when the control is owner drawn and doesn't have the focus"),
         DefaultValue(typeof(Color), "")]
        public virtual Color UnfocusedSelectedForeColor
        {
            get { return unfocusedSelectedForeColor; }
            set { unfocusedSelectedForeColor = value; }
        }
        private Color unfocusedSelectedForeColor = Color.Empty;




        [Browsable(false)]
        public virtual Color UnfocusedSelectedForeColorOrDefault
        {
            get
            {
                return UnfocusedSelectedForeColor.IsEmpty ? SystemColors.ControlText : UnfocusedSelectedForeColor;
            }
        }







        [Category("ObjectListView"),
         Description("Should the list view use a different backcolor to alternate rows?"),
         DefaultValue(false)]
        public virtual bool UseAlternatingBackColors
        {
            get { return useAlternatingBackColors; }
            set { useAlternatingBackColors = value; }
        }
        private bool useAlternatingBackColors;

















        [Category("ObjectListView"),
         Description("Should FormatCell events be triggered to every cell that is built?"),
         DefaultValue(false)]
        public bool UseCellFormatEvents
        {
            get { return useCellFormatEvents; }
            set { useCellFormatEvents = value; }
        }
        private bool useCellFormatEvents;





        [Category("ObjectListView"),
         Description("Should the selected row be drawn with non-standard foreground and background colors?"),
         DefaultValue(false)]
        public bool UseCustomSelectionColors
        {
            get { return false; }
            // ReSharper disable once ValueParameterNotUsed
            set { }
        }

























        [Category("ObjectListView"),
         Description("Should the list use the same hot item and selection mechanism as Vista?"),
         DefaultValue(false)]
        public bool UseExplorerTheme
        {
            get { return useExplorerTheme; }
            set
            {
                useExplorerTheme = value;
                if (Created)
                    NativeMethods.SetWindowTheme(Handle, value ? "explorer" : "", null);

                OwnerDraw = !value;
            }
        }
        private bool useExplorerTheme;




        [Category("ObjectListView"),
        Description("Should the list enable filtering?"),
        DefaultValue(false)]
        public virtual bool UseFiltering
        {
            get { return useFiltering; }
            set
            {
                if (useFiltering == value)
                    return;
                useFiltering = value;
                UpdateFiltering();
            }
        }
        private bool useFiltering;







        [Category("ObjectListView"),
        Description("Should an image be drawn in a column's header when that column is being used for filtering?"),
        DefaultValue(false)]
        public virtual bool UseFilterIndicator
        {
            get { return useFilterIndicator; }
            set
            {
                if (useFilterIndicator == value)
                    return;
                useFilterIndicator = value;
                if (useFilterIndicator)
                    HeaderUsesThemes = false;
                Invalidate();
            }
        }
        private bool useFilterIndicator;











        [Category("ObjectListView"),
         Description("Should controls (checkboxes or buttons) that are under the mouse be drawn hot?"),
         DefaultValue(true)]
        public bool UseHotControls
        {
            get { return useHotControls; }
            set { useHotControls = value; }
        }
        private bool useHotControls = true;




        [Category("ObjectListView"),
         Description("Should HotTracking be used? Hot tracking applies special formatting to the row under the cursor"),
         DefaultValue(false)]
        public bool UseHotItem
        {
            get { return useHotItem; }
            set
            {
                useHotItem = value;
                if (value)
                    AddOverlay(HotItemStyleOrDefault.Overlay);
                else
                    RemoveOverlay(HotItemStyleOrDefault.Overlay);
            }
        }
        private bool useHotItem;




        [Category("ObjectListView"),
         Description("Should hyperlinks be shown on this control?"),
         DefaultValue(false)]
        public bool UseHyperlinks
        {
            get { return useHyperlinks; }
            set
            {
                useHyperlinks = value;
                if (value && HyperlinkStyle == null)
                    HyperlinkStyle = new HyperlinkStyle();
            }
        }
        private bool useHyperlinks;






        [Category("ObjectListView"),
         Description("Should this control show overlays"),
         DefaultValue(true)]
        public bool UseOverlays
        {
            get { return useOverlays; }
            set { useOverlays = value; }
        }
        private bool useOverlays = true;







        [Category("ObjectListView"),
         Description("Should this control be configured to show check boxes on subitems."),
         DefaultValue(false)]
        public bool UseSubItemCheckBoxes
        {
            get { return useSubItemCheckBoxes; }
            set
            {
                useSubItemCheckBoxes = value;
                if (value)
                    SetupSubItemCheckBoxes();
            }
        }
        private bool useSubItemCheckBoxes;


















        [Category("ObjectListView"),
         Description("Should the list use a translucent selection mechanism (like Vista)"),
         DefaultValue(false)]
        public bool UseTranslucentSelection
        {
            get { return useTranslucentSelection; }
            set
            {
                useTranslucentSelection = value;
                if (value)
                {
                    RowBorderDecoration rbd = new RowBorderDecoration();
                    rbd.BorderPen = new Pen(Color.FromArgb(154, 223, 251));
                    rbd.FillBrush = new SolidBrush(Color.FromArgb(48, 163, 217, 225));
                    rbd.BoundsPadding = new Size(0, 0);
                    rbd.CornerRounding = 6.0f;
                    SelectedRowDecoration = rbd;
                }
                else
                    SelectedRowDecoration = null;
            }
        }
        private bool useTranslucentSelection;














        [Category("ObjectListView"),
         Description("Should the list use a translucent hot row highlighting mechanism (like Vista)"),
         DefaultValue(false)]
        public bool UseTranslucentHotItem
        {
            get { return useTranslucentHotItem; }
            set
            {
                useTranslucentHotItem = value;
                if (value)
                {
                    RowBorderDecoration rbd = new RowBorderDecoration();
                    rbd.BorderPen = new Pen(Color.FromArgb(154, 223, 251));
                    rbd.BoundsPadding = new Size(0, 0);
                    rbd.CornerRounding = 6.0f;
                    rbd.FillGradientFrom = Color.FromArgb(0, 255, 255, 255);
                    rbd.FillGradientTo = Color.FromArgb(64, 183, 237, 240);
                    HotItemStyle his = new HotItemStyle();
                    his.Decoration = rbd;
                    HotItemStyle = his;
                }
                else
                    HotItemStyle = null;
                UseHotItem = value;
            }
        }
        private bool useTranslucentHotItem;






        [Category("Appearance"),
         Description("Select the layout of the items within this control)"),
         DefaultValue(null)]
        public new View View
        {
            get { return base.View; }
            set
            {
                if (base.View == value)
                    return;

                if (Frozen)
                {
                    base.View = value;
                    SetupBaseImageList();
                }
                else
                {
                    Freeze();

                    if (value == View.Tile)
                        CalculateReasonableTileSize();

                    base.View = value;
                    SetupBaseImageList();
                    Unfreeze();
                }
            }
        }

        #endregion

        #region Callbacks










        [Browsable(false),
        DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public virtual BooleanCheckStateGetterDelegate BooleanCheckStateGetter
        {
            set
            {
                if (value == null)
                    CheckStateGetter = null;
                else
                    CheckStateGetter = delegate (Object x)
                    {
                        return value(x) ? CheckState.Checked : CheckState.Unchecked;
                    };
            }
        }











        [Browsable(false),
         DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public virtual BooleanCheckStatePutterDelegate BooleanCheckStatePutter
        {
            set
            {
                if (value == null)
                    CheckStatePutter = null;
                else
                    CheckStatePutter = delegate (Object x, CheckState state)
                    {
                        bool isChecked = (state == CheckState.Checked);
                        return value(x, isChecked) ? CheckState.Checked : CheckState.Unchecked;
                    };
            }
        }




        [Browsable(false)]
        public virtual bool CanShowGroups
        {
            get
            {
                return true;
            }
        }










        [Browsable(false),
        DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public virtual bool CanUseApplicationIdle
        {
            get { return canUseApplicationIdle; }
            set { canUseApplicationIdle = value; }
        }
        private bool canUseApplicationIdle = true;













        [Browsable(false),
        DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public virtual CellRendererGetterDelegate CellRendererGetter
        {
            get { return cellRendererGetter; }
            set { cellRendererGetter = value; }
        }
        private CellRendererGetterDelegate cellRendererGetter;










        [Browsable(false),
         DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public virtual CellToolTipGetterDelegate CellToolTipGetter
        {
            get { return cellToolTipGetter; }
            set { cellToolTipGetter = value; }
        }
        private CellToolTipGetterDelegate cellToolTipGetter;











        [Category("ObjectListView"),
         Description("The name of the property or field that holds the 'checkedness' of the model"),
         DefaultValue(null)]
        public virtual string CheckedAspectName
        {
            get { return checkedAspectName; }
            set
            {
                checkedAspectName = value;
                if (String.IsNullOrEmpty(checkedAspectName))
                {
                    checkedAspectMunger = null;
                    CheckStateGetter = null;
                    CheckStatePutter = null;
                }
                else
                {
                    checkedAspectMunger = new Munger(checkedAspectName);
                    CheckStateGetter = delegate (Object modelObject)
                    {
                        if (checkedAspectMunger.GetValue(modelObject) is bool result)
                            return result ? CheckState.Checked : CheckState.Unchecked;
                        return TriStateCheckBoxes ? CheckState.Indeterminate : CheckState.Unchecked;
                    };
                    CheckStatePutter = delegate (Object modelObject, CheckState newValue)
                    {
                        if (TriStateCheckBoxes && newValue == CheckState.Indeterminate)
                            checkedAspectMunger.PutValue(modelObject, null);
                        else
                            checkedAspectMunger.PutValue(modelObject, newValue == CheckState.Checked);
                        return CheckStateGetter(modelObject);
                    };
                }
            }
        }
        private string checkedAspectName;
        private Munger checkedAspectMunger;









        [Browsable(false),
         DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public virtual CheckStateGetterDelegate CheckStateGetter
        {
            get { return checkStateGetter; }
            set { checkStateGetter = value; }
        }
        private CheckStateGetterDelegate checkStateGetter;






        [Browsable(false),
         DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public virtual CheckStatePutterDelegate CheckStatePutter
        {
            get { return checkStatePutter; }
            set { checkStatePutter = value; }
        }
        private CheckStatePutterDelegate checkStatePutter;















        [Browsable(false),
         DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public virtual SortDelegate CustomSorter
        {
            get { return customSorter; }
            set { customSorter = value; }
        }
        private SortDelegate customSorter;









        [Browsable(false),
         DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public virtual HeaderToolTipGetterDelegate HeaderToolTipGetter
        {
            get { return headerToolTipGetter; }
            set { headerToolTipGetter = value; }
        }
        private HeaderToolTipGetterDelegate headerToolTipGetter;



















        [Browsable(false),
         DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public virtual RowFormatterDelegate RowFormatter
        {
            get { return rowFormatter; }
            set { rowFormatter = value; }
        }
        private RowFormatterDelegate rowFormatter;

        #endregion

        #region List commands






        public virtual void AddObject(object modelObject)
        {
            if (InvokeRequired)
                Invoke((MethodInvoker)delegate () { AddObject(modelObject); });
            else
                AddObjects(new object[] { modelObject });
        }











        public virtual void AddObjects(ICollection modelObjects)
        {
            if (InvokeRequired)
            {
                Invoke((MethodInvoker)delegate () { AddObjects(modelObjects); });
                return;
            }
            InsertObjects(EnumerableCount(Objects), modelObjects);
            Sort(PrimarySortColumn, PrimarySortOrder);
        }




        public virtual void AutoResizeColumns()
        {
            foreach (OLVColumn c in Columns)
            {
                AutoResizeColumn(c.Index, ColumnHeaderAutoResizeStyle.HeaderSize);
            }
        }












        public virtual void AutoSizeColumns()
        {


            ColumnHeaderAutoResizeStyle resizeToContentStyle = GetItemCount() == 0 ?
                ColumnHeaderAutoResizeStyle.HeaderSize :
                ColumnHeaderAutoResizeStyle.ColumnContent;
            foreach (ColumnHeader column in Columns)
            {
                switch (column.Width)
                {
                    case 0:
                        AutoResizeColumn(column.Index, resizeToContentStyle);
                        break;
                    case -1:
                        AutoResizeColumn(column.Index, ColumnHeaderAutoResizeStyle.HeaderSize);
                        break;
                }
            }
        }





        public virtual void BuildGroups()
        {
            BuildGroups(PrimarySortColumn, PrimarySortOrder == SortOrder.None ? SortOrder.Ascending : PrimarySortOrder);
        }














        public virtual void BuildGroups(OLVColumn column, SortOrder order)
        {

            if (GetItemCount() == 0 || Columns.Count == 0)
                return;

            BeforeSortingEventArgs args = BuildBeforeSortingEventArgs(column, order);
            OnBeforeSorting(args);
            if (args.Canceled)
                return;

            BuildGroups(args.ColumnToGroupBy, args.GroupByOrder,
                args.ColumnToSort, args.SortOrder, args.SecondaryColumnToSort, args.SecondarySortOrder);

            OnAfterSorting(new AfterSortingEventArgs(args));
        }

        private BeforeSortingEventArgs BuildBeforeSortingEventArgs(OLVColumn column, SortOrder order)
        {
            OLVColumn groupBy = AlwaysGroupByColumn ?? column ?? GetColumn(0);
            SortOrder groupByOrder = AlwaysGroupBySortOrder;
            if (order == SortOrder.None)
            {
                order = Sorting;
                if (order == SortOrder.None)
                    order = SortOrder.Ascending;
            }
            if (groupByOrder == SortOrder.None)
                groupByOrder = order;

            BeforeSortingEventArgs args = new BeforeSortingEventArgs(
                groupBy, groupByOrder,
                column, order,
                SecondarySortColumn ?? GetColumn(0),
                SecondarySortOrder == SortOrder.None ? order : SecondarySortOrder);
            if (column != null)
                args.Canceled = !column.Sortable;
            return args;
        }











        public virtual void BuildGroups(OLVColumn groupByColumn, SortOrder groupByOrder,
            OLVColumn column, SortOrder order, OLVColumn secondaryColumn, SortOrder secondaryOrder)
        {

            if (groupByColumn == null)
                return;




#pragma warning disable 168
            // ReSharper disable once UnusedVariable
            int dummy = Items.Count;
#pragma warning restore 168


            GroupingParameters parms = CollectGroupingParameters(groupByColumn, groupByOrder,
                column, order, secondaryColumn, secondaryOrder);


            CreateGroupsEventArgs args = new CreateGroupsEventArgs(parms);
            if (parms.GroupByColumn != null)
                args.Canceled = !parms.GroupByColumn.Groupable;
            OnBeforeCreatingGroups(args);
            if (args.Canceled)
                return;


            if (args.Groups == null)
                args.Groups = MakeGroups(parms);


            OnAboutToCreateGroups(args);
            if (args.Canceled)
                return;


            OLVGroups = args.Groups;
            CreateGroups(args.Groups);


            OnAfterCreatingGroups(args);
            lastGroupingParameters = args.Parameters;
        }
        private GroupingParameters lastGroupingParameters;





        protected virtual GroupingParameters CollectGroupingParameters(OLVColumn groupByColumn, SortOrder groupByOrder,
            OLVColumn sortByColumn, SortOrder sortByOrder, OLVColumn secondaryColumn, SortOrder secondaryOrder)
        {



            if (!groupByColumn.Groupable && lastGroupingParameters != null)
            {
                sortByColumn = groupByColumn;
                sortByOrder = groupByOrder;
                groupByColumn = lastGroupingParameters.GroupByColumn;
                groupByOrder = lastGroupingParameters.GroupByOrder;
            }

            string titleFormat = ShowItemCountOnGroups ? groupByColumn.GroupWithItemCountFormatOrDefault : null;
            string titleSingularFormat = ShowItemCountOnGroups ? groupByColumn.GroupWithItemCountSingularFormatOrDefault : null;
            GroupingParameters parms = new GroupingParameters(this, groupByColumn, groupByOrder,
                sortByColumn, sortByOrder, secondaryColumn, secondaryOrder,
                titleFormat, titleSingularFormat, SortGroupItemsByPrimaryColumn);
            return parms;
        }








        protected virtual IList<OLVGroup> MakeGroups(GroupingParameters parms)
        {





            NullableDictionary<object, List<OLVListItem>> map = new NullableDictionary<object, List<OLVListItem>>();
            foreach (OLVListItem olvi in parms.ListView.Items)
            {
                object key = parms.GroupByColumn.GetGroupKey(olvi.RowObject);
                if (!map.ContainsKey(key))
                    map[key] = new List<OLVListItem>();
                map[key].Add(olvi);
            }


            OLVColumn sortColumn = parms.SortItemsByPrimaryColumn ? parms.ListView.GetColumn(0) : parms.PrimarySort;
            if (sortColumn != null && parms.PrimarySortOrder != SortOrder.None)
            {
                IComparer<OLVListItem> itemSorter = parms.ItemComparer ??
                    new ColumnComparer(sortColumn, parms.PrimarySortOrder, parms.SecondarySort, parms.SecondarySortOrder);
                foreach (object key in map.Keys)
                {
                    map[key].Sort(itemSorter);
                }
            }


            List<OLVGroup> groups = new List<OLVGroup>();
            foreach (object key in map.Keys)
            {
                string title = parms.GroupByColumn.ConvertGroupKeyToTitle(key);
                if (!String.IsNullOrEmpty(parms.TitleFormat))
                {
                    int count = map[key].Count;
                    string format = (count == 1 ? parms.TitleSingularFormat : parms.TitleFormat);
                    try
                    {
                        title = String.Format(format, title, count);
                    }
                    catch (FormatException)
                    {
                        title = "Invalid group format: " + format;
                    }
                }

                OLVGroup lvg = new OLVGroup(title);
                lvg.Collapsible = HasCollapsibleGroups;
                lvg.Key = key;
                lvg.SortValue = key as IComparable;
                lvg.Items = map[key];
                if (parms.GroupByColumn.GroupFormatter != null)
                    parms.GroupByColumn.GroupFormatter(lvg, parms);
                groups.Add(lvg);
            }


            if (parms.GroupByOrder != SortOrder.None)
                groups.Sort(parms.GroupComparer ?? new OLVGroupComparer(parms.GroupByOrder));

            return groups;
        }




        public virtual void BuildList()
        {
            if (InvokeRequired)
                Invoke(new MethodInvoker(BuildList));
            else
                BuildList(true);
        }

        private readonly Dictionary<object, OLVListItem> _listItemLookup = new();













        public virtual void BuildList(bool shouldPreserveState)
        {
            if (Frozen || IsDisposed || Disposing)
                return;



            try
            {
                ApplyExtendedStyles();
                ClearHotItem();
                int previousTopIndex = TopItemIndex;
                Point currentScrollPosition = LowLevelScrollPosition;

                IList previousSelection = new ArrayList();
                Object previousFocus = null;
                if (shouldPreserveState && objects != null)
                {
                    previousSelection = SelectedObjects;
                    if (FocusedItem is OLVListItem focusedItem)
                        previousFocus = focusedItem.RowObject;
                }

                IEnumerable objectsToDisplay = FilteredObjects;

                BeginUpdate();
                try
                {
                    _listItemLookup.Clear();
                    Items.Clear();
                    ListViewItemSorter = null;

                    if (objectsToDisplay != null)
                    {


                        List<ListViewItem> itemList = new List<ListViewItem>();
                        foreach (object rowObject in objectsToDisplay)
                        {
                            OLVListItem lvi = new OLVListItem(rowObject);
                            FillInValues(lvi, rowObject);

                            _listItemLookup.Add(rowObject, lvi);

                            itemList.Add(lvi);
                        }
                        Items.AddRange(itemList.ToArray());
                        Sort();

                        if (shouldPreserveState)
                        {
                            SelectedObjects = previousSelection;
                            FocusedItem = ModelToItem(previousFocus);
                        }
                    }
                }
                finally
                {
                    EndUpdate();
                }

                RefreshHotItem();



                if (shouldPreserveState)
                {


                    if (ShowGroups)
                        LowLevelScroll(currentScrollPosition.X, currentScrollPosition.Y);
                    else
                        TopItemIndex = previousTopIndex;
                }
            }
            catch (ObjectDisposedException) { }


        }




        public virtual void ClearCachedInfo()
        {

        }

















        protected virtual void ApplyExtendedStyles()
        {
            const int LVS_EX_SUBITEMIMAGES = 0x00000002;

            const int LVS_EX_HEADERINALLVIEWS = 0x02000000;

            const int STYLE_MASK = LVS_EX_SUBITEMIMAGES | LVS_EX_HEADERINALLVIEWS;
            int style = 0;

            if (ShowImagesOnSubItems && !VirtualMode)
                style ^= LVS_EX_SUBITEMIMAGES;

            if (ShowHeaderInAllViews)
                style ^= LVS_EX_HEADERINALLVIEWS;

            NativeMethods.SetExtendedStyle(this, style, STYLE_MASK);
        }





        public virtual void CalculateReasonableTileSize()
        {
            if (Columns.Count <= 0)
                return;

            List<OLVColumn> columns = AllColumns.FindAll(delegate (OLVColumn x)
            {
                return (x.Index == 0) || x.IsTileViewColumn;
            });

            int imageHeight = (LargeImageList == null ? 16 : LargeImageList.ImageSize.Height);
            int dataHeight = (Font.Height + 1) * columns.Count;
            int tileWidth = (TileSize.Width == 0 ? 200 : TileSize.Width);
            int tileHeight = Math.Max(TileSize.Height, Math.Max(imageHeight, dataHeight));
            TileSize = new Size(tileWidth, tileHeight);
        }





        public virtual void ChangeToFilteredColumns(View view)
        {

            SuspendSelectionEvents();
            IList previousSelection = SelectedObjects;
            int previousTopIndex = TopItemIndex;

            Freeze();
            Clear();
            List<OLVColumn> columns = GetFilteredColumns(view);
            if (view == View.Details || ShowHeaderInAllViews)
            {

                for (int index = 0; index < columns.Count; index++)
                {
                    if (columns[index].LastDisplayIndex == -1)
                        columns[index].LastDisplayIndex = index;
                }





                List<OLVColumn> columnsInDisplayOrder = new List<OLVColumn>(columns);
                columnsInDisplayOrder.Sort(delegate (OLVColumn x, OLVColumn y) { return (x.LastDisplayIndex - y.LastDisplayIndex); });
                int i = 0;
                foreach (OLVColumn col in columnsInDisplayOrder)
                    col.DisplayIndex = i++;
            }

            // ReSharper disable once CoVariantArrayConversion
            Columns.AddRange(columns.ToArray());
            if (view == View.Details || ShowHeaderInAllViews)
                ShowSortIndicator();
            UpdateFiltering();
            Unfreeze();


            SelectedObjects = previousSelection;
            TopItemIndex = previousTopIndex;
            ResumeSelectionEvents();
        }





        public virtual void ClearObjects()
        {
            if (InvokeRequired)
                Invoke(new MethodInvoker(ClearObjects));
            else
                SetObjects(null);
        }




        public virtual void ClearUrlVisited()
        {
            visitedUrlMap = new Dictionary<string, bool>();
        }







        public virtual void CopySelectionToClipboard()
        {
            IList selection = SelectedObjects;
            if (selection.Count == 0)
                return;




            object data = null;
            if (CopySelectionOnControlCUsesDragSource && DragSource != null)
                data = DragSource.StartDrag(this, MouseButtons.Left, ModelToItem(selection[0]));

            Clipboard.SetDataObject(data ?? new OLVDataObject(this, selection));
        }




        public virtual void CopyObjectsToClipboard(IList objectsToCopy)
        {
            if (objectsToCopy.Count == 0)
                return;



            OLVDataObject dataObject = new OLVDataObject(this, objectsToCopy);
            dataObject.CreateTextFormats();
            Clipboard.SetDataObject(dataObject);
        }




        public virtual string ObjectsToHtml(IList objectsToConvert)
        {
            if (objectsToConvert.Count == 0)
                return String.Empty;

            OLVExporter exporter = new OLVExporter(this, objectsToConvert);
            return exporter.ExportTo(OLVExporter.ExportFormat.HTML);
        }




        public virtual void DeselectAll()
        {
            NativeMethods.DeselectAllItems(this);
        }








        public virtual OLVListItem GetNextItem(OLVListItem itemToFind)
        {
            if (ShowGroups)
            {
                bool isFound = (itemToFind == null);
                foreach (ListViewGroup group in Groups)
                {
                    foreach (OLVListItem olvi in group.Items)
                    {
                        if (isFound)
                            return olvi;
                        isFound = (itemToFind == olvi);
                    }
                }
                return null;
            }
            if (GetItemCount() == 0)
                return null;
            if (itemToFind == null)
                return GetItem(0);
            if (itemToFind.Index == GetItemCount() - 1)
                return null;
            return GetItem(itemToFind.Index + 1);
        }







        public virtual OLVListItem GetLastItemInDisplayOrder()
        {
            if (!ShowGroups)
                return GetItem(GetItemCount() - 1);

            if (Groups.Count > 0)
            {
                ListViewGroup lastGroup = Groups[Groups.Count - 1];
                if (lastGroup.Items.Count > 0)
                    return (OLVListItem)lastGroup.Items[lastGroup.Items.Count - 1];
            }

            return null;
        }








        public virtual OLVListItem GetNthItemInDisplayOrder(int n)
        {
            if (!ShowGroups || Groups.Count == 0)
                return GetItem(n);

            foreach (ListViewGroup group in Groups)
            {
                if (n < group.Items.Count)
                    return (OLVListItem)group.Items[n];

                n -= group.Items.Count;
            }

            return null;
        }








        public virtual int GetDisplayOrderOfItemIndex(int itemIndex)
        {
            if (!ShowGroups || Groups.Count == 0)
                return itemIndex;


            int i = 0;
            foreach (ListViewGroup lvg in Groups)
            {
                foreach (ListViewItem lvi in lvg.Items)
                {
                    if (lvi.Index == itemIndex)
                        return i;
                    i++;
                }
            }

            return -1;
        }

        private int GetDisplayOrderOfItemIndex(ListViewItem listViewItem)
        {
            if (!ShowGroups || Groups.Count == 0)
                return listViewItem.Index;

            int i = 0;
            foreach (ListViewGroup lvg in Groups)
            {
                foreach (ListViewItem lvi in lvg.Items)
                {
                    if (lvi == listViewItem)
                        return i;
                    i++;
                }
            }

            return -1;
        }








        public virtual OLVListItem GetPreviousItem(OLVListItem itemToFind)
        {
            if (ShowGroups)
            {
                OLVListItem previousItem = null;
                foreach (ListViewGroup group in Groups)
                {
                    foreach (OLVListItem lvi in group.Items)
                    {
                        if (lvi == itemToFind)
                            return previousItem;

                        previousItem = lvi;
                    }
                }
                return itemToFind == null ? previousItem : null;
            }
            if (GetItemCount() == 0)
                return null;
            if (itemToFind == null)
                return GetItem(GetItemCount() - 1);
            if (itemToFind.Index == 0)
                return null;
            return GetItem(itemToFind.Index - 1);
        }














        public virtual void InsertObjects(int index, ICollection modelObjects)
        {
            if (InvokeRequired)
            {
                Invoke((MethodInvoker)delegate ()
                {
                    InsertObjects(index, modelObjects);
                });
                return;
            }
            if (modelObjects == null)
                return;

            BeginUpdate();
            try
            {

                ItemsAddingEventArgs args = new ItemsAddingEventArgs(modelObjects);
                OnItemsAdding(args);
                if (args.Canceled)
                    return;
                modelObjects = args.ObjectsToAdd;

                TakeOwnershipOfObjects();
                ArrayList ourObjects = EnumerableToArray(Objects, false);



                if (IsFiltering)
                {
                    index = Math.Max(0, Math.Min(index, ourObjects.Count));
                    ourObjects.InsertRange(index, modelObjects);
                    BuildList(true);
                }
                else
                {
                    ListViewItemSorter = null;
                    index = Math.Max(0, Math.Min(index, GetItemCount()));
                    int i = index;
                    foreach (object modelObject in modelObjects)
                    {
                        if (modelObject != null)
                        {
                            ourObjects.Insert(i, modelObject);
                            OLVListItem lvi = new OLVListItem(modelObject);
                            FillInValues(lvi, modelObject);
                            Items.Insert(i, lvi);
                            i++;
                        }
                    }

                    for (i = index; i < GetItemCount(); i++)
                    {
                        OLVListItem lvi = GetItem(i);
                        SetSubItemImages(lvi.Index, lvi);
                    }

                    PostProcessRows();
                }


                SubscribeNotifications(modelObjects);
                OnItemsChanged(new ItemsChangedEventArgs());
            }
            finally
            {
                EndUpdate();
            }
        }






        public bool IsSelected(object model)
        {
            OLVListItem item = ModelToItem(model);
            return item != null && item.Selected;
        }






        public virtual bool IsUrlVisited(string url)
        {
            return visitedUrlMap.ContainsKey(url);
        }






        public void LowLevelScroll(int dx, int dy)
        {
            NativeMethods.Scroll(this, dx, dy);
        }




        [Browsable(false),
        DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public Point LowLevelScrollPosition
        {
            get
            {
                return new Point(NativeMethods.GetScrollPosition(this, true), NativeMethods.GetScrollPosition(this, false));
            }
        }






        public virtual void MarkUrlVisited(string url)
        {
            visitedUrlMap[url] = true;
        }







        public virtual void MoveObjects(int index, ICollection modelObjects)
        {



            TakeOwnershipOfObjects();
            ArrayList ourObjects = EnumerableToArray(Objects, false);

            List<int> indicesToRemove = new List<int>();
            foreach (object modelObject in modelObjects)
            {
                if (modelObject != null)
                {
                    int i = IndexOf(modelObject);
                    if (i >= 0)
                    {
                        indicesToRemove.Add(i);
                        ourObjects.Remove(modelObject);
                        if (i <= index)
                            index--;
                    }
                }
            }



            indicesToRemove.Sort();
            indicesToRemove.Reverse();
            try
            {
                BeginUpdate();
                foreach (int i in indicesToRemove)
                {
                    Items.RemoveAt(i);
                }
                InsertObjects(index, modelObjects);
            }
            finally
            {
                EndUpdate();
            }
        }







        public new ListViewHitTestInfo HitTest(int x, int y)
        {


            try
            {
                return base.HitTest(x, y);
            }
            catch (ArgumentOutOfRangeException)
            {
                return new ListViewHitTestInfo(null, null, ListViewHitTestLocations.None);
            }
        }








        protected OlvListViewHitTestInfo LowLevelHitTest(int x, int y)
        {


            if (!ClientRectangle.Contains(x, y))
                return new OlvListViewHitTestInfo(null, null, 0, null, 0);


            OlvListViewHitTestInfo.HeaderHitTestInfo headerHitTestInfo = HeaderControl.HitTest(x, y);
            if (headerHitTestInfo != null)
                return new OlvListViewHitTestInfo(this, headerHitTestInfo.ColumnIndex, headerHitTestInfo.IsOverCheckBox, headerHitTestInfo.OverDividerIndex);


            NativeMethods.LVHITTESTINFO lParam = new NativeMethods.LVHITTESTINFO();
            lParam.pt_x = x;
            lParam.pt_y = y;
            int index = NativeMethods.HitTest(this, ref lParam);


            bool isGroupHit = (lParam.flags & (int)HitTestLocationEx.LVHT_EX_GROUP) != 0;
            OLVListItem hitItem = isGroupHit || index == -1 ? null : GetItem(index);
            OLVListSubItem subItem = (View == View.Details && hitItem != null) ? hitItem.GetSubItem(lParam.iSubItem) : null;









            OLVGroup group = null;
            if (ShowGroups && OLVGroups != null)
            {
                if (VirtualMode)
                {
                    group = lParam.iGroup >= 0 && lParam.iGroup < OLVGroups.Count ? OLVGroups[lParam.iGroup] : null;
                }
                else
                {
                    if (isGroupHit)
                    {
                        foreach (OLVGroup olvGroup in OLVGroups)
                        {
                            if (olvGroup.GroupId == index)
                            {
                                group = olvGroup;
                                break;
                            }
                        }
                    }
                }
            }
            OlvListViewHitTestInfo olvListViewHitTest = new OlvListViewHitTestInfo(hitItem, subItem, lParam.flags, group, lParam.iSubItem);

            return olvListViewHitTest;
        }








        public virtual OlvListViewHitTestInfo OlvHitTest(int x, int y)
        {
            OlvListViewHitTestInfo hti = LowLevelHitTest(x, y);



























            if (hti.Item == null && !FullRowSelect && View == View.Details)
            {



                Point sides = NativeMethods.GetScrolledColumnSides(this, 0);
                if (x >= sides.X && x <= sides.Y)
                {




                    hti = LowLevelHitTest(sides.Y + 4, y);
                    if (hti.Item == null)
                        hti = LowLevelHitTest(sides.X - 4, y);
                    if (hti.Item == null)
                        hti = LowLevelHitTest(4, y);

                    if (hti.Item != null)
                    {

                        hti.ColumnIndex = 0;
                        hti.SubItem = hti.Item.GetSubItem(0);
                        hti.Location = ListViewHitTestLocations.None;
                        hti.HitTestLocation = HitTestLocation.InCell;
                    }
                }
            }

            if (OwnerDraw)
                CalculateOwnerDrawnHitTest(hti, x, y);
            else
                CalculateStandardHitTest(hti, x, y);

            return hti;
        }







        protected virtual void CalculateStandardHitTest(OlvListViewHitTestInfo hti, int x, int y)
        {


            if (View != View.Details || hti.ColumnIndex == 0 ||
                hti.SubItem == null || hti.Column == null)
                return;

            Rectangle cellBounds = hti.SubItem.Bounds;
            bool hasImage = (GetActualImageIndex(hti.SubItem.ImageSelector) != -1);


            hti.HitTestLocation = HitTestLocation.InCell;



            Rectangle r = cellBounds;
            r.Width = SmallImageSize.Width;
            if (r.Contains(x, y))
            {
                if (hti.Column.CheckBoxes)
                {
                    hti.HitTestLocation = HitTestLocation.CheckBox;
                    return;
                }
                if (hasImage)
                {
                    hti.HitTestLocation = HitTestLocation.Image;
                    return;
                }
            }




            Rectangle textBounds = cellBounds;
            textBounds.X += 4;
            if (hasImage)
                textBounds.X += SmallImageSize.Width;

            Size proposedSize = new Size(textBounds.Width, textBounds.Height);
            Size textSize = TextRenderer.MeasureText(hti.SubItem.Text, Font, proposedSize, TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
            textBounds.Width = textSize.Width;

            switch (hti.Column.TextAlign)
            {
                case HorizontalAlignment.Center:
                    textBounds.X += (cellBounds.Right - cellBounds.Left - textSize.Width) / 2;
                    break;
                case HorizontalAlignment.Right:
                    textBounds.X = cellBounds.Right - textSize.Width;
                    break;
            }
            if (textBounds.Contains(x, y))
            {
                hti.HitTestLocation = HitTestLocation.Text;
            }
        }








        protected virtual void CalculateOwnerDrawnHitTest(OlvListViewHitTestInfo hti, int x, int y)
        {

            if (hti.Item == null)
                return;


            if (View == View.Details && hti.Column == null)
                return;


            IRenderer renderer = View == View.Details
                ? GetCellRenderer(hti.RowObject, hti.Column)
                : ItemRenderer;


            if (renderer == null)
                return;


            renderer.HitTest(hti, x, y);
        }





        public virtual void PauseAnimations(bool isPause)
        {
            for (int i = 0; i < Columns.Count; i++)
            {
                OLVColumn col = GetColumn(i);
                if (col.Renderer is ImageRenderer renderer)
                    renderer.Paused = isPause;
            }
        }




        public virtual void RebuildColumns()
        {
            ChangeToFilteredColumns(View);
        }








        public virtual void RemoveObject(object modelObject)
        {
            if (InvokeRequired)
                Invoke((MethodInvoker)delegate () { RemoveObject(modelObject); });
            else
                RemoveObjects(new object[] { modelObject });
        }









        public virtual void RemoveObjects(ICollection modelObjects)
        {
            if (InvokeRequired)
            {
                Invoke((MethodInvoker)delegate () { RemoveObjects(modelObjects); });
                return;
            }
            if (modelObjects == null)
                return;

            BeginUpdate();
            try
            {

                ItemsRemovingEventArgs args = new ItemsRemovingEventArgs(modelObjects);
                OnItemsRemoving(args);
                if (args.Canceled)
                    return;
                modelObjects = args.ObjectsToRemove;

                TakeOwnershipOfObjects();
                ArrayList ourObjects = EnumerableToArray(Objects, false);
                foreach (object modelObject in modelObjects)
                {
                    if (modelObject != null)
                    {
                        // ReSharper disable PossibleMultipleEnumeration
                        int i = ourObjects.IndexOf(modelObject);
                        if (i >= 0)
                            ourObjects.RemoveAt(i);
                        // ReSharper restore PossibleMultipleEnumeration
                        i = IndexOf(modelObject);
                        if (i >= 0)
                            Items.RemoveAt(i);
                    }
                }
                PostProcessRows();


                UnsubscribeNotifications(modelObjects);
                OnItemsChanged(new ItemsChangedEventArgs());
            }
            finally
            {
                EndUpdate();
            }
        }




        public virtual void SelectAll()
        {
            NativeMethods.SelectAllItems(this);
        }

























        public void SetNativeBackgroundWatermark(Image image)
        {
            NativeMethods.SetBackgroundImage(this, image, true, false, 0, 0);
        }
















        public void SetNativeBackgroundImage(Image image, int xOffset, int yOffset)
        {
            NativeMethods.SetBackgroundImage(this, image, false, false, xOffset, yOffset);
        }










        public void SetNativeBackgroundTiledImage(Image image)
        {
            NativeMethods.SetBackgroundImage(this, image, false, true, 0, 0);
        }







        public virtual void SetObjects(IEnumerable collection)
        {
            SetObjects(collection, false);
        }








        public virtual void SetObjects(IEnumerable collection, bool preserveState)
        {
            if (InvokeRequired)
            {
                Invoke((MethodInvoker)delegate { SetObjects(collection, preserveState); });
                return;
            }


            ItemsChangingEventArgs args = new ItemsChangingEventArgs(objects, collection);
            OnItemsChanging(args);
            if (args.Canceled)
                return;
            collection = args.NewObjects;


            if (isOwnerOfObjects && !ReferenceEquals(objects, collection))
                isOwnerOfObjects = false;
            objects = collection;
            BuildList(preserveState);


            UpdateNotificationSubscriptions(objects);
            OnItemsChanged(new ItemsChangedEventArgs());
        }













        public virtual void UpdateObject(object modelObject)
        {
            if (InvokeRequired)
                Invoke((MethodInvoker)delegate () { UpdateObject(modelObject); });
            else
                UpdateObjects(new object[] { modelObject });
        }












        public virtual void UpdateObjects(ICollection modelObjects)
        {
            if (InvokeRequired)
            {
                Invoke((MethodInvoker)delegate () { UpdateObjects(modelObjects); });
                return;
            }
            if (modelObjects == null || modelObjects.Count == 0)
                return;

            BeginUpdate();
            try
            {
                UnsubscribeNotifications(modelObjects);

                ArrayList objectsToAdd = new ArrayList();

                TakeOwnershipOfObjects();
                ArrayList ourObjects = EnumerableToArray(Objects, false);
                foreach (object modelObject in modelObjects)
                {
                    if (modelObject != null)
                    {
                        int i = ourObjects.IndexOf(modelObject);
                        if (i < 0)
                            objectsToAdd.Add(modelObject);
                        else
                        {
                            ourObjects[i] = modelObject;
                            OLVListItem olvi = ModelToItem(modelObject);
                            if (olvi != null)
                            {
                                olvi.RowObject = modelObject;
                                RefreshItem(olvi);
                            }
                        }
                    }
                }
                PostProcessRows();

                AddObjects(objectsToAdd);


                SubscribeNotifications(modelObjects);
                OnItemsChanged(new ItemsChangedEventArgs());
            }
            finally
            {
                EndUpdate();
            }
        }








        protected virtual void UpdateNotificationSubscriptions(IEnumerable collection)
        {
            if (!UseNotifyPropertyChanged)
                return;




            UnsubscribeNotifications(null);
            SubscribeNotifications(collection ?? Objects);
        }














        [Category("ObjectListView"),
        Description("Should ObjectListView listen for property changed events on the model objects?"),
        DefaultValue(false)]
        public bool UseNotifyPropertyChanged
        {
            get { return useNotifyPropertyChanged; }
            set
            {
                if (useNotifyPropertyChanged == value)
                    return;
                useNotifyPropertyChanged = value;
                if (value)
                    SubscribeNotifications(Objects);
                else
                    UnsubscribeNotifications(null);
            }
        }
        private bool useNotifyPropertyChanged;





        protected void SubscribeNotifications(IEnumerable models)
        {
            if (!UseNotifyPropertyChanged || models == null)
                return;
            foreach (object x in models)
            {
                if (x is INotifyPropertyChanged notifier && !subscribedModels.ContainsKey(notifier))
                {
                    notifier.PropertyChanged += HandleModelOnPropertyChanged;
                    subscribedModels[notifier] = notifier;
                }
            }
        }






        protected void UnsubscribeNotifications(IEnumerable models)
        {
            if (models == null)
            {
                foreach (INotifyPropertyChanged notifier in subscribedModels.Keys)
                {
                    notifier.PropertyChanged -= HandleModelOnPropertyChanged;
                }
                subscribedModels = new Hashtable();
            }
            else
            {
                foreach (object x in models)
                {
                    if (x is INotifyPropertyChanged notifier)
                    {
                        notifier.PropertyChanged -= HandleModelOnPropertyChanged;
                        subscribedModels.Remove(notifier);
                    }
                }
            }
        }

        private void HandleModelOnPropertyChanged(object sender, PropertyChangedEventArgs propertyChangedEventArgs)
        {

            RefreshObject(sender);
        }

        private Hashtable subscribedModels = new();

        #endregion

        #region Save/Restore State




















        public virtual byte[] SaveState()
        {
            ObjectListViewState olvState = new ObjectListViewState();
            olvState.VersionNumber = 1;
            olvState.NumberOfColumns = AllColumns.Count;
            olvState.CurrentView = View;





            if (PrimarySortColumn != null)
                olvState.SortColumn = AllColumns.IndexOf(PrimarySortColumn);
            olvState.LastSortOrder = PrimarySortOrder;
            olvState.IsShowingGroups = ShowGroups;

            if (AllColumns.Count > 0 && AllColumns[0].LastDisplayIndex == -1)
                RememberDisplayIndicies();

            foreach (OLVColumn column in AllColumns)
            {
                olvState.ColumnIsVisible.Add(column.IsVisible);
                olvState.ColumnDisplayIndicies.Add(column.LastDisplayIndex);
                olvState.ColumnWidths.Add(column.Width);
            }


            using (MemoryStream ms = new MemoryStream())
            {
                var serializer = new XmlSerializer(typeof(ObjectListViewState));
#pragma warning disable SYSLIB0011
                serializer.Serialize(ms, olvState);
#pragma warning restore SYSLIB0011
                return ms.ToArray();
            }
        }







        public virtual bool RestoreState(byte[] state)
        {
            using (MemoryStream ms = new MemoryStream(state))
            {
                var deserializer = new XmlSerializer(typeof(ObjectListViewState));
                ObjectListViewState olvState;
                try
                {
#pragma warning disable SYSLIB0011
                    olvState = deserializer.Deserialize(ms) as ObjectListViewState;
#pragma warning restore SYSLIB0011
                }
                catch (System.Runtime.Serialization.SerializationException)
                {
                    return false;
                }


                if (olvState == null || olvState.NumberOfColumns != AllColumns.Count)
                    return false;
                if (olvState.SortColumn == -1)
                {
                    PrimarySortColumn = null;
                    PrimarySortOrder = SortOrder.None;
                }
                else
                {
                    PrimarySortColumn = AllColumns[olvState.SortColumn];
                    PrimarySortOrder = olvState.LastSortOrder;
                }
                for (int i = 0; i < olvState.NumberOfColumns; i++)
                {
                    OLVColumn column = AllColumns[i];
                    column.Width = (int)olvState.ColumnWidths[i];
                    column.IsVisible = (bool)olvState.ColumnIsVisible[i];
                    column.LastDisplayIndex = (int)olvState.ColumnDisplayIndicies[i];
                }
                // ReSharper disable RedundantCheckBeforeAssignment
                if (olvState.IsShowingGroups != ShowGroups)
                    // ReSharper restore RedundantCheckBeforeAssignment
                    ShowGroups = olvState.IsShowingGroups;
                if (View == olvState.CurrentView)
                    RebuildColumns();
                else
                    View = olvState.CurrentView;
            }

            return true;
        }




        [Serializable]
        public class ObjectListViewState
        {
            // ReSharper disable NotAccessedField.Global
            public int VersionNumber = 1;
            // ReSharper restore NotAccessedField.Global
            public int NumberOfColumns = 1;
            public View CurrentView;
            public int SortColumn = -1;
            public bool IsShowingGroups;
            public SortOrder LastSortOrder = SortOrder.None;
            // ReSharper disable FieldCanBeMadeReadOnly.Global
            public ArrayList ColumnIsVisible = new();
            public ArrayList ColumnDisplayIndicies = new();
            public ArrayList ColumnWidths = new();
            // ReSharper restore FieldCanBeMadeReadOnly.Global
        }

        #endregion

        #region Event handlers






        protected virtual void HandleApplicationIdle(object sender, EventArgs e)
        {

            Application.Idle -= new EventHandler(HandleApplicationIdle);
            hasIdleHandler = false;

            OnSelectionChanged(new EventArgs());
        }






        protected virtual void HandleApplicationIdleResizeColumns(object sender, EventArgs e)
        {

            Application.Idle -= new EventHandler(HandleApplicationIdleResizeColumns);
            hasResizeColumnsHandler = false;

            ResizeFreeSpaceFillingColumns();
        }






        protected virtual bool HandleBeginScroll(ref Message m)
        {


            NativeMethods.NMLVSCROLL nmlvscroll = (NativeMethods.NMLVSCROLL)m.GetLParam(typeof(NativeMethods.NMLVSCROLL));
            if (nmlvscroll.dx != 0)
            {
                int scrollPositionH = NativeMethods.GetScrollPosition(this, true);
                ScrollEventArgs args = new ScrollEventArgs(ScrollEventType.EndScroll, scrollPositionH - nmlvscroll.dx, scrollPositionH, ScrollOrientation.HorizontalScroll);
                OnScroll(args);


                if (GetItemCount() == 0)
                    Invalidate();
            }
            if (nmlvscroll.dy != 0)
            {
                int scrollPositionV = NativeMethods.GetScrollPosition(this, false);
                ScrollEventArgs args = new ScrollEventArgs(ScrollEventType.EndScroll, scrollPositionV - nmlvscroll.dy, scrollPositionV, ScrollOrientation.VerticalScroll);
                OnScroll(args);
            }

            return false;
        }






        protected virtual bool HandleEndScroll(ref Message m)
        {







            if (!IsVistaOrLater && IsLeftMouseDown && GridLines)
            {
                Invalidate();
                Update();
            }

            return false;
        }






        protected virtual bool HandleLinkClick(ref Message m)
        {


            NativeMethods.NMLVLINK nmlvlink = (NativeMethods.NMLVLINK)m.GetLParam(typeof(NativeMethods.NMLVLINK));


            foreach (OLVGroup x in OLVGroups)
            {
                if (x.GroupId == nmlvlink.iSubItem)
                {
                    OnGroupTaskClicked(new GroupTaskClickedEventArgs(x));
                    return true;
                }
            }

            return false;
        }






        protected virtual void HandleCellToolTipShowing(object sender, ToolTipShowingEventArgs e)
        {
            BuildCellEvent(e, PointToClient(Cursor.Position));
            if (e.Item != null)
            {
                e.Text = GetCellToolTip(e.ColumnIndex, e.RowIndex);
                OnCellToolTip(e);
            }
        }






        internal void HeaderToolTipShowingCallback(object sender, ToolTipShowingEventArgs e)
        {
            HandleHeaderToolTipShowing(sender, e);
        }






        protected virtual void HandleHeaderToolTipShowing(object sender, ToolTipShowingEventArgs e)
        {
            e.ColumnIndex = HeaderControl.ColumnIndexUnderCursor;
            if (e.ColumnIndex < 0)
                return;

            e.RowIndex = -1;
            e.Model = null;
            e.Column = GetColumn(e.ColumnIndex);
            e.Text = GetHeaderToolTip(e.ColumnIndex);
            e.ListView = this;
            OnHeaderToolTip(e);
        }




        protected virtual void HandleColumnClick(object sender, ColumnClickEventArgs e)
        {
            if (!PossibleFinishCellEditing())
                return;


            if (PrimarySortColumn != null && e.Column == PrimarySortColumn.Index)
                PrimarySortOrder = (PrimarySortOrder == SortOrder.Descending ? SortOrder.Ascending : SortOrder.Descending);
            else
                PrimarySortOrder = SortOrder.Ascending;

            BeginUpdate();
            try
            {
                Sort(e.Column);
            }
            finally
            {
                if (!IsDisposed && !Disposing)
                    EndUpdate();
            }
        }

        #endregion

        #region Low level Windows Message handling





        protected override void WndProc(ref Message m)
        {
            try
            {

                switch (m.Msg)
                {
                    case 2:
                        if (!HandleDestroy(ref m))
                            base.WndProc(ref m);
                        break;




                    case 0x0F:
                        if (!HandlePaint(ref m))
                            base.WndProc(ref m);
                        break;
                    case 0x46:
                        if (PossibleFinishCellEditing() && !HandleWindowPosChanging(ref m))
                            base.WndProc(ref m);
                        break;
                    case 0x4E:
                        if (!HandleNotify(ref m))
                            base.WndProc(ref m);
                        break;
                    case 0x0100:
                        if (!HandleKeyDown(ref m))
                            base.WndProc(ref m);
                        break;
                    case 0x0102:
                        if (!HandleChar(ref m))
                            base.WndProc(ref m);
                        break;
                    case 0x0200:
                        if (!HandleMouseMove(ref m))
                            base.WndProc(ref m);
                        break;
                    case 0x0201:
                        if (PossibleFinishCellEditing() && !HandleLButtonDown(ref m))
                            base.WndProc(ref m);
                        break;
                    case 0x202:
                        if (PossibleFinishCellEditing() && !HandleLButtonUp(ref m))
                            base.WndProc(ref m);
                        break;
                    case 0x0203:
                        if (PossibleFinishCellEditing() && !HandleLButtonDoubleClick(ref m))
                            base.WndProc(ref m);
                        break;
                    case 0x0204:
                        if (PossibleFinishCellEditing() && !HandleRButtonDown(ref m))
                            base.WndProc(ref m);
                        break;
                    case 0x0206:
                        if (PossibleFinishCellEditing() && !HandleRButtonDoubleClick(ref m))
                            base.WndProc(ref m);
                        break;
                    case 0x204E:
                        if (!HandleReflectNotify(ref m))
                            base.WndProc(ref m);
                        break;
                    case 0x114:
                    case 0x115:

                        if (PossibleFinishCellEditing())
                            base.WndProc(ref m);
                        break;
                    case 0x20A:
                    case 0x20E:
                        if (PossibleFinishCellEditing())
                            base.WndProc(ref m);
                        break;
                    case 0x7B:
                        if (!HandleContextMenu(ref m))
                            base.WndProc(ref m);
                        break;
                    case 0x1000 + 18:

                        if (skipNextHitTest)
                        {

                            skipNextHitTest = false;
                        }
                        else
                        {
                            base.WndProc(ref m);
                        }
                        break;
                    default:
                        base.WndProc(ref m);
                        break;
                }
            }
            catch (ArgumentOutOfRangeException)
            {



                base.WndProc(ref m);
            }
            catch (ArgumentNullException e) when (e.ParamName == "owningItem")
            {


            }
        }

        protected override void OnGotFocus(EventArgs e)
        {
            try
            {
                base.OnGotFocus(e);
            }
            catch (InvalidOperationException)
            {


            }
        }






        protected virtual bool HandleChar(ref Message m)
        {



            if (ProcessKeyEventArgs(ref m))
                return true;

            const int MILLISECONDS_BETWEEN_KEYPRESSES = 1000;


            char character = (char)m.WParam.ToInt32();
            if (character == (char)Keys.Back)
            {

                timeLastCharEvent = 0;
                return true;
            }

            if (Environment.TickCount < (timeLastCharEvent + MILLISECONDS_BETWEEN_KEYPRESSES))
                lastSearchString += character;
            else
                lastSearchString = character.ToString(CultureInfo.InvariantCulture);



            if (CheckBoxes && lastSearchString == " ")
            {
                timeLastCharEvent = 0;
                return true;
            }


            int start = 0;
            ListViewItem focused = FocusedItem;
            if (focused != null)
            {
                start = GetDisplayOrderOfItemIndex(focused.Index);



                if (lastSearchString.Length == 1)
                {
                    start += 1;
                    if (start == GetItemCount())
                        start = 0;
                }
            }


            BeforeSearchingEventArgs args = new BeforeSearchingEventArgs(lastSearchString, start);
            OnBeforeSearching(args);
            if (args.Canceled)
                return true;


            string searchString = args.StringToFind;
            start = args.StartSearchFrom;


            int found = FindMatchingRow(searchString, start, SearchDirectionHint.Down);
            if (found >= 0)
            {

                BeginUpdate();
                try
                {
                    SelectedIndices.Clear();
                    OLVListItem lvi = GetNthItemInDisplayOrder(found);
                    if (lvi != null)
                    {
                        if (lvi.Enabled)
                            lvi.Selected = true;
                        lvi.Focused = true;
                        EnsureVisible(lvi.Index);
                    }
                }
                finally
                {
                    EndUpdate();
                }
            }


            AfterSearchingEventArgs args2 = new AfterSearchingEventArgs(searchString, found);
            OnAfterSearching(args2);
            if (!args2.Handled)
            {
                if (found < 0)
                    System.Media.SystemSounds.Beep.Play();
            }


            timeLastCharEvent = Environment.TickCount;
            return true;
        }
        private int timeLastCharEvent;
        private string lastSearchString;









        protected virtual bool HandleContextMenu(ref Message m)
        {

            if (DesignMode)
                return false;



            if (m.LParam == minusOne)
                return false;



            if (m.WParam != HeaderControl.Handle)
                return false;


            if (!PossibleFinishCellEditing())
                return true;

            int columnIndex = HeaderControl.ColumnIndexUnderCursor;
            return HandleHeaderRightClick(columnIndex);
        }

        private readonly IntPtr minusOne = new(-1);






        protected virtual bool HandleCustomDraw(ref Message m)
        {
            const int CDDS_PREPAINT = 1;
            const int CDDS_POSTPAINT = 2;
            const int CDDS_PREERASE = 3;
            const int CDDS_POSTERASE = 4;


            const int CDDS_ITEM = 0x00010000;
            const int CDDS_SUBITEM = 0x00020000;
            const int CDDS_ITEMPREPAINT = (CDDS_ITEM | CDDS_PREPAINT);
            const int CDDS_ITEMPOSTPAINT = (CDDS_ITEM | CDDS_POSTPAINT);
            const int CDDS_ITEMPREERASE = (CDDS_ITEM | CDDS_PREERASE);
            const int CDDS_ITEMPOSTERASE = (CDDS_ITEM | CDDS_POSTERASE);
            const int CDDS_SUBITEMPREPAINT = (CDDS_SUBITEM | CDDS_ITEMPREPAINT);
            const int CDDS_SUBITEMPOSTPAINT = (CDDS_SUBITEM | CDDS_ITEMPOSTPAINT);
            const int CDRF_NOTIFYPOSTPAINT = 0x10;


            const int CDRF_NOTIFYPOSTERASE = 0x40;





            if (!isInWmPaintEvent)
                return true;




            if (!shouldDoCustomDrawing)
                return true;

            NativeMethods.NMLVCUSTOMDRAW nmcustomdraw = (NativeMethods.NMLVCUSTOMDRAW)m.GetLParam(typeof(NativeMethods.NMLVCUSTOMDRAW));



            if (nmcustomdraw.dwItemType == 1)
            {










                return true;
            }

            switch (nmcustomdraw.nmcd.dwDrawStage)
            {
                case CDDS_PREPAINT:


                    if (prePaintLevel == 0)
                        drawnItems = new List<OLVListItem>();




                    isAfterItemPaint = (GetItemCount() == 0);
                    prePaintLevel++;
                    base.WndProc(ref m);


                    m.Result = (IntPtr)((int)m.Result | CDRF_NOTIFYPOSTPAINT | CDRF_NOTIFYPOSTERASE);
                    return true;

                case CDDS_POSTPAINT:

                    prePaintLevel--;







                    if (prePaintLevel == 0 && (isMarqueSelecting || isAfterItemPaint))
                    {
                        shouldDoCustomDrawing = false;


                        using (Graphics g = Graphics.FromHdc(nmcustomdraw.nmcd.hdc))
                        {
                            DrawAllDecorations(g, drawnItems);
                        }
                    }
                    break;

                case CDDS_ITEMPREPAINT:





                    isAfterItemPaint = true;







                    if (View == View.Tile)
                    {
                        if (OwnerDraw && ItemRenderer != null)
                            base.WndProc(ref m);
                    }
                    else
                    {
                        base.WndProc(ref m);
                    }

                    m.Result = (IntPtr)((int)m.Result | CDRF_NOTIFYPOSTPAINT | CDRF_NOTIFYPOSTERASE);
                    return true;

                case CDDS_ITEMPOSTPAINT:



                    if (Columns.Count > 0)
                    {
                        OLVListItem olvi = GetItem((int)nmcustomdraw.nmcd.dwItemSpec);
                        if (olvi != null)
                            drawnItems.Add(olvi);
                    }
                    break;

                case CDDS_SUBITEMPREPAINT:















                    if (!OwnerDraw)
                        return false;

                    int columnIndex = nmcustomdraw.iSubItem;
                    if (columnIndex != 0)
                        return false;

                    int displayIndex = Columns[0].DisplayIndex;
                    if (displayIndex == 0)
                        return false;

                    int rowIndex = (int)nmcustomdraw.nmcd.dwItemSpec;
                    OLVListItem item = GetItem(rowIndex);
                    if (item == null)
                        return false;



                    using (Graphics g = Graphics.FromHdc(nmcustomdraw.nmcd.hdc))
                    {


                        Rectangle r = item.GetSubItemBounds(0);


                        DrawListViewSubItemEventArgs args = new DrawListViewSubItemEventArgs(g, r, item, item.SubItems[0], rowIndex, 0,
                            Columns[0], (ListViewItemStates)nmcustomdraw.nmcd.uItemState);
                        OnDrawSubItem(args);



                        Trace.Assert(!args.DrawDefault, "Default drawing is impossible in this situation");
                    }
                    m.Result = (IntPtr)4;

                    return true;

                case CDDS_SUBITEMPOSTPAINT:

                    break;




                case CDDS_PREERASE:

                    break;

                case CDDS_POSTERASE:

                    break;

                case CDDS_ITEMPREERASE:

                    break;

                case CDDS_ITEMPOSTERASE:

                    break;
            }

            return false;
        }

        private bool isAfterItemPaint;
        private List<OLVListItem> drawnItems;






        protected virtual bool HandleDestroy(ref Message m)
        {



            headerControl = null;


            if (cellToolTip != null)
            {
                try
                {
                    cellToolTip.PushSettings();
                    BeginInvoke((MethodInvoker)delegate
                    {
                        UpdateCellToolTipHandle();
                        cellToolTip.PopSettings();
                    });
                }
                catch (OverflowException) { }
            }

            return false;
        }






        protected virtual bool HandleFindItem(ref Message m)
        {



            const int LVFI_STRING = 0x0002;

            NativeMethods.LVFINDINFO findInfo = (NativeMethods.LVFINDINFO)m.GetLParam(typeof(NativeMethods.LVFINDINFO));


            if ((findInfo.flags & LVFI_STRING) != LVFI_STRING)
                return false;

            int start = m.WParam.ToInt32();
            m.Result = (IntPtr)FindMatchingRow(findInfo.psz, start, SearchDirectionHint.Down);
            return true;
        }












        public virtual int FindMatchingRow(string text, int start, SearchDirectionHint direction)
        {

            int rowCount = GetItemCount();
            if (rowCount == 0)
                return -1;


            OLVColumn column = GetColumn(0);
            if (IsSearchOnSortColumn && View == View.Details && PrimarySortColumn != null)
                column = PrimarySortColumn;


            int i;
            if (direction == SearchDirectionHint.Down)
            {
                i = FindMatchInRange(text, start, rowCount - 1, column);
                if (i == -1 && start > 0)
                    i = FindMatchInRange(text, 0, start - 1, column);
            }
            else
            {
                i = FindMatchInRange(text, start, 0, column);
                if (i == -1 && start != rowCount)
                    i = FindMatchInRange(text, rowCount - 1, start + 1, column);
            }

            return i;
        }









        protected virtual int FindMatchInRange(string text, int first, int last, OLVColumn column)
        {
            if (first <= last)
            {
                for (int i = first; i <= last; i++)
                {
                    string data = column.GetStringValue(GetNthItemInDisplayOrder(i).RowObject);
                    if (data.StartsWith(text, StringComparison.CurrentCultureIgnoreCase))
                        return i;
                }
            }
            else
            {
                for (int i = first; i >= last; i--)
                {
                    string data = column.GetStringValue(GetNthItemInDisplayOrder(i).RowObject);
                    if (data.StartsWith(text, StringComparison.CurrentCultureIgnoreCase))
                        return i;
                }
            }

            return -1;
        }






        protected virtual bool HandleGroupInfo(ref Message m)
        {
            NativeMethods.NMLVGROUP nmlvgroup = (NativeMethods.NMLVGROUP)m.GetLParam(typeof(NativeMethods.NMLVGROUP));





            const uint INTERESTING_STATES = (uint)(GroupState.LVGS_COLLAPSED | GroupState.LVGS_FOCUSED | GroupState.LVGS_SELECTED);
            if ((nmlvgroup.uOldState & INTERESTING_STATES) == (nmlvgroup.uNewState & INTERESTING_STATES))
                return false;

            foreach (OLVGroup group in OLVGroups)
            {
                if (group.GroupId == nmlvgroup.iGroupId)
                {
                    GroupStateChangedEventArgs args = new GroupStateChangedEventArgs(group, (GroupState)nmlvgroup.uOldState, (GroupState)nmlvgroup.uNewState);
                    OnGroupStateChanged(args);
                    break;
                }
            }

            return false;
        }






















        protected virtual bool HandleKeyDown(ref Message m)
        {


            if (CheckBoxes && m.WParam.ToInt32() == (int)Keys.Space && SelectedIndices.Count > 0)
            {
                ToggleSelectedRowCheckBoxes();
                return true;
            }



            int scrollPositionH = NativeMethods.GetScrollPosition(this, true);
            int scrollPositionV = NativeMethods.GetScrollPosition(this, false);

            base.WndProc(ref m);


            if (IsDisposed)
                return true;


            int newScrollPositionH = NativeMethods.GetScrollPosition(this, true);
            int newScrollPositionV = NativeMethods.GetScrollPosition(this, false);

            if (scrollPositionH != newScrollPositionH)
            {
                ScrollEventArgs args = new ScrollEventArgs(ScrollEventType.EndScroll,
                    scrollPositionH, newScrollPositionH, ScrollOrientation.HorizontalScroll);
                OnScroll(args);
            }
            if (scrollPositionV != newScrollPositionV)
            {
                ScrollEventArgs args = new ScrollEventArgs(ScrollEventType.EndScroll,
                    scrollPositionV, newScrollPositionV, ScrollOrientation.VerticalScroll);
                OnScroll(args);
            }

            if (scrollPositionH != newScrollPositionH || scrollPositionV != newScrollPositionV)
                RefreshHotItem();

            return true;
        }














        public void ToggleSelectedRowCheckBoxes()
        {
            if (SelectedIndices.Count == 0)
                return;
            Object primaryModel = GetItem(SelectedIndices[0]).RowObject;
            ToggleCheckObject(primaryModel);
            CheckState? state = GetCheckState(primaryModel);
            if (state.HasValue)
            {
                foreach (Object x in SelectedObjects)
                    SetObjectCheckedness(x, state.Value);
            }
        }






        protected virtual bool HandleLButtonDown(ref Message m)
        {







            int x = m.LParam.ToInt32() & 0xFFFF;
            int y = (m.LParam.ToInt32() >> 16) & 0xFFFF;

            return ProcessLButtonDown(OlvHitTest(x, y));
        }







        protected virtual bool ProcessLButtonDown(OlvListViewHitTestInfo hti)
        {

            if (hti.Item == null)
                return false;


            if (hti.HitTestLocation == HitTestLocation.Button)
            {
                Invalidate();

                return true;
            }


            if (hti.HitTestLocation != HitTestLocation.CheckBox)
                return false;


            if (!hti.Item.Enabled)
                return true;


            if (hti.Column != null && hti.Column.Index > 0)
            {
                if (hti.Column.IsEditable && hti.Item.Enabled)
                    ToggleSubItemCheckBox(hti.RowObject, hti.Column);
                return true;
            }


            ToggleCheckObject(hti.RowObject);



            if (hti.Item.Selected)
            {
                CheckState? state = GetCheckState(hti.RowObject);
                if (state.HasValue)
                {
                    foreach (Object x in SelectedObjects)
                        SetObjectCheckedness(x, state.Value);
                }
            }

            return true;
        }






        protected virtual bool HandleLButtonUp(ref Message m)
        {
            if (MouseMoveHitTest == null)
                return false;

            int x = m.LParam.ToInt32() & 0xFFFF;
            int y = (m.LParam.ToInt32() >> 16) & 0xFFFF;


            if (MouseMoveHitTest.HitTestLocation == HitTestLocation.Button)
            {

                if (MouseMoveHitTest.Item.Enabled || MouseMoveHitTest.Column.EnableButtonWhenItemIsDisabled)
                {
                    string buttonText = MouseMoveHitTest.Column.GetStringValue(MouseMoveHitTest.RowObject);
                    if (!String.IsNullOrEmpty(buttonText))
                    {
                        Invalidate();
                        CellClickEventArgs args = new CellClickEventArgs();
                        BuildCellEvent(args, new Point(x, y), MouseMoveHitTest);
                        OnButtonClick(args);
                        return true;
                    }
                }
            }


            if (MouseMoveHitTest.HitTestLocation == HitTestLocation.GroupExpander)
            {
                if (TriggerGroupExpandCollapse(MouseMoveHitTest.Group))
                    return true;
            }

            if (IsVistaOrLater && HasCollapsibleGroups)
                base.DefWndProc(ref m);

            return false;
        }






        protected virtual bool TriggerGroupExpandCollapse(OLVGroup group)
        {
            GroupExpandingCollapsingEventArgs args = new GroupExpandingCollapsingEventArgs(group);
            OnGroupExpandingCollapsing(args);
            return args.Canceled;
        }






        protected virtual bool HandleRButtonDown(ref Message m)
        {
            int x = m.LParam.ToInt32() & 0xFFFF;
            int y = (m.LParam.ToInt32() >> 16) & 0xFFFF;

            return ProcessRButtonDown(OlvHitTest(x, y));
        }







        protected virtual bool ProcessRButtonDown(OlvListViewHitTestInfo hti)
        {
            if (hti.Item == null)
                return false;


            return (hti.HitTestLocation == HitTestLocation.CheckBox);
        }






        protected virtual bool HandleLButtonDoubleClick(ref Message m)
        {
            int x = m.LParam.ToInt32() & 0xFFFF;
            int y = (m.LParam.ToInt32() >> 16) & 0xFFFF;

            return ProcessLButtonDoubleClick(OlvHitTest(x, y));
        }







        protected virtual bool ProcessLButtonDoubleClick(OlvListViewHitTestInfo hti)
        {


            return (hti.HitTestLocation == HitTestLocation.CheckBox);
        }






        protected virtual bool HandleRButtonDoubleClick(ref Message m)
        {
            int x = m.LParam.ToInt32() & 0xFFFF;
            int y = (m.LParam.ToInt32() >> 16) & 0xFFFF;

            return ProcessRButtonDoubleClick(OlvHitTest(x, y));
        }







        protected virtual bool ProcessRButtonDoubleClick(OlvListViewHitTestInfo hti)
        {


            return (hti.HitTestLocation == HitTestLocation.CheckBox);
        }






        protected virtual bool HandleMouseMove(ref Message m)
        {






            return false;
        }








        protected virtual bool HandleReflectNotify(ref Message m)
        {
            const int NM_CLICK = -2;
            const int NM_DBLCLK = -3;
            const int NM_RDBLCLK = -6;
            const int NM_CUSTOMDRAW = -12;
            const int NM_RELEASEDCAPTURE = -16;
            const int LVN_FIRST = -100;
            const int LVN_ITEMCHANGED = LVN_FIRST - 1;
            const int LVN_ITEMCHANGING = LVN_FIRST - 0;
            const int LVN_HOTTRACK = LVN_FIRST - 21;
            const int LVN_MARQUEEBEGIN = LVN_FIRST - 56;
            const int LVN_GETINFOTIP = LVN_FIRST - 58;
            const int LVN_GETDISPINFO = LVN_FIRST - 77;
            const int LVN_BEGINSCROLL = LVN_FIRST - 80;
            const int LVN_ENDSCROLL = LVN_FIRST - 81;
            const int LVN_LINKCLICK = LVN_FIRST - 84;
            const int LVN_GROUPINFO = LVN_FIRST - 88;
            const int LVIF_STATE = 8;

            const int LVIS_SELECTED = 2;

            bool isMsgHandled = false;



            NativeMethods.NMHDR nmhdr = (NativeMethods.NMHDR)m.GetLParam(typeof(NativeMethods.NMHDR));


            switch (nmhdr.code)
            {
                case NM_CLICK:










                    skipNextHitTest = true;
                    break;

                case LVN_BEGINSCROLL:

                    isMsgHandled = HandleBeginScroll(ref m);
                    break;

                case LVN_ENDSCROLL:
                    isMsgHandled = HandleEndScroll(ref m);
                    break;

                case LVN_LINKCLICK:
                    isMsgHandled = HandleLinkClick(ref m);
                    break;

                case LVN_MARQUEEBEGIN:

                    isMarqueSelecting = true;
                    break;

                case LVN_GETINFOTIP:


                    NativeMethods.NMLVGETINFOTIP nmGetInfoTip = (NativeMethods.NMLVGETINFOTIP)m.GetLParam(typeof(NativeMethods.NMLVGETINFOTIP));
                    isMsgHandled = nmGetInfoTip.iItem >= GetItemCount();
                    break;

                case NM_RELEASEDCAPTURE:

                    isMarqueSelecting = false;
                    Invalidate();
                    break;

                case NM_CUSTOMDRAW:

                    isMsgHandled = HandleCustomDraw(ref m);
                    break;

                case NM_DBLCLK:


                    if (CheckBoxes)
                    {





                        nmhdr.code = NM_RDBLCLK;
                        Marshal.StructureToPtr(nmhdr, m.LParam, false);
                    }
                    break;

                case LVN_ITEMCHANGED:

                    NativeMethods.NMLISTVIEW nmlistviewPtr2 = (NativeMethods.NMLISTVIEW)m.GetLParam(typeof(NativeMethods.NMLISTVIEW));
                    if ((nmlistviewPtr2.uChanged & LVIF_STATE) != 0)
                    {
                        CheckState currentValue = CalculateCheckState(nmlistviewPtr2.uOldState);
                        CheckState newCheckValue = CalculateCheckState(nmlistviewPtr2.uNewState);
                        if (currentValue != newCheckValue)
                        {


                            nmlistviewPtr2.uOldState &= 0x0FFF;
                            nmlistviewPtr2.uNewState &= 0x0FFF;
                            Marshal.StructureToPtr(nmlistviewPtr2, m.LParam, false);
                        }
                        else
                        {
                            bool isSelected = (nmlistviewPtr2.uNewState & LVIS_SELECTED) == LVIS_SELECTED;

                            if (isSelected)
                            {

                                bool isShiftDown = (ModifierKeys & Keys.Shift) == Keys.Shift;



                                if (nmlistviewPtr2.iItem == -1 || isShiftDown)
                                {
                                    Stopwatch sw = Stopwatch.StartNew();
                                    foreach (object disabledModel in DisabledObjects)
                                    {
                                        int modelIndex = IndexOf(disabledModel);
                                        if (modelIndex >= 0)
                                            NativeMethods.DeselectOneItem(this, modelIndex);
                                    }
                                    Debug.WriteLine(String.Format("PERF - Deselecting took {0}ms / {1} ticks", sw.ElapsedMilliseconds, sw.ElapsedTicks));
                                }
                                else
                                {

                                    OLVListItem olvi = GetItem(nmlistviewPtr2.iItem);
                                    if (olvi != null && !olvi.Enabled)
                                        NativeMethods.DeselectOneItem(this, nmlistviewPtr2.iItem);
                                }
                            }
                        }
                    }
                    break;

                case LVN_ITEMCHANGING:

                    NativeMethods.NMLISTVIEW nmlistviewPtr = (NativeMethods.NMLISTVIEW)m.GetLParam(typeof(NativeMethods.NMLISTVIEW));
                    if ((nmlistviewPtr.uChanged & LVIF_STATE) != 0)
                    {
                        CheckState currentValue = CalculateCheckState(nmlistviewPtr.uOldState);
                        CheckState newCheckValue = CalculateCheckState(nmlistviewPtr.uNewState);

                        if (currentValue != newCheckValue)
                        {


                            nmlistviewPtr.uChanged &= ~LVIF_STATE;
                            Marshal.StructureToPtr(nmlistviewPtr, m.LParam, false);
                        }
                    }
                    break;

                case LVN_HOTTRACK:
                    break;

                case LVN_GETDISPINFO:
                    break;

                case LVN_GROUPINFO:

                    isMsgHandled = HandleGroupInfo(ref m);
                    break;




            }

            return isMsgHandled;
        }
        private bool skipNextHitTest;

        private CheckState CalculateCheckState(int state)
        {
            switch ((state & 0xf000) >> 12)
            {
                case 1:
                    return CheckState.Unchecked;
                case 2:
                    return CheckState.Checked;
                case 3:
                    return CheckState.Indeterminate;
                default:
                    return CheckState.Checked;
            }
        }






        protected bool HandleNotify(ref Message m)
        {
            bool isMsgHandled = false;

            const int NM_CUSTOMDRAW = -12;

            const int HDN_FIRST = (0 - 300);
            const int HDN_ITEMCHANGINGA = (HDN_FIRST - 0);
            const int HDN_ITEMCHANGINGW = (HDN_FIRST - 20);
            const int HDN_ITEMCLICKA = (HDN_FIRST - 2);
            const int HDN_ITEMCLICKW = (HDN_FIRST - 22);
            const int HDN_DIVIDERDBLCLICKA = (HDN_FIRST - 5);
            const int HDN_DIVIDERDBLCLICKW = (HDN_FIRST - 25);
            const int HDN_BEGINTRACKA = (HDN_FIRST - 6);
            const int HDN_BEGINTRACKW = (HDN_FIRST - 26);
            const int HDN_ENDTRACKA = (HDN_FIRST - 7);
            const int HDN_ENDTRACKW = (HDN_FIRST - 27);
            const int HDN_TRACKA = (HDN_FIRST - 8);
            const int HDN_TRACKW = (HDN_FIRST - 28);


            NativeMethods.NMHEADER nmheader = (NativeMethods.NMHEADER)m.GetLParam(typeof(NativeMethods.NMHEADER));


















            switch (nmheader.nhdr.code)
            {

                case NM_CUSTOMDRAW:
                    if (!OwnerDrawnHeader)
                        isMsgHandled = HeaderControl.HandleHeaderCustomDraw(ref m);
                    break;

                case HDN_ITEMCLICKA:
                case HDN_ITEMCLICKW:
                    if (!PossibleFinishCellEditing())
                    {
                        m.Result = (IntPtr)1;
                        isMsgHandled = true;
                    }
                    break;

                case HDN_DIVIDERDBLCLICKA:
                case HDN_DIVIDERDBLCLICKW:
                case HDN_BEGINTRACKA:
                case HDN_BEGINTRACKW:
                    if (!PossibleFinishCellEditing())
                    {
                        m.Result = (IntPtr)1;
                        isMsgHandled = true;
                        break;
                    }
                    if (nmheader.iItem >= 0 && nmheader.iItem < Columns.Count)
                    {
                        OLVColumn column = GetColumn(nmheader.iItem);

                        if (column.FillsFreeSpace)
                        {
                            m.Result = (IntPtr)1;
                            isMsgHandled = true;
                        }
                    }
                    break;
                case HDN_ENDTRACKA:
                case HDN_ENDTRACKW:


                    break;
                case HDN_TRACKA:
                case HDN_TRACKW:
                    if (nmheader.iItem >= 0 && nmheader.iItem < Columns.Count)
                    {
                        NativeMethods.HDITEM hditem = (NativeMethods.HDITEM)Marshal.PtrToStructure(nmheader.pHDITEM, typeof(NativeMethods.HDITEM));
                        OLVColumn column = GetColumn(nmheader.iItem);
                        if (hditem.cxy < column.MinimumWidth)
                            hditem.cxy = column.MinimumWidth;
                        else if (column.MaximumWidth != -1 && hditem.cxy > column.MaximumWidth)
                            hditem.cxy = column.MaximumWidth;
                        Marshal.StructureToPtr(hditem, nmheader.pHDITEM, false);
                    }
                    break;

                case HDN_ITEMCHANGINGA:
                case HDN_ITEMCHANGINGW:
                    nmheader = (NativeMethods.NMHEADER)m.GetLParam(typeof(NativeMethods.NMHEADER));
                    if (nmheader.iItem >= 0 && nmheader.iItem < Columns.Count)
                    {
                        NativeMethods.HDITEM hditem = (NativeMethods.HDITEM)Marshal.PtrToStructure(nmheader.pHDITEM, typeof(NativeMethods.HDITEM));
                        OLVColumn column = GetColumn(nmheader.iItem);

                        if ((hditem.mask & 1) == 1)
                        {
                            if (hditem.cxy < column.MinimumWidth ||
                                (column.MaximumWidth != -1 && hditem.cxy > column.MaximumWidth))
                            {
                                m.Result = (IntPtr)1;
                                isMsgHandled = true;
                            }
                        }
                    }
                    break;

                case ToolTipControl.TTN_SHOW:

                    if (CellToolTip.Handle == nmheader.nhdr.hwndFrom)
                        isMsgHandled = CellToolTip.HandleShow(ref m);
                    break;

                case ToolTipControl.TTN_POP:

                    if (CellToolTip.Handle == nmheader.nhdr.hwndFrom)
                        isMsgHandled = CellToolTip.HandlePop(ref m);
                    break;

                case ToolTipControl.TTN_GETDISPINFO:

                    if (CellToolTip.Handle == nmheader.nhdr.hwndFrom)
                        isMsgHandled = CellToolTip.HandleGetDispInfo(ref m);
                    break;




            }

            return isMsgHandled;
        }




        protected virtual void CreateCellToolTip()
        {
            cellToolTip = new ToolTipControl();
            cellToolTip.AssignHandle(NativeMethods.GetTooltipControl(this));
            cellToolTip.Showing += new EventHandler<ToolTipShowingEventArgs>(HandleCellToolTipShowing);
            cellToolTip.SetMaxWidth();
            NativeMethods.MakeTopMost(cellToolTip);
        }





        protected virtual void UpdateCellToolTipHandle()
        {
            if (cellToolTip != null && cellToolTip.Handle == IntPtr.Zero)
                cellToolTip.AssignHandle(NativeMethods.GetTooltipControl(this));
        }






        protected virtual bool HandlePaint(ref Message m)
        {




            isInWmPaintEvent = true;
            shouldDoCustomDrawing = true;
            prePaintLevel = 0;

            ShowOverlays();

            HandlePrePaint();
            base.WndProc(ref m);
            HandlePostPaint();
            isInWmPaintEvent = false;

            return true;
        }
        private int prePaintLevel;




        protected virtual void HandlePrePaint()
        {













        }




        protected virtual void HandlePostPaint()
        {

        }






        protected virtual bool HandleWindowPosChanging(ref Message m)
        {
            const int SWP_NOSIZE = 1;

            NativeMethods.WINDOWPOS pos = (NativeMethods.WINDOWPOS)m.GetLParam(typeof(NativeMethods.WINDOWPOS));
            if ((pos.flags & SWP_NOSIZE) == 0)
            {
                if (pos.cx < Bounds.Width)

                    ResizeFreeSpaceFillingColumns(pos.cx - (Bounds.Width - ClientSize.Width));
            }

            return false;
        }

        #endregion

        #region Column header clicking, column hiding and resizing





        protected virtual bool HandleHeaderRightClick(int columnIndex)
        {
            ColumnClickEventArgs eventArgs = new ColumnClickEventArgs(columnIndex);
            OnColumnRightClick(eventArgs);



            return ShowHeaderRightClickMenu(columnIndex, Cursor.Position);
        }








        protected virtual bool ShowHeaderRightClickMenu(int columnIndex, Point pt)
        {
            ToolStripDropDown m = MakeHeaderRightClickMenu(columnIndex);
            if (m.Items.Count > 0)
            {
                m.Show(pt);
                return true;
            }

            return false;
        }








        protected virtual ToolStripDropDown MakeHeaderRightClickMenu(int columnIndex)
        {
            ToolStripDropDown m = new ContextMenuStrip();

            if (columnIndex >= 0 && UseFiltering && ShowFilterMenuOnRightClick)
                m = MakeFilteringMenu(m, columnIndex);

            if (columnIndex >= 0 && ShowCommandMenuOnRightClick)
                m = MakeColumnCommandMenu(m, columnIndex);

            if (SelectColumnsOnRightClickBehaviour != ColumnSelectBehaviour.None)
            {
                m = MakeColumnSelectMenu(m);
            }

            return m;
        }





        [Obsolete("Use HandleHeaderRightClick(int) instead")]
        protected virtual bool HandleHeaderRightClick()
        {
            return false;
        }






        [Obsolete("Use ShowHeaderRightClickMenu instead")]
        protected virtual void ShowColumnSelectMenu(Point pt)
        {
            ToolStripDropDown m = MakeColumnSelectMenu(new ContextMenuStrip());
            m.Show(pt);
        }







        [Obsolete("Use ShowHeaderRightClickMenu instead")]
        protected virtual void ShowColumnCommandMenu(int columnIndex, Point pt)
        {
            ToolStripDropDown m = MakeColumnCommandMenu(new ContextMenuStrip(), columnIndex);
            if (SelectColumnsOnRightClick)
            {
                if (m.Items.Count > 0)
                    m.Items.Add(new ToolStripSeparator());
                MakeColumnSelectMenu(m);
            }
            m.Show(pt);
        }




        [Category("Labels - ObjectListView"), DefaultValue("Sort ascending by '{0}'"), Localizable(true)]
        public string MenuLabelSortAscending
        {
            get { return menuLabelSortAscending; }
            set { menuLabelSortAscending = value; }
        }
        private string menuLabelSortAscending = "Sort ascending by '{0}'";




        [Category("Labels - ObjectListView"), DefaultValue("Sort descending by '{0}'"), Localizable(true)]
        public string MenuLabelSortDescending
        {
            get { return menuLabelSortDescending; }
            set { menuLabelSortDescending = value; }
        }
        private string menuLabelSortDescending = "Sort descending by '{0}'";




        [Category("Labels - ObjectListView"), DefaultValue("Group by '{0}'"), Localizable(true)]
        public string MenuLabelGroupBy
        {
            get { return menuLabelGroupBy; }
            set { menuLabelGroupBy = value; }
        }
        private string menuLabelGroupBy = "Group by '{0}'";




        [Category("Labels - ObjectListView"), DefaultValue("Lock grouping on '{0}'"), Localizable(true)]
        public string MenuLabelLockGroupingOn
        {
            get { return menuLabelLockGroupingOn; }
            set { menuLabelLockGroupingOn = value; }
        }
        private string menuLabelLockGroupingOn = "Lock grouping on '{0}'";




        [Category("Labels - ObjectListView"), DefaultValue("Unlock grouping from '{0}'"), Localizable(true)]
        public string MenuLabelUnlockGroupingOn
        {
            get { return menuLabelUnlockGroupingOn; }
            set { menuLabelUnlockGroupingOn = value; }
        }
        private string menuLabelUnlockGroupingOn = "Unlock grouping from '{0}'";




        [Category("Labels - ObjectListView"), DefaultValue("Turn off groups"), Localizable(true)]
        public string MenuLabelTurnOffGroups
        {
            get { return menuLabelTurnOffGroups; }
            set { menuLabelTurnOffGroups = value; }
        }
        private string menuLabelTurnOffGroups = "Turn off groups";




        [Category("Labels - ObjectListView"), DefaultValue("Unsort"), Localizable(true)]
        public string MenuLabelUnsort
        {
            get { return menuLabelUnsort; }
            set { menuLabelUnsort = value; }
        }
        private string menuLabelUnsort = "Unsort";




        [Category("Labels - ObjectListView"), DefaultValue("Columns"), Localizable(true)]
        public string MenuLabelColumns
        {
            get { return menuLabelColumns; }
            set { menuLabelColumns = value; }
        }
        private string menuLabelColumns = "Columns";




        [Category("Labels - ObjectListView"), DefaultValue("Select Columns..."), Localizable(true)]
        public string MenuLabelSelectColumns
        {
            get { return menuLabelSelectColumns; }
            set { menuLabelSelectColumns = value; }
        }
        private string menuLabelSelectColumns = "Select Columns...";




        public static Bitmap SortAscendingImage = Properties.Resources.SortAscending;




        public static Bitmap SortDescendingImage = Properties.Resources.SortDescending;







        public virtual ToolStripDropDown MakeColumnCommandMenu(ToolStripDropDown strip, int columnIndex)
        {
            OLVColumn column = GetColumn(columnIndex);
            if (column == null)
                return strip;

            if (strip.Items.Count > 0)
                strip.Items.Add(new ToolStripSeparator());

            string label = String.Format(MenuLabelSortAscending, column.Text);
            if (column.Sortable && !String.IsNullOrEmpty(label))
            {
                strip.Items.Add(label, SortAscendingImage, (EventHandler)delegate (object sender, EventArgs args)
                {
                    Sort(column, SortOrder.Ascending);
                });
            }
            label = String.Format(MenuLabelSortDescending, column.Text);
            if (column.Sortable && !String.IsNullOrEmpty(label))
            {
                strip.Items.Add(label, SortDescendingImage, (EventHandler)delegate (object sender, EventArgs args)
                {
                    Sort(column, SortOrder.Descending);
                });
            }
            if (CanShowGroups)
            {
                label = String.Format(MenuLabelGroupBy, column.Text);
                if (column.Groupable && !String.IsNullOrEmpty(label))
                {
                    strip.Items.Add(label, null, (EventHandler)delegate (object sender, EventArgs args)
                    {
                        ShowGroups = true;
                        PrimarySortColumn = column;
                        PrimarySortOrder = SortOrder.Ascending;
                        BuildList();
                    });
                }
            }
            if (ShowGroups)
            {
                if (AlwaysGroupByColumn == column)
                {
                    label = String.Format(MenuLabelUnlockGroupingOn, column.Text);
                    if (!String.IsNullOrEmpty(label))
                    {
                        strip.Items.Add(label, null, (EventHandler)delegate (object sender, EventArgs args)
                        {
                            AlwaysGroupByColumn = null;
                            AlwaysGroupBySortOrder = SortOrder.None;
                            BuildList();
                        });
                    }
                }
                else
                {
                    label = String.Format(MenuLabelLockGroupingOn, column.Text);
                    if (column.Groupable && !String.IsNullOrEmpty(label))
                    {
                        strip.Items.Add(label, null, (EventHandler)delegate (object sender, EventArgs args)
                        {
                            ShowGroups = true;
                            AlwaysGroupByColumn = column;
                            AlwaysGroupBySortOrder = SortOrder.Ascending;
                            BuildList();
                        });
                    }
                }
                label = String.Format(MenuLabelTurnOffGroups, column.Text);
                if (!String.IsNullOrEmpty(label))
                {
                    strip.Items.Add(label, null, (EventHandler)delegate (object sender, EventArgs args)
                    {
                        ShowGroups = false;
                        BuildList();
                    });
                }
            }
            else
            {
                label = String.Format(MenuLabelUnsort, column.Text);
                if (column.Sortable && !String.IsNullOrEmpty(label) && PrimarySortOrder != SortOrder.None)
                {
                    strip.Items.Add(label, null, (EventHandler)delegate (object sender, EventArgs args)
                    {
                        Unsort();
                    });
                }
            }

            return strip;
        }






        public virtual ToolStripDropDown MakeColumnSelectMenu(ToolStripDropDown strip)
        {

            Debug.Assert(SelectColumnsOnRightClickBehaviour != ColumnSelectBehaviour.None);


            if (strip.Items.Count > 0 && (!(strip.Items[strip.Items.Count - 1] is ToolStripSeparator)))
                strip.Items.Add(new ToolStripSeparator());

            if (AllColumns.Count > 0 && AllColumns[0].LastDisplayIndex == -1)
                RememberDisplayIndicies();

            if (SelectColumnsOnRightClickBehaviour == ColumnSelectBehaviour.ModelDialog)
            {
                strip.Items.Add(MenuLabelSelectColumns, null, delegate (object sender, EventArgs args)
                {
                    (new ColumnSelectionForm()).OpenOn(this);
                });
            }

            if (SelectColumnsOnRightClickBehaviour == ColumnSelectBehaviour.Submenu)
            {
                ToolStripMenuItem menu = new ToolStripMenuItem(MenuLabelColumns);
                menu.DropDownItemClicked += new ToolStripItemClickedEventHandler(ColumnSelectMenuItemClicked);
                strip.Items.Add(menu);
                AddItemsToColumnSelectMenu(menu.DropDownItems);
            }

            if (SelectColumnsOnRightClickBehaviour == ColumnSelectBehaviour.InlineMenu)
            {
                strip.ItemClicked += new ToolStripItemClickedEventHandler(ColumnSelectMenuItemClicked);
                strip.Closing += new ToolStripDropDownClosingEventHandler(ColumnSelectMenuClosing);
                AddItemsToColumnSelectMenu(strip.Items);
            }

            return strip;
        }






        protected void AddItemsToColumnSelectMenu(ToolStripItemCollection items)
        {


            List<OLVColumn> columns = new List<OLVColumn>(AllColumns);
            columns.Sort(delegate (OLVColumn x, OLVColumn y) { return (x.LastDisplayIndex - y.LastDisplayIndex); });


            foreach (OLVColumn col in columns)
            {
                ToolStripMenuItem mi = new ToolStripMenuItem(col.Text);
                mi.Checked = col.IsVisible;
                mi.Tag = col;



                mi.Enabled = !col.IsVisible || col.CanBeHidden;
                items.Add(mi);
            }
        }

        private void ColumnSelectMenuItemClicked(object sender, ToolStripItemClickedEventArgs e)
        {
            contextMenuStaysOpen = false;
            if (e.ClickedItem is not ToolStripMenuItem menuItemClicked)
                return;
            if (menuItemClicked.Tag is not OLVColumn col)
                return;
            menuItemClicked.Checked = !menuItemClicked.Checked;
            col.IsVisible = menuItemClicked.Checked;
            contextMenuStaysOpen = SelectColumnsMenuStaysOpen;
            BeginInvoke(new MethodInvoker(RebuildColumns));
        }
        private bool contextMenuStaysOpen;

        private void ColumnSelectMenuClosing(object sender, ToolStripDropDownClosingEventArgs e)
        {
            e.Cancel = contextMenuStaysOpen && e.CloseReason == ToolStripDropDownCloseReason.ItemClicked;
            contextMenuStaysOpen = false;
        }







        public virtual ToolStripDropDown MakeFilteringMenu(ToolStripDropDown strip, int columnIndex)
        {
            OLVColumn column = GetColumn(columnIndex);
            if (column == null)
                return strip;

            FilterMenuBuilder strategy = FilterMenuBuildStrategy;
            if (strategy == null)
                return strip;

            return strategy.MakeFilterMenu(strip, this, column);
        }





        protected override void OnColumnReordered(ColumnReorderedEventArgs e)
        {
            base.OnColumnReordered(e);





            BeginInvoke(new MethodInvoker(RememberDisplayIndicies));
        }

        private void RememberDisplayIndicies()
        {

            foreach (OLVColumn x in AllColumns)
                x.LastDisplayIndex = x.DisplayIndex;
        }






        protected virtual void HandleColumnWidthChanging(object sender, ColumnWidthChangingEventArgs e)
        {
            if (UpdateSpaceFillingColumnsWhenDraggingColumnDivider && !GetColumn(e.ColumnIndex).FillsFreeSpace)
            {


                int oldWidth = GetColumn(e.ColumnIndex).Width;
                if (e.NewWidth > oldWidth)
                    ResizeFreeSpaceFillingColumns(ClientSize.Width - (e.NewWidth - oldWidth));
                else
                    ResizeFreeSpaceFillingColumns();
            }
        }






        protected virtual void HandleColumnWidthChanged(object sender, ColumnWidthChangedEventArgs e)
        {
            if (!GetColumn(e.ColumnIndex).FillsFreeSpace)
                ResizeFreeSpaceFillingColumns();
        }






        protected virtual void HandleLayout(object sender, LayoutEventArgs e)
        {


            if (!hasResizeColumnsHandler)
            {
                hasResizeColumnsHandler = true;
                RunWhenIdle(HandleApplicationIdleResizeColumns);
            }
        }

        private void RunWhenIdle(EventHandler eventHandler)
        {
            Application.Idle += eventHandler;
            if (!CanUseApplicationIdle)
            {
                SynchronizationContext.Current.Post(delegate (object x) { Application.RaiseIdle(EventArgs.Empty); }, null);
            }
        }




        protected virtual void ResizeFreeSpaceFillingColumns()
        {
            ResizeFreeSpaceFillingColumns(ClientSize.Width);
        }




        protected virtual void ResizeFreeSpaceFillingColumns(int freeSpace)
        {

            if (DesignMode)
                return;

            if (Frozen)
                return;


            int totalProportion = 0;
            List<OLVColumn> spaceFillingColumns = new List<OLVColumn>();
            for (int i = 0; i < Columns.Count; i++)
            {
                OLVColumn col = GetColumn(i);
                if (col.FillsFreeSpace)
                {
                    spaceFillingColumns.Add(col);
                    totalProportion += col.FreeSpaceProportion;
                }
                else
                    freeSpace -= col.Width;
            }
            freeSpace = Math.Max(0, freeSpace);



            foreach (OLVColumn col in spaceFillingColumns.ToArray())
            {
                int newWidth = (freeSpace * col.FreeSpaceProportion) / totalProportion;

                if (col.MinimumWidth != -1 && newWidth < col.MinimumWidth)
                    newWidth = col.MinimumWidth;
                else if (col.MaximumWidth != -1 && newWidth > col.MaximumWidth)
                    newWidth = col.MaximumWidth;
                else
                    newWidth = 0;

                if (newWidth > 0)
                {
                    col.Width = newWidth;
                    freeSpace -= newWidth;
                    totalProportion -= col.FreeSpaceProportion;
                    spaceFillingColumns.Remove(col);
                }
            }


            foreach (OLVColumn col in spaceFillingColumns)
            {
                col.Width = (freeSpace * col.FreeSpaceProportion) / totalProportion;
            }
        }

        #endregion

        #region Checkboxes




        public virtual void CheckAll()
        {
            CheckedObjects = EnumerableToArray(Objects, false);
        }







        public virtual void CheckHeaderCheckBox(OLVColumn column)
        {
            if (column == null)
                return;

            ChangeHeaderCheckBoxState(column, CheckState.Checked);
        }





        public virtual void CheckIndeterminateHeaderCheckBox(OLVColumn column)
        {
            if (column == null)
                return;

            ChangeHeaderCheckBoxState(column, CheckState.Indeterminate);
        }





        public virtual void CheckIndeterminateObject(object modelObject)
        {
            SetObjectCheckedness(modelObject, CheckState.Indeterminate);
        }





        public virtual void CheckObject(object modelObject)
        {
            SetObjectCheckedness(modelObject, CheckState.Checked);
        }





        public virtual void CheckObjects(IEnumerable modelObjects)
        {
            foreach (object model in modelObjects)
                CheckObject(model);
        }






        public virtual void CheckSubItem(object rowObject, OLVColumn column)
        {
            if (column == null || rowObject == null || !column.CheckBoxes)
                return;

            column.PutCheckState(rowObject, CheckState.Checked);
            RefreshObject(rowObject);
        }






        public virtual void CheckIndeterminateSubItem(object rowObject, OLVColumn column)
        {
            if (column == null || rowObject == null || !column.CheckBoxes)
                return;

            column.PutCheckState(rowObject, CheckState.Indeterminate);
            RefreshObject(rowObject);
        }







        public virtual bool IsChecked(object modelObject)
        {
            return GetCheckState(modelObject) == CheckState.Checked;
        }







        public virtual bool IsCheckedIndeterminate(object modelObject)
        {
            return GetCheckState(modelObject) == CheckState.Indeterminate;
        }






        public virtual bool IsSubItemChecked(object rowObject, OLVColumn column)
        {
            if (column == null || rowObject == null || !column.CheckBoxes)
                return false;
            return (column.GetCheckState(rowObject) == CheckState.Checked);
        }







        protected virtual CheckState? GetCheckState(Object modelObject)
        {
            if (CheckStateGetter != null)
                return CheckStateGetter(modelObject);
            return PersistentCheckBoxes ? GetPersistentCheckState(modelObject) : (CheckState?)null;
        }









        protected virtual CheckState PutCheckState(Object modelObject, CheckState state)
        {
            if (CheckStatePutter != null)
                return CheckStatePutter(modelObject, state);
            return PersistentCheckBoxes ? SetPersistentCheckState(modelObject, state) : state;
        }










        protected virtual bool SetObjectCheckedness(object modelObject, CheckState state)
        {

            if (GetCheckState(modelObject) == state)
                return false;

            OLVListItem olvi = ModelToItem(modelObject);


            if (olvi == null)
            {
                PutCheckState(modelObject, state);
                return true;
            }


            ItemCheckEventArgs ice = new ItemCheckEventArgs(olvi.Index, state, olvi.CheckState);
            OnItemCheck(ice);
            if (ice.NewValue == olvi.CheckState)
                return false;

            olvi.CheckState = PutCheckState(modelObject, state);
            RefreshItem(olvi);


            OnItemChecked(new ItemCheckedEventArgs(olvi));
            return true;
        }








        public virtual void ToggleCheckObject(object modelObject)
        {
            OLVListItem olvi = ModelToItem(modelObject);
            if (olvi == null)
                return;

            CheckState newState = CheckState.Checked;

            if (olvi.CheckState == CheckState.Checked)
            {
                newState = TriStateCheckBoxes ? CheckState.Indeterminate : CheckState.Unchecked;
            }
            else
            {
                if (olvi.CheckState == CheckState.Indeterminate && TriStateCheckBoxes)
                    newState = CheckState.Unchecked;
            }
            SetObjectCheckedness(modelObject, newState);
        }






        public virtual void ToggleHeaderCheckBox(OLVColumn column)
        {
            if (column == null)
                return;

            CheckState newState = CalculateToggledCheckState(column.HeaderCheckState, column.HeaderTriStateCheckBox, column.HeaderCheckBoxDisabled);
            ChangeHeaderCheckBoxState(column, newState);
        }

        private void ChangeHeaderCheckBoxState(OLVColumn column, CheckState newState)
        {

            HeaderCheckBoxChangingEventArgs args = new HeaderCheckBoxChangingEventArgs();
            args.Column = column;
            args.NewCheckState = newState;

            OnHeaderCheckBoxChanging(args);
            if (args.Cancel || column.HeaderCheckState == args.NewCheckState)
                return;

            Stopwatch sw = Stopwatch.StartNew();

            column.HeaderCheckState = args.NewCheckState;
            HeaderControl.Invalidate(column);

            if (column.HeaderCheckBoxUpdatesRowCheckBoxes)
            {
                if (column.Index == 0)
                    UpdateAllPrimaryCheckBoxes(column);
                else
                    UpdateAllSubItemCheckBoxes(column);
            }

            Debug.WriteLine(String.Format("PERF - Changing row checkboxes on {2} objects took {0}ms / {1} ticks", sw.ElapsedMilliseconds, sw.ElapsedTicks, GetItemCount()));
        }

        private void UpdateAllPrimaryCheckBoxes(OLVColumn column)
        {
            if (!CheckBoxes || column.HeaderCheckState == CheckState.Indeterminate)
                return;

            if (column.HeaderCheckState == CheckState.Checked)
                CheckAll();
            else
                UncheckAll();
        }

        private void UpdateAllSubItemCheckBoxes(OLVColumn column)
        {
            if (!column.CheckBoxes || column.HeaderCheckState == CheckState.Indeterminate)
                return;

            foreach (object model in Objects)
                column.PutCheckState(model, column.HeaderCheckState);
            BuildList(true);
        }






        public virtual void ToggleSubItemCheckBox(object rowObject, OLVColumn column)
        {
            CheckState currentState = column.GetCheckState(rowObject);
            CheckState newState = CalculateToggledCheckState(currentState, column.TriStateCheckBoxes, false);

            SubItemCheckingEventArgs args = new SubItemCheckingEventArgs(column, ModelToItem(rowObject), column.Index, currentState, newState);
            OnSubItemChecking(args);
            if (args.Canceled)
                return;

            switch (args.NewValue)
            {
                case CheckState.Checked:
                    CheckSubItem(rowObject, column);
                    break;
                case CheckState.Indeterminate:
                    CheckIndeterminateSubItem(rowObject, column);
                    break;
                case CheckState.Unchecked:
                    UncheckSubItem(rowObject, column);
                    break;
            }
        }




        public virtual void UncheckAll()
        {
            CheckedObjects = null;
        }





        public virtual void UncheckObject(object modelObject)
        {
            SetObjectCheckedness(modelObject, CheckState.Unchecked);
        }





        public virtual void UncheckObjects(IEnumerable modelObjects)
        {
            foreach (object model in modelObjects)
                UncheckObject(model);
        }





        public virtual void UncheckHeaderCheckBox(OLVColumn column)
        {
            if (column == null)
                return;

            ChangeHeaderCheckBoxState(column, CheckState.Unchecked);
        }






        public virtual void UncheckSubItem(object rowObject, OLVColumn column)
        {
            if (column == null || rowObject == null || !column.CheckBoxes)
                return;

            column.PutCheckState(rowObject, CheckState.Unchecked);
            RefreshObject(rowObject);
        }

        #endregion

        #region OLV accessing






        public virtual OLVColumn GetColumn(int index)
        {
            return (OLVColumn)Columns[index];
        }






        public virtual OLVColumn GetColumn(string name)
        {
            foreach (ColumnHeader column in Columns)
            {
                if (column.Text == name)
                    return (OLVColumn)column;
            }
            return null;
        }







        public virtual List<OLVColumn> GetFilteredColumns(View view)
        {





            int index = 0;
            return AllColumns.FindAll(delegate (OLVColumn x)
            {
                return (index++ == 0) || x.IsVisible;
            });
        }






        public virtual int GetItemCount()
        {
            return Items.Count;
        }






        public virtual OLVListItem GetItem(int index)
        {
            if (index < 0 || index >= GetItemCount())
                return null;

            return (OLVListItem)Items[index];
        }






        public virtual object GetModelObject(int index)
        {
            OLVListItem item = GetItem(index);
            return item == null ? null : item.RowObject;
        }








        public virtual OLVListItem GetItemAt(int x, int y, out OLVColumn hitColumn)
        {
            hitColumn = null;
            ListViewHitTestInfo info = HitTest(x, y);
            if (info.Item == null)
                return null;

            if (info.SubItem != null)
            {
                int subItemIndex = info.Item.SubItems.IndexOf(info.SubItem);
                hitColumn = GetColumn(subItemIndex);
            }

            return (OLVListItem)info.Item;
        }







        public virtual OLVListSubItem GetSubItem(int index, int columnIndex)
        {
            OLVListItem olvi = GetItem(index);
            return olvi == null ? null : olvi.GetSubItem(columnIndex);
        }

        #endregion

        #region Object manipulation













        public virtual void EnsureGroupVisible(ListViewGroup lvg)
        {
            if (!ShowGroups || lvg == null)
                return;

            int groupIndex = Groups.IndexOf(lvg);
            if (groupIndex <= 0)
            {

                int delta = 0 - NativeMethods.GetScrollPosition(this, false);
                NativeMethods.Scroll(this, 0, delta);
            }
            else
            {

                ListViewGroup previousGroup = Groups[groupIndex - 1];
                ListViewItem lastItemInGroup = previousGroup.Items[previousGroup.Items.Count - 1];
                Rectangle r = GetItemRect(lastItemInGroup.Index);



                int delta = r.Y + r.Height / 2;
                NativeMethods.Scroll(this, 0, delta);
            }
        }





        public virtual void EnsureModelVisible(Object modelObject)
        {
            int index = IndexOf(modelObject);
            if (index >= 0)
                EnsureVisible(index);
        }





        [Obsolete("Use SelectedObject property instead of this method")]
        public virtual object GetSelectedObject()
        {
            return SelectedObject;
        }





        [Obsolete("Use SelectedObjects property instead of this method")]
        public virtual ArrayList GetSelectedObjects()
        {
            return EnumerableToArray(SelectedObjects, false);
        }







        [Obsolete("Use CheckedObject property instead of this method")]
        public virtual object GetCheckedObject()
        {
            return CheckedObject;
        }





        [Obsolete("Use CheckedObjects property instead of this method")]
        public virtual ArrayList GetCheckedObjects()
        {
            return EnumerableToArray(CheckedObjects, false);
        }






        public virtual int IndexOf(Object modelObject)
        {
            for (int i = 0; i < GetItemCount(); i++)
            {
                if (GetModelObject(i).Equals(modelObject))
                    return i;
            }
            return -1;
        }






        public virtual void RefreshItem(OLVListItem olvi)
        {
            olvi.UseItemStyleForSubItems = true;
            olvi.SubItems.Clear();
            FillInValues(olvi, olvi.RowObject);
            PostProcessOneRow(olvi.Index, GetDisplayOrderOfItemIndex(olvi), olvi);
        }



















        public virtual void RefreshObject(object modelObject)
        {
            RefreshObjects(new object[] { modelObject });
        }








        public virtual void RefreshObjects(IList modelObjects)
        {
            if (InvokeRequired)
            {
                Invoke((MethodInvoker)delegate { RefreshObjects(modelObjects); });
                return;
            }
            foreach (object modelObject in modelObjects)
            {
                OLVListItem olvi = ModelToItem(modelObject);
                if (olvi != null)
                {
                    ReplaceModel(olvi, modelObject);
                    RefreshItem(olvi);
                }
            }
        }

        private void ReplaceModel(OLVListItem olvi, object newModel)
        {
            if (ReferenceEquals(olvi.RowObject, newModel))
                return;

            TakeOwnershipOfObjects();
            ArrayList array = EnumerableToArray(Objects, false);
            int i = array.IndexOf(olvi.RowObject);
            if (i >= 0)
                array[i] = newModel;

            olvi.RowObject = newModel;
        }





        public virtual void RefreshSelectedObjects()
        {
            foreach (ListViewItem lvi in SelectedItems)
                RefreshItem((OLVListItem)lvi);
        }






        public virtual void SelectObject(object modelObject)
        {
            SelectObject(modelObject, false);
        }







        public virtual void SelectObject(object modelObject, bool setFocus)
        {
            OLVListItem olvi = ModelToItem(modelObject);
            if (olvi != null && olvi.Enabled)
            {
                olvi.Selected = true;
                if (setFocus)
                    olvi.Focused = true;
            }
        }





        public virtual void SelectObjects(IList modelObjects)
        {
            SelectedIndices.Clear();

            if (modelObjects == null)
                return;

            foreach (object modelObject in modelObjects)
            {
                OLVListItem olvi = ModelToItem(modelObject);
                if (olvi != null && olvi.Enabled)
                    olvi.Selected = true;
            }
        }

        #endregion

        #region Freezing/Suspending










        [Browsable(false),
         DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public virtual bool Frozen
        {
            get { return freezeCount > 0; }
            set
            {
                if (value)
                    Freeze();
                else if (freezeCount > 0)
                {
                    freezeCount = 1;
                    Unfreeze();
                }
            }
        }
        private int freezeCount;





        public virtual void Freeze()
        {
            if (freezeCount == 0)
                DoFreeze();

            freezeCount++;
            OnFreezing(new FreezeEventArgs(freezeCount));
        }






        public virtual void Unfreeze()
        {
            if (freezeCount <= 0)
                return;

            freezeCount--;
            if (freezeCount == 0)
                DoUnfreeze();

            OnFreezing(new FreezeEventArgs(freezeCount));
        }




        protected virtual void DoFreeze()
        {
            BeginUpdate();
        }




        protected virtual void DoUnfreeze()
        {
            EndUpdate();
            ResizeFreeSpaceFillingColumns();
            BuildList();
        }






        [Browsable(false),
        DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        protected bool SelectionEventsSuspended
        {
            get { return suspendSelectionEventCount > 0; }
        }







        protected void SuspendSelectionEvents()
        {
            suspendSelectionEventCount++;
        }




        protected void ResumeSelectionEvents()
        {
            Debug.Assert(SelectionEventsSuspended, "Mismatched called to ResumeSelectionEvents()");
            suspendSelectionEventCount--;
        }






        protected IDisposable SuspendSelectionEventsDuring()
        {
            return new SuspendSelectionDisposable(this);
        }





        private class SuspendSelectionDisposable : IDisposable
        {
            public SuspendSelectionDisposable(ObjectListView objectListView)
            {
                this.objectListView = objectListView;
                this.objectListView.SuspendSelectionEvents();
            }

            public void Dispose()
            {
                objectListView.ResumeSelectionEvents();
            }

            private readonly ObjectListView objectListView;
        }

        #endregion

        #region Column sorting




        public new void Sort()
        {
            Sort(PrimarySortColumn, PrimarySortOrder);
        }





        public virtual void Sort(string columnToSortName)
        {
            Sort(GetColumn(columnToSortName), PrimarySortOrder);
        }





        public virtual void Sort(int columnToSortIndex)
        {
            if (columnToSortIndex >= 0 && columnToSortIndex < Columns.Count)
                Sort(GetColumn(columnToSortIndex), PrimarySortOrder);
        }





        public virtual void Sort(OLVColumn columnToSort)
        {
            if (InvokeRequired)
            {
                Invoke((MethodInvoker)delegate { Sort(columnToSort); });
            }
            else
            {
                Sort(columnToSort, PrimarySortOrder);
            }
        }











        public virtual void Sort(OLVColumn columnToSort, SortOrder order)
        {
            if (InvokeRequired)
            {
                Invoke((MethodInvoker)delegate { Sort(columnToSort, order); });
            }
            else
            {
                DoSort(columnToSort, order);
                PostProcessRows();
            }
        }

        private void DoSort(OLVColumn columnToSort, SortOrder order)
        {

            if (GetItemCount() == 0 || Columns.Count == 0)
                return;


            if (ShowGroups)
            {
                columnToSort ??= GetColumn(0);
                if (order == SortOrder.None)
                {
                    order = Sorting;
                    if (order == SortOrder.None)
                        order = SortOrder.Ascending;
                }
            }


            BeforeSortingEventArgs args = BuildBeforeSortingEventArgs(columnToSort, order);
            OnBeforeSorting(args);
            if (args.Canceled)
                return;



            IList selection = VirtualMode ? SelectedObjects : null;
            SuspendSelectionEvents();

            ClearHotItem();


            if (!args.Handled)
            {

                if (args.ColumnToSort != null && args.SortOrder != SortOrder.None)
                {
                    if (ShowGroups)
                        BuildGroups(args.ColumnToGroupBy, args.GroupByOrder, args.ColumnToSort, args.SortOrder,
                            args.SecondaryColumnToSort, args.SecondarySortOrder);
                    else if (CustomSorter != null)
                        CustomSorter(args.ColumnToSort, args.SortOrder);
                    else
                        ListViewItemSorter = new ColumnComparer(args.ColumnToSort, args.SortOrder,
                            args.SecondaryColumnToSort, args.SecondarySortOrder);
                }
            }

            if (ShowSortIndicators)
                ShowSortIndicator(args.ColumnToSort, args.SortOrder);

            PrimarySortColumn = args.ColumnToSort;
            PrimarySortOrder = args.SortOrder;

            if (selection != null && selection.Count > 0)
                SelectedObjects = selection;
            ResumeSelectionEvents();

            RefreshHotItem();

            OnAfterSorting(new AfterSortingEventArgs(args));
        }




        public virtual void ShowSortIndicator()
        {
            if (ShowSortIndicators && PrimarySortOrder != SortOrder.None)
                ShowSortIndicator(PrimarySortColumn, PrimarySortOrder);
        }






        protected virtual void ShowSortIndicator(OLVColumn columnToSort, SortOrder sortOrder)
        {
            int imageIndex = -1;

            if (!NativeMethods.HasBuiltinSortIndicators())
            {


                if (SmallImageList == null || !SmallImageList.Images.ContainsKey(SORT_INDICATOR_UP_KEY))
                    MakeSortIndicatorImages();

                if (SmallImageList != null)
                {
                    string key = sortOrder == SortOrder.Ascending ? SORT_INDICATOR_UP_KEY : SORT_INDICATOR_DOWN_KEY;
                    imageIndex = SmallImageList.Images.IndexOfKey(key);
                }
            }


            for (int i = 0; i < Columns.Count; i++)
            {
                if (columnToSort != null && i == columnToSort.Index)
                    NativeMethods.SetColumnImage(this, i, sortOrder, imageIndex);
                else
                    NativeMethods.SetColumnImage(this, i, SortOrder.None, -1);
            }
        }





        public const string SORT_INDICATOR_UP_KEY = "sort-indicator-up";





        public const string SORT_INDICATOR_DOWN_KEY = "sort-indicator-down";




        protected virtual void MakeSortIndicatorImages()
        {

            if (DesignMode)
                return;

            ImageList il = SmallImageList;
            if (il == null)
            {
                il = new ImageList();
                il.ImageSize = new Size(16, 16);
                il.ColorDepth = ColorDepth.Depth32Bit;
            }


            int midX = il.ImageSize.Width / 2;
            int midY = (il.ImageSize.Height / 2) - 1;
            int deltaX = midX - 2;
            int deltaY = deltaX / 2;

            if (il.Images.IndexOfKey(SORT_INDICATOR_UP_KEY) == -1)
            {
                Point pt1 = new Point(midX - deltaX, midY + deltaY);
                Point pt2 = new Point(midX, midY - deltaY - 1);
                Point pt3 = new Point(midX + deltaX, midY + deltaY);
                il.Images.Add(SORT_INDICATOR_UP_KEY, MakeTriangleBitmap(il.ImageSize, new Point[] { pt1, pt2, pt3 }));
            }

            if (il.Images.IndexOfKey(SORT_INDICATOR_DOWN_KEY) == -1)
            {
                Point pt1 = new Point(midX - deltaX, midY - deltaY);
                Point pt2 = new Point(midX, midY + deltaY);
                Point pt3 = new Point(midX + deltaX, midY - deltaY);
                il.Images.Add(SORT_INDICATOR_DOWN_KEY, MakeTriangleBitmap(il.ImageSize, new Point[] { pt1, pt2, pt3 }));
            }

            SmallImageList = il;
        }

        private Bitmap MakeTriangleBitmap(Size sz, Point[] pts)
        {
            Bitmap bm = new Bitmap(sz.Width, sz.Height);
            Graphics g = Graphics.FromImage(bm);
            g.FillPolygon(new SolidBrush(Color.Gray), pts);
            return bm;
        }




        public virtual void Unsort()
        {
            ShowGroups = false;
            PrimarySortColumn = null;
            PrimarySortOrder = SortOrder.None;
            BuildList();
        }

        #endregion

        #region Utilities

        private static CheckState CalculateToggledCheckState(CheckState currentState, bool isTriState, bool isDisabled)
        {
            if (isDisabled)
                return currentState;
            switch (currentState)
            {
                case CheckState.Checked: return isTriState ? CheckState.Indeterminate : CheckState.Unchecked;
                case CheckState.Indeterminate: return CheckState.Unchecked;
                default: return CheckState.Checked;
            }
        }





        protected virtual void CreateGroups(IEnumerable<OLVGroup> groups)
        {
            Groups.Clear();

            foreach (OLVGroup group in groups)
            {
                group.InsertGroupOldStyle(this);
                group.SetItemsOldStyle();
            }
        }









        protected virtual void CorrectSubItemColors(ListViewItem olvi)
        {
        }






        protected virtual void FillInValues(OLVListItem lvi, object rowObject)
        {
            if (Columns.Count == 0)
                return;

            OLVListSubItem subItem = MakeSubItem(rowObject, GetColumn(0));
            lvi.SubItems[0] = subItem;
            lvi.ImageSelector = subItem.ImageSelector;


            lvi.Font = Font;
            lvi.BackColor = BackColor;
            lvi.ForeColor = ForeColor;


            lvi.Enabled = !IsDisabled(rowObject);


            switch (View)
            {
                case View.Details:
                    for (int i = 1; i < Columns.Count; i++)
                    {
                        lvi.SubItems.Add(MakeSubItem(rowObject, GetColumn(i)));
                    }
                    break;
                case View.Tile:
                    for (int i = 1; i < Columns.Count; i++)
                    {
                        OLVColumn column = GetColumn(i);
                        if (column.IsTileViewColumn)
                            lvi.SubItems.Add(MakeSubItem(rowObject, column));
                    }
                    break;
            }


            if (!lvi.Enabled)
            {
                lvi.UseItemStyleForSubItems = false;
                ApplyRowStyle(lvi, DisabledItemStyle ?? DefaultDisabledItemStyle);
            }


            if (CheckBoxes)
            {
                CheckState? state = GetCheckState(lvi.RowObject);
                if (state.HasValue)
                    lvi.CheckState = state.Value;
            }


            if (RowFormatter != null)
            {
                RowFormatter(lvi);
            }
        }

        private OLVListSubItem MakeSubItem(object rowObject, OLVColumn column)
        {
            object cellValue = column.GetValue(rowObject);
            OLVListSubItem subItem = new OLVListSubItem(cellValue,
                                                        column.ValueToString(cellValue),
                                                        column.GetImage(rowObject));
            if (UseHyperlinks && column.Hyperlink)
            {
                IsHyperlinkEventArgs args = new IsHyperlinkEventArgs();
                args.ListView = this;
                args.Model = rowObject;
                args.Column = column;
                args.Text = subItem.Text;
                args.Url = subItem.Text;
                args.IsHyperlink = !IsDisabled(rowObject);
                OnIsHyperlink(args);
                subItem.Url = args.IsHyperlink ? args.Url : null;
            }

            return subItem;
        }

        private void ApplyHyperlinkStyle(OLVListItem olvi)
        {

            for (int i = 0; i < Columns.Count; i++)
            {
                OLVListSubItem subItem = olvi.GetSubItem(i);
                if (subItem == null)
                    continue;
                OLVColumn column = GetColumn(i);
                if (column.Hyperlink && !String.IsNullOrEmpty(subItem.Url))
                    ApplyCellStyle(olvi, i, IsUrlVisited(subItem.Url) ? HyperlinkStyle.Visited : HyperlinkStyle.Normal);
            }
        }







        protected virtual void ForceSubItemImagesExStyle()
        {

            if (!VirtualMode)
                NativeMethods.ForceSubItemImagesExStyle(this);
        }







        protected virtual int GetActualImageIndex(Object imageSelector)
        {
            if (imageSelector == null)
                return -1;

            if (imageSelector is Int32)
                return (int)imageSelector;

            if (imageSelector is string imageSelectorAsString && SmallImageList != null)
                return SmallImageList.Images.IndexOfKey(imageSelectorAsString);

            return -1;
        }






        public virtual String GetHeaderToolTip(int columnIndex)
        {
            OLVColumn column = GetColumn(columnIndex);
            if (column == null)
                return null;
            String tooltip = column.ToolTipText;
            if (HeaderToolTipGetter != null)
                tooltip = HeaderToolTipGetter(column);
            return tooltip;
        }







        public virtual String GetCellToolTip(int columnIndex, int rowIndex)
        {
            if (CellToolTipGetter != null)
                return CellToolTipGetter(GetColumn(columnIndex), GetModelObject(rowIndex));


            if (columnIndex >= 0)
            {
                OLVListSubItem subItem = GetSubItem(rowIndex, columnIndex);
                if (subItem != null && !String.IsNullOrEmpty(subItem.Url) && subItem.Url != subItem.Text &&
                    HotCellHitLocation == HitTestLocation.Text)
                    return subItem.Url;
            }

            return null;
        }







        public virtual OLVListItem ModelToItem(object modelObject)
        {
            if (modelObject == null)
                return null;

            if (_listItemLookup.TryGetValue(modelObject, out var oli))
                return oli;












            return null;
        }




        protected virtual void PostProcessRows()
        {


#pragma warning disable 168
            // ReSharper disable once UnusedVariable
            int count = Items.Count;
#pragma warning restore 168

            int i = 0;
            if (ShowGroups)
            {
                foreach (ListViewGroup group in Groups)
                {
                    foreach (OLVListItem olvi in group.Items)
                    {
                        PostProcessOneRow(olvi.Index, i, olvi);
                        i++;
                    }
                }
            }
            else
            {
                foreach (OLVListItem olvi in Items)
                {
                    PostProcessOneRow(olvi.Index, i, olvi);
                    i++;
                }
            }
        }




        protected virtual void PostProcessOneRow(int rowIndex, int displayIndex, OLVListItem olvi)
        {
            if (UseAlternatingBackColors && View == View.Details && olvi.Enabled)
            {
                olvi.UseItemStyleForSubItems = true;
                olvi.BackColor = displayIndex % 2 == 1 ? AlternateRowBackColorOrDefault : BackColor;
            }
            if (ShowImagesOnSubItems && !VirtualMode)
                SetSubItemImages(rowIndex, olvi);

            bool needToTriggerFormatCellEvents = TriggerFormatRowEvent(rowIndex, displayIndex, olvi);


            if (View != View.Details)
                return;



            if (needToTriggerFormatCellEvents)
            {
                PropagateFormatFromRowToCells(olvi);
                TriggerFormatCellEvents(rowIndex, displayIndex, olvi);
            }



            if (UseHyperlinks && olvi.HasAnyHyperlinks)
            {
                PropagateFormatFromRowToCells(olvi);
                ApplyHyperlinkStyle(olvi);
            }
        }









        [Obsolete("This method is no longer used. Override PostProcessOneRow() to achieve a similar result")]
        protected virtual void PrepareAlternateBackColors()
        {
        }




        [Obsolete("This method is not longer maintained and will be removed", false)]
        protected virtual void SetAllSubItemImages()
        {







        }






        protected virtual void SetSubItemImages(int rowIndex, OLVListItem item)
        {
            SetSubItemImages(rowIndex, item, false);
        }







        protected virtual void SetSubItemImages(int rowIndex, OLVListItem item, bool shouldClearImages)
        {
            if (!ShowImagesOnSubItems || OwnerDraw)
                return;

            for (int i = 1; i < item.SubItems.Count; i++)
            {
                SetSubItemImage(rowIndex, i, item.GetSubItem(i), shouldClearImages);
            }
        }








        public virtual void SetSubItemImage(int rowIndex, int subItemIndex, OLVListSubItem subItem, bool shouldClearImages)
        {
            int imageIndex = GetActualImageIndex(subItem.ImageSelector);
            if (shouldClearImages || imageIndex != -1)
                NativeMethods.SetSubItemImage(this, rowIndex, subItemIndex, imageIndex);
        }














        protected virtual void TakeOwnershipOfObjects()
        {
            if (isOwnerOfObjects)
                return;

            isOwnerOfObjects = true;

            objects = EnumerableToArray(objects, true);
        }







        protected virtual bool TriggerFormatRowEvent(int rowIndex, int displayIndex, OLVListItem olvi)
        {
            FormatRowEventArgs args = new FormatRowEventArgs();
            args.ListView = this;
            args.RowIndex = rowIndex;
            args.DisplayIndex = displayIndex;
            args.Item = olvi;
            args.UseCellFormatEvents = UseCellFormatEvents;
            OnFormatRow(args);
            return args.UseCellFormatEvents;
        }







        protected virtual void TriggerFormatCellEvents(int rowIndex, int displayIndex, OLVListItem olvi)
        {

            PropagateFormatFromRowToCells(olvi);


            FormatCellEventArgs args2 = new FormatCellEventArgs();
            args2.ListView = this;
            args2.RowIndex = rowIndex;
            args2.DisplayIndex = displayIndex;
            args2.Item = olvi;
            for (int i = 0; i < Columns.Count; i++)
            {
                args2.ColumnIndex = i;
                args2.Column = GetColumn(i);
                args2.SubItem = olvi.GetSubItem(i);
                OnFormatCell(args2);
            }
        }

        private static void PropagateFormatFromRowToCells(OLVListItem olvi)
        {





            if (olvi.UseItemStyleForSubItems == false)
                return;


            olvi.UseItemStyleForSubItems = false;
            Color backColor = olvi.BackColor;
            Color foreColor = olvi.ForeColor;
            Font font = olvi.Font;
            foreach (OLVListSubItem subitem in olvi.SubItems)
            {
                subitem.BackColor = backColor;
                subitem.ForeColor = foreColor;
                subitem.Font = font;
            }
        }





        public virtual void Reset()
        {
            Clear();
            AllColumns.Clear();
            ClearObjects();
            PrimarySortColumn = null;
            SecondarySortColumn = null;
            ClearDisabledObjects();
            ClearPersistentCheckState();
            ClearUrlVisited();
            ClearHotItem();
        }


        #endregion

        #region ISupportInitialize Members

        void ISupportInitialize.BeginInit()
        {
            Frozen = true;
        }

        void ISupportInitialize.EndInit()
        {
            if (RowHeight != -1)
            {
                SmallImageList = SmallImageList;
                if (CheckBoxes)
                    InitializeStateImageList();
            }

            if (UseSubItemCheckBoxes || (VirtualMode && CheckBoxes))
                SetupSubItemCheckBoxes();

            Frozen = false;
        }

        #endregion

        #region Image list manipulation




        private void SetupBaseImageList()
        {

            if (rowHeight == -1 ||
                View != View.Details ||
                (shadowedImageList != null && shadowedImageList.ImageSize.Height == rowHeight))
                BaseSmallImageList = shadowedImageList;
            else
            {
                int width = (shadowedImageList == null ? 16 : shadowedImageList.ImageSize.Width);
                BaseSmallImageList = MakeResizedImageList(width, rowHeight, shadowedImageList);
            }
        }









        private ImageList MakeResizedImageList(int width, int height, ImageList source)
        {
            ImageList il = new ImageList();
            il.ImageSize = new Size(width, height);


            if (source == null)
                return il;

            il.TransparentColor = source.TransparentColor;
            il.ColorDepth = source.ColorDepth;


            for (int i = 0; i < source.Images.Count; i++)
            {
                Bitmap bm = MakeResizedImage(width, height, source.Images[i], source.TransparentColor);
                il.Images.Add(bm);
            }


            foreach (String key in source.Images.Keys)
            {
                il.Images.SetKeyName(source.Images.IndexOfKey(key), key);
            }

            return il;
        }









        private Bitmap MakeResizedImage(int width, int height, Image image, Color transparent)
        {
            Bitmap bm = new Bitmap(width, height);
            Graphics g = Graphics.FromImage(bm);
            g.Clear(transparent);
            int x = Math.Max(0, (bm.Size.Width - image.Size.Width) / 2);
            int y = Math.Max(0, (bm.Size.Height - image.Size.Height) / 2);
            g.DrawImage(image, x, y, image.Size.Width, image.Size.Height);
            return bm;
        }




        protected virtual void InitializeStateImageList()
        {
            if (DesignMode)
                return;

            if (!CheckBoxes)
                return;

            if (StateImageList == null)
            {
                StateImageList = new ImageList();
                StateImageList.ImageSize = new Size(16, RowHeight == -1 ? 16 : RowHeight);
                StateImageList.ColorDepth = ColorDepth.Depth32Bit;
            }

            if (RowHeight != -1 &&
                View == View.Details &&
                StateImageList.ImageSize.Height != RowHeight)
            {
                StateImageList = new ImageList();
                StateImageList.ImageSize = new Size(16, RowHeight);
                StateImageList.ColorDepth = ColorDepth.Depth32Bit;
            }




            if (StateImageList.Images.Count == 0)
                AddCheckStateBitmap(StateImageList, UNCHECKED_KEY, CheckBoxState.UncheckedNormal);
            if (StateImageList.Images.Count <= 1)
                AddCheckStateBitmap(StateImageList, CHECKED_KEY, CheckBoxState.CheckedNormal);
            if (TriStateCheckBoxes && StateImageList.Images.Count <= 2)
                AddCheckStateBitmap(StateImageList, INDETERMINATE_KEY, CheckBoxState.MixedNormal);
            else
            {
                if (StateImageList.Images.ContainsKey(INDETERMINATE_KEY))
                    StateImageList.Images.RemoveByKey(INDETERMINATE_KEY);
            }
        }




        public const string CHECKED_KEY = "checkbox-checked";




        public const string UNCHECKED_KEY = "checkbox-unchecked";




        public const string INDETERMINATE_KEY = "checkbox-indeterminate";






        public virtual void SetupSubItemCheckBoxes()
        {
            ShowImagesOnSubItems = true;
            if (SmallImageList == null || !SmallImageList.Images.ContainsKey(CHECKED_KEY))
                InitializeSubItemCheckBoxImages();
        }

















        protected virtual void InitializeSubItemCheckBoxImages()
        {

            if (DesignMode)
                return;

            ImageList il = SmallImageList;
            if (il == null)
            {
                il = new ImageList();
                il.ImageSize = new Size(16, 16);
                il.ColorDepth = ColorDepth.Depth32Bit;
            }

            AddCheckStateBitmap(il, CHECKED_KEY, CheckBoxState.CheckedNormal);
            AddCheckStateBitmap(il, UNCHECKED_KEY, CheckBoxState.UncheckedNormal);
            AddCheckStateBitmap(il, INDETERMINATE_KEY, CheckBoxState.MixedNormal);

            SmallImageList = il;
        }

        private void AddCheckStateBitmap(ImageList il, string key, CheckBoxState boxState)
        {
            Bitmap b = new Bitmap(il.ImageSize.Width, il.ImageSize.Height);
            Graphics g = Graphics.FromImage(b);
            g.Clear(il.TransparentColor);
            Point location = new Point(b.Width / 2 - 5, b.Height / 2 - 6);
            CheckBoxRenderer.DrawCheckBox(g, location, boxState);
            il.Images.Add(key, b);
        }

        #endregion

        #region Owner drawing





        protected override void OnDrawColumnHeader(DrawListViewColumnHeaderEventArgs e)
        {
            e.DrawDefault = true;
            base.OnDrawColumnHeader(e);
        }





        protected override void OnDrawItem(DrawListViewItemEventArgs e)
        {
            if (View == View.Details)
                e.DrawDefault = false;
            else
            {
                if (ItemRenderer == null)
                    e.DrawDefault = true;
                else
                {
                    Object row = ((OLVListItem)e.Item).RowObject;
                    e.DrawDefault = !ItemRenderer.RenderItem(e, e.Graphics, e.Bounds, row);
                }
            }

            if (e.DrawDefault)
                base.OnDrawItem(e);
        }





        protected override void OnDrawSubItem(DrawListViewSubItemEventArgs e)
        {


            if (DesignMode)
            {
                e.DrawDefault = true;
                return;
            }

            object rowObject = ((OLVListItem)e.Item).RowObject;


            Rectangle r = e.Bounds;


            OLVColumn column = GetColumn(e.ColumnIndex);
            IRenderer renderer = GetCellRenderer(rowObject, column);








            BufferedGraphics buffer = BufferedGraphicsManager.Current.Allocate(e.Graphics, r);
            Graphics g = buffer.Graphics;

            g.TextRenderingHint = TextRenderingHint;
            g.SmoothingMode = SmoothingMode;


            e.DrawDefault = !renderer.RenderSubItem(e, g, r, rowObject);

            if (!e.DrawDefault)
                buffer.Render();
            buffer.Dispose();
        }

        #endregion

        #region OnEvent Handling






        protected override void OnMouseDown(MouseEventArgs e)
        {
            lastMouseDownClickCount = e.Clicks;
            base.OnMouseDown(e);
        }
        private int lastMouseDownClickCount;





        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);

            if (!Created)
                return;

            UpdateHotItem(new Point(-1, -1));
        }













        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);

            if (Created)
                HandleMouseMove(e.Location);
        }

        internal void HandleMouseMove(Point pt)
        {











        }





        protected override void OnMouseUp(MouseEventArgs e)
        {



            base.OnMouseUp(e);

            if (!Created)
                return;

            if (e.Button == MouseButtons.Right)
            {
                OnRightMouseUp(e);
                return;
            }













            CellClickEventArgs args = new CellClickEventArgs();
            BuildCellEvent(args, e.Location);
            args.ClickCount = lastMouseDownClickCount;
            OnCellClick(args);
            if (args.Handled)
                return;


            if (UseHyperlinks &&
                args.HitTest.HitTestLocation == HitTestLocation.Text &&
                args.SubItem != null &&
                !String.IsNullOrEmpty(args.SubItem.Url))
            {


                BeginInvoke((MethodInvoker)delegate { ProcessHyperlinkClicked(args); });
            }


            if (!ShouldStartCellEdit(e))
                return;


            if (args.HitTest.HitTestLocation == HitTestLocation.Nothing)
                return;


            if (CellEditActivation == CellEditActivateMode.SingleClick && args.ColumnIndex <= 0)
                return;



            if (args.Column != null && args.Column.CheckBoxes)
                return;

            EditSubItem(args.Item, args.ColumnIndex);
        }






        protected virtual void ProcessHyperlinkClicked(CellClickEventArgs e)
        {
            HyperlinkClickedEventArgs args = new HyperlinkClickedEventArgs();
            args.HitTest = e.HitTest;
            args.ListView = this;
            args.Location = new Point(-1, -1);
            args.Item = e.Item;
            args.SubItem = e.SubItem;
            args.Model = e.Model;
            args.ColumnIndex = e.ColumnIndex;
            args.Column = e.Column;
            args.RowIndex = e.RowIndex;
            args.ModifierKeys = ModifierKeys;
            args.Url = e.SubItem.Url;
            OnHyperlinkClicked(args);
            if (!args.Handled)
            {
                StandardHyperlinkClickedProcessing(args);
            }
        }






        protected virtual void StandardHyperlinkClickedProcessing(HyperlinkClickedEventArgs args)
        {
            Cursor originalCursor = Cursor;
            try
            {
                Cursor = Cursors.WaitCursor;
                Process.Start(new ProcessStartInfo(args.Url) { UseShellExecute = true });
            }
            catch (Win32Exception)
            {
                System.Media.SystemSounds.Beep.Play();

            }
            finally
            {
                Cursor = originalCursor;
            }
            MarkUrlVisited(args.Url);
            RefreshHotItem();
        }





        protected virtual void OnRightMouseUp(MouseEventArgs e)
        {
            CellRightClickEventArgs args = new CellRightClickEventArgs();
            BuildCellEvent(args, e.Location);
            OnCellRightClick(args);
            if (!args.Handled)
            {
                if (args.MenuStrip != null)
                {
                    args.MenuStrip.Show(this, args.Location);
                }
            }
        }

        internal void BuildCellEvent(CellEventArgs args, Point location)
        {
            BuildCellEvent(args, location, OlvHitTest(location.X, location.Y));
        }

        internal void BuildCellEvent(CellEventArgs args, Point location, OlvListViewHitTestInfo hitTest)
        {
            args.HitTest = hitTest;
            args.ListView = this;
            args.Location = location;
            args.Item = hitTest.Item;
            args.SubItem = hitTest.SubItem;
            args.Model = hitTest.RowObject;
            args.ColumnIndex = hitTest.ColumnIndex;
            args.Column = hitTest.Column;
            if (hitTest.Item != null)
                args.RowIndex = hitTest.Item.Index;
            args.ModifierKeys = ModifierKeys;



            if (args.Item != null && args.ListView.View != View.Details)
            {
                args.ColumnIndex = 0;
                args.Column = args.ListView.GetColumn(0);
                args.SubItem = args.Item.GetSubItem(0);
            }
        }







        protected override void OnSelectedIndexChanged(EventArgs e)
        {
            if (SelectionEventsSuspended)
                return;

            base.OnSelectedIndexChanged(e);




            if (!hasIdleHandler)
            {
                hasIdleHandler = true;
                RunWhenIdle(HandleApplicationIdle);
            }
        }





        protected override void OnHandleCreated(EventArgs e)
        {

            base.OnHandleCreated(e);

            Invoke((MethodInvoker)OnControlCreated);
        }




        protected virtual void OnControlCreated()
        {




            HeaderControl hc = HeaderControl;
            hc.WordWrap = HeaderWordWrap;


            HotItemStyle = HotItemStyle;


            NativeMethods.SetGroupImageList(this, GroupImageList);

            UseExplorerTheme = UseExplorerTheme;

            RememberDisplayIndicies();
            SetGroupSpacing();

            if (VirtualMode)
                ApplyExtendedStyles();
        }

        #endregion

        #region Cell editing






        protected virtual bool ShouldStartCellEdit(MouseEventArgs e)
        {
            if (IsCellEditing)
                return false;

            if (e.Button != MouseButtons.Left && e.Button != MouseButtons.Right)
                return false;

            if ((ModifierKeys & (Keys.Shift | Keys.Control | Keys.Alt)) != 0)
                return false;

            if (lastMouseDownClickCount == 1 && (
                CellEditActivation == CellEditActivateMode.SingleClick ||
                CellEditActivation == CellEditActivateMode.SingleClickAlways))
                return true;

            return (lastMouseDownClickCount == 2 && CellEditActivation == CellEditActivateMode.DoubleClick);
        }







        protected override bool ProcessDialogKey(Keys keyData)
        {

            if (IsCellEditing)
                return CellEditKeyEngine.HandleKey(this, keyData);


            if (keyData == Keys.F2)
            {
                EditSubItem((OLVListItem)FocusedItem, 0);
                return base.ProcessDialogKey(keyData);
            }


            if (CopySelectionOnControlC && keyData == (Keys.C | Keys.Control))
            {
                CopySelectionToClipboard();
                return true;
            }


            if (SelectAllOnControlA && keyData == (Keys.A | Keys.Control))
            {
                SelectAll();
                return true;
            }

            return base.ProcessDialogKey(keyData);
        }













        public virtual void EditModel(object rowModel)
        {
            OLVListItem olvItem = ModelToItem(rowModel);
            if (olvItem == null)
                return;

            for (int i = 0; i < olvItem.SubItems.Count; i++)
            {
                if (GetColumn(i).IsEditable)
                {
                    StartCellEdit(olvItem, i);
                    return;
                }
            }
        }







        public virtual void EditSubItem(OLVListItem item, int subItemIndex)
        {
            if (item == null)
                return;

            if (subItemIndex < 0 && subItemIndex >= item.SubItems.Count)
                return;

            if (CellEditActivation == CellEditActivateMode.None)
                return;

            if (!GetColumn(subItemIndex).IsEditable)
                return;

            if (!item.Enabled)
                return;

            StartCellEdit(item, subItemIndex);
        }






        public virtual void StartCellEdit(OLVListItem item, int subItemIndex)
        {
            OLVColumn column = GetColumn(subItemIndex);
            Control c = GetCellEditor(item, subItemIndex);
            Rectangle cellBounds = CalculateCellBounds(item, subItemIndex);
            c.Bounds = CalculateCellEditorBounds(item, subItemIndex, c.PreferredSize);


            Munger.PutProperty(c, "TextAlign", column.TextAlign);


            SetControlValue(c, column.GetValue(item.RowObject), column.GetStringValue(item.RowObject));


            CellEditEventArgs = new CellEditEventArgs(column, c, cellBounds, item, subItemIndex);
            OnCellEditStarting(CellEditEventArgs);
            if (CellEditEventArgs.Cancel)
                return;


            cellEditor = CellEditEventArgs.Control;

            Invalidate();
            Controls.Add(cellEditor);
            ConfigureControl();
            PauseAnimations(true);
        }
        private Control cellEditor;
        internal CellEditEventArgs CellEditEventArgs;








        public Rectangle CalculateCellEditorBounds(OLVListItem item, int subItemIndex, Size preferredSize)
        {
            Rectangle r = CalculateCellBounds(item, subItemIndex);


            return OwnerDraw
                ? CalculateCellEditorBoundsOwnerDrawn(item, subItemIndex, r, preferredSize)
                : CalculateCellEditorBoundsStandard(item, subItemIndex, r, preferredSize);
        }










        protected Rectangle CalculateCellEditorBoundsOwnerDrawn(OLVListItem item, int subItemIndex, Rectangle r, Size preferredSize)
        {
            IRenderer renderer = View == View.Details
                ? GetCellRenderer(item.RowObject, GetColumn(subItemIndex))
                : ItemRenderer;

            if (renderer == null)
                return r;

            using (Graphics g = CreateGraphics())
            {
                return renderer.GetEditRectangle(g, r, item, subItemIndex, preferredSize);
            }
        }










        protected Rectangle CalculateCellEditorBoundsStandard(OLVListItem item, int subItemIndex, Rectangle cellBounds, Size preferredSize)
        {
            if (View == View.Tile)
                return cellBounds;


            if (cellBounds.Height != preferredSize.Height)
                cellBounds.Y += (cellBounds.Height - preferredSize.Height) / 2;


            if (View != View.Details)
                return cellBounds;


            int offset = 0;
            object imageSelector = null;
            if (subItemIndex == 0)
                imageSelector = item.ImageSelector;
            else
            {

                if (OwnerDraw || ShowImagesOnSubItems)
                    imageSelector = item.GetSubItem(subItemIndex).ImageSelector;
            }
            if (GetActualImageIndex(imageSelector) != -1)
            {
                offset += SmallImageSize.Width + 2;
            }


            if (CheckBoxes && StateImageList != null && subItemIndex == 0)
            {
                offset += StateImageList.ImageSize.Width + 2;
            }


            if (subItemIndex == 0 && item.IndentCount > 0)
            {
                offset += (SmallImageSize.Width * item.IndentCount);
            }


            if (offset > 0)
            {
                cellBounds.X += offset;
                cellBounds.Width -= offset;
            }

            return cellBounds;
        }








        protected virtual void SetControlValue(Control control, Object value, String stringValue)
        {

            if (control is ComboBox cb)
            {
                if (cb.Created)
                    cb.SelectedValue = value;
                else
                    BeginInvoke(new MethodInvoker(delegate
                    {
                        cb.SelectedValue = value;
                    }));
                return;
            }

            if (Munger.PutProperty(control, "Value", value))
                return;


            try
            {
                String valueAsString = value as String;
                control.Text = valueAsString ?? stringValue;
            }
            catch (ArgumentOutOfRangeException)
            {

            }
        }




        protected virtual void ConfigureControl()
        {
            cellEditor.Validating += new CancelEventHandler(CellEditor_Validating);
            cellEditor.Select();
        }






        protected virtual Object GetControlValue(Control control)
        {
            if (control == null)
                return null;

            if (control is TextBox box)
                return box.Text;

            if (control is ComboBox comboBox)
                return comboBox.SelectedValue;

            if (control is CheckBox checkBox)
                return checkBox.Checked;

            try
            {
                return control.GetType().InvokeMember("Value", BindingFlags.GetProperty, null, control, null);
            }
            catch (MissingMethodException)
            {
                return control.Text;
            }
            catch (MissingFieldException)
            {
                return control.Text;
            }
        }






        protected virtual void CellEditor_Validating(object sender, CancelEventArgs e)
        {
            CellEditEventArgs.Cancel = false;
            CellEditEventArgs.NewValue = GetControlValue(cellEditor);
            OnCellEditorValidating(CellEditEventArgs);

            if (CellEditEventArgs.Cancel)
            {
                CellEditEventArgs.Control.Select();
                e.Cancel = true;
            }
            else
                FinishCellEdit();
        }







        public virtual Rectangle CalculateCellBounds(OLVListItem item, int subItemIndex)
        {






            if (View != View.Details)
                return GetItemRect(item.Index, ItemBoundsPortion.Label);

            Rectangle r = item.GetSubItemBounds(subItemIndex);
            r.Width -= 1;
            r.Height -= 1;
            return r;





        }







        public virtual Rectangle CalculateCellTextBounds(OLVListItem item, int subItemIndex)
        {
            return CalculateCellBounds(item, subItemIndex, ItemBoundsPortion.ItemOnly);
        }

        private Rectangle CalculateCellBounds(OLVListItem item, int subItemIndex, ItemBoundsPortion portion)
        {

            if (subItemIndex > 0)
                return item.GetSubItemBounds(subItemIndex);


            Rectangle r = GetItemRect(item.Index, portion);
            if (r.Y < -10000000 || r.Y > 10000000)
            {
                r.Y = item.Bounds.Y;
            }
            if (View != View.Details)
                return r;







            Point sides = NativeMethods.GetScrolledColumnSides(this, 0);
            r.X = sides.X + 4;
            r.Width = sides.Y - sides.X - 5;

            return r;
        }










        public virtual Rectangle CalculateColumnVisibleBounds(Rectangle bounds, OLVColumn column)
        {

            if (column == null ||
                View != View.Details ||
                GetItemCount() == 0 ||
                !column.IsVisible)
                return Rectangle.Empty;

            Point sides = NativeMethods.GetScrolledColumnSides(this, column.Index);
            if (sides.X == -1)
                return Rectangle.Empty;

            Rectangle columnBounds = new Rectangle(sides.X, bounds.Top, sides.Y - sides.X, bounds.Bottom);


            OLVListItem lastItem = GetLastItemInDisplayOrder();
            if (lastItem != null)
            {
                Rectangle lastItemBounds = lastItem.Bounds;
                if (!lastItemBounds.IsEmpty && lastItemBounds.Bottom < columnBounds.Bottom)
                    columnBounds.Height = lastItemBounds.Bottom - columnBounds.Top;
            }

            return columnBounds;
        }







        protected virtual Control GetCellEditor(OLVListItem item, int subItemIndex)
        {
            OLVColumn column = GetColumn(subItemIndex);
            Object value = column.GetValue(item.RowObject) ?? GetFirstNonNullValue(column);





            Control editor = EditorRegistry.GetEditor(item.RowObject, column, value) ??
                             MakeDefaultCellEditor(column);

            return editor;
        }







        internal object GetFirstNonNullValue(OLVColumn column)
        {
            for (int i = 0; i < Math.Min(GetItemCount(), 1000); i++)
            {
                object value = column.GetValue(GetModelObject(i));
                if (value != null)
                    return value;
            }
            return null;
        }






        protected virtual Control MakeDefaultCellEditor(OLVColumn column)
        {
            TextBox tb = new TextBox();
            if (column.AutoCompleteEditor)
                ConfigureAutoComplete(tb, column);
            return tb;
        }







        public void ConfigureAutoComplete(TextBox tb, OLVColumn column)
        {
            ConfigureAutoComplete(tb, column, 1000);
        }









        public void ConfigureAutoComplete(TextBox tb, OLVColumn column, int maxRows)
        {

            maxRows = Math.Min(GetItemCount(), maxRows);


            tb.AutoCompleteCustomSource.Clear();




            Dictionary<string, bool> alreadySeen = new Dictionary<string, bool>();
            List<string> values = new List<string>();
            for (int i = 0; i < maxRows; i++)
            {
                string valueAsString = column.GetStringValue(GetModelObject(i));
                if (!String.IsNullOrEmpty(valueAsString) && !alreadySeen.ContainsKey(valueAsString))
                {
                    values.Add(valueAsString);
                    alreadySeen[valueAsString] = true;
                }
            }

            tb.AutoCompleteCustomSource.AddRange(values.ToArray());
            tb.AutoCompleteSource = AutoCompleteSource.CustomSource;
            tb.AutoCompleteMode = column.AutoCompleteEditorMode;
        }




        public virtual void CancelCellEdit()
        {
            if (!IsCellEditing)
                return;


            CellEditEventArgs.Cancel = true;
            CellEditEventArgs.NewValue = GetControlValue(cellEditor);
            OnCellEditFinishing(CellEditEventArgs);


            CleanupCellEdit(false, CellEditEventArgs.AutoDispose);
        }










        public virtual bool PossibleFinishCellEditing()
        {


            return true;
        }












        public virtual bool PossibleFinishCellEditing(bool expectingCellEdit)
        {
            if (!IsCellEditing)
                return true;

            CellEditEventArgs.Cancel = false;
            CellEditEventArgs.NewValue = GetControlValue(cellEditor);
            OnCellEditorValidating(CellEditEventArgs);

            if (CellEditEventArgs.Cancel)
                return false;

            FinishCellEdit(expectingCellEdit);

            return true;
        }






        public virtual void FinishCellEdit()
        {
            FinishCellEdit(false);
        }








        public virtual void FinishCellEdit(bool expectingCellEdit)
        {
            if (!IsCellEditing)
                return;

            CellEditEventArgs.Cancel = false;
            CellEditEventArgs.NewValue = GetControlValue(cellEditor);
            OnCellEditFinishing(CellEditEventArgs);


            if (!CellEditEventArgs.Cancel)
            {
                CellEditEventArgs.Column.PutValue(CellEditEventArgs.RowObject, CellEditEventArgs.NewValue);
                RefreshItem(CellEditEventArgs.ListViewItem);
            }

            CleanupCellEdit(expectingCellEdit, CellEditEventArgs.AutoDispose);


            OnCellEditFinished(CellEditEventArgs);
        }







        protected virtual void CleanupCellEdit(bool expectingCellEdit, bool disposeOfCellEditor)
        {
            if (cellEditor == null)
                return;

            cellEditor.Validating -= new CancelEventHandler(CellEditor_Validating);

            Control soonToBeOldCellEditor = cellEditor;
            cellEditor = null;






            EventHandler toBeRun = null;
            toBeRun = delegate (object sender, EventArgs e)
            {
                Application.Idle -= toBeRun;
                Controls.Remove(soonToBeOldCellEditor);
                if (disposeOfCellEditor)
                    soonToBeOldCellEditor.Dispose();
                Invalidate();

                if (!IsCellEditing)
                {
                    if (Focused)
                        Select();
                    PauseAnimations(false);
                }
            };



            if (expectingCellEdit)
                RunWhenIdle(toBeRun);
            else
                toBeRun(null, null);
        }

        #endregion

        #region Hot row and cell handling




        public virtual void ClearHotItem()
        {
            if (IsDisposed || Disposing)
                return;

            UpdateHotItem(new Point(-1, -1));
        }




        public virtual void RefreshHotItem()
        {
            if (IsDisposed || Disposing)
                return;

            UpdateHotItem(PointToClient(Cursor.Position));
        }






        protected virtual void UpdateHotItem(Point pt)
        {
            UpdateHotItem(OlvHitTest(pt.X, pt.Y));
        }






        protected virtual void UpdateHotItem(OlvListViewHitTestInfo hti)
        {








            if (!UseHotItem && !UseHyperlinks && !UseHotControls)
                return;

            int newHotRow = hti.RowIndex;
            int newHotColumn = hti.ColumnIndex;
            HitTestLocation newHotCellHitLocation = hti.HitTestLocation;
            HitTestLocationEx newHotCellHitLocationEx = hti.HitTestLocationEx;
            OLVGroup newHotGroup = hti.Group;



            if (newHotRow >= 0 && View != View.Details)
                newHotColumn = 0;

            if (HotRowIndex == newHotRow &&
                HotColumnIndex == newHotColumn &&
                HotCellHitLocation == newHotCellHitLocation &&
                HotCellHitLocationEx == newHotCellHitLocationEx &&
                HotGroup == newHotGroup)
            {
                return;
            }


            HotItemChangedEventArgs args = new HotItemChangedEventArgs();
            args.HotCellHitLocation = newHotCellHitLocation;
            args.HotCellHitLocationEx = newHotCellHitLocationEx;
            args.HotColumnIndex = newHotColumn;
            args.HotRowIndex = newHotRow;
            args.HotGroup = newHotGroup;
            args.OldHotCellHitLocation = HotCellHitLocation;
            args.OldHotCellHitLocationEx = HotCellHitLocationEx;
            args.OldHotColumnIndex = HotColumnIndex;
            args.OldHotRowIndex = HotRowIndex;
            args.OldHotGroup = HotGroup;
            OnHotItemChanged(args);


            HotRowIndex = newHotRow;
            HotColumnIndex = newHotColumn;
            HotCellHitLocation = newHotCellHitLocation;
            HotCellHitLocationEx = newHotCellHitLocationEx;
            HotGroup = newHotGroup;


            if (args.Handled)
                return;



            BeginUpdate();
            try
            {
                Invalidate();
                if (args.OldHotRowIndex != -1)
                    UnapplyHotItem(args.OldHotRowIndex);

                if (HotRowIndex != -1)
                {

                    if (VirtualMode)
                    {
                        ClearCachedInfo();
                        RedrawItems(HotRowIndex, HotRowIndex, true);
                    }
                    else
                    {
                        UpdateHotRow(HotRowIndex, HotColumnIndex, HotCellHitLocation, hti.Item);
                    }
                }

                if (UseHotItem && HotItemStyleOrDefault.Overlay != null)
                {
                    RefreshOverlays();
                }
            }
            finally
            {
                EndUpdate();
            }
        }





        protected virtual void UpdateHotRow(OLVListItem olvi)
        {
            UpdateHotRow(HotRowIndex, HotColumnIndex, HotCellHitLocation, olvi);
        }








        protected virtual void UpdateHotRow(int rowIndex, int columnIndex, HitTestLocation hitLocation, OLVListItem olvi)
        {
            if (rowIndex < 0 || columnIndex < 0)
                return;



            if (UseHyperlinks)
            {
                OLVColumn column = GetColumn(columnIndex);
                OLVListSubItem subItem = olvi.GetSubItem(columnIndex);
                if (column.Hyperlink && hitLocation == HitTestLocation.Text && !String.IsNullOrEmpty(subItem.Url))
                {
                    ApplyCellStyle(olvi, columnIndex, HyperlinkStyle.Over);
                    Cursor = HyperlinkStyle.OverCursor ?? Cursors.Default;
                }
                else
                {
                    Cursor = Cursors.Default;
                }
            }

            if (UseHotItem)
            {
                if (!olvi.Selected && olvi.Enabled)
                {
                    ApplyRowStyle(olvi, HotItemStyleOrDefault);
                }
            }
        }






        public virtual void ApplyRowStyle(OLVListItem olvi, IItemStyle style)
        {
            if (style == null)
                return;

            Font font = style.Font ?? olvi.Font;

            if (style.FontStyle != FontStyle.Regular)
                font = new Font(font ?? Font, style.FontStyle);

            if (!Equals(font, olvi.Font))
            {
                if (olvi.UseItemStyleForSubItems)
                    olvi.Font = font;
                else
                {
                    foreach (ListViewItem.ListViewSubItem x in olvi.SubItems)
                        x.Font = font;
                }
            }

            if (!style.ForeColor.IsEmpty)
            {
                if (olvi.UseItemStyleForSubItems)
                    olvi.ForeColor = style.ForeColor;
                else
                {
                    foreach (ListViewItem.ListViewSubItem x in olvi.SubItems)
                        x.ForeColor = style.ForeColor;
                }
            }

            if (!style.BackColor.IsEmpty)
            {
                if (olvi.UseItemStyleForSubItems)
                    olvi.BackColor = style.BackColor;
                else
                {
                    foreach (ListViewItem.ListViewSubItem x in olvi.SubItems)
                        x.BackColor = style.BackColor;
                }
            }
        }







        protected virtual void ApplyCellStyle(OLVListItem olvi, int columnIndex, IItemStyle style)
        {
            if (style == null)
                return;


            if (View != View.Details && columnIndex > 0)
                return;

            olvi.UseItemStyleForSubItems = false;

            ListViewItem.ListViewSubItem subItem = olvi.SubItems[columnIndex];
            if (style.Font != null)
                subItem.Font = style.Font;

            if (style.FontStyle != FontStyle.Regular)
                subItem.Font = new Font(subItem.Font ?? olvi.Font ?? Font, style.FontStyle);

            if (!style.ForeColor.IsEmpty)
                subItem.ForeColor = style.ForeColor;

            if (!style.BackColor.IsEmpty)
                subItem.BackColor = style.BackColor;
        }





        protected virtual void UnapplyHotItem(int index)
        {
            Cursor = Cursors.Default;

            if (VirtualMode)
            {
                if (index < VirtualListSize)
                    RedrawItems(index, index, true);
            }
            else
            {
                OLVListItem olvi = GetItem(index);
                if (olvi != null)
                {

                    RefreshItem(olvi);
                }
            }
        }


        #endregion

        #region Drag and drop





        protected override void OnItemDrag(ItemDragEventArgs e)
        {
            base.OnItemDrag(e);

            if (DragSource == null)
                return;

            Object data = DragSource.StartDrag(this, e.Button, (OLVListItem)e.Item);
            if (data != null)
            {
                DragDropEffects effect = DoDragDrop(data, DragSource.GetAllowedEffects(data));
                DragSource.EndDrag(data, effect);
            }
        }





        protected override void OnDragEnter(DragEventArgs args)
        {
            base.OnDragEnter(args);

            if (DropSink != null)
                DropSink.Enter(args);
        }





        protected override void OnDragOver(DragEventArgs args)
        {
            base.OnDragOver(args);

            if (DropSink != null)
                DropSink.Over(args);
        }





        protected override void OnDragDrop(DragEventArgs args)
        {
            base.OnDragDrop(args);

            if (DropSink != null)
                DropSink.Drop(args);
        }





        protected override void OnDragLeave(EventArgs e)
        {
            base.OnDragLeave(e);

            if (DropSink != null)
                DropSink.Leave();
        }





        protected override void OnGiveFeedback(GiveFeedbackEventArgs args)
        {
            base.OnGiveFeedback(args);

            if (DropSink != null)
                DropSink.GiveFeedback(args);
        }





        protected override void OnQueryContinueDrag(QueryContinueDragEventArgs args)
        {
            base.OnQueryContinueDrag(args);

            if (DropSink != null)
                DropSink.QueryContinue(args);
        }

        #endregion

        #region Decorations and Overlays








        public virtual void AddDecoration(IDecoration decoration)
        {
            if (decoration == null)
                return;
            Decorations.Add(decoration);
            Invalidate();
        }





        public virtual void AddOverlay(IOverlay overlay)
        {
            if (overlay == null)
                return;
            Overlays.Add(overlay);
            Invalidate();
        }






        protected virtual void DrawAllDecorations(Graphics g, List<OLVListItem> itemsThatWereRedrawn)
        {
            g.TextRenderingHint = TextRenderingHint;
            g.SmoothingMode = SmoothingMode;

            Rectangle contentRectangle = ContentRectangle;

            if (HasEmptyListMsg && GetItemCount() == 0)
            {
                EmptyListMsgOverlay.Draw(this, g, contentRectangle);
            }


            if (DropSink != null)
            {
                DropSink.DrawFeedback(g, contentRectangle);
            }


            foreach (OLVListItem olvi in itemsThatWereRedrawn)
            {
                if (olvi.HasDecoration)
                {
                    foreach (IDecoration d in olvi.Decorations)
                    {
                        d.ListItem = olvi;
                        d.SubItem = null;
                        d.Draw(this, g, contentRectangle);
                    }
                }
                foreach (OLVListSubItem subItem in olvi.SubItems.OfType<OLVListSubItem>())
                {
                    if (subItem.HasDecoration)
                    {
                        foreach (IDecoration d in subItem.Decorations)
                        {
                            d.ListItem = olvi;
                            d.SubItem = subItem;
                            d.Draw(this, g, contentRectangle);
                        }
                    }
                }
                if (SelectedRowDecoration != null && olvi.Selected && olvi.Enabled)
                {
                    SelectedRowDecoration.ListItem = olvi;
                    SelectedRowDecoration.SubItem = null;
                    SelectedRowDecoration.Draw(this, g, contentRectangle);
                }
            }


            foreach (IDecoration decoration in Decorations)
            {
                decoration.ListItem = null;
                decoration.SubItem = null;
                decoration.Draw(this, g, contentRectangle);
            }


            if (UseHotItem)
            {
                IDecoration hotItemDecoration = HotItemStyleOrDefault.Decoration;
                if (hotItemDecoration != null)
                {
                    hotItemDecoration.ListItem = GetItem(HotRowIndex);
                    if (hotItemDecoration.ListItem == null || hotItemDecoration.ListItem.Enabled)
                    {
                        hotItemDecoration.SubItem = hotItemDecoration.ListItem == null ? null : hotItemDecoration.ListItem.GetSubItem(HotColumnIndex);
                        hotItemDecoration.Draw(this, g, contentRectangle);
                    }
                }
            }



            if (DesignMode)
            {
                foreach (IOverlay overlay in Overlays)
                {
                    overlay.Draw(this, g, contentRectangle);
                }
            }
        }





        public virtual bool HasDecoration(IDecoration decoration)
        {
            return Decorations.Contains(decoration);
        }





        public virtual bool HasOverlay(IOverlay overlay)
        {
            return Overlays.Contains(overlay);
        }








        public virtual void HideOverlays()
        {
            foreach (GlassPanelForm glassPanel in glassPanels)
            {
                glassPanel.HideGlass();
            }
        }




        protected virtual void InitializeEmptyListMsgOverlay()
        {
            TextOverlay overlay = new TextOverlay();
            overlay.Alignment = System.Drawing.ContentAlignment.MiddleCenter;
            overlay.TextColor = SystemColors.ControlDarkDark;
            overlay.BackColor = Color.BlanchedAlmond;
            overlay.BorderColor = SystemColors.ControlDark;
            overlay.BorderWidth = 2.0f;
            EmptyListMsgOverlay = overlay;
        }




        protected virtual void InitializeStandardOverlays()
        {
            OverlayImage = new ImageOverlay();
            AddOverlay(OverlayImage);
            OverlayText = new TextOverlay();
            AddOverlay(OverlayText);
        }




        public virtual void ShowOverlays()
        {

            if (!ShouldShowOverlays())
                return;


            if (Overlays.Count != glassPanels.Count)
            {
                foreach (IOverlay overlay in Overlays)
                {
                    GlassPanelForm glassPanel = FindGlassPanelForOverlay(overlay);
                    if (glassPanel == null)
                    {
                        glassPanel = new GlassPanelForm();
                        glassPanel.Bind(this, overlay);
                        glassPanels.Add(glassPanel);
                    }
                }
            }
            foreach (GlassPanelForm glassPanel in glassPanels)
            {
                glassPanel.ShowGlass();
            }
        }

        private bool ShouldShowOverlays()
        {

            if (DesignMode)
                return false;


            if (!UseOverlays)
                return false;


            if (!HasOverlays)
                return false;




            if (Screen.PrimaryScreen.BitsPerPixel < 32)
                return false;


            return true;
        }

        private GlassPanelForm FindGlassPanelForOverlay(IOverlay overlay)
        {
            return glassPanels.Find(delegate (GlassPanelForm x) { return x.Overlay == overlay; });
        }




        public virtual void RefreshOverlays()
        {
            foreach (GlassPanelForm glassPanel in glassPanels)
            {
                glassPanel.Invalidate();
            }
        }




        public virtual void RefreshOverlay(IOverlay overlay)
        {
            GlassPanelForm glassPanel = FindGlassPanelForOverlay(overlay);
            if (glassPanel != null)
                glassPanel.Invalidate();
        }





        public virtual void RemoveDecoration(IDecoration decoration)
        {
            if (decoration == null)
                return;
            Decorations.Remove(decoration);
            Invalidate();
        }





        public virtual void RemoveOverlay(IOverlay overlay)
        {
            if (overlay == null)
                return;
            Overlays.Remove(overlay);
            GlassPanelForm glassPanel = FindGlassPanelForOverlay(overlay);
            if (glassPanel != null)
            {
                glassPanels.Remove(glassPanel);
                glassPanel.Unbind();
                glassPanel.Dispose();
            }
        }

        #endregion

        #region Filtering





        public virtual IModelFilter CreateColumnFilter()
        {
            List<IModelFilter> filters = new List<IModelFilter>();
            foreach (OLVColumn column in Columns)
            {
                IModelFilter filter = column.ValueBasedFilter;
                if (filter != null)
                    filters.Add(filter);
            }
            return (filters.Count == 0) ? null : new CompositeAllFilter(filters);
        }








        protected virtual IEnumerable FilterObjects(IEnumerable originalObjects, IModelFilter aModelFilter, IListFilter aListFilter)
        {

            originalObjects ??= new ArrayList();

            // Tell the world to filter the objects. If they do so, don't do anything else
            // ReSharper disable PossibleMultipleEnumeration
            FilterEventArgs args = new FilterEventArgs(originalObjects);
            OnFilter(args);
            if (args.FilteredObjects != null)
                return args.FilteredObjects;


            if (aListFilter != null)
                originalObjects = aListFilter.Filter(originalObjects);


            if (aModelFilter != null)
            {
                ArrayList filteredObjects = new ArrayList();
                foreach (object model in originalObjects)
                {
                    if (aModelFilter.Filter(model))
                        filteredObjects.Add(model);
                }
                originalObjects = filteredObjects;
            }

            return originalObjects;
            // ReSharper restore PossibleMultipleEnumeration
        }




        public virtual void ResetColumnFiltering()
        {
            foreach (OLVColumn column in Columns)
            {
                column.ValuesChosenForFiltering.Clear();
            }
            UpdateColumnFiltering();
        }





        public virtual void UpdateColumnFiltering()
        {








            if (IsDisposed || Disposing) return;

            if (AdditionalFilter == null)
                ModelFilter = CreateColumnFilter();
            else
            {
                IModelFilter columnFilter = CreateColumnFilter();
                if (columnFilter == null)
                    ModelFilter = AdditionalFilter;
                else
                {
                    List<IModelFilter> filters = new List<IModelFilter>();
                    filters.Add(columnFilter);
                    filters.Add(AdditionalFilter);
                    ModelFilter = new CompositeAllFilter(filters);
                }
            }
        }




        protected virtual void UpdateFiltering()
        {
            BuildList(true);
        }




        protected virtual void NotifyNewModelFilter()
        {
            if (DefaultRenderer is IFilterAwareRenderer filterAware)
                filterAware.Filter = ModelFilter;

            foreach (OLVColumn column in AllColumns)
            {
                filterAware = column.Renderer as IFilterAwareRenderer;
                if (filterAware != null)
                    filterAware.Filter = ModelFilter;
            }
        }

        #endregion

        #region Persistent check state






        protected virtual CheckState GetPersistentCheckState(object model)
        {
            if (model != null && CheckStateMap.TryGetValue(model, out CheckState state))
                return state;
            return CheckState.Unchecked;
        }







        protected virtual CheckState SetPersistentCheckState(object model, CheckState state)
        {
            if (model == null)
                return CheckState.Unchecked;

            CheckStateMap[model] = state;
            return state;
        }




        protected virtual void ClearPersistentCheckState()
        {
            CheckStateMap = null;
        }

        #endregion

        private float origFontSize;
        protected override void RescaleConstantsForDpi(int deviceDpiOld, int deviceDpiNew)
        {
            base.RescaleConstantsForDpi(deviceDpiOld, deviceDpiNew);

            SuspendLayout();
            BeginUpdate();



            if (origFontSize == 0) origFontSize = Font.Size;

            var scalingRatio = DeviceDpi / 96f;


            Font = new Font(Font.FontFamily, MathF.Round(origFontSize * scalingRatio, 1));


            for (var i = 0; i < Items.Count; i++)
            {
                var listViewItem = (OLVListItem)Items[i];
                RefreshItem(listViewItem);
            }

            AutoResizeColumns();

            EndUpdate();
            ResumeLayout();
        }

        #region Implementation variables

        private bool isOwnerOfObjects;
        private bool hasIdleHandler;
        private bool hasResizeColumnsHandler;
        private bool isInWmPaintEvent;
        private bool shouldDoCustomDrawing;
        private bool isMarqueSelecting;
        private int suspendSelectionEventCount;

        private readonly List<GlassPanelForm> glassPanels = new();
        private Dictionary<string, bool> visitedUrlMap = new();




        #endregion
    }
}
