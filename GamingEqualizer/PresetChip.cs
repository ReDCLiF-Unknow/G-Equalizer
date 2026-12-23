namespace GamingEqualizer;

/// <summary>A preset button, with a ✕ beside it when the preset is the user's own.</summary>
public static class PresetChip
{
    public static (ToggleButton Chip, Control Container) Create(
        Control owner, string name, Action onClick, Action? onDelete)
    {
        var chip = new ToggleButton
        {
            Content = name,
            Theme   = (ControlTheme)owner.FindResource("ChipTheme")!
        };
        chip.Click += (_, _) => onClick();
        if (onDelete == null) return (chip, chip);

        var delete = new Button
        {
            Content           = "✕",
            FontSize          = 9,
            Width             = 16,
            Height            = 16,
            Padding           = new Thickness(0),
            Margin            = new Thickness(-6, 0, 4, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Theme             = (ControlTheme)owner.FindResource("IconButtonTheme")!
        };
        ToolTip.SetTip(delete, $"Delete preset '{name}'");
        delete.Click += (_, _) => onDelete();

        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        panel.Children.Add(chip);
        panel.Children.Add(delete);
        return (chip, panel);
    }
}
