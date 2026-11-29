using StandFlow.Domain;

namespace StandFlow.Infrastructure.Persistence;

public static class Seed
{
    public static readonly Guid BeginnerId = BuiltInProfileIds.Beginner;
    public static readonly Guid BalancedId = BuiltInProfileIds.Balanced;
    public static readonly Guid ModerateId = BuiltInProfileIds.Moderate;
    public static readonly Guid CustomId = BuiltInProfileIds.Custom;
}
