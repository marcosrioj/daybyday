using System.Text.Json;
using DayByDay.Security.Common.Persistence.Activity;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Activity;

public sealed class ActivityJsonTests
{
    [Fact]
    public void PreservesNullsFieldOrderAndExplicitConcealment()
    {
        ActivityField[] fields =
        [
            new("Name", null, "New"),
            new("Notes", "Old", null),
            new("Key", "[redacted]", "[redacted]"),
            new(new string('f', 64), "[value too long]", "[value too long]"),
            new("Answer", "Example", new string('a', 16_384)),
        ];
        var json = ActivityChanges.Encode(fields);
        Assert.StartsWith("""[{"field":"Name","before":null,"after":"New"}""", json);
        Assert.Equal(fields, ActivityChanges.Decode(json));
    }

    [Theory]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("[null]")]
    [InlineData("""[{"field":"Name","before":"A"}]""")]
    [InlineData("""[{"Field":"Name","before":"A","after":"B"}]""")]
    [InlineData("""[{"field":"Name","before":"A","after":"B","hidden":"C"}]""")]
    [InlineData("""[{"field":"Name","before":"A","after":"B","after":"C"}]""")]
    [InlineData("""[{"field":"Name","before":false,"after":"B"}]""")]
    [InlineData("""[{"field":"Name","before":"A","after":"\u0000"}]""")]
    public void RejectsInvalidJsonContracts(string json) =>
        Assert.Throws<JsonException>(() => ActivityChanges.Decode(json));

    [Fact]
    public void BothDirectionsEnforceFieldAndPayloadLimits()
    {
        static void Reject(params ActivityField[] fields)
        {
            Assert.Throws<JsonException>(() => ActivityChanges.Encode(fields));
            var json = JsonSerializer.Serialize(fields, JsonSerializerOptions.Web);
            Assert.Throws<JsonException>(() => ActivityChanges.Decode(json));
        }

        Reject(new ActivityField(" ", null, "B"));
        Reject(new ActivityField("Name", "A", "A"));
        Reject(new ActivityField("Notes", null, null));
        Reject(new ActivityField("Notes", null, new string('v', 16_385)));
        Reject(new ActivityField(new string('f', 65), null, "B"));
        Reject(new("Name", null, "B"), new("Name", "B", "C"));
        Reject(Enumerable.Range(1, 33).Select(i => new ActivityField($"Name {i}", "A", "B")).ToArray());
        var longText = new string('é', 16_384);
        Reject(Enumerable.Range(1, 12).Select(i => new ActivityField($"Name {i}", null, longText)).ToArray());
    }
}
