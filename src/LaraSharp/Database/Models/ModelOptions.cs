namespace LaraSharp.Database.Models;

public sealed class ModelOptions
{
    private readonly Dictionary<Type, IReadOnlyList<Type>> _registries = [];
    private bool _frozen;

    internal IReadOnlyList<Type> Models
        => _registries.Values.SelectMany(types => types).Distinct().ToArray();

    public void AddRegistry<TRegistry>() where TRegistry : IGeneratedModelRegistry
    {
        if (_frozen)
        {
            throw new InvalidOperationException("Model options are frozen.");
        }

        _registries.TryAdd(typeof(TRegistry), TRegistry.Models.ToArray());
    }

    internal IReadOnlyList<Type> Freeze()
    {
        _frozen = true;

        return _registries.Keys.OrderBy(type => type.AssemblyQualifiedName, StringComparer.Ordinal).ToArray();
    }
}