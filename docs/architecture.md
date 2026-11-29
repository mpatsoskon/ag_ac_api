# Architecture

This is a guide to the code for reviewers: how a request flows, why the parts are split the way they are, and what it takes to add an API. The [README](../README.md) covers running the service and what it does from the outside.

## Layers

Four projects, each depending only on the ones to its left:

```
Domain  <-  Application  <-  Infrastructure  <-  Api
```

| Project | Holds | References |
|---|---|---|
| `RaceAggregator.Domain` | races and results, the race window, the weather and track calculations, the conditions rule, the wet-versus-dry comparison, and `RaceAssembler`, which turns one race's raw data into a `RaceRecord`. Pure functions and immutable records, with no I/O. | nothing |
| `RaceAggregator.Application` | the ports (`IRaceResultsSource`, `ITrackDataSource`, `IWeatherSource`, `IArticleSource`), the results fallback, the season loader and its three enrichers, the two query handlers and the request parser, the statistics port and the anomaly rule | Domain, and `Microsoft.Extensions.Logging.Abstractions` |
| `RaceAggregator.Infrastructure` | one folder per provider (options, DTOs, adapter, registration), the HTTP pipeline, the cached decorators, the statistics store, the anomaly monitor, JWT issuing and the demo users | Application, Domain |
| `RaceAggregator.Api` | `Program.cs`, the endpoints, the response contracts, error mapping, OpenAPI, and the composition root | Application, Infrastructure |

- Application never sees `IOptions`. Its settings are plain records (`RacesSettings`, `TrackSettings`, `WeatherSettings`, `FallbackSettings` and the others), built from the validated options in `src/RaceAggregator.Api/Composition/ApplicationServices.cs`, `src/RaceAggregator.Infrastructure/DependencyInjection.cs`, and `src/RaceAggregator.Infrastructure/Caching/CachingRegistration.cs` for `FallbackSettings`.
- Endpoints call their handler directly. There is no mediator and no layer that only forwards calls: `GET /api/statistics` reads the statistics store itself.
- Responses are records in `src/RaceAggregator.Api/Contracts`, strongly typed, with no `object` or dictionary bags.

## The list request

`GET /api/races?season=2024&q=rain` on a cold cache:

```
RacesEndpoints -> GetRacesHandler
  |  RacesRequestParser: a bad value -> 400
  |
  |  Started together, before anything is awaited:
  |    SeasonLoader
  |      races      FallbackRaceResults: Jolpica, then OpenF1 if Jolpica fails
  |      track      TrackEnricher: OpenF1 at once, because it doesn't need the races
  |      weather    WeatherEnricher: waits for the races
  |      articles   ArticlesEnricher: waits for the races
  |    season article   Wikipedia
  |    search           Wikipedia, only when q is given
  |
  |  The races arrive, and each enricher's time limit starts:
  |      weather    one Open-Meteo call per race, at most 8 at a time
  |      articles   the season's race pages, 20 titles per call
  |      track      each race matched to its OpenF1 race session
  |    (no races from either provider: cancel the rest, await it, 503)
  |
  |  Every enricher has finished or run out of time:
  |    contributions applied to one RaceRecordBuilder per race
  |    RaceAssembler (Domain): race window, track metrics, weather summary, verdicts
  |    RaceListing: winner, dates, q -> wetVsDry -> conditions -> sort -> page
  v
200: sources, wetVsDry, the page of items, seasonArticle
```

- **What runs at the same time.** For a season from 2023, Jolpica, OpenF1 and Wikipedia are called at once, before any of them has answered. Open-Meteo and the Wikipedia page batches start as soon as the races arrive, while OpenF1 may still be running. Before 2023 the track enricher returns `not-covered` without a call, so Jolpica and Wikipedia start together and Open-Meteo follows.
- **No races.** If neither provider returns the season, the loader cancels the enrichers it started and awaits them, the handler cancels the Wikipedia calls and awaits them, and the endpoint answers `503` naming each provider's failure. No task is left running or unobserved.
- **Client disconnect.** The request's token reaches every port call. The loader still awaits every task it started, and no response is built.
- **The comparison** is computed after the `winner`, date and `q` filters but before `conditions`, so `?conditions=wet` still compares wet races with dry ones.
- **The detail request.** `GET /api/races/{season}/{round}` validates both values, then calls the same `SeasonLoader` with `onlyRound`. It uses the same fallback, cache entries and enrichers, restricted to one race. The articles enricher still asks for every title of the season, so the detail reuses the list's cached page batch. `RaceDetailsResponse` then adds the classification, the race-control events and the hourly weather.

