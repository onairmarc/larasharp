using Laravel.Database;

namespace Laravel.Tests.TestSupport;

internal sealed class ColonMigrationParameterSyntax : IMigrationParameterSyntax
{
    public string ParameterName(int index) => $"p{index}";

    public string Placeholder(int index) => $":p{index}";
}
