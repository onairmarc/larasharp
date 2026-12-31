using LaraSharp.Database.Models;

namespace LaraSharp.ExampleApp.Models;

public sealed class Widget : Model
{
    public long Id { get; set; }
    public string Name { get; set; } = "";
    public int Quantity { get; set; }
    public long? PackageNoteId { get; set; }
    public string? Description { get; set; }
    public DateTime? CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
}
