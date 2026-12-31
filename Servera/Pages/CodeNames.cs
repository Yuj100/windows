using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Servera.Core;
using Servera.Core.Model;
using Servera.Look;

namespace Servera.Pages;

/// <summary>The files of a function. One is a name, a few stand in a line, and many in a column by their folders.</summary>
internal sealed partial class CodeNames : UserControl
{
    private readonly Dictionary<string, (Button Button, Border Ground, TextBlock Name)> _names = [];
    private string? _open;

    /// <param name="column">There are many, and there is room for them beside the code.</param>
    public CodeNames(FunctionCode code, bool column, bool wide, Action<string> choose)
    {
        IsTabStop = false;
        var files = code.Ordered;
        if (files.Count < 2)
        {
            var title = Text.Say(files.FirstOrDefault()?.Path ?? "", weight: FontWeights.Medium);
            title.Margin = new(wide ? 60 : 20, 0, 0, 0);
            AutomationProperties.SetHeadingLevel(title, AutomationHeadingLevel.Level2);
            Content = title;
            return;
        }
        var all = new StackPanel { Orientation = column ? Orientation.Vertical : Orientation.Horizontal, Spacing = 2, Padding = column ? new(20, 12, 12, 24) : new(wide ? 46 : 6, 0, 12, 0) };
        foreach (var folder in code.Folders)
        {
            if (column && folder.Key != "")
            {
                var name = Text.Say(folder.Key, "caption", "fg-subtle");
                name.Margin = new(14, 14, 14, 4);
                AutomationProperties.SetHeadingLevel(name, AutomationHeadingLevel.Level3);
                all.Children.Add(name);
            }
            foreach (var file in folder) all.Children.Add(Of(file, column, choose));
        }
        // Before it is laid out nothing can be brought into view.
        Loaded += (_, _) => Bring(animated: false);
        Content = new ScrollViewer
        {
            Content = all,
            IsTabStop = false,
            HorizontalScrollMode = column ? ScrollMode.Disabled : ScrollMode.Auto,
            HorizontalScrollBarVisibility = column ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Hidden,
            VerticalScrollMode = column ? ScrollMode.Auto : ScrollMode.Disabled,
            VerticalScrollBarVisibility = column ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled,
        }.Named("Files");
    }

    /// <summary>The one that is open.</summary>
    public string? Open
    {
        set
        {
            var was = _open;
            _open = value;
            foreach (var path in new[] { was, value }) if (path != null && _names.TryGetValue(path, out var name)) Dress(path, name, near: false);
            Bring(animated: Motion.On);
        }
    }

    private void Bring(bool animated)
    {
        if (IsLoaded && _open != null && _names.TryGetValue(_open, out var name)) name.Button.StartBringIntoView(new() { AnimationDesired = animated });
    }

    /// <summary>The keys are on one of them, and were used to come there.</summary>
    public bool Keyed => _names.Values.Any(one => one.Button.FocusState == FocusState.Keyboard);

    private Button Of(CodeFile file, bool column, Action<string> choose)
    {
        var name = Text.Say(file.Name, weight: FontWeights.Medium);
        // Alone, a long name ends where its room does.
        FrameworkElement says = column || file.Folder == "" ? name : new StackPanel { Orientation = Orientation.Horizontal, Children = { Text.Say($"{file.Folder}/", ink: "fg-subtle"), name } };
        var ground = new Border { Height = 36, Padding = new(14, 0, 14, 0), CornerRadius = new(18), Child = says };
        var button = new Button { Content = ground, CornerRadius = new(18), HorizontalAlignment = column ? HorizontalAlignment.Stretch : HorizontalAlignment.Left, HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Center }.Bare().Named(file.Path);
        ToolTipService.SetToolTip(button, file.Path);
        button.Click += (_, _) => choose(file.Path);
        button.PointerEntered += (_, _) => Dress(file.Path, (button, ground, name), near: true);
        button.PointerExited += (_, _) => Dress(file.Path, (button, ground, name), near: false);
        Dress(file.Path, _names[file.Path] = (button, ground, name), near: false);
        return button;
    }

    private void Dress(string path, (Button Button, Border Ground, TextBlock Name) of, bool near)
    {
        var open = path == _open;
        (of.Ground.Background, of.Name.Foreground) = (open ? Inks.Of("surface-2") : null, Inks.Of(open || near ? "fg" : "fg-muted"));
        AutomationProperties.SetItemStatus(of.Button, open ? "Open" : "");
    }
}
