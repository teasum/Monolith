using System.Numerics;
using Content.Shared._Forge.Minigames;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._Forge.Minigames.Views.Templates;

/// <summary>
/// Robust UI-based template view demonstrating non-Canvas controls AND dual authority support
/// (both <see cref="ForgeMinigameAuthorityMode.ClientSimulatedValidated"/> and
/// <see cref="ForgeMinigameAuthorityMode.ServerAuthoritative"/>).
/// </summary>
public sealed class SequenceView : ForgeMinigameClientView<SequenceMinigameConfig>
{
    private readonly BoxContainer _root;
    private readonly BoxContainer _sequenceRow;
    private readonly BoxContainer _buttonsRow;
    private readonly Label _statusLabel;

    private int[] _localSequence = Array.Empty<int>();
    private int _localIndex;
    private int _localMistakes;
    private float _memoryElapsed;
    private bool _memoryHidden;
    private bool _finished;
    private readonly List<SequenceStepSample> _steps = new();

    private SequenceStateSnapshot? _serverSnapshot;

    public override Control RootControl => _root;

    public SequenceView()
    {
        _root = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 10,
            HorizontalExpand = true,
            VerticalExpand = true,
            Margin = new Thickness(8),
        };

        _statusLabel = new Label
        {
            HorizontalAlignment = Control.HAlignment.Center,
            FontColorOverride = Color.FromHex("#C5D3E8"),
        };
        _root.AddChild(_statusLabel);

