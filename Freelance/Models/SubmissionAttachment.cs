namespace Freelance.Models;

public sealed class SubmissionAttachment
{
    public int SubmissionId { get; set; }
    public ProjectSubmission Submission { get; set; } = null!;
    public required string FileName { get; set; }
    public required byte[] Data { get; set; }
}
