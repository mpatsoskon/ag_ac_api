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

**Status:** `GET /api/races` lists a season's races and results from Jolpica, with filtering, sorting, paging and caching. For seasons from 2023 it adds OpenF1's track data (the rain sensor, safety cars and red flags). For every season it adds Open-Meteo's weather over each race window (temperature, rain, wind and gusts). Each race gets a wet or dry verdict from the track sensor when OpenF1 has it and from the weather model otherwise, so seasons before 2023 get verdicts and the wet-versus-dry comparison too. Each race carries its Wikipedia summary, and the response carries the season's article. `q` keeps the races whose Wikipedia article matches a search term, and `sort=relevance` orders them by Wikipedia's search rank. When Jolpica is down, seasons from 2023 fall back to OpenF1's results. Anomaly logging is coming. `GET /api/statistics` (admin only) shows request statistics per external API.

## How this meets the brief

| Requirement or evaluation criterion | Where | Tests | Try it |
|---|---|---|---|
| An aggregation service on ASP.NET Core; integration of multiple APIs | `src/`: Domain, Application, Infrastructure and Api projects | all of `tests/` | `GET /api/races?season=2024` |
| An architecture that makes adding APIs easy; code structure and maintainability | ports in `src/RaceAggregator.Application/Ports`, the enricher contract in `src/RaceAggregator.Application/Seasons`, one folder per provider in `src/RaceAggregator.Infrastructure` | `SeasonLoaderTests` | the step-by-step checklist (coming) |
| At least three APIs fetched simultaneously | `src/RaceAggregator.Application/Seasons/SeasonLoader.cs`, `src/RaceAggregator.Application/Races/GetRacesHandler.cs` | `SeasonLoaderTests`, `GetRacesHandlerTests` | `GET /api/races?season=2024&q=rain` on a cold cache |
| An endpoint returning the aggregated data | `src/RaceAggregator.Api/Endpoints/RacesEndpoints.cs` | `RacesEndpointTests`, `EndToEndTests` | `GET /api/races?season=2024` |
| Filtering and sorting by date, relevance and category | `src/RaceAggregator.Application/Races` | `RacesRequestParserTests`, `RaceListingTests`, `GetRacesHandlerTests` | `GET /api/races?season=2024&from=2024-10-01&sort=-winnerGrid`; `GET /api/races?season=2024&q=rain&sort=relevance` |
| Error handling, transient failures and fallback | `src/RaceAggregator.Application/Sources`, `src/RaceAggregator.Api/Errors`, `src/RaceAggregator.Infrastructure/Http`, `src/RaceAggregator.Infrastructure/OpenF1/OpenF1RaceResults.cs` | `FallbackRaceResultsTests`, `RacesEndpointTests`, `PipelineTests`, `OpenF1RaceResultsTests`, `EndToEndTests` | `GET /api/races?season=abc` gives `400`; provider calls go through retries with backoff, a circuit breaker per API and a shared rate limiter per API; with Jolpica unreachable, `GET /api/races?season=2024` comes from OpenF1 (see [Fallback to OpenF1](#fallback-to-openf1)) |
| Unit tests | `tests/` | | `dotnet test` |
| Documentation | this README | | |
| Caching; performance optimisations | `src/RaceAggregator.Infrastructure/Caching` | `CachedAdaptersTests`, `EndToEndTests` | repeat `GET /api/races?season=2024` |
| Parallelism; asynchronous programming and scalability | `SeasonLoader` starts every source before awaiting any; `JolpicaRaceResults` fetches result pages concurrently | `SeasonLoaderTests`, `EndToEndTests` | |
| Request statistics per API in performance buckets, kept in memory and thread-safe | `src/RaceAggregator.Infrastructure/Statistics`, `src/RaceAggregator.Api/Endpoints/StatisticsEndpoints.cs` | `StatisticsStoreTests`, `PerformanceBucketsTests`, `StatisticsEndpointTests` | `GET /api/statistics` as `admin` |
| JWT bearer authentication | `src/RaceAggregator.Infrastructure/Auth`, `src/RaceAggregator.Api/Program.cs` | `AuthTests`, `TokenIssuerTests` | `POST /api/auth/token` |
| A background service that logs performance anomalies | (coming) | | |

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

The first request for a season fetches it from Jolpica, together with the season's Wikipedia article and, for seasons from 2023, OpenF1's track data. When the races arrive, it fetches each race's weather from Open-Meteo and the race articles from Wikipedia. That takes about 5 to 10 seconds, because OpenF1's rate limit spaces its calls about 2.3 seconds apart. A repeat comes from the cache in a few milliseconds.

## Guided tour (coming)

## Architecture (coming)

## Prerequisites

- The .NET 10 SDK.
- Docker, only for the optional Redis cache (coming).

No API keys or sign-ups are needed: every data source is free and keyless.

## Running it

```bash
dotnet run --project src/RaceAggregator.Api
```

This uses the `http` launch profile, so the service listens on http://localhost:5080 and needs no development certificate. The profile sets the `Development` environment, which is the only one where:

- the demo users exist
- the OpenAPI document (`/openapi/v1.json`) and the Scalar UI (`/scalar/v1`) are served

The signing key comes from user-secrets, as in the quick start, or from the `Jwt__SigningKey` environment variable. It must be at least 32 bytes. If none is set, Development generates a random key at startup and logs a warning; tokens then stop working whenever the service restarts. In any other environment, a missing or short key stops the service from starting.

Running with Redis (coming).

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

## Endpoint reference (coming)

## Configuration reference (coming)

## Behaviour (coming)

## Harder than it looks (coming)

## Running the tests (coming)

## Known limitations (coming)

## F1 glossary (coming)

## Licence and attribution

The code is released under the MIT licence; see [LICENSE](LICENSE).

The data comes from:

- **Jolpica-F1**, the successor to the Ergast Developer API, for races and results.
- **OpenF1**, an unofficial project that is not associated with Formula 1, for track data and fallback results. Its data is licensed under CC BY-NC-SA 4.0.
- **Open-Meteo**, for historical weather. Its data is licensed under CC BY 4.0, and its free service is for non-commercial use only.
- **Wikipedia**, for the race and season article summaries and the relevance search. Its text is licensed under CC BY-SA 4.0, and every article in a response carries the link to its Wikipedia page.
