using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Esri.ArcGISRuntime.Symbology;
using SingaporeMap.Store;

namespace SingaporeMap;

internal static class LineWidths
{
    // Tapered presets use a polygon fill instead of a stroke. Runtime reports
    // zero width for these symbols, but the CIM effect specifies both ends in pt.
    public static double Get(MultilayerPolylineSymbol symbol)
    {
        if (symbol.Width > 0) return symbol.Width;
        var root = JsonNode.Parse(symbol.ToJson())!;
        return Tapers(root).Select(EndWidth).DefaultIfEmpty().Max() * StoreSymbols.DipsPerPoint;
    }

    public static MultilayerPolylineSymbol Set(MultilayerPolylineSymbol symbol, double dips)
    {
        if (symbol.Width == 0)
        {
            var root = JsonNode.Parse(symbol.ToJson())!;
            var tapers = Tapers(root).ToArray();
            var width = tapers.Select(EndWidth).DefaultIfEmpty().Max();
            if (width > 0)
            {
                var factor = dips / StoreSymbols.DipsPerPoint / width;
                foreach (var taper in tapers)
                {
                    if (taper["fromWidth"] is { } from) taper["fromWidth"] = from.GetValue<double>() * factor;
                    if (taper["toWidth"] is { } to) taper["toWidth"] = to.GetValue<double>() * factor;
                }
                return (MultilayerPolylineSymbol)Symbol.FromJson(root.ToJsonString())!;
            }
        }
        symbol.Width = dips;
        return symbol;
    }

    private static double EndWidth(JsonNode effect) =>
        Math.Max(effect["fromWidth"]?.GetValue<double>() ?? 0, effect["toWidth"]?.GetValue<double>() ?? 0);

    private static IEnumerable<JsonNode> Tapers(JsonNode root)
    {
        if (root["effects"] is JsonArray effects)
            foreach (var effect in effects)
                if (effect?["type"]?.GetValue<string>() == "CIMGeometricEffectTaperedPolygon")
                    yield return effect;
        if (root["symbolLayers"] is JsonArray layers)
            foreach (var layer in layers.OfType<JsonObject>())
                foreach (var effect in Tapers(layer)) yield return effect;
    }
}
