namespace Freelance.Models;

public enum UserRole
{
    Customer,
    Contractor,
    Administrator
}

public sealed class User
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public required string Email { get; set; }
    public UserRole Role { get; set; }
}
