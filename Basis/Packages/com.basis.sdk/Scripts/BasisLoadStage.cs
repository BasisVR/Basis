using Unity.Scripting.LifecycleManagement;
using System;
using System.Collections.Generic;

[NoAutoStaticsCleanup]
public static class BasisLoadStage
{
    public const string Preparing = "Preparing";
    public const string Waiting = "Waiting for bundle";
    public const string Opening = "Opening bundle";
    public const string Downloading = "Downloading";
    public const string Saving = "Saving to cache";
    public const string Reading = "Reading file";
    public const string Decrypting = "Decrypting";
    public const string Unpacking = "Unpacking bundle";
    public const string Assets = "Loading assets";
    public const string Scene = "Loading scene";
    public const string Checking = "Checking model";
    public const string Importing = "Importing model";
    public const string Generating = "Building model";
    public const string Components = "Adding components";
    public const string Shaders = "Compiling shaders";
    public const string Activating = "Activating";
    public const string Ready = "Ready";
    public const string SecondsKey = "loading.bar.seconds", SecondsText = "{0} s";
    public const string RemainingKey = "loading.bar.remaining", RemainingText = "~{0} left";

    private static readonly Dictionary<string, string> keys = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [Preparing] = "loading.stage.preparing",
        [Waiting] = "loading.stage.waiting",
        [Opening] = "loading.stage.opening",
        [Downloading] = "loading.stage.downloading",
        [Saving] = "loading.stage.saving",
        [Reading] = "loading.stage.reading",
        [Decrypting] = "loading.stage.decrypting",
        [Unpacking] = "loading.stage.unpacking",
        [Assets] = "loading.stage.assets",
        [Scene] = "loading.stage.scene",
        [Checking] = "loading.stage.checking",
        [Importing] = "loading.stage.importing",
        [Generating] = "loading.stage.generating",
        [Components] = "loading.stage.components",
        [Shaders] = "loading.stage.shaders",
        [Activating] = "loading.stage.activating",
        [Ready] = "loading.stage.ready",
    };
    private static volatile Dictionary<string, string> translations;

    public static IReadOnlyDictionary<string, string> All => keys;

    public static void SetTranslations(Func<string, string> lookup)
    {
        if (lookup == null)
        {
            translations = null;
            return;
        }
        Dictionary<string, string> table = new Dictionary<string, string>(keys.Count + 2, StringComparer.Ordinal);
        foreach (string key in keys.Values)
        {
            Add(table, key, lookup);
        }
        Add(table, SecondsKey, lookup);
        Add(table, RemainingKey, lookup);
        translations = table;
    }

    private static void Add(Dictionary<string, string> table, string key, Func<string, string> lookup)
    {
        string text = lookup(key);
        if (!string.IsNullOrEmpty(text))
        {
            table[key] = text;
        }
    }

    public static string Localize(string stage)
    {
        return stage != null && keys.TryGetValue(stage, out string key) ? Get(key, stage) : stage;
    }

    public static string Text(string stage, BasisProgressCount count)
    {
        string text = Localize(stage);
        if (!count.HasTotal)
        {
            return text;
        }
        return string.IsNullOrEmpty(text) ? count.ToString() : text + " " + count;
    }

    public static string Get(string key, string fallback)
    {
        Dictionary<string, string> table = translations;
        return table != null && table.TryGetValue(key, out string text) ? text : fallback;
    }

    public static string Format(string key, string fallback, string argument)
    {
        string template = Get(key, fallback);
        return (template.Contains("{0}") ? template : fallback).Replace("{0}", argument);
    }
}
