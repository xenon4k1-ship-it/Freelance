namespace Freelance.Models;

public sealed class BalanceTopUp
{
    public long Id { get; set; }
    public int UserId { get; set; }
    public Guid RequestId { get; set; }
    public decimal Amount { get; set; }
    public DateTime CreatedAt { get; set; }
}
