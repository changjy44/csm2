using System;
using System.Collections.Generic;
using Color = System.Drawing.Color;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using Esri.ArcGISRuntime.Symbology;

namespace SingaporeMap.Store;

// Runtime 200.8.3 omits CIM text symbols from SymbolStyle.SearchSymbolsAsync.
// Read just that class using the SQLite library shipped with Windows.
internal sealed class TextStyleCatalog
{
    private readonly Dictionary<string, string> definitions = new(StringComparer.OrdinalIgnoreCase);

    public static TextStyleCatalog Read(string path)
    {
        var catalog = new TextStyleCatalog();
        const string query = "SELECT NAME, CONTENT FROM ITEMS WHERE CLASS = 6 ORDER BY ID";
        const int readOnly = 1;
        var result = sqlite3_open_v2(path, out var db, readOnly, IntPtr.Zero);
        IntPtr statement = IntPtr.Zero;
        try
        {
            if (result != 0 || sqlite3_prepare_v2(db, query, -1, out statement, IntPtr.Zero) != 0)
                throw new InvalidDataException($"Cannot read text styles from {path}.");
            while ((result = sqlite3_step(statement)) == 100) // SQLITE_ROW
            {
                var name = Marshal.PtrToStringUTF8(sqlite3_column_text(statement, 0));
                var json = Marshal.PtrToStringUTF8(sqlite3_column_text(statement, 1));
                if (name != null && json != null) catalog.definitions.TryAdd(name.Trim(), json);
            }
            if (result != 101) throw new InvalidDataException($"Incomplete text styles in {path}.");
            return catalog;
        }
        finally
        {
            if (statement != IntPtr.Zero) sqlite3_finalize(statement);
            if (db != IntPtr.Zero) sqlite3_close(db);
        }
    }

    public TextSymbol Create(string name, string text)
    {
        if (!definitions.TryGetValue(name, out var json) && !definitions.TryGetValue("Title (serif)", out json))
            throw new InvalidDataException($"Styles.stylx has no text style for '{name}' or 'Title (serif)'.");
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        var font = root.TryGetProperty("fontStyleName", out var style) ? style.GetString() ?? "" : "";
        var size = root.TryGetProperty("height", out var height) ? height.GetDouble() : 12;
        return new TextSymbol(text, Fill(root, "symbol", Color.Black), size * 96 / 72,
            HorizontalAlignment.Center, VerticalAlignment.Middle)
        {
            FontFamily = root.TryGetProperty("fontFamilyName", out var family) ? family.GetString() ?? "Segoe UI" : "Segoe UI",
            FontWeight = font.Contains("Bold", StringComparison.OrdinalIgnoreCase) ? FontWeight.Bold : FontWeight.Normal,
            FontStyle = font.Contains("Italic", StringComparison.OrdinalIgnoreCase) ? FontStyle.Italic : FontStyle.Normal,
            HaloWidth = root.TryGetProperty("haloSize", out var halo) ? halo.GetDouble() * 96 / 72 : 0,
            HaloColor = Fill(root, "haloSymbol", Color.White)
        };
    }

    private static Color Fill(JsonElement root, string property, Color fallback)
    {
        if (root.TryGetProperty(property, out var symbol) && symbol.TryGetProperty("symbolLayers", out var layers))
            foreach (var layer in layers.EnumerateArray())
                if (layer.TryGetProperty("color", out var c) && c.ValueKind == JsonValueKind.Array && c.GetArrayLength() == 4)
                    return Color.FromArgb(c[3].GetInt32(), c[0].GetInt32(), c[1].GetInt32(), c[2].GetInt32());
        return fallback;
    }

    private const string SQLite = "winsqlite3";
    [DllImport(SQLite)] private static extern int sqlite3_open_v2([MarshalAs(UnmanagedType.LPUTF8Str)] string path, out IntPtr db, int flags, IntPtr vfs);
    [DllImport(SQLite)] private static extern int sqlite3_prepare_v2(IntPtr db, string sql, int length, out IntPtr statement, IntPtr tail);
    [DllImport(SQLite)] private static extern int sqlite3_step(IntPtr statement);
    [DllImport(SQLite)] private static extern IntPtr sqlite3_column_text(IntPtr statement, int index);
    [DllImport(SQLite)] private static extern int sqlite3_finalize(IntPtr statement);
    [DllImport(SQLite)] private static extern int sqlite3_close(IntPtr db);
}
