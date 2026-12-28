using System;
using Dalamud.Interface;

namespace PookziAutoSorter.Suite;

/// <summary>
/// One tool in the suite. You'll normally inherit <see cref="Module{TConfig}"/>
/// rather than implementing this directly. Any class implementing IModule with a
/// parameterless constructor is found and loaded automatically.
/// </summary>
public interface IModule : IDisposable
{
    /// <summary>Stable id, used for the config file name and "/pookzi &lt;id&gt;". Don't change it later.</summary>
    string Id { get; }
    string Name { get; }
    string Description { get; }
    FontAwesomeIcon Icon { get; }
    bool DefaultEnabled { get; }
    bool Testing { get; }

    void Initialize(ModuleHost host);
    void Enable();
    void Disable();

    /// <summary>Draws this module's options page inside the suite window.</summary>
    void DrawSettings();

    /// <summary>Handles "/pookzi &lt;id&gt; args". By default this opens the module's page.</summary>
    void OnCommand(string args);

    /// <summary>Called when the suite window closes, e.g. to lock movable frames.</summary>
    void OnSuiteWindowClosed();
}
