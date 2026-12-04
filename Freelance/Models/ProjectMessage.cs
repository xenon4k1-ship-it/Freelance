namespace Freelance.Models;

public sealed class ProjectMessage
{
    public long Id { get; set; }
    public int ProjectId { get; set; }
    public int SenderId { get; set; }
    public required string Text { get; set; }
    public DateTime SentAt { get; set; }
}
