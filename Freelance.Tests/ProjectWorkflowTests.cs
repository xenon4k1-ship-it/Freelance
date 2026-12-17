using System.Data.Common;
using System.Security.Claims;
using Freelance.Controllers;
using Freelance.Data;
using Freelance.Dtos;
using Freelance.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace Freelance.Tests;

public class ProjectWorkflowTests
{
    private const int Owner = 1, Worker = 2, Other = 3, Admin = 4;
    private FreelanceDbContext db = null!;
    private ServiceProvider services = null!;

    // SQLite не поддерживает блокировки строк PostgreSQL. Запросы в тестах последовательные.
    private sealed class SqliteAdapter : DbCommandInterceptor
    {
        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            // SQLite хранит decimal как TEXT, а ограничения сумм требуют числового сравнения.
            if (command.CommandText.StartsWith("CREATE TABLE", StringComparison.Ordinal))
                command.CommandText = command.CommandText.Replace("\"Amount\" TEXT", "\"Amount\" NUMERIC");
            return ValueTask.FromResult(result);
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            command.CommandText = command.CommandText.Replace(" FOR UPDATE", "").Replace(" FOR NO KEY UPDATE", "");
            return ValueTask.FromResult(result);
        }
    }

    [SetUp]
    public async Task SetUp()
    {
        var collection = new ServiceCollection();
        collection.AddControllers();
        services = collection.BuildServiceProvider();
        var options = new DbContextOptionsBuilder<FreelanceDbContext>()
            .UseSqlite("Data Source=:memory:")
            .AddInterceptors(new SqliteAdapter()).Options;
        db = new FreelanceDbContext(options);
        await db.Database.OpenConnectionAsync();
        await db.Database.EnsureCreatedAsync();
        foreach (var id in new[] { Owner, Worker, Other, Admin })
        {
            db.Users.Add(new User
            {
                Id = id, Name = $"Участник {id}", Email = $"user{id}@example.test",
                PasswordHash = "test", Role = id == Admin ? UserRole.Administrator : UserRole.Member
            });
        }
        db.Categories.Add(new Category { Id = 1, Name = "Дизайн" });
        db.BalanceTopUps.Add(new BalanceTopUp
        {
            UserId = Owner, Amount = 5000m, RequestId = Guid.NewGuid(), CreatedAt = DateTime.UtcNow
        });
        await db.SaveChangesAsync();
    }

    [TearDown]
    public async Task TearDown()
    {
        await db.DisposeAsync();
        await services.DisposeAsync();
    }

    private ProjectsController As(int id)
    {
        db.ChangeTracker.Clear();
        var identity = new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, id.ToString())], "Test");
        var context = new DefaultHttpContext { User = new ClaimsPrincipal(identity), RequestServices = services };
        return new ProjectsController(db) { ControllerContext = new ControllerContext { HttpContext = context } };
    }

    private static CreateProjectDto Order(decimal amount = 1000m) => new()
    {
        Title = "Макет афиши", Description = "Подготовить макет для печати",
        CategoryId = 1, Budget = amount, DeadlineDays = 7, RequestId = Guid.NewGuid()
    };

    private static CreateProjectResponseDto Offer() => new() { Comment = "Сделаю", ProposedDeadlineDays = 3 };

    private async Task<int> Publish()
    {
        var result = await As(Owner).CreateProject(Order(), default);
        return ((ProjectDto)((CreatedAtActionResult)result.Result!).Value!).Id;
    }

    private async Task<int> Invite()
    {
        var id = await Publish();
        await As(Worker).CreateResponse(id, Offer(), default);
        var response = await db.ProjectResponses.SingleAsync();
        await As(Owner).SelectResponse(id, response.Id, default);
        return id;
    }

    private async Task<int> Submit()
    {
        var id = await Invite();
        await As(Worker).Confirm(id, default);
        await As(Worker).Submit(id, new SubmitProjectDto { Result = "Макет" }, default);
        return id;
    }

    private static void ExpectStatus(IActionResult? result, int status) =>
        Assert.That((result as IStatusCodeActionResult)?.StatusCode, Is.EqualTo(status));

    [Test]
    public async Task PublicationRetry_ReservesBudgetOnce()
    {
        var order = Order();
        await As(Owner).CreateProject(order, default);
        var retry = await As(Owner).CreateProject(order, default);
        ExpectStatus(retry.Result, 201);
        Assert.That(await db.Projects.CountAsync(), Is.EqualTo(1));
        Assert.That(await db.GetAvailableBalanceAsync(Owner, default), Is.EqualTo(4000m));
    }

    [Test]
    public async Task InsufficientBalance_LeavesWalletAndCatalogUntouched()
    {
        var result = await As(Owner).CreateProject(Order(5000.01m), default);
        ExpectStatus(result.Result, 409);
        Assert.That(await db.Projects.AnyAsync(), Is.False);
        Assert.That(await db.BalanceMovements.AnyAsync(), Is.False);
    }

    [TestCase(Owner)]
    [TestCase(Admin)]
    public async Task OwnerAndAdmin_CannotRespond(int user)
    {
        var id = await Publish();
        var result = await As(user).CreateResponse(id, Offer(), default);
        ExpectStatus(result.Result, 403);
        Assert.That(await db.ProjectResponses.AnyAsync(), Is.False);
    }

    [Test]
    public async Task Selection_WaitsForConfirmation()
    {
        await Invite();
        var project = await db.Projects.AsNoTracking().SingleAsync();
        Assert.That(project.Status, Is.EqualTo(ProjectStatus.AwaitingConfirmation));
        Assert.That(project.CandidateId, Is.EqualTo(Worker));
        Assert.That(project.ContractorId, Is.Null);
    }

    [Test]
    public async Task SelectedProject_RejectsFurtherOffers()
    {
        var id = await Invite();
        var result = await As(Other).CreateResponse(id, Offer(), default);
        ExpectStatus(result.Result, 409);
    }

    [Test]
    public async Task OtherMember_CannotConfirmInvitation()
    {
        var id = await Invite();
        var result = await As(Other).Confirm(id, default);
        ExpectStatus(result.Result, 403);
    }

    [Test]
    public async Task Decline_ReopensProjectAndClearsCandidate()
    {
        var id = await Invite();
        var result = await As(Worker).Decline(id, default);
        Assert.That(result.Value!.Status, Is.EqualTo(ProjectStatus.Open));
        Assert.That(result.Value.CandidateId, Is.Null);
    }

    [Test]
    public async Task Confirmation_AssignsWorker()
    {
        var id = await Invite();
        var result = await As(Worker).Confirm(id, default);
        Assert.That(result.Value!.Status, Is.EqualTo(ProjectStatus.InProgress));
        Assert.That(result.Value.ContractorId, Is.EqualTo(Worker));
        Assert.That(result.Value.CandidateId, Is.Null);
    }

    [Test]
    public async Task Revision_KeepsReserveAndSubmissionHistory()
    {
        var id = await Submit();
        var revision = new ReviewProjectDto { Comment = "Увеличить шрифт" };
        var result = await As(Owner).RequestRevision(id, revision, default);
        Assert.That(result.Value!.PaymentStatus, Is.EqualTo(ProjectPaymentStatus.Reserved));
        await As(Worker).Submit(id, new SubmitProjectDto { Result = "Вторая версия" }, default);
        var versions = await db.ProjectSubmissions.OrderBy(s => s.Id).ToListAsync();
        Assert.That(versions.Select(s => s.ReviewStatus), Is.EqualTo(new[] { ReviewStatus.RevisionRequested, ReviewStatus.Pending }));
        Assert.That(versions[0].ReviewComment, Is.EqualTo(revision.Comment));
        Assert.That(await db.GetAvailableBalanceAsync(Worker, default), Is.Zero);
    }

    [Test]
    public async Task RepeatedAcceptance_PaysNetAmountOnce()
    {
        var id = await Submit();
        var paid = await As(Owner).Accept(id, null, default);
        Assert.That(paid.Value!.Status, Is.EqualTo(ProjectStatus.Completed));
        var retry = await As(Owner).Accept(id, null, default);
        ExpectStatus(retry.Result, 409);
        Assert.That(await db.GetAvailableBalanceAsync(Worker, default), Is.EqualTo(900m));
    }

    [Test]
    public async Task Owner_CannotCloseWorkUnderReview()
    {
        var id = await Submit();
        var result = await As(Owner).Close(id, default);
        ExpectStatus(result.Result, 409);
    }

    [Test]
    public async Task AdminClosure_CancelsReviewAndRefundsFullBudget()
    {
        var id = await Submit();
        var result = await As(Admin).Close(id, default);
        Assert.That(result.Value!.PaymentStatus, Is.EqualTo(ProjectPaymentStatus.Refunded));
        Assert.That((await db.ProjectSubmissions.SingleAsync()).ReviewStatus, Is.EqualTo(ReviewStatus.Cancelled));
        Assert.That(await db.GetAvailableBalanceAsync(Owner, default), Is.EqualTo(5000m));
    }

    [TestCase(Other)]
    [TestCase(Admin)]
    public async Task Conversation_IsPrivateToDealParticipants(int user)
    {
        var id = await Submit();
        var result = await As(user).GetMessages(id, null, default);
        ExpectStatus(result.Result, 403);
    }

    [Test]
    public async Task CompletedProject_RejectsNewMessages()
    {
        var id = await Submit();
        await As(Owner).Accept(id, null, default);
        var result = await As(Worker).SendProjectMessage(id, new SendProjectMessageDto { Text = "Привет" }, default);
        ExpectStatus(result, 409);
    }

    [Test]
    public async Task Rating_CannotBeReplaced()
    {
        var id = await Submit();
        await As(Owner).Accept(id, null, default);
        await As(Owner).RateWork(id, new RateProjectDto { Rating = 5 }, default);
        var retry = await As(Owner).RateWork(id, new RateProjectDto { Rating = 2 }, default);
        ExpectStatus(retry.Result, 409);
        Assert.That((await db.Projects.SingleAsync()).Rating, Is.EqualTo(5));
    }
}
