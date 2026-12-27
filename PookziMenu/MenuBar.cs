using System;
using System.Collections.Generic;
using Dalamud.Interface.Windowing;

namespace PookziMenu;

/// <summary>Everything the menu is made of, ready to be put in a window system.</summary>
internal sealed class MenuBar : IDisposable
{
    private readonly Menu menu;

    public IReadOnlyList<Window> Windows { get; }
    public SettingsWindow Settings { get; }

    public MenuBar(Configuration config, Action? options = null, Placement? place = null)
    {
        Theme.UserScale = config.Scale;
        Fonts.Load();
        menu = new Menu(config);
        var picker = new PickerWindow(menu);
        var buttons = new ButtonFrame(config, menu, place ?? ButtonFrame.UsualPlace);
        var panel = new PanelFrame(config, menu, buttons, picker.Show, options ?? (() => Settings!.Toggle()));
        Windows = [buttons, panel, picker];
        Settings = new SettingsWindow(config, picker, buttons, panel);
    }

    public void Dispose()
    {
        menu.Dispose();
        FlatIcon.Drop();
        Fonts.Unload();
    }
}
