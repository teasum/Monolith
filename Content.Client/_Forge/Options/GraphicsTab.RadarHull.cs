using Content.Shared._Forge.CCVars;

namespace Content.Client.Options.UI.Tabs;

/// <summary>
/// Adds the radar ship hull detail setting on the graphics options tab.
/// </summary>
public sealed partial class GraphicsTab
{
    private void ForgeAddRadarHullMode()
    {
        Control.AddOptionDropDown(
            ForgeCCVars.RadarHullRenderMode,
            DropDownRadarHullMode,
            new List<OptionDropDownCVar<int>.ValueOption>
            {
                new(0, Loc.GetString("ui-options-forge-radar-hull-mode-off")),
                new(1, Loc.GetString("ui-options-forge-radar-hull-mode-simplified")),
                new(2, Loc.GetString("ui-options-forge-radar-hull-mode-full")),
            });
    }
}
