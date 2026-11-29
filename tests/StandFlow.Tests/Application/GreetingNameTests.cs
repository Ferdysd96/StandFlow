using StandFlow.Application.Settings;

namespace StandFlow.Tests.Application;

public class GreetingNameTests
{
    [Fact]
    public void Configured_name_is_used_as_typed_without_surrounding_spaces()
    {
        Assert.Equal("Ana María", GreetingName.Resolve("  Ana María  ", "ferdys"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Empty_name_falls_back_to_windows_user_capitalized(string configured)
    {
        Assert.Equal("Ferdys", GreetingName.Resolve(configured, "ferdys"));
    }

    [Fact]
    public void Windows_user_keeps_only_the_leading_letters()
    {
        Assert.Equal("Ferdys", GreetingName.Resolve("", "ferdys.duran"));
        Assert.Equal("Ferdys", GreetingName.Resolve("", "ferdys_2026"));
    }

    [Fact]
    public void Windows_user_without_leading_letters_is_used_as_is()
    {
        Assert.Equal("1user", GreetingName.Resolve("", "1user"));
    }

    [Fact]
    public void Max_length_is_forty_characters()
    {
        Assert.Equal(40, GreetingName.MaxLength);
    }
}
