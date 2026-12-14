using Godot;
using Traffic.Core;

/// <summary>Owns the Simulation, drives it each frame and runs the bottom bar.</summary>
public partial class Main : Node2D
{
    const string BarPath = "UI/BottomBar/HBox/";

    Simulation simulation = null!;
    Button playPause = null!;
    Label status = null!;

    public override void _Ready()
    {
        simulation = new Simulation();
        playPause = GetNode<Button>(BarPath + "PlayPause");
        status = GetNode<Label>(BarPath + "Status");

        playPause.Pressed += TogglePause;
        foreach (int speed in new[] { 1, 2, 4, 8 })
            GetNode<Button>($"{BarPath}Speed{speed}x").Pressed += () => simulation.Clock.SpeedMultiplier = speed;
    }

    // _Process, not _PhysicsProcess: Core's clock decides how many fixed steps to run.
    public override void _Process(double delta)
    {
        simulation.Advance(delta);
        var time = TimeSpan.FromSeconds(simulation.SimTimeSeconds);
        status.Text = $"Time {(int)time.TotalHours:00}:{time:mm\\:ss}   Tick {simulation.Tick}";
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event.IsActionPressed("toggle_pause"))
            TogglePause();
    }

    void TogglePause()
    {
        simulation.Clock.Paused = !simulation.Clock.Paused;
        playPause.Text = simulation.Clock.Paused ? "▶" : "❚❚";
    }
}
