using Microsoft.Extensions.Time.Testing;
using RaceAggregator.Application.Seasons;
using RaceAggregator.Application.Sources;
using RaceAggregator.Application.UnitTests.TestDoubles;
using RaceAggregator.Domain.Articles;

namespace RaceAggregator.Application.UnitTests.Seasons;

public class SeasonLoaderTests
{
    [Fact]
    public async Task Enricher_work_starts_before_the_races_arrive()
    {
        var world = new PendingWorld();
        var load = world.Loader().LoadAsync(2024, null, TestContext.Current.CancellationToken);
        await world.WhenStarted("races", "early");
        world.CompletedCalls.ShouldBeEmpty();
        world.ReleaseAll();
        await load;
    }

    [Fact]
    public async Task Time_limits_start_when_the_races_arrive()
    {
        var time = new FakeTimeProvider();
        var world = new PendingWorld(time, enricherLimit: TimeSpan.FromSeconds(30));
        var load = world.Loader().LoadAsync(2024, null, TestContext.Current.CancellationToken);
        time.Advance(TimeSpan.FromSeconds(40));            // races pending: no limit may be running yet
        world.Release("races");
        world.Release("quick");                            // finished well inside its limit: must be Ok
        var released = time.GetUtcNow();
        for (var i = 0; i < 60 && !load.IsCompleted; i++)
        {
            time.Advance(TimeSpan.FromSeconds(1));
            await Task.WhenAny(load, Task.Delay(5, TestContext.Current.CancellationToken));
        }
        (time.GetUtcNow() - released).ShouldBeGreaterThanOrEqualTo(TimeSpan.FromSeconds(30));
        var sources = (await load).Sources;
        sources.Single(s => s.Section == "slow").Detail.ShouldBe("timeout");
        sources.Single(s => s.Section == "quick").Status.ShouldBe(SectionState.Ok);
    }

    [Fact]
    public async Task Primary_failure_cancels_and_awaits_the_enrichers()
    {
        var world = new PendingWorld();
        var lingering = new LingeringEnricher();
        var load = world.Loader(lingering).LoadAsync(2024, null, TestContext.Current.CancellationToken);
        await world.WhenStarted("races", "early");

        world.Fail("races", new SourceUnavailableException("jolpica", SourceFailure.ProviderError));
        world.Fail("fallback", new SourceUnavailableException("openf1", SourceFailure.LiveSessionLockout));
        await Task.WhenAny(load, Task.Delay(50, TestContext.Current.CancellationToken));
        load.IsCompleted.ShouldBeFalse();

        lingering.Finish();
        await Should.ThrowAsync<ResultsUnavailableException>(load);
        world.EnricherTokensCancelled.ShouldBeTrue();
        world.EnricherTasks.ShouldAllBe(task => task.IsCompleted);
    }

    [Fact]
    public async Task Contributions_are_applied_after_every_enricher_finishes()
    {
        var world = new PendingWorld();
        var load = world.Loader().LoadAsync(2024, null, TestContext.Current.CancellationToken);
        world.Release("races");
        world.Release("early");
        world.Release("quick");
        await world.WhenStarted("slow");
        world.AppliedContributions.ShouldBeEmpty();

        world.Release("slow");
        var races = (await load).Races;

        world.AppliedContributions.ShouldAllBe(applied => applied.EveryEnricherFinished);
        races.Select(race => race.Article?.Title).ShouldBe(["early slow quick", "early slow quick", "early slow quick"]);
    }

    [Fact]
    public async Task Enricher_failure_empties_its_section_as_unavailable()
    {
        var world = new PendingWorld();
        var faulted = new InvalidOperationException("quick broke");
        var thrown = new InvalidOperationException("thrown instead of a task");
        world.Fail("quick", faulted);
        world.ReleaseAll();

        var result = await world.Loader(new ThrowsSynchronously(thrown))
            .LoadAsync(2024, null, TestContext.Current.CancellationToken);

        result.Sources.ShouldBe(
        [
            new SectionStatus("races", "jolpica", DataOrigin.Primary, SectionState.Ok, null),
            new SectionStatus("early", "fake", null, SectionState.Ok, null),
            new SectionStatus("slow", "fake", null, SectionState.Ok, null),
            new SectionStatus("quick", "fake", null, SectionState.Unavailable, "provider error"),
            new SectionStatus("throwing", "fake", null, SectionState.Unavailable, "provider error"),
        ]);
        result.Races.Select(race => race.Article?.Title).ShouldBe(["early slow", "early slow", "early slow"]);
        world.Log.Collector.GetSnapshot().Select(record => record.Exception).ShouldBe([faulted, thrown]);
    }

