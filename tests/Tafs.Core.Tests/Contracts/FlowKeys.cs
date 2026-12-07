using System.Text.Json;

namespace Tafs.Core.Tests.Contracts;

/// <summary>
/// What the shared flow runners have in common: each one names every key it reads, so a key the file adds fails the runner
/// until someone decides what this app does with it, instead of being skipped.
/// </summary>
static class FlowKeys
{
    /// <summary>Fails with <paramref name="what"/> when the object has a key that isn't in <paramref name="known"/>.</summary>
    public static void ReadsOnly(JsonElement e, string[] known, string? what)
    {
        if (e.ValueKind != JsonValueKind.Object) return;
        var unread = e.EnumerateObject().Select(p => p.Name).Except(known).ToList();
        Assert.True(unread.Count == 0, $"{what}: keys this runner doesn't read: {string.Join(", ", unread)}");
    }

    /// <summary>A case's own keys (<paramref name="top"/>), and its <c>given</c> and <c>expect</c> keys, must be ones the runner reads.</summary>
    public static void ReadsAll(JsonElement c, string[] top, string[] given, string[] expect)
    {
        var id = c.TryGetProperty("id", out var i) ? i.GetString() : "?";
        ReadsOnly(c, top, id);
        if (c.TryGetProperty("given", out var g)) ReadsOnly(g, given, $"{id} given");
        if (c.TryGetProperty("expect", out var x)) ReadsOnly(x, expect, $"{id} expect");
    }
}
