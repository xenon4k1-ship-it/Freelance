namespace Freelance.Models;

public enum UserRole
{
    Member,
    Administrator
}

public sealed class User
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public required string Email { get; set; }
    public UserRole Role { get; set; }
    public string? PasswordHash { get; set; }
    public long SessionVersion { get; set; }
    public string? Bio { get; set; }
    public string[] Skills { get; set; } = [];
    public string[] PortfolioLinks { get; set; } = [];
    public string? ResetTokenHash { get; set; }
    public DateTime? ResetTokenExpiresAt { get; set; }
}
