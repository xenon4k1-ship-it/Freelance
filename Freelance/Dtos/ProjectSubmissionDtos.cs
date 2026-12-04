using System.ComponentModel.DataAnnotations;
using Freelance.Models;

namespace Freelance.Dtos;

public sealed class SubmitProjectDto
{
    [Required, StringLength(4000)]
    public string Result { get; init; } = string.Empty;
}

public sealed class ReviewProjectDto
{
    [StringLength(2000)]
    public string? Comment { get; init; }
}

public sealed class SubmitProjectFormDto
{
    [StringLength(4000)]
    public string? Result { get; init; }

    public IFormFile? File { get; init; }
}

public sealed record ProjectSubmissionDto(
    int Id,
    int ProjectId,
    int ContractorId,
    string Result,
    DateTime SubmittedAt,
    ReviewStatus ReviewStatus,
    string? ReviewComment,
    DateTime? ReviewedAt,
    string? FileName);
