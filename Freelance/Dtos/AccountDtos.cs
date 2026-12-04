using System.ComponentModel.DataAnnotations;
using Freelance.Models;

namespace Freelance.Dtos;

public sealed class RegisterDto
{
    [Required, StringLength(120)]
    public string Name { get; init; } = string.Empty;

    [Required, EmailAddress, StringLength(254)]
    public string Email { get; init; } = string.Empty;

    [Required, StringLength(128, MinimumLength = 8)]
    public string Password { get; init; } = string.Empty;
}

public sealed class LoginDto
{
    [Required, EmailAddress, StringLength(254)]
    public string Email { get; init; } = string.Empty;

    [Required, StringLength(128)]
    public string Password { get; init; } = string.Empty;
}

public sealed class UpdateProfileDto
{
    [Required, StringLength(120)]
    public string Name { get; init; } = string.Empty;

    [StringLength(1000)]
    public string? Bio { get; init; }

    [MaxLength(10)]
    public string[]? Skills { get; init; }

    [MaxLength(5)]
    public string[]? PortfolioLinks { get; init; }
}

public sealed class ChangePasswordDto
{
    [Required, StringLength(128)]
    public string CurrentPassword { get; init; } = string.Empty;

    [Required, StringLength(128, MinimumLength = 8)]
    public string NewPassword { get; init; } = string.Empty;
}

public sealed class ForgotPasswordDto
{
    [Required, EmailAddress, StringLength(254)]
    public string Email { get; init; } = string.Empty;
}

public sealed class ResetPasswordDto
{
    [Required, StringLength(43, MinimumLength = 43)]
    public string Token { get; init; } = string.Empty;

    [Required, StringLength(128, MinimumLength = 8)]
    public string NewPassword { get; init; } = string.Empty;
}

public sealed record ProfileDto(
    int Id, string Name, string Email, UserRole Role, string? Bio, string[] Skills, string[] PortfolioLinks);

public sealed record ContractorProfileDto(int Id, string Name, string? Bio, string[] Skills, string[] PortfolioLinks,
    decimal? Rating, int RatingCount);

public sealed record AccountSessionDto(ProfileDto? Profile, string CsrfToken);