## The enricher contract

`IRaceEnricher`, in `src/RaceAggregator.Application/Seasons/IRaceEnricher.cs`:

```csharp
string Section { get; }      // "track", "weather" or "articles"
string Provider { get; }     // "openf1", "open-meteo" or "wikipedia"
TimeSpan TimeLimit { get; }  // counted from when the races arrive
Task<Enrichment> EnrichAsync(EnrichmentContext context, CancellationToken cancellation);
```

- The context carries the season, the optional round, the races as a `Task<Sourced<Season>>`, and the request's token. An enricher that needs the races awaits that task. The track enricher starts its OpenF1 calls before awaiting it.
- An `Enrichment` is the section's status plus one contribution per round: an `Action<RaceRecordBuilder>` that sets the enricher's own raw data, such as `builder => builder.Hourly = readings`.
- `SeasonLoader` starts every registered enricher, awaits them all, and only then applies the contributions to one builder per race, one after another. Nothing shared is changed while enrichers run, and the loader never sees what a contribution sets.
- An enricher that throws empties only its own section (`unavailable`, `provider error`). One that runs out of time keeps the races that finished (`partial`), or shows `unavailable` with `timeout`. Neither fails the request.
- Each time limit is its own `CancellationTokenSource`, built with the app's `TimeProvider` and armed with `CancelAfter` when the races arrive. The enricher gets a token linked from it and the request's token. `CancelAfter` on the linked source would arm a real timer, and the limits couldn't be tested with `FakeTimeProvider`.

**Why derived values are computed at assembly.** The race window needs OpenF1's chequered flag, and the weather summary needs the window. If the weather enricher computed its summary, it would have to wait for the track enricher. Instead, enrichers contribute raw data only, and `RaceAssembler` (`src/RaceAggregator.Domain/Records/RaceAssembler.cs`) computes the window, the track metrics, the weather summary and the verdicts once everything is in. The enrichers stay independent of each other, the rules stay pure functions with their own unit tests, and a race without track data falls back to its scheduled start with no special case.

## Adding an API

A new provider, or a new kind of data from a provider already in use, follows the same steps. Say the race list should show OpenF1's tyre stints, or each race's pit stops. `SeasonLoader`, the handlers and the other enrichers stay as they are.

1. **A port** in `src/RaceAggregator.Application/Ports/`: an interface returning a sealed record marked `[ImmutableObject(true)]` with immutable collections, so HybridCache can hand every caller the same instance. Example: `ITrackDataSource.cs` and `SeasonTrackData.cs`.
2. **An adapter** in the provider's folder under `src/RaceAggregator.Infrastructure/`: its DTOs, and a class implementing the port that calls the provider's named client through `GetJsonAsync` in `src/RaceAggregator.Infrastructure/Http/ProviderHttp.cs`, which turns every failure into a classified `SourceUnavailableException`. Example: `src/RaceAggregator.Infrastructure/OpenMeteo/OpenMeteoDtos.cs` and `OpenMeteoWeather.cs`. Data from a provider already registered, such as pit stops from Jolpica, reuses that provider's client, rate limiter and breaker, and skips the next step.
3. **A new provider's options and registration:**
   - an options class deriving from `src/RaceAggregator.Infrastructure/Http/ExternalApiOptions.cs`, and its section under `Sources` in `src/RaceAggregator.Api/appsettings.json`. Example: `src/RaceAggregator.Infrastructure/OpenMeteo/OpenMeteoOptions.cs`.
   - a name in `src/RaceAggregator.Infrastructure/Http/ApiNames.cs`, and the provider's documented limits in `src/RaceAggregator.Infrastructure/Http/ProviderLimits.cs`.
   - a registration method that binds and validates the options and calls `AddExternalApi` from `src/RaceAggregator.Infrastructure/Http/ExternalApiRegistration.cs`, called from `src/RaceAggregator.Infrastructure/DependencyInjection.cs`. Example: `src/RaceAggregator.Infrastructure/OpenMeteo/OpenMeteoRegistration.cs`. The helper adds the resilience pipeline, the API's shared rate limiter and the timing handler, and registers the API's name, so `/api/statistics` lists it and the test factory fakes its client.
