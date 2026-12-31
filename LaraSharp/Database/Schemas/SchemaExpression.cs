namespace LaraSharp.Database.Schemas;

public sealed class SchemaExpression
{

    private SchemaExpression(ExpressionKind kind, object? value = null, SchemaExpression? left = null, SchemaExpression? right = null)
    {
        Kind = kind;
        Value = value;
        Left = left;
        Right = right;
    }

    internal ExpressionKind Kind { get; }
    internal object? Value { get; }
    internal SchemaExpression? Left { get; }
    internal SchemaExpression? Right { get; }

    internal bool IsText
        => Kind is ExpressionKind.Text or ExpressionKind.TextColumn or ExpressionKind.Concat;

    internal bool HasColumn
        => Kind is ExpressionKind.NumberColumn or ExpressionKind.TextColumn
           || Left?.HasColumn == true || Right?.HasColumn == true;

    internal SchemaExpression RenameColumn(string oldName, string newName, IEqualityComparer<string> comparer)
    {
        var value = Kind is ExpressionKind.NumberColumn or ExpressionKind.TextColumn
                    && comparer.Equals((string?)Value, oldName) ? newName : Value;

        return new SchemaExpression(Kind, value, Left?.RenameColumn(oldName, newName, comparer), Right?.RenameColumn(oldName, newName, comparer));
    }

    public static SchemaExpression Number(long value)
        => new(ExpressionKind.Number, value);
    public static SchemaExpression Text(string value)
    {
        ArgumentNullException.ThrowIfNull(value);

        if (value.Contains('\0'))
        {
            throw new ArgumentException("Text must not contain a NUL character.", nameof(value));
        }

        return new SchemaExpression(ExpressionKind.Text, value);
    }
    public static SchemaExpression NumberColumn(string name)
        => Column(ExpressionKind.NumberColumn, name);
    public static SchemaExpression TextColumn(string name)
        => Column(ExpressionKind.TextColumn, name);
    public static SchemaExpression Add(SchemaExpression left, SchemaExpression right)
        => Binary(ExpressionKind.Add, left, right, false);
    public static SchemaExpression Subtract(SchemaExpression left, SchemaExpression right)
        => Binary(ExpressionKind.Subtract, left, right, false);
    public static SchemaExpression Multiply(SchemaExpression left, SchemaExpression right)
        => Binary(ExpressionKind.Multiply, left, right, false);
    public static SchemaExpression Divide(SchemaExpression left, SchemaExpression right)
        => Binary(ExpressionKind.Divide, left, right, false);
    public static SchemaExpression Concat(SchemaExpression left, SchemaExpression right)
        => Binary(ExpressionKind.Concat, left, right, true);

    private static SchemaExpression Column(ExpressionKind kind, string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        if (name.Contains('\0'))
        {
            throw new ArgumentException("Column names must not contain a NUL character.", nameof(name));
        }

        return new SchemaExpression(kind, name);
    }

    private static SchemaExpression Binary(ExpressionKind kind, SchemaExpression left, SchemaExpression right, bool text)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);

        if (left.IsText != text || right.IsText != text)
        {
            throw new ArgumentException("Expression operands must have compatible types.");
        }

        return new SchemaExpression(kind, left: left, right: right);
    }

    internal enum ExpressionKind
    {
        Number,
        Text,
        NumberColumn,
        TextColumn,
        Add,
        Subtract,
        Multiply,
        Divide,
        Concat
    }
}