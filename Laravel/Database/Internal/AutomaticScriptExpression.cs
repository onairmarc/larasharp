using System.ComponentModel.DataAnnotations;
using FluentMigrator;
using FluentMigrator.Expressions;

namespace Laravel.Database.Internal;

internal sealed class AutomaticScriptExpression(Type type, long version, MigrationDirection direction, IList<string> databaseNames)
    : ExecuteEmbeddedSqlScriptExpressionBase, IAutoNameExpression, IValidatableObject
{
    public long Version { get; } = version;

    public IList<string> AutoNames { get; set; } = [];

    public AutoNameContext AutoNameContext => AutoNameContext.EmbeddedResource;

    public Type MigrationType { get; } = type;

    public IList<string> DatabaseNames { get; } = databaseNames;

    public MigrationDirection Direction { get; } = direction;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (AutoNames.Count == 0)
            yield return new ValidationResult("The SQL script name cannot be empty.");
    }

    public override void ExecuteWith(IMigrationProcessor processor)
    {
        var assembly = MigrationType.Assembly;
        var resources = assembly.GetManifestResourceNames().Select(name => (name, assembly)).ToArray();
        var resource = GetQualifiedResourcePath(resources, AutoNames.ToArray());
        using var stream = resource.assembly.GetManifestResourceStream(resource.name)
            ?? throw new InvalidOperationException($"The resource {resource.name} could not be found in {resource.assembly.FullName}.");
        using var reader = new StreamReader(stream);

        Execute(processor, reader.ReadToEnd());
    }
}
