namespace Freelance.Models;

public enum ReportDecision
{
    Dismissed,
    Upheld
}

public sealed class ProjectReport
{
    public int Id { get; set; }
    public int ProjectId { get; set; }
    public int ReporterId { get; set; }
    public required string Reason { get; set; }
    public DateTime CreatedAt { get; set; }
    public ReportDecision? Decision { get; set; }
    public int? ReviewerId { get; set; }
    public string? ReviewNote { get; set; }
    public DateTime? ReviewedAt { get; set; }
    public Project Project { get; set; } = null!;
    public User Reporter { get; set; } = null!;
    public User? Reviewer { get; set; }
}
