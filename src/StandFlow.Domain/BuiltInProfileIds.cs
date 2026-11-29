namespace StandFlow.Domain;

/// <summary>Ids de los perfiles que siembra la base de datos (los usa <c>Seed</c> de Infrastructure).</summary>
public static class BuiltInProfileIds
{
    public static readonly Guid Beginner = new("a1b2c3d4-0001-4000-8000-000000000001");
    public static readonly Guid Balanced = new("a1b2c3d4-0002-4000-8000-000000000002");
    public static readonly Guid Moderate = new("a1b2c3d4-0003-4000-8000-000000000003");
    public static readonly Guid Custom = new("a1b2c3d4-0004-4000-8000-000000000004");
}
