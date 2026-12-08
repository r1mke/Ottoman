namespace Ottoman.Domain.Entities;

/// <summary>A reference table the admin keeps as a list of unique names.</summary>
public interface IReferenceEntry
{
    int Id { get; set; }
    string Name { get; set; }
}

/// <summary>A city orders can be delivered to.</summary>
public class City : IReferenceEntry
{
    public int Id { get; set; }
    public string Name { get; set; } = null!;
}
