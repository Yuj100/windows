using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Servera.Look;

namespace Servera.Pages;

/// <summary>A place whose page this app does not have yet.</summary>
internal sealed partial class ComingPage : UserControl
{
    public ComingPage(string name)
    {
        var words = new StackPanel { Spacing = 6, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        foreach (var text in new[] { Text.Say(name, "title", weight: FontWeights.SemiBold), Text.Say("This page is not in the Windows app yet.", "body", "fg-muted") })
        {
            text.HorizontalAlignment = HorizontalAlignment.Center;
            words.Children.Add(text);
        }
        Content = words;
    }
}
