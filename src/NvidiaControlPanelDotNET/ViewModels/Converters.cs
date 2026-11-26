using Avalonia.Data.Converters;
using Avalonia.Media;

namespace NvidiaControlPanelDotNET.ViewModels;

public static class Converters
{
    /// <summary>Unapplied edits render in italics.</summary>
    public static readonly IValueConverter DirtyToItalic =
        new FuncValueConverter<bool, FontStyle>(dirty => dirty ? FontStyle.Italic : FontStyle.Normal);
}
