using System.ComponentModel.DataAnnotations;

namespace Freelance.Dtos;

public sealed class RateProjectDto
{
    [Range(1, 5)]
    public int Rating { get; init; }
}

public sealed class SendProjectMessageDto
{
    [Required, StringLength(2000)]
    public string Text { get; init; } = string.Empty;
}

public sealed record ProjectMessageDto(long Id, int SenderId, string SenderName, string Text, DateTime SentAt);

public sealed record ProjectMessagesDto(IReadOnlyList<ProjectMessageDto> Messages, bool HasEarlier);