4. **A cached decorator** in `src/RaceAggregator.Infrastructure/Caching/`, with its key in `CacheKeys.cs` (prefixed `v1:` and built with the invariant culture), registered as the port in front of the keyed adapter. Example: `CachedWeather.cs`, registered in `src/RaceAggregator.Infrastructure/OpenMeteo/OpenMeteoRegistration.cs`.
5. **An enricher** in `src/RaceAggregator.Application/Seasons/`, implementing `IRaceEnricher`, with its settings record in the same file. Register it in `src/RaceAggregator.Api/Composition/ApplicationServices.cs` with `AddSingleton<IRaceEnricher, ...>()`, and give it a time limit in `src/RaceAggregator.Api/Composition/EnrichmentOptions.cs` and the `Enrichment` section of `appsettings.json`. Example: `src/RaceAggregator.Application/Seasons/WeatherEnricher.cs`.
6. **The race record:** one property on `src/RaceAggregator.Application/Seasons/RaceRecordBuilder.cs`, passed through `RaceAssembler.Assemble` into `src/RaceAggregator.Domain/Records/RaceRecord.cs`, with a Domain calculation if the data needs deriving. Example: `src/RaceAggregator.Domain/Track/TrackCalculator.cs`.
7. **The response:** one field on `RaceItem` in `src/RaceAggregator.Api/Contracts/RacesContracts.cs`. The detail response lists its fields explicitly, so add the field to `RaceDetailsResponse` in `src/RaceAggregator.Api/Contracts/RaceDetailsContracts.cs` if the detail should show it.

The new section appears in `sources` with no further change, because the loader reports every enricher's status, and the detail endpoint gets the data too, because it goes through the same loader. Tests to follow: `OpenF1TrackDataTests` for an adapter tested against samples, `CachedAdaptersTests` and `SerializationRoundTripTests` for the cached type, `WeatherEnricherTests` for the enricher, and `RateLimitArithmeticTests` for a new provider's default rate limit.

## Results: two providers behind one port

- `IRaceResultsSource` (`src/RaceAggregator.Application/Ports/IRaceResultsSource.cs`) has two adapters, `JolpicaRaceResults` and `OpenF1RaceResults`, each behind its own `CachedRaceResults`. Swapping a provider looks the same: a new adapter for the same port.
- `FallbackRaceResults` (`src/RaceAggregator.Application/Sources/FallbackRaceResults.cs`) runs the order: Jolpica, then OpenF1 for seasons from `Sources:OpenF1:FirstSeason` (2023), then a `ResultsUnavailableException` carrying each provider's failure, which becomes the `503`. An empty season from Jolpica counts as a failure.
- It returns the season with its provider, its origin (`primary` or `fallback`) and Jolpica's failure, which become the `races` entry in `sources`.
- Every request asks Jolpica first, and each provider's copy is cached under its own key. A season once served by the fallback therefore comes from Jolpica again as soon as Jolpica answers.
- The OpenF1 results adapter and the track data adapter share one named client, one rate limiter, one breaker, and the season's sessions call (`OpenF1Sessions`).

## The HTTP pipeline

Each external API has one named client, registered by `AddExternalApi` in `src/RaceAggregator.Infrastructure/Http/ExternalApiRegistration.cs`. From outer to inner:

