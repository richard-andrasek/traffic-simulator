using Godot;
using Traffic.Core;

/// <summary>File menu: New, Open, Save, Save As, with an unsaved-changes prompt; the Driver… button. Also keeps the window title.</summary>
public partial class TopBar : PanelContainer
{
    const string AppName = "Traffic Simulator";
    const string Extension = ".traffic";
    enum MenuItem { New, Open, Save, SaveAs }

    Main main = null!;
    string? path;
    RoadNetwork savedNetwork = null!;
    long savedVersion;
    TraitSettings savedDrivers = null!;
    FileDialog fileDialog = null!;
    AcceptDialog errorDialog = null!;
    ConfirmationDialog unsavedDialog = null!;
    Action? afterSave;   // continues New / Open / Quit once a save they asked for succeeds
    Action? afterPrompt; // the action waiting on the unsaved-changes prompt

    RoadNetwork Network => main.Simulation.Network;
    bool HasUnsavedChanges => Network != savedNetwork || Network.Version != savedVersion || main.Simulation.Drivers != savedDrivers;

    public void Init(Main main)
    {
        this.main = main;
        savedNetwork = Network;
        savedVersion = Network.Version;
        savedDrivers = main.Simulation.Drivers;

        var menu = new MenuButton { Text = "File" };
        PopupMenu popup = menu.GetPopup();
        popup.AddItem("New", (int)MenuItem.New, (Key)KeyModifierMask.MaskCtrl | Key.N);
        popup.AddItem("Open…", (int)MenuItem.Open, (Key)KeyModifierMask.MaskCtrl | Key.O);
        popup.AddItem("Save", (int)MenuItem.Save, (Key)KeyModifierMask.MaskCtrl | Key.S);
        popup.AddItem("Save As…", (int)MenuItem.SaveAs, (Key)(KeyModifierMask.MaskCtrl | KeyModifierMask.MaskShift) | Key.S);
        popup.IdPressed += id => OnMenu((MenuItem)id);
        var bar = new HBoxContainer();
        bar.AddChild(menu);
        var drivers = new DriverDialog();
        drivers.Init(main);
        AddChild(drivers);
        var driverButton = new Button { Text = "Driver…", Flat = true, FocusMode = FocusModeEnum.None };
        driverButton.Pressed += drivers.Open;
        bar.AddChild(driverButton);
        AddChild(bar);

        fileDialog = new FileDialog { Access = FileDialog.AccessEnum.Filesystem, UseNativeDialog = true, Filters = [$"*{Extension} ; Traffic maps"] };
        fileDialog.FileSelected += OnFileSelected;
        errorDialog = new AcceptDialog { Title = AppName };
        unsavedDialog = new ConfirmationDialog { Title = AppName, DialogText = "Save changes to this map?", OkButtonText = "Save" };
        unsavedDialog.AddButton("Don't save", right: true, action: "discard");
        unsavedDialog.Confirmed += () => Save(afterPrompt);
        unsavedDialog.CustomAction += action =>
        {
            unsavedDialog.Hide();
            afterPrompt?.Invoke();
        };
        AddChild(fileDialog);
        AddChild(errorDialog);
        AddChild(unsavedDialog);
    }

    public override void _Process(double delta)
    {
        string title = $"{(path is null ? "Untitled" : System.IO.Path.GetFileName(path))}{(HasUnsavedChanges ? "*" : "")} - {AppName}";
        if (GetWindow().Title != title)
            GetWindow().Title = title;
    }

    /// <summary>Runs next now, or after the user has saved or discarded unsaved changes.</summary>
    public void Guard(Action next)
    {
        if (!HasUnsavedChanges)
        {
            next();
            return;
        }
        afterPrompt = next;
        unsavedDialog.PopupCentered();
    }

    void OnMenu(MenuItem item)
    {
        switch (item)
        {
            case MenuItem.New:
                Guard(() => Replace(new RoadNetwork(), TraitSettings.Default, null));
                break;
            case MenuItem.Open:
                Guard(() => ShowFileDialog(FileDialog.FileModeEnum.OpenFile, null));
                break;
            case MenuItem.Save:
                Save(null);
                break;
            case MenuItem.SaveAs:
                ShowFileDialog(FileDialog.FileModeEnum.SaveFile, null);
                break;
        }
    }

    void Save(Action? then)
    {
        if (path is null)
            ShowFileDialog(FileDialog.FileModeEnum.SaveFile, then);
        else if (Write(path))
            then?.Invoke();
    }

    void ShowFileDialog(FileDialog.FileModeEnum mode, Action? then)
    {
        afterSave = then;
        fileDialog.FileMode = mode;
        fileDialog.PopupCentered(new Vector2I(800, 500));
    }

    void OnFileSelected(string file)
    {
        if (fileDialog.FileMode == FileDialog.FileModeEnum.OpenFile)
        {
            Read(file);
            return;
        }
        if (System.IO.Path.GetExtension(file) == "")
            file += Extension;
        if (Write(file))
            afterSave?.Invoke();
    }

    /// <summary>Writes to a temporary file first, so a failed save never damages the existing one.</summary>
    bool Write(string file)
    {
        try
        {
            string temporary = file + ".tmp";
            using (var stream = File.Create(temporary))
                MapFile.Save(Network, main.Simulation.Drivers, stream);
            File.Move(temporary, file, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ShowError($"Couldn't save {file}:\n{e.Message}");
            return false;
        }
        (path, savedNetwork, savedVersion, savedDrivers) = (file, Network, Network.Version, main.Simulation.Drivers);
        return true;
    }

    void Read(string file)
    {
        try
        {
            using var stream = File.OpenRead(file);
            var (network, drivers) = MapFile.Load(stream);
            Replace(network, drivers, file);
        }
        catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            ShowError($"Couldn't open {file}:\n{e.Message}");
        }
    }

    void Replace(RoadNetwork network, TraitSettings drivers, string? file)
    {
        main.Simulation.Reset(network);
        main.Simulation.Drivers = drivers;
        (path, savedNetwork, savedVersion, savedDrivers) = (file, network, network.Version, drivers);
        main.State.ClearSelection();
    }

    void ShowError(string message)
    {
        errorDialog.DialogText = message;
        errorDialog.PopupCentered();
    }
}
