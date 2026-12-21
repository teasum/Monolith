using Content.Shared._Forge.Minigames;
using Robust.Shared.Reflection;

namespace Content.Server._Forge.Minigames;

/// <summary>
/// Auto-discovers all concrete <see cref="IForgeMinigameServerHandler"/> types via reflection.
/// Falls back to <see cref="DefaultForgeMinigameServerHandler"/> when a config has no dedicated handler.
/// </summary>
public sealed class ForgeMinigameServerRegistry
{
    private readonly Dictionary<Type, IForgeMinigameServerHandler> _handlers = new();

    public void Initialize(IReflectionManager reflection, IDynamicTypeFactory typeFactory)
    {
        _handlers.Clear();

        foreach (var type in reflection.GetAllChildren<IForgeMinigameServerHandler>())
        {
            if (type.IsAbstract || type.IsGenericTypeDefinition || type == typeof(DefaultForgeMinigameServerHandler))
                continue;

            if (typeFactory.CreateInstance(type) is IForgeMinigameServerHandler handler)
                _handlers[handler.ConfigType] = handler;
        }
    }

    public IForgeMinigameServerHandler Resolve(ForgeMinigameConfig config)
    {
        if (_handlers.TryGetValue(config.GetType(), out var exact))
            return exact;

        return DefaultForgeMinigameServerHandler.Instance;
    }

    public IForgeMinigameServerHandler Resolve(Type configType)
    {
        if (_handlers.TryGetValue(configType, out var exact))
            return exact;

        return DefaultForgeMinigameServerHandler.Instance;
    }
}