| | Layer | What it does |
|---|---|---|
| 1 | total timeout | bounds the whole call: every attempt, backoff and rate-limiter wait |
| 2 | retry | exponential backoff with jitter, for network errors, attempt timeouts, `408`, `5xx`, and a `429` whose `Retry-After` is absent or at most `Sources:Retry:MaxRetryAfterSeconds` (5) |
| 3 | circuit breaker | one per API, counting only network errors, attempt timeouts, `408`, `5xx` and OpenF1's lockout |
| 4 | rate limiter | the API's token bucket, one instance shared by every caller; Wikipedia's is chained with a limit of 3 requests in flight |
| 5 | attempt timeout | bounds one attempt |
| 6 | timing handler | records each attempt for the statistics, body included |
| 7 | fault injection | Development only |
| 8 | OpenF1 classifier | OpenF1 only: the live-session `401` becomes `live session lockout`, and "No results found." (`404`) becomes an empty list |
| 9 | `SocketsHttpHandler` | automatic decompression, and a 5-minute connection lifetime so DNS changes are picked up |

- Layers 1 to 5 are a custom pipeline, not the standard resilience handler. The standard handler puts the rate limiter outermost, so retries would skip it.
- Polly's own `Retry-After` handling is off, because it waits for any `Retry-After`, however long. A custom delay waits the longer of the backoff and a short `Retry-After`.
- The breaker's predicate lists what it counts rather than what it ignores, so the limiter's rejections, an open circuit and cancellations can never open it.
- `HttpClient.Timeout` is infinite, so the total timeout is the only bound and a long call is always classified as `timeout`.
- Every client sends `Sources:UserAgent`.
- Checked at startup for each API: the attempt timeout is at most the total timeout, the breaker's sampling duration is at least twice the attempt timeout, and there is at least one retry. A test builds every pipeline from the default settings.

How each outcome is handled:

| Outcome | Retried | Counted by the breaker | Class |
|---|---|---|---|
| Network error (`HttpRequestException`) | yes | yes | `provider error` |
| Attempt timeout | yes | yes | `timeout` |
| Total timeout | no | no | `timeout` |
| `5xx`, `408` | yes | yes | `provider error` |
| `429` with no `Retry-After`, or one of at most 5 seconds | yes | no | `rate limited` if it persists |
| `429` with a longer `Retry-After` | no | no | `rate limited`, keeping the header for the `503` |
| OpenF1 `401` "Live F1 session in progress" | no | yes | `live session lockout` |
| OpenF1 `404` "No results found." | no | no | not an error: an empty result |
| The rate limiter's rejection (queue full) | no | no | `rate limited` |
| Open circuit | no | no | `circuit open` |
| Other `4xx`, unreadable JSON | no | no | `provider error` |
| The caller's cancellation | no | no | rethrown, never classified |

Enrichment sections report the same classes in their `detail`. When both results providers fail, the `503` names both, and a `rate limited` failure adds `Retry-After`: the provider's value, the rate limiter's hint, or else 60 seconds.

## Caching

- HybridCache, with an in-process first level, and Redis as the second level when `ConnectionStrings:Redis` is set.
- Each port call's result is cached, per provider and input. Responses are not: filtering, sorting, paging and the comparison are computed per request from cached data.
- **Failures are never cached.** HybridCache stores whatever a fetch returns and skips only a thrown exception, so every failure throws `SourceUnavailableException`, and section statuses are built outside the cached call.
- **Known empties are cached as values,** so asking again costs nothing: a missing page in a batch, a search with no hits, a missing season article, and OpenF1's "No results found.". A season's sessions are the exception: a completed season without a race session is a fault upstream, so it fails as a `provider error` and is not cached.
- **Cached types** are sealed records marked `[ImmutableObject(true)]`, with immutable collections. HybridCache then hands every caller the same instance instead of deserializing a copy on each hit, and callers never change them in place.
- **Serialization.** HybridCache serializes every value it stores, even without Redis, to measure its size. A test round-trips every cached type through the app's serializer, empty collections included, and checks that the largest stays under the 1 MiB payload limit. The track data keeps only the race sessions' readings for that reason.
- **Concurrent misses** for one key share one fetch, which runs with a token of its own, cancelled only when every waiting caller has cancelled. One client disconnecting can't fail another client's identical request.
- **Keys** start with `v1:`, a prefix to change when a cached shape changes, so old Redis entries are ignored instead of read into the new shape. Numbers in keys use the invariant culture, and text is trimmed and lower-cased, except page titles, which Wikipedia treats as case-sensitive and which are hashed as given. The 100-character cap on `q` keeps keys under HybridCache's 1,024-character limit.

