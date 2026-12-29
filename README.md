# Singapore Map

Open SingaporeMap.sln in Visual Studio with the .NET desktop development workload and .NET 10 support. Restore NuGet packages and press F5. Alternatively, run the following from the solution folder.

```powershell
dotnet run --project SingaporeMap
```

The x64 WPF app uses Esri.ArcGISRuntime.WPF 200.8.3 and DevExpress WPF Core and MVVM 26.1.7.

### Offline restore

The local `offline-nuget` folder contains the 17 NuGet archives for this build. From the solution directory on a Windows machine with .NET 10 desktop development support, run

```powershell
dotnet restore SingaporeMap.sln --configfile offline-nuget/NuGet.Config -p:NuGetAudit=false
dotnet run --project SingaporeMap --no-restore
```

The offline configuration applies only when explicitly selected. It leaves your normal NuGet sources unchanged. The package archives are excluded from Git. When transferring the project offline, copy the entire `offline-nuget` folder along with `Singapore.mmpk` and `store.json`. A different SDK may request different targeting packs.

Keep Singapore.mmpk beside the solution. The build copies it next to the executable when newer. Map packages are excluded from Git. The original package stays unchanged.

Drag to pan, scroll to zoom and use Map style to switch between StreetMap Day and StreetMap Dark.

MainWindow.xaml binds the ArcGIS MapView and style selector to MapViewModel. A DevExpress EventToCommand triggers asynchronous loading. The view model keeps the package open until the window closes and exposes a retry command for load failures.

The local build showed DevExpress warning DX1001 (evaluation only) and the ArcGIS developer watermark. Configure your licenses before distribution.

## Saving and reopening graphics

Click **Save** or press **Ctrl+S** to write the current map graphics to `local.json` beside `store.json`. When running from the project's Debug or Release output, both configurations share the files beside `SingaporeMap.sln`. Cleaning the build output leaves that snapshot intact.

The project includes `local.json` in build and publish output when the file exists. A standalone or published app reads and saves its own copy beside the executable, so its directory must be writable. The snapshot is excluded from Git.

Each entry in `local.json` stores a structured `Geometry` object alongside `GraphicStyles`. The `Type` field identifies each geometry and curve segment. On reload, the app rebuilds symbols from presets and editable style fields. Color codes retain the original OLE_COLOR flags and use 0x02000000 for new colors. A separate optional alpha value preserves fill transparency. The reader still accepts older XML-based files.

The snapshot includes edited store graphics and completed drawings. Unfinished sketches and selection handles are excluded. Rotations remain in the geometry or symbol angle. On reload, all graphics use the store overlay and default drawing order. Selection frames reset and **Undo** covers only actions from the current session. Saving replaces the previous snapshot only after the new file is written. The original `store.json`, map package and mobile style file stay unchanged.

Startup uses `local.json` if it contains graphics. A missing file, blank file or empty `DataElements` collection loads `store.json`. If a snapshot is malformed, the app reports the error so you can keep the file for recovery. To reopen the original store, rename the local file and restart the app.

### Publish

Click **Save** to include your latest edits, then **Publish** to replace `store.json` with the contents of `local.json`. Publish reads the last saved file and leaves it in place. The app continues to load that file first on startup. A missing, empty or unreadable snapshot leaves the store unchanged.

Published entries contain `GraphicStyles` and an `XmlSerialData` string. For geometry that matches an entry in the existing store, Publish preserves the original XML exactly, even if deletions have shifted its position, including numeric precision and spatial reference metadata. New or changed shapes use ArcGIS 10.8 geometry XML with point arrays for straight parts and segment arrays for curves.

## Store overlay

Keep store.json beside SingaporeMap.sln. The project copies it to the output directory on build. On startup, StoreReader deserializes DataElements and parses each XmlSerialData value into a typed record retained in MapViewModel.Items. The reader covers the supplied 2D ArcGIS 10.8 PointN, PolylineN and PolygonN data with numeric spatial reference IDs, point arrays and segment arrays. An invalid XML entry stops loading and reports its zero-based index.

StoreGraphics creates one graphic per record with a StoreIndex attribute. Cubic Bezier and elliptic arc segments remain native curves. Both maps open at the combined graphics extent with padding. With an empty DataElements array the package viewpoint is used.

MainWindow is XAML only. DevExpress EventToCommand connects Loaded and Closed to OpenCommand and CloseCommand. The MapView binds to SelectedMap and Overlays, so switching maps keeps the same overlay.

## ArcGIS Engine styles

