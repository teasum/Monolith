using Content.Shared._Forge.Minigames;
using Robust.Shared.Reflection;

namespace Content.Client._Forge.Minigames;

/// <summary>
/// Auto-discovers all concrete <see cref="ForgeMinigameClientView"/> subclasses via reflection.
/// Supports both strongly typed <c>ForgeMinigameClientView&lt;TConfig&gt;</c> / <c>ForgeMinigameSceneView&lt;TConfig&gt;</c>
/// and zero-config <c>[ForgeMinigameId("...")]</c> views referenced by <see cref="CustomMinigameConfig"/>.
/// </summary>
public sealed class ForgeMinigameClientRegistry
{
    private readonly Dictionary<Type, Type> _viewsByConfig = new();
    private readonly Dictionary<string, Type> _viewsById = new(StringComparer.OrdinalIgnoreCase);

    public void Initialize(IReflectionManager reflection)
    {
        _viewsByConfig.Clear();
        _viewsById.Clear();

        foreach (var type in reflection.GetAllChildren<ForgeMinigameClientView>())
        {
            if (type.IsAbstract || type.IsGenericTypeDefinition)
                continue;

            var idAttr = Attribute.GetCustomAttribute(type, typeof(ForgeMinigameIdAttribute)) as ForgeMinigameIdAttribute;
            if (idAttr != null && !string.IsNullOrWhiteSpace(idAttr.Id))
                _viewsById[idAttr.Id] = type;

            var configType = FindConfigType(type);
            if (configType != null)
                _viewsByConfig[configType] = type;
        }
    }

    public ForgeMinigameClientView? TryCreate(ForgeMinigameConfig config, IDynamicTypeFactory typeFactory)
    {
        Type? viewType = null;
        if (config is CustomMinigameConfig custom)
        {
            if (!_viewsById.TryGetValue(custom.ViewId, out viewType))
                return null;
        }
        else
        {
            _viewsByConfig.TryGetValue(config.GetType(), out viewType);
        }

        if (viewType == null)
            return null;

        return typeFactory.CreateInstance(viewType) as ForgeMinigameClientView;
    }

    private static Type? FindConfigType(Type viewType)
    {
        var cur = viewType.BaseType;
        while (cur != null && cur != typeof(object))
        {
            if (cur.IsGenericType)
            {
                var def = cur.GetGenericTypeDefinition();
                if (def == typeof(ForgeMinigameClientView<>) || def == typeof(ForgeMinigameSceneView<>))
                    return cur.GetGenericArguments()[0];
            }

            cur = cur.BaseType;
        }

        return null;
    }
}
