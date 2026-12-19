using Godot;
using Traffic.Core;

/// <summary>The Driver… dialog: per trait an enable checkbox, a weight slider and its value. Non-modal: the simulation
/// keeps running while it's open, and changes apply to new cars at once.</summary>
public partial class DriverDialog : AcceptDialog
{
    public static readonly string[] Names =
        ["Aggression", "Inconsideration", "Rule breaking", "Distraction", "Intoxication", "Inexperience", "Impatience", "Indecision", "Unfamiliarity", "Slow reaction"];

    Main main = null!;
    readonly (CheckBox Enabled, HSlider Weight, Label Value)[] rows = new (CheckBox, HSlider, Label)[Personality.All.Length];

    public void Init(Main main)
    {
        this.main = main;
        (Title, OkButtonText, Exclusive) = ("Drivers", "Close", false);
        var box = new VBoxContainer();
        var grid = new GridContainer { Columns = 3 };
        box.AddChild(grid);
        foreach (Trait trait in Personality.All)
        {
            string tip = Personality.EitherOr.Contains(trait) ? "% of drivers" : "Average score of new drivers";
            var enabled = new CheckBox { Text = Names[(int)trait], FocusMode = Control.FocusModeEnum.None };
            var weight = new HSlider { MinValue = 0, MaxValue = 100, Step = 1, CustomMinimumSize = new Vector2(160, 0), TooltipText = tip, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
            var value = new Label { CustomMinimumSize = new Vector2(32, 0), HorizontalAlignment = HorizontalAlignment.Right };
            enabled.Toggled += _ => Apply(trait);
            weight.ValueChanged += _ => Apply(trait);
            grid.AddChild(enabled);
            grid.AddChild(weight);
            grid.AddChild(value);
            rows[(int)trait] = (enabled, weight, value);
        }
        box.AddChild(new Label { Text = "Weight = the average score of new drivers\n(intoxication, unfamiliarity: % of drivers)." });
        AddChild(box);
        AddButton("Re-roll drivers on the road", right: false, action: "reroll");
        CustomAction += _ => main.Simulation.RerollDrivers();
    }

    /// <summary>Opens showing the current map's settings.</summary>
    public void Open()
    {
        foreach (Trait trait in Personality.All)
        {
            var (enabled, weight, _) = rows[(int)trait];
            enabled.SetPressedNoSignal(main.Simulation.Drivers[trait].Enabled);
            weight.SetValueNoSignal(main.Simulation.Drivers[trait].Weight);
            ShowRow(trait);
        }
        PopupCentered();
    }

    void Apply(Trait trait)
    {
        var (enabled, weight, _) = rows[(int)trait];
        main.Simulation.Drivers = main.Simulation.Drivers.With(trait, new(enabled.ButtonPressed, (float)weight.Value));
        ShowRow(trait);
    }

    void ShowRow(Trait trait)
    {
        var (enabled, weight, value) = rows[(int)trait];
        weight.Editable = enabled.ButtonPressed;
        weight.Modulate = enabled.ButtonPressed ? Colors.White : new Color(1, 1, 1, 0.4f);
        value.Text = enabled.ButtonPressed ? $"{weight.Value:0}" : "–";
    }
}
