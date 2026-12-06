using System.ComponentModel.DataAnnotations;
using Freelance.Models;

namespace Freelance.Dtos;

public sealed class CreateProjectResponseDto
{
    [Required, StringLength(2000)]
    public string Comment { get; init; } = string.Empty;

    public DateOnly? ProposedDeadline { get; init; }

    [Range(1, 365)]
    public int? ProposedDeadlineDays { get; init; }
}

public sealed record ProjectResponseDto(
    int Id,
    int ProjectId,
    int ContractorId,
    string ContractorName,
    string Comment,
    DateOnly ProposedDeadline,
    DateTime SubmittedAt);

public sealed record SentProjectResponseDto(int Id, int ProjectId, string ProjectTitle, ProjectStatus Status,
    string Comment, DateOnly ProposedDeadline, DateTime SubmittedAt, bool CanOpen);