        _sequenceRow = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = 6,
            HorizontalAlignment = Control.HAlignment.Center,
        };
        _root.AddChild(_sequenceRow);

        _buttonsRow = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = 8,
            HorizontalAlignment = Control.HAlignment.Center,
        };
        _root.AddChild(_buttonsRow);
    }

    public override void OnStart(ForgeMinigameClientContext context)
    {
        _steps.Clear();
        _localIndex = 0;
        _localMistakes = 0;
        _memoryElapsed = 0f;
        _memoryHidden = false;
        _finished = false;
        _serverSnapshot = null;

        if (context.Authority == ForgeMinigameAuthorityMode.ClientSimulatedValidated)
        {
            _localSequence = SequenceMath.GenerateSequence(context.Seed, Config, context.DifficultyMultiplier);
            RebuildButtons(SequenceMath.EffectiveSymbolCount(Config), Config.LabelStyle);
            RefreshSequenceDisplay(_localSequence, _localIndex, false, _localMistakes, Math.Clamp(Config.MaxMistakes, 0, 10));
        }
        else
        {
            RebuildButtons(SequenceMath.EffectiveSymbolCount(Config), Config.LabelStyle);
            _statusLabel.Text = Loc.GetString("forge-minigame-sequence-waiting");
        }
    }

    public override void OnFrameUpdate(float dt)
    {
        if (_finished || Context.Authority != ForgeMinigameAuthorityMode.ClientSimulatedValidated)
            return;

        if (Config.Mode == SequenceMode.MemoryRecall && !_memoryHidden)
        {
            _memoryElapsed += dt;
            if (_memoryElapsed >= MathF.Max(1.0f, Config.FlashDuration * _localSequence.Length))
            {
                _memoryHidden = true;
                RefreshSequenceDisplay(_localSequence, _localIndex, true, _localMistakes, Math.Clamp(Config.MaxMistakes, 0, 10));
            }
        }
    }

    public override void OnServerSnapshot(ForgeMinigameStateSnapshot snapshot)
    {
        if (snapshot is not SequenceStateSnapshot seq)
            return;

        _serverSnapshot = seq;
        RefreshSequenceDisplay(seq.Sequence, seq.CurrentIndex, seq.HideSymbols, seq.Mistakes, seq.MaxMistakes);
        Context.SetHudScore(seq.CurrentIndex * 100);
        if (!seq.LastInputCorrect && seq.InputsReceived > 0)
            Context.PlaySound("/Audio/Machines/buzz-two.ogg", -6f);
    }

    private void RebuildButtons(int symbolCount, SequenceLabelStyle style)
    {
        _buttonsRow.RemoveAllChildren();
        for (var i = 0; i < symbolCount; i++)
        {
            var symbol = i;
            var btn = new Button
            {
                Text = SequenceMath.GetSymbolLabel(style, symbol),
                MinSize = new Vector2(48f, 44f),
                Disabled = Context.IsSpectator,
            };
            btn.OnPressed += _ => OnSymbolPressed(symbol);
            _buttonsRow.AddChild(btn);
        }
    }

    private void OnSymbolPressed(int symbol)
    {
        if (_finished || Context.IsSpectator || Context.IsPaused)
            return;

        if (Context.Authority == ForgeMinigameAuthorityMode.ServerAuthoritative)
        {
            Context.PlaySound("/Audio/Machines/beep.ogg", -8f);
            Context.SendInput(new SequenceStepInput(symbol));
            return;
        }

        if (Config.Mode == SequenceMode.MemoryRecall && !_memoryHidden)
        {
            _memoryHidden = true;
        }

        var maxMistakes = Math.Clamp(Config.MaxMistakes, 0, 10);
        _steps.Add(new SequenceStepSample(symbol, Context.ElapsedSeconds));

        if (_localIndex < _localSequence.Length && symbol == _localSequence[_localIndex])
        {
            _localIndex++;
            Context.PlaySound("/Audio/Machines/beep.ogg", -6f);
            Context.SetHudScore(_localIndex * 100);
            Context.ReportProgress(_localIndex - 1, _localSequence.Length, 1f);
        }
        else
        {
            _localMistakes++;
            Context.PlaySound("/Audio/Machines/buzz-two.ogg", -6f);
            if (_localMistakes > maxMistakes)
            {
                _finished = true;
                Context.Complete(ForgeMinigameOutcome.Failed, 0f, _localIndex * 100, new SequenceProof(_steps));
                return;
            }
        }

        RefreshSequenceDisplay(_localSequence, _localIndex, _memoryHidden, _localMistakes, maxMistakes);

        if (_localIndex >= _localSequence.Length)
        {
            _finished = true;
            var quality = MinigameMath.Clamp01(1f - _localMistakes * 0.25f);
            var score = _localIndex * 100 + (_localMistakes == 0 ? 150 : 0);
            Context.Complete(ForgeMinigameOutcome.Succeeded, quality, score, new SequenceProof(_steps));
        }
    }

    private void RefreshSequenceDisplay(int[] seq, int currentIndex, bool hide, int mistakes, int maxMistakes)
    {
        _sequenceRow.RemoveAllChildren();
        var total = seq.Length > 0 ? seq.Length : SequenceMath.EffectiveLength(Config, Context.DifficultyMultiplier);
        if (_serverSnapshot != null && _serverSnapshot.HideSymbols)
            total = Math.Max(total, _serverSnapshot.CurrentIndex + 1);

        for (var i = 0; i < total; i++)
        {
            var done = i < currentIndex;
            var active = i == currentIndex;
            var bg = done
                ? Color.FromHex("#2E8B57")
                : active
                    ? Color.FromHex("#3B5580")
                    : Color.FromHex("#1D2430");
            var label = done || !hide
                ? (i < seq.Length ? SequenceMath.GetSymbolLabel(Config.LabelStyle, seq[i]) : "✓")
                : "?";

            var cell = new PanelContainer
            {
                MinSize = new Vector2(36f, 36f),
                PanelOverride = new StyleBoxFlat
                {
                    BackgroundColor = bg,
                    BorderColor = active ? Color.FromHex("#F6C945") : Color.FromHex("#4B5B76"),
                    BorderThickness = new Thickness(1),
                },
                Children =
                {
                    new Label
                    {
                        Text = label,
                        HorizontalAlignment = Control.HAlignment.Center,
                        VerticalAlignment = Control.VAlignment.Center,
                    },
                },
            };
            _sequenceRow.AddChild(cell);
        }

        _statusLabel.Text = Loc.GetString(
            "forge-minigame-sequence-status",
            ("step", Math.Min(currentIndex + 1, total)),
            ("total", total),
            ("mistakes", mistakes),
            ("max", maxMistakes));
    }

    public override void OnEnded(ForgeMinigameEndNetworkEvent args)
    {
        _finished = true;
    }
}
