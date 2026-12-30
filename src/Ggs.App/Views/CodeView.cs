using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Rendering;
using Ggs.App.Controls;
using Ggs.App.Models;

namespace Ggs.App.Views;

/// <summary>The C editor. Generated files open read-only.</summary>
public sealed class CodeView : UserControl
{
    private readonly TextEditor _text = new() { Name = "Script", ShowLineNumbers = true, Padding = new(8, 4) };
    private readonly TextBlock _note = new() { Classes = { "muted" }, VerticalAlignment = VerticalAlignment.Center, Margin = new(8, 0) };
    private readonly Dictionary<CodeFile, TextDocument> _documents = []; // each keeps its own undo history
    private CodeEditor? _code;
    private string? _folder;
    private bool _loading;

    public CodeView()
    {
        AutomationProperties.SetName(_text, "Code");
        _text.Options.ConvertTabsToSpaces = true;
        _text.Options.IndentationSize = 2;
        _text.TextArea.TextView.LineTransformers.Add(new CColours(_text));
        _text.TextArea.TextView.Margin = new(8, 0, 0, 0);
        _text.TextChanged += (_, _) => { if (!_loading && _code is not null) _code.Text = _text.Text; };
        ActualThemeVariantChanged += (_, _) => _text.TextArea.TextView.Redraw();
        var bar = new Border { Classes = { "bar" }, MinHeight = 42, Child = _note };
        DockPanel.SetDock(bar, Avalonia.Controls.Dock.Top);
        Content = new DockPanel { Children = { bar, _text } };
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_code is not null) _code.Show -= Show;
        _code = (DataContext as Studio)?.Code;
        if (_code is not null) _code.Show += Show;
        Show(null);
    }

    private void Show(int? line)
    {
        if (_code?.File is not { } file) return;
        if ((DataContext as Studio)!.Folder is var folder && folder != _folder) { _documents.Clear(); _folder = folder; }
        _loading = true;
        if (!_documents.TryGetValue(file, out var document)) _documents[file] = document = new(_code.Text);
        else if (document.Text != _code.Text) document.Text = _code.Text;
        if (_text.Document != document) _text.Document = document;
        _text.IsReadOnly = file.IsGenerated;
        _note.Text = file.IsGenerated ? "GGS makes this from your events, so it can be read but not changed." : $"scripts/{file.Title} is yours. GGS only saves what you type here.";
        _loading = false;
        if (line is not { } n || n < 1 || n > document.LineCount) return;
        _text.TextArea.Caret.Offset = document.GetLineByNumber(n).Offset;
        _text.ScrollToLine(n);
        _text.Focus();
    }

    internal void Insert(string words)
    {
        if (_text.IsReadOnly) return;
        _text.Document.Replace(_text.SelectionStart, _text.SelectionLength, words);
        _text.Focus();
    }
}

/// <summary>Colours C with the app's own colours, so it reads well in both themes.</summary>
internal sealed partial class CColours(TextEditor editor) : DocumentColorizingTransformer
{
    [GeneratedRegex(@"(?<note>/\*[\s\S]*?(?:\*/|\z)|//[^\n]*)|(?<text>""(?:\\.|[^""\\\n])*""?|'(?:\\.|[^'\\\n])*'?)|(?<name>^[ \t]*\#[ \t]*\w+|\b(?:break|case|char|const|continue|default|do|else|enum|extern|for|goto|if|int|long|return|short|signed|sizeof|static|struct|switch|typedef|union|unsigned|void|volatile|while)\b)|(?<number>\b(?:0x[0-9A-Fa-f]+|\d+)\w*)", RegexOptions.Multiline)]
    private static partial Regex Parts();

    private ITextSourceVersion? _version;
    private MatchCollection? _parts;

    protected override void ColorizeLine(DocumentLine line)
    {
        var document = CurrentContext.Document;
        // A comment can start many lines up, so the whole text is matched once after each change.
        if (_parts is null || _version is null || !_version.BelongsToSameDocumentAs(document.Version) || _version.CompareAge(document.Version) != 0)
            (_parts, _version) = (Parts().Matches(document.Text), document.Version);
        foreach (Match m in _parts)
        {
            if (m.Index >= line.EndOffset) break;
            int from = Math.Max(m.Index, line.Offset), to = Math.Min(m.Index + m.Length, line.EndOffset);
            if (from >= to) continue;
            string colour = m.Groups["note"].Success ? "Muted" : m.Groups["text"].Success ? "Success" : m.Groups["name"].Success ? "Accent" : "Warning";
            ChangeLinePart(from, to, e => e.TextRunProperties.SetForegroundBrush(editor.Token(colour)));
        }
    }
}

/// <summary>The user's scripts, and the C that GGS makes.</summary>
public sealed class CodeSide : UserControl
{
    private readonly ListBox _files = new() { Name = "ScriptList", DisplayMemberBinding = new Avalonia.Data.Binding(nameof(CodeFile.Title)) };
    private CodeEditor? _code;
    private bool _updating;

    public CodeSide()
    {
        AutomationProperties.SetName(_files, "Files");
        _files.SelectionChanged += (_, _) => { if (!_updating && _files.SelectedItem is CodeFile f) _code?.Select(f); };
        var add = new Button { Content = "New script", HorizontalAlignment = HorizontalAlignment.Stretch };
        add.Click += async (_, _) => { if (_code is not null) await _code.AddAsync(); };
        var status = new StatusLine { Margin = new(0, 12, 0, 0) };
        DockPanel.SetDock(status, Avalonia.Controls.Dock.Bottom);
        Content = new DockPanel { Margin = new(12), Children = { status, new ScrollViewer { Content = new StackPanel { Spacing = 8, Children = { _files, add } } } } };
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_code is not null) _code.Show -= Show;
        _code = (DataContext as Studio)?.Code;
        if (_code is not null) _code.Show += Show;
        Show(null);
    }

    private void Show(int? line)
    {
        if (_code is null) return;
        _updating = true;
        if (!ReferenceEquals(_files.ItemsSource, _code.Files)) _files.ItemsSource = _code.Files;
        _files.SelectedItem = _code.File;
        _updating = false;
    }
}

/// <summary>What a script can call. Clicking one puts it at the cursor.</summary>
public sealed class CodeHelp : UserControl
{
    public CodeHelp()
    {
        var list = new StackPanel { Margin = new(12), Spacing = 8, Children = { new TextBlock { Classes = { "body", "muted" }, TextWrapping = TextWrapping.Wrap, Text = "Click one to put it in your script. ROOM_, OBJECT_ and VAR_ names are in \"Names, as C\"." } } };
        foreach (var (call, help) in CodeEditor.Calls)
        {
            var row = new Button { Classes = { "row" }, Content = new StackPanel { Spacing = 2, Children = { new TextBlock { Classes = { "code" }, Text = call, TextWrapping = TextWrapping.Wrap }, new TextBlock { Classes = { "muted" }, Text = help, TextWrapping = TextWrapping.Wrap } } } };
            AutomationProperties.SetName(row, call);
            row.Padding = new(12, 8);
            row.Click += (_, _) => Avalonia.VisualTree.VisualExtensions.GetVisualDescendants((Visual)TopLevel.GetTopLevel(this)!).OfType<CodeView>().FirstOrDefault()?.Insert(call);
            list.Children.Add(row);
        }
        Content = new ScrollViewer { Content = list };
    }
}