| Data | Key | TTL |
|---|---|---|
| A season's results, Jolpica | `v1:jolpica:season:{season}` | `Cache:DefaultTtlDays` (30 days) |
| A season's results, OpenF1 (the fallback) | `v1:openf1:season:{season}` | 30 days |
| A season's sessions, OpenF1 (shared by both adapters) | `v1:openf1:sessions:{season}` | 30 days |
| A season's track data, OpenF1 | `v1:openf1:track:{season}` | 30 days |
| Weather for a location and three UTC days | `v1:om:wx:{lat:F2}:{lon:F2}:{from}:{to}` | 30 days |
| A season's race pages | `v1:wiki:pages:{season}:{hash of the sorted titles}` | `Cache:WikipediaTtlDays` (7 days) |
| A season's article | `v1:wiki:season:{season}` | 7 days |
| A relevance search | `v1:wiki:search:{season}:{term}` | 7 days |

- The page key hashes the titles, so the fallback's titles, such as "2024 São Paulo Grand Prix", get their own entry next to Jolpica's.
- The season article's key is the season alone, the whole input of its port call: `IArticleSource.GetSeasonArticleAsync` takes no title, and the Wikipedia adapter builds it with `ArticleTitles.SeasonArticle`.
- A port call made of several requests, such as Jolpica's result pages or OpenF1's five track calls, is cached as one result. The one inner call cached on its own is OpenF1's sessions call: both OpenF1 adapters need it, and sharing it saves a 2.3-second rate-limiter wait on the fallback path.
- Seasons are complete, so results, track data and weather can live 30 days. Articles can be edited, so they live 7.

## Request statistics

- The timing handler (`src/RaceAggregator.Infrastructure/Http/TimingHandler.cs`) records every attempt: the API's name, the duration measured with `TimeProvider`, and whether it failed. It sits inside the resilience pipeline, so each retry is measured on its own and rate-limiter waits are not. It buffers the whole body before stopping the clock, so a slow body is measured too.
- A failed attempt is one that threw, timed out, was cancelled, or got a non-success status. The OpenF1 classifier, which sits inside the timing handler, turns "No results found." into an empty list, so it counts as a success.
- The store (`src/RaceAggregator.Infrastructure/Statistics/InMemoryRequestStatisticsStore.cs`) is a singleton holding a `ConcurrentDictionary` with one `ApiRequestStats` per registered API. Each entry guards all its fields with its own `System.Threading.Lock`: the lifetime totals, overall and per bucket, and a ring of per-minute slots covering the anomaly window plus the current minute. A write that reaches a slot from an older minute resets it, and a read ignores slots outside the window, so a quiet API shows no stale minutes.
- A snapshot is copied under the same lock, so in every snapshot the bucket counts add up to the total. Averages are `null` when there is nothing to average.
- **Why a lock and not `Interlocked`:** one update changes the count, the sum, a bucket and a minute slot, and these must agree with each other. With separate atomic operations a reader could see one request's count with another's sum. A short lock is easy to prove correct, costs nothing next to network latency, and APIs don't contend with each other. `StatisticsStoreTests` runs recorders in parallel and checks that the totals are exact and every snapshot is consistent.
- `GET /api/statistics` reads a snapshot from the store directly.

## Anomaly detection

- `AnomalyRule.Evaluate` (`src/RaceAggregator.Application/Anomalies/AnomalyRule.cs`) is a pure function over one API's snapshot. The hosted service, `AnomalyMonitor` (`src/RaceAggregator.Infrastructure/Anomalies/AnomalyMonitor.cs`), only ticks, takes a snapshot, evaluates each API and logs.
- The recent window is the current minute plus the previous `AnomalyDetection:WindowMinutes` (5) whole minutes. The baseline is every older request: the lifetime totals minus the recent window. Leaving the recent window out keeps a slowdown from raising its own baseline.
- It logs one warning per API per tick when the recent average is above the baseline average times `Threshold` (1.5), with at least `MinRecentRequests` (5) recent and `MinBaselineRequests` (20) baseline requests. The warning is a source-generated `LoggerMessage` with structured fields.
- The `PeriodicTimer` runs on `TimeProvider`, and `EvaluateOnce` runs a single evaluation, so tests use `FakeTimeProvider` instead of racing the timer. An exception in one evaluation is logged, and the service keeps running.

