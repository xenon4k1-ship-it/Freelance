using Freelance.Models;
using Microsoft.EntityFrameworkCore;

namespace Freelance.Data;

public sealed class FreelanceDbContext(DbContextOptions<FreelanceDbContext> options) : DbContext(options)
{
    public const string UniqueProjectResponseIndex = "UX_ProjectResponses_ProjectId_ContractorId";

    public DbSet<User> Users => Set<User>();
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Project> Projects => Set<Project>();
    public DbSet<ProjectResponse> ProjectResponses => Set<ProjectResponse>();
    public DbSet<ProjectSubmission> ProjectSubmissions => Set<ProjectSubmission>();

    // The caller holds a transaction until the project change or dependent insert is committed.
    public Task<Project?> LockProjectAsync(int id, CancellationToken cancellationToken) =>
        Projects.FromSql($"""SELECT * FROM "Projects" WHERE "Id" = {id} FOR UPDATE""")
            .AsTracking().SingleOrDefaultAsync(cancellationToken);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var users = modelBuilder.Entity<User>();
        users.Property(user => user.Id).HasIdentityOptions(startValue: 100);
        users.Property(user => user.Name).HasMaxLength(120);
        users.Property(user => user.Email).HasMaxLength(254);
        users.Property(user => user.Role).HasConversion<string>().HasMaxLength(32);
        users.HasIndex(user => user.Email).IsUnique();

        var categories = modelBuilder.Entity<Category>();
        categories.Property(category => category.Id).HasIdentityOptions(startValue: 100);
        categories.Property(category => category.Name).HasMaxLength(120);

        var projects = modelBuilder.Entity<Project>();
        projects.Property(project => project.Title).HasMaxLength(200);
        projects.Property(project => project.Description).HasMaxLength(4000);
        projects.Property(project => project.Budget).HasPrecision(12, 2);
        projects.Property(project => project.Status).HasConversion<string>().HasMaxLength(32);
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
    }
}
