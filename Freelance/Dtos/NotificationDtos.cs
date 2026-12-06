using Freelance.Models;

namespace Freelance.Dtos;

public sealed record ProjectNotificationDto(
    int Id, int ProjectId, string ProjectTitle, NotificationKind Kind, DateTime CreatedAt, DateTime? ReadAt);

public sealed record NotificationsDto(List<ProjectNotificationDto> Items, int UnreadCount);
