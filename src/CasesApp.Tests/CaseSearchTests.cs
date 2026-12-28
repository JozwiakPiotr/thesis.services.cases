using CasesApp.ApiService.Domain;
using CasesApp.ApiService.Features.DebtCases.List;
using System.Security.Claims;

namespace CasesApp.Tests;

public class CaseSearchTests
{
    [Test]
    public void BuildQuery_ManagerCanFilterOwnActiveCasesByIdentifier()
    {
        var user = CreateUser("manager-1", "managers");
        var matchingCase = CreateCase(
            "00000000000000000000000000000001",
            "manager-1",
            DebtCaseLifecycleStatus.Active);
        var otherAssignment = CreateCase(
            "00000000000000000000000000000002",
            "manager-2",
            DebtCaseLifecycleStatus.Active);
        var draft = CreateCase(
            "00000000000000000000000000000003",
            "manager-1",
            DebtCaseLifecycleStatus.Draft);
        var cases = new[] { matchingCase, otherAssignment, draft }.AsQueryable();

        var visibleToManager = Endpoint.BuildQuery(
                cases,
                Array.Empty<Negotiator>().AsQueryable(),
                user,
                assignedToMe: false,
                caseNumber: null,
                activeOnly: false,
                status: null,
                systemEntryDateFrom: null,
                systemEntryDateTo: null,
                casePrefix: null)
            .ToList();
        Assert.That(visibleToManager, Is.EquivalentTo(new[] { matchingCase, otherAssignment, draft }));

        var results = Endpoint.BuildQuery(
                cases,
                Array.Empty<Negotiator>().AsQueryable(),
                user,
                assignedToMe: true,
                caseNumber: "case-00000000000000000000000000000001",
                activeOnly: true,
                status: null,
                systemEntryDateFrom: null,
                systemEntryDateTo: null,
                casePrefix: null)
            .ToList();

        Assert.That(results, Is.EqualTo(new[] { matchingCase }));
    }

    [Test]
    public void BuildQuery_NegotiatorCanOnlySeeOwnCasesAndRequiresActiveAccount()
    {
        var user = CreateUser("negotiator-1", "negotiators");
        var ownActive = CreateCase(
            "00000000000000000000000000000001",
            "negotiator-1",
            DebtCaseLifecycleStatus.Active);
        var ownDraft = CreateCase(
            "00000000000000000000000000000002",
            "negotiator-1",
            DebtCaseLifecycleStatus.Draft);
        var otherCase = CreateCase(
            "00000000000000000000000000000003",
            "negotiator-2",
            DebtCaseLifecycleStatus.Active);
        var negotiator = Negotiator.CreateOrSynchronize(
            "negotiator-1",
            "alice",
            "Alice",
            "Example",
            isActive: true,
            DateTimeOffset.UtcNow);
        var cases = new[] { ownActive, ownDraft, otherCase }.AsQueryable();

        var results = Endpoint.BuildQuery(
                cases,
                new[] { negotiator }.AsQueryable(),
                user,
                assignedToMe: false,
                caseNumber: null,
                activeOnly: false,
                status: null,
                systemEntryDateFrom: null,
                systemEntryDateTo: null,
                casePrefix: null)
            .ToList();

        Assert.That(results, Is.EquivalentTo(new[] { ownActive, ownDraft }));

        negotiator.Deactivate(DateTimeOffset.UtcNow);
        var afterDeactivation = Endpoint.BuildQuery(
                cases,
                new[] { negotiator }.AsQueryable(),
                user,
                assignedToMe: false,
                caseNumber: null,
                activeOnly: false,
                status: null,
                systemEntryDateFrom: null,
                systemEntryDateTo: null,
                casePrefix: null)
            .ToList();

        Assert.That(afterDeactivation, Is.Empty);
    }

    private static ClaimsPrincipal CreateUser(string userId, string group) =>
        new(new ClaimsIdentity(
        [
            new Claim("sub", userId),
            new Claim("groups", group)
        ],
        authenticationType: "test"));

    private static DebtCase CreateCase(
        string id,
        string? negotiatorId,
        DebtCaseLifecycleStatus status)
    {
        var debtCase = DebtCase.Create(
            Guid.ParseExact(id, "N"),
            Guid.NewGuid(),
            "external",
            "document",
            new DateOnly(2026, 1, 1),
            new DateOnly(2026, 2, 1),
            new Debtor("Example", "0000000000", []));

        if (status == DebtCaseLifecycleStatus.Active)
        {
            debtCase.Activate(DateTimeOffset.UtcNow);
        }

        if (negotiatorId is not null)
        {
            debtCase.AssignNegotiator(negotiatorId);
        }

        return debtCase;
    }
}
