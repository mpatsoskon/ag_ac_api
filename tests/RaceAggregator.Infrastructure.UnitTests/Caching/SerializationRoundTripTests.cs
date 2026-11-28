using System.Buffers;
using System.Collections;
using System.Collections.Immutable;
using System.ComponentModel;
using System.Reflection;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using RaceAggregator.Application.Ports;
using RaceAggregator.Domain.Articles;
using RaceAggregator.Domain.Races;
using RaceAggregator.Domain.Track;
using RaceAggregator.Domain.Weather;
using RaceAggregator.Infrastructure.Caching;
using RaceAggregator.Infrastructure.OpenF1;

namespace RaceAggregator.Infrastructure.UnitTests.Caching;

public sealed class SerializationRoundTripTests
{
    private const int PayloadLimitBytes = 1_048_576;
    private static readonly DateTimeOffset Start = new(2024, 11, 3, 15, 0, 0, TimeSpan.Zero);

    private static readonly IHybridCacheSerializerFactory Factory = new ServiceCollection()
        .AddHybridCache().Services.BuildServiceProvider()
        .GetServices<IHybridCacheSerializerFactory>().Last();

    private static Race SampleRace(int round, int results) => new(
        2024, round, "Sao Paulo Grand Prix", Start, TimeSpan.FromMinutes(110),
        new Circuit("Interlagos", "Sao Paulo", "Brazil", new GeoPoint(-23.7036, -46.6997)),
        "2024 Sao Paulo Grand Prix",
        [.. Enumerable.Range(1, results).Select(i => new RaceResult(
            new Driver($"driver{i}", "DRV", $"Driver Number {i}"), "Some Team Name", i, i.ToString(), i,
            Outcome.Finished, "Finished", 71))]);

    private static TrackSession SampleSession(int readings) => new(
        9000, Start, Start.AddHours(2), Start.AddHours(1.9),
        [.. Enumerable.Range(0, readings).Select(i => new RainReading(Start.AddMinutes(i), i % 2 == 0))],
        [new RaceControlMessage(Start, 3, "Flag", "RED", "RED FLAG")]);

    private static HourlyReading SampleReading(int i) =>
        new(Start.AddHours(i), 18.5, 0.4, 12.2, 30.1, 61);

    public static TheoryData<string, object> Values => new()
    {
        { "season", new Season(2024, [SampleRace(1, 20)]) },
        { "empty season", new Season(2024, []) },
        { "track", new SeasonTrackData(2024, [SampleSession(5)]) },
        { "empty track", new SeasonTrackData(2024, []) },
        { "readings", new CachedItems<HourlyReading>([SampleReading(0), SampleReading(1)]) },
        { "no readings", new CachedItems<HourlyReading>([]) },
        { "batch", new ArticleBatch([new ArticlePage("a", "A", new Article("A", "s", "https://x", null)), new ArticlePage("b", "b", null)]) },
        { "empty batch", new ArticleBatch([]) },
        { "article", new Optional<Article>(new Article("A", null, "https://x", "https://t")) },
        { "missing article", new Optional<Article>(null) },
        { "titles", new CachedItems<string>(["a", "b"]) },
        { "no titles", new CachedItems<string>([]) },
        { "sessions", new CachedItems<OpenF1Session>([new OpenF1Session(9636, 1249, "Race", Start, Start.AddHours(2), false, "São Paulo", "Brazil", "Interlagos")]) },
        { "no sessions", new CachedItems<OpenF1Session>([]) },
    };

    private static byte[] Serialize<T>(T value)
    {
        var serializer = Create<T>();
        var writer = new ArrayBufferWriter<byte>();
        serializer.Serialize(value, writer);
        return writer.WrittenSpan.ToArray();
    }

    private static T Deserialize<T>(byte[] bytes) =>
        Create<T>().Deserialize(new ReadOnlySequence<byte>(bytes));

    private static IHybridCacheSerializer<T> Create<T>() =>
        Factory.TryCreateSerializer<T>(out var serializer)
            ? serializer
            : throw new InvalidOperationException($"No serializer for {typeof(T)}");

    private static void RoundTrip<T>(T value)
    {
        var bytes = Serialize(value);
        var copy = Deserialize<T>(bytes);
        Serialize(copy).ShouldBe(bytes);
    }

    [Theory]
    [MemberData(nameof(Values))]
    public void Every_cached_type_round_trips(string name, object value)
    {
        name.ShouldNotBeNullOrEmpty();
        typeof(SerializationRoundTripTests).GetMethod(nameof(RoundTrip), BindingFlags.NonPublic | BindingFlags.Static)!
            .MakeGenericMethod(value.GetType()).Invoke(null, [value]);

        AssertSealedAndImmutable(value.GetType(), []);
    }

    private static void AssertSealedAndImmutable(Type type, HashSet<Type> seen)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(ImmutableArray<>))
        {
            AssertSealedAndImmutable(type.GetGenericArguments()[0], seen);
            return;
        }

        if (type.IsPrimitive || type.IsEnum || type == typeof(string) || type == typeof(DateTimeOffset)
            || type == typeof(TimeSpan) || type == typeof(DateOnly) || !seen.Add(type))
        {
            return;
        }

        type.IsSealed.ShouldBeTrue($"{type} must be sealed");
        type.GetCustomAttribute<ImmutableObjectAttribute>()?.Immutable.ShouldBeTrue($"{type} must be [ImmutableObject(true)]");
        type.GetCustomAttribute<ImmutableObjectAttribute>().ShouldNotBeNull($"{type} must be [ImmutableObject(true)]");
        foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            AssertSealedAndImmutable(property.PropertyType, seen);
        }
    }

    [Fact]
    public void Full_size_values_fit_the_payload_limit()
    {
        var season = new Season(2024, [.. Enumerable.Range(1, 30).Select(round => SampleRace(round, 24))]);
        var track = new SeasonTrackData(2024, [.. Enumerable.Range(1, 30).Select(_ => SampleSession(200))]);

        Serialize(season).Length.ShouldBeLessThan(PayloadLimitBytes);
        Serialize(track).Length.ShouldBeLessThan(PayloadLimitBytes);
    }
}
