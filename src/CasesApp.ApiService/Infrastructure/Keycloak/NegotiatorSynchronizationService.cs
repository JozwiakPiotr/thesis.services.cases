using CasesApp.ApiService.Domain;
using CasesApp.ApiService.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CasesApp.ApiService.Infrastructure.Keycloak;

public interface INegotiatorSynchronizationService
{
    Task SynchronizeAsync(CancellationToken cancellationToken);
}

public sealed class NegotiatorSynchronizationService(
    IKeycloakAdminClient keycloakAdminClient,
    DebtCaseDbContext dbContext,
    IOptions<KeycloakAdminOptions> options,
    TimeProvider timeProvider) : INegotiatorSynchronizationService
{
    public async Task SynchronizeAsync(CancellationToken cancellationToken)
    {
        var users = await keycloakAdminClient.GetGroupMembersAsync(
            options.Value.NegotiatorsGroup,
            cancellationToken);
        var synchronizedAt = timeProvider.GetUtcNow();
        var synchronizedIds = new HashSet<string>(StringComparer.Ordinal);

        foreach (var user in users)
        {
            synchronizedIds.Add(user.Id);
            var negotiator = await dbContext.Negotiators.FindAsync(
                [user.Id],
                cancellationToken);

            if (negotiator is null)
            {
                dbContext.Negotiators.Add(Negotiator.CreateOrSynchronize(
                    user.Id,
                    user.Username,
                    user.FirstName,
                    user.LastName,
                    user.Enabled,
                    synchronizedAt));
            }
            else
            {
                negotiator.Synchronize(
                    user.Username,
                    user.FirstName,
                    user.LastName,
                    user.Enabled,
                    synchronizedAt);
            }
        }

        var removedNegotiators = await dbContext.Negotiators
            .Where(negotiator => negotiator.IsActive)
            .ToListAsync(cancellationToken);
        foreach (var negotiator in removedNegotiators.Where(
                     item => !synchronizedIds.Contains(item.KeycloakUserId)))
        {
            negotiator.Deactivate(synchronizedAt);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
    }
}
