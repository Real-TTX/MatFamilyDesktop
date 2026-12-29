using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using MatDesktop;
using MatFamilyDesktop.Core.Business;

namespace MatFamilyDesktop.Controls;

/// <summary>A photo of the server, loaded when it is there to be seen. The place it takes is known before.</summary>
internal sealed class PhotoView : Border
{
    private readonly CancellationTokenSource _gone = new();
    private readonly Image _image = new() { Stretch = Stretch.UniformToFill };
    private readonly Family _family;
    private readonly long _id;
    private readonly int _width;
    private bool _isAsked;

    /// <param name="width">As many pixels as are shown; a photo is decoded no larger.</param>
    public PhotoView(Family family, long id, int width, string name, Stretch stretch = Stretch.UniformToFill)
    {
        (_family, _id, _width, ClipToBounds, _image.Stretch) = (family, id, width, true, stretch);
        this.Use(BackgroundProperty, "Mat.Surface3").Use(CornerRadiusProperty, "Mat.Radius").Named(name);
        Child = _image;
    }

    protected override async void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (_isAsked) return;
        _isAsked = true;
        try
        {
            var data = await _family.PhotoAsync(_id, _gone.Token);
            var picture = await Task.Run(() => Decode(data, _width));
            if (_gone.IsCancellationRequested) picture?.Dispose();
            else _image.Source = picture;
        }
        catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException or Core.Server.FamilyException or NotConnectedException)
        {
            // Asked again when the page opens the next time.
            Child = new MatIcon { Icon = "image", Size = 28 }.Use(MatIcon.ForegroundProperty, "Mat.TextFaint");
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _gone.Cancel();
        (_image.Source as Bitmap)?.Dispose();
        _image.Source = null;
    }

    public static Bitmap? Decode(byte[] data, int width)
    {
        try
        {
            using var stream = new MemoryStream(data);
            return Bitmap.DecodeToWidth(stream, width);
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or IOException) { return null; }
    }
}
