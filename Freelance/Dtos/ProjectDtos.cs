using System.ComponentModel.DataAnnotations;
using Freelance.Models;

namespace Freelance.Dtos;

public sealed class CreateProjectDto
{
    [Required, StringLength(200)]
    public string Title { get; init; } = string.Empty;

    [Required, StringLength(4000)]
    public string Description { get; init; } = string.Empty;

    [Range(typeof(decimal), "0.01", "9999999999.99", ParseLimitsInInvariantCulture = true)]
    public decimal Budget { get; init; }

    public DateOnly? Deadline { get; init; }

    [Range(1, 365)]
    public int? DeadlineDays { get; init; }

    public Guid? RequestId { get; init; }

    [Range(1, int.MaxValue)]
    public int CategoryId { get; init; }
}

public sealed record ProjectDto(
    int Id,
    string Title,
    string Description,
    decimal Budget,
    DateTime PublishedAt,
    DateOnly Deadline,
    int CategoryId,
    int CustomerId,
    ProjectStatus Status,
    int? CandidateId,
    int? ContractorId,
    ProjectPaymentStatus PaymentStatus,
    int? Rating,
    decimal PlatformCommission = 0)
{
    public decimal ContractorPayout => Budget - PlatformCommission;
}
