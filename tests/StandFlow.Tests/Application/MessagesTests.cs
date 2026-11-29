using System.Globalization;
using System.Reflection;
using StandFlow.Application.Resources;

namespace StandFlow.Tests.Application;

public class MessagesTests
{
    [Fact]
    public void Every_accessor_resolves_to_a_non_empty_text_in_the_test_culture()
    {
        Assert.Equal("es", CultureInfo.CurrentUICulture.Name);

        var accessors = typeof(Messages)
            .GetProperties(BindingFlags.Public | BindingFlags.Static)
            .Where(p => p.PropertyType == typeof(string) && p.GetMethod is not null)
            .ToList();
        Assert.NotEmpty(accessors);

        var problems = new List<string>();
        foreach (var accessor in accessors)
        {
            try
            {
                var value = (string?)accessor.GetValue(null);
                if (string.IsNullOrWhiteSpace(value))
                    problems.Add($"{accessor.Name}: vacía.");
            }
            catch (TargetInvocationException ex)
            {
                problems.Add($"{accessor.Name}: {ex.InnerException?.GetType().Name}: {ex.InnerException?.Message}");
            }
        }

        Assert.Empty(problems);
    }
}
