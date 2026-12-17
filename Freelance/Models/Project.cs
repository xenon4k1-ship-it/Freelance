namespace Freelance.Models;

public enum ProjectStatus
{
    Open,
    AwaitingConfirmation,
    InProgress,
    UnderReview,
    Completed,
    Closed
}

public enum ProjectPaymentStatus
{
    Legacy,
    Reserved,
    Paid,
    Refunded
}

public sealed class Project
{
    public const int CommissionPercent = 10;

    public static decimal CalculateCommission(decimal budget) =>
        decimal.Round(budget * CommissionPercent / 100, 2, MidpointRounding.AwayFromZero);

    public int Id { get; set; }
    public required string Title { get; set; }
    public required string Description { get; set; }
    public decimal Budget { get; set; }
    public decimal PlatformCommission { get; set; }
    public DateTime PublishedAt { get; set; }
    public DateOnly Deadline { get; set; }
    public int CategoryId { get; set; }
    public int CustomerId { get; set; }
    public int? CandidateId { get; set; }
    public int? ContractorId { get; set; }
    public ProjectStatus Status { get; set; }
    public ProjectPaymentStatus PaymentStatus { get; set; }
    public Guid? PublicationRequestId { get; set; }
    public int? Rating { get; set; }
    public ICollection<ProjectResponse> Responses { get; } = new List<ProjectResponse>();
}
