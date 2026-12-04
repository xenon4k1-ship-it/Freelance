using System.Security.Claims;
using Freelance.Data;
using Freelance.Dtos;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Freelance.Controllers;

[ApiController]
[Route("api/notifications")]
[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class NotificationsController(FreelanceDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<NotificationsDto>> GetNotifications(CancellationToken cancellationToken)
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
            return Unauthorized();

        var inbox = db.ProjectNotifications.Where(notification => notification.RecipientId == userId);
        var items = await inbox.OrderByDescending(notification => notification.Id).Take(50)
            .Select(notification => new ProjectNotificationDto(
                notification.Id, notification.ProjectId, notification.Project.Title, notification.Kind,
                notification.CreatedAt, notification.ReadAt))
            .ToListAsync(cancellationToken);
        var unreadCount = await inbox.CountAsync(notification => notification.ReadAt == null, cancellationToken);
        return new NotificationsDto(items, unreadCount);
    }

    [HttpPost("{id:int}/read")]
    public async Task<IActionResult> MarkRead(int id, CancellationToken cancellationToken)
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
            return Unauthorized();

        var now = DateTime.UtcNow;
        var updated = await db.ProjectNotifications
            .Where(notification => notification.Id == id && notification.RecipientId == userId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(
                notification => notification.ReadAt, notification => notification.ReadAt ?? now), cancellationToken);
        return updated == 0 ? NotFound() : NoContent();
    }

    [HttpPost("read-all")]
    public async Task<IActionResult> MarkAllRead(CancellationToken cancellationToken)
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
            return Unauthorized();

        var now = DateTime.UtcNow;
        await db.ProjectNotifications
            .Where(notification => notification.RecipientId == userId && notification.ReadAt == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(notification => notification.ReadAt, now),
                cancellationToken);
        return NoContent();
    }
}
