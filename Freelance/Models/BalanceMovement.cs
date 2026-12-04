namespace Freelance.Models;

public enum BalanceMovementKind
{
    Reservation,
    Payout,
    Refund,
    Withdrawal
}

public sealed class BalanceMovement
{
    public long Id { get; set; }
    public int UserId { get; set; }
    public int? ProjectId { get; set; }
    public Project? Project { get; set; }
    public Guid? RequestId { get; set; }
    public BalanceMovementKind Kind { get; set; }
    public decimal Amount { get; set; }
    public DateTime CreatedAt { get; set; }
}