## Tracing on a cache miss

HybridCache runs a miss on the thread pool without the request's execution context whenever the caller's token can be cancelled, which is every miss here. The logs and traces of the outbound calls made on a miss are therefore not linked to the request's `traceId`. With `Logging__Console__IncludeScopes=true`, a cold load shows the HTTP client's log lines with their own `HTTP GET` scope but without the request's `TraceId` and `RequestPath`. Matching them to a request goes by time, API and URL. The `traceId` in a problem details response still identifies the request itself.

## Decision records

### No database

- **Context:** every source is a public API, and only completed seasons are served, so the data doesn't change once fetched.
- **Decision:** no database. Provider responses are cached, not stored, and the list's filtering, sorting, paging and comparison are computed per request from the cached data.
- **Consequences:** there is nothing to migrate or seed, and a reviewer needs only the .NET SDK. A new season costs a few seconds of live calls, and a restart clears the cache unless Redis is configured. An ingestion design, where data is loaded into a store that queries then read, would have replaced the live parallel fetching and the fallback that the brief asks for.

### No mediator

- **Context:** Clean Architecture is often paired with a mediator. MediatR is now commercially licensed. The free `Mediator` library would add a hop to each of two read-only queries, and the real cross-cutting work (timing, retries, timeouts) happens on the HTTP client, not in a request pipeline.
- **Decision:** each read is a query with its own handler, `GetRacesHandler` and `GetRaceDetailsHandler`, and endpoints call the handler directly. `GET /api/statistics` reads the store directly, because a handler there would only forward the call.
- **Consequences:** the flow can be followed from the endpoint with "go to definition". Reviewers who expect a mediator won't find one: the separation of reads lives in the structure instead.

### HybridCache with optional Redis

- **Context:** repeated requests must not call the providers, a review session has to stay within free-tier limits, and two identical cold requests shouldn't fetch twice. Redis was wanted as an option, but running the service shouldn't need Docker.
- **Decision:** HybridCache, in process, with Redis as a second level when `ConnectionStrings:Redis` is set. The Redis client fails fast: `AbortOnConnectFail` off, `BacklogPolicy.FailFast`, and 1-second timeouts.
- **Consequences:** concurrent identical misses share one fetch. With Redis, cached seasons survive restarts and are shared between instances; with Redis configured but stopped, each miss logs Error lines for the failed read and write, and costs no extra wait. HybridCache serializes everything it stores, so every cached type has a round-trip test and must stay under the payload limit.

### One lock per API

- **Context:** every outbound attempt updates the statistics, and `/api/statistics` and the anomaly monitor read them concurrently. The brief's evaluation criteria name concurrency and thread safety in the statistics.
- **Decision:** a `ConcurrentDictionary` with one entry per API, each entry guarding its counters with its own `System.Threading.Lock`, and snapshots copied under that lock.
- **Consequences:** a snapshot is never torn: its bucket counts always add up to its total. Updates for different APIs never wait for each other. The statistics are per instance and start at process start.

### Completed seasons from 2007

- **Context:** Jolpica has no start times before 2005, and its 2005 and 2006 times are local times stamped as UTC: Melbourne reads 14:00Z, though the race started at 03:00 UTC. A wrong start puts the weather window in the wrong place. A season in progress keeps changing.
- **Decision:** only completed seasons are served, from `Seasons:Min` (2007) to last year. Any other season gets `400`.
- **Consequences:** race, track and weather data never change, so they are cached for 30 days. The current season is out of scope.

### Jolpica primary, OpenF1 fallback

