# Race Aggregator

An ASP.NET Core (.NET 10) service that asks one question of every completed Formula 1 race: did the rain decide it?

## What it does and why

For one season at a time, the service merges data from four free, keyless public APIs into a single list of races. For each Grand Prix it shows:

- the winner and where they started, the car that started first, and who gained the most places
- how far the order moved between grid and finish, and how many cars retired
- safety cars and red flags
- the weather at the circuit during the race
- a `wet` or `dry` verdict, which source decided it, and what each source said
- the race's Wikipedia summary

The list can be filtered, sorted and paged, and it compares wet races with dry ones across the season.

The 2024 São Paulo Grand Prix shows why the question matters. Lando Norris started first and Max Verstappen started 17th. Rain fell through most of the race: the track-side sensor reported rain in 97 of the 127 readings taken during the race, and the weather model gives 4.68 mm at Interlagos over the same window. Verstappen won, and Norris finished sixth.

The sources:

- **Jolpica-F1**, the successor to the Ergast API: the races, the results with starting grids, and each circuit's coordinates. It is the primary source.
- **OpenF1**: the track-side rain sensor and race control (safety cars, red flags, the chequered flag) for races from 2023. It is also the fallback source of results when Jolpica is down.
- **Open-Meteo**: historical weather at the circuit during the race.
- **Wikipedia**: each race's article summary, and relevance search across a season's race articles.

**Status:** `GET /api/races` lists a season's races and results from Jolpica, with filtering, sorting, paging and caching. For seasons from 2023 it adds OpenF1's track data (the rain sensor, safety cars and red flags). For every season it adds Open-Meteo's weather over each race window (temperature, rain, wind and gusts). Each race gets a wet or dry verdict from the track sensor when OpenF1 has it and from the weather model otherwise, so seasons before 2023 get verdicts and the wet-versus-dry comparison too. Each race carries its Wikipedia summary, and the response carries the season's article. `q` keeps the races whose Wikipedia article matches a search term, and `sort=relevance` orders them by Wikipedia's search rank. When Jolpica is down, seasons from 2023 fall back to OpenF1's results. `GET /api/races/{season}/{round}` returns one race in full: the classification, the race-control events and the hourly weather. A background service logs a warning when an API gets slower than its own baseline. `GET /api/statistics` (admin only) shows request statistics per external API.

## How this meets the brief

