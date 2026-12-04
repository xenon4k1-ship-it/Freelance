namespace Freelance.Models;

public enum NotificationKind
{
    ResponseReceived,
    CandidateSelected,
    ParticipationConfirmed,
    ParticipationDeclined,
    WorkSubmitted,
    RevisionRequested,
    WorkAccepted,
    ProjectClosed
}

public sealed class ProjectNotification
{
    public int Id { get; set; }
    public int RecipientId { get; set; }
    public int ProjectId { get; set; }
    public Project Project { get; set; } = null!;
    public NotificationKind Kind { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? ReadAt { get; set; }
}