    [Fact]
    public async Task Expired_limit_keeps_finished_contributions()
    {
        var time = new FakeTimeProvider();
        var world = new PendingWorld(time, enricherLimit: TimeSpan.FromSeconds(30));
        var load = world.Loader(new FirstRaceThenTimeout()).LoadAsync(2024, null, TestContext.Current.CancellationToken);
        world.Release("races");
        for (var i = 0; i < 60 && !load.IsCompleted; i++)
        {
            time.Advance(TimeSpan.FromSeconds(1));
            await Task.WhenAny(load, Task.Delay(5, TestContext.Current.CancellationToken));
        }

        var result = await load;

        result.Sources.Single(s => s.Section == "partial")
            .ShouldBe(new SectionStatus("partial", "fake", null, SectionState.Partial, "timeout"));
        result.Races.Select(race => race.Article?.Title).ShouldBe(["partial", null, null]);
    }

    [Fact]
    public async Task Client_abort_is_rethrown_after_awaiting_the_enrichers()
    {
        using var client = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var world = new PendingWorld();
        var lingering = new LingeringEnricher();
        var load = world.Loader(lingering).LoadAsync(2024, null, client.Token);
        world.Release("races");

        await client.CancelAsync();
        await Task.WhenAny(load, Task.Delay(50, TestContext.Current.CancellationToken));
        load.IsCompleted.ShouldBeFalse();

        lingering.Finish();
        await Should.ThrowAsync<OperationCanceledException>(load);
    }

    [Fact]
    public async Task Only_round_assembles_one_race_or_none()
    {
        var world = new PendingWorld();
        world.ReleaseAll();

        var one = await world.Loader().LoadAsync(2024, 2, TestContext.Current.CancellationToken);
        var none = await world.Loader().LoadAsync(2024, 99, TestContext.Current.CancellationToken);

        var record = one.Races.ShouldHaveSingleItem();
        record.Race.Round.ShouldBe(2);
        record.Article.ShouldNotBeNull().Title.ShouldBe("early slow quick");
        none.Races.ShouldBeEmpty();
    }

    [Fact]
    public async Task Fallback_origin_is_reported_on_races()
    {
        var world = new PendingWorld();
        world.Fail("races", new SourceUnavailableException("jolpica", SourceFailure.ProviderError));
        world.ReleaseAll();

        var sources = (await world.Loader().LoadAsync(2024, null, TestContext.Current.CancellationToken)).Sources;

        sources[0].ShouldBe(new SectionStatus("races", "openf1", DataOrigin.Fallback, SectionState.Ok, "provider error"));
        sources.Skip(1).Select(source => source.Origin).ShouldBe([null, null, null]);
    }

    // Finishes the first race, then waits on the others until its time limit and reports what it finished.
    private sealed class FirstRaceThenTimeout : IRaceEnricher
    {
        public string Section => "partial";

        public string Provider => "fake";

        public TimeSpan TimeLimit => TimeSpan.FromSeconds(30);

        public async Task<Enrichment> EnrichAsync(EnrichmentContext context, CancellationToken cancellation)
        {
            var first = (await context.Races).Value.Races[0];
            var finished = new Dictionary<int, Action<RaceRecordBuilder>>
            {
                [first.Round] = builder => builder.Article = new Article("partial", null, "https://example.org", null),
            };
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellation).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            return new Enrichment(new SectionStatus(Section, Provider, null, SectionState.Partial, "timeout"), finished);
        }
    }

    private sealed class ThrowsSynchronously(Exception error) : IRaceEnricher
    {
        public string Section => "throwing";

        public string Provider => "fake";

        public TimeSpan TimeLimit => TimeSpan.FromSeconds(30);

        public Task<Enrichment> EnrichAsync(EnrichmentContext context, CancellationToken cancellation) => throw error;
    }

    // Ignores cancellation until finished, like cleanup that outlasts the client.
    private sealed class LingeringEnricher : IRaceEnricher
    {
        private readonly TaskCompletionSource _finish = new();

        public string Section => "lingering";

        public string Provider => "fake";

        public TimeSpan TimeLimit => TimeSpan.FromSeconds(30);

        public void Finish() => _finish.SetResult();

        public async Task<Enrichment> EnrichAsync(EnrichmentContext context, CancellationToken cancellation)
        {
            await _finish.Task;
            cancellation.ThrowIfCancellationRequested();
            return new Enrichment(
                new SectionStatus(Section, Provider, null, SectionState.Ok, null),
                new Dictionary<int, Action<RaceRecordBuilder>>());
        }
    }
}
