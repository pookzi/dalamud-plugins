using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Textures.TextureWraps;
using Dalamud.Plugin.Services;

namespace PookziMeter;

/// <summary>
/// The font and the bar texture that the user picked from their own computer. When one doesn't work the meter keeps the
/// plugin's own. Everything is swapped between two frames, because the frame being drawn still needs the old ones.
/// </summary>
internal sealed class OwnStyle : IDisposable
{
    private readonly Configuration config;
    private string shownFont = "", shownBar = "";
    private Task<IDalamudTextureWrap>? barLoading;
    private readonly Dictionary<string, Task<IDalamudTextureWrap>> samples = new();
    private long samplesUsed;

    public string? FontProblem { get; private set; }
    public string? BarProblem { get; private set; }

    public OwnStyle(Configuration config) => this.config = config;

    public void Load()
    {
        Fonts.Load(null);
        Svc.Framework.Update += Tick;
    }

    public void Dispose()
    {
        Svc.Framework.Update -= Tick;
        Drop(barLoading);
        DropSamples();
        Fonts.Unload();
        Theme.SetBar(null);
    }

    /// <summary>A small picture of a bar texture for the list; null while it loads or when it can't be read.</summary>
    public IDalamudTextureWrap? Sample(string path)
    {
        samplesUsed = Environment.TickCount64;
        if (!samples.TryGetValue(path, out var task)) samples[path] = task = Read(path);
        return task.IsCompletedSuccessfully ? task.Result : null;
    }

    private void Tick(IFramework framework)
    {
        if (config.FontFile != shownFont)
        {
            shownFont = config.FontFile;
            FontProblem = shownFont.Length == 0 ? null : CheckFont(shownFont);
            Fonts.Load(shownFont.Length == 0 || FontProblem != null ? null : shownFont);
        }
        else if (shownFont.Length > 0 && FontProblem == null && Fonts.Problem is { } problem)
        {
            FontProblem = "This font doesn't work here: " + problem;
            Fonts.Load(null);
        }

        if (config.BarFile != shownBar)
        {
            shownBar = config.BarFile;
            BarProblem = null;
            Drop(barLoading);
            barLoading = shownBar.Length == 0 ? null : Read(shownBar);
            if (barLoading == null) Theme.SetBar(null);
        }
        if (barLoading is { IsCompleted: true })
        {
            if (barLoading.IsCompletedSuccessfully) Theme.SetBar(barLoading.Result);
            else
            {
                Theme.SetBar(null);
                BarProblem = "This bar texture doesn't work here: " + barLoading.Exception?.GetBaseException().Message;
            }
            barLoading = null;
        }
        if (samples.Count > 0 && Environment.TickCount64 - samplesUsed > 2000) DropSamples();
    }

    private static string? CheckFont(string path)
    {
        try { return !File.Exists(path) ? "The font file is gone." : WowFolder.IsFont(path) ? null : "This file is not a font that can be used."; }
        catch (Exception ex) { return "The font can't be read: " + ex.Message; }
    }

    private static Task<IDalamudTextureWrap> Read(string path) => Task.Run(async () =>
    {
        if (WowPictures.Kind(path) == ".png") return await Svc.Textures.CreateFromImageAsync(await File.ReadAllBytesAsync(path), "meter bar");
        var picture = WowPictures.Read(path);
        return await Svc.Textures.CreateFromRawAsync(RawImageSpecification.Rgba32(picture.Width, picture.Height), picture.Pixels, "meter bar");
    });

    private void DropSamples()
    {
        foreach (var s in samples.Values) Drop(s);
        samples.Clear();
    }

    private static void Drop(Task<IDalamudTextureWrap>? task) => task?.ContinueWith(static t =>
    {
        if (t.IsCompletedSuccessfully) t.Result.Dispose();
        else _ = t.Exception;
    });
}
