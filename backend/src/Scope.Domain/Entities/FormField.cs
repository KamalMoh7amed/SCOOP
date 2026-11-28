namespace Scope.Domain.Entities;

public class FormField
{
    public int Id { get; set; }
    public int EventId { get; set; }
    public string Key { get; set; } = "";
    public string Label { get; set; } = "";
    // text, email, phone, number, select, file, image, checkbox
    public string Type { get; set; } = "text";
    public string? Options { get; set; } // comma separated for select
    public bool Required { get; set; } = true;
    public int Order { get; set; }
}
