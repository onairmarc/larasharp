using Microsoft.EntityFrameworkCore.Migrations.Operations;

namespace LaraSharp.Database.Schemas;

internal static class MySqlAnnotations
{
    public const string ValueGenerationStrategy = "MySql:ValueGenerationStrategy";

    public static void TranslateIdentity(AddColumnOperation column)
    {
        if (column[SchemaAnnotations.GeneratedIdentity] is true && column.FindAnnotation(ValueGenerationStrategy) is null)
        {
            column.AddAnnotation(ValueGenerationStrategy, 1);
        }
    }
}
