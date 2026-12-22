using System.Numerics;
using Content.Shared._Forge.Minigames;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;

namespace Content.Client._Forge.Minigames.UI;

/// <summary>
/// Game catalog picker window shown when a multi-game <see cref="ForgeMinigameHostComponent"/> is activated.
/// </summary>
public sealed class ForgeMinigameCatalogWindow : DefaultWindow
{
    public ForgeMinigameCatalogWindow(
        ForgeMinigameCatalogOpenNetworkEvent catalog,
        Action<string, bool> onSelect)
    {
        Title = catalog.Title;
        MinSize = new Vector2(360f, 240f);

        var list = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 6,
        };

        foreach (var entry in catalog.Games)
        {
            var row = new PanelContainer
            {
                PanelOverride = ForgeMinigameHostHelpers.CreateFlatStyle(
                    Color.FromHex("#1A202C"),
                    Color.FromHex("#3A485E"),
                    marginH: 8,
                    marginV: 6),
            };

            var rowBox = new BoxContainer
            {
                Orientation = BoxContainer.LayoutOrientation.Horizontal,
                SeparationOverride = 8,
            };

            var info = new BoxContainer
            {
                Orientation = BoxContainer.LayoutOrientation.Vertical,
                HorizontalExpand = true,
            };
            info.AddChild(new Label { Text = entry.Title });
            if (entry.BestScore > 0)
            {
                info.AddChild(new Label
                {
                    Text = Loc.GetString(
                        "forge-minigame-catalog-best",
                        ("score", entry.BestScore),
                        ("player", entry.BestPlayer ?? "?")),
                    FontColorOverride = Color.FromHex("#F5C451"),
                });
            }
            rowBox.AddChild(info);

            if (entry.CanSpectate)
            {
                var specBtn = new Button { Text = Loc.GetString("forge-minigame-btn-spectate") };
                specBtn.OnPressed += _ =>
                {
                    onSelect(entry.PrototypeId, true);
                    Close();
                };
                rowBox.AddChild(specBtn);
            }

            var playBtn = new Button { Text = Loc.GetString("forge-minigame-btn-play") };
            playBtn.OnPressed += _ =>
            {
                onSelect(entry.PrototypeId, false);
                Close();
            };
            rowBox.AddChild(playBtn);

            row.AddChild(rowBox);
            list.AddChild(row);
        }

        Contents.AddChild(new ScrollContainer
        {
            HorizontalExpand = true,
            VerticalExpand = true,
            Children = { list },
        });
    }
}