StoreReader retains GraphicStyles on each intermediate geometry. StoreSymbols uses BasicStyles for colors, line widths, marker sizes, text and rotation. The converter interprets ColorCode as OLE_COLOR (low byte red, next green, next blue) and treats sizes and widths as typographic points, converted to Runtime DIPs at 96/72. A point with nonblank BasicStyles.Text gets a single centered TextSymbol. Unstyled records retain the previous defaults.

Keep `MobileStyles.stylx` beside `store.json` in the solution folder. Both are local files ignored by Git and copied to the output on build. A null or absent `SymbolStyles.Name` keeps the basic styling above. Otherwise the app searches the style by trimmed, case-insensitive name within the matching symbol class. Missing or incompatible names use **Triangle 1** for points, **Line with 1 Marker** for lines, **Extent Hollow** for polygons and **Title (Serif)** for text.

ArcGIS Runtime loads point, line and polygon symbols directly. Runtime 200.8.3 omits text from style searches, so the app reads text definitions from the same file through Windows SQLite in read-only mode. Labels preserve store text and centered placement, with font, size, color and halo from the style. Advanced text effects such as callouts are not reproduced.

## Undo

Click **Undo** or press **Ctrl+Z** to reverse the previous action. Repeat it to step further back. It covers adding, deleting, moving, resizing and rotating graphics, and style changes including presets, sizes, colors and label text. An action on several graphics is reversed in one step.

Quick successive edits to the same style field, such as typing a label, count as one step. Pause for a second to start a new one. Undo is available while browsing and in **Select** mode, but not during a sketch. Saving keeps the history. Closing the app clears it. There is no redo.

## Adding points and labels

Select **Add point** and click the map once. For a label, select **Add text**, enter the text, press Enter or select **Choose location**, then click the map. Escape or **Cancel** abandons the current placement. **Undo** reverses the most recent action.

AnnotationViewModel manages a separate in-memory overlay. Its graphics stay visible across Day and Dark map changes and can be saved before closing. These actions leave store.json unchanged.

## Drawing polylines

Select **Add polyline**. Left-click to set the first vertex and each subsequent vertex. The dashed segment follows the mouse while solid segments show the fixed path. Right-click finishes at the last left-clicked vertex. Fewer than two distinct vertices produce no line.

**Esc** or **Cancel** discards the entire active sketch and returns to browsing. Select **Add polyline** again to start fresh. **Undo** removes a completed polyline in one step. Use **Save** to keep completed polylines.

## Drawing freehand

Select **Draw freehand** and drag with the left mouse button held down. Release to finish one stroke, then drag again to start another. Press **Esc** to exit and discard any unfinished stroke. Completed strokes stay on the map and can be undone individually after exiting.

## Drawing circles

Select **Draw circle**, then left-click the center. Move the pointer to preview the circle and its dashed radius. Left-click the edge to finish. The center marker and radius disappear. **Esc** or **Cancel** discards the preview. A completed circle is a native circular arc polygon in the map projection and can be removed with **Undo**. Use **Save** to keep completed circles.

## Drawing polygons

Select **Draw polygon** and left-click to add corners. The first click starts a dashed line to the pointer. After the second click, a translucent preview includes the pointer and closes back to the first vertex. Solid edges connect fixed vertices.

Right-click to close the polygon using only left-clicked vertices. A polygon needs at least three corners enclosing an area. **Esc** discards the current sketch. **Undo** removes a completed polygon in one step. Use **Save** to keep completed polygons.

## Drawing ellipses

Select **Draw ellipse**. Hold the left mouse button and drag from one corner of the bounding rectangle to the opposite corner. The ellipse follows the pointer. Release to finish, or press **Esc** during the drag to cancel. A drag with no width or height creates no graphic. Use **Undo** to remove a completed ellipse. Use **Save** to keep completed ellipses.

## Selecting and moving graphics

Choose **Select** and click an imported graphic or a drawing to highlight it. Drag from the graphic to move it and release to keep its new position. Click empty map space to clear the highlight. **Esc** or **Done** exits selection mode. Escape during a drag restores the position from before the drag.

Save to keep moved positions. **Undo** returns graphics to where they were before the drag.

### Deleting graphics

In **Select** mode, click a graphic or box-select several, then press **Delete**. This removes imported graphics and drawings alike. While you are typing in a style field, the key edits the text instead. Click the graphic again to return to the map. **Undo** restores everything removed by one press, in its original drawing order.

Use **Save** to keep deletions. If you delete every graphic and save, the next startup loads `store.json` because the snapshot is empty.

### Opening the style panel

