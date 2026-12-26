using System.Collections.Generic;
using Godot;
using Godot.Collections;

namespace YuzuPet.Character;

/// <summary>
/// The equipped look: one item per category plus per-category tint colors.
/// Serialized shape matches the original app's `cotton-closet-v22` save
/// ({"selected":{...},"colors":{...}}) so saves can be exchanged both ways.
/// The chosen skin tone is stored under colors["skin"].
/// </summary>
public class Appearance
{
    public System.Collections.Generic.Dictionary<string, string> Selected = new();
    public System.Collections.Generic.Dictionary<string, string> Colors = new();
    public bool LinkSleeves = true;

    public const string SavePath = "user://appearance.json";

    /// <summary>Apply the original app's manual dress/separates selection rules.</summary>
    public void SelectPart(string category, string itemId)
    {
        Selected[category] = itemId;
        if (string.IsNullOrEmpty(itemId))
            return;

        if (category == "dress")
        {
            Selected["top"] = "";
            Selected["bottom"] = "";
            Selected["topAcc"] = "";
        }
        else if (category is "top" or "bottom")
        {
            Selected["dress"] = "";
            if (string.IsNullOrEmpty(Selected.GetValueOrDefault("top", "")))
                Selected["top"] = "l43";
        }
    }

    public static Appearance Default()
    {
        var a = new Appearance();
        if (PartCatalog.Presets.Count > 0)
        {
            foreach (var (k, v) in PartCatalog.Presets[0].Selected)
                a.Selected[k] = v;
            foreach (var (k, v) in PartCatalog.Presets[0].Colors)
                a.Colors[k] = NormalizeColor(v);
        }
        return a;
    }

    /// <summary>
    /// The original app stores palette indexes (0=original, 1..N into
    /// palettes); normalize any of {index, "#rrggbb", ""} to a hex string
    /// ("" meaning original colors).
    /// </summary>
    private static string NormalizeColor(string value)
    {
        value ??= "";
        value = value.Trim();
        if (value.StartsWith("#"))
            return value;
        if (int.TryParse(value, out int idx) && idx >= 0 && idx < PartCatalog.Palettes.Count)
        {
            var p = PartCatalog.Palettes[idx];
            return p.IsOriginal ? "" : p.Color.ToHtml(false);
        }
        return "";
    }

    public static Appearance Load()
    {
        if (!FileAccess.FileExists(SavePath))
            return Default();
        using var f = FileAccess.Open(SavePath, FileAccess.ModeFlags.Read);
        if (f == null)
            return Default();
        var root = Json.ParseString(f.GetAsText()).AsGodotDictionary();
        var a = new Appearance();
        if (root.ContainsKey("selected"))
            foreach (var k in root["selected"].AsGodotDictionary().Keys)
                a.Selected[k.AsString()] = root["selected"].AsGodotDictionary()[k].AsString();
        if (root.ContainsKey("colors"))
            foreach (var k in root["colors"].AsGodotDictionary().Keys)
                a.Colors[k.AsString()] = NormalizeColor(root["colors"].AsGodotDictionary()[k].AsString());
        var settings = new ConfigFile();
        settings.Load("user://wardrobe-settings.cfg");
        a.LinkSleeves = settings.GetValue("wardrobe", "link_sleeves", true).AsBool();
        if (a.LinkSleeves)
            a.SetLinkSleeves(true);
        return a;
    }

    public void ImportJson(string json)
    {
        var parsed = Json.ParseString(json);
        if (parsed.VariantType != Variant.Type.Dictionary)
            throw new System.FormatException("装扮文件必须是 JSON 对象");
        var data = parsed.AsGodotDictionary();
        if (data.ContainsKey("outfit") && data["outfit"].VariantType == Variant.Type.Dictionary)
            data = data["outfit"].AsGodotDictionary();
        if (!data.ContainsKey("selected") || data["selected"].VariantType != Variant.Type.Dictionary)
            throw new System.FormatException("装扮文件缺少 selected 对象");
        var selected = new System.Collections.Generic.Dictionary<string, string>();
        var colors = new System.Collections.Generic.Dictionary<string, string>();
        foreach (var key in data["selected"].AsGodotDictionary().Keys)
        {
            var value = data["selected"].AsGodotDictionary()[key];
            if (value.VariantType != Variant.Type.String)
                throw new System.FormatException("部件 ID 必须是字符串");
            selected[key.AsString()] = value.AsString();
        }
        if (data.ContainsKey("colors"))
        {
            if (data["colors"].VariantType != Variant.Type.Dictionary)
                throw new System.FormatException("colors 必须是 JSON 对象");
            foreach (var key in data["colors"].AsGodotDictionary().Keys)
            {
                var value = data["colors"].AsGodotDictionary()[key];
                colors[key.AsString()] = NormalizeColor(value.AsString());
            }
        }
        Selected = selected;
        Colors = colors;
    }

    public string ExportJson()
    {
        var selected = new Godot.Collections.Dictionary();
        foreach (var (key, value) in Selected)
            selected[key] = value;
        var colors = new Godot.Collections.Dictionary();
        foreach (var (key, value) in Colors)
            colors[key] = value;
        return Json.Stringify(new Godot.Collections.Dictionary
        {
            { "selected", selected },
            { "colors", colors },
        }, "\t");
    }

    public void Save()
    {
        var selected = new Godot.Collections.Dictionary();
        foreach (var (k, v) in Selected)
            selected[k] = v;
        var colors = new Godot.Collections.Dictionary();
        foreach (var (k, v) in Colors)
            colors[k] = v;
        var root = new Godot.Collections.Dictionary
        {
            { "selected", selected },
            { "colors", colors },
        };
        using var f = FileAccess.Open(SavePath, FileAccess.ModeFlags.Write);
        f?.StoreString(Json.Stringify(root, "\t"));
        var settings = new ConfigFile();
        settings.SetValue("wardrobe", "link_sleeves", LinkSleeves);
        settings.Save("user://wardrobe-settings.cfg");
    }

    /// <summary>Tint hex for a category; "" means original color.</summary>
    public string ColorOf(string category) => Colors.GetValueOrDefault(category, "");

    public void SetColor(string category, string color)
    {
        Colors[category] = color;
        if (LinkSleeves && (category == "top" || category == "sleeves"))
        {
            Colors["top"] = color;
            Colors["sleeves"] = color;
        }
    }

    public void SetLinkSleeves(bool enabled, bool syncWhenMissing = false)
    {
        LinkSleeves = enabled;
        if (enabled && (syncWhenMissing || Colors.ContainsKey("top")))
        {
            var topColor = ColorOf("top");
            Colors["top"] = topColor;
            Colors["sleeves"] = topColor;
        }
    }

    public Color TintOf(string category)
    {
        var hex = ColorOf(category);
        return string.IsNullOrEmpty(hex) ? Godot.Colors.White : Color.FromHtml(hex);
    }
}
