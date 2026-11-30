using System.ComponentModel.DataAnnotations;

namespace Freelance.Dtos;

public sealed class CreateProjectResponseDto
{
    [Required, StringLength(2000)]
    public string Comment { get; init; } = string.Empty;

    [Required]
    public DateOnly? ProposedDeadline { get; init; }
}

public sealed record ProjectResponseDto(
    int Id,
    int ProjectId,
    int ContractorId,
    string Comment,
    DateOnly ProposedDeadline,
    DateTime SubmittedAt);
