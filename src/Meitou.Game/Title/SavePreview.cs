using System.Numerics;
using Meitou.Data.Save;
using Meitou.Data.Textures;
using Meitou.Data.Ui;
using Meitou.Game.Rendering.Gpu;
using Meitou.Game.Ui.Kit;

namespace Meitou.Game.Title;

/// <summary>
/// The screenshot of the save selected in a load window (<see cref="MeitouLoadDialog"/>, <see cref="TouchLoadPanel"/>): decoded off the UI
/// thread, uploaded once, and drawn letterboxed in a dark frame.
/// </summary>
internal sealed class SavePreview : IDisposable
{
    /// <summary>
    /// Folder path whose screenshot preview is currently loaded or decoding.
    /// </summary>
    string? _previewFolder;

    /// <summary>
    /// Modified timestamp of <see cref="_previewFolder"/> so overwritten saves reload their screenshot.
    /// </summary>
    DateTime _previewModified;

    /// <summary>
    /// Background PNG decode task for the currently selected save's preview screenshot.
    /// </summary>
    Task<RgbaImage?>? _previewDecodeTask;

    /// <summary>
    /// Uploaded GPU texture for the currently selected save's preview screenshot; null when none.
    /// </summary>
    GpuTexture? _previewTexture;

    /// <summary>
    /// Sampled view of <see cref="_previewTexture"/>.
    /// </summary>
    SampledTexture? _previewSampled;

    /// <summary>
    /// Natural pixel dimensions of <see cref="_previewTexture"/>.
    /// </summary>
    int _previewW, _previewH;

    /// <summary>
    /// Keeps the preview GPU texture synchronized with <paramref name="selected"/>, decoding PNGs asynchronously on a worker thread.
    /// </summary>
    public void Poll(KitCanvas canvas, SaveSlot? selected)
    {
        if (selected is null || !selected.Writable)
        {
            if (_previewFolder is not null) Clear();
            return;
        }

        if (!string.Equals(_previewFolder, selected.Folder, StringComparison.OrdinalIgnoreCase)
            || _previewModified != selected.ModifiedUtc)
        {
            Clear();
            _previewFolder = selected.Folder;
            _previewModified = selected.ModifiedUtc;

            string? path = SaveCatalog.ScreenshotPath(selected);
            if (path is not null)
            {
                _previewDecodeTask = Task.Run(() =>
                {
                    try
                    {
                        return TextureLoader.LoadImage(File.ReadAllBytes(path));
                    }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException)
                    {
                        return null;
                    }
                });
            }
        }

        if (_previewDecodeTask is { IsCompleted: true } task)
        {
            _previewDecodeTask = null;
            if (task.IsCompletedSuccessfully && task.Result is { Width: > 0, Height: > 0 } image)
            {
                var (tex, sampled) = canvas.Renderer.CreateRgbaTexture(image, "SavePreview");
                _previewTexture = tex;
                _previewSampled = sampled;
                _previewW = image.Width;
                _previewH = image.Height;
            }
        }
    }

    /// <summary>
    /// Releases the currently uploaded preview screenshot texture.
    /// </summary>
    public void Clear()
    {
        _previewFolder = null;
        _previewModified = default;
        _previewDecodeTask = null;
        _previewTexture?.Dispose();
        _previewTexture = null;
        _previewSampled = null;
        _previewW = _previewH = 0;
    }

    /// <summary>
    /// Draws the screenshot preview frame (showing <c>meitou-screenshot.png</c> when available): the whole picture letterboxed, or with
    /// <paramref name="fill"/> its middle covering the frame.
    /// </summary>
    public void Draw(KitCanvas canvas, SaveSlot? slot, UiRect r, float s, bool fill = false)
    {
        var t = canvas.Tokens;
        canvas.Renderer.Rect(r, UiTokens.Rgba(10, 8, 7, 0.92f), 5f * s, t.PlateRim, 1.2f * s);

        if (slot is null)
        {
            canvas.DrawCenteredText(Loc.Tr("No save selected"), r, 12f * s, t.GreyedBright);
            return;
        }

        if (_previewSampled is { } sampled && _previewW > 0 && _previewH > 0)
        {
            var inner = new UiRect(r.X + 2f * s, r.Y + 2f * s, r.Width - 4f * s, r.Height - 4f * s);
            if (fill)
            {
                canvas.Renderer.Texture(sampled, inner, CoverUv(inner), Vector4.One, radius: 3f * s);
                return;
            }

            float scale = MathF.Min(inner.Width / _previewW, inner.Height / _previewH);
            float dw = _previewW * scale;
            float dh = _previewH * scale;
            var dst = new UiRect(inner.X + (inner.Width - dw) * 0.5f, inner.Y + (inner.Height - dh) * 0.5f, dw, dh);
            canvas.Renderer.Texture(sampled, dst, new Vector4(0f, 0f, 1f, 1f), Vector4.One, radius: 3f * s);
            return;
        }

        string caption = !slot.Writable
            ? Loc.Tr("Original Kenshi save")
            : _previewDecodeTask is not null
                ? Loc.Tr("Loading preview...")
                : Loc.Tr("No preview screenshot yet");
        canvas.DrawCenteredText(caption, r, 12f * s, t.GreyedBright);
    }

    /// <summary>
    /// The part of the screenshot, as UV bounds, that covers <paramref name="box"/> whole: its middle, cropped at the sides or at top and
    /// bottom to the box's proportions.
    /// </summary>
    Vector4 CoverUv(UiRect box)
    {
        float picture = (float)_previewW / _previewH, wanted = box.Width / box.Height;
        float across = MathF.Min(1f, wanted / picture), down = MathF.Min(1f, picture / wanted);
        return new Vector4((1f - across) * 0.5f, (1f - down) * 0.5f, (1f + across) * 0.5f, (1f + down) * 0.5f);
    }

    /// <summary>
    /// Releases the uploaded screenshot.
    /// </summary>
    public void Dispose() => Clear();
}