| Requirement or evaluation criterion | Where | Tests | Try it |
|---|---|---|---|
| An aggregation service on ASP.NET Core; integration of multiple APIs | `src/`: Domain, Application, Infrastructure and Api projects | all of `tests/` | `GET /api/races?season=2024` |
| An architecture that makes adding APIs easy; code structure and maintainability | ports in `src/RaceAggregator.Application/Ports`, the enricher contract in `src/RaceAggregator.Application/Seasons`, one folder per provider in `src/RaceAggregator.Infrastructure` | `SeasonLoaderTests` | [the step-by-step checklist](docs/architecture.md#adding-an-api) |
| At least three APIs fetched simultaneously | `src/RaceAggregator.Application/Seasons/SeasonLoader.cs`, `src/RaceAggregator.Application/Races/GetRacesHandler.cs` | `SeasonLoaderTests`, `GetRacesHandlerTests` | `GET /api/races?season=2024&q=rain` on a cold cache |
| An endpoint returning the aggregated data | `src/RaceAggregator.Api/Endpoints/RacesEndpoints.cs` | `RacesEndpointTests`, `RaceDetailsEndpointTests`, `EndToEndTests` | `GET /api/races?season=2024`, `GET /api/races/2024/21` |
| Filtering and sorting by date, relevance and category | `src/RaceAggregator.Application/Races` | `RacesRequestParserTests`, `RaceListingTests`, `GetRacesHandlerTests` | `GET /api/races?season=2024&from=2024-10-01&sort=-winnerGrid`; `GET /api/races?season=2024&q=rain&sort=relevance` |
| Error handling, transient failures and fallback | `src/RaceAggregator.Application/Sources`, `src/RaceAggregator.Api/Errors`, `src/RaceAggregator.Infrastructure/Http`, `src/RaceAggregator.Infrastructure/OpenF1/OpenF1RaceResults.cs` | `FallbackRaceResultsTests`, `RacesEndpointTests`, `PipelineTests`, `OpenF1RaceResultsTests`, `EndToEndTests` | `GET /api/races?season=abc` gives `400`; provider calls go through retries with backoff, a circuit breaker per API and a shared rate limiter per API; with Jolpica unreachable, `GET /api/races?season=2024` comes from OpenF1 (see [Fallback to OpenF1](#fallback-to-openf1)) |
| Unit tests | `tests/` | | `dotnet test` |
| Documentation | this README, [docs/architecture.md](docs/architecture.md), [tests/README.md](tests/README.md), and the OpenAPI document | `OpenApiTests` | `/openapi/v1.json` and `/scalar/v1` in Development |
| Caching; performance optimisations | `src/RaceAggregator.Infrastructure/Caching` | `CachedAdaptersTests`, `EndToEndTests` | repeat `GET /api/races?season=2024` |
| Parallelism; asynchronous programming and scalability | `SeasonLoader` starts every source before awaiting any; `JolpicaRaceResults` fetches result pages concurrently | `SeasonLoaderTests`, `EndToEndTests` | |
| Request statistics per API in performance buckets, kept in memory and thread-safe | `src/RaceAggregator.Infrastructure/Statistics`, `src/RaceAggregator.Api/Endpoints/StatisticsEndpoints.cs` | `StatisticsStoreTests`, `PerformanceBucketsTests`, `StatisticsEndpointTests` | `GET /api/statistics` as `admin` |
| JWT bearer authentication | `src/RaceAggregator.Infrastructure/Auth`, `src/RaceAggregator.Api/Program.cs` | `AuthTests`, `TokenIssuerTests` | `POST /api/auth/token` |
| A background service that logs performance anomalies | `src/RaceAggregator.Application/Anomalies`, `src/RaceAggregator.Infrastructure/Anomalies` | `AnomalyRuleTests`, `AnomalyMonitorTests` | [The anomaly recipe](#the-anomaly-recipe) |

**Where "simultaneously" is met:** on a cold cache for a season from 2023, three APIs are called at once, before any of them has answered: Jolpica (results), OpenF1 (track), and Wikipedia (the season article, and the search when `q` is given). Open-Meteo and the Wikipedia page batches start as soon as the races arrive, while OpenF1 may still be running.

## Quick start

You need the .NET 10 SDK. Run these from the repository root.

1. Store a random key for signing tokens. This is done once per clone, and tokens then survive restarts.

   bash:

   ```bash
   dotnet user-secrets set Jwt:SigningKey "$(head -c 48 /dev/urandom | base64)" --project src/RaceAggregator.Api
   ```

   PowerShell:

   ```powershell
   $key = [byte[]]::new(48); [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($key); dotnet user-secrets set Jwt:SigningKey ([Convert]::ToBase64String($key)) --project src/RaceAggregator.Api
   ```

2. Start the service on http://localhost:5080:

   ```bash
   dotnet run --project src/RaceAggregator.Api
   ```

3. In a second terminal, get a token as the `demo` user.

   bash:

   ```bash
   TOKEN=$(curl -s -X POST http://localhost:5080/api/auth/token -H "Content-Type: application/json" -d '{"username":"demo","password":"demo-pass"}' | sed -E 's/.*"accessToken":"([^"]+)".*/\1/')
   ```

   PowerShell:

   ```powershell
   $TOKEN = (Invoke-RestMethod -Method Post -Uri http://localhost:5080/api/auth/token -ContentType application/json -Body '{"username":"demo","password":"demo-pass"}').accessToken
   ```

4. List the 2024 season:

   ```bash
   curl -H "Authorization: Bearer $TOKEN" "http://localhost:5080/api/races?season=2024"
   ```

   PowerShell:

   ```powershell
   Invoke-RestMethod -Uri "http://localhost:5080/api/races?season=2024" -Headers @{ Authorization = "Bearer $TOKEN" } | ConvertTo-Json -Depth 8
   ```

The first request for a season fetches it from Jolpica, together with the season's Wikipedia article and, for seasons from 2023, OpenF1's track data. When the races arrive, it fetches each race's weather from Open-Meteo and the race articles from Wikipedia. For 2024 that took 7 to 11 seconds in our runs, because OpenF1's rate limit spaces its calls about 2.3 seconds apart. A repeat comes from the cache in a few milliseconds.

## Guided tour

Five demos. The first four each use a season that hasn't been loaded yet, because a loaded season is served from the cache. The fifth repeats 2024 on purpose. [docs/tour.http](docs/tour.http) has the same requests, ready to run in Visual Studio, Rider or VS Code's REST Client. Set its `@token` variable first (see [Tokens](#tokens)).

The timings below are what one run showed here, on a home connection. Yours will differ by a few seconds, mostly because of OpenF1's rate limit and Jolpica's response time.

Start the service in Development, as in the quick start. Demos 2 and 3 use the fault-injection switch, which exists only in Development. It is the `Diagnostics:FaultInjection` section of `src/RaceAggregator.Api/appsettings.Development.json`:

```json
"FaultInjection": { "Enabled": false, "Api": "open-meteo", "Mode": "Latency", "DelayMs": 400 }
```

- `Api` is `jolpica`, `openf1`, `open-meteo` or `wikipedia`.
- `Mode` is `Latency` (every attempt waits `DelayMs` first) or `Outage` (every attempt gets a `503` without being sent).
- Edit the file while the service runs and save it. The change applies to the next request without a restart, which would clear the statistics and, unless Redis is configured, the cache. An invalid value, such as `"Mode": "lateny"`, logs a warning and switches injection off instead of breaking the calls. An unknown `Api` name is valid but matches no client, so nothing is injected and nothing is logged.
- Injected faults count in `/api/statistics`, and the retries and the circuit breaker react to them as they would to a real fault.

Set `Enabled` back to `false` when you are done. The file in the repository has it off.

### 1. Quick start: 2024

```bash
curl -H "Authorization: Bearer $TOKEN" "http://localhost:5080/api/races?season=2024"
```

- Cold, it took about 7 to 11 seconds. Every `sources` entry is `ok`, with `races` from `jolpica` (`origin: primary`).
- The season has 24 races. The wet-versus-dry comparison shows 3 wet races and 21 dry ones, and the wet three are Canada, Britain and São Paulo (`?conditions=wet`).
- The same request again took about 3 ms.

### 2. Jolpica outage: 2023 served by the fallback

1. Set `Enabled` to `true`, `Api` to `jolpica`, `Mode` to `Outage`, and save.
2. Request 2023: `curl -H "Authorization: Bearer $TOKEN" "http://localhost:5080/api/races?season=2023"`.

What it showed:

- It took about 16 to 17 seconds: OpenF1's rate limit spaces its nine calls about 2.3 seconds apart.
- `sources` lists `races` from `openf1` with `origin: fallback` and detail `provider error`. The season has 22 races: the cancelled Imola race is dropped.
- The `weather` section is `unavailable` with detail `no circuit coordinates`, so each race's `weather` is `null`, and its verdict rests on the track sensor (`basis: track-sensor`).
- `/api/statistics` shows Jolpica with 3 failed requests: one initial try and two retries. That is fewer than the five calls the breaker needs, so it is still closed.
- Asking again within 30 seconds adds two more failed attempts, and the fifth opens the breaker (the log shows `OnCircuitOpened`). The next attempt meets the open circuit and is not retried. That request still returned `200` from the fallback, in about 2 seconds (two retry backoffs), with detail `circuit open`.
- From then on, until 30 seconds have passed, a request falls back at once: the third request took about 3 ms, and Jolpica's count stayed at 5 requests, 5 failed.
- After turning the switch off, the breaker stays open for up to 30 seconds. Requesting 2023 about 35 seconds later came from Jolpica again (`origin: primary`).

`503` here would mean that both providers failed: the problem details name each failure. See [Fallback to OpenF1](#fallback-to-openf1) for what else changes.

### 3. OpenF1 outage: 2025 without track data

1. Set `Enabled` to `true`, `Api` to `openf1`, `Mode` to `Outage`, and save. If you did demo 2 just now, wait 30 seconds for Jolpica's breaker to close first.
2. Request 2025.

What it showed:

- It took about 8 seconds, with `races` from `jolpica` (`origin: primary`).
- The `track` section is `unavailable` with detail `provider error`, and each race's `track` is `null`.
- All 24 races have `basis: weather-model`: the verdicts come from Open-Meteo alone. In the comparison, `averageSafetyCarPeriods` is `null` and `racesWithTrackData` is 0.
- Statistics show failed OpenF1 requests.

### 4. 2008 with a Wikipedia search

```bash
curl -H "Authorization: Bearer $TOKEN" "http://localhost:5080/api/races?season=2008&q=rain&sort=relevance"
```

- It took about 4 seconds, and the repeat about 2 ms.
- The 2008 season has 18 races, and 12 of their articles match "rain". They come in Wikipedia's search order: Italy, Brazil, Belgium, Britain, Monaco, France, and so on.
- `track` is `not-covered` with detail `OpenF1 has no data before 2023`, so every verdict has `basis: weather-model`.
- The `search` section is `ok`. If Wikipedia's search fails, `q` gets `503` rather than an unfiltered list.

### 5. Cold against warm, and the statistics

Get an `admin` token, call `GET /api/statistics`, repeat the 2024 request from demo 1, and call it again. The counts do not change, because a cache hit sends nothing. Only that equality matters: the counts start at process start and include whatever the earlier demos did, failures from the outage demos included. After demo 1 alone, a fresh process shows:

```
jolpica 5 requests, open-meteo 24, openf1 5, wikipedia 3   (before and after the repeat)
```

with `failedRequests` 0 for all four. The 2024 load is also the baseline that the anomaly detector compares against; see [the anomaly recipe](#the-anomaly-recipe).

### Slowing an API down

With `Mode` set to `Latency`, every attempt for the chosen API waits `DelayMs` before it is sent, and the wait counts in the time the statistics record. Loading a fresh season (2021) with Open-Meteo at 400 ms makes each of that season's Open-Meteo calls about 400 ms slower than usual, so in `/api/statistics` they land in the `slow` bucket and raise Open-Meteo's average response time. The average covers every call since the service started, so how far it rises depends on how many normal calls came before. The anomaly recipe below turns that slowdown into a warning.

### The São Paulo 2024 detail

```bash
curl -H "Authorization: Bearer $TOKEN" "http://localhost:5080/api/races/2024/21"
```

Round 21 of 2024 is the rain-hit São Paulo race that Verstappen won from 17th on the grid. This request was answered in about 7 seconds on a cold cache, with 2024 not loaded before.

- `classification[0]` is VER with `grid` 17 and `placesGained` 16. Disqualified and retired drivers come after the finishers, in the provider's order, with `position` `null`.
- `raceControl` holds a virtual safety car, two safety cars and a `red-flag`, each with its lap and OpenF1's message.
- `track` adds `rainReadings` 97 of `readings` 127, and the times of the first and last rainy reading.
- `weather.hourly` holds the readings from one hour before the start to one hour after the end.
- All four `sources` entries are `ok`.

### The anomaly recipe

Caching keeps call volumes low, so an API almost never slows down during a review. The fault-injection switch makes it happen on demand.

1. Start from a fresh process, so that no slowed calls are in the baseline. For a quicker demo, start it with `AnomalyDetection__WindowMinutes=1`. Then load a 24-race season, such as 2024 in the quick start. Its 24 Open-Meteo calls form the baseline. An 18-race season cannot reach the minimum of 20 baseline requests.
2. Wait at least 6 minutes, so the baseline is older than the 5-minute window, or 2 minutes with `WindowMinutes=1`.
3. In `src/RaceAggregator.Api/appsettings.Development.json`, set `Diagnostics:FaultInjection:Enabled` to `true`, `Api` to `open-meteo`, `Mode` to `Latency` and `DelayMs` to 400, and save it while the app runs. Earlier demos may have left other values there.
4. Load a season that has not been loaded yet, such as 2022. The warning appears in the log within a minute.

With `WindowMinutes=1`, this run logged the warning within a minute of the 2022 load:

```
warn: RaceAggregator.Infrastructure.Anomalies.AnomalyMonitor[1938803594]
      Latency anomaly for open-meteo: recent average 577.1951826086956 ms over 23 requests vs baseline 192.33803076923098 ms over 26 requests (ratio 3.0009415210308563)
```

Set `Enabled` back to `false` afterwards.

## Architecture

Four projects, each depending only on the ones to its left:

```
Domain  <-  Application  <-  Infrastructure  <-  Api
```

| Layer | Holds | Depends on |
|---|---|---|
| Domain | races, race windows, weather and track summaries, the conditions rule and the wet-versus-dry comparison: pure logic, no I/O | nothing |
| Application | the source ports (`IRaceResultsSource` and the others), the season loader, the enrichers, the fallback, the list handler and its request parser | Domain |
| Infrastructure | one folder per provider (HTTP clients, mappers), the resilience pipeline, caching, request statistics, auth | Application, Domain |
| Api | endpoints, contracts, error mapping, OpenAPI, composition | all |

The flow of `GET /api/races?season=2024`:

1. The endpoint binds the parameters and passes them to `GetRacesHandler`, which validates them with `RacesRequestParser`. A bad value gets `400`.
2. The handler asks `SeasonLoader` for the season, which starts Jolpica's results (with the OpenF1 fallback) and OpenF1's track data together. Alongside them, the handler starts Wikipedia's season article and, when `q` is given, the search.
3. When the races arrive, the weather and article enrichers start, each under its own time limit. A failed enricher leaves its section `unavailable` and does not fail the response.
4. `RaceAssembler` builds one record per race, computing the race window, the track and weather summaries and the verdict.
5. The handler filters, sorts and pages the records, and adds the wet-versus-dry comparison.
6. Each call to a provider passes through its own cache, then its HTTP pipeline: total timeout, retry, circuit breaker, rate limiter, attempt timeout, then the timing handler that feeds the statistics.

A fuller walkthrough, with the checklist for adding a source and the decision records, is in [docs/architecture.md](docs/architecture.md).

## Prerequisites

- The .NET 10 SDK.
- Docker, only for the optional Redis cache.

No API keys or sign-ups are needed: every data source is free and keyless.

## Running it

```bash
dotnet run --project src/RaceAggregator.Api
```

This uses the `http` launch profile, so the service listens on http://localhost:5080 and needs no development certificate. The profile sets the `Development` environment, which is the only one where:

- the demo users exist
- the OpenAPI document (`/openapi/v1.json`) and the Scalar UI (`/scalar/v1`) are served

The signing key comes from user-secrets, as in the quick start, or from the `Jwt__SigningKey` environment variable. It must be at least 32 bytes: a shorter key stops the service from starting, in every environment. If none is set, Development generates a random key on the first request and logs a warning; tokens then stop working whenever the service restarts. In any other environment, a missing key stops the service from starting.

### Running with Redis

Redis is an optional second cache level behind the in-process one, so cached seasons survive a restart. Without it, nothing else changes.

```bash
docker compose up -d
ConnectionStrings__Redis=localhost:6379 dotnet run --project src/RaceAggregator.Api
```

On PowerShell, set `$env:ConnectionStrings__Redis = "localhost:6379"` first. The setting can also go in user-secrets as `ConnectionStrings:Redis`. Stop the container with `docker compose down`.

If Redis is configured but stopped, the service keeps working from the in-process cache and the providers. The Redis client fails immediately instead of queueing commands, with 1 second timeouts, so a cache miss costs no extra wait: a cold season took about 7.4 s with Redis stopped, against 7.9 s with it running. Each failed read and write is logged at Error level by HybridCache (`Cache backend read failure.` and `Cache backend write failure.`). Those lines are expected while Redis is down.

## Tokens

Every endpoint needs `Authorization: Bearer <token>`, except the token endpoint itself, the OpenAPI document and Scalar.

In Development, two demo users exist. They are for local use only; a real deployment would use an identity provider instead.

| Username | Password | Role |
|---|---|---|
| `demo` | `demo-pass` | `user` |
| `admin` | `admin-pass` | `admin` |

`POST /api/auth/token` with `{"username": "demo", "password": "demo-pass"}` returns:

```json
{ "accessToken": "…", "tokenType": "Bearer", "expiresAt": "2026-11-28T10:00:00Z" }
```

- A token is valid for 60 minutes.
- Wrong credentials get `401`, with the same message for an unknown user and a wrong password.
- The endpoint accepts 10 requests per minute from one client IP; more get `429`.
- `/api/statistics` needs the `admin` role; `demo` gets `403` there.

## Request statistics

`GET /api/statistics` (admin role) reports, for each external API, the number of requests, the number that failed, the average response time, and the same split into three buckets: fast (under 100 ms), average (100 to 200 ms, both ends included) and slow (over 200 ms). The thresholds are `RequestStatistics:FastBelowMs` and `RequestStatistics:SlowAboveMs`. Counts start at process start, and every registered API is listed, with `null` averages until it has been called.

What counts as a request:

- Every outbound HTTP attempt counts, retries included. A non-success response counts as failed.
- OpenF1's `404` with "No results found." counts as a success: it is an empty answer, not an error.
- An attempt that was cancelled counts as failed, with its duration, like a timeout. Telling a client that disconnected from a time limit running out would mean passing the caller's token through every handler, which this traffic does not justify.
- A cache hit is not a request, because nothing is sent.

How it is kept thread-safe:

- The store is a singleton. A `ConcurrentDictionary` holds one entry per API, and each entry has its own `System.Threading.Lock`.
- Under that lock an entry holds the lifetime totals (overall and per bucket) and a ring of per-minute slots stamped with the minute. A write resets a slot whose stamp is old. A read ignores slots outside the anomaly window, so a quiet API does not show stale minutes.
- A snapshot is copied under the same lock, so the bucket counts always add up to the total.
- A short lock was chosen over `Interlocked`. One update changes several fields that must agree with each other: count, sum, bucket and slot rotation. With separate atomic operations a reader could see the count of one request and the sum of another. A short lock is easy to prove correct, and its cost is negligible next to network latency. APIs do not contend with each other.

## Fallback to OpenF1

When Jolpica fails and the season isn't cached, seasons from 2023 (`Sources:OpenF1:FirstSeason`) are served from OpenF1 instead. Jolpica counts as failed on an error, a timeout, rate limiting, an open circuit or an empty season. Earlier seasons get `503`, because OpenF1 has no data before 2023.

To see it, start the service with Jolpica pointed at a closed port, then request a season from 2023 on:

```bash
dotnet run --project src/RaceAggregator.Api -- --Sources:Jolpica:BaseUrl=http://127.0.0.1:9/
```

A cold load takes about 15 to 20 seconds, because OpenF1's rate limit spaces its nine calls about 2.3 seconds apart. The races are OpenF1's race sessions in start order. Called-off races are dropped before numbering (OpenF1 still lists the cancelled 2023 Imola race), so the rounds match Jolpica's. The race time is the winner's time, and the grid is the starting grid of the meeting's Qualifying session.

What changes on fallback:

- **Names** follow OpenF1's spelling. Drivers come from first and last name, and teams read like "Red Bull Racing" rather than "Red Bull". The three-letter codes are the same.
- **No coordinates.** OpenF1 has none, so `weather` is `unavailable` with detail `no circuit coordinates`, and the verdicts come from the track sensor alone (`basis: track-sensor`). The circuit name is OpenF1's short name, such as "Interlagos".
- **Article titles** are "{season} {meeting name}", such as "2024 São Paulo Grand Prix". They resolve through Wikipedia's redirects like Jolpica's titles.
- **Grids** come from OpenF1's starting grid, which sometimes leaves out a pit-lane starter (the grid is then `null`) and sometimes lists one 20th. 33 of the 1,398 grid slots in 2023–2025 differ from Jolpica.
- **Outcomes** come from OpenF1's flags. A missing position without a flag counts as a disqualification, as at Austin 2023.

What you see in `sources`: the `races` entry names OpenF1 and the fallback, with Jolpica's failure class as its detail.

```json
{ "section": "races", "provider": "openf1", "origin": "fallback", "status": "ok", "detail": "provider error" }
```

- The detail is `provider error`, `timeout` or `rate limited`, or `circuit open` once Jolpica's breaker has opened. For the 30 seconds it stays open, requests fall back at once.
- The fallback's copy is cached under its own key, and every request tries Jolpica first. Once Jolpica recovers, the response comes from it again (`origin: primary`).
- When OpenF1 fails too, the response is `503`, and its ProblemDetails name both failures, such as "Jolpica: provider error; OpenF1 (fallback): live session lockout". If either was rate limited, `Retry-After` carries the provider's value, our rate limiter's hint, or else 60 seconds.

## Endpoint reference

Every endpoint except `POST /api/auth/token`, the OpenAPI document and Scalar needs `Authorization: Bearer <token>`. Errors are RFC 9457 problem details (`application/problem+json`) with a `traceId`. They never carry a stack trace. The OpenAPI document is at `/openapi/v1.json` and Scalar at `/scalar/v1`, both in Development only.

### `POST /api/auth/token`

Body `{"username": "...", "password": "..."}`. Returns `200` with `accessToken`, `tokenType` and `expiresAt`, `401` for wrong credentials and `429` after 10 requests a minute from one IP. See [Tokens](#tokens).

### `GET /api/races`

Lists one completed season's Grand Prix races. Sprints are not included.

| Parameter | Meaning |
|---|---|
| `season` | Required. A completed season, from 2007 (`Seasons:Min`) to last year. |
| `conditions` | `wet` or `dry`. Races without a verdict match neither. |
| `winner` | The winner's three-letter driver code, such as `VER`. |
| `from`, `to` | Earliest and latest race start date in UTC, `yyyy-MM-dd`, both inclusive. A range outside the season gives an empty list, not an error. |
| `q` | Keeps the races whose Wikipedia article matches the term. Letters, digits, spaces, apostrophes and hyphens between letters, up to 100 characters. It is lower-cased, so `AND` and `OR` are not operators. |
| `sort` | A key below, with a leading `-` for descending. The default is `date`. |
| `page`, `pageSize` | Page from 1 (default 1) and 1 to 50 races per page (default 25). |

Values are trimmed, and `conditions`, `winner` and `sort` ignore case: `conditions=Wet` and `winner= ver ` work.

Sort keys:

| Key | Orders by |
|---|---|
| `date` | the race start |
| `relevance` | Wikipedia's search rank. Needs `q`. |
| `rainfall` | the weather model's precipitation (mm) during the race |
| `rainShare` | the share of the track sensor's readings that reported rain |
| `placesMoved` | the average number of places finishers moved between grid and finish |
| `retirements` | the number of cars that did not finish |
| `winnerGrid` | the winner's grid position |
| `safetyCarPeriods` | safety cars plus virtual safety cars |

Races with no value for the key come last, in either direction.

The response:

| Field | Meaning |
|---|---|
| `season` | the requested season |
| `sources` | one entry per section (`races`, `track`, `weather`, `articles`, and `search` when `q` is given): `provider`, `origin` (`primary` or `fallback`, for `races`), `status` (`ok`, `partial`, `unavailable` or `not-covered`) and a `detail` |
| `wetVsDry` | the comparison of wet and dry races, over every race that matches the filters except `conditions` |
| `page`, `pageSize`, `totalItems`, `totalPages` | paging |
| `items` | the races, below |
| `seasonArticle` | the season's Wikipedia article (`title`, `summary`, `url`), or `null` |

Each item:

| Field | Meaning |
|---|---|
| `round`, `name`, `circuit` | the round, the Grand Prix and its circuit (`name`, `locality`, `country`) |
| `start`, `scheduledStart` | the real start when OpenF1's chequered flag gives it, and the provider's scheduled start (UTC) |
| `winner` | `code`, `name`, `team` and the winner's `grid` position after penalties |
| `firstOnGrid` | the car that started first after grid penalties |
| `biggestGain` | who gained the most places (`grid`, `position`, `placesGained`) |
| `averagePlacesMoved`, `retirements` | how far the order moved, and how many cars retired |
| `track` | `rainShare`, `safetyCars`, `virtualSafetyCars`, `redFlags`; `null` before 2023 or when OpenF1 has nothing |
| `weather` | `temperatureC`, `precipitationMm`, `maxWindKmh`, `maxGustKmh` over the race window; `null` without coordinates or data |
| `conditions` | `value` (`wet` or `dry`), `basis` (`track-sensor` or `weather-model`), and both verdicts, `trackSensor` and `weatherModel`; `null` when neither exists |
| `article` | the race's Wikipedia `title`, `summary`, `url` and `thumbnailUrl`; `null` when missing |

A missing or uncomputable value is `null`, never left out. Times are UTC. Averages and shares have two decimals.

Statuses:

| Status | When |
|---|---|
| `200` | The list, including an empty one. A section that failed shows in `sources` and leaves the race data intact. |
| `400` | A bad parameter. The problem details carry an `errors` object that names each one. |
| `401` | A missing, expired or invalid token. |
| `503` | No race results from any source, or `q` was given and Wikipedia's search failed. `Retry-After` is set when a provider was rate limited. |

### `GET /api/statistics`

Needs the `admin` role (`403` for `demo`). Returns `since`, the time the counts started, and `apis`: for each external API its `name`, `totalRequests`, `failedRequests`, `averageResponseTimeMs`, and `buckets` (`fast`, `average`, `slow`, each with a `range`, `requests` and `averageResponseTimeMs`). See [Request statistics](#request-statistics).

### `GET /api/races/{season}/{round}`

One race in full. `season` follows the list's rule: a completed season, from `Seasons:Min` (2007) to last year. `round` is the race's round number, 1 to 30, the same value as `items[].round`. Both bind as typed values, so a malformed one such as `abc` is a `400`, not a `404`.

The response has every field of a list item, in the same order, with `track` and `weather` extended in place, then:

| Field | Meaning |
|---|---|
| `classification` | one entry per driver in finishing order, unclassified drivers last (in the provider's order): `position` (`null` when not classified or disqualified), `positionText` (Jolpica's text, such as `1`, `R`, `D` or `W`; on the OpenF1 fallback the position, or `R`, `D` or `W`), `driver` (`code`, `name`), `team`, `grid`, `pitLaneStart` (a car with grid 0 that started), `placesGained` (`null` for a driver who did not finish or whose grid is unknown), `outcome` (`finished`, `retired`, `disqualified` or `did-not-start`), `status` (the provider's text, `null` on fallback) and `laps` |
| `raceControl` | the safety cars, virtual safety cars and red flags inside the race window: `time`, `lap`, `kind` (`safety-car`, `virtual-safety-car` or `red-flag`) and OpenF1's `message`. Empty without track data. |
| `track` | the list's fields plus `rainReadings`, `readings`, `firstRainAt` and `lastRainAt` |
| `weather` | the list's fields plus `hourly`: `time`, `temperatureC`, `precipitationMm`, `windKmh`, `gustKmh` and `weatherCode`, from one hour before the start to one hour after the end |
| `sources` | the status of `races`, `track`, `weather` and `articles`, as in the list |

The detail loads the season through the same cache as the list, so it makes one weather call for the race and reuses the season's article batch.

| Status | When |
|---|---|
| `200` | The race. A section that failed shows in `sources` and leaves the race data intact. |
| `400` | `season` or `round` out of range, or not a number. |
| `401` | A missing, expired or invalid token. |
| `404` | The season has no such round: "Season 2024 has no round 30." |
| `503` | No race results from any source. `Retry-After` is set when a provider was rate limited. |

## Configuration reference

The defaults are in `src/RaceAggregator.Api/appsettings.json`, and Development adds `src/RaceAggregator.Api/appsettings.Development.json`. Any key can be overridden with an environment variable, writing `__` for `:` (`Sources__OpenF1__FirstSeason=2024`), with a command-line argument (`--Sources:Jolpica:BaseUrl=http://127.0.0.1:9/`), or with user-secrets. Every section is validated at startup, so a value out of range stops the service with a message that names the setting.

### General

| Key | Default | Why |
|---|---|---|
| `Seasons:Min` | `2007` | The earliest season served. Jolpica has no start times before 2005, and its 2005 and 2006 times are local times stamped as UTC, which would put the race window in the wrong place. 2005 to 2100. |
| `Sources:UserAgent` | `RaceAggregator/1.0 (+https://github.com/mpatsoskon/ag_ac_api)` | Sent to every provider. Wikimedia asks for a contact in the User-Agent and allows about 10 requests a minute without one. Startup fails while it still contains `OWNER`. |
| `Sources:Retry:BaseDelayMs` | `1000` | The base delay of the exponential backoff between retries, which adds jitter. |
| `Sources:Retry:MaxRetryAfterSeconds` | `5` | A `429` that asks to wait longer is not retried, and its `Retry-After` is passed on in the `503`. Jolpica has asked for 29 seconds, too long to hold a request. |
| `Sources:CircuitBreaker:FailureRatio` | `0.5` | Each API has its own breaker with these settings. It opens when at least this share of the attempts failed... |
| `Sources:CircuitBreaker:MinimumThroughput` | `5` | ...over at least this many attempts. The library's default needs 100 attempts in 30 seconds, which this service never makes, so the breaker would never open. |
| `Sources:CircuitBreaker:SamplingDurationSeconds` | `30` | The window those attempts are counted in. It must be at least twice each API's attempt timeout. |
| `Sources:CircuitBreaker:BreakDurationSeconds` | `30` | How long an open breaker fails calls at once. While Jolpica's is open, requests fall back without waiting. |

### Per API

Each API has the same settings under `Sources:Jolpica`, `Sources:OpenF1`, `Sources:OpenMeteo` and `Sources:Wikipedia`, plus one of its own.

| Key | Jolpica | OpenF1 | Open-Meteo | Wikipedia | Why |
|---|---|---|---|---|---|
| `BaseUrl` | `https://api.jolpi.ca/ergast/f1/` | `https://api.openf1.org/v1/` | `https://archive-api.open-meteo.com/` | `https://en.wikipedia.org/` | Pointing one at a closed port simulates an outage; see [Fallback to OpenF1](#fallback-to-openf1). |
| `AttemptTimeoutSeconds` | `8` | `10` | `5` | `5` | The limit for one attempt; an attempt that runs out is retried. OpenF1's season of weather readings is about 2.7 MB. |
| `TotalTimeoutSeconds` | `30` | `30` | `20` | `20` | The limit for the whole call: every attempt, backoff and rate-limiter wait. At least the attempt timeout. |
| `MaxRetries` | `2` | `2` | `2` | `2` | Retries after the first attempt, for network errors, attempt timeouts, `408`, `5xx` and a short `429`. 1 to 10. |
| `RateLimit:TokenLimit` | `3` | `2` | `10` | `3` | The size of the API's token bucket, shared by every caller. Each attempt, retries included, takes a token. |
| `RateLimit:TokensPerPeriod` | `1` | `1` | `5` | `1` | The tokens added each period. |
| `RateLimit:PeriodSeconds` | `2` | `2.3` | `1` | `1` | The refill period. |
| `RateLimit:QueueLimit` | `20` | `10` | `50` | `10` | The calls that may wait for a token. One more is rejected as `rate limited`. |
| `PageSize` | `100` | | | | Result rows per page. Jolpica rejects more than 100, and 2024 has 479 rows. |
| `FirstSeason` | | `2023` | | | OpenF1 has data from 2023. Earlier seasons get no track call (`not-covered`) and no fallback. There is no built-in default, so a missing value stops the service. |
| `MaxConcurrency` | | | `8` | | Weather calls in flight at once for one season. |
| `MaxInFlight` | | | | `3` | Wikimedia allows at most 3 requests at a time. |

The bucket refills on a fixed timer whether or not tokens are spent, so the most calls in any window is a full bucket plus every refill inside it. The defaults keep each API at or under its provider's per-second and per-minute limits even then:

| API | Worst case per second / per minute | Provider's limit |
|---|---|---|
| Jolpica | 4 / 33 | 4 per second (burst) and 500 per hour, documented |
| OpenF1 | 3 / 29 | 3 per second and 30 per minute |
| Open-Meteo | 15 / 310 | 600 per minute, 5,000 per hour and 10,000 per day |
| Wikipedia | 4 / 63 | 200 per minute with a contact in the User-Agent, at most 3 at a time |

Hourly and daily allowances are left to the cache, since each season costs each API a few calls, once. Jolpica's short-window limit appears tighter than documented, though: on 2026-11-29, six seasons requested one after another drew `429` from Jolpica after about 20 calls in 40 seconds, within both of its documented limits. Jolpica asked to wait longer than 5 seconds, so the calls were not retried, and the two seasons before 2023 came back as `503` with "Jolpica: rate limited". Both loaded normally a few minutes later.

### Enrichment, cache and conditions

| Key | Default | Why |
|---|---|---|
| `Enrichment:TrackTimeLimitSeconds` | `30` | How long the list waits for OpenF1's track data once the races are in. Its rate limit spaces the five calls about 2.3 seconds apart. A section that runs out shows `timeout`. |
| `Enrichment:WeatherTimeLimitSeconds` | `30` | The same for Open-Meteo's one call per race. Races whose weather arrived in time keep it, and the section is `partial`. |
| `Enrichment:ArticlesTimeLimitSeconds` | `20` | The same for Wikipedia's two page batches. |
| `Cache:DefaultTtlDays` | `30` | How long results, track data and weather stay cached. A completed season doesn't change. |
| `Cache:WikipediaTtlDays` | `7` | How long articles and searches stay cached. Articles can be edited. |
| `Conditions:TrackWetMinShare` | `0.08` | The sensor calls a race `wet` when at least this share of its readings in the window reported rain. On the 70 races of 2023 to 2025 the shares split cleanly: 8 races at 0.11 or more, the rest at 0.06 or less. |
| `Conditions:ModelWetMinMm` | `0.15` | The model calls a race `wet` at this much precipitation over the window. On 2023 to 2025 it then agrees with the sensor on 66 of the 70 races; the four others are listed under [Known limitations](#known-limitations). |
| `Conditions:MinWindowMinutes` | `60` | The shortest race window. Spa 2021 was 3 minutes 27 seconds behind the safety car; over 60 minutes the model sees 0.4 mm and calls it `wet`. |
| `Conditions:DefaultRaceMinutes` | `120` | The window's length when the winner's race time is unknown. |
| `Conditions:SmallSampleBelow` | `5` | A wet or dry group with fewer races is flagged `smallSample`. The 2023 to 2025 seasons had two or three wet races each. |

### Statistics and anomaly detection

| Key | Default | Why |
|---|---|---|
| `RequestStatistics:FastBelowMs` | `100` | Faster attempts are `fast`. The buckets follow the brief's indicative values. |
| `RequestStatistics:SlowAboveMs` | `200` | Slower attempts are `slow`, and the rest `average`. At least `FastBelowMs`. |
| `AnomalyDetection:IntervalSeconds` | `60` | How often the monitor checks each API. |
| `AnomalyDetection:WindowMinutes` | `5` | The recent window: the current minute plus this many whole minutes before it. It also sets how many minutes the statistics keep per API. `1` makes the anomaly recipe quicker. |
| `AnomalyDetection:Threshold` | `1.5` | A warning when the recent average is above the baseline average times this. Must be above 1. |
| `AnomalyDetection:MinRecentRequests` | `5` | The fewest recent requests worth judging. |
| `AnomalyDetection:MinBaselineRequests` | `20` | The fewest baseline requests worth judging. A 24-race season's weather calls reach it; an 18-race season's don't. |

### Authentication and Redis

| Key | Default | Why |
|---|---|---|
| `Jwt:Issuer` | `race-aggregator` | Written into every token and checked on every request. |
| `Jwt:Audience` | `race-aggregator` | The same, for the audience. |
| `Jwt:LifetimeMinutes` | `60` | How long a token stays valid. |
| `Jwt:SigningKey` | empty | The HS256 key, at least 32 bytes. It stays out of the repository: set it with user-secrets or `Jwt__SigningKey`. When it is empty, Development generates a random key on the first request, so tokens stop working on a restart; any other environment refuses to start. A key shorter than 32 bytes stops the service from starting in every environment, Development included. |
| `TokenEndpoint:PermitsPerMinute` | `10` | Token requests per minute from one client IP. Checking a password is deliberately slow, and the endpoint is anonymous. |
| `ConnectionStrings:Redis` | empty | Empty keeps the cache in process. A connection string, such as `localhost:6379`, adds Redis as a second level; see [Running with Redis](#running-with-redis). |

### Development only

These are in `appsettings.Development.json`.

| Key | Default | Why |
|---|---|---|
| `Auth:Users` | `demo` (role `user`) and `admin` (role `admin`) | The demo users, stored as PBKDF2 hashes. Their passwords are under [Tokens](#tokens). Other environments have no users. |
| `Diagnostics:FaultInjection:Enabled` | `false` | Turns the fault-injection switch on; see the [Guided tour](#guided-tour). |
| `Diagnostics:FaultInjection:Api` | `open-meteo` | The API to slow down or fail: `jolpica`, `openf1`, `open-meteo` or `wikipedia`. |
| `Diagnostics:FaultInjection:Mode` | `Latency` | `Latency` delays every attempt by `DelayMs`; `Outage` answers every attempt with `503` without sending it. |
| `Diagnostics:FaultInjection:DelayMs` | `400` | Open-Meteo usually answers in about 190 ms, so 400 ms more is enough for the anomaly warning. |

## Behaviour

### Caching

- Provider calls are cached with HybridCache: an in-process cache, and Redis behind it when configured. Entries live 30 days (`Cache:DefaultTtlDays`), and Wikipedia's 7 days (`Cache:WikipediaTtlDays`). A season is complete, so its results do not change.
- What is cached: a season's results per provider, OpenF1's track data per season, Open-Meteo's weather per circuit and date range, and Wikipedia's articles, season article and searches. Keys are built with the invariant culture.
- A failed call stores nothing, so the next request tries again.
- A cache hit sends no request, so it does not show in `/api/statistics`.
- Without Redis the cache lives in the process: a restart clears it, and two instances each have their own. With Redis, cached seasons survive restarts and are shared between instances.

### Resilience and fallback

Every outbound call goes through, from outer to inner:

1. a total timeout
2. retries with exponential backoff and jitter, for network errors, timeouts, `408`, `5xx` and a short `429`. A `Retry-After` beyond `Sources:Retry:MaxRetryAfterSeconds` (5) is not waited for.
3. a circuit breaker per API, which opens when half of at least five calls in 30 seconds failed, and stays open for 30 seconds
4. the API's rate limiter, shared by all callers
5. a timeout for each attempt
6. the timing handler for the statistics
7. in Development only, the fault-injection handler
8. for OpenF1 only, the classifier, which turns the live-session `401` into `live session lockout` and "No results found." into an empty list
9. the HTTP client

The rate limiter sits inside the retry, so each attempt takes a token. Queued calls wait for their turn rather than fail, and a full queue gives `rate limited`. Neither a limiter rejection, an open circuit nor a cancellation counts toward the breaker.

For results, Jolpica is tried first, and a failed season from 2023 on falls back to OpenF1: see [Fallback to OpenF1](#fallback-to-openf1) for the recipe and what changes. Every other source degrades on its own: a failed section is marked in `sources`, and the races still come back. A race whose weather failed keeps its track verdict, and one whose track data failed keeps the weather model's.

To reproduce each case, use the fault-injection switch from the [Guided tour](#guided-tour): demo 2 for Jolpica and demo 3 for OpenF1. After turning the switch off, the breaker stays open for up to 30 seconds. With Redis configured, a season loaded in an earlier run stays cached across restarts, so the fallback only shows for a season that is not cached.

### OpenF1's live-session lockout

OpenF1 answers `401` to everyone while a Formula 1 session is live, and the lockout can last hours. That is not an authentication problem, so the service reads the body: the lockout is classified as `live session lockout`. It is not retried, and it counts toward the breaker. It affects:

- the track section, which becomes `unavailable` with that detail. The races still come back, with verdicts from the weather model.
- the fallback, which cannot serve then. If Jolpica is also down, the response is `503`.

The Qatar Grand Prix race on 2026-11-29 and the Abu Dhabi weekend of 2026-12-04 to 06 fall in this period. Retry after the session ends.

### Request statistics

Described in [Request statistics](#request-statistics) above: what counts as a request, why cancelled attempts count as failed, and why each API's counters sit behind a short lock.

### Anomaly detection

A background service ticks every `AnomalyDetection:IntervalSeconds` (60). For each API it compares two windows from the statistics store:

- **recent:** the current minute plus the previous `WindowMinutes` (5) whole minutes, so 5 to 6 minutes of data.
- **baseline:** every older request, which is the lifetime totals minus the recent window.

It logs one warning per anomalous API per tick when the recent average is above the baseline average times `Threshold` (1.5), with at least `MinRecentRequests` (5) in the recent window and `MinBaselineRequests` (20) in the baseline.

The baseline leaves the recent window out so that a spike cannot dilute its own baseline. The rule is a pure function in the Application project. The hosted service only ticks, takes a snapshot, evaluates and logs, and an error in one tick is logged without stopping the service. The recipe is in the [Guided tour](#the-anomaly-recipe).

### The race window and the chequered flag

One window per race drives the track's rain share, the safety car counts and the weather.

- **Start:** when OpenF1 has the race's chequered-flag message and the race time is known, the flag's time minus the race time. That is the real start. Otherwise it is the provider's scheduled start. That covers races before 2023, an OpenF1 outage or lockout, and a missing message.
- **Length:** the race time, but at least 60 minutes (`Conditions:MinWindowMinutes`), or 120 (`Conditions:DefaultRaceMinutes`) when there is no race time.
- `start` in the response is the window's start, and `scheduledStart` is the provider's.

Scheduled times are wrong for a race that is rescheduled or delayed. São Paulo 2024 started at 15:49:58 UTC after an aborted start. The scheduled start was 17:00 in Jolpica's data. Belgium 2025 started at 14:19:59 UTC, 80 minutes after its scheduled 13:00.

### The conditions rule

- The **track verdict** is `wet` when the share of the sensor's readings during the window that reported rain is at least `Conditions:TrackWetMinShare` (0.08).
- The **model verdict** is `wet` when the weather model's precipitation over the window is at least `Conditions:ModelWetMinMm` (0.15 mm).
- `value` is the track verdict when there is one (`basis: track-sensor`), otherwise the model's (`basis: weather-model`), otherwise `null`. Both verdicts are always in the response, so a disagreement is visible.
- Before 2023 only the model judges. It is coarse, and coarser before 2017, so treat those verdicts as indications.

The two thresholds were fitted on the same 70 races of 2023 to 2025 that the service reports on. They are in-sample fits, not validations, and every race can be checked through the API. The sensor measures falling rain, not a wet track. Rain that stops before the start, but leaves the track wet, does not count. Belgium 2025 shows it: the sensor reported rain until 14:11 UTC, the race window starts at 14:19:59, so the sensor says `dry` (`rainShare` 0) while the model, with 1.65 mm over the window, says `wet`.

### The comparison

`wetVsDry` compares the wet and dry races of the matching races, before paging. Each group has:

- the number of races, and whether that is a `smallSample` (fewer than 5, `Conditions:SmallSampleBelow`)
- `averagePlacesMoved` and `averageRetirements`
- `firstOnGridWinRate`, the share of races won by the car that started first
- `averageWinnerGrid`
- `averageSafetyCarPeriods`, over the races with track data

The comparison is descriptive, not causal. The 2023 to 2025 seasons had two or three wet races each, so any difference may be chance. Here are the three seasons side by side, from `GET /api/races?season=...`:

| | 2023 wet | 2023 dry | 2024 wet | 2024 dry | 2025 wet | 2025 dry |
|---|---|---|---|---|---|---|
| races | 3 | 19 | 3 | 21 | 2 | 22 |
| `averagePlacesMoved` | 2.69 | 3.35 | 3.17 | 2.41 | 4.62 | 2.71 |
| `averageRetirements` | 2.33 | 2.79 | 2.67 | 1.95 | 5 | 1.86 |
| `firstOnGridWinRate` | 0.67 | 0.63 | 0 | 0.52 | 0.5 | 0.68 |
| `averageWinnerGrid` | 2.67 | 2.05 | 7 | 1.9 | 2 | 1.5 |
| `averageSafetyCarPeriods` | 0.67 | 1.26 | 1.67 | 0.81 | 3.5 | 1.05 |

Every wet group is flagged `smallSample`. The 2023 wet races had fewer places moved and fewer safety cars than its dry ones, the opposite of 2024 and 2025. That is the reason to read these as description.

## Harder than it looks

- **Weighting rain by overlap.** Open-Meteo's hourly precipitation is the total for the hour before its timestamp, so a 60-minute window from 13:30 gets half of the 14:00 total and half of the 15:00 one. Each total is weighted by the share of its hour inside the window, so every window counts exactly its own length of rain, whatever the start minute. A maximum can't be weighted, so gusts take every hour that overlaps. [WeatherCalculatorTests](tests/RaceAggregator.Domain.UnitTests/Weather/WeatherCalculatorTests.cs)
- **The chequered-flag window.** A scheduled start is wrong for a delayed or restarted race, so for races with OpenF1 data the window starts at the chequered flag minus the winner's race time: São Paulo 2024 starts at 15:49:58, not at Jolpica's 17:00. A 60-minute floor keeps Spa 2021, 3 minutes 27 seconds behind the safety car, from reading `dry`. [RaceWindowsTests](tests/RaceAggregator.Domain.UnitTests/Windows/RaceWindowsTests.cs)
- **Jolpica's Las Vegas date.** Jolpica pairs the 2024 Las Vegas race's local date with its UTC time, which puts the start a day early. The race is matched to the closest OpenF1 race session within 48 hours, and its weather call covers the day before and the day after the scheduled date, so both still find the race. [TrackEnricherTests](tests/RaceAggregator.Application.UnitTests/Seasons/TrackEnricherTests.cs), [WeatherEnricherTests](tests/RaceAggregator.Application.UnitTests/Seasons/WeatherEnricherTests.cs)
- **OpenF1's key ranges.** OpenF1's session keys aren't in date order: 2025's race keys rise from 9693 (Melbourne) to 10033 (Miami), then fall to 9839 (Abu Dhabi). The ranged calls for weather and race control therefore span the lowest to the highest key of the season's sessions, and rows from other sessions are dropped by key. [OpenF1TrackDataTests](tests/RaceAggregator.Infrastructure.UnitTests/OpenF1/OpenF1TrackDataTests.cs)
- **Pit-lane starts and non-starters.** Jolpica gives grid 0 both to a car that started from the pit lane and to one that never started. A pit-lane start counts as starting behind every car that started, and a non-starter has no grid and no places gained. A car on pole that didn't start, like Leclerc at Monaco 2021, isn't the car that started first. [RaceSummaryTests](tests/RaceAggregator.Domain.UnitTests/Races/RaceSummaryTests.cs), [OutcomesTests](tests/RaceAggregator.Domain.UnitTests/Races/OutcomesTests.cs)
- **The limiter inside the retry, and the refill timer.** The standard resilience handler puts the rate limiter outside the retry, so retries would skip it. Here it sits inside the retry and the breaker: every attempt takes a token, and the limiter's own rejections never open the breaker. The bucket refills on a timer whether or not tokens were spent, so the worst case in a window is a full bucket plus every refill inside it, and each provider's defaults are checked against its limit in that worst case. [PipelineTests](tests/RaceAggregator.Infrastructure.UnitTests/Http/PipelineTests.cs), [RateLimitArithmeticTests](tests/RaceAggregator.Infrastructure.UnitTests/Http/RateLimitArithmeticTests.cs)
- **`Retry-After` caps.** The resilience library's own `Retry-After` handling would sleep for whatever a provider asks, and Jolpica has asked for 29 seconds. It is switched off: a `429` asking for up to 5 seconds is retried after the longer of that and the backoff, and a longer one fails at once, keeping its header for the `503`. [PipelineTests](tests/RaceAggregator.Infrastructure.UnitTests/Http/PipelineTests.cs)
- **The anomaly baseline leaves out the recent window.** The baseline is every request older than the recent window: the lifetime totals minus the recent minutes. Counting the recent minutes in the baseline too would let a slowdown raise its own baseline and weaken its own warning. [AnomalyRuleTests](tests/RaceAggregator.Application.UnitTests/Anomalies/AnomalyRuleTests.cs), [StatisticsStoreTests](tests/RaceAggregator.Infrastructure.UnitTests/Statistics/StatisticsStoreTests.cs)
- **The invariant culture.** Under a culture with a decimal comma, such as Greek, `51.56` would become `51,56`, which Open-Meteo reads as two locations. URLs and cache keys are built with the invariant culture, and the tests that check them run under `el-GR`. [OpenMeteoWeatherTests](tests/RaceAggregator.Infrastructure.UnitTests/OpenMeteo/OpenMeteoWeatherTests.cs), [CacheKeysTests](tests/RaceAggregator.Infrastructure.UnitTests/Caching/CacheKeysTests.cs)

## Running the tests

From the repository root:

```bash
dotnet test
```

It runs four projects: unit tests for Domain, Application and Infrastructure, and integration tests that start the whole API with `WebApplicationFactory`. To run one project, name it, as in `dotnet test tests/RaceAggregator.Domain.UnitTests`.

- No test calls a real API. Adapters are tested against trimmed real responses served by a fake HTTP handler, and the integration tests give every external API's client a fake primary handler, which `NetworkGuardTests` checks. The samples and their licences are listed in [tests/README.md](tests/README.md).
- Code that depends on time takes a `TimeProvider`, so the enrichers' time limits, the statistics, the timing handler and the anomaly monitor are tested with `FakeTimeProvider`. The pipeline tests set the retry delay to 0.
- The URL and cache-key tests run under the `el-GR` culture.
- `.github/workflows/ci.yml` builds the solution and runs the tests on every push and pull request. It needs no secrets.

## Known limitations

- **Start times before 2023** are Jolpica's scheduled ones and can't be cross-checked. Abu Dhabi 2009 reads two hours early, and a start delayed on the day (Spa 2021) isn't corrected.
- **Weather model:** coarse, and coarser still before 2017 (ERA5). The false positives and misses are listed, and races before 2023 depend on it alone.
  - Against the track sensor, on the 70 races of 2023 to 2025, the model agrees on 66. It misses Spa 2023 (0.04 mm, with rain in 12% of the sensor's readings), and calls three races wet that the sensor calls dry: Barcelona 2024 (0.58 mm), Monza 2024 (0.66 mm) and Belgium 2025 (1.65 mm, rain that stopped before the delayed start).
  - Before 2023, in 2008, 2016 and 2021, it finds the famous wet races, such as Brazil 2016 (2.21 mm) and Monaco 2008 (1.2 mm). It also calls dry races wet, such as Malaysia 2008 (0.4 mm) and Styria 2021 (0.36 mm), and misses others, such as the late rain at Spa 2008 (0.04 mm).
- **Sensor:** measures falling rain, not a wet track.
- **Sprints** are left out.
- **The fallback:**
  - covers only seasons from 2023
  - names follow OpenF1's spelling
  - pit-lane starters' grid is missing or 20
  - weather is unavailable
- **Gusts:** the maximum gust is taken over every hour that overlaps the race, so it can include up to an hour on each side of the race.
- **Per instance:** statistics, rate limits and the in-memory cache are per instance.
- **Wikipedia page batches** succeed or fail together: if one batch of 20 titles still fails after its retries, the `articles` section is `unavailable` for that request, even for races whose batch arrived. Failures aren't cached, so the next request tries again.

## F1 glossary

| Term | Meaning |
|---|---|
| Grid | The starting order, one slot per car, set by qualifying and then by penalties. `winner.grid` and `biggestGain.grid` are the effective grid, where a pit-lane start counts as starting behind every car that started. In the detail, each classification entry's `grid` is the provider's value: 0 marks a pit-lane start (see `pitLaneStart`) or a car that never started. |
| Pole | Pole position: first place on the grid, normally taken by the fastest driver in qualifying. A grid penalty can move that driver back, so the responses name `firstOnGrid`, the car that actually started first. |
| Pit-lane start | Starting from the pit lane instead of a grid slot, usually because the car was changed after qualifying. The car joins once the field has passed. Jolpica gives it grid 0, and the service counts it as starting behind every car that started. |
| Safety car | A car that leads the field at reduced speed after an incident, with no overtaking, until the track is safe. `safetyCars` counts its deployments during the race. |
| Virtual safety car | A slowdown without a physical car: every driver must slow to a set pace and hold position. `virtualSafetyCars` counts its deployments. |
| Red flag | The race is stopped and the cars return to the pit lane, after a serious crash or in heavy rain. `redFlags` counts the stoppages, and the winner's race time includes them. |
| Chequered flag | The flag waved at the finish line to end the race. OpenF1 records when it was shown, and that time minus the winner's race time gives the real start. |
| Classified | Given a finishing position. A driver who covered at least 90% of the winner's laps is classified even after retiring: such a driver has a `position`, the outcome `retired`, and counts as a retirement. |

## Licence and attribution

The code is released under the MIT licence; see [LICENSE](LICENSE).

The data comes from:

- **Jolpica-F1**, the successor to the Ergast Developer API, for races and results.
- **OpenF1**, an unofficial project that is not associated with Formula 1, for track data and fallback results. Its data is licensed under CC BY-NC-SA 4.0.
- **Open-Meteo**, for historical weather. Its data is licensed under CC BY 4.0, and its free service is for non-commercial use only.
- **Wikipedia**, for the race and season article summaries and the relevance search. Its text is licensed under CC BY-SA 4.0, and every article in a response carries the link to its Wikipedia page.

The test samples are trimmed responses from these sources and keep their licences; [tests/README.md](tests/README.md) lists them.
