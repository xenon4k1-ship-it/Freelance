using System.Data;
using Freelance.Dtos;
using Freelance.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Freelance.Controllers;

public sealed partial class AccountController
{
    [HttpGet("balance")]
    public async Task<ActionResult<BalanceDto>> GetBalance(CancellationToken cancellationToken)
    {
        var user = await FindAccountAsync(cancellationToken);
        if (user is null)
            return Unauthorized();
        if (user.Role == UserRole.Administrator)
            return StatusCode(StatusCodes.Status403Forbidden);

        await using var transaction = await db.Database.BeginTransactionAsync(
            IsolationLevel.RepeatableRead, cancellationToken);
        var topUps = db.BalanceTopUps.Where(topUp => topUp.UserId == user.Id);
        var amount = await db.GetAvailableBalanceAsync(user.Id, cancellationToken);
        var recent = await topUps.OrderByDescending(topUp => topUp.Id).Take(20)
            .Select(topUp => new BalanceTopUpDto(topUp.Id, topUp.Amount, topUp.CreatedAt))
            .ToListAsync(cancellationToken);
        var movements = await db.BalanceMovements.Where(item => item.UserId == user.Id).OrderByDescending(item => item.Id)
            .Take(20).Select(item => new { item.Kind, item.Amount, item.CreatedAt, item.ProjectId })
            .ToListAsync(cancellationToken);
        var reserved = await db.Projects.Where(project => project.CustomerId == user.Id &&
            project.PaymentStatus == ProjectPaymentStatus.Reserved).SumAsync(project => project.Budget, cancellationToken);
        var operations = recent.Select(item => new BalanceOperationDto("TopUp", item.Amount, item.CreatedAt, null))
            .Concat(movements.Select(item => new BalanceOperationDto(item.Kind.ToString(), item.Amount, item.CreatedAt, item.ProjectId)))
            .OrderByDescending(item => item.CreatedAt).Take(20).ToArray();
        await transaction.CommitAsync(cancellationToken);
        return new BalanceDto(amount, CanUseTestFunds(user), recent, reserved, CanUseTestFunds(user), operations);
    }

    [HttpPost("balance/test-top-up")]
    public async Task<IActionResult> AddTestTopUp(TestBalanceAmountDto request, CancellationToken cancellationToken)
    {
        var user = await FindAccountAsync(cancellationToken);
        if (user is null)
            return Unauthorized();
        if (!CanUseTestFunds(user))
            return StatusCode(StatusCodes.Status403Forbidden);

        ValidateBalanceRequest(request);
        if (!ModelState.IsValid)
            return ValidationProblem(ModelState);

        var inserted = await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "BalanceTopUps" ("UserId", "RequestId", "Amount", "CreatedAt")
            VALUES ({user.Id}, {request.RequestId}, {request.Amount}, {DateTime.UtcNow})
            ON CONFLICT ("UserId", "RequestId") DO NOTHING
            """, cancellationToken);
        if (inserted == 0)
        {
            var originalAmount = await db.BalanceTopUps
                .Where(topUp => topUp.UserId == user.Id && topUp.RequestId == request.RequestId)
                .Select(topUp => topUp.Amount).SingleAsync(cancellationToken);
            if (originalAmount != request.Amount)
                return Problem(statusCode: StatusCodes.Status409Conflict, detail: "Этот запрос уже обработан с другой суммой.");
        }

        return NoContent();
    }

    [HttpPost("balance/test-withdrawal")]
    public async Task<IActionResult> WithdrawTestFunds(TestBalanceAmountDto request, CancellationToken cancellationToken)
    {
        var user = await FindAccountAsync(cancellationToken);
        if (user is null)
            return Unauthorized();
        if (!CanUseTestFunds(user))
            return StatusCode(StatusCodes.Status403Forbidden);
        ValidateBalanceRequest(request);
        if (!ModelState.IsValid)
            return ValidationProblem(ModelState);

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.LockWalletAsync(user.Id, cancellationToken);
        var previous = await db.BalanceMovements.Where(item => item.UserId == user.Id && item.RequestId == request.RequestId)
            .Select(item => (decimal?)item.Amount).SingleOrDefaultAsync(cancellationToken);
        if (previous is decimal amount)
            return amount == -request.Amount ? NoContent() :
                Problem(statusCode: StatusCodes.Status409Conflict, detail: "Этот запрос уже обработан с другой суммой.");
        if (await db.GetAvailableBalanceAsync(user.Id, cancellationToken) < request.Amount)
            return Problem(statusCode: StatusCodes.Status409Conflict, detail: "Недостаточно средств для вывода.");

        db.BalanceMovements.Add(new BalanceMovement
        {
            UserId = user.Id,
            RequestId = request.RequestId,
            Kind = BalanceMovementKind.Withdrawal,
            Amount = -request.Amount,
            CreatedAt = DateTime.UtcNow
        });
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return NoContent();
    }

    private void ValidateBalanceRequest(TestBalanceAmountDto request)
    {
        if (decimal.Round(request.Amount, 2) != request.Amount)
            ModelState.AddModelError(nameof(request.Amount), "Введите сумму с точностью до копеек.");
        if (request.RequestId == Guid.Empty)
            ModelState.AddModelError(nameof(request.RequestId), "Укажите идентификатор операции.");
    }

    private bool CanUseTestFunds(User user) => environment.IsDevelopment() && user.Role == UserRole.Member;
}
