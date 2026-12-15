namespace Laravel.Database.Models;

public interface IGeneratedModelRegistry
{
    abstract static IReadOnlyList<Type> Models { get; }
}
