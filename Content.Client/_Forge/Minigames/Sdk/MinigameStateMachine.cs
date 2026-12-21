namespace Content.Client._Forge.Minigames;

/// <summary>
/// A discrete phase/screen inside a minigame scene (e.g., Ready -> Playing -> StageClear -> GameOver).
/// </summary>
public interface IMinigameState
{
    void OnEnter();
    void OnExit();
    void OnUpdate(float dt);
    void OnFixedUpdate(float fixedDt);
    void OnDraw(MinigameDrawContext draw);
}

/// <summary>
/// Minimal state machine helper owned by <see cref="ForgeMinigameSceneView"/>.
/// </summary>
public sealed class MinigameStateMachine
{
    public IMinigameState? Current { get; private set; }

    public void SetState(IMinigameState? next)
    {
        Current?.OnExit();
        Current = next;
        Current?.OnEnter();
    }

    public void Update(float dt)
    {
        Current?.OnUpdate(dt);
    }

    public void FixedUpdate(float fixedDt)
    {
        Current?.OnFixedUpdate(fixedDt);
    }

    public void Draw(MinigameDrawContext draw)
    {
        Current?.OnDraw(draw);
    }

    public void Clear()
    {
        Current?.OnExit();
        Current = null;
    }
}
