namespace Laravel.Tests.TestSupport;

public static class SchemaStageReachability
{
    public static IReadOnlySet<Type> Unmapped(Type root, IReadOnlyDictionary<Type, Type> mapping, IReadOnlySet<Type>? excluded = null)
        => Reachable(root, excluded).Where(stage => !mapping.ContainsKey(stage)).ToHashSet();

    public static IReadOnlySet<Type> Reachable(Type root, IReadOnlySet<Type>? excluded = null)
    {
        var pending = new Stack<Type>();
        var visited = new HashSet<Type>();
        pending.Push(root);

        while (pending.TryPop(out var stage))
        {
            if (excluded?.Contains(stage) == true || !visited.Add(stage))
                continue;

            foreach (var inherited in stage.GetInterfaces())
            {
                if (inherited.Namespace?.StartsWith("FluentMigrator.Builders", StringComparison.Ordinal) == true)
                    pending.Push(inherited);
            }

            foreach (var method in stage.GetMethods())
            {
                var next = method.ReturnType;
                if (next.Namespace?.StartsWith("FluentMigrator.Builders", StringComparison.Ordinal) == true)
                    pending.Push(next);
            }
        }

        return visited;
    }
}
