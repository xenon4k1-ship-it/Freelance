namespace Freelance.Models;

public enum ReviewStatus
{
    Pending,
    Accepted,
    RevisionRequested,
    Cancelled
}

public sealed class ProjectSubmission
{
    public int Id { get; set; }
    public int ProjectId { get; set; }
    public int ContractorId { get; set; }
    public required string Result { get; set; }
    public DateTime SubmittedAt { get; set; }
    public ReviewStatus ReviewStatus { get; set; }
    public string? ReviewComment { get; set; }
    public DateTime? ReviewedAt { get; set; }
}
