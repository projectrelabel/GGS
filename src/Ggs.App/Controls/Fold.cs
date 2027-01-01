using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.VisualTree;
using Ggs.App.Models;
using Ggs.App.Services;

namespace Ggs.App.Controls;

/// <summary>
/// A titled section of a side panel that folds away. It stays as it was left, in every project and
/// after a restart, because the preferences remember its key.
/// </summary>
public sealed class Fold : HeaderedContentControl
{
    public static readonly StyledProperty<bool> IsOpenProperty = AvaloniaProperty.Register<Fold, bool>(nameof(IsOpen), true);
    /// <summary>Folded away until the user opens it.</summary>
    public static readonly StyledProperty<bool> StartsFoldedProperty = AvaloniaProperty.Register<Fold, bool>(nameof(StartsFolded));
    /// <summary>What a question mark beside the title explains.</summary>
    public static readonly StyledProperty<string?> HelpProperty = AvaloniaProperty.Register<Fold, string?>(nameof(Help));
    private AppSettings? _settings;
    private Button? _head;

    /// <summary>What the preferences call it.</summary>
    public string Key { get; set; } = "";
    public bool StartsFolded { get => GetValue(StartsFoldedProperty); set => SetValue(StartsFoldedProperty, value); }
    public string? Help { get => GetValue(HelpProperty); set => SetValue(HelpProperty, value); }
    public bool IsOpen { get => GetValue(IsOpenProperty); set => SetValue(IsOpenProperty, value); }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        _head = e.NameScope.Find<Button>("PART_Head");
        if (_head is not null) _head.Click += (_, _) => { IsOpen = !IsOpen; _settings?.KeepFold(Key, !IsOpen, StartsFolded); };
        Tell();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _settings = this.GetVisualAncestors().OfType<Control>().Select(c => c.DataContext).OfType<Studio>().FirstOrDefault()?.Settings;
        if (_settings is not null) IsOpen = !_settings.IsFolded(Key, StartsFolded);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == StartsFoldedProperty && _settings is not null) IsOpen = !_settings.IsFolded(Key, StartsFolded);
        if (change.Property == IsOpenProperty || change.Property == HeaderProperty) Tell();
    }

    private void Tell() { if (_head is not null) AutomationProperties.SetName(_head, $"{Header}, {(IsOpen ? "open" : "folded away")}"); }
}
