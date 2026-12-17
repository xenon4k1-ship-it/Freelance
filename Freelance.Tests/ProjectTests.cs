using Freelance.Controllers;
using Freelance.Models;
using NUnit.Framework;

namespace Freelance.Tests;

public class ProjectTests
{
    [TestCase(1000000, 100000)]
    [TestCase(100005, 10001)]
    [TestCase(1, 0)]
    public void Commission_RoundsToNearestKopeck(int budgetKopecks, int feeKopecks)
    {
        var commission = Project.CalculateCommission(budgetKopecks / 100m);

        Assert.That(commission, Is.EqualTo(feeKopecks / 100m));
    }

    [Test]
    public void ContractorPayout_UsesCommissionFixedAtPublication()
    {
        var project = CreateProject(1, ProjectStatus.UnderReview);
        project.Budget = 1000.05m;
        project.PlatformCommission = 100.01m;

        var card = ProjectsController.ToProjectDto.Compile()(project);

        Assert.That(card.ContractorPayout, Is.EqualTo(900.04m));
    }

    [Test]
    public void ContractorPayout_OldProjectWithoutCommission_PaysFullBudget()
    {
        var project = CreateProject(1, ProjectStatus.Completed);
        project.Budget = 7500m;

        var card = ProjectsController.ToProjectDto.Compile()(project);

        Assert.That(card.ContractorPayout, Is.EqualTo(7500m));
    }

    [Test]
    public void OpenProjects_ExcludesAllOtherStatuses()
    {
        var projects = Enum.GetValues<ProjectStatus>()
            .Select(status => CreateProject((int)status + 1, status)).AsQueryable();

        var visible = ProjectsController.OpenProjects(projects);

        Assert.That(visible.Select(project => project.Status), Is.EqualTo(new[] { ProjectStatus.Open }));
    }

    [Test]
    public void CustomerProjects_OnlyShowsOwnPublications()
    {
        var projects = ProjectsController.ParticipantProjects(ParticipantExamples(), 7, "customer");

        Assert.That(projects.Select(project => project.Id), Is.EqualTo(new[] { 1 }));
    }

    [Test]
    public void ContractorProjects_IncludesInvitationsAndAssignments()
    {
        var projects = ProjectsController.ParticipantProjects(ParticipantExamples(), 7, "contractor");

        Assert.That(projects.Select(project => project.Id), Is.EquivalentTo(new[] { 2, 3 }));
    }

    private static IQueryable<Project> ParticipantExamples()
    {
        var own = CreateProject(1, ProjectStatus.Open);
        own.CustomerId = 7;
        var invitation = CreateProject(2, ProjectStatus.AwaitingConfirmation);
        invitation.CandidateId = 7;
        var assigned = CreateProject(3, ProjectStatus.InProgress);
        assigned.ContractorId = 7;
        var unrelated = CreateProject(4, ProjectStatus.InProgress);
        unrelated.ContractorId = 8;
        return new[] { own, invitation, assigned, unrelated }.AsQueryable();
    }

    private static Project CreateProject(int id, ProjectStatus status) => new()
    {
        Id = id,
        Title = "Лендинг для кофейни",
        Description = "Сверстать страницу по макету",
        CustomerId = 5,
        Status = status
    };
}
