using Microsoft.EntityFrameworkCore;
using Mira.Domain.Entities;
using Mira.Domain.Enums;
using Mira.Infrastructure.DbContexts;

namespace Mira.Infrastructure.Repositories;

public class DashboardRepository : IDashboardRepository
{
    private readonly MiraContext _context;

    public DashboardRepository(MiraContext context)
    {
        _context = context;
    }

    public async Task<DashboardSnapshot> GetDashboardAsync(
        Guid userId,
        DateOnly today,
        int horizonDays,
        int recentItemCount,
        int attentionItemCount,
        DeadlinePeriod period,
        CancellationToken cancellationToken = default)
    {
        var attentionThrough = today.AddDays(horizonDays);

        var warranties = Visible<Warranty>(userId);
        var documents = Visible<Document>(userId);
        var contracts = Visible<Contract>(userId);
        var subscriptions = Visible<Subscription>(userId);

        var counts = new DashboardCounts(
            await Visible<Asset>(userId).CountAsync(cancellationToken),
            await documents.CountAsync(cancellationToken),
            await warranties.CountAsync(cancellationToken),
            await contracts.CountAsync(cancellationToken),
            await subscriptions.CountAsync(cancellationToken));

        var recentEntities = await Visible<Item>(userId)
            .OrderByDescending(item => item.CreatedAt)
            .Take(recentItemCount)
            .ToListAsync(cancellationToken);

        var recentItems = recentEntities
            .Select(item => new DashboardRecentItem(
                item.Id,
                item.Name,
                GetItemType(item),
                GetDashboardStatus(item),
                item.CreatedAt))
            .ToList();

        var deadlines = warranties.Select(item => new
            {
                item.Id, item.Name, Type = nameof(Warranty), Event = "WarrantyExpires", Date = item.EndsOn
            })
            .Concat(documents.Where(item => item.ExpiresOn.HasValue).Select(item => new
            {
                item.Id, item.Name, Type = nameof(Document), Event = "DocumentExpires", Date = item.ExpiresOn!.Value
            }))
            .Concat(contracts.Where(item => item.CancellationDeadline.HasValue).Select(item => new
            {
                item.Id, item.Name, Type = nameof(Contract), Event = "ContractCancellationDeadline", Date = item.CancellationDeadline!.Value
            }))
            .Concat(contracts.Where(item => item.EndsOn.HasValue).Select(item => new
            {
                item.Id, item.Name, Type = nameof(Contract), Event = "ContractEnds", Date = item.EndsOn!.Value
            }))
            .Concat(subscriptions.Where(item => item.IsActive && item.NextBillingDate.HasValue).Select(item => new
            {
                item.Id, item.Name, Type = nameof(Subscription), Event = "SubscriptionBilling", Date = item.NextBillingDate!.Value
            }));

        var ordered = period switch
        {
            DeadlinePeriod.Upcoming => deadlines
                .Where(item => item.Date >= today && item.Date <= attentionThrough)
                .OrderBy(item => item.Date),
            DeadlinePeriod.Past => deadlines
                .Where(item => item.Date < today)
                .OrderByDescending(item => item.Date),
            _ => deadlines.Where(item => item.Date <= attentionThrough).OrderBy(item => item.Date)
        };

        var orderedAttentionItems = await ordered
            .ThenBy(item => item.Name)
            .ThenBy(item => item.Id)
            .ThenBy(item => item.Event)
            .Take(attentionItemCount)
            .Select(item => new DashboardAttentionItem(item.Id, item.Name, item.Type, item.Event, item.Date))
            .ToListAsync(cancellationToken);

        return new DashboardSnapshot(
            counts,
            recentItems,
            orderedAttentionItems);
    }

    private IQueryable<TEntity> Visible<TEntity>(Guid userId) where TEntity : Item
    {
        return _context.Set<TEntity>()
            .AsNoTracking()
            .Where(item => item.UserId == userId && item.Status != ItemStatus.Archived);
    }

    private static string GetItemType(Item item)
    {
        return item switch
        {
            Asset => nameof(Asset),
            Document => nameof(Document),
            Warranty => nameof(Warranty),
            Contract => nameof(Contract),
            Subscription => nameof(Subscription),
            _ => nameof(Item)
        };
    }

    private static string GetDashboardStatus(Item item)
    {
        if (item is Subscription { IsActive: false, Status: ItemStatus.Active })
        {
            return ItemStatus.Inactive.ToString();
        }

        return item.Status.ToString();
    }
}
