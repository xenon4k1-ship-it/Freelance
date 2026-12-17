using Freelance.Models;
using Microsoft.EntityFrameworkCore;

namespace Freelance.Data;

public sealed class FreelanceDbContext(DbContextOptions<FreelanceDbContext> options) : DbContext(options)
{
    public const string UniqueProjectResponseIndex = "UX_ProjectResponses_ProjectId_ContractorId";
    public const string UniqueUserEmailIndex = "IX_Users_Email";

    public DbSet<User> Users => Set<User>();
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Project> Projects => Set<Project>();
    public DbSet<ProjectResponse> ProjectResponses => Set<ProjectResponse>();
    public DbSet<ProjectSubmission> ProjectSubmissions => Set<ProjectSubmission>();
    public DbSet<ProjectNotification> ProjectNotifications => Set<ProjectNotification>();
    public DbSet<BalanceTopUp> BalanceTopUps => Set<BalanceTopUp>();
    public DbSet<BalanceMovement> BalanceMovements => Set<BalanceMovement>();
    public DbSet<ProjectMessage> ProjectMessages => Set<ProjectMessage>();
    public DbSet<ProjectReport> ProjectReports => Set<ProjectReport>();
    public const string PendingProjectReportIndex = "UX_ProjectReports_Pending";
    public DbSet<SubmissionAttachment> SubmissionAttachments => Set<SubmissionAttachment>();

    // The caller holds a transaction until the project change or dependent insert is committed.
    public Task<Project?> LockProjectAsync(int id, CancellationToken cancellationToken) =>
        Projects.FromSql($"""SELECT * FROM "Projects" WHERE "Id" = {id} FOR UPDATE""")
            .AsTracking().SingleOrDefaultAsync(cancellationToken);

    // Outgoing operations lock the same account before reading its balance.
    public async Task LockWalletAsync(int userId, CancellationToken cancellationToken)
    {
        await Database.SqlQuery<int>($"""SELECT "Id" AS "Value" FROM "Users" WHERE "Id" = {userId} FOR NO KEY UPDATE""")
            .ToListAsync(cancellationToken);
    }

