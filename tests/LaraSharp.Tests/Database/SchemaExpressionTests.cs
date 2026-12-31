using LaraSharp.Database.Schemas;
using Xunit;

namespace LaraSharp.Tests.Database;

public class SchemaExpressionTests
{
    [Theory]
    [InlineData("add")]
    [InlineData("subtract")]
    [InlineData("multiply")]
    [InlineData("divide")]
    [InlineData("concat")]
    public void Binary_CompatibleOperands_CreatesExpression(string operation)
    {
        var text = operation == "concat";
        var left = text ? SchemaExpression.TextColumn("name") : SchemaExpression.NumberColumn("amount");
        var right = text ? SchemaExpression.Text("'s") : SchemaExpression.Number(long.MinValue);

        var result = Apply(operation, left, right);

        Assert.Equal(operation, result.Kind.ToString(), true);
        Assert.Null(result.Value);
        Assert.Same(left, result.Left);
        Assert.Same(right, result.Right);
        Assert.Equal(text ? SchemaExpression.ExpressionKind.TextColumn : SchemaExpression.ExpressionKind.NumberColumn, left.Kind);
        Assert.Equal(text ? "name" : "amount", left.Value);
        Assert.Equal(text ? SchemaExpression.ExpressionKind.Text : SchemaExpression.ExpressionKind.Number, right.Kind);
        Assert.Equal(text ? "'s" : long.MinValue, right.Value);
        Assert.Null(left.Left);
        Assert.Null(left.Right);
        Assert.Null(right.Left);
        Assert.Null(right.Right);

        var nested = Apply(operation, result, right);
        Assert.Equal(result.Kind, nested.Kind);
        Assert.Same(result, nested.Left);
        Assert.Same(right, nested.Right);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RenameColumn_NestedExpression_RenamesMatchingColumnsOnly(bool text)
    {
        var column = text ? SchemaExpression.TextColumn("Name") : SchemaExpression.NumberColumn("Name");
        var other = text ? SchemaExpression.TextColumn("other") : SchemaExpression.NumberColumn("other");
        var literal = text ? SchemaExpression.Text("Name") : SchemaExpression.Number(42);
        var operation = text ? "concat" : "subtract";
        var expression = Apply(operation, Apply(operation, column, literal), Apply(operation, other, column));

        var renamed = expression.RenameColumn("name", "renamed", StringComparer.OrdinalIgnoreCase);

        Assert.Equal(expression.Kind, renamed.Kind);
        var left = Assert.IsType<SchemaExpression>(renamed.Left);
        var right = Assert.IsType<SchemaExpression>(renamed.Right);
        Assert.Equal(expression.Kind, left.Kind);
        Assert.Equal(expression.Kind, right.Kind);
        Assert.Equal(column.Kind, Assert.IsType<SchemaExpression>(left.Left).Kind);
        Assert.Equal("renamed", left.Left.Value);
        Assert.Equal(literal.Kind, Assert.IsType<SchemaExpression>(left.Right).Kind);
        Assert.Equal(literal.Value, left.Right.Value);
        Assert.Equal(other.Kind, Assert.IsType<SchemaExpression>(right.Left).Kind);
        Assert.Equal("other", right.Left.Value);
        Assert.Equal(column.Kind, Assert.IsType<SchemaExpression>(right.Right).Kind);
        Assert.Equal("renamed", right.Right.Value);
        Assert.Equal("Name", column.Value);
    }

    [Theory]
    [InlineData("add")]
    [InlineData("subtract")]
    [InlineData("multiply")]
    [InlineData("divide")]
    [InlineData("concat")]
    public void Binary_IncompatibleOperands_Throws(string operation)
    {
        var number = SchemaExpression.Number(1);
        var text = SchemaExpression.Text("x");

        Assert.Throws<ArgumentException>(() => Apply(operation, number, text));
        Assert.Throws<ArgumentException>(() => Apply(operation, text, number));
        Assert.Throws<ArgumentException>(() => Apply(operation, operation == "concat" ? number : text, operation == "concat" ? number : text));
    }

    [Theory]
    [InlineData("add")]
    [InlineData("subtract")]
    [InlineData("multiply")]
    [InlineData("divide")]
    [InlineData("concat")]
    public void Binary_NullOperand_Throws(string operation)
    {
        var operand = SchemaExpression.Number(1);

        Assert.Equal("left", Assert.Throws<ArgumentNullException>(() => Apply(operation, null!, operand)).ParamName);
        Assert.Equal("right", Assert.Throws<ArgumentNullException>(() => Apply(operation, operand, null!)).ParamName);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("a\0b")]
    public void Column_InvalidName_Throws(string? name)
    {
        Assert.ThrowsAny<ArgumentException>(() => SchemaExpression.NumberColumn(name!));
        Assert.ThrowsAny<ArgumentException>(() => SchemaExpression.TextColumn(name!));
    }

    [Fact]
    public void Text_NullOrNul_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => SchemaExpression.Text(null!));
        Assert.Throws<ArgumentException>(() => SchemaExpression.Text("a\0b"));
    }

    [Fact]
    public void Text_EmptyValue_IsAccepted()
        => Assert.NotNull(SchemaExpression.Text(""));

    private static SchemaExpression Apply(string operation, SchemaExpression left, SchemaExpression right)
        => operation switch
        {
            "add" => SchemaExpression.Add(left, right),
            "subtract" => SchemaExpression.Subtract(left, right),
            "multiply" => SchemaExpression.Multiply(left, right),
            "divide" => SchemaExpression.Divide(left, right),
            "concat" => SchemaExpression.Concat(left, right),
            _ => throw new ArgumentOutOfRangeException(nameof(operation))
        };
}