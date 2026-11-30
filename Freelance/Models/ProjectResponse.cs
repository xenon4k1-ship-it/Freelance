namespace Freelance.Models;

public sealed class ProjectResponse
{
    public int Id { get; set; }
    public int ProjectId { get; set; }
    public int ContractorId { get; set; }
    public required string Comment { get; set; }
    public DateOnly ProposedDeadline { get; set; }
    public DateTime SubmittedAt { get; set; }
}
