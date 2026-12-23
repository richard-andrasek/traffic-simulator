using Godot;
using Traffic.Core;

/// <summary>Owns the Simulation and editor state, drives the simulation each frame and runs the bottom bar.</summary>
public partial class Main : Node2D
{
    const string BarPath = "UI/Layout/BottomBar/HBox/";

    public Simulation Simulation { get; } = new();
    public EditorState State { get; } = new();

    Button playPause = null!;
    Label status = null!;
    TopBar topBar = null!;

    public override void _Ready()
    {
        GetTree().AutoAcceptQuit = false; // closing the window asks about unsaved changes first
        GetNode<RoadsView>("Roads").Init(this);
        GetNode<SelectTool>("SelectTool").Init(this);
        GetNode<DrawRoadTool>("DrawRoadTool").Init(this);
        GetNode<SignTool>("SignTool").Init(this);
        GetNode<JunctionSignTool>("JunctionSignTool").Init(this);
        GetNode<TrafficLightTool>("TrafficLightTool").Init(this);
        GetNode<CarsView>("Cars").Init(this);
        GetNode<LeftToolbar>("UI/Layout/Middle/LeftToolbar").Init(this);
        topBar = GetNode<TopBar>("UI/Layout/TopBar");
        topBar.Init(this);

        playPause = GetNode<Button>(BarPath + "PlayPause");
        status = GetNode<Label>(BarPath + "Status");
        playPause.Pressed += TogglePause;
        foreach (int speed in new[] { 1, 2, 4, 8 })
            GetNode<Button>($"{BarPath}Speed{speed}x").Pressed += () => Simulation.Clock.SpeedMultiplier = speed;
    }

    // _Process, not _PhysicsProcess: Core's clock decides how many fixed steps to run.
    public override void _Process(double delta)
    {
        State.Prune(Simulation);
        Simulation.Advance(delta);
        var time = TimeSpan.FromSeconds(Simulation.SimTimeSeconds);
        status.Text = $"Time {(int)time.TotalHours:00}:{time:mm\\:ss}   Tick {Simulation.Tick}   Cars {Simulation.Cars.Count}";
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event.IsActionPressed("toggle_pause"))
            TogglePause();
    }

    public override void _Notification(int what)
    {
        if (what == NotificationWMCloseRequest)
            topBar.Guard(() => GetTree().Quit());
    }

    void TogglePause()
    {
        Simulation.Clock.Paused = !Simulation.Clock.Paused;
        playPause.Text = Simulation.Clock.Paused ? "▶" : "❚❚";
    }
}