In **Select** mode, double-click a graphic to open its style panel on the left. A single click only selects it. While the panel is open, clicking another graphic switches the panel to that graphic. Click empty map space or press **Esc** to close it.

### Editing point styles

In **Select** mode, double-click a point marker to open **Point style** on the left. Size uses typographic points, matching `BasicFillStyles.Size` in `store.json`. A positive store size overrides the mobile marker's default size. Resizing with a corner handle updates the field too.

Scroll through **Presets** to browse the point symbols in `MobileStyles.stylx`. Each tile shows a preview, name and category. Click a tile to replace the selected marker with a fresh copy of the preset, including its size and color. Click it again to reset your edits to the preset defaults.

Size is rounded to two decimal places. Click the color swatch to choose a color or open **More Colors** to pick from a gradient. Use **Save** to keep changes.

### Editing text styles

In **Select** mode, double-click an imported or newly added label to open **Text style**. Change the font size in points, choose a color with the swatch, or edit the label in **Text**. A positive `BasicFillStyles.Size` in `store.json` takes precedence over the mobile style's font size.

Browse **Presets** below the text field. Each tile shows an “Aa” preview, the style name and its category from `MobileStyles.stylx`. Click a tile to apply the preset's font, size, color and halo while keeping the label's wording, location and rotation. You can then edit the size and color independently. Previews and labels use the same Runtime text styling, which omits advanced effects such as callouts and shield artwork.

Edits appear on the map immediately. Use **Save** to keep them. Clearing the field keeps the last nonblank label visible until you enter a replacement.

### Editing line styles

In **Select** mode, double-click an imported line, a drawn polyline or a freehand stroke to open **Line style**. **Width (pt)** uses the same units as `BasicLineStyles.Width` in `store.json`. A positive stored width overrides the mobile style's default. Click the color swatch to choose a preset color or open **More Colors** for the gradient. Width and color changes apply immediately and preserve the line's geometry and markers.

Scroll through **Presets** to browse line styles from `MobileStyles.stylx`. Click a tile to apply its symbol, width and color. The selected tile stays highlighted. Reapplying it restores its defaults. For tapered lines, width refers to the wider endpoint and editing it scales both ends proportionally. **No Border**, marked with a slash, hides the stroke. Choose another preset or increase the width before deselecting if you want the line to remain visible.

### Selecting multiple graphics

In **Select** mode, drag from empty map space in any direction. Release to select the graphics fully enclosed by the rectangle. A dotted box surrounds the selection. Drag any highlighted graphic to move the group together.

Box selections have no resize handles, even for one graphic. Click empty space to deselect, then click a graphic directly for its usual resize handles. **Esc** clears all highlights and exits selection mode. During a drag, it also restores the group to its positions before that drag.

### Editing polygon styles

In **Select** mode, double-click a polygon, circle or ellipse to open **Polygon style**. **Outline width (pt)** uses `BasicLineStyles.Width` from `store.json` when available. Set it to **0** to hide the outline without changing the fill. Enter a positive width to restore it. A hollow polygon with no outline is invisible once deselected. Click **Outline color** or **Fill color** to choose a color independently from the palette or the **More Colors** gradient.

Choosing a fill color adds a solid fill to a hollow polygon, recolors existing hatching and preserves the opacity of translucent fills. Use **Save** to keep changes. Box selections remain move-only.

Browse **Presets** below the fill color to see polygon symbols from `MobileStyles.stylx`. Click a tile to apply its outline width, outline color and fill. The highlighted tile identifies the current preset. Click it again to restore its defaults after manual edits. For multicolor patterns without a single fill color, the swatch shows the solid base if available. Runtime may omit unsupported gradient layers. **No Background** and **No Drop Shadow** make the shape invisible, so choose a visible style before deselecting if you need to select it again.

## Rotating graphics

In **Select** mode, click a graphic directly. Drag the round handle above its dotted box clockwise or anticlockwise around the center. The box and its handles turn with the graphic. Release to finish rotating, or press **Esc** during the drag to cancel and exit Select mode.

The handle stays attached to the same edge when you select the graphic again. Resize handles follow the rotated axes. Box selections remain move-only.

## Resizing graphics

In **Select** mode, click a graphic to display its dotted bounding box. Drag a side handle to change width or height, or a corner to change both independently. The opposite edge or corner stays fixed. A horizontal or vertical line can be pulled into a diagonal.

Point markers have four corner resize handles. The drag follows the diagonal and preserves the marker proportions. Text can be moved and rotated but has no resize handles.

Release to finish resizing. Press **Esc** during a resize to restore the original size and exit selection mode. **Undo** reverses a completed resize or rotation.