    public async Task<decimal> GetAvailableBalanceAsync(int userId, CancellationToken cancellationToken)
    {
        var topUps = await BalanceTopUps.Where(item => item.UserId == userId).SumAsync(item => item.Amount, cancellationToken);
        var movements = await BalanceMovements.Where(item => item.UserId == userId).SumAsync(item => item.Amount, cancellationToken);
        return topUps + movements;
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var reports = modelBuilder.Entity<ProjectReport>();
        reports.Property(report => report.Reason).HasMaxLength(2000);
        reports.Property(report => report.ReviewNote).HasMaxLength(2000);
        reports.Property(report => report.Decision).HasConversion<string>().HasMaxLength(16);
        reports.HasOne(report => report.Project).WithMany().HasForeignKey(report => report.ProjectId).OnDelete(DeleteBehavior.Restrict);
        reports.HasOne(report => report.Reporter).WithMany().HasForeignKey(report => report.ReporterId).OnDelete(DeleteBehavior.Restrict);
        reports.HasOne(report => report.Reviewer).WithMany().HasForeignKey(report => report.ReviewerId).OnDelete(DeleteBehavior.Restrict);
        reports.HasIndex(report => new { report.ProjectId, report.ReporterId }).IsUnique()
            .HasFilter("\"Decision\" IS NULL").HasDatabaseName(PendingProjectReportIndex);

        var users = modelBuilder.Entity<User>();
        users.ToTable(table => table.HasCheckConstraint("CK_Users_Role",
            "\"Role\" IN ('Member', 'Administrator')"));
        users.Property(user => user.Id).HasIdentityOptions(startValue: 100);
        users.Property(user => user.Name).HasMaxLength(120);
        users.Property(user => user.Email).HasMaxLength(254);
        users.Property(user => user.Role).HasConversion<string>().HasMaxLength(32);
        users.Property(user => user.PasswordHash).HasMaxLength(512);
        users.Property(user => user.SessionVersion).IsConcurrencyToken();
        users.Property(user => user.Bio).HasMaxLength(1000);
        users.Property(user => user.ResetTokenHash).HasMaxLength(64);
        users.HasIndex(user => user.ResetTokenHash).IsUnique();
        users.HasIndex(user => user.Email).IsUnique().HasDatabaseName(UniqueUserEmailIndex);

        var categories = modelBuilder.Entity<Category>();
        categories.Property(category => category.Id).HasIdentityOptions(startValue: 100);
        categories.Property(category => category.Name).HasMaxLength(120);

        var projects = modelBuilder.Entity<Project>();
        projects.ToTable(table => table.HasCheckConstraint("CK_Projects_Rating",
            "\"Rating\" BETWEEN 1 AND 5 AND \"ContractorId\" IS NOT NULL AND \"Status\" = 'Completed' OR \"Rating\" IS NULL"));
        projects.Property(project => project.Title).HasMaxLength(200);
        projects.Property(project => project.Description).HasMaxLength(4000);
        projects.Property(project => project.Budget).HasPrecision(12, 2);
        projects.Property(project => project.PlatformCommission).HasPrecision(12, 2).HasDefaultValue(0m);
        projects.ToTable(table => table.HasCheckConstraint("CK_Projects_PlatformCommission",
            "\"PlatformCommission\" = 0 OR (\"PlatformCommission\" > 0 AND \"PlatformCommission\" < \"Budget\")"));
        projects.Property(project => project.Status).HasConversion<string>().HasMaxLength(32);
        projects.Property(project => project.PaymentStatus).HasConversion<string>().HasMaxLength(16)
            .HasDefaultValue(ProjectPaymentStatus.Legacy);
        projects.HasIndex(project => new { project.CustomerId, project.PublicationRequestId }).IsUnique();
        projects.HasOne<Category>().WithMany().HasForeignKey(project => project.CategoryId)
            .OnDelete(DeleteBehavior.Restrict);
        projects.HasOne<User>().WithMany().HasForeignKey(project => project.CustomerId)
            .OnDelete(DeleteBehavior.Restrict);
        projects.HasOne<User>().WithMany().HasForeignKey(project => project.CandidateId)
            .OnDelete(DeleteBehavior.Restrict);
        projects.HasOne<User>().WithMany().HasForeignKey(project => project.ContractorId)
            .OnDelete(DeleteBehavior.Restrict);

        var responses = modelBuilder.Entity<ProjectResponse>();
        responses.Property(response => response.Comment).HasMaxLength(2000);
        responses.HasOne<Project>().WithMany(project => project.Responses)
            .HasForeignKey(response => response.ProjectId);
        responses.HasOne<User>().WithMany().HasForeignKey(response => response.ContractorId)
            .OnDelete(DeleteBehavior.Restrict);
        responses.HasIndex(response => new { response.ProjectId, response.ContractorId })
            .IsUnique().HasDatabaseName(UniqueProjectResponseIndex);

        var submissions = modelBuilder.Entity<ProjectSubmission>();
        submissions.Property(submission => submission.Result).HasMaxLength(4000);
        submissions.Property(submission => submission.ReviewStatus).HasConversion<string>().HasMaxLength(32);
        submissions.Property(submission => submission.ReviewComment).HasMaxLength(2000);
        submissions.HasOne<Project>().WithMany().HasForeignKey(submission => submission.ProjectId);
        submissions.HasOne<User>().WithMany().HasForeignKey(submission => submission.ContractorId)
            .OnDelete(DeleteBehavior.Restrict);
        submissions.HasIndex(submission => new { submission.ProjectId, submission.Id });

        var notifications = modelBuilder.Entity<ProjectNotification>();
        notifications.Property(notification => notification.Kind).HasConversion<string>().HasMaxLength(32);
        notifications.HasOne(notification => notification.Project).WithMany()
            .HasForeignKey(notification => notification.ProjectId);
        notifications.HasOne<User>().WithMany().HasForeignKey(notification => notification.RecipientId);
        notifications.HasIndex(notification => new { notification.RecipientId, notification.Id });

        var topUps = modelBuilder.Entity<BalanceTopUp>();
        topUps.ToTable(table => table.HasCheckConstraint("CK_BalanceTopUps_Amount",
            "\"Amount\" >= 0.01 AND \"Amount\" <= 1000000"));
        topUps.Property(topUp => topUp.Amount).HasPrecision(12, 2);
        topUps.HasOne<User>().WithMany().HasForeignKey(topUp => topUp.UserId).OnDelete(DeleteBehavior.Restrict);
        topUps.HasIndex(topUp => new { topUp.UserId, topUp.RequestId }).IsUnique();
        topUps.HasIndex(topUp => new { topUp.UserId, topUp.Id });

        var movements = modelBuilder.Entity<BalanceMovement>();
        movements.Property(item => item.Amount).HasPrecision(12, 2);
        movements.Property(item => item.Kind).HasConversion<string>().HasMaxLength(16);
        movements.HasOne<User>().WithMany().HasForeignKey(item => item.UserId).OnDelete(DeleteBehavior.Restrict);
        movements.HasOne(item => item.Project).WithMany().HasForeignKey(item => item.ProjectId).OnDelete(DeleteBehavior.Restrict);
        movements.HasIndex(item => new { item.UserId, item.Id });
        movements.HasIndex(item => new { item.UserId, item.RequestId }).IsUnique();
        movements.HasIndex(item => new { item.ProjectId, item.Kind }).IsUnique();
        movements.ToTable(table => table.HasCheckConstraint("CK_BalanceMovements_Amount",
            """
            ("Kind" IN ('Reservation', 'Withdrawal') AND "Amount" < 0 OR "Kind" IN ('Payout', 'Refund') AND "Amount" > 0)
            AND ("Kind" = 'Withdrawal' AND "RequestId" IS NOT NULL AND "ProjectId" IS NULL
            OR "Kind" <> 'Withdrawal' AND "RequestId" IS NULL AND "ProjectId" IS NOT NULL)
            """));

        var messages = modelBuilder.Entity<ProjectMessage>();
        messages.Property(item => item.Text).HasMaxLength(2000);
        messages.HasOne<Project>().WithMany().HasForeignKey(item => item.ProjectId);
        messages.HasOne<User>().WithMany().HasForeignKey(item => item.SenderId).OnDelete(DeleteBehavior.Restrict);
        messages.HasIndex(item => new { item.ProjectId, item.Id });

        var attachments = modelBuilder.Entity<SubmissionAttachment>();
        attachments.HasKey(item => item.SubmissionId);
        attachments.Property(item => item.FileName).HasMaxLength(255);
        attachments.HasOne(item => item.Submission).WithOne().HasForeignKey<SubmissionAttachment>(item => item.SubmissionId);
    }
}
