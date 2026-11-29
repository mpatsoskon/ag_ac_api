# Test samples

The adapter and end-to-end tests read real provider responses from the `Samples/` folders. Some are trimmed to one or two races, and others are whole responses, such as the end-to-end OpenF1 weather readings for the São Paulo and Las Vegas 2024 weekends. Each folder keeps its source's licence:

- `RaceAggregator.Infrastructure.UnitTests/Samples/jolpica/`: [Jolpica-F1](https://github.com/jolpica/jolpica-f1), the successor to the Ergast Developer API, whose data comes from Ergast's database. Attributed to Jolpica-F1 / Ergast.
- `RaceAggregator.Infrastructure.UnitTests/Samples/openf1/`: [OpenF1](https://openf1.org), [CC BY-NC-SA 4.0](https://creativecommons.org/licenses/by-nc-sa/4.0/). OpenF1 is unofficial and not associated with Formula 1.
- `RaceAggregator.Infrastructure.UnitTests/Samples/openmeteo/`: [Open-Meteo](https://open-meteo.com), [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/).
- `RaceAggregator.Infrastructure.UnitTests/Samples/wikipedia/`: [Wikipedia](https://en.wikipedia.org), [CC BY-SA 4.0](https://creativecommons.org/licenses/by-sa/4.0/).
- `RaceAggregator.Api.IntegrationTests/Samples/e2e/`: responses from all four sources, each file named after the request it answers and licensed as its source above.

Run every test from the repository root with `dotnet test`. No test calls a real API.
