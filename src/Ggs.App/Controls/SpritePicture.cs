using Avalonia.VisualTree;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Ggs.App.Models;
using Ggs.Core;

namespace Ggs.App.Controls;

/// <summary>The first picture of a sprite, which follows every change to it.</summary>
public sealed class SpritePicture : Decorator
{
    private readonly PixelImage _image = new();
    private Studio? _studio;
    private (Sprite?, Palette?, Target) _shown;
    private string? _sprite;

    public SpritePicture() => Child = _image;

    public Studio? Studio
    {
        get => _studio;
        set { Listen(false); _studio = value; if (this.IsAttachedToVisualTree()) Listen(true); Draw(); }
    }
    public string? Sprite { get => _sprite; set { _sprite = value; Draw(); } }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e) { base.OnAttachedToVisualTree(e); Listen(true); Draw(); }
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e) { base.OnDetachedFromVisualTree(e); Listen(false); }

    private void Listen(bool on)
    {
        if (_studio is null) return;
        _studio.ProjectChanged -= OnChanged;
        _studio.PropertyChanged -= OnStudioChanged;
        if (!on) return;
        _studio.ProjectChanged += OnChanged;
        _studio.PropertyChanged += OnStudioChanged;
    }
    private void OnChanged(Project? before) => Draw();
    private void OnStudioChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) { if (e.PropertyName == nameof(Models.Studio.Target)) Draw(); }

    private void Draw()
    {
        if (_studio is not { IsOpen: true } studio || _sprite is null || !studio.Project.Sprites.TryGetValue(_sprite, out var sprite)) { _shown = default; _image.Show(null); return; }
        var now = (sprite, studio.Project.Palettes[sprite.Palette], studio.Target);
        if (_shown == now) return;
        _shown = now;
        _image.Show((Picture.DrawFrame(studio.Project, sprite, new Cell(0), studio.Target), sprite.FrameWidth, sprite.FrameHeight));
    }

    /// <summary>A line of a list: the picture and the name.</summary>
    public static Control Line(Studio studio, string sprite) => new StackPanel
    {
        Orientation = Orientation.Horizontal, Spacing = 8,
        Children = { new SpritePicture { Width = 24, Height = 24, Studio = studio, Sprite = sprite }, new TextBlock { Text = sprite, VerticalAlignment = VerticalAlignment.Center } },
    };
}
