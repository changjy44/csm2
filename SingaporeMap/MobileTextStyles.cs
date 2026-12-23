using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using Esri.ArcGISRuntime.Symbology;
using Color = System.Drawing.Color;

namespace SingaporeMap.Store;

// Runtime 200.8.3 omits CIM text symbols from SymbolStyle searches. Read that
// class from the same mobile style using Windows SQLite in read-only mode.
internal static class MobileTextStyles
{
    public static List<TextPreset> Read(string path)
    {
        var labels = new List<TextPreset>();
        const string query = "SELECT NAME, CONTENT, CATEGORY FROM ITEMS WHERE CLASS = 6 ORDER BY ID";
        const int readOnly = 1, row = 100, done = 101;
        var result = sqlite3_open_v2(path, out var db, readOnly, IntPtr.Zero);
        IntPtr statement = IntPtr.Zero;
        try
        {
            if (result != 0 || sqlite3_prepare_v2(db, query, -1, out statement, IntPtr.Zero) != 0)
                throw new InvalidDataException($"Cannot read text styles from {path}.");
            while ((result = sqlite3_step(statement)) == row)
            {
                var name = Marshal.PtrToStringUTF8(sqlite3_column_text(statement, 0));
                var json = Marshal.PtrToStringUTF8(sqlite3_column_text(statement, 1));
                var category = Marshal.PtrToStringUTF8(sqlite3_column_text(statement, 2));
                if (name != null && json != null) labels.Add(new TextPreset(name.Trim(), category ?? "", json));
            }
            if (result != done) throw new InvalidDataException($"Incomplete text styles in {path}.");
            return labels;
        }
        finally
        {
            if (statement != IntPtr.Zero) sqlite3_finalize(statement);
            if (db != IntPtr.Zero) sqlite3_close(db);
        }
    }

    public static TextSymbol Create(string json, string text, double? storeSize)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        var font = root.TryGetProperty("fontStyleName", out var style) ? style.GetString() ?? "" : "";
        var size = storeSize is > 0 ? storeSize.Value :
            root.TryGetProperty("height", out var height) ? height.GetDouble() : 12;
        return new TextSymbol(text, Fill(root, "symbol", Color.Black), size * StoreSymbols.DipsPerPoint,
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
