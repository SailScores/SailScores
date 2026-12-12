using Microsoft.Extensions.DependencyInjection;
using SailScores.Web.Services.ShareStories.Checks;

namespace SailScores.Web.Services.ShareStories;

public static class ShareStoryRegistration
{
    // Every story check. To add one, write the class and list it here. When two stories are
    // equally strong, the one listed first wins.
    public static readonly IReadOnlyList<Type> Checks = new[]
    {
        typeof(NewFirstPlaceCheck),
        typeof(CleanSweepCheck),
        typeof(TiedForFirstCheck),
        typeof(DiscardsDecidedCheck),
        typeof(CloseAtTopCheck),
        typeof(ConsistentFirstCheck),
        typeof(DominantFirstCheck),
        typeof(WindCheck),
        typeof(MixedConditionsCheck),
        typeof(RaceWinnersCheck)
    };

    public static IServiceCollection AddShareStories(this IServiceCollection services)
    {
        foreach (var check in Checks)
        {
            services.AddScoped(typeof(IShareStoryCheck), check);
        }
        services.AddScoped<IShareStoryService, ShareStoryService>();
        return services;
    }
}
