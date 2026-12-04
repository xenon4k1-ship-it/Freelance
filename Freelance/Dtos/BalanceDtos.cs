using System.ComponentModel.DataAnnotations;

namespace Freelance.Dtos;

public sealed class TestBalanceAmountDto
{
    [Range(typeof(decimal), "0.01", "1000000", ParseLimitsInInvariantCulture = true,
        ErrorMessage = "Введите сумму от 0,01 до 1 000 000 ₽.")]
    public decimal Amount { get; init; }

    public Guid RequestId { get; init; }
}

public sealed record BalanceTopUpDto(long Id, decimal Amount, DateTime CreatedAt);

public sealed record BalanceOperationDto(string Kind, decimal Amount, DateTime CreatedAt, int? ProjectId);

public sealed record BalanceDto(decimal Amount, bool CanTopUp, IReadOnlyList<BalanceTopUpDto> RecentTopUps,
    decimal Reserved, bool CanWithdraw, IReadOnlyList<BalanceOperationDto> RecentOperations);