- **Context:** on 2026-11-28, OpenF1 answered every request with `401` during a live session: free access to all of its data, past sessions included, is closed while any Formula 1 session runs. With OpenF1 as the only source of results, every race weekend would take the service down. Jolpica has no such lockout, gives circuit coordinates, and covers every season.
- **Decision:** Jolpica is the primary source of results. OpenF1 provides the track data, and is the fallback for results from 2023 (`Sources:OpenF1:FirstSeason`). The lockout is classified as `live session lockout`, not retried, and counted by the breaker.
- **Consequences:** a Jolpica outage is invisible for cached seasons, and seasons from 2023 are served by OpenF1 with `origin: fallback`, OpenF1's spelling of names and no weather, since OpenF1 has no coordinates. During a live session the track section is unavailable and verdicts come from the weather model. Seasons before 2023 fall back only to the cache, then `503`.

### The chequered-flag window

- **Context:** both providers' start times are scheduled ones. São Paulo 2024 started at 15:49:58 UTC after an aborted start, while Jolpica says 17:00, and Jolpica's 2024 Las Vegas start is a day early. A window in the wrong place measures the wrong rain.
- **Decision:** for races with OpenF1 data, the window starts at the chequered flag minus the winner's race time; otherwise at the scheduled start. It lasts the race time, at least 60 minutes, or 120 minutes without a race time. Each race is matched to the closest OpenF1 race session within 48 hours of its scheduled start.
- **Consequences:** delayed and restarted races are measured over the racing itself: Belgium 2025 started 80 minutes late. Races before 2023 keep their scheduled start, so a start delayed on the day (Spa 2021) can't be corrected. The 60-minute floor keeps a race abandoned behind the safety car, like Spa 2021 with 3 minutes 27 seconds of racing, from reading `dry`.

### The track sensor decides

- **Context:** races from 2023 have two rain signals: OpenF1's track-side rain sensor, read once a minute, and Open-Meteo's weather model. The model is coarse, and coarser still before 2017, when it comes from ERA5 at 0.25 degrees.
- **Decision:** the verdict is the sensor's when there is one (rain in at least 8% of the window's readings), otherwise the model's (at least 0.15 mm over the window). Both verdicts are returned. The thresholds were fitted on the 70 races of 2023 to 2025.
- **Consequences:** on those races the sensor's shares split cleanly, with 8 races at 0.11 or more and the rest at 0.06 or less. The model agrees with the sensor on 66 of the 70: it misses Spa 2023 and calls Barcelona 2024, Monza 2024 and Belgium 2025 wet. These are in-sample fits, not validations, and every race can be checked through the API. The sensor measures falling rain, so rain that stops before the start doesn't count. Before 2023 only the model judges.

### Batched Wikipedia calls

- **Context:** Wikimedia allows about 200 requests a minute to a client with a contact in its User-Agent, at most 3 at a time, and about 10 a minute without a contact. The REST summary endpoint takes one call per race.
- **Decision:** the Action API, with up to 20 titles per call (its limit for intro extracts) and redirects resolved. The season article and the relevance search take one call each. The User-Agent carries the repository's URL as the contact.
- **Consequences:** a season's race articles take 2 calls instead of about 24, plus one for the season article and one per new search term. Titles are normalised and redirects resolved, so search hits match races by their resolved page title. The batches succeed or fail together: one that still fails after its retries leaves the `articles` section `unavailable` for that request, and since failures aren't cached, the next request tries again. Caching each batch on its own would avoid that, for more code than a failure that outlasts the retries is worth.

### Sprints and driver rankings left out

- **Context:** sprints are separate, shorter races with their own results. The 2023 to 2025 seasons had two or three wet races each, so a ranking of drivers who gain in the rain would mostly rank drivers who qualified badly.
- **Decision:** only Grand Prix races appear, and no individual driver is ranked.
- **Consequences:** the comparison describes groups of races, not drivers. Sprint weather isn't covered.

### Cancelled attempts count as failures

- **Context:** an attempt can end in a cancellation because a client disconnected, an enricher's time limit ran out, or a timeout fired. Telling these apart in the timing handler would mean passing the caller's token through every handler.
- **Decision:** a cancelled attempt is recorded as a failed request, with its duration, like a timeout.
- **Consequences:** no attempt that was sent goes uncounted, and a client disconnecting during a cold load adds failed attempts for that load's APIs. The breaker is unaffected, because cancellations never count toward it.
