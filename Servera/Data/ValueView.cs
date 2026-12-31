using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Servera.Core;
using Servera.Core.Data;
using Servera.Look;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace Servera.Data;

/// <summary>A value whole: JSON as a tree, a picture as one, other bytes in words, and the rest as it is written.</summary>
internal static class ValueView
{
    /// <summary>So many letters of a value are laid out. All of it can be copied.</summary>
    public const int Most = 100_000;

    /// <param name="cut">Only its beginning is here.</param>
    public static FrameworkElement Of(GridCell cell, DataKind kind, bool cut, Ground on)
    {
        if (cell.Text is not { } text) return Word(cell.Word ?? "", on);
        if (text == "") return Word("empty", on);
        if (kind == DataKind.Binary && DataBytes.Of(text, cut) is { } bytes)
        {
            var says = Word(bytes.Says, on);
            return !bytes.Picture || cut ? says : Picture(DataBytes.Read(text), says);
        }
        if (!cut && JsonText.Parse(text) is { } json) return JsonTree.Of(json, text.Length, on);
        var written = Written(text.Length > Most ? text[..Most] : text, on);
        if (cut || text.Length > Most) written.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = " …", Foreground = Inks.Of("fg-subtle", on) });
        return text.Length <= Most ? written
            : new StackPanel { Spacing = 8, Children = { written, Word($"The first {Format.Count(Most)} of {Format.Count(text.Length)} characters. Copy takes all of them.", on) } };
    }

    /// <summary>Said about a value, and no value.</summary>
    public static TextBlock Word(string text, Ground on)
    {
        var says = Text.Say(text, "caption", "fg-subtle", on: on);
        (says.FontStyle, says.TextWrapping) = (Windows.UI.Text.FontStyle.Italic, TextWrapping.Wrap);
        (says.HorizontalAlignment, says.VerticalAlignment) = (HorizontalAlignment.Left, VerticalAlignment.Top);
        return says;
    }

    public static TextBlock Written(string text, Ground on)
    {
        var says = Text.Say("", "caption", on: on);
        (says.FontFamily, says.LineHeight, says.TextWrapping, says.IsTextSelectionEnabled) = (Text.Code, 20, TextWrapping.Wrap, true);
        (says.TextTrimming, says.VerticalAlignment) = (TextTrimming.None, VerticalAlignment.Top);
        if (text != "") says.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = text });
        return says;
    }

    /// <summary>As large as it is, up to a limit.</summary>
    /// <param name="says">What it is, under it.</param>
    public static StackPanel Picture(byte[] bytes, TextBlock says)
    {
        var frame = new Border { CornerRadius = new(DesignTokens.Corner("control")), HorizontalAlignment = HorizontalAlignment.Left, Visibility = Visibility.Collapsed };
        _ = Read();
        return new() { Spacing = 8, Children = { frame, says } };

        async Task Read()
        {
            try
            {
                using var stream = new InMemoryRandomAccessStream();
                await stream.WriteAsync(System.Runtime.InteropServices.WindowsRuntime.WindowsRuntimeBufferExtensions.AsBuffer(bytes));
                stream.Seek(0);
                var decoder = await BitmapDecoder.CreateAsync(stream);
                double wide = decoder.OrientedPixelWidth, tall = decoder.OrientedPixelHeight, part = Math.Min(1, Math.Min(480 / wide, 320 / tall));
                var picture = new BitmapImage();
                // A small file can hold a picture that fills the memory.
                if (part < 1) (picture.DecodePixelType, picture.DecodePixelWidth) = (DecodePixelType.Logical, (int)Math.Ceiling(wide * part));
                stream.Seek(0);
                await picture.SetSourceAsync(stream);
                frame.Child = new Image { Source = picture, Width = wide * part, Height = tall * part, Stretch = Stretch.Uniform }.Named(says.Text);
                frame.Visibility = Visibility.Visible;
            }
            // It only says it is one, or Windows cannot read its kind. Then its words are all there is.
            catch (Exception e) when (e is System.Runtime.InteropServices.COMException or ArgumentException or InvalidOperationException) { }
        }
    }
}
